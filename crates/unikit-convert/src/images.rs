//! Decodes a PDF picture (XObject or inline) to 8-bit RGBA: filters, bit depths, colour
//! spaces, Decode arrays, stencil masks, soft masks and colour-key masks. JPX and JBIG2 are
//! not decoded (the caller falls back to a rendered region and reports it).

use image::RgbaImage;
use lopdf::{Dictionary, Document, Object};

use crate::pdf::{self, Space, content_bytes, deref, get, get_name};

pub struct Decoded {
    pub img: RgbaImage,
    /// Original JPEG bytes when the picture is a plain RGB/Gray JPEG without masks (kept as
    /// JPEG in SVG instead of re-encoding).
    pub jpeg: Option<Vec<u8>>,
}

fn filters(doc: &Document, d: &Dictionary) -> Vec<String> {
    match get(doc, d, b"Filter") {
        Some(Object::Name(n)) => vec![String::from_utf8_lossy(n).to_string()],
        Some(Object::Array(v)) => v.iter().filter_map(|o| pdf::name(deref(doc, o))).collect(),
        _ => vec![],
    }
}

/// Raw bytes with every filter except DCT applied. Returns (bytes, is_jpeg).
fn raw(doc: &Document, d: &Dictionary, data: &[u8], inline: bool) -> Option<(Vec<u8>, bool)> {
    let fl = filters(doc, d);
    if fl
        .iter()
        .any(|f| matches!(f.as_str(), "JPXDecode" | "JBIG2Decode" | "CCITTFaxDecode"))
    {
        return None;
    }
    let jpeg = fl.last().map(|f| f == "DCTDecode").unwrap_or(false);
    let only_dct = fl.len() == 1 && jpeg;
    if fl.is_empty() || only_dct {
        return Some((data.to_vec(), jpeg));
    }
    // let lopdf undo the non-DCT filters
    let mut dict = d.clone();
    if jpeg {
        let rest: Vec<Object> = fl[..fl.len() - 1]
            .iter()
            .map(|f| Object::Name(f.as_bytes().to_vec()))
            .collect();
        dict.set("Filter", Object::Array(rest));
    }
    if inline {
        dict.remove(b"DecodeParms");
    }
    let s = lopdf::Stream::new(dict, data.to_vec());
    s.decompressed_content().ok().map(|b| (b, jpeg))
}

fn bits(data: &[u8], bpc: u32, idx: usize) -> u32 {
    match bpc {
        8 => data.get(idx).copied().unwrap_or(0) as u32,
        16 => data.get(idx * 2).copied().unwrap_or(0) as u32,
        _ => {
            let bit = idx * bpc as usize;
            let byte = data.get(bit / 8).copied().unwrap_or(0) as u32;
            (byte >> (8 - bpc as usize - bit % 8)) & ((1 << bpc) - 1)
        }
    }
}

/// Decodes the samples of one picture into colour values per pixel (0..1 per component, after
/// the Decode array), row by row. For JPEG the image crate does the decoding.
fn samples(
    doc: &Document,
    d: &Dictionary,
    data: &[u8],
    inline: bool,
    n: usize,
) -> Option<(u32, u32, Vec<f64>, bool, Option<Vec<u8>>)> {
    let w = get(doc, d, b"Width").and_then(|o| o.as_i64().ok())? as u32;
    let h = get(doc, d, b"Height").and_then(|o| o.as_i64().ok())? as u32;
    if w == 0 || h == 0 || (w as u64) * (h as u64) > 400_000_000 {
        return None;
    }
    let (bytes, jpeg) = raw(doc, d, data, inline)?;
    if jpeg {
        let img = image::load_from_memory_with_format(&bytes, image::ImageFormat::Jpeg).ok()?;
        // CMYK JPEGs arrive as RGB from the decoder; treat them as already converted
        let rgb = img.to_rgb8();
        let (iw, ih) = rgb.dimensions();
        let v: Vec<f64> = rgb.as_raw().iter().map(|b| *b as f64 / 255.0).collect();
        return Some((iw, ih, v, true, Some(bytes)));
    }
    let stencil = matches!(get(doc, d, b"ImageMask"), Some(Object::Boolean(true)));
    let bpc = get(doc, d, b"BitsPerComponent")
        .and_then(|o| o.as_i64().ok())
        .unwrap_or(if stencil { 1 } else { 8 }) as u32;
    let dec = pdf::get_nums(doc, d, b"Decode");
    let maxv = ((1u64 << bpc.min(16)) - 1) as f64;
    let row_bits = (w as usize * n * bpc as usize).div_ceil(8);
    let mut out = Vec::with_capacity((w * h) as usize * n);
    for y in 0..h as usize {
        let row = bytes
            .get(y * row_bits..((y + 1) * row_bits).min(bytes.len()))
            .unwrap_or(&[]);
        for x in 0..w as usize {
            for c in 0..n {
                let v = bits(row, bpc, x * n + c) as f64 / if bpc == 16 { 255.0 } else { maxv };
                let v = if dec.len() >= 2 * (c + 1) {
                    dec[2 * c] + v * (dec[2 * c + 1] - dec[2 * c])
                } else {
                    v
                };
                out.push(v);
            }
        }
    }
    Some((w, h, out, false, None))
}

pub fn decode(
    doc: &Document,
    d: &Dictionary,
    data: &[u8],
    inline: bool,
    res: &Dictionary,
    fill_rgb: [f64; 3],
) -> Option<Decoded> {
    let image_mask = matches!(get(doc, d, b"ImageMask"), Some(Object::Boolean(true)));
    if image_mask {
        let (w, h, v, _, _) = samples(doc, d, data, inline, 1)?;
        let mut img = RgbaImage::new(w, h);
        let c = fill_rgb.map(|x| (x * 255.0).round() as u8);
        for (i, p) in img.pixels_mut().enumerate() {
            // sample 0 paints (default Decode [0 1])
            let paint = v.get(i).copied().unwrap_or(1.0) < 0.5;
            *p = image::Rgba([c[0], c[1], c[2], if paint { 255 } else { 0 }]);
        }
        return Some(Decoded { img, jpeg: None });
    }
    let cs = d
        .get(b"ColorSpace")
        .map(|o| Space::parse(doc, o, res))
        .unwrap_or(Space::Gray);
    let n = cs.n();
    let (w, h, v, was_jpeg, jpeg_bytes) = samples(doc, d, data, inline, n)?;
    let mut img = RgbaImage::new(w, h);
    if was_jpeg {
        for (i, p) in img.pixels_mut().enumerate() {
            let k = i * 3;
            *p = image::Rgba([
                (v[k] * 255.0) as u8,
                (v[k + 1] * 255.0) as u8,
                (v[k + 2] * 255.0) as u8,
                255,
            ]);
        }
    } else {
        let indexed = matches!(cs, Space::Indexed { .. });
        for (i, p) in img.pixels_mut().enumerate() {
            let s = &v[i * n..(i + 1) * n];
            let s2: Vec<f64> = if indexed {
                // indexed samples are raw indices (Decode default [0 2^bpc-1])
                let bpc = get(doc, d, b"BitsPerComponent")
                    .and_then(|o| o.as_i64().ok())
                    .unwrap_or(8) as u32;
                vec![(s[0] * ((1u64 << bpc) - 1) as f64).round()]
            } else {
                s.to_vec()
            };
            let rgb = cs.to_rgb(&s2);
            *p = image::Rgba([
                (rgb[0] * 255.0).round() as u8,
                (rgb[1] * 255.0).round() as u8,
                (rgb[2] * 255.0).round() as u8,
                255,
            ]);
        }
    }
    let mut masked = false;
    // soft mask
    if let Some(sm) = d.get(b"SMask").ok().and_then(|o| pdf::stream(doc, o)) {
        if let Some((mw, mh, mv, _, _)) = samples(doc, &sm.dict, &sm.content, false, 1) {
            apply_alpha(&mut img, mw, mh, &mv, false);
            masked = true;
        }
    }
    match d.get(b"Mask").map(|o| deref(doc, o)) {
        // stencil mask stream: 1 = masked out (with default Decode)
        Ok(Object::Stream(ms)) => {
            if let Some((mw, mh, mv, _, _)) = samples(doc, &ms.dict, &ms.content, false, 1) {
                apply_alpha(&mut img, mw, mh, &mv, true);
                masked = true;
            }
        }
        // colour key: ranges of raw sample values that are transparent
        Ok(Object::Array(a)) if !was_jpeg => {
            let r: Vec<f64> = a.iter().filter_map(|o| pdf::f(deref(doc, o))).collect();
            let bpc = get(doc, d, b"BitsPerComponent")
                .and_then(|o| o.as_i64().ok())
                .unwrap_or(8) as u32;
            let maxv = ((1u64 << bpc.min(16)) - 1) as f64;
            for (i, p) in img.pixels_mut().enumerate() {
                let s = &v[i * n..(i + 1) * n];
                if (0..n).all(|c| {
                    let raw = (s[c] * maxv).round();
                    raw >= *r.get(2 * c).unwrap_or(&0.0)
                        && raw <= *r.get(2 * c + 1).unwrap_or(&-1.0)
                }) {
                    p.0[3] = 0;
                }
            }
            masked = true;
        }
        _ => {}
    }
    let plain_jpeg = was_jpeg
        && !masked
        && matches!(cs.model(), "rgb" | "gray")
        && pdf::get_nums(doc, d, b"Decode").is_empty();
    Some(Decoded {
        img,
        jpeg: if plain_jpeg { jpeg_bytes } else { None },
    })
}

fn apply_alpha(img: &mut RgbaImage, mw: u32, mh: u32, mv: &[f64], invert: bool) {
    let (w, h) = img.dimensions();
    for y in 0..h {
        for x in 0..w {
            let mx = (x as u64 * mw as u64 / w as u64) as u32;
            let my = (y as u64 * mh as u64 / h as u64) as u32;
            let a = mv.get((my * mw + mx) as usize).copied().unwrap_or(1.0);
            let a = if invert {
                if a > 0.5 { 0.0 } else { 1.0 }
            } else {
                a
            };
            let p = img.get_pixel_mut(x, y);
            p.0[3] = ((p.0[3] as f64) * a).round() as u8;
        }
    }
}

pub fn png_bytes(img: &RgbaImage) -> Vec<u8> {
    let mut out = std::io::Cursor::new(Vec::new());
    let opaque = img.pixels().all(|p| p.0[3] == 255);
    let r = if opaque {
        let rgb = image::DynamicImage::ImageRgba8(img.clone()).to_rgb8();
        rgb.write_to(&mut out, image::ImageFormat::Png)
    } else {
        img.write_to(&mut out, image::ImageFormat::Png)
    };
    if r.is_err() {
        return vec![];
    }
    out.into_inner()
}

pub fn base64(b: &[u8]) -> String {
    const T: &[u8; 64] = b"ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789+/";
    let mut s = String::with_capacity(b.len().div_ceil(3) * 4);
    for c in b.chunks(3) {
        let n = (c[0] as u32) << 16
            | (*c.get(1).unwrap_or(&0) as u32) << 8
            | *c.get(2).unwrap_or(&0) as u32;
        s.push(T[(n >> 18) as usize & 63] as char);
        s.push(T[(n >> 12) as usize & 63] as char);
        s.push(if c.len() > 1 {
            T[(n >> 6) as usize & 63] as char
        } else {
            '='
        });
        s.push(if c.len() > 2 {
            T[n as usize & 63] as char
        } else {
            '='
        });
    }
    s
}

/// The image dictionary + data for an XObject id.
pub fn xobject<'a>(doc: &'a Document, id: lopdf::ObjectId) -> Option<(&'a Dictionary, Vec<u8>)> {
    let s = doc.get_object(id).ok().and_then(|o| o.as_stream().ok())?;
    Some((&s.dict, s.content.clone()))
}

pub fn is_decodable(doc: &Document, d: &Dictionary) -> bool {
    !filters(doc, d)
        .iter()
        .any(|f| matches!(f.as_str(), "JPXDecode" | "JBIG2Decode" | "CCITTFaxDecode"))
        && get_name(doc, d, b"Subtype").as_deref() != Some("PS")
}

pub fn decoded_bytes(s: &lopdf::Stream) -> Vec<u8> {
    content_bytes(s)
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn base64_matches_rfc() {
        assert_eq!(base64(b"Man"), "TWFu");
        assert_eq!(base64(b"Ma"), "TWE=");
        assert_eq!(base64(b"M"), "TQ==");
    }

    #[test]
    fn decodes_rgb_and_stencil() {
        let doc = Document::with_version("1.7");
        let mut d = Dictionary::new();
        d.set("Width", 2);
        d.set("Height", 1);
        d.set("BitsPerComponent", 8);
        d.set("ColorSpace", Object::Name(b"DeviceRGB".to_vec()));
        let r = decode(
            &doc,
            &d,
            &[255, 0, 0, 0, 0, 255],
            false,
            &Dictionary::new(),
            [0.0; 3],
        )
        .unwrap();
        assert_eq!(r.img.get_pixel(0, 0).0, [255, 0, 0, 255]);
        assert_eq!(r.img.get_pixel(1, 0).0, [0, 0, 255, 255]);
        let mut m = Dictionary::new();
        m.set("Width", 8);
        m.set("Height", 1);
        m.set("ImageMask", true);
        let r = decode(
            &doc,
            &m,
            &[0b0101_0101],
            false,
            &Dictionary::new(),
            [1.0, 0.0, 0.0],
        )
        .unwrap();
        assert_eq!(r.img.get_pixel(0, 0).0, [255, 0, 0, 255]);
        assert_eq!(r.img.get_pixel(1, 0).0[3], 0);
    }
}
