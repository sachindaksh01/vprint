//! A content-stream interpreter: walks a page (and the forms it draws) keeping the full
//! graphics state, and reports every path, text run, picture, shading and form to a [`Sink`].
//! The analysis report, the selective flattener and the SVG writer are all sinks.

use std::collections::HashMap;
use std::rc::Rc;

use lopdf::{Dictionary, Document, Object, ObjectId};

use crate::content::{self, Op};
use crate::fonts::Font;
use crate::pdf::{self, M, Space, apply, deref, dict, get, get_name, mul, sub};

/// Where an event comes from: the index of the page-level operator that caused it (a `Do` of a
/// form counts as one operator for everything drawn inside), and the form nesting depth.
#[derive(Debug, Clone, Copy, Default)]
pub struct At {
    pub top: usize,
    pub depth: u8,
}

#[derive(Debug, Clone)]
pub struct Gs {
    pub ctm: M,
    pub fill_cs: Rc<Space>,
    pub fill: Vec<f64>,
    pub fill_pattern: Option<Object>,
    pub stroke_cs: Rc<Space>,
    pub stroke: Vec<f64>,
    pub stroke_pattern: Option<Object>,
    pub lw: f64,
    pub cap: i64,
    pub join: i64,
    pub miter: f64,
    pub dash: Vec<f64>,
    pub dash_phase: f64,
    /// Constant alpha for fills (`ca`) and strokes (`CA`).
    pub ca: f64,
    pub sa: f64,
    pub blend: String,
    pub smask: Option<Object>,
    pub op_fill: bool,
    pub op_stroke: bool,
    pub opm: i64,
    pub font: Option<Rc<Font>>,
    pub font_size: f64,
    pub tc: f64,
    pub tw: f64,
    pub th: f64,
    pub tl: f64,
    pub rise: f64,
    pub tr: i64,
    /// Inside a transparency group or soft-masked form (set by the interpreter for children).
    pub in_group: bool,
}

impl Gs {
    pub fn new(ctm: M) -> Gs {
        Gs {
            ctm,
            fill_cs: Rc::new(Space::Gray),
            fill: vec![0.0],
            fill_pattern: None,
            stroke_cs: Rc::new(Space::Gray),
            stroke: vec![0.0],
            stroke_pattern: None,
            lw: 1.0,
            cap: 0,
            join: 0,
            miter: 10.0,
            dash: vec![],
            dash_phase: 0.0,
            ca: 1.0,
            sa: 1.0,
            blend: "Normal".into(),
            smask: None,
            op_fill: false,
            op_stroke: false,
            opm: 0,
            font: None,
            font_size: 0.0,
            tc: 0.0,
            tw: 0.0,
            th: 1.0,
            tl: 0.0,
            rise: 0.0,
            tr: 0,
            in_group: false,
        }
    }
    /// Anything that needs the transparency model to look right.
    pub fn transparent(&self, fill: bool, stroke: bool) -> bool {
        (fill && self.ca < 0.999)
            || (stroke && self.sa < 0.999)
            || !matches!(self.blend.as_str(), "Normal" | "Compatible")
            || self.smask.is_some()
    }
}

#[derive(Debug, Clone, Copy, PartialEq)]
pub enum Seg {
    M(f64, f64),
    L(f64, f64),
    C(f64, f64, f64, f64, f64, f64),
    Z,
}

pub struct PathEv<'a> {
    pub segs: &'a [Seg],
    /// `Some(even_odd)` when filled.
    pub fill: Option<bool>,
    pub stroke: bool,
    /// `Some(even_odd)` when this path also becomes the clip.
    pub clip: Option<bool>,
    pub gs: &'a Gs,
    pub at: At,
}

pub struct TextEv<'a> {
    pub gs: &'a Gs,
    pub font: &'a Font,
    /// Text rendering matrix at the first glyph (text space → device).
    pub trm: M,
    pub codes: Vec<u32>,
    pub unicode: String,
    /// Total advance in text space units (before Th).
    pub advance: f64,
    pub at: At,
}

pub struct ImageEv<'a> {
    pub gs: &'a Gs,
    /// Image dictionary (inline images expanded to the long names).
    pub dict: &'a Dictionary,
    /// The XObject id, or None for an inline image.
    pub id: Option<ObjectId>,
    pub inline_data: Option<&'a [u8]>,
    pub res: &'a Dictionary,
    pub at: At,
}

pub struct FormEv<'a> {
    pub gs: &'a Gs,
    pub dict: &'a Dictionary,
    pub id: Option<ObjectId>,
    /// Form matrix already applied to `gs.ctm`.
    pub matrix: M,
    pub bbox: [f64; 4],
    pub group: bool,
    pub at: At,
}

#[allow(unused_variables)]
pub trait Sink {
    fn path(&mut self, ev: &PathEv) {}
    fn text(&mut self, ev: &TextEv) {}
    fn image(&mut self, ev: &ImageEv) {}
    fn shading(&mut self, gs: &Gs, sh: &Object, res: &Dictionary, at: At) {}
    /// Return false to skip the form's contents.
    fn form_begin(&mut self, ev: &FormEv) -> bool {
        true
    }
    fn form_end(&mut self, ev: &FormEv) {}
    fn save(&mut self) {}
    fn restore(&mut self) {}
    fn unsupported(&mut self, what: &str, at: At) {}
}

pub struct Interp<'a, S: Sink> {
    pub doc: &'a Document,
    pub sink: &'a mut S,
    fonts: HashMap<Vec<u8>, Rc<Font>>,
    budget: i64,
    form_stack: Vec<ObjectId>,
}

const OP_BUDGET: i64 = 8_000_000;

impl<'a, S: Sink> Interp<'a, S> {
    pub fn new(doc: &'a Document, sink: &'a mut S) -> Self {
        Interp {
            doc,
            sink,
            fonts: HashMap::new(),
            budget: OP_BUDGET,
            form_stack: vec![],
        }
    }

    /// Runs a page. `base` is the matrix from PDF user space to the output space.
    pub fn page(&mut self, page: ObjectId, base: M) -> Vec<Op> {
        let bytes = pdf::page_content(self.doc, page);
        let ops = content::parse(&bytes);
        let res = pdf::resources(self.doc, page);
        let mut gs = Gs::new(base);
        self.run(&ops, &res, &mut gs, 0, None);
        ops
    }

    fn font(&mut self, res: &Dictionary, key: &[u8]) -> Option<Rc<Font>> {
        let fonts = sub(self.doc, res, b"Font")?;
        let o = fonts.get(key).ok()?;
        let cache_key = match o {
            Object::Reference(id) => format!("{}:{}", id.0, id.1).into_bytes(),
            _ => [b"inline:".as_slice(), key].concat(),
        };
        if let Some(f) = self.fonts.get(&cache_key) {
            return Some(f.clone());
        }
        let f = Rc::new(Font::load(self.doc, o));
        self.fonts.insert(cache_key, f.clone());
        Some(f)
    }

    pub fn run(
        &mut self,
        ops: &[Op],
        res: &Dictionary,
        gs: &mut Gs,
        depth: u8,
        top: Option<usize>,
    ) {
        let doc = self.doc;
        let mut stack: Vec<Gs> = Vec::new();
        let mut path: Vec<Seg> = Vec::new();
        let mut cur = (0.0, 0.0);
        let mut start = (0.0, 0.0);
        let mut clip: Option<bool> = None;
        let mut tm = pdf::ID;
        let mut tlm = pdf::ID;
        for (i, op) in ops.iter().enumerate() {
            self.budget -= 1;
            if self.budget < 0 {
                self.sink.unsupported(
                    "content too large: stopped reading",
                    At {
                        top: top.unwrap_or(i),
                        depth,
                    },
                );
                return;
            }
            let at = At {
                top: top.unwrap_or(i),
                depth,
            };
            let a = |k: usize| op.num(k);
            match op.name.as_str() {
                "q" => {
                    stack.push(gs.clone());
                    self.sink.save();
                }
                "Q" => {
                    if let Some(g) = stack.pop() {
                        *gs = g;
                        self.sink.restore();
                    }
                }
                "cm" => gs.ctm = mul(&[a(0), a(1), a(2), a(3), a(4), a(5)], &gs.ctm),
                "w" => gs.lw = a(0),
                "J" => gs.cap = a(0) as i64,
                "j" => gs.join = a(0) as i64,
                "M" => gs.miter = a(0),
                "d" => {
                    gs.dash = op
                        .args
                        .first()
                        .map(|o| pdf::nums(doc, o))
                        .unwrap_or_default();
                    gs.dash_phase = a(1);
                }
                "gs" => {
                    if let Some(eg) = op.name_arg(0).and_then(|n| {
                        sub(doc, res, b"ExtGState")
                            .and_then(|e| e.get(n).ok())
                            .and_then(|o| dict(doc, o))
                    }) {
                        self.ext_gstate(eg, gs, res);
                    }
                }
                // path construction
                "m" => {
                    cur = (a(0), a(1));
                    start = cur;
                    path.push(Seg::M(a(0), a(1)));
                }
                "l" => {
                    cur = (a(0), a(1));
                    path.push(Seg::L(a(0), a(1)));
                }
                "c" => {
                    cur = (a(4), a(5));
                    path.push(Seg::C(a(0), a(1), a(2), a(3), a(4), a(5)));
                }
                "v" => {
                    path.push(Seg::C(cur.0, cur.1, a(0), a(1), a(2), a(3)));
                    cur = (a(2), a(3));
                }
                "y" => {
                    path.push(Seg::C(a(0), a(1), a(2), a(3), a(2), a(3)));
                    cur = (a(2), a(3));
                }
                "h" => {
                    path.push(Seg::Z);
                    cur = start;
                }
                "re" => {
                    let (x, y, w, h) = (a(0), a(1), a(2), a(3));
                    path.extend([
                        Seg::M(x, y),
                        Seg::L(x + w, y),
                        Seg::L(x + w, y + h),
                        Seg::L(x, y + h),
                        Seg::Z,
                    ]);
                    cur = (x, y);
                    start = cur;
                }
                "W" => clip = Some(false),
                "W*" => clip = Some(true),
                "S" | "s" | "f" | "F" | "f*" | "B" | "B*" | "b" | "b*" | "n" => {
                    if matches!(op.name.as_str(), "s" | "b" | "b*") {
                        path.push(Seg::Z);
                    }
                    let fill = match op.name.as_str() {
                        "f" | "F" | "B" | "b" => Some(false),
                        "f*" | "B*" | "b*" => Some(true),
                        _ => None,
                    };
                    let stroke = matches!(op.name.as_str(), "S" | "s" | "B" | "B*" | "b" | "b*");
                    if !path.is_empty() {
                        self.sink.path(&PathEv {
                            segs: &path,
                            fill,
                            stroke,
                            clip,
                            gs,
                            at,
                        });
                    }
                    path.clear();
                    clip = None;
                }
                // colour
                "CS" | "cs" => {
                    let sp = op
                        .args
                        .first()
                        .map(|o| Space::parse(doc, o, res))
                        .unwrap_or(Space::Gray);
                    let init = sp.initial();
                    if op.name == "CS" {
                        gs.stroke_cs = Rc::new(sp);
                        gs.stroke = init;
                        gs.stroke_pattern = None;
                    } else {
                        gs.fill_cs = Rc::new(sp);
                        gs.fill = init;
                        gs.fill_pattern = None;
                    }
                }
                "SC" | "SCN" | "sc" | "scn" => {
                    let vals: Vec<f64> = op.args.iter().filter_map(pdf::f).collect();
                    let pat = op
                        .args
                        .last()
                        .and_then(|o| o.as_name().ok())
                        .and_then(|n| sub(doc, res, b"Pattern").and_then(|p| p.get(n).ok()))
                        .map(|o| deref(doc, o).clone());
                    if op.name.starts_with('S') {
                        gs.stroke = vals;
                        gs.stroke_pattern = pat;
                    } else {
                        gs.fill = vals;
                        gs.fill_pattern = pat;
                    }
                }
                "G" | "g" | "RG" | "rg" | "K" | "k" => {
                    let sp = match op.name.as_str() {
                        "G" | "g" => Space::Gray,
                        "RG" | "rg" => Space::Rgb,
                        _ => Space::Cmyk,
                    };
                    if op.name.chars().all(|c| c.is_ascii_uppercase()) {
                        gs.stroke_cs = Rc::new(sp);
                        gs.stroke = op.nums();
                        gs.stroke_pattern = None;
                    } else {
                        gs.fill_cs = Rc::new(sp);
                        gs.fill = op.nums();
                        gs.fill_pattern = None;
                    }
                }
                // text
                "BT" => {
                    tm = pdf::ID;
                    tlm = pdf::ID;
                }
                "ET" => {}
                "Tf" => {
                    gs.font = op.name_arg(0).and_then(|n| self.font(res, n));
                    gs.font_size = a(1);
                }
                "Tc" => gs.tc = a(0),
                "Tw" => gs.tw = a(0),
                "Tz" => gs.th = a(0) / 100.0,
                "TL" => gs.tl = a(0),
                "Ts" => gs.rise = a(0),
                "Tr" => gs.tr = a(0) as i64,
                "Td" | "TD" => {
                    if op.name == "TD" {
                        gs.tl = -a(1);
                    }
                    tlm = mul(&[1.0, 0.0, 0.0, 1.0, a(0), a(1)], &tlm);
                    tm = tlm;
                }
                "Tm" => {
                    tlm = [a(0), a(1), a(2), a(3), a(4), a(5)];
                    tm = tlm;
                }
                "T*" => {
                    tlm = mul(&[1.0, 0.0, 0.0, 1.0, 0.0, -gs.tl], &tlm);
                    tm = tlm;
                }
                "Tj" | "TJ" | "'" | "\"" => {
                    if op.name == "'" || op.name == "\"" {
                        if op.name == "\"" {
                            gs.tw = a(0);
                            gs.tc = a(1);
                        }
                        tlm = mul(&[1.0, 0.0, 0.0, 1.0, 0.0, -gs.tl], &tlm);
                        tm = tlm;
                    }
                    let items: Vec<Object> = match (op.name.as_str(), op.args.last()) {
                        ("TJ", Some(Object::Array(v))) => v.clone(),
                        (_, Some(o @ Object::String(..))) => vec![o.clone()],
                        _ => vec![],
                    };
                    self.show(&items, gs, &mut tm, at);
                }
                // pictures, forms, shadings
                "Do" => {
                    let Some(n) = op.name_arg(0) else { continue };
                    let Some(xo) = sub(doc, res, b"XObject") else {
                        continue;
                    };
                    let Ok(r) = xo.get(n) else { continue };
                    let id = r.as_reference().ok();
                    let Some(s) = pdf::stream(doc, r) else {
                        continue;
                    };
                    match get_name(doc, &s.dict, b"Subtype").as_deref() {
                        Some("Image") => self.sink.image(&ImageEv {
                            gs,
                            dict: &s.dict,
                            id,
                            inline_data: None,
                            res,
                            at,
                        }),
                        Some("Form") => {
                            if depth > 12 || id.is_some_and(|i| self.form_stack.contains(&i)) {
                                self.sink
                                    .unsupported("form nesting too deep or recursive", at);
                                continue;
                            }
                            let fm = pdf::get_nums(doc, &s.dict, b"Matrix");
                            let matrix = if fm.len() == 6 {
                                [fm[0], fm[1], fm[2], fm[3], fm[4], fm[5]]
                            } else {
                                pdf::ID
                            };
                            let bb = pdf::get_nums(doc, &s.dict, b"BBox");
                            let bbox = if bb.len() == 4 {
                                [
                                    bb[0].min(bb[2]),
                                    bb[1].min(bb[3]),
                                    bb[0].max(bb[2]),
                                    bb[1].max(bb[3]),
                                ]
                            } else {
                                [0.0, 0.0, 0.0, 0.0]
                            };
                            let group = sub(doc, &s.dict, b"Group")
                                .and_then(|g| get_name(doc, g, b"S"))
                                .as_deref()
                                == Some("Transparency");
                            let mut inner = gs.clone();
                            inner.ctm = mul(&matrix, &gs.ctm);
                            if group {
                                inner.in_group = true;
                            }
                            let ev = FormEv {
                                gs: &inner,
                                dict: &s.dict,
                                id,
                                matrix,
                                bbox,
                                group,
                                at,
                            };
                            if self.sink.form_begin(&ev) {
                                let fres = sub(doc, &s.dict, b"Resources")
                                    .cloned()
                                    .unwrap_or_else(|| res.clone());
                                let fops = content::parse(&pdf::content_bytes(s));
                                if let Some(i) = id {
                                    self.form_stack.push(i);
                                }
                                // group alpha / blend / soft mask apply to the group as a whole
                                let mut child = inner.clone();
                                if group {
                                    child.ca = 1.0;
                                    child.sa = 1.0;
                                    child.blend = "Normal".into();
                                    child.smask = None;
                                }
                                self.run(&fops, &fres, &mut child, depth + 1, Some(at.top));
                                self.form_stack.pop();
                            }
                            self.sink.form_end(&FormEv {
                                gs: &inner,
                                dict: &s.dict,
                                id,
                                matrix,
                                bbox,
                                group,
                                at,
                            });
                        }
                        _ => {}
                    }
                }
                "BI" => {
                    if let (Some(Object::Dictionary(d)), Some(Object::String(data, _))) =
                        (op.args.first(), op.args.get(1))
                    {
                        let ex = content::expand_inline(d);
                        self.sink.image(&ImageEv {
                            gs,
                            dict: &ex,
                            id: None,
                            inline_data: Some(data),
                            res,
                            at,
                        });
                    }
                }
                "sh" => {
                    if let Some(sh) = op
                        .name_arg(0)
                        .and_then(|n| sub(doc, res, b"Shading").and_then(|s| s.get(n).ok()))
                    {
                        self.sink.shading(gs, deref(doc, sh), res, at);
                    }
                }
                _ => {}
            }
        }
        // unbalanced q: close the sink's groups too
        for _ in 0..stack.len() {
            self.sink.restore();
        }
    }

    fn ext_gstate(&mut self, eg: &Dictionary, gs: &mut Gs, _res: &Dictionary) {
        let doc = self.doc;
        let n = |k: &[u8]| get(doc, eg, k).and_then(pdf::f);
        if let Some(v) = n(b"LW") {
            gs.lw = v;
        }
        if let Some(v) = n(b"LC") {
            gs.cap = v as i64;
        }
        if let Some(v) = n(b"LJ") {
            gs.join = v as i64;
        }
        if let Some(v) = n(b"ML") {
            gs.miter = v;
        }
        if let Some(v) = n(b"ca") {
            gs.ca = v;
        }
        if let Some(v) = n(b"CA") {
            gs.sa = v;
        }
        if let Some(v) = n(b"OPM") {
            gs.opm = v as i64;
        }
        if let Some(Object::Boolean(b)) = get(doc, eg, b"OP") {
            gs.op_stroke = *b;
            if !eg.has(b"op") {
                gs.op_fill = *b;
            }
        }
        if let Some(Object::Boolean(b)) = get(doc, eg, b"op") {
            gs.op_fill = *b;
        }
        match get(doc, eg, b"BM") {
            Some(Object::Name(b)) => gs.blend = String::from_utf8_lossy(b).to_string(),
            Some(Object::Array(v)) => {
                gs.blend = v
                    .first()
                    .and_then(pdf::name)
                    .unwrap_or_else(|| "Normal".into())
            }
            _ => {}
        }
        match get(doc, eg, b"SMask") {
            Some(Object::Name(n)) if n == b"None" => gs.smask = None,
            Some(o @ Object::Dictionary(_)) => gs.smask = Some(o.clone()),
            _ => {}
        }
        if let Some(Object::Array(v)) = get(doc, eg, b"D") {
            gs.dash = v.first().map(|o| pdf::nums(doc, o)).unwrap_or_default();
            gs.dash_phase = v.get(1).and_then(pdf::f).unwrap_or(0.0);
        }
    }

    fn show(&mut self, items: &[Object], gs: &Gs, tm: &mut M, at: At) {
        let Some(font) = gs.font.clone() else { return };
        let fs = gs.font_size;
        let start_tm = *tm;
        let mut codes_all = Vec::new();
        let mut uni = String::new();
        let mut adv_total = 0.0;
        let simple = font.info.subtype != "Type0";
        for it in items {
            match it {
                Object::String(b, _) => {
                    for c in font.codes(b) {
                        let w0 = font.width(c);
                        let word = if simple && c == 32 || !simple && b.len() == 1 && c == 32 {
                            gs.tw
                        } else {
                            0.0
                        };
                        let tx = (w0 * fs + gs.tc + word) * gs.th;
                        *tm = mul(&[1.0, 0.0, 0.0, 1.0, tx, 0.0], tm);
                        adv_total += tx;
                        codes_all.push(c);
                        uni.push_str(&font.unicode(c));
                    }
                }
                o => {
                    if let Some(v) = pdf::f(o) {
                        let tx = -v / 1000.0 * fs * gs.th;
                        *tm = mul(&[1.0, 0.0, 0.0, 1.0, tx, 0.0], tm);
                        adv_total += tx;
                    }
                }
            }
        }
        if codes_all.is_empty() {
            return;
        }
        let trm = mul(
            &mul(&[fs * gs.th, 0.0, 0.0, fs, 0.0, gs.rise], &start_tm),
            &gs.ctm,
        );
        self.sink.text(&TextEv {
            gs,
            font: &font,
            trm,
            codes: codes_all,
            unicode: uni,
            advance: adv_total,
            at,
        });
    }
}

/// Device bbox of path segments under `m`.
pub fn path_bbox(segs: &[Seg], m: &M) -> Option<[f64; 4]> {
    let mut b: Option<[f64; 4]> = None;
    let mut add = |x: f64, y: f64| {
        let (x, y) = apply(m, x, y);
        b = Some(match b {
            None => [x, y, x, y],
            Some(v) => [v[0].min(x), v[1].min(y), v[2].max(x), v[3].max(y)],
        });
    };
    for s in segs {
        match *s {
            Seg::M(x, y) | Seg::L(x, y) => add(x, y),
            Seg::C(a, b2, c, d, e, f) => {
                add(a, b2);
                add(c, d);
                add(e, f);
            }
            Seg::Z => {}
        }
    }
    b
}

/// Device bbox of a unit square under `m` (images, form bboxes).
pub fn rect_bbox(r: [f64; 4], m: &M) -> [f64; 4] {
    let pts = [
        apply(m, r[0], r[1]),
        apply(m, r[2], r[1]),
        apply(m, r[2], r[3]),
        apply(m, r[0], r[3]),
    ];
    let xs = pts.iter().map(|p| p.0);
    let ys = pts.iter().map(|p| p.1);
    [
        xs.clone().fold(f64::MAX, f64::min),
        ys.clone().fold(f64::MAX, f64::min),
        xs.fold(f64::MIN, f64::max),
        ys.fold(f64::MIN, f64::max),
    ]
}

/// The doc helper used by sinks that need to look objects up.
pub fn shading_dict<'a>(doc: &'a Document, o: &'a Object) -> Option<&'a Dictionary> {
    dict(doc, o)
}
