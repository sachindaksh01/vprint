//! Press Check — is this file ready for plates? Reads every page's content stream the way a RIP
//! would (colour operators, pictures, fonts, transparency, bleed) and judges it like the
//! original's `PressCheck.Judge`. Two safe repairs are offered: black text on K alone, and a
//! mirrored bleed. Nothing is ever written over the customer's file — fixes go to a new file.

use std::collections::BTreeSet;
use std::path::Path;

use lopdf::content::{Content, Operation};
use lopdf::{Dictionary, Document, Object, ObjectId, Stream};
use serde::{Deserialize, Serialize};

use super::render::{Mat, RenderError, inherited, mul, num, page_box, page_to_form};

const MM: f64 = 25.4 / 72.0;
const LOW_DPI: f64 = 150.0;
const WARN_DPI: f64 = 250.0;
const SAFE_EDGE_MM: f64 = 3.0;
const FINE_MM: f64 = 5.0;
const OP_BUDGET: i64 = 3_000_000;

/* ───────── what a page tells us ───────── */

#[derive(Debug, Clone, Default, Serialize)]
#[serde(rename_all = "camelCase")]
pub struct Img {
    pub dpi: f64,
    pub cs: String,
}

#[derive(Debug, Clone, Default, Serialize)]
#[serde(rename_all = "camelCase")]
pub struct PageFacts {
    pub n: usize,
    pub w_mm: f64,
    pub h_mm: f64,
    pub bleed_mm: f64,
    pub edge_mm: f64,
    pub empty: bool,
    pub read: bool,
    pub rgb_ops: usize,
    pub rgb_black_text: usize,
    pub k_text: usize,
    pub rich_text: usize,
    pub rich_fine: usize,
    pub rgb_images: usize,
    pub rgb_shadings: usize,
    pub rgb_groups: usize,
    pub blend: usize,
    pub spots: Vec<String>,
    pub tac_max: f64,
    pub tac_over: usize,
    pub images: Vec<Img>,
    pub fonts_missing: Vec<String>,
}

#[derive(Debug, Clone, Serialize)]
#[serde(rename_all = "camelCase")]
pub struct Finding {
    /// "stop" | "check" | "ok"
    pub level: String,
    pub what: String,
    #[serde(rename = "where")]
    pub where_: String,
    /// "k" | "rich" | "bleed" | "" — which repair the Fix buttons offer
    pub fix: String,
}

#[derive(Debug, Clone, Serialize)]
#[serde(rename_all = "camelCase")]
pub struct Report {
    pub pages: Vec<PageFacts>,
    pub findings: Vec<Finding>,
    pub stop: usize,
    pub check: usize,
    pub verdict: String,
    pub encrypted: bool,
    pub tac: f64,
}

/* ───────── PDF object helpers ───────── */

fn deref<'a>(doc: &'a Document, o: &'a Object) -> &'a Object {
    doc.dereference(o).map(|(_, o)| o).unwrap_or(o)
}

fn dict_of<'a>(doc: &'a Document, o: &'a Object) -> Option<&'a Dictionary> {
    match deref(doc, o) {
        Object::Dictionary(d) => Some(d),
        Object::Stream(s) => Some(&s.dict),
        _ => None,
    }
}

fn name_of(o: &Object) -> Option<String> {
    if let Object::Name(n) = o { Some(String::from_utf8_lossy(n).into_owned()) } else { None }
}

fn val<'a>(doc: &'a Document, d: &'a Dictionary, k: &[u8]) -> Option<&'a Object> {
    d.get(k).ok().map(|o| deref(doc, o))
}

fn sub<'a>(doc: &'a Document, d: &'a Dictionary, k: &[u8]) -> Option<&'a Dictionary> {
    val(doc, d, k).and_then(|o| dict_of(doc, o))
}

fn f(o: &Object) -> Option<f64> {
    match o {
        Object::Integer(i) => Some(*i as f64),
        Object::Real(r) => Some(*r as f64),
        _ => None,
    }
}

fn nums(ops: &[Object]) -> Vec<f64> {
    ops.iter().filter_map(f).collect()
}

fn box_of(doc: &Document, page: ObjectId, key: &[u8]) -> Option<[f64; 4]> {
    let o = inherited(doc, page, key)?;
    let a = deref(doc, &o).as_array().ok()?;
    if a.len() < 4 {
        return None;
    }
    let v: Vec<f64> = a.iter().take(4).map(|x| num(doc, x)).collect();
    Some([v[0].min(v[2]), v[1].min(v[3]), v[0].max(v[2]), v[1].max(v[3])])
}

fn content_of(s: &Stream) -> Vec<u8> {
    s.decompressed_content().unwrap_or_else(|_| s.content.clone())
}

/* ───────── colours ───────── */

#[derive(Debug, Clone, PartialEq)]
enum Cs {
    Gray,
    Rgb,
    Cmyk,
    Spot(Vec<String>),
    Pattern,
    Other,
}

fn cs_class(doc: &Document, o: &Object, res: &Dictionary, depth: u8) -> Cs {
    if depth > 4 {
        return Cs::Other;
    }
    let o = deref(doc, o);
    match o {
        Object::Name(n) => match String::from_utf8_lossy(n).as_ref() {
            "DeviceGray" | "G" | "CalGray" => Cs::Gray,
            "DeviceRGB" | "RGB" | "CalRGB" => Cs::Rgb,
            "DeviceCMYK" | "CMYK" => Cs::Cmyk,
            "Pattern" => Cs::Pattern,
            other => match sub(doc, res, b"ColorSpace").and_then(|d| d.get(other.as_bytes()).ok()) {
                Some(x) => cs_class(doc, x, res, depth + 1),
                None => Cs::Other,
            },
        },
        Object::Array(a) if !a.is_empty() => {
            let kind = name_of(deref(doc, &a[0])).unwrap_or_default();
            match kind.as_str() {
                "ICCBased" => match a.get(1).map(|x| deref(doc, x)) {
                    Some(Object::Stream(s)) => match s.dict.get(b"N").ok().map(|n| num(doc, n) as i64) {
                        Some(1) => Cs::Gray,
                        Some(3) => Cs::Rgb,
                        Some(4) => Cs::Cmyk,
                        _ => Cs::Other,
                    },
                    _ => Cs::Other,
                },
                "CalGray" => Cs::Gray,
                "CalRGB" => Cs::Rgb,
                "Separation" => {
                    let n = a.get(1).and_then(|x| name_of(deref(doc, x))).unwrap_or_default();
                    Cs::Spot(vec![n])
                }
                "DeviceN" => {
                    let names = a
                        .get(1)
                        .and_then(|x| deref(doc, x).as_array().ok())
                        .map(|v| v.iter().filter_map(|x| name_of(deref(doc, x))).collect())
                        .unwrap_or_default();
                    Cs::Spot(names)
                }
                "Indexed" | "I" => a.get(1).map(|b| cs_class(doc, b, res, depth + 1)).unwrap_or(Cs::Other),
                "Pattern" => Cs::Pattern,
                "DeviceRGB" => Cs::Rgb,
                "DeviceCMYK" => Cs::Cmyk,
                "DeviceGray" => Cs::Gray,
                _ => Cs::Other,
            }
        }
        _ => Cs::Other,
    }
}

fn is_process(name: &str) -> bool {
    matches!(name, "All" | "None" | "Cyan" | "Magenta" | "Yellow" | "Black")
}

#[derive(Debug, Clone, Copy, PartialEq)]
enum Fill {
    Gray(f64),
    Rgb(f64, f64, f64),
    Cmyk(f64, f64, f64, f64),
    Other,
}

impl Fill {
    fn white(&self) -> bool {
        match *self {
            Fill::Gray(g) => g >= 0.995,
            Fill::Rgb(r, g, b) => r.min(g).min(b) >= 0.995,
            Fill::Cmyk(c, m, y, k) => c + m + y + k <= 0.005,
            Fill::Other => false,
        }
    }
    /// Black text the way a plate sees it: (K alone, built from four inks, RGB black)
    fn text_black(&self) -> (bool, bool, bool) {
        match *self {
            Fill::Cmyk(c, m, y, k) if k >= 0.5 => {
                if c + m + y > 0.05 { (false, true, false) } else { (true, false, false) }
            }
            Fill::Rgb(r, g, b) if r.max(g).max(b) <= 0.2 => (false, false, true),
            Fill::Gray(g) if g <= 0.2 => (true, false, false),
            _ => (false, false, false),
        }
    }
    fn rich_solid(&self) -> bool {
        matches!(*self, Fill::Cmyk(c, m, y, k) if k >= 0.7 && c + m + y > 0.2)
    }
}

#[derive(Debug, Clone)]
struct Colors {
    fill: Fill,
    stroke: Fill,
    fill_cs: Cs,
    stroke_cs: Cs,
    /// the operators that rebuild the fill colour (a `cs` and its `scn`, or one device op)
    fill_ops: Vec<Operation>,
}

impl Colors {
    fn new() -> Self {
        Colors { fill: Fill::Gray(0.0), stroke: Fill::Gray(0.0), fill_cs: Cs::Gray, stroke_cs: Cs::Gray, fill_ops: vec![] }
    }

    /// Applies one colour operator; returns 1 when an RGB colour was set.
    fn apply(&mut self, op: &Operation, resolve: &dyn Fn(&Object) -> Cs, spots: &mut BTreeSet<String>) -> usize {
        let v = nums(&op.operands);
        let initial = |cs: &Cs| match cs {
            Cs::Gray => Fill::Gray(0.0),
            Cs::Rgb => Fill::Rgb(0.0, 0.0, 0.0),
            Cs::Cmyk => Fill::Cmyk(0.0, 0.0, 0.0, 1.0),
            _ => Fill::Other,
        };
        let from = |cs: &Cs, v: &[f64]| match (cs, v.len()) {
            (Cs::Gray, 1) => Fill::Gray(v[0]),
            (Cs::Rgb, 3) => Fill::Rgb(v[0], v[1], v[2]),
            (Cs::Cmyk, 4) => Fill::Cmyk(v[0], v[1], v[2], v[3]),
            _ => Fill::Other,
        };
        match op.operator.as_str() {
            "g" if v.len() == 1 => {
                self.fill = Fill::Gray(v[0]);
                self.fill_cs = Cs::Gray;
                self.fill_ops = vec![op.clone()];
            }
            "G" if v.len() == 1 => {
                self.stroke = Fill::Gray(v[0]);
                self.stroke_cs = Cs::Gray;
            }
            "rg" if v.len() == 3 => {
                self.fill = Fill::Rgb(v[0], v[1], v[2]);
                self.fill_cs = Cs::Rgb;
                self.fill_ops = vec![op.clone()];
                return 1;
            }
            "RG" if v.len() == 3 => {
                self.stroke = Fill::Rgb(v[0], v[1], v[2]);
                self.stroke_cs = Cs::Rgb;
                return 1;
            }
            "k" if v.len() == 4 => {
                self.fill = Fill::Cmyk(v[0], v[1], v[2], v[3]);
                self.fill_cs = Cs::Cmyk;
                self.fill_ops = vec![op.clone()];
            }
            "K" if v.len() == 4 => {
                self.stroke = Fill::Cmyk(v[0], v[1], v[2], v[3]);
                self.stroke_cs = Cs::Cmyk;
            }
            "cs" | "CS" => {
                let cs = op.operands.first().map(resolve).unwrap_or(Cs::Other);
                if let Cs::Spot(names) = &cs {
                    spots.extend(names.iter().filter(|n| !is_process(n)).cloned());
                }
                if op.operator == "cs" {
                    self.fill = initial(&cs);
                    self.fill_cs = cs;
                    self.fill_ops = vec![op.clone()];
                } else {
                    self.stroke = initial(&cs);
                    self.stroke_cs = cs;
                }
            }
            "sc" | "scn" => {
                self.fill = from(&self.fill_cs, &v);
                if matches!(self.fill_ops.first(), Some(o) if o.operator == "cs") {
                    self.fill_ops.truncate(1);
                    self.fill_ops.push(op.clone());
                } else {
                    self.fill_ops = vec![op.clone()];
                }
                if self.fill_cs == Cs::Rgb {
                    return 1;
                }
            }
            "SC" | "SCN" => {
                self.stroke = from(&self.stroke_cs, &v);
                if self.stroke_cs == Cs::Rgb {
                    return 1;
                }
            }
            _ => {}
        }
        0
    }
}

/* ───────── the scan ───────── */

fn apply_mat(m: Mat, x: f64, y: f64) -> (f64, f64) {
    (m[0] * x + m[2] * y + m[4], m[1] * x + m[3] * y + m[5])
}

#[derive(Default)]
struct Bbox(Option<[f64; 4]>);

impl Bbox {
    fn add(&mut self, x: f64, y: f64) {
        if !x.is_finite() || !y.is_finite() {
            return;
        }
        self.0 = Some(match self.0 {
            None => [x, y, x, y],
            Some(b) => [b[0].min(x), b[1].min(y), b[2].max(x), b[3].max(y)],
        });
    }
    fn add_rect(&mut self, m: Mat, x0: f64, y0: f64, x1: f64, y1: f64) {
        for (x, y) in [(x0, y0), (x1, y0), (x1, y1), (x0, y1)] {
            let (px, py) = apply_mat(m, x, y);
            self.add(px, py);
        }
    }
}

struct Scan<'a> {
    doc: &'a Document,
    tac: f64,
    facts: PageFacts,
    bbox: Bbox,
    spots: BTreeSet<String>,
    fonts_missing: BTreeSet<String>,
    budget: i64,
}

#[derive(Clone)]
struct Gs {
    ctm: Mat,
    colors: Colors,
    lw: f64,
    font_size: f64,
}

fn font_missing(doc: &Document, font: &Dictionary) -> Option<String> {
    let sub_type = val(doc, font, b"Subtype").and_then(name_of).unwrap_or_default();
    if sub_type == "Type3" {
        return None;
    }
    let base = val(doc, font, b"BaseFont").and_then(name_of).unwrap_or_else(|| "?".into());
    let shown = base.split('+').next_back().unwrap_or(&base).to_string();
    let desc_font: Option<&Dictionary> = if sub_type == "Type0" {
        val(doc, font, b"DescendantFonts").and_then(|o| o.as_array().ok()).and_then(|a| a.first()).and_then(|o| dict_of(doc, o))
    } else {
        Some(font)
    };
    let fd = desc_font.and_then(|d| sub(doc, d, b"FontDescriptor"));
    match fd {
        Some(d) if d.has(b"FontFile") || d.has(b"FontFile2") || d.has(b"FontFile3") => None,
        _ => Some(shown),
    }
}

impl<'a> Scan<'a> {
    fn run(&mut self, ops: &[Operation], res: &Dictionary, start: Mat, depth: u8) {
        let doc = self.doc;
        let resolve = |o: &Object| cs_class(doc, o, res, 0);
        let mut gs = Gs { ctm: start, colors: Colors::new(), lw: 1.0, font_size: 12.0 };
        let mut stack: Vec<Gs> = Vec::new();
        let mut path = Bbox::default();
        let mut cur = (0.0, 0.0);
        let mut tm: Mat = [1.0, 0.0, 0.0, 1.0, 0.0, 0.0];
        let mut tlm = tm;
        let mut leading = 0.0;

        for op in ops {
            self.budget -= 1;
            if self.budget < 0 {
                return;
            }
            let v = nums(&op.operands);
            match op.operator.as_str() {
                "q" => stack.push(gs.clone()),
                "Q" => {
                    if let Some(s) = stack.pop() {
                        gs = s;
                    }
                }
                "cm" if v.len() == 6 => gs.ctm = mul([v[0], v[1], v[2], v[3], v[4], v[5]], gs.ctm),
                "w" if v.len() == 1 => gs.lw = v[0],
                "g" | "G" | "rg" | "RG" | "k" | "K" | "cs" | "CS" | "sc" | "scn" | "SC" | "SCN" => {
                    let before = self.spots.len();
                    self.facts.rgb_ops += gs.colors.apply(op, &resolve, &mut self.spots);
                    let _ = before;
                    if matches!(op.operator.as_str(), "scn" | "SCN") {
                        if let Some(Object::Name(n)) = op.operands.last() {
                            self.pattern(res, n);
                        }
                    }
                }
                "gs" => {
                    if let Some(Object::Name(n)) = op.operands.first() {
                        if let Some(g) = sub(doc, res, b"ExtGState").and_then(|d| sub(doc, d, n)) {
                            let bm = val(doc, g, b"BM").map(|o| match o {
                                Object::Array(a) => a.first().and_then(name_of),
                                o => name_of(o),
                            });
                            if let Some(Some(b)) = bm {
                                if b != "Normal" && b != "Compatible" {
                                    self.facts.blend += 1;
                                }
                            }
                        }
                    }
                }
                "m" if v.len() == 2 => {
                    cur = (v[0], v[1]);
                    let p = apply_mat(gs.ctm, v[0], v[1]);
                    path.add(p.0, p.1);
                }
                "l" if v.len() == 2 => {
                    cur = (v[0], v[1]);
                    let p = apply_mat(gs.ctm, v[0], v[1]);
                    path.add(p.0, p.1);
                }
                "c" if v.len() == 6 => {
                    for i in 0..3 {
                        let p = apply_mat(gs.ctm, v[i * 2], v[i * 2 + 1]);
                        path.add(p.0, p.1);
                    }
                    cur = (v[4], v[5]);
                }
                "v" | "y" if v.len() == 4 => {
                    for i in 0..2 {
                        let p = apply_mat(gs.ctm, v[i * 2], v[i * 2 + 1]);
                        path.add(p.0, p.1);
                    }
                    cur = (v[2], v[3]);
                }
                "re" if v.len() == 4 => {
                    path.add_rect(gs.ctm, v[0], v[1], v[0] + v[2], v[1] + v[3]);
                    cur = (v[0], v[1]);
                }
                "f" | "F" | "f*" | "B" | "B*" | "b" | "b*" | "S" | "s" => {
                    let o = op.operator.as_str();
                    let fills = !matches!(o, "S" | "s");
                    let strokes = matches!(o, "B" | "B*" | "b" | "b*" | "S" | "s");
                    if let Some(b) = path.0 {
                        let (w, h) = ((b[2] - b[0]) * MM, (b[3] - b[1]) * MM);
                        if fills && !gs.colors.fill.white() {
                            self.bbox.add(b[0], b[1]);
                            self.bbox.add(b[2], b[3]);
                            self.tac(gs.colors.fill);
                            if gs.colors.fill.rich_solid() && w.min(h) < FINE_MM {
                                self.facts.rich_fine += 1;
                            }
                        }
                        if strokes && !gs.colors.stroke.white() {
                            let half = gs.lw * ((gs.ctm[0] * gs.ctm[3] - gs.ctm[1] * gs.ctm[2]).abs().sqrt()) / 2.0;
                            self.bbox.add(b[0] - half, b[1] - half);
                            self.bbox.add(b[2] + half, b[3] + half);
                            self.tac(gs.colors.stroke);
                            if gs.colors.stroke.rich_solid() && gs.lw * (gs.ctm[0].hypot(gs.ctm[1])) * MM < FINE_MM {
                                self.facts.rich_fine += 1;
                            }
                        }
                    }
                    path = Bbox::default();
                }
                "n" => path = Bbox::default(),
                "sh" => {
                    if let Some(Object::Name(n)) = op.operands.first() {
                        if let Some(s) = sub(doc, res, b"Shading").and_then(|d| sub(doc, d, n)) {
                            self.shading(s, res);
                        }
                    }
                }
                "BT" => {
                    tm = [1.0, 0.0, 0.0, 1.0, 0.0, 0.0];
                    tlm = tm;
                }
                "Tf" if op.operands.len() == 2 => {
                    gs.font_size = f(&op.operands[1]).unwrap_or(12.0).abs().max(0.1);
                    if let Object::Name(n) = &op.operands[0] {
                        if let Some(fd) = sub(doc, res, b"Font").and_then(|d| sub(doc, d, n)) {
                            if let Some(m) = font_missing(doc, fd) {
                                self.fonts_missing.insert(m);
                            }
                        }
                    }
                }
                "TL" if v.len() == 1 => leading = v[0],
                "Td" if v.len() == 2 => {
                    tlm = mul([1.0, 0.0, 0.0, 1.0, v[0], v[1]], tlm);
                    tm = tlm;
                }
                "TD" if v.len() == 2 => {
                    leading = -v[1];
                    tlm = mul([1.0, 0.0, 0.0, 1.0, v[0], v[1]], tlm);
                    tm = tlm;
                }
                "Tm" if v.len() == 6 => {
                    tm = [v[0], v[1], v[2], v[3], v[4], v[5]];
                    tlm = tm;
                }
                "T*" => {
                    tlm = mul([1.0, 0.0, 0.0, 1.0, 0.0, -leading], tlm);
                    tm = tlm;
                }
                "Tj" | "TJ" | "'" | "\"" => {
                    if matches!(op.operator.as_str(), "'" | "\"") {
                        tlm = mul([1.0, 0.0, 0.0, 1.0, 0.0, -leading], tlm);
                        tm = tlm;
                    }
                    let chars: usize = op.operands.iter().map(|o| match o {
                        Object::String(s, _) => s.len(),
                        Object::Array(a) => a.iter().map(|x| if let Object::String(s, _) = x { s.len() } else { 0 }).sum(),
                        _ => 0,
                    }).sum();
                    let m = mul(tm, gs.ctm);
                    let fs = gs.font_size;
                    let width = chars as f64 * 0.5 * fs;
                    self.bbox.add_rect(m, 0.0, -0.2 * fs, width, 0.8 * fs);
                    let (k_only, rich, rgb) = gs.colors.fill.text_black();
                    if rich {
                        self.facts.rich_text += 1;
                    } else if rgb {
                        self.facts.rgb_black_text += 1;
                    } else if k_only {
                        self.facts.k_text += 1;
                    }
                    self.tac(gs.colors.fill);
                    tm = mul([1.0, 0.0, 0.0, 1.0, width, 0.0], tm);
                }
                "Do" => {
                    if let Some(Object::Name(n)) = op.operands.first() {
                        self.xobject(res, n, gs.ctm, depth);
                    }
                }
                _ => {}
            }
            let _ = cur;
        }
    }

    fn tac(&mut self, fill: Fill) {
        if let Fill::Cmyk(c, m, y, k) = fill {
            let t = (c + m + y + k) * 100.0;
            if t > self.facts.tac_max {
                self.facts.tac_max = t;
            }
            if t > self.tac + 0.5 {
                self.facts.tac_over += 1;
            }
        }
    }

    fn shading(&mut self, s: &Dictionary, res: &Dictionary) {
        if let Some(cs) = val(self.doc, s, b"ColorSpace") {
            match cs_class(self.doc, cs, res, 0) {
                Cs::Rgb => self.facts.rgb_shadings += 1,
                Cs::Spot(n) => self.spots.extend(n.into_iter().filter(|x| !is_process(x))),
                _ => {}
            }
        }
    }

    fn pattern(&mut self, res: &Dictionary, name: &[u8]) {
        let doc = self.doc;
        if let Some(p) = sub(doc, res, b"Pattern").and_then(|d| sub(doc, d, name)) {
            if val(doc, p, b"PatternType").map(|o| num(doc, o) as i64) == Some(2) {
                if let Some(s) = sub(doc, p, b"Shading") {
                    self.shading(s, res);
                }
            }
        }
    }

    fn xobject(&mut self, res: &Dictionary, name: &[u8], ctm: Mat, depth: u8) {
        let doc = self.doc;
        let Some(xo) = sub(doc, res, b"XObject").and_then(|d| d.get(name).ok()) else { return };
        let Object::Stream(s) = deref(doc, xo) else { return };
        let kind = val(doc, &s.dict, b"Subtype").and_then(name_of).unwrap_or_default();
        if kind == "Image" {
            let w = val(doc, &s.dict, b"Width").map(|o| num(doc, o)).unwrap_or(0.0);
            let h = val(doc, &s.dict, b"Height").map(|o| num(doc, o)).unwrap_or(0.0);
            self.bbox.add_rect(ctm, 0.0, 0.0, 1.0, 1.0);
            if matches!(val(doc, &s.dict, b"ImageMask"), Some(Object::Boolean(true))) {
                return;
            }
            let cs = val(doc, &s.dict, b"ColorSpace").map(|o| cs_class(doc, o, res, 0)).unwrap_or(Cs::Other);
            let label = match &cs {
                Cs::Gray => "Gray".to_string(),
                Cs::Rgb => "RGB".to_string(),
                Cs::Cmyk => "CMYK".to_string(),
                Cs::Spot(n) => n.join("+"),
                _ => String::new(),
            };
            match &cs {
                Cs::Rgb => self.facts.rgb_images += 1,
                Cs::Spot(n) => self.spots.extend(n.iter().filter(|x| !is_process(x)).cloned()),
                _ => {}
            }
            let sx = ctm[0].hypot(ctm[1]).max(1.0);
            let sy = ctm[2].hypot(ctm[3]).max(1.0);
            let dpi = (w / (sx / 72.0)).min(h / (sy / 72.0));
            if dpi.is_finite() && dpi > 0.0 {
                self.facts.images.push(Img { dpi: (dpi * 10.0).round() / 10.0, cs: label });
            }
        } else if kind == "Form" && depth < 8 {
            if let Some(g) = sub(doc, &s.dict, b"Group") {
                if val(doc, g, b"CS").map(|o| cs_class(doc, o, res, 0)) == Some(Cs::Rgb) {
                    self.facts.rgb_groups += 1;
                }
            }
            let m = val(doc, &s.dict, b"Matrix")
                .and_then(|o| o.as_array().ok())
                .filter(|a| a.len() == 6)
                .map(|a| {
                    let v: Vec<f64> = a.iter().map(|x| num(doc, x)).collect();
                    [v[0], v[1], v[2], v[3], v[4], v[5]]
                })
                .unwrap_or([1.0, 0.0, 0.0, 1.0, 0.0, 0.0]);
            let fres = sub(doc, &s.dict, b"Resources").cloned().unwrap_or_else(|| res.clone());
            if let Ok(c) = Content::decode(&content_of(s)) {
                self.run(&c.operations, &fres, mul(m, ctm), depth + 1);
            }
        }
    }
}

fn scan_page(doc: &Document, page: ObjectId, n: usize, tac: f64) -> PageFacts {
    let b = page_box(doc, page);
    let (w, h) = if b.rotate == 90 || b.rotate == 270 { (b.h, b.w) } else { (b.w, b.h) };
    let media = box_of(doc, page, b"MediaBox").unwrap_or([0.0, 0.0, b.w, b.h]);
    let rect = box_of(doc, page, b"CropBox").map(|c| [c[0].max(media[0]), c[1].max(media[1]), c[2].min(media[2]), c[3].min(media[3])]).unwrap_or(media);
    let bleed = box_of(doc, page, b"TrimBox")
        .filter(|t| ((t[2] - t[0]) - (media[2] - media[0])).abs() > 0.5 || ((t[3] - t[1]) - (media[3] - media[1])).abs() > 0.5)
        .map(|t| (t[0] - media[0]).abs().min((media[2] - t[2]).abs()).min((t[1] - media[1]).abs()).min((media[3] - t[3]).abs()) * MM)
        .unwrap_or(0.0);

    let mut scan = Scan {
        doc,
        tac,
        facts: PageFacts { n, w_mm: (w * MM * 10.0).round() / 10.0, h_mm: (h * MM * 10.0).round() / 10.0, bleed_mm: (bleed * 100.0).round() / 100.0, ..Default::default() },
        bbox: Bbox::default(),
        spots: BTreeSet::new(),
        fonts_missing: BTreeSet::new(),
        budget: OP_BUDGET,
    };
    let res = inherited(doc, page, b"Resources").and_then(|o| dict_of(doc, &o).cloned()).unwrap_or_default();
    if let Ok(pd) = doc.get_dictionary(page) {
        if let Some(g) = sub(doc, pd, b"Group") {
            if val(doc, g, b"CS").map(|o| cs_class(doc, o, &res, 0)) == Some(Cs::Rgb) {
                scan.facts.rgb_groups += 1;
            }
        }
    }
    let ops = doc.get_page_content(page).ok().and_then(|c| Content::decode(&c).ok()).map(|c| c.operations);
    match ops {
        Some(ops) => {
            scan.facts.read = true;
            scan.run(&ops, &res, [1.0, 0.0, 0.0, 1.0, 0.0, 0.0], 0);
        }
        None => {
            // an empty /Contents is a blank page, not a broken one
            scan.facts.read = doc.get_page_content(page).map(|c| c.is_empty()).unwrap_or(false);
        }
    }
    let mut facts = scan.facts;
    facts.spots = scan.spots.into_iter().collect();
    facts.fonts_missing = scan.fonts_missing.into_iter().collect();
    match scan.bbox.0 {
        Some(bb) => {
            facts.edge_mm = (((bb[0] - rect[0]).min(rect[2] - bb[2]).min(bb[1] - rect[1]).min(rect[3] - bb[3])) * MM * 100.0).round() / 100.0;
        }
        None => {
            facts.empty = true;
            facts.edge_mm = 99.0;
        }
    }
    facts
}

/* ───────── judging ───────── */

fn pages_text(ns: impl IntoIterator<Item = usize>) -> String {
    let v: Vec<usize> = ns.into_iter().collect::<BTreeSet<_>>().into_iter().collect();
    match v.len() {
        0 => String::new(),
        1 => format!("page {}", v[0]),
        2..=4 => format!("pages {}", v.iter().map(|n| n.to_string()).collect::<Vec<_>>().join(", ")),
        n => format!("pages {}, {}, {} and {} more", v[0], v[1], v[2], n - 3),
    }
}

fn plural(n: usize, one: &str, many: &str) -> String {
    format!("{n} {}", if n == 1 { one } else { many })
}

pub fn judge(pages: &[PageFacts], encrypted: bool, tac: f64) -> Report {
    let list: std::cell::RefCell<Vec<Finding>> = std::cell::RefCell::new(Vec::new());
    let add = |level: &str, what: String, where_: String, fix: &str| {
        list.borrow_mut().push(Finding { level: level.into(), what, where_, fix: fix.into() });
    };
    let sel = |p: &dyn Fn(&PageFacts) -> bool| pages.iter().filter(|x| p(x)).map(|x| x.n).collect::<Vec<_>>();

    let rgb_text = sel(&|p| p.rgb_black_text > 0);
    if !rgb_text.is_empty() {
        add("stop", "Black text is RGB — the RIP makes it four-colour black, and it fringes".into(), pages_text(rgb_text), "k");
    }
    let rich = sel(&|p| p.rich_text + p.rich_fine > 0);
    if !rich.is_empty() {
        let places: usize = pages.iter().map(|p| p.rich_text + p.rich_fine).sum();
        add("stop", "Black text or fine lines are built from four inks — they belong on K alone".into(), format!("{}  ·  {}", pages_text(rich), plural(places, "place", "places")), "rich");
    }
    let ops: usize = pages.iter().map(|p| p.rgb_ops).sum();
    let imgs: usize = pages.iter().map(|p| p.rgb_images).sum();
    let shades: usize = pages.iter().map(|p| p.rgb_shadings).sum();
    if ops + imgs + shades > 0 {
        let mut parts = Vec::new();
        if ops > 0 {
            parts.push(plural(ops, "colour", "colours"));
        }
        if imgs > 0 {
            parts.push(plural(imgs, "picture", "pictures"));
        }
        if shades > 0 {
            parts.push(plural(shades, "gradient", "gradients"));
        }
        let at = sel(&|p| p.rgb_ops + p.rgb_images > 0);
        add("check", "RGB in the file — every RIP converts it its own way".into(), parts.join(", ") + &if at.is_empty() { String::new() } else { format!("  ·  {}", pages_text(at)) }, "");
    } else if pages.iter().any(|p| p.rgb_groups > 0) {
        add("check", "Transparency is blended in RGB — a K-only black can come back as four inks".into(), pages_text(sel(&|p| p.rgb_groups > 0)), "");
    }
    let blend = sel(&|p| p.blend > 0);
    if !blend.is_empty() {
        add("check", "Blend modes (Screen, Overlay, Difference …) — they give another result in press inks".into(), pages_text(blend), "");
    }
    let spots: BTreeSet<&String> = pages.iter().flat_map(|p| p.spots.iter()).collect();
    if !spots.is_empty() {
        let shown: Vec<&str> = spots.iter().take(4).map(|s| s.as_str()).collect();
        add("check", format!("{} — each is one more plate unless the RIP converts it", plural(spots.len(), "spot ink", "spot inks")), shown.join(", ") + if spots.len() > 4 { "…" } else { "" }, "");
    }
    let heavy: Vec<&PageFacts> = pages.iter().filter(|p| p.tac_over > 0).collect();
    if let Some(worst) = heavy.iter().max_by(|a, b| a.tac_max.total_cmp(&b.tac_max)) {
        add("check", format!("Ink is heavier than {tac:.0} % — it will set off and dry slowly"), format!("up to {:.0} % on page {}", worst.tac_max, worst.n) + &if heavy.len() > 1 { format!("  ·  {} pages", heavy.len()) } else { String::new() }, "");
    }

    if encrypted {
        add("stop", "The PDF is password-protected — a RIP may refuse it".into(), "whole file".into(), "");
    }
    let mut dpis: Vec<(usize, f64)> = pages.iter().flat_map(|p| p.images.iter().map(move |i| (p.n, i.dpi))).filter(|x| x.1 > 0.0).collect();
    dpis.sort_by(|a, b| a.1.total_cmp(&b.1));
    let low: Vec<_> = dpis.iter().filter(|x| x.1 < LOW_DPI).collect();
    let soft: Vec<_> = dpis.iter().filter(|x| x.1 >= LOW_DPI && x.1 < WARN_DPI).collect();
    if let Some(w) = low.first() {
        add("stop", format!("{} below {:.0} dpi — will print soft", plural(low.len(), "picture", "pictures"), LOW_DPI), format!("worst {:.0} dpi on page {}", w.1, w.0), "");
    }
    if !soft.is_empty() {
        add("check", format!("{} under {:.0} dpi — not press-sharp", plural(soft.len(), "picture", "pictures"), WARN_DPI), pages_text(soft.iter().map(|x| x.0)), "");
    }
    let nobleed = sel(&|p| !p.empty && p.edge_mm < SAFE_EDGE_MM && p.bleed_mm < 1.0);
    if !nobleed.is_empty() {
        add("stop", "Ink runs to the cut and the file has no bleed".into(), pages_text(nobleed), "bleed");
    }
    let fonts: BTreeSet<&String> = pages.iter().flat_map(|p| p.fonts_missing.iter()).collect();
    if !fonts.is_empty() {
        add("stop", format!("{} not embedded — the text may change at the RIP", plural(fonts.len(), "font is", "fonts are")), fonts.iter().take(3).map(|s| s.as_str()).collect::<Vec<_>>().join(", "), "");
    }
    let sizes: BTreeSet<String> = pages.iter().map(|p| format!("{}×{}", p.w_mm, p.h_mm)).collect();
    if sizes.len() > 1 {
        add("check", format!("Pages are not all one size ({} sizes)", sizes.len()), sizes.iter().take(4).cloned().collect::<Vec<_>>().join(" · "), "");
    }
    let blank = pages.iter().filter(|p| p.empty).count();
    if blank > 0 {
        add("check", plural(blank, "blank page", "blank pages"), String::new(), "");
    }
    let unread = sel(&|p| !p.read);
    if !unread.is_empty() {
        add("check", "Some pages could not be read — they are not checked".into(), pages_text(unread), "");
    }
    let none = list.borrow().is_empty();
    if none {
        add("ok", "Nothing found — this file is press-ready".into(), String::new(), "");
    }
    let mut list = list.into_inner();
    let rank = |l: &str| match l { "stop" => 0, "check" => 1, _ => 2 };
    list.sort_by_key(|x| rank(&x.level));
    let stop = list.iter().filter(|x| x.level == "stop").count();
    let check = list.iter().filter(|x| x.level == "check").count();
    let verdict = if stop > 0 {
        format!("{stop} to fix") + &if check > 0 { format!("  ·  {check} to check") } else { String::new() }
    } else if check > 0 {
        format!("{check} to check")
    } else {
        "Press-ready".into()
    };
    Report { pages: pages.to_vec(), findings: list, stop, check, verdict, encrypted, tac }
}

pub fn analyse(path: &Path, tac: f64) -> Result<Report, RenderError> {
    let doc = Document::load(path)?;
    let encrypted = doc.trailer.get(b"Encrypt").is_ok() || doc.is_encrypted();
    let ids: Vec<ObjectId> = doc.get_pages().into_values().collect();
    if ids.is_empty() {
        return Err(RenderError::NoPages);
    }
    let pages: Vec<PageFacts> = ids.iter().enumerate().map(|(i, &id)| scan_page(&doc, id, i + 1, tac)).collect();
    Ok(judge(&pages, encrypted, tac))
}

/* ───────── repairs ───────── */

#[derive(Debug, Clone, Default, Deserialize)]
#[serde(rename_all = "camelCase", default)]
pub struct FixOpts {
    /// black text and fine black shapes → K alone
    pub black_to_k: bool,
    /// bleed to add around every page, mirrored from its own edges (0 = none)
    pub bleed_mm: f64,
}

#[derive(Debug, Clone, Default, Serialize)]
#[serde(rename_all = "camelCase")]
pub struct FixOutcome {
    pub pages: usize,
    pub text_changed: usize,
    pub bleed_pages: usize,
}

/// Puts `0 0 0 1 k` in front of every text show that is RGB black or a four-ink black, and
/// puts the old colour back right after it, so nothing else on the page changes.
fn blacken(doc: &Document, ops: &[Operation], res: &Dictionary) -> (Vec<Operation>, usize) {
    let resolve = |o: &Object| cs_class(doc, o, res, 0);
    let mut spots = BTreeSet::new();
    let mut colors = Colors::new();
    let mut stack: Vec<Colors> = Vec::new();
    let mut out = Vec::with_capacity(ops.len());
    let mut changed = 0;
    for op in ops {
        match op.operator.as_str() {
            "q" => stack.push(colors.clone()),
            "Q" => {
                if let Some(c) = stack.pop() {
                    colors = c;
                }
            }
            "g" | "G" | "rg" | "RG" | "k" | "K" | "cs" | "CS" | "sc" | "scn" | "SC" | "SCN" => {
                colors.apply(op, &resolve, &mut spots);
            }
            "Tj" | "TJ" | "'" | "\"" => {
                let (_, rich, rgb) = colors.fill.text_black();
                if (rich || rgb) && !colors.fill_ops.is_empty() {
                    out.push(Operation::new("k", vec![0.into(), 0.into(), 0.into(), 1.into()]));
                    out.push(op.clone());
                    out.extend(colors.fill_ops.iter().cloned());
                    changed += 1;
                    continue;
                }
            }
            _ => {}
        }
        out.push(op.clone());
    }
    (out, changed)
}

fn form_ids(doc: &Document, res: &Dictionary, seen: &mut BTreeSet<ObjectId>, out: &mut Vec<ObjectId>) {
    let Some(xs) = sub(doc, res, b"XObject") else { return };
    for (_, o) in xs.iter() {
        if let Object::Reference(id) = o {
            if !seen.insert(*id) {
                continue;
            }
            if let Ok(Object::Stream(s)) = doc.get_object(*id) {
                if val(doc, &s.dict, b"Subtype").and_then(name_of).as_deref() == Some("Form") {
                    out.push(*id);
                    let r = sub(doc, &s.dict, b"Resources").cloned().unwrap_or_else(|| res.clone());
                    form_ids(doc, &r, seen, out);
                }
            }
        }
    }
}

fn blacken_document(doc: &mut Document) -> usize {
    let ids: Vec<ObjectId> = doc.get_pages().into_values().collect();
    let mut total = 0;
    let mut work: Vec<(ObjectId, Vec<u8>, usize)> = Vec::new(); // (page, new content, n)
    let mut form_work: Vec<(ObjectId, Vec<u8>, usize)> = Vec::new();
    let mut seen = BTreeSet::new();
    for &id in &ids {
        let res = inherited(doc, id, b"Resources").and_then(|o| dict_of(doc, &o).cloned()).unwrap_or_default();
        if let Some(c) = doc.get_page_content(id).ok().and_then(|c| Content::decode(&c).ok()) {
            let (ops, n) = blacken(doc, &c.operations, &res);
            if n > 0 {
                if let Ok(bytes) = (Content { operations: ops }).encode() {
                    work.push((id, bytes, n));
                }
            }
        }
        let mut forms = Vec::new();
        form_ids(doc, &res, &mut seen, &mut forms);
        for fid in forms {
            if let Ok(Object::Stream(s)) = doc.get_object(fid) {
                let fres = sub(doc, &s.dict, b"Resources").cloned().unwrap_or_else(|| res.clone());
                if let Ok(c) = Content::decode(&content_of(s)) {
                    let (ops, n) = blacken(doc, &c.operations, &fres);
                    if n > 0 {
                        if let Ok(bytes) = (Content { operations: ops }).encode() {
                            form_work.push((fid, bytes, n));
                        }
                    }
                }
            }
        }
    }
    for (id, bytes, n) in work {
        let sid = doc.add_object(Object::Stream(Stream::new(Dictionary::new(), bytes)));
        if let Ok(Object::Dictionary(d)) = doc.get_object_mut(id) {
            d.set("Contents", Object::Reference(sid));
        }
        total += n;
    }
    for (id, bytes, n) in form_work {
        if let Ok(Object::Stream(s)) = doc.get_object_mut(id) {
            s.dict.remove(b"Filter");
            s.dict.remove(b"DecodeParms");
            s.set_plain_content(bytes);
        }
        total += n;
    }
    total
}

fn add_bleed(doc: &mut Document, mm: f64) -> Result<usize, RenderError> {
    let d = mm / MM;
    let ids: Vec<ObjectId> = doc.get_pages().into_values().collect();
    let mut done = 0;
    for id in ids {
        let b = page_box(doc, id);
        let (w, h) = if b.rotate == 90 || b.rotate == 270 { (b.h, b.w) } else { (b.w, b.h) };
        if d > w / 2.0 || d > h / 2.0 {
            continue;
        }
        let form = page_to_form(doc, id)?;
        let xs = [(1.0, d), (-1.0, d), (-1.0, 2.0 * w + d)];
        let ys = [(1.0, d), (-1.0, d), (-1.0, 2.0 * h + d)];
        let mut ops: Vec<Operation> = Vec::new();
        // the mirrored copies first, the real page last and on top
        for (i, &(sx, tx)) in xs.iter().enumerate().rev() {
            for (j, &(sy, ty)) in ys.iter().enumerate().rev() {
                let _ = (i, j);
                ops.push(Operation::new("q", vec![]));
                ops.push(Operation::new("cm", [sx, 0.0, 0.0, sy, tx, ty].iter().map(|&v| Object::Real(v as f32)).collect()));
                ops.push(Operation::new("Do", vec![Object::Name(b"Fm0".to_vec())]));
                ops.push(Operation::new("Q", vec![]));
            }
        }
        let sid = doc.add_object(Object::Stream(Stream::new(Dictionary::new(), (Content { operations: ops }).encode().map_err(|e| RenderError::Message(e.to_string()))?)));
        let (nw, nh) = (w + 2.0 * d, h + 2.0 * d);
        let r = |v: f64| Object::Real(v as f32);
        let mut xo = Dictionary::new();
        xo.set("Fm0", Object::Reference(form));
        let mut res = Dictionary::new();
        res.set("XObject", Object::Dictionary(xo));
        if let Ok(Object::Dictionary(p)) = doc.get_object_mut(id) {
            p.set("Contents", Object::Reference(sid));
            p.set("Resources", Object::Dictionary(res));
            p.set("MediaBox", Object::Array(vec![r(0.0), r(0.0), r(nw), r(nh)]));
            p.set("TrimBox", Object::Array(vec![r(d), r(d), r(d + w), r(d + h)]));
            p.set("BleedBox", Object::Array(vec![r(0.0), r(0.0), r(nw), r(nh)]));
            p.remove(b"CropBox");
            p.remove(b"Rotate");
        }
        done += 1;
    }
    Ok(done)
}

/// Writes a repaired copy of `src` to `out`; `src` itself is never touched.
pub fn fix(src: &Path, out: &Path, o: &FixOpts) -> Result<FixOutcome, RenderError> {
    let mut doc = Document::load(src)?;
    let mut r = FixOutcome { pages: doc.get_pages().len(), ..Default::default() };
    if o.black_to_k {
        r.text_changed = blacken_document(&mut doc);
    }
    if o.bleed_mm > 0.0 {
        r.bleed_pages = add_bleed(&mut doc, o.bleed_mm)?;
    }
    if r.text_changed == 0 && r.bleed_pages == 0 {
        return Err(RenderError::Message("Nothing needed fixing here.".into()));
    }
    doc.compress();
    doc.save(out)?;
    Ok(r)
}

#[cfg(test)]
mod tests {
    use super::*;

    /// One page, 100 × 100 pt: RGB black text in a non-embedded font, a 400 % CMYK square that
    /// runs to the page edge, plus a four-ink black line of text.
    fn sample(path: &Path) {
        let mut doc = Document::with_version("1.5");
        let pages_id = doc.new_object_id();
        let mut font = Dictionary::new();
        font.set("Type", Object::Name(b"Font".to_vec()));
        font.set("Subtype", Object::Name(b"Type1".to_vec()));
        font.set("BaseFont", Object::Name(b"Helvetica".to_vec()));
        let font_id = doc.add_object(Object::Dictionary(font));
        let mut fonts = Dictionary::new();
        fonts.set("F1", Object::Reference(font_id));
        let mut res = Dictionary::new();
        res.set("Font", Object::Dictionary(fonts));
        let content = "0 0 0 rg BT /F1 12 Tf 20 50 Td (Hello) Tj ET 1 1 1 1 k 0 0 40 40 re f 0.6 0.5 0.5 1 k BT /F1 10 Tf 20 20 Td (Rich) Tj ET";
        let cid = doc.add_object(Stream::new(Dictionary::new(), content.as_bytes().to_vec()));
        let mut p = Dictionary::new();
        p.set("Type", Object::Name(b"Page".to_vec()));
        p.set("Parent", Object::Reference(pages_id));
        p.set("MediaBox", Object::Array(vec![0.into(), 0.into(), 100.into(), 100.into()]));
        p.set("Resources", Object::Dictionary(res));
        p.set("Contents", Object::Reference(cid));
        let pid = doc.add_object(Object::Dictionary(p));
        let mut pages = Dictionary::new();
        pages.set("Type", Object::Name(b"Pages".to_vec()));
        pages.set("Kids", Object::Array(vec![Object::Reference(pid)]));
        pages.set("Count", Object::Integer(1));
        doc.objects.insert(pages_id, Object::Dictionary(pages));
        let mut cat = Dictionary::new();
        cat.set("Type", Object::Name(b"Catalog".to_vec()));
        cat.set("Pages", Object::Reference(pages_id));
        let cat_id = doc.add_object(Object::Dictionary(cat));
        doc.trailer.set("Root", Object::Reference(cat_id));
        doc.save(path).unwrap();
    }

    fn tmp(name: &str) -> std::path::PathBuf {
        std::env::temp_dir().join(format!("unikit_press_{name}_{}.pdf", std::process::id()))
    }

    #[test]
    fn finds_what_a_rip_would_choke_on() {
        let p = tmp("scan");
        sample(&p);
        let r = analyse(&p, 300.0).unwrap();
        let pg = &r.pages[0];
        assert_eq!(pg.rgb_black_text, 1);
        assert_eq!(pg.rich_text, 1);
        assert!(pg.tac_max >= 399.0 && pg.tac_over >= 1);
        assert_eq!(pg.fonts_missing, vec!["Helvetica".to_string()]);
        assert!(pg.edge_mm < 1.0, "square touches the page corner");
        let whats: Vec<&str> = r.findings.iter().map(|f| f.what.as_str()).collect();
        assert!(whats.iter().any(|w| w.contains("Black text is RGB")));
        assert!(whats.iter().any(|w| w.contains("four inks")));
        assert!(whats.iter().any(|w| w.contains("no bleed")));
        assert!(whats.iter().any(|w| w.contains("not embedded")));
        assert!(whats.iter().any(|w| w.contains("heavier than 300")));
        assert!(r.stop >= 4 && r.verdict.contains("to fix"));
        let _ = std::fs::remove_file(p);
    }

    #[test]
    fn black_text_goes_to_k_and_bleed_is_added() {
        let (a, b) = (tmp("src"), tmp("fixed"));
        sample(&a);
        let o = fix(&a, &b, &FixOpts { black_to_k: true, bleed_mm: 3.0 }).unwrap();
        assert_eq!(o.text_changed, 2);
        assert_eq!(o.bleed_pages, 1);
        let r = analyse(&b, 300.0).unwrap();
        let pg = &r.pages[0];
        assert_eq!(pg.rgb_black_text, 0);
        assert_eq!(pg.rich_text, 0);
        assert!(pg.bleed_mm > 2.9 && pg.bleed_mm < 3.1, "bleed {}", pg.bleed_mm);
        assert!((pg.w_mm - (100.0 * MM + 6.0)).abs() < 0.2);
        assert!(r.findings.iter().all(|f| !f.what.contains("no bleed")));
        let _ = (std::fs::remove_file(a), std::fs::remove_file(b));
    }

    #[test]
    fn a_clean_file_is_press_ready() {
        let p = tmp("clean");
        sample(&p);
        let r = judge(&[PageFacts { n: 1, w_mm: 90.0, h_mm: 50.0, edge_mm: 10.0, read: true, ..Default::default() }], false, 300.0);
        assert_eq!(r.verdict, "Press-ready");
        assert_eq!(r.findings[0].level, "ok");
        let _ = std::fs::remove_file(p);
    }

    /// `PRESS_PDF=file.pdf cargo test -p unikit-pdf real_file -- --ignored --nocapture`
    #[test]
    #[ignore]
    fn real_file() {
        let Ok(p) = std::env::var("PRESS_PDF") else { return };
        let r = analyse(Path::new(&p), 300.0).unwrap();
        println!("{} — {} pages", r.verdict, r.pages.len());
        for f in &r.findings {
            println!("[{}] {}  ({})", f.level, f.what, f.where_);
        }
    }
}
