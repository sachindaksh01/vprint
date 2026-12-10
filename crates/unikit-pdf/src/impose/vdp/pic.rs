//! VDP pictures: a photo per record (ID cards, certificates, badges) found by name in a photo
//! folder, turned upright (EXIF), cropped to the box, resampled to the print size and embedded
//! once per distinct picture.

use std::collections::HashMap;
use std::path::{Path, PathBuf};
use std::sync::{Mutex, OnceLock};

use image::imageops::FilterType;
use image::{DynamicImage, ExtendedColorType, ImageDecoder, ImageReader};

const EXTS: [&str; 9] = ["jpg", "jpeg", "png", "webp", "bmp", "tif", "tiff", "jfif", "gif"];

/// "S. No" → "sno": case, spaces and punctuation do not matter.
pub fn loose(s: &str) -> String {
    s.chars().filter(|c| c.is_alphanumeric()).flat_map(char::to_lowercase).collect()
}

type DirIndex = HashMap<String, PathBuf>;
static DIRS: OnceLock<Mutex<HashMap<PathBuf, DirIndex>>> = OnceLock::new();

fn dir_index(dir: &Path) -> DirIndex {
    let cache = DIRS.get_or_init(Default::default);
    if let Ok(g) = cache.lock()
        && let Some(i) = g.get(dir)
    {
        return i.clone();
    }
    let mut idx = DirIndex::new();
    if let Ok(rd) = std::fs::read_dir(dir) {
        for e in rd.flatten() {
            let p = e.path();
            let ext = p.extension().and_then(|x| x.to_str()).map(str::to_lowercase).unwrap_or_default();
            if !EXTS.contains(&ext.as_str()) {
                continue;
            }
            if let (Some(stem), Some(file)) = (p.file_stem().and_then(|s| s.to_str()), p.file_name().and_then(|s| s.to_str())) {
                idx.entry(loose(stem)).or_insert_with(|| p.clone());
                idx.entry(format!("={}", file.to_lowercase())).or_insert_with(|| p.clone());
            }
        }
    }
    if let Ok(mut g) = cache.lock() {
        g.insert(dir.to_path_buf(), idx.clone());
    }
    idx
}

/// Forget the folder listings (a new job may have new photos).
pub fn forget_folders() {
    if let Some(c) = DIRS.get()
        && let Ok(mut g) = c.lock()
    {
        g.clear();
    }
}

/// A full path, or a name / number looked up in the photo folder (any picture extension, loose spelling).
pub fn find_image(src: &str, image_dir: &str) -> Option<PathBuf> {
    let s = src.trim().trim_matches('"');
    if s.is_empty() {
        return None;
    }
    let p = Path::new(s);
    if p.is_file() {
        return Some(p.to_path_buf());
    }
    let mut folders: Vec<PathBuf> = Vec::new();
    if let Some(d) = p.parent().filter(|d| !d.as_os_str().is_empty() && d.is_dir()) {
        folders.push(d.to_path_buf());
    }
    if !image_dir.trim().is_empty() && Path::new(image_dir.trim()).is_dir() {
        folders.push(PathBuf::from(image_dir.trim()));
    }
    let base = p.file_name()?.to_str()?.to_string();
    let has_ext = Path::new(&base).extension().and_then(|x| x.to_str()).is_some_and(|e| EXTS.contains(&e.to_lowercase().as_str()));
    let stem = if has_ext { Path::new(&base).file_stem()?.to_str()?.to_string() } else { base.clone() };
    for f in folders {
        let idx = dir_index(&f);
        if let Some(h) = idx.get(&format!("={}", base.to_lowercase())).or_else(|| idx.get(&loose(&stem))) {
            return Some(h.clone());
        }
    }
    None
}

pub struct Prepared {
    pub w: u32,
    pub h: u32,
    pub gray: bool,
    /// JPEG bytes (no alpha) …
    pub jpeg: Option<Vec<u8>>,
    /// … or raw samples with a separate alpha plane.
    pub raw: Vec<u8>,
    pub alpha: Option<Vec<u8>>,
}

/// Upright, cropped to the box (`cover`), resampled to the box at `dpi` — never enlarged.
pub fn prepare(path: &Path, box_w_pt: f64, box_h_pt: f64, fit: &str, dpi: u32) -> Result<Prepared, String> {
    let reader = ImageReader::open(path).map_err(|e| e.to_string())?.with_guessed_format().map_err(|e| e.to_string())?;
    let mut dec = reader.into_decoder().map_err(|e| e.to_string())?;
    let orient = dec.orientation().ok();
    let mut im = DynamicImage::from_decoder(dec).map_err(|e| e.to_string())?;
    if let Some(o) = orient {
        im.apply_orientation(o);
    }
    let alpha = im.color().has_alpha() && im.to_rgba8().pixels().any(|p| p.0[3] < 255);
    let gray = !alpha && matches!(im.color(), image::ColorType::L8 | image::ColorType::L16 | image::ColorType::La8 | image::ColorType::La16);
    let tw = ((box_w_pt / 72.0 * f64::from(dpi)).round() as u32).max(8);
    let th = ((box_h_pt / 72.0 * f64::from(dpi)).round() as u32).max(8);
    let (iw, ih) = (im.width(), im.height());
    match fit {
        "cover" => {
            let scale = (f64::from(tw) / f64::from(iw)).max(f64::from(th) / f64::from(ih));
            if scale >= 1.0 {
                // fewer pixels than the box needs: only cut to its shape, never blow up
                let cw = ((f64::from(tw) / scale).round() as u32).clamp(1, iw);
                let ch = ((f64::from(th) / scale).round() as u32).clamp(1, ih);
                im = im.crop_imm((iw - cw) / 2, ((ih - ch) as f64 * 0.35).round() as u32, cw, ch);
            } else {
                let (cw, ch) = if f64::from(iw) / f64::from(ih) > f64::from(tw) / f64::from(th) {
                    (((f64::from(ih) * f64::from(tw) / f64::from(th)).round() as u32).clamp(1, iw), ih)
                } else {
                    (iw, ((f64::from(iw) * f64::from(th) / f64::from(tw)).round() as u32).clamp(1, ih))
                };
                im = im.crop_imm((iw - cw) / 2, ((ih - ch) as f64 * 0.35).round() as u32, cw, ch).resize_exact(tw, th, FilterType::Lanczos3);
            }
        }
        "stretch" => {
            if iw > tw || ih > th {
                im = im.resize_exact(tw.min(iw), th.min(ih), FilterType::Lanczos3);
            }
        }
        _ => {
            if iw > tw || ih > th {
                im = im.resize(tw, th, FilterType::Lanczos3);
            }
        }
    }
    let (w, h) = (im.width(), im.height());
    if alpha {
        let rgba = im.to_rgba8();
        let mut raw = Vec::with_capacity((w * h * 3) as usize);
        let mut a = Vec::with_capacity((w * h) as usize);
        for p in rgba.pixels() {
            raw.extend_from_slice(&p.0[0..3]);
            a.push(p.0[3]);
        }
        return Ok(Prepared { w, h, gray: false, jpeg: None, raw, alpha: Some(a) });
    }
    let mut buf = Vec::new();
    let enc = image::codecs::jpeg::JpegEncoder::new_with_quality(&mut buf, 92);
    if gray {
        let g = im.to_luma8();
        let mut enc = enc;
        enc.encode(g.as_raw(), w, h, ExtendedColorType::L8).map_err(|e| e.to_string())?;
    } else {
        let c = im.to_rgb8();
        let mut enc = enc;
        enc.encode(c.as_raw(), w, h, ExtendedColorType::Rgb8).map_err(|e| e.to_string())?;
    }
    Ok(Prepared { w, h, gray, jpeg: Some(buf), raw: Vec::new(), alpha: None })
}
