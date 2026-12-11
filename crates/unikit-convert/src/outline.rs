//! Text to curves, in Rust. Every shown glyph is replaced by its outline as a vector path, at
//! the same place, size and colour, with the same fill / stroke / clip mode. Everything that
//! is not text is copied byte for byte. No external program is used.
//!
//! Glyph shapes come from the fonts embedded in the PDF: TrueType, OpenType, CFF (bare or
//! CID-keyed) and Type 1. Type 3 glyphs (already drawings) are drawn from their own glyph
//! procedures. A font that is not embedded is taken from the fonts installed in Windows only
//! when substitution is allowed, and is always reported.

use std::cell::RefCell;
use std::collections::{BTreeSet, HashMap, HashSet};
use std::path::{Path, PathBuf};
use std::rc::Rc;
use std::sync::OnceLock;
use std::sync::atomic::{AtomicBool, Ordering};

use lopdf::{Dictionary, Document, Object, ObjectId, Stream};
use serde::Serialize;

use crate::content;
use crate::fonts::Font;
use crate::pdf::{self, M, deref, dict, get, get_nums, mul, sub};
use crate::type1::{Seg, Type1};
use crate::{Error, Result};

#[derive(Debug, Clone, Serialize, Default)]
#[serde(rename_all = "camelCase")]
pub struct OutlineLog {
    pub glyphs: usize,
    pub fonts: usize,
    /// "Font → installed font file" for fonts that were not embedded.
    pub substituted: Vec<String>,
    /// Fonts with no shapes available (not embedded, nothing installed, or substitution off).
    pub missing: Vec<String>,
    /// Glyphs the font program did not have (left out, reported).
    pub missing_glyphs: usize,
    pub notes: Vec<String>,
}

/* ───────── encodings ───────── */

const ASCII: &str = "space exclam quotedbl numbersign dollar percent ampersand quotesingle parenleft parenright asterisk plus comma hyphen period slash zero one two three four five six seven eight nine colon semicolon less equal greater question at A B C D E F G H I J K L M N O P Q R S T U V W X Y Z bracketleft backslash bracketright asciicircum underscore grave a b c d e f g h i j k l m n o p q r s t u v w x y z braceleft bar braceright asciitilde";
const WIN_HIGH: &str = "Euro bullet quotesinglbase florin quotedblbase ellipsis dagger daggerdbl circumflex perthousand Scaron guilsinglleft OE bullet Zcaron bullet bullet quoteleft quoteright quotedblleft quotedblright bullet endash emdash tilde trademark scaron guilsinglright oe bullet zcaron Ydieresis space exclamdown cent sterling currency yen brokenbar section dieresis copyright ordfeminine guillemotleft logicalnot hyphen registered macron degree plusminus twosuperior threesuperior acute mu paragraph periodcentered cedilla onesuperior ordmasculine guillemotright onequarter onehalf threequarters questiondown Agrave Aacute Acircumflex Atilde Adieresis Aring AE Ccedilla Egrave Eacute Ecircumflex Edieresis Igrave Iacute Icircumflex Idieresis Eth Ntilde Ograve Oacute Ocircumflex Otilde Odieresis multiply Oslash Ugrave Uacute Ucircumflex Udieresis Yacute Thorn germandbls agrave aacute acircumflex atilde adieresis aring ae ccedilla egrave eacute ecircumflex edieresis igrave iacute icircumflex idieresis eth ntilde ograve oacute ocircumflex otilde odieresis divide oslash ugrave uacute ucircumflex udieresis yacute thorn ydieresis";
const CP1252: [u16; 32] = [
    0x20AC, 0x2022, 0x201A, 0x0192, 0x201E, 0x2026, 0x2020, 0x2021, 0x02C6, 0x2030, 0x0160, 0x2039, 0x0152, 0x2022, 0x017D, 0x2022, 0x2022, 0x2018, 0x2019, 0x201C, 0x201D, 0x2022, 0x2013, 0x2014, 0x02DC, 0x2122, 0x0161, 0x203A, 0x0153, 0x2022, 0x017E, 0x0178,
];
const STD_HIGH: &[(u8, &str)] = &[
    (0xA1, "exclamdown"), (0xA2, "cent"), (0xA3, "sterling"), (0xA4, "fraction"), (0xA5, "yen"), (0xA6, "florin"), (0xA7, "section"), (0xA8, "currency"), (0xA9, "quotesingle"), (0xAA, "quotedblleft"), (0xAB, "guillemotleft"), (0xAC, "guilsinglleft"), (0xAD, "guilsinglright"), (0xAE, "fi"), (0xAF, "fl"), (0xB1, "endash"), (0xB2, "dagger"), (0xB3, "daggerdbl"), (0xB4, "periodcentered"), (0xB6, "paragraph"), (0xB7, "bullet"), (0xB8, "quotesinglbase"), (0xB9, "quotedblbase"), (0xBA, "quotedblright"), (0xBB, "guillemotright"), (0xBC, "ellipsis"), (0xBD, "perthousand"), (0xBF, "questiondown"), (0xC1, "grave"), (0xC2, "acute"), (0xC3, "circumflex"), (0xC4, "tilde"), (0xC5, "macron"), (0xC6, "breve"), (0xC7, "dotaccent"), (0xC8, "dieresis"), (0xCA, "ring"), (0xCB, "cedilla"), (0xCD, "hungarumlaut"), (0xCE, "ogonek"), (0xCF, "caron"), (0xD0, "emdash"), (0xE1, "AE"), (0xE3, "ordfeminine"), (0xE8, "Lslash"), (0xE9, "Oslash"), (0xEA, "OE"), (0xEB, "ordmasculine"), (0xF1, "ae"), (0xF5, "dotlessi"), (0xF8, "lslash"), (0xF9, "oslash"), (0xFA, "oe"), (0xFB, "germandbls"),
];
const EXTRA_NAMES: &[(&str, u32)] = &[("fi", 0xFB01), ("fl", 0xFB02), ("fraction", 0x2044), ("dotlessi", 0x131), ("Lslash", 0x141), ("lslash", 0x142), ("breve", 0x2D8), ("dotaccent", 0x2D9), ("ring", 0x2DA), ("ogonek", 0x2DB), ("hungarumlaut", 0x2DD), ("caron", 0x2C7), ("minus", 0x2212), ("nbspace", 0xA0), ("sfthyphen", 0xAD), ("Delta", 0x394), ("Omega", 0x3A9), ("mu", 0xB5), ("pi", 0x3C0), ("quoteleft", 0x2018), ("quoteright", 0x2019)];

/// Standard encoding: code → glyph name.
pub fn standard_name(c: u8) -> Option<&'static str> {
    match c {
        0x27 => Some("quoteright"),
        0x60 => Some("quoteleft"),
        0x20..=0x7E => ASCII.split(' ').nth((c - 0x20) as usize),
        _ => STD_HIGH.iter().find(|(k, _)| *k == c).map(|(_, n)| *n),
    }
}

/// WinAnsi encoding: code → glyph name.
fn win_name(c: u8) -> Option<&'static str> {
    match c {
        0x20..=0x7E => ASCII.split(' ').nth((c - 0x20) as usize),
        0x80..=0xFF => WIN_HIGH.split(' ').nth((c - 0x80) as usize),
        _ => None,
    }
}

fn win_unicode(c: u8) -> u32 {
    match c {
        0x80..=0x9F => CP1252[(c - 0x80) as usize] as u32,
        _ => c as u32,
    }
}

fn name_unicode(n: &str) -> Option<char> {
    static MAP: OnceLock<HashMap<&'static str, u32>> = OnceLock::new();
    let m = MAP.get_or_init(|| {
        let mut m = HashMap::new();
        for c in (0x20u8..=0x7E).chain(0x80..=0xFF) {
            if let Some(n) = win_name(c) {
                m.entry(n).or_insert(win_unicode(c));
            }
        }
        for (n, u) in EXTRA_NAMES {
            m.insert(*n, *u);
        }
        m
    });
    if let Some(u) = m.get(n) {
        return char::from_u32(*u);
    }
    let base = n.split('.').next().unwrap_or(n);
    if base != n {
        return name_unicode(base);
    }
    let hex = n.strip_prefix("uni").or_else(|| n.strip_prefix('u'))?;
    u32::from_str_radix(&hex[..hex.len().min(6).min(if n.starts_with("uni") { 4 } else { 6 })], 16).ok().and_then(char::from_u32)
}

/* ───────── installed fonts ───────── */

fn key(s: &str) -> String {
    s.chars().filter(|c| c.is_ascii_alphanumeric()).collect::<String>().to_lowercase()
}

fn installed() -> &'static HashMap<String, PathBuf> {
    static MAP: OnceLock<HashMap<String, PathBuf>> = OnceLock::new();
    MAP.get_or_init(|| {
        let mut m = HashMap::new();
        let mut dirs = vec![PathBuf::from(std::env::var("WINDIR").unwrap_or_else(|_| r"C:\Windows".into())).join("Fonts")];
        if let Ok(l) = std::env::var("LOCALAPPDATA") {
            dirs.push(PathBuf::from(l).join(r"Microsoft\Windows\Fonts"));
        }
        for d in dirs {
            let Ok(rd) = std::fs::read_dir(&d) else { continue };
            for e in rd.flatten() {
                let p = e.path();
                let ext = p.extension().and_then(|x| x.to_str()).unwrap_or("").to_lowercase();
                if ext != "ttf" && ext != "otf" {
                    continue;
                }
                let Ok(data) = std::fs::read(&p) else { continue };
                let Ok(face) = ttf_parser::Face::parse(&data, 0) else { continue };
                for name in face.names() {
                    if matches!(name.name_id, ttf_parser::name_id::POST_SCRIPT_NAME | ttf_parser::name_id::FULL_NAME) {
                        if let Some(s) = name.to_string() {
                            m.entry(key(&s)).or_insert_with(|| p.clone());
                        }
                    }
                }
            }
        }
        m
    })
}

fn system_font(base: &str) -> Option<PathBuf> {
    let k = key(base);
    let m = installed();
    if let Some(p) = m.get(&k) {
        return Some(p.clone());
    }
    let std14 = [
        ("helveticaboldoblique", "arialbolditalicmt"), ("helveticabold", "arialboldmt"), ("helveticaoblique", "arialitalicmt"), ("helvetica", "arialmt"),
        ("timesbolditalic", "timesnewromanpsbolditalicmt"), ("timesbold", "timesnewromanpsboldmt"), ("timesitalic", "timesnewromanpsitalicmt"), ("timesroman", "timesnewromanpsmt"),
        ("courierboldoblique", "couriernewpsbolditalicmt"), ("courierbold", "couriernewpsboldmt"), ("courieroblique", "couriernewpsitalicmt"), ("courier", "couriernewpsmt"),
        ("symbol", "symbolmt"),
    ];
    for (a, b) in std14 {
        if k == a {
            return m.get(b).cloned();
        }
    }
    // "Arial,Bold" / "ArialMT" style names
    let k2 = k.trim_end_matches("mt").to_string();
    m.iter().find(|(n, _)| n.trim_end_matches("mt") == k2).map(|(_, p)| p.clone())
}

/* ───────── glyph sources ───────── */

enum Prog {
    /// TrueType or OpenType (sfnt).
    Face(Rc<Vec<u8>>),
    /// Bare CFF (Type1C / CIDFontType0C).
    Cff(Rc<Vec<u8>>),
    Type1(Rc<Type1>),
    Type3,
    None,
}

struct GFont {
    f: Font,
    prog: Prog,
    /// Glyph space → text space.
    fm: M,
    cid: bool,
    vertical: bool,
    /// code → CID for composite fonts (Identity when empty).
    cmap: HashMap<u32, u32>,
    cid_to_gid: Option<Vec<u16>>,
    /// Simple fonts: code → glyph name from the PDF encoding.
    names: HashMap<u32, String>,
    symbolic: bool,
    /// Type 3: code → glyph procedure (made into a form).
    procs: HashMap<u32, ObjectId>,
    cache: RefCell<HashMap<u32, Option<Rc<Vec<Seg>>>>>,
    cff_cid_gid: RefCell<Option<HashMap<u16, u16>>>,
    label: String,
    /// An installed font stands in: glyphs are found by Unicode.
    by_unicode: bool,
}

struct Builder {
    out: Vec<Seg>,
    s: f64,
    last: (f64, f64),
}

impl ttf_parser::OutlineBuilder for Builder {
    fn move_to(&mut self, x: f32, y: f32) {
        let p = (x as f64 * self.s, y as f64 * self.s);
        self.out.push(Seg::M(p.0, p.1));
        self.last = p;
    }
    fn line_to(&mut self, x: f32, y: f32) {
        let p = (x as f64 * self.s, y as f64 * self.s);
        self.out.push(Seg::L(p.0, p.1));
        self.last = p;
    }
    fn quad_to(&mut self, x1: f32, y1: f32, x: f32, y: f32) {
        let (q0, q1, q2) = (self.last, (x1 as f64 * self.s, y1 as f64 * self.s), (x as f64 * self.s, y as f64 * self.s));
        let c1 = (q0.0 + 2.0 / 3.0 * (q1.0 - q0.0), q0.1 + 2.0 / 3.0 * (q1.1 - q0.1));
        let c2 = (q2.0 + 2.0 / 3.0 * (q1.0 - q2.0), q2.1 + 2.0 / 3.0 * (q1.1 - q2.1));
        self.out.push(Seg::C(c1.0, c1.1, c2.0, c2.1, q2.0, q2.1));
        self.last = q2;
    }
    fn curve_to(&mut self, x1: f32, y1: f32, x2: f32, y2: f32, x: f32, y: f32) {
        let s = self.s;
        self.out.push(Seg::C(x1 as f64 * s, y1 as f64 * s, x2 as f64 * s, y2 as f64 * s, x as f64 * s, y as f64 * s));
        self.last = (x as f64 * s, y as f64 * s);
    }
    fn close(&mut self) {
        self.out.push(Seg::Z);
    }
}

fn face_outline(face: &ttf_parser::Face, gid: u16) -> Option<Vec<Seg>> {
    let mut b = Builder { out: Vec::new(), s: 1.0 / face.units_per_em().max(1) as f64, last: (0.0, 0.0) };
    face.outline_glyph(ttf_parser::GlyphId(gid), &mut b)?;
    Some(b.out)
}

fn cmap_lookup(face: &ttf_parser::Face, platform: ttf_parser::PlatformId, enc: u16, cp: u32) -> Option<u16> {
    let cmap = face.tables().cmap?;
    for st in cmap.subtables {
        if st.platform_id == platform && st.encoding_id == enc {
            if let Some(g) = st.glyph_index(cp) {
                if g.0 != 0 {
                    return Some(g.0);
                }
            }
        }
    }
    None
}

fn parse_cid_cmap(s: &[u8]) -> HashMap<u32, u32> {
    let mut m = HashMap::new();
    let text = String::from_utf8_lossy(s);
    let hex = |t: &str| u32::from_str_radix(t.trim_matches(|c| c == '<' || c == '>'), 16).ok();
    for sec in text.split("begincidrange").skip(1) {
        let body = sec.split("endcidrange").next().unwrap_or("");
        let t: Vec<&str> = body.split_whitespace().collect();
        for c in t.chunks(3) {
            if let [a, b, cid] = c {
                if let (Some(a), Some(b), Ok(cid)) = (hex(a), hex(b), cid.parse::<u32>()) {
                    for k in a..=b.min(a + 65535) {
                        m.insert(k, cid + (k - a));
                    }
                }
            }
        }
    }
    for sec in text.split("begincidchar").skip(1) {
        let body = sec.split("endcidchar").next().unwrap_or("");
        let t: Vec<&str> = body.split_whitespace().collect();
        for c in t.chunks(2) {
            if let [a, cid] = c {
                if let (Some(a), Ok(cid)) = (hex(a), cid.parse::<u32>()) {
                    m.insert(a, cid);
                }
            }
        }
    }
    m
}

fn font_file(doc: &Document, fd: &Dictionary) -> Option<(String, Vec<u8>, usize)> {
    for (k, kind) in [(b"FontFile2".as_slice(), "tt"), (b"FontFile3", "ff3"), (b"FontFile", "t1")] {
        if let Some(st) = fd.get(k).ok().and_then(|o| pdf::stream(doc, o)) {
            let data = pdf::content_bytes(st);
            if data.is_empty() {
                continue;
            }
            let sub = pdf::get_name(doc, &st.dict, b"Subtype").unwrap_or_default();
            let l1 = get(doc, &st.dict, b"Length1").and_then(|o| o.as_i64().ok()).unwrap_or(0) as usize;
            let kind = match (kind, sub.as_str()) {
                ("ff3", "OpenType") => "tt".to_string(),
                ("ff3", _) => "cff".to_string(),
                (k, _) => k.to_string(),
            };
            return Some((kind, data, l1));
        }
    }
    None
}

impl GFont {
    fn load(doc: &Document, o: &Object, allow_sub: bool, log: &mut OutlineLog) -> GFont {
        let f = Font::load(doc, o);
        let d = dict(doc, o).cloned().unwrap_or_default();
        let label = f.info.base_font.clone();
        let mut g = GFont {
            prog: Prog::None,
            fm: [1.0, 0.0, 0.0, 1.0, 0.0, 0.0],
            cid: f.info.subtype == "Type0",
            vertical: false,
            cmap: HashMap::new(),
            cid_to_gid: None,
            names: HashMap::new(),
            symbolic: f.info.flags & 4 != 0,
            procs: HashMap::new(),
            cache: RefCell::new(HashMap::new()),
            cff_cid_gid: RefCell::new(None),
            label: label.clone(),
            by_unicode: false,
            f,
        };
        // the descendant for composite fonts
        let desc = if g.cid {
            match get(doc, &d, b"Encoding") {
                Some(Object::Name(n)) => {
                    let n = String::from_utf8_lossy(n).to_string();
                    g.vertical = n.ends_with("-V");
                    if !n.starts_with("Identity") {
                        log.notes.push(format!("{label}: CMap {n} is read as Identity (codes = CIDs)"));
                    }
                }
                Some(o) => {
                    if let Some(st) = pdf::stream(doc, o) {
                        let b = pdf::content_bytes(st);
                        g.cmap = parse_cid_cmap(&b);
                        g.vertical = get(doc, &st.dict, b"WMode").and_then(|o| o.as_i64().ok()) == Some(1);
                    }
                }
                None => {}
            }
            get(doc, &d, b"DescendantFonts").and_then(|o| o.as_array().ok()).and_then(|a| a.first()).and_then(|o| dict(doc, o)).cloned()
        } else {
            None
        };
        let fdict = desc.clone().unwrap_or_else(|| d.clone());
        if let Some(cd) = &desc {
            if let Some(st) = cd.get(b"CIDToGIDMap").ok().and_then(|o| pdf::stream(doc, o)) {
                let b = pdf::content_bytes(st);
                g.cid_to_gid = Some(b.chunks(2).map(|p| u16::from_be_bytes([p[0], *p.get(1).unwrap_or(&0)])).collect());
            }
        }
        // simple font encoding names
        if !g.cid {
            let base = match get(doc, &d, b"Encoding") {
                Some(Object::Name(n)) => Some(String::from_utf8_lossy(n).to_string()),
                Some(o) => dict(doc, o).and_then(|e| pdf::get_name(doc, e, b"BaseEncoding")),
                None => None,
            };
            if let Some(b) = &base {
                for c in 0u8..=255 {
                    let n = match b.as_str() {
                        "StandardEncoding" => standard_name(c),
                        _ => win_name(c),
                    };
                    if let Some(n) = n {
                        g.names.insert(c as u32, n.to_string());
                    }
                }
            }
            for (k, n) in &g.f.simple_names {
                g.names.insert(*k, n.clone());
            }
        }
        if g.f.info.subtype == "Type3" {
            g.prog = Prog::Type3;
            let fm = get_nums(doc, &d, b"FontMatrix");
            if fm.len() == 6 {
                g.fm = [fm[0], fm[1], fm[2], fm[3], fm[4], fm[5]];
            }
            if let Some(cp) = sub(doc, &d, b"CharProcs") {
                for (code, n) in &g.f.simple_names {
                    if let Ok(Object::Reference(id)) = cp.get(n.as_bytes()) {
                        g.procs.insert(*code, *id);
                    }
                }
            }
            return g;
        }
        let fd = sub(doc, &fdict, b"FontDescriptor").cloned().unwrap_or_default();
        if let Some(fl) = get(doc, &fd, b"Flags").and_then(|o| o.as_i64().ok()) {
            g.symbolic = fl & 4 != 0;
        }
        match font_file(doc, &fd) {
            Some((kind, data, l1)) => match kind.as_str() {
                "tt" => g.prog = Prog::Face(Rc::new(data)),
                "cff" => {
                    if let Some(t) = ttf_parser::cff::Table::parse(&data) {
                        let m = t.matrix();
                        g.fm = [m.sx as f64, m.ky as f64, m.kx as f64, m.sy as f64, m.tx as f64, m.ty as f64];
                    }
                    g.prog = Prog::Cff(Rc::new(data));
                }
                _ => {
                    if let Some(t) = Type1::parse(&data, l1) {
                        g.fm = t.matrix;
                        g.prog = Prog::Type1(Rc::new(t));
                    }
                }
            },
            None => {
                if allow_sub {
                    match system_font(&g.f.info.name).and_then(|p| std::fs::read(&p).ok().map(|d| (p, d))) {
                        Some((p, data)) => {
                            log.substituted.push(format!("{} → {}", g.f.info.name, p.file_name().map(|n| n.to_string_lossy().to_string()).unwrap_or_default()));
                            g.symbolic = false;
                            g.by_unicode = true;
                            g.prog = Prog::Face(Rc::new(data));
                        }
                        None => log.missing.push(g.f.info.name.clone()),
                    }
                } else {
                    log.missing.push(g.f.info.name.clone());
                }
            }
        }
        g
    }

    fn gid_for_cid(&self, cid: u32) -> u16 {
        match &self.cid_to_gid {
            Some(v) => v.get(cid as usize).copied().unwrap_or(0),
            None => cid as u16,
        }
    }

    /// Glyph outline for a code, in text space (FontMatrix applied). `None` = no glyph.
    fn glyph(&self, code: u32) -> Option<Rc<Vec<Seg>>> {
        if let Some(c) = self.cache.borrow().get(&code) {
            return c.clone();
        }
        let segs = self.glyph_uncached(code).map(|v| {
            let m = self.fm;
            Rc::new(v.into_iter().map(|s| tr(s, &m)).collect::<Vec<Seg>>())
        });
        self.cache.borrow_mut().insert(code, segs.clone());
        segs
    }

    fn glyph_uncached(&self, code: u32) -> Option<Vec<Seg>> {
        let uni = || self.f.unicode(code).chars().next();
        match &self.prog {
            Prog::Face(data) => {
                let face = ttf_parser::Face::parse(data, 0).ok()?;
                let w = ttf_parser::PlatformId::Windows;
                let mac = ttf_parser::PlatformId::Macintosh;
                let gid = if self.cid {
                    let cid = self.cmap.get(&code).copied().unwrap_or(code);
                    if self.by_unicode {
                        uni().and_then(|c| face.glyph_index(c)).map(|g| g.0)?
                    } else {
                        self.gid_for_cid(cid)
                    }
                } else {
                    let by_name = self.names.get(&code);
                    let sym = || {
                        [code, 0xF000 | code, 0xF100 | code, 0xF200 | code].iter().find_map(|c| cmap_lookup(&face, w, 0, *c)).or_else(|| cmap_lookup(&face, mac, 0, code))
                    };
                    let by_uni = || {
                        by_name
                            .and_then(|n| name_unicode(n))
                            .or_else(uni)
                            .or_else(|| (code < 256).then(|| char::from_u32(win_unicode(code as u8))).flatten())
                            .and_then(|c| cmap_lookup(&face, w, 1, c as u32).or_else(|| cmap_lookup(&face, ttf_parser::PlatformId::Unicode, 3, c as u32)).or_else(|| face.glyph_index(c).map(|g| g.0)))
                    };
                    let by_post = || by_name.and_then(|n| face.glyph_index_by_name(n)).map(|g| g.0);
                    if self.symbolic { sym().or_else(by_uni).or_else(by_post) } else { by_uni().or_else(by_post).or_else(sym) }.unwrap_or(0)
                };
                if gid == 0 {
                    return None;
                }
                face_outline(&face, gid)
            }
            Prog::Cff(data) => {
                let t = ttf_parser::cff::Table::parse(data)?;
                let gid = if self.cid {
                    let cid = self.cmap.get(&code).copied().unwrap_or(code);
                    let mut cache = self.cff_cid_gid.borrow_mut();
                    let map = cache.get_or_insert_with(|| {
                        let mut m = HashMap::new();
                        for g in 0..t.number_of_glyphs() {
                            if let Some(c) = t.glyph_cid(ttf_parser::GlyphId(g)) {
                                m.insert(c, g);
                            }
                        }
                        m
                    });
                    if map.is_empty() { cid as u16 } else { *map.get(&(cid as u16))? }
                } else {
                    self.names.get(&code).and_then(|n| t.glyph_index_by_name(n)).or_else(|| t.glyph_index(code as u8)).map(|g| g.0)?
                };
                let mut b = Builder { out: Vec::new(), s: 1.0, last: (0.0, 0.0) };
                t.outline(ttf_parser::GlyphId(gid), &mut b).ok()?;
                Some(b.out)
            }
            Prog::Type1(t) => {
                let name = self.names.get(&code).cloned().or_else(|| if t.standard_encoding { standard_name(code as u8).map(str::to_string) } else { t.encoding.get(&(code as u8)).cloned() })?;
                t.glyph(&name)
            }
            Prog::Type3 | Prog::None => None,
        }
    }
}

fn tr(s: Seg, m: &M) -> Seg {
    let p = |x: f64, y: f64| pdf::apply(m, x, y);
    match s {
        Seg::M(x, y) => {
            let a = p(x, y);
            Seg::M(a.0, a.1)
        }
        Seg::L(x, y) => {
            let a = p(x, y);
            Seg::L(a.0, a.1)
        }
        Seg::C(a, b, c, d, e, f) => {
            let (x1, y1) = p(a, b);
            let (x2, y2) = p(c, d);
            let (x3, y3) = p(e, f);
            Seg::C(x1, y1, x2, y2, x3, y3)
        }
        Seg::Z => Seg::Z,
    }
}

fn num(out: &mut String, v: f64) {
    let s = format!("{v:.3}");
    let s = s.trim_end_matches('0').trim_end_matches('.');
    out.push_str(if s == "-0" { "0" } else { s });
}

fn write_path(out: &mut String, segs: &[Seg], m: &M) {
    for s in segs {
        match tr(*s, m) {
            Seg::M(x, y) => {
                num(out, x);
                out.push(' ');
                num(out, y);
                out.push_str(" m\n");
            }
            Seg::L(x, y) => {
                num(out, x);
                out.push(' ');
                num(out, y);
                out.push_str(" l\n");
            }
            Seg::C(a, b, c, d, e, f) => {
                for v in [a, b, c, d, e, f] {
                    num(out, v);
                    out.push(' ');
                }
                out.push_str("c\n");
            }
            Seg::Z => out.push_str("h\n"),
        }
    }
}

/* ───────── content conversion ───────── */

#[derive(Clone)]
struct TState {
    font: Option<Rc<GFont>>,
    size: f64,
    tc: f64,
    tw: f64,
    th: f64,
    tl: f64,
    rise: f64,
    tr: i64,
}

struct Cx<'a> {
    doc: &'a Document,
    allow_sub: bool,
    fonts: HashMap<Vec<u8>, Rc<GFont>>,
    log: OutlineLog,
    used: BTreeSet<String>,
}

impl Cx<'_> {
    fn font(&mut self, res: &Dictionary, name: &[u8]) -> Option<Rc<GFont>> {
        let fonts = sub(self.doc, res, b"Font")?;
        let o = fonts.get(name).ok()?;
        let k = match o {
            Object::Reference(id) => format!("{}:{}", id.0, id.1).into_bytes(),
            _ => [b"inline:".as_slice(), name].concat(),
        };
        if let Some(f) = self.fonts.get(&k) {
            return Some(f.clone());
        }
        let f = Rc::new(GFont::load(self.doc, o, self.allow_sub, &mut self.log));
        self.fonts.insert(k, f.clone());
        Some(f)
    }
}

/// Rewrites one content stream; returns the new bytes and the Type 3 glyph forms it now uses.
fn convert(cx: &mut Cx, bytes: &[u8], res: &Dictionary) -> (Vec<u8>, Vec<(String, ObjectId)>, bool) {
    let ops = content::parse(bytes);
    if !ops.iter().any(|o| matches!(o.name.as_str(), "Tj" | "TJ" | "'" | "\"")) {
        return (bytes.to_vec(), vec![], false);
    }
    let mut out = String::new();
    let mut raw: Vec<u8> = Vec::with_capacity(bytes.len());
    let mut forms: Vec<(String, ObjectId)> = Vec::new();
    let mut ts = TState { font: None, size: 0.0, tc: 0.0, tw: 0.0, th: 1.0, tl: 0.0, rise: 0.0, tr: 0 };
    let mut stack: Vec<TState> = Vec::new();
    let mut tm = pdf::ID;
    let mut tlm = pdf::ID;
    let mut clip = String::new();
    let flush = |out: &mut String, raw: &mut Vec<u8>| {
        raw.extend_from_slice(out.as_bytes());
        out.clear();
    };
    for op in &ops {
        let a = |k: usize| op.num(k);
        match op.name.as_str() {
            "BT" => {
                tm = pdf::ID;
                tlm = pdf::ID;
                clip.clear();
            }
            "ET" => {
                if !clip.is_empty() {
                    out.push_str(&clip);
                    out.push_str("W n\n");
                    clip.clear();
                }
            }
            "Tf" => {
                ts.size = a(1);
                ts.font = op.name_arg(0).and_then(|n| cx.font(res, n));
            }
            "Tc" => ts.tc = a(0),
            "Tw" => ts.tw = a(0),
            "Tz" => ts.th = a(0) / 100.0,
            "TL" => ts.tl = a(0),
            "Ts" => ts.rise = a(0),
            "Tr" => ts.tr = a(0) as i64,
            "Td" | "TD" => {
                if op.name == "TD" {
                    ts.tl = -a(1);
                }
                tlm = mul(&[1.0, 0.0, 0.0, 1.0, a(0), a(1)], &tlm);
                tm = tlm;
            }
            "Tm" => {
                tlm = [a(0), a(1), a(2), a(3), a(4), a(5)];
                tm = tlm;
            }
            "T*" => {
                tlm = mul(&[1.0, 0.0, 0.0, 1.0, 0.0, -ts.tl], &tlm);
                tm = tlm;
            }
            "Tj" | "TJ" | "'" | "\"" => {
                if op.name == "'" || op.name == "\"" {
                    if op.name == "\"" {
                        ts.tw = a(0);
                        ts.tc = a(1);
                    }
                    tlm = mul(&[1.0, 0.0, 0.0, 1.0, 0.0, -ts.tl], &tlm);
                    tm = tlm;
                }
                let items: Vec<Object> = match (op.name.as_str(), op.args.last()) {
                    ("TJ", Some(Object::Array(v))) => v.clone(),
                    (_, Some(o)) => vec![o.clone()],
                    _ => vec![],
                };
                show(cx, &items, &ts, &mut tm, &mut out, &mut clip, &mut forms);
            }
            "q" => {
                stack.push(ts.clone());
                out.push_str("q\n");
            }
            "Q" => {
                if let Some(s) = stack.pop() {
                    ts = s;
                }
                out.push_str("Q\n");
            }
            "gs" => {
                // an ExtGState may set the font
                if let Some(g) = op.name_arg(0).and_then(|n| sub(cx.doc, res, b"ExtGState").and_then(|e| e.get(n).ok()).and_then(|o| dict(cx.doc, o))) {
                    if let Some(Object::Array(fa)) = get(cx.doc, g, b"Font") {
                        if let (Some(fo), Some(sz)) = (fa.first(), fa.get(1).and_then(pdf::f)) {
                            let id = fo.as_reference().ok();
                            if let Some(id) = id {
                                let k = format!("{}:{}", id.0, id.1).into_bytes();
                                let f = match cx.fonts.get(&k) {
                                    Some(f) => f.clone(),
                                    None => {
                                        let f = Rc::new(GFont::load(cx.doc, fo, cx.allow_sub, &mut cx.log));
                                        cx.fonts.insert(k, f.clone());
                                        f
                                    }
                                };
                                ts.font = Some(f);
                                ts.size = sz;
                            }
                        }
                    }
                }
                flush(&mut out, &mut raw);
                raw.extend_from_slice(&bytes[op.start..op.end]);
                raw.push(b'\n');
            }
            _ => {
                flush(&mut out, &mut raw);
                raw.extend_from_slice(&bytes[op.start..op.end]);
                raw.push(b'\n');
            }
        }
    }
    flush(&mut out, &mut raw);
    (raw, forms, true)
}

#[allow(clippy::too_many_arguments)]
fn show(cx: &mut Cx, items: &[Object], ts: &TState, tm: &mut M, out: &mut String, clip: &mut String, forms: &mut Vec<(String, ObjectId)>) {
    let Some(font) = ts.font.clone() else { return };
    cx.used.insert(font.label.clone());
    let fs = ts.size;
    let mut path = String::new();
    let one_byte_space = !font.cid || font.f.code_ranges.iter().any(|(l, lo, hi)| *l == 1 && lo[0] <= 32 && hi[0] >= 32);
    for it in items {
        match it {
            Object::String(b, _) => {
                for c in font.f.codes(b) {
                    let w0 = font.f.width(c);
                    let word = if c == 32 && one_byte_space && (!font.cid || b.len() == 1) { ts.tw } else { 0.0 };
                    if font.vertical {
                        // default vertical metrics: origin at (w0/2, 0.88 em), advance 1 em down
                        let trm = mul(&mul(&[fs * ts.th, 0.0, 0.0, fs, 0.0, ts.rise], &[1.0, 0.0, 0.0, 1.0, -w0 / 2.0 * fs * ts.th, -0.88 * fs]), tm);
                        emit_glyph(cx, &font, c, &trm, ts, &mut path, out, forms);
                        let ty = -fs + ts.tc + word;
                        *tm = mul(&[1.0, 0.0, 0.0, 1.0, 0.0, ty], tm);
                    } else {
                        let trm = mul(&[fs * ts.th, 0.0, 0.0, fs, 0.0, ts.rise], tm);
                        emit_glyph(cx, &font, c, &trm, ts, &mut path, out, forms);
                        let tx = (w0 * fs + ts.tc + word) * ts.th;
                        *tm = mul(&[1.0, 0.0, 0.0, 1.0, tx, 0.0], tm);
                    }
                }
            }
            o => {
                if let Some(v) = pdf::f(o) {
                    if font.vertical {
                        *tm = mul(&[1.0, 0.0, 0.0, 1.0, 0.0, -v / 1000.0 * fs], tm);
                    } else {
                        *tm = mul(&[1.0, 0.0, 0.0, 1.0, -v / 1000.0 * fs * ts.th, 0.0], tm);
                    }
                }
            }
        }
    }
    if path.is_empty() {
        return;
    }
    let paint = match ts.tr {
        0 | 4 => Some("f"),
        1 | 5 => Some("S"),
        2 | 6 => Some("B"),
        _ => None,
    };
    if let Some(p) = paint {
        out.push_str(&path);
        out.push_str(p);
        out.push('\n');
    }
    if ts.tr >= 4 {
        clip.push_str(&path);
    }
}

#[allow(clippy::too_many_arguments)]
fn emit_glyph(cx: &mut Cx, font: &GFont, code: u32, trm: &M, ts: &TState, path: &mut String, out: &mut String, forms: &mut Vec<(String, ObjectId)>) {
    if ts.tr == 3 {
        cx.log.glyphs += 1;
        return;
    }
    if let Prog::Type3 = font.prog {
        if let Some(id) = font.procs.get(&code) {
            let name = format!("VpT3_{}_{}", id.0, id.1);
            if !forms.iter().any(|(n, _)| *n == name) {
                forms.push((name.clone(), *id));
            }
            let m = mul(&font.fm, trm);
            let mut s = String::from("q ");
            for v in m {
                num(&mut s, v);
                s.push(' ');
            }
            s.push_str(&format!("cm /{name} Do Q\n"));
            out.push_str(&s);
            cx.log.glyphs += 1;
        }
        return;
    }
    match font.glyph(code) {
        Some(g) => {
            write_path(path, &g, trm);
            cx.log.glyphs += 1;
        }
        None => {
            // a space or a glyph with no outline paints nothing; anything else is reported
            if !font.f.unicode(code).trim().is_empty() && !matches!(font.prog, Prog::None) {
                cx.log.missing_glyphs += 1;
            }
        }
    }
}

/* ───────── the whole document ───────── */

/// Type 3 glyph procedures become forms so they can be drawn with `Do`.
fn type3_forms(doc: &mut Document) {
    let mut todo: Vec<(ObjectId, [f64; 4], Option<Object>)> = Vec::new();
    for (_, o) in doc.objects.iter() {
        let Ok(d) = o.as_dict() else { continue };
        if !matches!(d.get(b"Subtype"), Ok(Object::Name(n)) if n == b"Type3") {
            continue;
        }
        let bb = get_nums(doc, d, b"FontBBox");
        let bb = if bb.len() == 4 && (bb[2] - bb[0]).abs() > 0.0 && (bb[3] - bb[1]).abs() > 0.0 { [bb[0], bb[1], bb[2], bb[3]] } else { [-1e5, -1e5, 1e5, 1e5] };
        let res = d.get(b"Resources").ok().cloned();
        if let Some(cp) = sub(doc, d, b"CharProcs") {
            for (_, v) in cp.iter() {
                if let Object::Reference(id) = v {
                    todo.push((*id, bb, res.clone()));
                }
            }
        }
    }
    for (id, bb, res) in todo {
        let Ok(Object::Stream(st)) = doc.get_object(id) else { continue };
        if st.dict.has(b"Subtype") {
            continue;
        }
        let body = pdf::content_bytes(st);
        let ops = content::parse(&body);
        let mut nb = Vec::new();
        for op in &ops {
            if matches!(op.name.as_str(), "d0" | "d1") {
                continue;
            }
            nb.extend_from_slice(&body[op.start..op.end]);
            nb.push(b'\n');
        }
        let mut d = Dictionary::new();
        d.set("Type", Object::Name(b"XObject".to_vec()));
        d.set("Subtype", Object::Name(b"Form".to_vec()));
        d.set("BBox", Object::Array(bb.iter().map(|v| Object::Real(*v as f32)).collect()));
        if let Some(r) = res {
            d.set("Resources", r);
        }
        let mut ns = Stream::new(d, nb);
        let _ = ns.compress();
        doc.objects.insert(id, Object::Stream(ns));
    }
}

/// Converts every content stream reachable from the pages.
pub fn outline(src: &Path, out: &Path, allow_sub: bool, cancel: &AtomicBool, on_page: &mut dyn FnMut(usize, usize)) -> Result<OutlineLog> {
    let mut doc = Document::load(src)?;
    type3_forms(&mut doc);
    let snapshot = doc.clone();
    let mut cx = Cx { doc: &snapshot, allow_sub, fonts: HashMap::new(), log: OutlineLog::default(), used: BTreeSet::new() };
    let pages: Vec<ObjectId> = snapshot.get_pages().values().copied().collect();
    let total = pages.len();
    let mut done: HashSet<ObjectId> = HashSet::new();
    let mut edits: Vec<(ObjectId, Vec<u8>, Option<Dictionary>)> = Vec::new();
    let mut page_edits: Vec<(ObjectId, Vec<u8>, Dictionary)> = Vec::new();
    for (n, pid) in pages.iter().enumerate() {
        on_page(n + 1, total);
        if cancel.load(Ordering::Relaxed) {
            return Err(Error::Cancelled);
        }
        let res = pdf::resources(&snapshot, *pid);
        let bytes = pdf::page_content(&snapshot, *pid);
        let (nb, forms, changed) = convert(&mut cx, &bytes, &res);
        let mut res2 = res.clone();
        if changed {
            add_forms(&mut res2, &forms);
            page_edits.push((*pid, nb, res2.clone()));
        }
        walk(&mut cx, &res, &mut done, &mut edits, 0);
        // annotation appearances
        if let Some(Object::Array(annots)) = snapshot.get_dictionary(*pid).ok().and_then(|d| d.get(b"Annots").ok()).map(|o| deref(&snapshot, o)) {
            for a in annots {
                let Some(ad) = dict(&snapshot, a) else { continue };
                let Some(ap) = sub(&snapshot, ad, b"AP") else { continue };
                let Ok(nrm) = ap.get(b"N") else { continue };
                let mut streams = Vec::new();
                match nrm {
                    Object::Reference(id) if pdf::stream(&snapshot, nrm).is_some() => streams.push(*id),
                    o => {
                        if let Some(d) = dict(&snapshot, o) {
                            for (_, v) in d.iter() {
                                if let Object::Reference(id) = v {
                                    streams.push(*id);
                                }
                            }
                        }
                    }
                }
                for id in streams {
                    form(&mut cx, id, &res, &mut done, &mut edits, 0);
                }
            }
        }
    }
    let log_fonts = cx.used.len();
    let mut log = std::mem::take(&mut cx.log);
    log.fonts = log_fonts;
    drop(cx);
    for (pid, nb, mut res) in page_edits {
        res.remove(b"Font");
        let mut st = Stream::new(Dictionary::new(), nb);
        let _ = st.compress();
        let cid = doc.add_object(st);
        if let Ok(pd) = doc.get_dictionary_mut(pid) {
            pd.set("Contents", Object::Reference(cid));
            pd.set("Resources", Object::Dictionary(res));
        }
    }
    for (id, nb, res) in edits {
        if let Ok(Object::Stream(st)) = doc.get_object_mut(id) {
            st.dict.remove(b"Filter");
            st.dict.remove(b"DecodeParms");
            st.set_plain_content(nb);
            let _ = st.compress();
            if let Some(mut r) = res {
                r.remove(b"Font");
                st.dict.set("Resources", Object::Dictionary(r));
            }
        }
    }
    doc.prune_objects();
    doc.save(out)?;
    log.substituted.sort();
    log.substituted.dedup();
    log.missing.sort();
    log.missing.dedup();
    Ok(log)
}

fn add_forms(res: &mut Dictionary, forms: &[(String, ObjectId)]) {
    if forms.is_empty() {
        return;
    }
    let mut xo = match res.get(b"XObject") {
        Ok(Object::Dictionary(d)) => d.clone(),
        _ => Dictionary::new(),
    };
    for (n, id) in forms {
        xo.set(n.as_bytes().to_vec(), Object::Reference(*id));
    }
    res.set("XObject", Object::Dictionary(xo));
}

/// Converts the forms, tiling patterns and soft-mask groups a resource dictionary uses.
fn walk(cx: &mut Cx, res: &Dictionary, done: &mut HashSet<ObjectId>, edits: &mut Vec<(ObjectId, Vec<u8>, Option<Dictionary>)>, depth: u8) {
    if depth > 24 {
        return;
    }
    let doc = cx.doc;
    let mut ids = Vec::new();
    for cat in [b"XObject".as_slice(), b"Pattern"] {
        if let Some(d) = sub(doc, res, cat) {
            for (_, v) in d.iter() {
                if let Object::Reference(id) = v {
                    ids.push(*id);
                }
            }
        }
    }
    if let Some(egs) = sub(doc, res, b"ExtGState") {
        for (_, v) in egs.iter() {
            if let Some(sm) = dict(doc, v).and_then(|g| sub(doc, g, b"SMask")) {
                if let Ok(Object::Reference(id)) = sm.get(b"G") {
                    ids.push(*id);
                }
            }
        }
    }
    for id in ids {
        form(cx, id, res, done, edits, depth + 1);
    }
}

fn form(cx: &mut Cx, id: ObjectId, parent_res: &Dictionary, done: &mut HashSet<ObjectId>, edits: &mut Vec<(ObjectId, Vec<u8>, Option<Dictionary>)>, depth: u8) {
    if !done.insert(id) {
        return;
    }
    let doc = cx.doc;
    let Ok(Object::Stream(st)) = doc.get_object(id) else { return };
    let is_form = matches!(st.dict.get(b"Subtype"), Ok(Object::Name(n)) if n == b"Form");
    let is_tiling = get(doc, &st.dict, b"PatternType").and_then(|o| o.as_i64().ok()) == Some(1);
    if !is_form && !is_tiling {
        return;
    }
    let own = sub(doc, &st.dict, b"Resources").cloned();
    let res = own.clone().unwrap_or_else(|| parent_res.clone());
    let bytes = pdf::content_bytes(st);
    let (nb, forms, changed) = convert(cx, &bytes, &res);
    if changed {
        let mut r = res.clone();
        add_forms(&mut r, &forms);
        edits.push((id, nb, Some(r)));
    }
    walk(cx, &res, done, edits, depth);
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn encodings() {
        assert_eq!(standard_name(b'A'), Some("A"));
        assert_eq!(standard_name(0x27), Some("quoteright"));
        assert_eq!(win_name(0x27), Some("quotesingle"));
        assert_eq!(win_name(0xE9), Some("eacute"));
        assert_eq!(name_unicode("eacute"), Some('é'));
        assert_eq!(name_unicode("uni20AC"), Some('€'));
        assert_eq!(name_unicode("fi"), Some('\u{FB01}'));
        assert_eq!(name_unicode("a.sc"), Some('a'));
    }

    #[test]
    fn cid_cmap_ranges() {
        let m = parse_cid_cmap(b"1 begincidrange <0020> <0022> 5 endcidrange 1 begincidchar <0041> 99 endcidchar");
        assert_eq!(m.get(&0x21), Some(&6));
        assert_eq!(m.get(&0x41), Some(&99));
    }
}
