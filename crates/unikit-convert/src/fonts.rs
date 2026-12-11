//! What a PDF font is: its kind, whether and how its program is embedded, its encoding,
//! Unicode map, glyph widths and (for TrueType / OpenType programs) the embedding rights in
//! the font's own OS/2 table.

use std::collections::BTreeMap;

use lopdf::{Dictionary, Document, Object};
use serde::Serialize;

use crate::pdf::{content_bytes, deref, dict, f, get, get_f, get_name, get_nums, stream, sub};

#[derive(Debug, Clone, Serialize, Default)]
#[serde(rename_all = "camelCase")]
pub struct FontInfo {
    /// BaseFont without the subset tag.
    pub name: String,
    /// The BaseFont as written, e.g. `ABCDEF+Arial-BoldMT`.
    pub base_font: String,
    /// Type1 | MMType1 | TrueType | Type3 | Type0
    pub subtype: String,
    /// For Type0: CIDFontType0 | CIDFontType2.
    pub cid_subtype: String,
    pub embedded: bool,
    /// TrueType | OpenType (CFF) | OpenType (TrueType) | Type 1 | Type 1 (CFF) | CID CFF | Type 3 | —
    pub program: String,
    pub subset: bool,
    /// WinAnsiEncoding, MacRomanEncoding, StandardEncoding, Identity-H, a CMap name,
    /// "Differences" or "built-in".
    pub encoding: String,
    pub to_unicode: bool,
    /// One of the 14 standard fonts every PDF reader carries.
    pub standard14: bool,
    /// From the program's OS/2 `fsType`: Installable | Restricted | Preview & Print | Editable |
    /// No subsetting / Bitmap only flags, or "Unknown" when the program has no OS/2 table.
    pub embedding_rights: String,
    pub restricted: bool,
    pub flags: i64,
}

const STD14: &[&str] = &[
    "Times-Roman",
    "Times-Bold",
    "Times-Italic",
    "Times-BoldItalic",
    "Helvetica",
    "Helvetica-Bold",
    "Helvetica-Oblique",
    "Helvetica-BoldOblique",
    "Courier",
    "Courier-Bold",
    "Courier-Oblique",
    "Courier-BoldOblique",
    "Symbol",
    "ZapfDingbats",
];

/// A font ready for text decoding: code lengths, widths and Unicode.
#[derive(Debug, Clone, Default)]
pub struct Font {
    pub info: FontInfo,
    /// Byte lengths of character codes, from the codespace ranges (simple fonts: 1).
    pub code_ranges: Vec<(usize, Vec<u8>, Vec<u8>)>,
    pub widths: BTreeMap<u32, f64>,
    pub default_width: f64,
    pub to_uni: BTreeMap<u32, String>,
    /// Glyph-space → text-space for widths (1/1000 except Type 3).
    pub width_scale: f64,
    pub simple_names: BTreeMap<u32, String>,
}

impl Font {
    pub fn load(doc: &Document, o: &Object) -> Font {
        let Some(d) = dict(doc, o) else {
            return Font::default();
        };
        let mut ft = Font {
            info: info(doc, d),
            width_scale: 0.001,
            default_width: 0.0,
            ..Default::default()
        };
        if ft.info.subtype == "Type3" {
            let fm = get_nums(doc, d, b"FontMatrix");
            ft.width_scale = fm.first().copied().unwrap_or(0.001);
        }
        if ft.info.subtype == "Type0" {
            let desc = get(doc, d, b"DescendantFonts")
                .and_then(|o| o.as_array().ok())
                .and_then(|a| a.first())
                .and_then(|o| dict(doc, o));
            if let Some(cd) = desc {
                ft.default_width = get_f(doc, cd, b"DW").unwrap_or(1000.0);
                if let Some(Object::Array(w)) = get(doc, cd, b"W") {
                    let mut i = 0;
                    while i < w.len() {
                        let c0 = f(deref(doc, &w[i])).unwrap_or(0.0) as u32;
                        match w.get(i + 1).map(|x| deref(doc, x)) {
                            Some(Object::Array(list)) => {
                                for (k, v) in list.iter().enumerate() {
                                    ft.widths
                                        .insert(c0 + k as u32, f(deref(doc, v)).unwrap_or(0.0));
                                }
                                i += 2;
                            }
                            Some(x) => {
                                let c1 = f(x).unwrap_or(0.0) as u32;
                                let wv = w.get(i + 2).and_then(|v| f(deref(doc, v))).unwrap_or(0.0);
                                for c in c0..=c1.min(c0 + 65535) {
                                    ft.widths.insert(c, wv);
                                }
                                i += 3;
                            }
                            None => break,
                        }
                    }
                }
            }
            // codespace: embedded CMap ranges, else two bytes
            if let Some(s) = d.get(b"Encoding").ok().and_then(|o| stream(doc, o)) {
                ft.code_ranges = codespace(&content_bytes(s));
            }
            if ft.code_ranges.is_empty() {
                ft.code_ranges = vec![(2, vec![0, 0], vec![0xff, 0xff])];
            }
        } else {
            ft.code_ranges = vec![(1, vec![0], vec![0xff])];
            let first = get_f(doc, d, b"FirstChar").unwrap_or(0.0) as u32;
            for (k, w) in get_nums(doc, d, b"Widths").iter().enumerate() {
                ft.widths.insert(first + k as u32, *w);
            }
            if let Some(fd) = sub(doc, d, b"FontDescriptor") {
                ft.default_width = get_f(doc, fd, b"MissingWidth").unwrap_or(0.0);
            }
            // Differences: glyph names give a rough Unicode when there is no ToUnicode
            if let Some(Object::Array(diff)) =
                sub(doc, d, b"Encoding").and_then(|e| get(doc, e, b"Differences"))
            {
                let mut code = 0u32;
                for x in diff {
                    match deref(doc, x) {
                        Object::Integer(i) => code = *i as u32,
                        Object::Name(n) => {
                            ft.simple_names
                                .insert(code, String::from_utf8_lossy(n).to_string());
                            code += 1;
                        }
                        _ => {}
                    }
                }
            }
        }
        if let Some(s) = d.get(b"ToUnicode").ok().and_then(|o| stream(doc, o)) {
            ft.to_uni = to_unicode(&content_bytes(s));
        }
        ft
    }

    /// Splits a shown string into character codes.
    pub fn codes(&self, s: &[u8]) -> Vec<u32> {
        let mut out = Vec::new();
        let mut i = 0;
        while i < s.len() {
            let mut used = 0;
            for (len, lo, hi) in &self.code_ranges {
                if i + len <= s.len() && (0..*len).all(|k| s[i + k] >= lo[k] && s[i + k] <= hi[k]) {
                    used = *len;
                    break;
                }
            }
            if used == 0 {
                used = self
                    .code_ranges
                    .first()
                    .map(|r| r.0)
                    .unwrap_or(1)
                    .min(s.len() - i);
            }
            let mut c = 0u32;
            for k in 0..used {
                c = (c << 8) | s[i + k] as u32;
            }
            out.push(c);
            i += used;
        }
        out
    }

    pub fn width(&self, code: u32) -> f64 {
        self.widths
            .get(&code)
            .copied()
            .unwrap_or(self.default_width)
            * self.width_scale
    }

    pub fn unicode(&self, code: u32) -> String {
        if let Some(u) = self.to_uni.get(&code) {
            return u.clone();
        }
        if self.info.subtype == "Type0" {
            return String::new();
        }
        if let Some(n) = self.simple_names.get(&code) {
            if let Some(c) = glyph_name_char(n) {
                return c.to_string();
            }
        }
        // WinAnsi ≈ Latin-1 for printable codes
        if (0x20..0x7f).contains(&code) || (0xa0..=0xff).contains(&code) {
            char::from_u32(code)
                .map(|c| c.to_string())
                .unwrap_or_default()
        } else {
            String::new()
        }
    }
}

fn glyph_name_char(n: &str) -> Option<char> {
    if let Some(h) = n.strip_prefix("uni") {
        return u32::from_str_radix(&h[..h.len().min(4)], 16)
            .ok()
            .and_then(char::from_u32);
    }
    if n.len() == 1 {
        return n.chars().next();
    }
    Some(match n {
        "space" => ' ',
        "period" => '.',
        "comma" => ',',
        "hyphen" => '-',
        "zero" => '0',
        "one" => '1',
        "two" => '2',
        "three" => '3',
        "four" => '4',
        "five" => '5',
        "six" => '6',
        "seven" => '7',
        "eight" => '8',
        "nine" => '9',
        _ => return None,
    })
}

fn hexes(line: &[u8]) -> Vec<Vec<u8>> {
    let mut out = Vec::new();
    let mut i = 0;
    while i < line.len() {
        if line[i] == b'<' {
            let st = i + 1;
            while i < line.len() && line[i] != b'>' {
                i += 1;
            }
            let h: Vec<u8> = line[st..i]
                .iter()
                .copied()
                .filter(|c| c.is_ascii_hexdigit())
                .collect();
            let bytes = h
                .chunks(2)
                .map(|p| u8::from_str_radix(std::str::from_utf8(p).unwrap_or("0"), 16).unwrap_or(0))
                .collect();
            out.push(bytes);
        }
        i += 1;
    }
    out
}

fn sections<'a>(s: &'a [u8], begin: &[u8], end: &[u8]) -> Vec<&'a [u8]> {
    let mut out = Vec::new();
    let mut i = 0;
    while let Some(p) = find(&s[i..], begin) {
        let st = i + p + begin.len();
        let Some(e) = find(&s[st..], end) else { break };
        out.push(&s[st..st + e]);
        i = st + e + end.len();
    }
    out
}

fn find(h: &[u8], n: &[u8]) -> Option<usize> {
    h.windows(n.len()).position(|w| w == n)
}

fn be(b: &[u8]) -> u32 {
    b.iter().fold(0u32, |a, &x| (a << 8) | x as u32)
}

fn utf16(b: &[u8]) -> String {
    let u: Vec<u16> = b
        .chunks(2)
        .map(|p| u16::from_be_bytes([p[0], *p.get(1).unwrap_or(&0)]))
        .collect();
    String::from_utf16_lossy(&u)
}

pub fn codespace(s: &[u8]) -> Vec<(usize, Vec<u8>, Vec<u8>)> {
    let mut out = Vec::new();
    for sec in sections(s, b"begincodespacerange", b"endcodespacerange") {
        let h = hexes(sec);
        for p in h.chunks(2) {
            if p.len() == 2 && !p[0].is_empty() && p[0].len() == p[1].len() {
                out.push((p[0].len(), p[0].clone(), p[1].clone()));
            }
        }
    }
    out
}

pub fn to_unicode(s: &[u8]) -> BTreeMap<u32, String> {
    let mut m = BTreeMap::new();
    for sec in sections(s, b"beginbfchar", b"endbfchar") {
        let h = hexes(sec);
        for p in h.chunks(2) {
            if p.len() == 2 {
                m.insert(be(&p[0]), utf16(&p[1]));
            }
        }
    }
    for sec in sections(s, b"beginbfrange", b"endbfrange") {
        // each line: <lo> <hi> <dst> | <lo> <hi> [<d1> <d2> ...]
        for line in sec.split(|c| *c == b'\n' || *c == b'\r') {
            let h = hexes(line);
            if h.len() < 3 {
                continue;
            }
            let (lo, hi) = (be(&h[0]), be(&h[1]));
            if hi < lo || hi - lo > 65535 {
                continue;
            }
            if line.contains(&b'[') {
                for (k, d) in h[2..].iter().enumerate() {
                    m.insert(lo + k as u32, utf16(d));
                }
            } else {
                let d = &h[2];
                for (k, c) in (lo..=hi).enumerate() {
                    let mut v = d.clone();
                    // add k to the last code unit
                    if v.len() >= 2 {
                        let n = v.len();
                        let last = u16::from_be_bytes([v[n - 2], v[n - 1]]).wrapping_add(k as u16);
                        v[n - 2..].copy_from_slice(&last.to_be_bytes());
                    }
                    m.insert(c, utf16(&v));
                }
            }
        }
    }
    m
}

fn rights(fs: u16) -> (String, bool) {
    // OS/2 fsType bits 0–3 are exclusive levels; 8 = no subsetting; 9 = bitmap only
    let level = fs & 0x000f;
    let mut s = match level {
        0 => "Installable".to_string(),
        2 => "Restricted (no embedding)".to_string(),
        4 => "Preview & Print".to_string(),
        8 => "Editable".to_string(),
        _ => format!("fsType {fs:#06x}"),
    };
    if fs & 0x0100 != 0 {
        s.push_str(", no subsetting");
    }
    if fs & 0x0200 != 0 {
        s.push_str(", bitmap only");
    }
    (s, level == 2 || fs & 0x0200 != 0)
}

pub fn info(doc: &Document, d: &Dictionary) -> FontInfo {
    let subtype = get_name(doc, d, b"Subtype").unwrap_or_default();
    let base_font = get_name(doc, d, b"BaseFont").unwrap_or_else(|| {
        if subtype == "Type3" {
            "Type 3 font".into()
        } else {
            "(unnamed)".into()
        }
    });
    let subset = base_font.len() > 7
        && base_font.as_bytes()[6] == b'+'
        && base_font[..6].bytes().all(|c| c.is_ascii_uppercase());
    let name = if subset {
        base_font[7..].to_string()
    } else {
        base_font.clone()
    };
    let mut out = FontInfo {
        name: name.clone(),
        base_font: base_font.clone(),
        subtype: subtype.clone(),
        subset,
        to_unicode: d.has(b"ToUnicode"),
        ..Default::default()
    };

    let (target, enc) = if subtype == "Type0" {
        let desc = get(doc, d, b"DescendantFonts")
            .and_then(|o| o.as_array().ok())
            .and_then(|a| a.first())
            .and_then(|o| dict(doc, o));
        out.cid_subtype = desc
            .and_then(|c| get_name(doc, c, b"Subtype"))
            .unwrap_or_default();
        let enc = match get(doc, d, b"Encoding") {
            Some(Object::Name(n)) => String::from_utf8_lossy(n).to_string(),
            Some(Object::Stream(s)) => s
                .dict
                .get(b"CMapName")
                .ok()
                .and_then(crate::pdf::name)
                .unwrap_or_else(|| "embedded CMap".into()),
            _ => "—".into(),
        };
        (desc, enc)
    } else {
        let enc = match get(doc, d, b"Encoding") {
            Some(Object::Name(n)) => String::from_utf8_lossy(n).to_string(),
            Some(Object::Dictionary(e)) => {
                let base = get_name(doc, e, b"BaseEncoding");
                match (base, e.has(b"Differences")) {
                    (Some(b), true) => format!("{b} + Differences"),
                    (Some(b), false) => b,
                    (None, true) => "Differences".into(),
                    (None, false) => "built-in".into(),
                }
            }
            _ => "built-in".into(),
        };
        (Some(d), enc)
    };
    out.encoding = enc;

    if subtype == "Type3" {
        out.embedded = true;
        out.program = "Type 3".into();
        out.embedding_rights = "Not applicable (glyphs are PDF drawings)".into();
        return out;
    }
    out.standard14 = STD14.contains(&name.as_str());
    let fd = target.and_then(|t| sub(doc, t, b"FontDescriptor"));
    out.flags = fd.and_then(|fd| get_f(doc, fd, b"Flags")).unwrap_or(0.0) as i64;
    let (prog, bytes) = match fd {
        Some(fd) if has_stream(doc, fd, b"FontFile2") => (
            "TrueType".to_string(),
            fd.get(b"FontFile2")
                .ok()
                .and_then(|o| stream(doc, o))
                .map(content_bytes),
        ),
        Some(fd) if has_stream(doc, fd, b"FontFile") => ("Type 1".to_string(), None),
        Some(fd) if has_stream(doc, fd, b"FontFile3") => {
            let s = fd.get(b"FontFile3").ok().and_then(|o| stream(doc, o));
            let st = s
                .and_then(|s| s.dict.get(b"Subtype").ok())
                .and_then(crate::pdf::name)
                .unwrap_or_default();
            let p = match st.as_str() {
                "Type1C" => "Type 1 (CFF)",
                "CIDFontType0C" => "CID CFF",
                "OpenType" => "OpenType",
                _ => "CFF",
            };
            (
                p.to_string(),
                if st == "OpenType" {
                    s.map(content_bytes)
                } else {
                    None
                },
            )
        }
        _ => ("—".to_string(), None),
    };
    out.embedded = prog != "—";
    out.program = prog;
    if let Some(b) = bytes {
        match ttf_parser::Face::parse(&b, 0) {
            Ok(face) => {
                if out.program == "OpenType" {
                    out.program = if face.tables().cff.is_some() {
                        "OpenType (CFF)".into()
                    } else {
                        "OpenType (TrueType)".into()
                    };
                }
                match face.tables().os2 {
                    Some(_) => {
                        let fs = os2_fstype(&b).unwrap_or(0);
                        let (r, restricted) = rights(fs);
                        out.embedding_rights = r;
                        out.restricted = restricted;
                    }
                    None => {
                        out.embedding_rights =
                            "Unknown (no OS/2 table in the embedded subset)".into()
                    }
                }
            }
            Err(_) => out.embedding_rights = "Unknown (program could not be read)".into(),
        }
    } else if out.embedded {
        out.embedding_rights = "Unknown (this program type has no OS/2 table)".into();
    } else {
        out.embedding_rights = "Not embedded".into();
    }
    out
}

/// The key holds a real font program (a stream), not null or a broken reference.
fn has_stream(doc: &Document, d: &Dictionary, k: &[u8]) -> bool {
    d.get(k).ok().and_then(|o| stream(doc, o)).is_some()
}

/// Reads OS/2.fsType straight from the table directory (ttf-parser exposes it only as flags).
fn os2_fstype(b: &[u8]) -> Option<u16> {
    let n = u16::from_be_bytes([*b.get(4)?, *b.get(5)?]) as usize;
    for i in 0..n {
        let r = 12 + i * 16;
        if b.get(r..r + 4)? == b"OS/2" {
            let off = u32::from_be_bytes(b.get(r + 8..r + 12)?.try_into().ok()?) as usize;
            return Some(u16::from_be_bytes([*b.get(off + 8)?, *b.get(off + 9)?]));
        }
    }
    None
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn to_unicode_ranges_and_chars() {
        let cmap = b"1 begincodespacerange <0000> <FFFF> endcodespacerange\n2 beginbfchar\n<0003> <0020>\n<0024> <0928>\nendbfchar\n1 beginbfrange\n<0010> <0012> <0041>\nendbfrange\n1 beginbfrange\n<0020> <0021> [<0915094D> <0937>]\nendbfrange";
        let m = to_unicode(cmap);
        assert_eq!(m[&3], " ");
        assert_eq!(m[&0x24], "न");
        assert_eq!(m[&0x12], "C");
        assert_eq!(m[&0x20], "क्");
        assert_eq!(codespace(cmap), vec![(2, vec![0, 0], vec![0xff, 0xff])]);
    }

    #[test]
    fn fstype_levels() {
        assert_eq!(rights(0).0, "Installable");
        assert!(rights(2).1);
        assert_eq!(rights(4).0, "Preview & Print");
        assert_eq!(rights(0x0108).0, "Editable, no subsetting");
    }

    #[test]
    fn code_splitting() {
        let f = Font {
            code_ranges: vec![
                (1, vec![0], vec![0x80]),
                (2, vec![0x81, 0x40], vec![0xfe, 0xfe]),
            ],
            ..Default::default()
        };
        assert_eq!(f.codes(&[0x41, 0x81, 0x50, 0x42]), vec![0x41, 0x8150, 0x42]);
    }
}
