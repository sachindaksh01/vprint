//! VDP fonts: the 14 standard faces (no file needed, ASCII text) and real TrueType faces
//! found on the machine — embedded, shaped with HarfBuzz (rustybuzz) so Hindi / Indic
//! conjuncts and matras come out right, and `₹`, accents and any other script print too.

use std::collections::{BTreeMap, BTreeSet, HashMap};
use std::fs::File;
use std::io::{Read, Seek, SeekFrom};
use std::path::{Path, PathBuf};
use std::sync::{Arc, Mutex, OnceLock};

use lopdf::{Dictionary, Document, Object, ObjectId, Stream, StringFormat};

// ───────────────────────── the standard fonts ─────────────────────────

const HELV: [u16; 95] = [
    278, 278, 355, 556, 556, 889, 667, 191, 333, 333, 389, 584, 278, 333, 278, 278, 556, 556, 556, 556, 556, 556, 556, 556, 556, 556, 278, 278, 584, 584, 584,
    556, 1015, 667, 667, 722, 722, 667, 611, 778, 722, 278, 500, 667, 556, 833, 722, 778, 667, 778, 722, 667, 611, 722, 667, 944, 667, 667, 611, 278, 278, 278,
    469, 556, 333, 556, 556, 500, 556, 556, 278, 556, 556, 222, 222, 500, 222, 833, 556, 556, 556, 556, 333, 500, 278, 556, 500, 722, 500, 500, 500, 334, 260,
    334, 584,
];
const HELV_B: [u16; 95] = [
    278, 333, 474, 556, 556, 889, 722, 238, 333, 333, 389, 584, 278, 333, 278, 278, 556, 556, 556, 556, 556, 556, 556, 556, 556, 556, 333, 333, 584, 584, 584,
    611, 975, 722, 722, 722, 722, 667, 611, 778, 722, 278, 556, 722, 611, 833, 722, 778, 667, 778, 722, 667, 611, 722, 667, 944, 667, 667, 611, 333, 278, 333,
    584, 556, 333, 556, 611, 556, 611, 556, 333, 611, 611, 278, 278, 556, 278, 889, 611, 611, 611, 611, 389, 556, 333, 611, 556, 778, 556, 556, 500, 389, 280,
    389, 584,
];
const TIMES: [u16; 95] = [
    250, 333, 408, 500, 500, 833, 778, 180, 333, 333, 500, 564, 250, 333, 250, 278, 500, 500, 500, 500, 500, 500, 500, 500, 500, 500, 278, 278, 564, 564, 564,
    444, 921, 722, 667, 667, 722, 611, 556, 722, 722, 333, 389, 722, 611, 889, 722, 722, 556, 722, 667, 556, 611, 722, 722, 944, 722, 722, 611, 333, 278, 333,
    469, 500, 333, 444, 500, 444, 500, 444, 333, 500, 500, 278, 278, 500, 278, 778, 500, 500, 500, 500, 333, 389, 278, 500, 500, 722, 500, 500, 444, 480, 200,
    480, 541,
];

/// Width of one ASCII char in 1/1000 em for a standard face name ("Helvetica-Bold" …).
fn std_unit(face: &str, c: char) -> f64 {
    if face.starts_with("Courier") {
        return 600.0;
    }
    if !(' '..='~').contains(&c) {
        return 556.0;
    }
    let i = c as usize - 32;
    f64::from(if face.starts_with("Times") {
        let w = TIMES[i];
        if face.contains("Bold") { (f64::from(w) * 1.04) as u16 } else { w }
    } else if face.contains("Bold") {
        HELV_B[i]
    } else {
        HELV[i]
    })
}

/// (ascender, descender (<0), cap height) as fractions of the size.
pub fn std_metrics(face: &str) -> (f64, f64, f64) {
    if face.starts_with("Times") {
        (0.891, -0.216, 0.662)
    } else if face.starts_with("Courier") {
        (0.629, -0.157, 0.562)
    } else {
        (0.931, -0.225, 0.718)
    }
}

pub fn std_name(family: &str, bold: bool, italic: bool) -> &'static str {
    match (family, bold, italic) {
        ("times", false, false) => "Times-Roman",
        ("times", true, false) => "Times-Bold",
        ("times", false, true) => "Times-Italic",
        ("times", true, true) => "Times-BoldItalic",
        ("courier", false, false) => "Courier",
        ("courier", true, false) => "Courier-Bold",
        ("courier", false, true) => "Courier-Oblique",
        ("courier", true, true) => "Courier-BoldOblique",
        (_, false, false) => "Helvetica",
        (_, true, false) => "Helvetica-Bold",
        (_, false, true) => "Helvetica-Oblique",
        (_, true, true) => "Helvetica-BoldOblique",
    }
}

fn std_family(name: &str) -> Option<&'static str> {
    match name.trim().to_lowercase().as_str() {
        "" | "helv" | "helvetica" | "arial" | "sans" | "sans-serif" => Some("helvetica"),
        "times" | "times new roman" | "times-roman" | "serif" => Some("times"),
        "courier" | "courier new" | "mono" | "monospace" => Some("courier"),
        _ => None,
    }
}

// ───────────────────────── system font index ─────────────────────────

#[derive(Debug, Clone)]
pub struct Entry {
    pub path: PathBuf,
    pub index: u32,
    pub family: String,
    pub bold: bool,
    pub italic: bool,
}

fn be16(b: &[u8], o: usize) -> u16 {
    b.get(o..o + 2).map_or(0, |s| u16::from_be_bytes([s[0], s[1]]))
}
fn be32(b: &[u8], o: usize) -> u32 {
    b.get(o..o + 4).map_or(0, |s| u32::from_be_bytes([s[0], s[1], s[2], s[3]]))
}

type Tables = Vec<([u8; 4], u32, u32)>; // tag, offset, length

fn read_at(f: &mut File, off: u64, len: usize) -> Option<Vec<u8>> {
    f.seek(SeekFrom::Start(off)).ok()?;
    let mut v = vec![0u8; len];
    f.read_exact(&mut v).ok()?;
    Some(v)
}

/// Table directory of the font starting at `base` in the file.
fn directory(f: &mut File, base: u64) -> Option<Tables> {
    let head = read_at(f, base, 12)?;
    let n = be16(&head, 4) as usize;
    if n == 0 || n > 64 {
        return None;
    }
    let recs = read_at(f, base + 12, 16 * n)?;
    Some((0..n).map(|i| ([recs[16 * i], recs[16 * i + 1], recs[16 * i + 2], recs[16 * i + 3]], be32(&recs, 16 * i + 8), be32(&recs, 16 * i + 12))).collect())
}

/// The faces of one font file: (index, base offset).
fn faces_of(f: &mut File) -> Vec<(u32, u64)> {
    let Some(head) = read_at(f, 0, 12) else { return vec![] };
    if &head[0..4] == b"ttcf" {
        let n = be32(&head, 8).min(64) as usize;
        let Some(offs) = read_at(f, 12, 4 * n) else { return vec![] };
        (0..n).map(|i| (i as u32, u64::from(be32(&offs, 4 * i)))).collect()
    } else {
        vec![(0, 0)]
    }
}

fn entry_of(f: &mut File, path: &Path, index: u32, base: u64) -> Option<Entry> {
    let dir = directory(f, base)?;
    let find = |tag: &[u8; 4]| dir.iter().find(|t| &t.0 == tag).map(|t| (u64::from(t.1), t.2 as usize));
    if find(b"glyf").is_none() {
        return None; // CFF-outline fonts are not embedded here
    }
    let (no, nl) = find(b"name")?;
    let name_data = read_at(f, no, nl.min(1 << 20))?;
    let names = ttf_parser::name::Table::parse(&name_data)?;
    let mut family = String::new();
    let mut sub = String::new();
    for n in names.names {
        if !n.is_unicode() {
            continue;
        }
        match n.name_id {
            16 => family = n.to_string().unwrap_or_default(),
            1 if family.is_empty() => family = n.to_string().unwrap_or_default(),
            17 => sub = n.to_string().unwrap_or_default(),
            2 if sub.is_empty() => sub = n.to_string().unwrap_or_default(),
            _ => {}
        }
    }
    // prefer the plain family names (16 above can be set after 1: re-read 1 only when 16 was missing)
    if family.is_empty() {
        return None;
    }
    let (mut weight, mut italic_bit) = (400u16, false);
    if let Some((oo, ol)) = find(b"OS/2")
        && ol >= 64
        && let Some(os) = read_at(f, oo, 64)
    {
        weight = be16(&os, 4);
        italic_bit = be16(&os, 62) & 1 == 1;
    }
    let s = sub.to_lowercase();
    Some(Entry {
        path: path.to_path_buf(),
        index,
        family: family.to_lowercase(),
        bold: weight >= 600 || s.contains("bold"),
        italic: italic_bit || s.contains("italic") || s.contains("oblique"),
    })
}

fn scan_file(path: &Path) -> Vec<Entry> {
    let mut out = Vec::new();
    let Ok(mut f) = File::open(path) else { return out };
    for (i, base) in faces_of(&mut f) {
        if let Some(e) = entry_of(&mut f, path, i, base) {
            out.push(e);
        }
    }
    out
}

fn font_dirs() -> Vec<PathBuf> {
    let mut v = Vec::new();
    if let Some(w) = std::env::var_os("WINDIR") {
        v.push(PathBuf::from(w).join("Fonts"));
    }
    if let Some(l) = std::env::var_os("LOCALAPPDATA") {
        v.push(PathBuf::from(l).join("Microsoft").join("Windows").join("Fonts"));
    }
    for d in ["/usr/share/fonts", "/usr/local/share/fonts", "/Library/Fonts", "/System/Library/Fonts"] {
        v.push(PathBuf::from(d));
    }
    if let Some(h) = std::env::var_os("HOME") {
        v.push(PathBuf::from(&h).join(".fonts"));
        v.push(PathBuf::from(&h).join("Library").join("Fonts"));
    }
    v
}

fn walk(dir: &Path, depth: u32, out: &mut Vec<PathBuf>) {
    let Ok(rd) = std::fs::read_dir(dir) else { return };
    for e in rd.flatten() {
        let p = e.path();
        if p.is_dir() {
            if depth < 3 {
                walk(&p, depth + 1, out);
            }
        } else if matches!(p.extension().and_then(|x| x.to_str()).map(str::to_lowercase).as_deref(), Some("ttf" | "ttc" | "otf")) {
            out.push(p);
        }
    }
}

static INDEX: OnceLock<Vec<Entry>> = OnceLock::new();

pub fn index() -> &'static [Entry] {
    INDEX.get_or_init(|| {
        let mut files = Vec::new();
        for d in font_dirs() {
            walk(&d, 0, &mut files);
        }
        files.iter().flat_map(|p| scan_file(p)).collect()
    })
}

/// Family names for the font drop-down (standard three first).
pub fn families() -> Vec<String> {
    let mut set = BTreeSet::new();
    for e in index() {
        if e.family.starts_with('@') {
            continue;
        }
        let mut c = e.family.chars();
        let name: String = match c.next() {
            Some(f) => f.to_uppercase().chain(c).collect(),
            None => continue,
        };
        set.insert(name);
    }
    let mut v = vec!["Helvetica".to_string(), "Times".to_string(), "Courier".to_string()];
    v.extend(set);
    v
}

// ───────────────────────── loading a face ─────────────────────────

pub struct Ttf {
    pub key: String,
    pub data: Vec<u8>,
}

static LOADED: OnceLock<Mutex<HashMap<(PathBuf, u32), Option<Arc<Ttf>>>>> = OnceLock::new();

/// A face as a standalone TrueType file (a collection's face is written out on its own).
pub fn load(e: &Entry) -> Option<Arc<Ttf>> {
    let cache = LOADED.get_or_init(Default::default);
    let key = (e.path.clone(), e.index);
    if let Ok(g) = cache.lock()
        && let Some(hit) = g.get(&key)
    {
        return hit.clone();
    }
    let made = (|| {
        let data = std::fs::read(&e.path).ok()?;
        let data = if data.get(0..4) == Some(b"ttcf") { extract_face(&data, e.index as usize)? } else { data };
        Some(Arc::new(Ttf { key: format!("{}#{}", e.path.display(), e.index), data }))
    })();
    if let Ok(mut g) = cache.lock() {
        g.insert(key, made.clone());
    }
    made
}

fn extract_face(data: &[u8], index: usize) -> Option<Vec<u8>> {
    let n = be32(data, 8) as usize;
    if index >= n {
        return None;
    }
    let off = be32(data, 12 + 4 * index) as usize;
    let num = be16(data, off + 4) as usize;
    let mut pos = 12 + 16 * num;
    let mut records = Vec::new();
    let mut tables = Vec::new();
    for t in 0..num {
        let r = off + 12 + 16 * t;
        let (tag, csum, toff, tlen) = (data.get(r..r + 4)?, be32(data, r + 4), be32(data, r + 8) as usize, be32(data, r + 12) as usize);
        records.extend_from_slice(tag);
        records.extend_from_slice(&csum.to_be_bytes());
        records.extend_from_slice(&(pos as u32).to_be_bytes());
        records.extend_from_slice(&(tlen as u32).to_be_bytes());
        let pad = (4 - tlen % 4) % 4;
        tables.extend_from_slice(data.get(toff..toff + tlen)?);
        tables.extend(std::iter::repeat_n(0u8, pad));
        pos += tlen + pad;
    }
    let mut out = data.get(off..off + 12)?.to_vec();
    out.extend(records);
    out.extend(tables);
    Some(out)
}

// ───────────────────────── choosing a face for a field ─────────────────────────

#[derive(Clone)]
pub enum Face {
    /// A standard PDF face ("Helvetica-Bold" …); ASCII only.
    Std(&'static str),
    /// A TrueType face; the flag is "thicken it" (bold asked, only a regular face exists).
    Ttf(Arc<Ttf>, bool),
}

fn best(family: &str, bold: bool, italic: bool) -> Option<(Entry, bool)> {
    let mut cands: Vec<&Entry> = index().iter().filter(|e| e.family == family).collect();
    if cands.is_empty() {
        return None;
    }
    cands.sort_by_key(|e| (u8::from(e.bold != bold) * 2 + u8::from(e.italic != italic), e.path.clone(), e.index));
    let e = cands[0].clone();
    let fake = bold && !e.bold;
    Some((e, fake))
}

fn fallback_chain(text: &str) -> &'static [&'static str] {
    if text.chars().any(|c| ('\u{0900}'..='\u{0DFF}').contains(&c)) {
        &["nirmala ui", "mangal", "kokila", "utsaah", "aparajita", "segoe ui", "noto sans devanagari", "dejavu sans", "arial unicode ms"]
    } else {
        &["segoe ui", "arial", "dejavu sans", "liberation sans", "noto sans", "helvetica neue", "nirmala ui"]
    }
}

/// The face for `font` (a family name, a path to a .ttf/.ttc, or Helvetica / Times / Courier).
pub fn resolve(font: &str, bold: bool, italic: bool, text: &str) -> Face {
    let ascii = text.is_ascii();
    let fam = std_family(font);
    let want = font.trim().to_lowercase();
    // a font file named by path
    let p = Path::new(font.trim());
    if !font.trim().is_empty() && p.is_file() {
        let mut es = scan_file(p);
        es.sort_by_key(|e| u8::from(e.bold != bold) * 2 + u8::from(e.italic != italic));
        if let Some(e) = es.first()
            && let Some(t) = load(e)
        {
            return Face::Ttf(t, bold && !e.bold);
        }
    }
    if let Some(f) = fam
        && ascii
    {
        return Face::Std(std_name(f, bold, italic));
    }
    if fam.is_none()
        && let Some((e, fake)) = best(&want, bold, italic)
        && let Some(t) = load(&e)
    {
        return Face::Ttf(t, fake);
    }
    if !ascii {
        for name in fallback_chain(text) {
            if let Some((e, fake)) = best(name, bold, italic)
                && let Some(t) = load(&e)
            {
                return Face::Ttf(t, fake);
            }
        }
    }
    Face::Std(std_name(fam.unwrap_or("helvetica"), bold, italic))
}

// ───────────────────────── shaping + measuring ─────────────────────────

#[derive(Clone, Copy)]
pub struct Glyph {
    pub gid: u16,
    pub adv: i32,
    pub dx: i32,
    pub dy: i32,
}

pub struct Shaped {
    pub glyphs: Vec<Glyph>,
    pub width: i32,
    pub upem: f64,
}

pub fn shape(t: &Ttf, text: &str) -> Shaped {
    let upem = ttf_parser::Face::parse(&t.data, 0).map_or(1000.0, |f| f64::from(f.units_per_em()));
    let Some(face) = rustybuzz::Face::from_slice(&t.data, 0) else {
        return Shaped { glyphs: vec![], width: 0, upem };
    };
    let mut buf = rustybuzz::UnicodeBuffer::new();
    buf.push_str(text);
    buf.guess_segment_properties();
    let out = rustybuzz::shape(&face, &[], buf);
    let mut width = 0;
    let glyphs: Vec<Glyph> = out
        .glyph_infos()
        .iter()
        .zip(out.glyph_positions())
        .map(|(i, p)| {
            width += p.x_advance;
            Glyph { gid: i.glyph_id as u16, adv: p.x_advance, dx: p.x_offset, dy: p.y_offset }
        })
        .collect();
    Shaped { glyphs, width, upem }
}

/// What the layout needs to know about a face.
pub struct Metrics {
    pub asc: f64,
    pub desc: f64,
    pub cap: f64,
}

impl Face {
    pub fn metrics(&self) -> Metrics {
        match self {
            Face::Std(n) => {
                let (asc, desc, cap) = std_metrics(n);
                Metrics { asc, desc, cap }
            }
            Face::Ttf(t, _) => {
                let Ok(f) = ttf_parser::Face::parse(&t.data, 0) else { return Metrics { asc: 0.95, desc: -0.25, cap: 0.72 } };
                let u = f64::from(f.units_per_em());
                let cap = f.capital_height().map(|c| f64::from(c) / u).filter(|c| (0.3..1.1).contains(c)).unwrap_or(0.72);
                let asc = (f64::from(f.ascender()) / u).clamp(0.4, 1.6);
                let desc = (f64::from(f.descender()) / u).clamp(-0.8, 0.0);
                Metrics { asc, desc, cap }
            }
        }
    }

    /// Width of one line of text at `size` pt.
    pub fn width(&self, text: &str, size: f64) -> f64 {
        match self {
            Face::Std(n) => text.chars().map(|c| std_unit(n, c)).sum::<f64>() * size / 1000.0,
            Face::Ttf(t, _) => {
                let s = shape(t, text);
                f64::from(s.width) / s.upem * size
            }
        }
    }
}

// ───────────────────────── embedding in the PDF ─────────────────────────

struct Emb {
    cid: ObjectId,
    ttf: Arc<Ttf>,
    used: BTreeSet<u16>,
    name: String,
}

/// TrueType faces written into one PDF (each file once), with the glyphs the pages really use.
#[derive(Default)]
pub struct Embedder {
    fonts: BTreeMap<String, usize>,
    list: Vec<Emb>,
    type0: Vec<ObjectId>,
}

fn name(s: &str) -> Object {
    Object::Name(s.as_bytes().to_vec())
}

impl Embedder {
    /// Resource name + object id of the Type0 font; registers it on first use.
    pub fn use_face(&mut self, doc: &mut Document, t: &Arc<Ttf>) -> (String, ObjectId) {
        if let Some(&i) = self.fonts.get(&t.key) {
            return (self.list[i].name.clone(), self.type0[i]);
        }
        let n = self.list.len() + 1;
        let res_name = format!("FT{n}");
        let face = ttf_parser::Face::parse(&t.data, 0).ok();
        let (upem, bbox, asc, desc, cap, italic) = face.as_ref().map_or((1000.0, [0.0, -250.0, 1000.0, 900.0], 900.0, -250.0, 700.0, 0.0), |f| {
            let u = f64::from(f.units_per_em());
            let b = f.global_bounding_box();
            let k = 1000.0 / u;
            ([u][0], [f64::from(b.x_min) * k, f64::from(b.y_min) * k, f64::from(b.x_max) * k, f64::from(b.y_max) * k], f64::from(f.ascender()) * k, f64::from(f.descender()) * k, f.capital_height().map_or(700.0, |c| f64::from(c) * k), f64::from(f.italic_angle()))
        });
        let _ = upem;
        let mut ff = Stream::new(Dictionary::new(), t.data.clone());
        ff.dict.set("Length1", Object::Integer(t.data.len() as i64));
        let _ = ff.compress();
        let ff_id = doc.add_object(Object::Stream(ff));
        let ps = format!("VPrint{n}");
        let mut d = Dictionary::new();
        d.set("Type", name("FontDescriptor"));
        d.set("FontName", name(&ps));
        d.set("Flags", Object::Integer(4));
        d.set("FontBBox", Object::Array(bbox.iter().map(|&v| Object::Real(v as f32)).collect()));
        d.set("ItalicAngle", Object::Real(italic as f32));
        d.set("Ascent", Object::Real(asc as f32));
        d.set("Descent", Object::Real(desc as f32));
        d.set("CapHeight", Object::Real(cap as f32));
        d.set("StemV", Object::Integer(80));
        d.set("FontFile2", Object::Reference(ff_id));
        let desc_id = doc.add_object(Object::Dictionary(d));
        let mut cid = Dictionary::new();
        cid.set("Type", name("Font"));
        cid.set("Subtype", name("CIDFontType2"));
        cid.set("BaseFont", name(&ps));
        let mut si = Dictionary::new();
        si.set("Registry", Object::string_literal("Adobe"));
        si.set("Ordering", Object::string_literal("Identity"));
        si.set("Supplement", Object::Integer(0));
        cid.set("CIDSystemInfo", Object::Dictionary(si));
        cid.set("FontDescriptor", Object::Reference(desc_id));
        cid.set("CIDToGIDMap", name("Identity"));
        cid.set("DW", Object::Integer(1000));
        let cid_id = doc.add_object(Object::Dictionary(cid));
        let mut t0 = Dictionary::new();
        t0.set("Type", name("Font"));
        t0.set("Subtype", name("Type0"));
        t0.set("BaseFont", name(&ps));
        t0.set("Encoding", name("Identity-H"));
        t0.set("DescendantFonts", Object::Array(vec![Object::Reference(cid_id)]));
        let t0_id = doc.add_object(Object::Dictionary(t0));
        self.fonts.insert(t.key.clone(), self.list.len());
        self.list.push(Emb { cid: cid_id, ttf: t.clone(), used: BTreeSet::new(), name: res_name.clone() });
        self.type0.push(t0_id);
        (res_name, t0_id)
    }

    fn mark(&mut self, key: &str, gids: impl Iterator<Item = u16>) {
        if let Some(&i) = self.fonts.get(key) {
            self.list[i].used.extend(gids);
        }
    }

    /// Writes the glyph widths (W array) of every embedded face.
    pub fn finish(&self, doc: &mut Document) {
        for e in &self.list {
            let Ok(face) = ttf_parser::Face::parse(&e.ttf.data, 0) else { continue };
            let u = f64::from(face.units_per_em());
            let mut w = Vec::new();
            for &g in &e.used {
                let adv = face.glyph_hor_advance(ttf_parser::GlyphId(g)).map_or(0.0, f64::from);
                w.push(Object::Integer(i64::from(g)));
                w.push(Object::Array(vec![Object::Integer((adv * 1000.0 / u).round() as i64)]));
            }
            if let Some(Object::Dictionary(d)) = doc.objects.get_mut(&e.cid) {
                d.set("W", Object::Array(w));
            }
        }
    }
}

/// PDF operators for one shaped line at (x, y) — `x`/`y` in the field's local frame.
pub fn show_ttf(ops: &mut Vec<lopdf::content::Operation>, emb: &mut Embedder, res: &str, key: &str, t: &Ttf, line: &str, size: f64, x: f64, y: f64, fake_bold: bool) {
    use lopdf::content::Operation;
    let sh = shape(t, line);
    if sh.glyphs.is_empty() {
        return;
    }
    emb.mark(key, sh.glyphs.iter().map(|g| g.gid));
    let face = ttf_parser::Face::parse(&t.data, 0).ok();
    let real = |v: f64| Object::Real(v as f32);
    ops.push(Operation::new("BT", vec![]));
    ops.push(Operation::new("Tf", vec![name(res), real(size)]));
    if fake_bold {
        ops.push(Operation::new("Tr", vec![Object::Integer(2)]));
        ops.push(Operation::new("w", vec![real(size * 0.028)]));
    }
    let offsets = sh.glyphs.iter().any(|g| g.dx != 0 || g.dy != 0);
    if offsets {
        let mut pen = x;
        for g in &sh.glyphs {
            ops.push(Operation::new("Tm", vec![real(1.0), real(0.0), real(0.0), real(1.0), real(pen + f64::from(g.dx) / sh.upem * size), real(y + f64::from(g.dy) / sh.upem * size)]));
            ops.push(Operation::new("Tj", vec![Object::String(g.gid.to_be_bytes().to_vec(), StringFormat::Hexadecimal)]));
            pen += f64::from(g.adv) / sh.upem * size;
        }
    } else {
        ops.push(Operation::new("Td", vec![real(x), real(y)]));
        let mut arr: Vec<Object> = Vec::new();
        let mut run: Vec<u8> = Vec::new();
        for g in &sh.glyphs {
            run.extend_from_slice(&g.gid.to_be_bytes());
            let dflt = face.as_ref().and_then(|f| f.glyph_hor_advance(ttf_parser::GlyphId(g.gid))).map_or(g.adv, i32::from);
            let diff = (f64::from(g.adv - dflt) * 1000.0 / sh.upem).round() as i64;
            if diff != 0 {
                arr.push(Object::String(std::mem::take(&mut run), StringFormat::Hexadecimal));
                arr.push(Object::Integer(-diff));
            }
        }
        if !run.is_empty() {
            arr.push(Object::String(run, StringFormat::Hexadecimal));
        }
        ops.push(Operation::new("TJ", vec![Object::Array(arr)]));
    }
    if fake_bold {
        ops.push(Operation::new("Tr", vec![Object::Integer(0)]));
    }
    ops.push(Operation::new("ET", vec![]));
}
