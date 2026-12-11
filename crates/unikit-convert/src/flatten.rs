//! Selective flattening. Only the page-level objects that the chosen output cannot carry
//! (transparency, blend modes, soft masks, mesh shadings, tiling patterns) are replaced, each by
//! a picture of exactly its own area. Everything else stays as vectors, byte for byte.
//!
//! How one object is flattened, keeping the stacking order right:
//! * forms (XObjects) that hold flagged objects are first opened up into the page content, so a
//!   single effect deep inside a big form does not turn the whole form into a picture;
//! * the picture is a render of the page **cut off right after that object**: everything under
//!   the object plus the object itself, and nothing painted later (later objects are still drawn
//!   on top, as vectors, as before);
//! * only the object's own box is rendered (the page box is set to it), at the chosen dpi;
//! * objects with 0 % opacity paint nothing and are simply removed.
//!
//! Each replacement is reported with page, reason, place and resolution.

use std::collections::{BTreeMap, BTreeSet};
use std::path::Path;
use std::sync::atomic::AtomicBool;

use lopdf::{Dictionary, Document, Object, ObjectId, Stream};
use serde::{Deserialize, Serialize};

use crate::content::{self, Op};
use crate::interp::{At, FormEv, Gs, ImageEv, Interp, PathEv, Sink, TextEv, path_bbox, rect_bbox};
use crate::pdf::{self, M, dict, get, invert, mul};
use crate::engine;
use crate::{Error, Result};

#[derive(Debug, Clone, Copy, Serialize, Deserialize, Default)]
#[serde(rename_all = "camelCase")]
pub struct What {
    /// Constant opacity below 100 % (fill or stroke).
    pub alpha: bool,
    pub blend: bool,
    pub soft_mask: bool,
    /// Pictures carrying their own soft mask.
    pub image_alpha: bool,
    /// Shading types 1 and 4–7.
    pub mesh: bool,
    pub tiling: bool,
}

impl What {
    pub fn all() -> What {
        What { alpha: true, blend: true, soft_mask: true, image_alpha: true, mesh: true, tiling: true }
    }
    /// What CorelDRAW imports badly: blend modes, soft masks, mesh gradients.
    pub fn corel(alpha: bool) -> What {
        What { alpha, blend: true, soft_mask: true, image_alpha: false, mesh: true, tiling: false }
    }
    pub fn any(&self) -> bool {
        self.alpha || self.blend || self.soft_mask || self.image_alpha || self.mesh || self.tiling
    }
}

#[derive(Debug, Clone, Copy, Serialize, Deserialize, PartialEq, Default)]
#[serde(rename_all = "lowercase")]
pub enum RasterColor {
    #[default]
    Auto,
    Cmyk,
    Rgb,
}

#[derive(Debug, Clone, Serialize)]
#[serde(rename_all = "camelCase")]
pub struct Flattened {
    pub page: usize,
    pub kinds: Vec<String>,
    /// x, y, width, height in mm from the page's lower-left corner.
    pub mm: [f64; 4],
    pub area_pct: f64,
    pub dpi: f64,
    pub color: String,
}

#[derive(Debug, Clone, Serialize, Default)]
#[serde(rename_all = "camelCase")]
pub struct FlattenReport {
    pub objects: Vec<Flattened>,
    /// Objects with 0 % opacity that were removed (they paint nothing).
    pub invisible_removed: usize,
    /// Forms opened into the page so only the flagged objects inside them became pictures.
    pub forms_opened: usize,
    /// Pattern fills (usually a picture inside text) turned into the shape as a clip with the
    /// picture inside: the outlines stay vectors.
    pub patterns_clipped: usize,
    pub pages_changed: Vec<usize>,
    pub notes: Vec<String>,
}

#[derive(Default, Debug)]
struct Hit {
    kinds: BTreeSet<String>,
    bbox: Option<[f64; 4]>,
    ctm: Option<M>,
    /// Some flagged event came from inside a form (depth > 0).
    inside: bool,
    /// The form's own group effect (alpha / blend / mask at the `Do`) is flagged.
    group_level: bool,
    /// Every event of this operator paints nothing (0 % opacity).
    invisible: bool,
    /// The page-level `Do` itself carries opacity, a blend mode or a soft mask.
    do_effect: bool,
    /// A page-level fill whose only problem is a tiling pattern: the pattern, the CTM, even-odd,
    /// and the path's box on the page. Such a fill can become a clip with the tile inside.
    tile: Option<(Object, M, bool, [f64; 4])>,
}

struct Find<'a> {
    doc: &'a Document,
    what: What,
    hits: BTreeMap<usize, Hit>,
    clip: Vec<Option<[f64; 4]>>,
    cmyk_ops: usize,
    rgb_ops: usize,
}

fn union(a: Option<[f64; 4]>, b: [f64; 4]) -> [f64; 4] {
    match a {
        None => b,
        Some(a) => [a[0].min(b[0]), a[1].min(b[1]), a[2].max(b[2]), a[3].max(b[3])],
    }
}
fn inter(a: Option<[f64; 4]>, b: [f64; 4]) -> [f64; 4] {
    match a {
        None => b,
        Some(a) => [a[0].max(b[0]), a[1].max(b[1]), a[2].min(b[2]), a[3].min(b[3])],
    }
}

/// Paints nothing at all: every channel it would paint is at 0 % opacity.
fn invisible(gs: &Gs, fill: bool, stroke: bool) -> bool {
    (fill || stroke) && (!fill || gs.ca <= 0.001) && (!stroke || gs.sa <= 0.001)
}

impl Find<'_> {
    fn reasons(&self, gs: &Gs, fill: bool, stroke: bool) -> Vec<String> {
        let mut r = Vec::new();
        let w = self.what;
        if invisible(gs, fill, stroke) {
            return r;
        }
        let a = if fill { gs.ca } else { gs.sa };
        if w.alpha && ((fill && gs.ca < 0.999) || (stroke && gs.sa < 0.999)) {
            r.push(format!("opacity {:.0}%", 100.0 * a));
        }
        if w.blend && !matches!(gs.blend.as_str(), "Normal" | "Compatible") {
            r.push(format!("blend mode {}", gs.blend));
        }
        if w.soft_mask && gs.smask.is_some() {
            r.push("soft mask".into());
        }
        for p in [fill.then_some(&gs.fill_pattern), stroke.then_some(&gs.stroke_pattern)].into_iter().flatten().flatten() {
            if let Some(d) = dict(self.doc, p) {
                match get(self.doc, d, b"PatternType").and_then(|o| o.as_i64().ok()) {
                    Some(1) if w.tiling => r.push("tiling pattern".into()),
                    Some(2) if w.mesh => {
                        let t = pdf::sub(self.doc, d, b"Shading").and_then(|s| get(self.doc, s, b"ShadingType")).and_then(|o| o.as_i64().ok()).unwrap_or(0);
                        if t == 1 || t >= 4 {
                            r.push(format!("mesh shading (type {t})"));
                        }
                    }
                    _ => {}
                }
            }
        }
        r
    }

    fn hit(&mut self, at: At, kinds: Vec<String>, bbox: Option<[f64; 4]>, ctm: Option<M>, group_level: bool, inv: bool) {
        if kinds.is_empty() && !inv {
            return;
        }
        let clip = self.clip.last().copied().flatten();
        let fresh = !self.hits.contains_key(&at.top);
        let h = self.hits.entry(at.top).or_default();
        if fresh {
            h.invisible = true;
        }
        h.invisible &= inv && kinds.is_empty() && at.depth == 0;
        if !kinds.is_empty() && at.depth > 0 {
            h.inside = true;
        }
        h.kinds.extend(kinds);
        if let Some(b) = bbox {
            h.bbox = Some(union(h.bbox, inter(clip, b)));
        }
        h.group_level |= group_level && at.depth == 0;
        if at.depth == 0 && h.ctm.is_none() {
            h.ctm = ctm;
        }
    }

    fn colour(&mut self, gs: &Gs) {
        match gs.fill_cs.model() {
            "cmyk" | "spot" => self.cmyk_ops += 1,
            "rgb" => self.rgb_ops += 1,
            _ => {}
        }
    }
}

impl Sink for Find<'_> {
    fn save(&mut self) {
        let c = self.clip.last().copied().flatten();
        self.clip.push(c);
    }
    fn restore(&mut self) {
        if self.clip.len() > 1 {
            self.clip.pop();
        }
    }
    fn path(&mut self, ev: &PathEv) {
        let bb = path_bbox(ev.segs, &ev.gs.ctm).map(|b| {
            let pad = if ev.stroke { ev.gs.lw * pdf::scale_of(&ev.gs.ctm) / 2.0 * ev.gs.miter.clamp(1.0, 4.0) + 0.5 } else { 0.5 };
            [b[0] - pad, b[1] - pad, b[2] + pad, b[3] + pad]
        });
        if ev.fill.is_some() || ev.stroke {
            self.colour(ev.gs);
            let k = self.reasons(ev.gs, ev.fill.is_some(), ev.stroke);
            let inv = invisible(ev.gs, ev.fill.is_some(), ev.stroke);
            let only_tiling = k.len() == 1 && k[0] == "tiling pattern";
            self.hit(ev.at, k, bb, Some(ev.gs.ctm), false, inv);
            if let (true, Some(eo), false, None, 0, Some(p), Some(b)) = (only_tiling, ev.fill, ev.stroke, ev.clip, ev.at.depth, ev.gs.fill_pattern.clone(), path_bbox(ev.segs, &ev.gs.ctm)) {
                if let Some(h) = self.hits.get_mut(&ev.at.top) {
                    h.tile = Some((p, ev.gs.ctm, eo, b));
                }
            }
        }
        if ev.clip.is_some() {
            if let Some(b) = path_bbox(ev.segs, &ev.gs.ctm) {
                let c = inter(self.clip.last().copied().flatten(), b);
                if let Some(last) = self.clip.last_mut() {
                    *last = Some(c);
                }
            }
        }
    }
    fn text(&mut self, ev: &TextEv) {
        let m = ev.trm;
        let adv = ev.advance / ev.gs.font_size.max(1e-6) / ev.gs.th.max(1e-6);
        let mut b: Option<[f64; 4]> = None;
        for (x, y) in [(0.0, -0.3), (adv, -0.3), (0.0, 1.0), (adv, 1.0)] {
            let p = pdf::apply(&m, x, y);
            b = Some(union(b, [p.0, p.1, p.0, p.1]));
        }
        let fill = matches!(ev.gs.tr, 0 | 2 | 4 | 6);
        let stroke = matches!(ev.gs.tr, 1 | 2 | 5 | 6);
        if fill || stroke {
            let k = self.reasons(ev.gs, fill, stroke);
            // text inside BT…ET is never removed piecemeal
            self.hit(ev.at, k, b, Some(ev.gs.ctm), false, false);
        }
    }
    fn image(&mut self, ev: &ImageEv) {
        let inv = invisible(ev.gs, true, false);
        let mut k = self.reasons(ev.gs, true, false);
        if self.what.image_alpha && (ev.dict.has(b"SMask") || ev.dict.has(b"SMaskInData")) && !inv {
            k.push("picture with soft mask".into());
        }
        self.hit(ev.at, k, Some(rect_bbox([0.0, 0.0, 1.0, 1.0], &ev.gs.ctm)), Some(ev.gs.ctm), false, inv);
    }
    fn shading(&mut self, gs: &Gs, sh: &Object, _res: &Dictionary, at: At) {
        let t = dict(self.doc, sh).and_then(|d| get(self.doc, d, b"ShadingType")).and_then(|o| o.as_i64().ok()).unwrap_or(0);
        let inv = invisible(gs, true, false);
        let mut k = self.reasons(gs, true, false);
        if self.what.mesh && (t == 1 || t >= 4) && !inv {
            k.push(format!("mesh shading (type {t})"));
        }
        let bb = dict(self.doc, sh).map(|d| pdf::get_nums(self.doc, d, b"BBox")).filter(|v| v.len() == 4).map(|v| rect_bbox([v[0], v[1], v[2], v[3]], &gs.ctm));
        let clip = self.clip.last().copied().flatten();
        let b = match (clip, bb) {
            (Some(c), Some(b)) => Some(inter(Some(c), b)),
            (Some(c), None) => Some(c),
            (None, b) => b,
        };
        self.hit(at, k, b.or(Some([-1e6, -1e6, 1e6, 1e6])), Some(gs.ctm), false, inv);
    }
    fn form_begin(&mut self, ev: &FormEv) -> bool {
        let b = rect_bbox(ev.bbox, &ev.gs.ctm);
        let c = inter(self.clip.last().copied().flatten(), b);
        self.clip.push(Some(c));
        let top_ctm = invert(&ev.matrix).map(|i| mul(&i, &ev.gs.ctm));
        // a transparency group is drawn as a whole with the alpha / blend / mask at the Do
        if ev.group {
            let k = self.reasons(ev.gs, true, true);
            if !k.is_empty() {
                self.hit(ev.at, k, Some(c), top_ctm, true, false);
            }
        }
        if ev.at.depth == 0 {
            let g = ev.gs;
            let effect = g.ca < 0.999 || g.sa < 0.999 || g.smask.is_some() || !matches!(g.blend.as_str(), "Normal" | "Compatible");
            let h = self.hits.entry(ev.at.top).or_default();
            if h.kinds.is_empty() && !h.inside {
                h.invisible = false;
            }
            h.do_effect |= effect;
            if h.ctm.is_none() {
                h.ctm = top_ctm;
            }
        }
        true
    }
    fn form_end(&mut self, ev: &FormEv) {
        if self.clip.len() > 1 {
            self.clip.pop();
        }
        if ev.at.depth == 0 {
            if let Some(h) = self.hits.get_mut(&ev.at.top) {
                h.ctm = invert(&ev.matrix).map(|i| mul(&i, &ev.gs.ctm));
            }
        }
    }
}

fn fmt(v: f64) -> String {
    let s = format!("{v:.6}");
    let s = s.trim_end_matches('0').trim_end_matches('.').to_string();
    if s == "-0" { "0".into() } else { s }
}

/* ───────── writing operands back ───────── */

fn write_name(out: &mut Vec<u8>, n: &[u8]) {
    out.push(b'/');
    for &c in n {
        if c <= b' ' || c >= 127 || b"()<>[]{}/%#".contains(&c) {
            out.extend_from_slice(format!("#{c:02X}").as_bytes());
        } else {
            out.push(c);
        }
    }
}

fn write_obj(out: &mut Vec<u8>, o: &Object) {
    match o {
        Object::Null => out.extend_from_slice(b"null"),
        Object::Boolean(b) => out.extend_from_slice(if *b { b"true" } else { b"false" }),
        Object::Integer(i) => out.extend_from_slice(i.to_string().as_bytes()),
        Object::Real(r) => out.extend_from_slice(fmt(*r as f64).as_bytes()),
        Object::Name(n) => write_name(out, n),
        Object::String(s, _) => {
            out.push(b'<');
            for c in s {
                out.extend_from_slice(format!("{c:02X}").as_bytes());
            }
            out.push(b'>');
        }
        Object::Array(a) => {
            out.push(b'[');
            for (i, x) in a.iter().enumerate() {
                if i > 0 {
                    out.push(b' ');
                }
                write_obj(out, x);
            }
            out.push(b']');
        }
        Object::Dictionary(d) => {
            out.extend_from_slice(b"<<");
            for (k, v) in d.iter() {
                write_name(out, k);
                out.push(b' ');
                write_obj(out, v);
                out.push(b' ');
            }
            out.extend_from_slice(b">>");
        }
        Object::Reference(r) => out.extend_from_slice(format!("{} {} R", r.0, r.1).as_bytes()),
        Object::Stream(_) => {}
    }
}

/// Which operand of an operator names a resource, and in which category.
fn resource_operand(op: &Op) -> Option<(usize, &'static [u8])> {
    let last = op.args.len().checked_sub(1)?;
    match op.name.as_str() {
        "Tf" => Some((0, b"Font")),
        "gs" => Some((0, b"ExtGState")),
        "cs" | "CS" => Some((0, b"ColorSpace")),
        "scn" | "SCN" if matches!(op.args.get(last), Some(Object::Name(_))) => Some((last, b"Pattern")),
        "sh" => Some((0, b"Shading")),
        "Do" => Some((0, b"XObject")),
        "BDC" | "DP" if matches!(op.args.get(1), Some(Object::Name(_))) => Some((1, b"Properties")),
        _ => None,
    }
}

const CATEGORIES: [&[u8]; 7] = [b"Font", b"ExtGState", b"ColorSpace", b"Pattern", b"Shading", b"XObject", b"Properties"];

type Renames = BTreeMap<(Vec<u8>, Vec<u8>), Vec<u8>>;

/// Merges `form_res` into `page_res`; returns the renames needed in the form's content.
/// `net` maps the form's space to the page's: patterns are tied to the space of the content
/// that uses them, so each one gets a copy with its matrix moved into page space.
fn merge_resources(doc: &mut Document, page_res: &mut Dictionary, form_res: &Dictionary, tag: usize, net: M) -> Renames {
    let mut renames = BTreeMap::new();
    let moved = net.iter().zip(pdf::ID.iter()).any(|(a, b)| (a - b).abs() > 1e-9);
    for cat in CATEGORIES {
        let Some(fcat) = pdf::sub(doc, form_res, cat).cloned() else { continue };
        let mut pcat = pdf::sub(doc, page_res, cat).cloned().unwrap_or_default();
        for (k, v) in fcat.iter() {
            let fresh_key = |pcat: &Dictionary| {
                let mut n = 1;
                let mut nk = format!("{}_v{tag}", String::from_utf8_lossy(k)).into_bytes();
                while pcat.has(&nk) {
                    n += 1;
                    nk = format!("{}_v{tag}_{n}", String::from_utf8_lossy(k)).into_bytes();
                }
                nk
            };
            if cat == b"Pattern" && moved {
                let obj = match v {
                    Object::Reference(id) => doc.get_object(*id).ok().cloned(),
                    o => Some(o.clone()),
                };
                let Some(mut obj) = obj else { continue };
                let d = match &mut obj {
                    Object::Stream(st) => Some(&mut st.dict),
                    Object::Dictionary(d) => Some(d),
                    _ => None,
                };
                if let Some(d) = d {
                    let pm = d.get(b"Matrix").ok().and_then(|o| o.as_array().ok()).map(|a| a.iter().map(|x| x.as_float().map(f64::from).or_else(|_| x.as_i64().map(|i| i as f64)).unwrap_or(0.0)).collect::<Vec<f64>>()).filter(|v| v.len() == 6).map(|v| [v[0], v[1], v[2], v[3], v[4], v[5]]).unwrap_or(pdf::ID);
                    let nm = mul(&pm, &net);
                    d.set("Matrix", Object::Array(nm.iter().map(|x| Object::Real(*x as f32)).collect()));
                }
                let id = doc.add_object(obj);
                let nk = fresh_key(&pcat);
                pcat.set(nk.clone(), Object::Reference(id));
                renames.insert((cat.to_vec(), k.clone()), nk);
                continue;
            }
            match pcat.get(k) {
                Ok(pv) if pv == v => {}
                Err(_) => pcat.set(k.clone(), v.clone()),
                Ok(_) => {
                    let nk = fresh_key(&pcat);
                    pcat.set(nk.clone(), v.clone());
                    renames.insert((cat.to_vec(), k.clone()), nk);
                }
            }
        }
        page_res.set(cat.to_vec(), Object::Dictionary(pcat));
    }
    renames
}

/// Some blend mode other than Normal is used in this form's resources, or in forms inside it.
fn uses_blend(doc: &Document, form: &Dictionary, depth: u8) -> bool {
    let Some(res) = pdf::sub(doc, form, b"Resources") else { return false };
    if let Some(egs) = pdf::sub(doc, res, b"ExtGState") {
        for (_, v) in egs.iter() {
            if let Some(d) = dict(doc, v) {
                let bm = match get(doc, d, b"BM") {
                    Some(Object::Name(n)) => n.clone(),
                    Some(Object::Array(a)) => match a.first() {
                        Some(Object::Name(n)) => n.clone(),
                        _ => b"Normal".to_vec(),
                    },
                    _ => b"Normal".to_vec(),
                };
                if bm != b"Normal" && bm != b"Compatible" {
                    return true;
                }
            }
        }
    }
    if depth < 8 {
        if let Some(xo) = pdf::sub(doc, res, b"XObject") {
            for (_, v) in xo.iter() {
                if let Some(st) = pdf::stream(doc, v) {
                    if pdf::get_name(doc, &st.dict, b"Subtype").as_deref() == Some("Form") && uses_blend(doc, &st.dict, depth + 1) {
                        return true;
                    }
                }
            }
        }
    }
    false
}

/// The content of a form, ready to stand in for its `Do`: own matrix, clipped to its BBox,
/// resource names merged into the page. `None` when the form must stay whole.
fn open_form(doc: &mut Document, page_res: &mut Dictionary, do_op: &Op, tag: usize, at_do: M) -> Option<Vec<u8>> {
    let name = do_op.name_arg(0)?;
    let xo = pdf::sub(doc, page_res, b"XObject")?;
    let s = pdf::stream(doc, xo.get(name).ok()?)?.clone();
    if pdf::get_name(doc, &s.dict, b"Subtype").as_deref() != Some("Form") {
        return None;
    }
    // a knockout group composes differently; an isolated one only differs when blend modes
    // inside see the backdrop: keep those whole
    if let Some(g) = pdf::sub(doc, &s.dict, b"Group") {
        let flag = |k: &[u8]| matches!(get(doc, g, k), Some(Object::Boolean(true)));
        if flag(b"K") || (flag(b"I") && uses_blend(doc, &s.dict, 0)) {
            return None;
        }
    }
    let m = pdf::get_nums(doc, &s.dict, b"Matrix");
    let bb = pdf::get_nums(doc, &s.dict, b"BBox");
    let fres = pdf::sub(doc, &s.dict, b"Resources").cloned().unwrap_or_default();
    let fm = if m.len() == 6 { [m[0], m[1], m[2], m[3], m[4], m[5]] } else { pdf::ID };
    let renames = merge_resources(doc, page_res, &fres, tag, mul(&fm, &at_do));
    let bytes = pdf::content_bytes(&s);
    let ops = content::parse(&bytes);
    let mut out = b"q ".to_vec();
    if m.len() == 6 {
        out.extend_from_slice(format!("{} {} {} {} {} {} cm ", fmt(m[0]), fmt(m[1]), fmt(m[2]), fmt(m[3]), fmt(m[4]), fmt(m[5])).as_bytes());
    }
    if bb.len() == 4 {
        out.extend_from_slice(format!("{} {} {} {} re W n ", fmt(bb[0].min(bb[2])), fmt(bb[1].min(bb[3])), fmt((bb[2] - bb[0]).abs()), fmt((bb[3] - bb[1]).abs())).as_bytes());
    }
    rewrite(&mut out, &bytes, &ops, &renames);
    out.extend_from_slice(b"Q");
    Some(out)
}

/// Copies content with resource names renamed and its own q/Q balanced.
fn rewrite(out: &mut Vec<u8>, bytes: &[u8], ops: &[Op], renames: &Renames) {
    // balance the form's own q/Q so nothing leaks out
    let mut depth = 0i32;
    for op in ops {
        match op.name.as_str() {
            "q" => depth += 1,
            "Q" => {
                if depth == 0 {
                    continue;
                }
                depth -= 1;
            }
            _ => {}
        }
        let renamed = resource_operand(op).and_then(|(i, cat)| match op.args.get(i) {
            Some(Object::Name(n)) => renames.get(&(cat.to_vec(), n.clone())).map(|nn| (i, nn.clone())),
            _ => None,
        });
        match renamed {
            Some((i, nn)) => {
                for (k, a) in op.args.iter().enumerate() {
                    if k == i {
                        write_name(out, &nn);
                    } else {
                        write_obj(out, a);
                    }
                    out.push(b' ');
                }
                out.extend_from_slice(op.name.as_bytes());
            }
            None => out.extend_from_slice(&bytes[op.start..op.end]),
        }
        out.push(b'\n');
    }
    for _ in 0..depth {
        out.extend_from_slice(b"Q ");
    }
}

fn nums6(doc: &Document, d: &Dictionary, k: &[u8]) -> Option<M> {
    let v = pdf::get_nums(doc, d, k);
    (v.len() == 6).then(|| [v[0], v[1], v[2], v[3], v[4], v[5]])
}

/// A fill with a coloured tiling pattern, turned into: the path as a clip, and the one tile it
/// falls in drawn inside. Exact when the shape lies inside one tile (a picture placed in text
/// or a shape is stored that way). Returns where to insert `q` and what replaces the paint op.
fn tile_clip(doc: &mut Document, res: &mut Dictionary, ops: &[Op], i: usize, tile: &(Object, M, bool, [f64; 4]), tag: usize) -> Option<(usize, Vec<u8>)> {
    let (pat, ctm, eo, bb) = tile;
    let st = pdf::stream(doc, pat)?.clone();
    let d = &st.dict;
    let int = |k: &[u8]| get(doc, d, k).and_then(|o| o.as_i64().ok());
    if int(b"PatternType") != Some(1) || int(b"PaintType") != Some(1) {
        return None;
    }
    let pm = nums6(doc, d, b"Matrix").unwrap_or(pdf::ID);
    let b = pdf::get_nums(doc, d, b"BBox");
    if b.len() != 4 {
        return None;
    }
    let (bx0, by0, bx1, by1) = (b[0].min(b[2]), b[1].min(b[3]), b[0].max(b[2]), b[1].max(b[3]));
    let num = |k: &[u8]| get(doc, d, k).and_then(|o| o.as_float().map(f64::from).ok().or_else(|| o.as_i64().ok().map(|v| v as f64)));
    let (xs, ys) = (num(b"XStep")?.abs(), num(b"YStep")?.abs());
    let (bw, bh) = (bx1 - bx0, by1 - by0);
    // neighbouring tiles must not reach into this one
    if xs < 1e-6 || ys < 1e-6 || bw > xs * 1.001 || bh > ys * 1.001 {
        return None;
    }
    let fres = pdf::sub(doc, d, b"Resources").cloned().unwrap_or_default();
    if pdf::sub(doc, &fres, b"Pattern").is_some_and(|p| !p.is_empty()) {
        return None;
    }
    // the shape's box in pattern space
    let inv = invert(&pm)?;
    let mut pb: Option<[f64; 4]> = None;
    for (x, y) in [(bb[0], bb[1]), (bb[2], bb[1]), (bb[0], bb[3]), (bb[2], bb[3])] {
        let p = pdf::apply(&inv, x, y);
        pb = Some(union(pb, [p.0, p.1, p.0, p.1]));
    }
    let pb = pb?;
    let tol_x = bw * 0.01 + 0.5;
    let tol_y = bh * 0.01 + 0.5;
    let ci = ((pb[0] + tol_x - bx0) / xs).floor();
    let cj = ((pb[1] + tol_y - by0) / ys).floor();
    let (tx, ty) = (ci * xs, cj * ys);
    if pb[0] < bx0 + tx - tol_x || pb[2] > bx1 + tx + tol_x || pb[1] < by0 + ty - tol_y || pb[3] > by1 + ty + tol_y {
        return None;
    }
    // where the path is built
    let mut start = i;
    while start > 0 && matches!(ops[start - 1].name.as_str(), "m" | "l" | "c" | "v" | "y" | "h" | "re") {
        start -= 1;
    }
    if start == i {
        return None;
    }
    let renames = merge_resources(doc, res, &fres, tag, pdf::ID);
    let cell: M = mul(&[1.0, 0.0, 0.0, 1.0, tx, ty], &pm);
    let m = mul(&cell, &invert(ctm)?);
    let mut out = format!("{} n {} {} {} {} {} {} cm {} {} {} {} re W n ", if *eo { "W*" } else { "W" }, fmt(m[0]), fmt(m[1]), fmt(m[2]), fmt(m[3]), fmt(m[4]), fmt(m[5]), fmt(bx0), fmt(by0), fmt(bw), fmt(bh)).into_bytes();
    let bytes = pdf::content_bytes(&st);
    let tops = content::parse(&bytes);
    out.extend_from_slice(b"q\n");
    rewrite(&mut out, &bytes, &tops, &renames);
    out.extend_from_slice(b"Q Q");
    Some((ops[start].start, out))
}

type Found = (BTreeMap<usize, Hit>, Vec<Op>, usize, usize);

fn find(doc: &Document, pid: ObjectId, what: What) -> Found {
    let mut f = Find { doc, what, hits: BTreeMap::new(), clip: vec![None], cmyk_ops: 0, rgb_ops: 0 };
    let ops = Interp::new(doc, &mut f).page(pid, pdf::ID);
    (f.hits, ops, f.cmyk_ops, f.rgb_ops)
}

fn set_content(doc: &mut Document, pid: ObjectId, bytes: Vec<u8>, res: Dictionary) {
    let mut cs = Stream::new(Dictionary::new(), bytes);
    let _ = cs.compress();
    let cid = doc.add_object(cs);
    if let Ok(pd) = doc.get_dictionary_mut(pid) {
        pd.set("Contents", Object::Reference(cid));
        pd.set("Resources", Object::Dictionary(res));
    }
}

/// What a page would need flattened, without changing anything (for reports and decisions).
pub fn needs(doc: &Document, what: What) -> Vec<(usize, usize)> {
    let mut out = Vec::new();
    for (n, (_, &pid)) in doc.get_pages().iter().enumerate() {
        let (hits, ..) = find(doc, pid, what);
        let c = hits.values().filter(|h| !h.kinds.is_empty()).count();
        if c > 0 {
            out.push((n + 1, c));
        }
    }
    out
}

/// Page content cut right after operator `last` (text objects and saved states closed).
fn prefix(bytes: &[u8], ops: &[Op], last: usize) -> Vec<u8> {
    let mut depth = 0usize;
    let mut in_text = false;
    for op in &ops[..=last] {
        match op.name.as_str() {
            "q" => depth += 1,
            "Q" => depth = depth.saturating_sub(1),
            "BT" => in_text = true,
            "ET" => in_text = false,
            _ => {}
        }
    }
    let mut out = bytes[..ops[last].end].to_vec();
    if in_text {
        out.extend_from_slice(b"\nET");
    }
    for _ in 0..depth {
        out.extend_from_slice(b"\nQ");
    }
    out.push(b'\n');
    out
}

fn path_paint(name: &str) -> bool {
    matches!(name, "f" | "F" | "f*" | "S" | "s" | "B" | "B*" | "b" | "b*")
}

/// Flattens `src` into `out`. Pictures are rendered by PDFium in memory at `dpi` (lowered for
/// huge areas).
#[allow(clippy::too_many_arguments)]
pub fn flatten(src: &Path, out: &Path, what: What, dpi: f64, color: RasterColor, cancel: &AtomicBool, on_page: &mut dyn FnMut(usize, usize)) -> Result<FlattenReport> {
    let mut doc = Document::load(src)?;
    let mut rep = FlattenReport::default();
    let pages: Vec<(u32, ObjectId)> = doc.get_pages().into_iter().collect();
    let total = pages.len();
    let mut next_id = 0usize;
    let mut tag = 0usize;
    let mut pictures: Vec<ObjectId> = Vec::new();
    for (idx, (_, pid)) in pages.iter().enumerate() {
        let n = idx + 1;
        on_page(n, total);
        if cancel.load(std::sync::atomic::Ordering::Relaxed) {
            return Err(Error::Cancelled);
        }
        // 1 — open the forms whose flagged objects sit deeper inside
        let mut changed = false;
        for _round in 0..8 {
            let (hits, ops, ..) = find(&doc, *pid, what);
            let open: Vec<(usize, M)> = hits.iter().filter(|(i, h)| h.inside && !h.group_level && !h.do_effect && ops.get(**i).is_some_and(|o| o.name == "Do")).map(|(i, h)| (*i, h.ctm.unwrap_or(pdf::ID))).collect();
            if open.is_empty() {
                break;
            }
            let bytes = pdf::page_content(&doc, *pid);
            let mut res = pdf::resources(&doc, *pid);
            let mut nb = Vec::with_capacity(bytes.len());
            let mut pos = 0;
            let mut opened = 0;
            for (i, at_do) in open {
                let op = &ops[i];
                tag += 1;
                if let Some(body) = open_form(&mut doc, &mut res, op, tag, at_do) {
                    nb.extend_from_slice(&bytes[pos..op.start]);
                    nb.push(b'\n');
                    nb.extend_from_slice(&body);
                    nb.push(b'\n');
                    pos = op.end;
                    opened += 1;
                }
            }
            if opened == 0 {
                break;
            }
            nb.extend_from_slice(&bytes[pos..]);
            set_content(&mut doc, *pid, nb, res);
            rep.forms_opened += opened;
            changed = true;
        }
        // 2 — replace each flagged object by a picture of its own area
        let (hits, ops, cmyk_ops, rgb_ops) = find(&doc, *pid, what);
        let hits: Vec<(usize, Hit)> = hits.into_iter().filter(|(_, h)| h.invisible || (!h.kinds.is_empty() && h.bbox.is_some())).collect();
        if hits.is_empty() {
            if changed {
                rep.pages_changed.push(n);
            }
            continue;
        }
        let bytes = pdf::page_content(&doc, *pid);
        let mb = pdf::media_box(&doc, *pid);
        let (wpt, hpt) = (mb[2] - mb[0], mb[3] - mb[1]);
        let cmyk = match color {
            RasterColor::Cmyk => true,
            RasterColor::Rgb => false,
            RasterColor::Auto => cmyk_ops >= rgb_ops,
        };
        let mut res = pdf::resources(&doc, *pid);
        let mut xobjects = pdf::sub(&doc, &res, b"XObject").cloned().unwrap_or_default();
        let mut egs = pdf::sub(&doc, &res, b"ExtGState").cloned().unwrap_or_default();
        egs.set("VpNorm", Object::Dictionary(Dictionary::from_iter(vec![
            ("ca", Object::Real(1.0)),
            ("CA", Object::Real(1.0)),
            ("BM", Object::Name(b"Normal".to_vec())),
            ("SMask", Object::Name(b"None".to_vec())),
            ("OP", Object::Boolean(false)),
            ("op", Object::Boolean(false)),
        ])));
        // a one-page copy for the cut-off renders
        // a one-page document holding only what this page's resources use
        let (mut probe, probe_pid, probe_cid) = one_page(&doc, *pid, &res);
        // a hit inside BT…ET stands for the whole text object
        let mut text_of: Vec<Option<(usize, usize)>> = vec![None; ops.len()];
        let mut bt = None;
        for (k, o) in ops.iter().enumerate() {
            match o.name.as_str() {
                "BT" => bt = Some(k),
                "ET" => {
                    if let Some(b) = bt.take() {
                        for t in text_of.iter_mut().take(k + 1).skip(b) {
                            *t = Some((b, k));
                        }
                    }
                }
                _ => {}
            }
        }
        let span = |i: usize| text_of[i].unwrap_or((i, i));
        // drops the painting of op `i` (keeps a clip made with the same path)
        let blank = |i: usize| -> (usize, usize, Vec<u8>) {
            let (a, b) = span(i);
            let v = if text_of[i].is_none() && path_paint(&ops[i].name) { b"n".to_vec() } else { vec![] };
            (ops[a].start, ops[b].end, v)
        };
        // neighbours with nothing but path building and colour / state changes between them
        // share one picture (one word of pattern-filled letters becomes one picture)
        let joinable = |from: usize, to: usize| {
            ops[from + 1..to].iter().all(|o| {
                matches!(
                    o.name.as_str(),
                    "m" | "l" | "c" | "v" | "y" | "h" | "re" | "cs" | "CS" | "sc" | "scn" | "SC" | "SCN" | "g" | "G" | "rg" | "RG" | "k" | "K" | "w" | "J" | "j" | "M" | "d" | "ri" | "i" | "gs" | "BMC" | "BDC" | "EMC" | "MP" | "DP"
                )
            })
        };
        let area = |b: [f64; 4]| (b[2] - b[0]).max(0.0) * (b[3] - b[1]).max(0.0);
        let mut repl: Vec<(usize, usize, Vec<u8>)> = Vec::new();
        let mut groups: Vec<(Vec<usize>, [f64; 4], f64)> = Vec::new();
        for (i, h) in &hits {
            if h.invisible {
                repl.push(blank(*i));
                rep.invisible_removed += 1;
                continue;
            }
            if let Some(t) = &h.tile {
                tag += 1;
                if let Some((ins, body)) = tile_clip(&mut doc, &mut res, &ops, *i, t, tag) {
                    repl.push((ins, ins, b"q ".to_vec()));
                    repl.push((ops[*i].start, ops[*i].end, body));
                    rep.patterns_clipped += 1;
                    continue;
                }
            }
            let Some(bb) = h.bbox else { continue };
            let bb = [bb[0].max(mb[0]), bb[1].max(mb[1]), bb[2].min(mb[2]), bb[3].min(mb[3])];
            if bb[2] - bb[0] < 0.05 || bb[3] - bb[1] < 0.05 {
                // nothing of it shows on the page
                repl.push(blank(*i));
                continue;
            }
            if let Some((members, gb, sum)) = groups.last_mut() {
                let last = *members.last().unwrap_or(i);
                let u = union(Some(*gb), bb);
                let small = area(u) <= 3.0 * (*sum + area(bb)) || area(u) < 0.05 * wpt * hpt;
                if span(last) == span(*i) || (span(last).1 < span(*i).0 && joinable(span(last).1, span(*i).0) && small) {
                    members.push(*i);
                    *gb = u;
                    *sum += area(bb);
                    continue;
                }
            }
            groups.push((vec![*i], bb, area(bb)));
        }
        let by_index: BTreeMap<usize, &Hit> = hits.iter().map(|(i, h)| (*i, h)).collect();
        for (members, bb, _) in &groups {
            if cancel.load(std::sync::atomic::Ordering::Relaxed) {
                return Err(Error::Cancelled);
            }
            let Some(&last) = members.last() else { continue };
            let mut kinds: BTreeSet<String> = BTreeSet::new();
            for m in members {
                if let Some(h) = by_index.get(m) {
                    kinds.extend(h.kinds.iter().cloned());
                }
            }
            let mut d = dpi;
            while (bb[2] - bb[0]) / 72.0 * d * (bb[3] - bb[1]) / 72.0 * d > 120e6 && d > 72.0 {
                d *= 0.8;
            }
            let s = d / 72.0;
            // the box snapped to whole pixels
            let ub = [(bb[0] * s).floor() / s, (bb[1] * s).floor() / s, (bb[2] * s).ceil() / s, (bb[3] * s).ceil() / s];
            if let Ok(pd) = probe.get_dictionary_mut(probe_pid) {
                pd.set("MediaBox", Object::Array(ub.iter().map(|v| Object::Real(*v as f32)).collect()));
                pd.set("Rotate", 0);
            }
            if let Ok(Object::Stream(st)) = probe.get_object_mut(probe_cid) {
                st.set_plain_content(prefix(&bytes, &ops, span(last).1));
            }
            let mut buf = Vec::new();
            probe.save_to(&mut buf)?;
            let mut piece = engine::render_bytes(buf, d)?;
            if cmyk {
                piece = piece.to_cmyk();
            }
            next_id += 1;
            let name = format!("VpFlat{next_id}");
            let mut sd = Dictionary::new();
            sd.set("Type", Object::Name(b"XObject".to_vec()));
            sd.set("Subtype", Object::Name(b"Image".to_vec()));
            sd.set("Width", piece.w as i64);
            sd.set("Height", piece.h as i64);
            sd.set("BitsPerComponent", 8);
            sd.set("ColorSpace", Object::Name(if piece.n == 4 { b"DeviceCMYK".to_vec() } else { b"DeviceRGB".to_vec() }));
            let iid = doc.add_object(Stream::new(sd, piece.data));
            pictures.push(iid);
            xobjects.set(name.clone(), Object::Reference(iid));
            for m in &members[..members.len() - 1] {
                if span(*m) != span(last) {
                    repl.push(blank(*m));
                }
            }
            let img: M = [ub[2] - ub[0], 0.0, 0.0, ub[3] - ub[1], ub[0], ub[1]];
            let ctm = by_index.get(&last).and_then(|h| h.ctm).unwrap_or(pdf::ID);
            let m = invert(&ctm).map(|inv| mul(&img, &inv)).unwrap_or(img);
            let (a, b) = span(last);
            let end_path = text_of[last].is_none() && path_paint(&ops[last].name);
            let snippet = format!("{}q /VpNorm gs {} {} {} {} {} {} cm /{name} Do Q", if end_path { "n " } else { "" }, fmt(m[0]), fmt(m[1]), fmt(m[2]), fmt(m[3]), fmt(m[4]), fmt(m[5]));
            repl.push((ops[a].start, ops[b].end, snippet.into_bytes()));
            let pct = area(ub) / (wpt * hpt) * 100.0;
            let mm = |v: f64| (v / 72.0 * 25.4 * 10.0).round() / 10.0;
            rep.objects.push(Flattened {
                page: n,
                kinds: kinds.into_iter().collect(),
                mm: [mm(ub[0] - mb[0]), mm(ub[1] - mb[1]), mm(ub[2] - ub[0]), mm(ub[3] - ub[1])],
                area_pct: (pct.min(100.0) * 10.0).round() / 10.0,
                dpi: d.round(),
                color: if piece.n == 4 { "CMYK".into() } else { "RGB".into() },
            });
            if (d - dpi).abs() > 0.5 {
                rep.notes.push(format!("Page {n}: a large area was rendered at {d:.0} dpi instead of {dpi:.0}"));
            }
        }
        if repl.is_empty() {
            continue;
        }
        repl.sort_by_key(|r| r.0);
        let mut nb = Vec::with_capacity(bytes.len());
        let mut pos = 0;
        for (s, e, r) in repl {
            if s < pos {
                continue;
            }
            nb.extend_from_slice(&bytes[pos..s]);
            nb.push(b' ');
            nb.extend_from_slice(&r);
            nb.push(b' ');
            pos = e;
        }
        nb.extend_from_slice(&bytes[pos..]);
        // keep what was merged into `res` meanwhile (pattern tiles turned into clips)
        for (cat, add) in [(b"XObject".as_slice(), xobjects), (b"ExtGState", egs)] {
            let mut cur = match res.get(cat) {
                Ok(Object::Dictionary(d)) => d.clone(),
                _ => pdf::sub(&doc, &res, cat).cloned().unwrap_or_default(),
            };
            for (k, v) in add.iter() {
                if !cur.has(k) {
                    cur.set(k.clone(), v.clone());
                }
            }
            res.set(cat.to_vec(), Object::Dictionary(cur));
        }
        set_content(&mut doc, *pid, nb, res);
        if what.alpha && what.blend && what.soft_mask && what.image_alpha {
            if let Ok(pd) = doc.get_dictionary_mut(*pid) {
                pd.remove(b"Group");
            }
        }
        rep.pages_changed.push(n);
    }
    if rep.forms_opened > 0 {
        rep.notes.push(format!("{} form(s) were opened into the page so only the objects that needed it became pictures", rep.forms_opened));
    }
    if rep.patterns_clipped > 0 {
        rep.notes.push(format!("{} pattern fill(s) became the shape as a clip with the picture inside: outlines stay vectors", rep.patterns_clipped));
    }
    if rep.invisible_removed > 0 {
        rep.notes.push(format!("{} object(s) with 0 % opacity were removed (they print nothing)", rep.invisible_removed));
    }
    pack(&mut doc, &pictures);
    doc.prune_objects();
    doc.save(out)?;
    Ok(rep)
}

/// Compresses the new pictures on every CPU core at once (Flate of big rasters is the slow part).
fn pack(doc: &mut Document, ids: &[ObjectId]) {
    let mut streams: Vec<(ObjectId, Stream)> = ids
        .iter()
        .filter_map(|id| match doc.objects.remove(id) {
            Some(Object::Stream(st)) => Some((*id, st)),
            Some(o) => {
                doc.objects.insert(*id, o);
                None
            }
            None => None,
        })
        .collect();
    let threads = std::thread::available_parallelism().map_or(4, |n| n.get()).max(1);
    let chunk = streams.len().div_ceil(threads).max(1);
    std::thread::scope(|sc| {
        for part in streams.chunks_mut(chunk) {
            sc.spawn(move || {
                for (_, st) in part {
                    let _ = st.compress();
                }
            });
        }
    });
    for (id, st) in streams {
        doc.objects.insert(id, Object::Stream(st));
    }
}

/// A new document with one page: the given resources (and everything they reach), the page's
/// transparency group, and an empty content stream to fill. Much cheaper than copying the
/// whole document for each page of a heavy file.
fn one_page(doc: &Document, pid: ObjectId, res: &Dictionary) -> (Document, ObjectId, ObjectId) {
    let mut out = Document::with_version(doc.version.clone());
    let mut seen: BTreeSet<ObjectId> = BTreeSet::new();
    let mut todo: Vec<Object> = vec![Object::Dictionary(res.clone())];
    let group = doc.get_dictionary(pid).ok().and_then(|d| d.get(b"Group").ok()).cloned();
    if let Some(g) = &group {
        todo.push(g.clone());
    }
    while let Some(o) = todo.pop() {
        match o {
            Object::Reference(id) => {
                if seen.insert(id) {
                    if let Ok(x) = doc.get_object(id) {
                        todo.push(x.clone());
                        out.objects.insert(id, x.clone());
                    }
                }
            }
            Object::Array(a) => todo.extend(a),
            Object::Dictionary(d) => todo.extend(d.into_iter().map(|(_, v)| v)),
            Object::Stream(st) => todo.extend(st.dict.into_iter().map(|(_, v)| v)),
            _ => {}
        }
    }
    out.max_id = doc.max_id;
    let cid = out.add_object(Stream::new(Dictionary::new(), vec![]));
    let pages_id = out.new_object_id();
    let mut page = Dictionary::new();
    page.set("Type", Object::Name(b"Page".to_vec()));
    page.set("Parent", Object::Reference(pages_id));
    page.set("Resources", Object::Dictionary(res.clone()));
    page.set("Contents", Object::Reference(cid));
    page.set("MediaBox", Object::Array(pdf::media_box(doc, pid).iter().map(|v| Object::Real(*v as f32)).collect()));
    if let Some(g) = group {
        page.set("Group", g);
    }
    let page_id = out.add_object(page);
    out.objects.insert(pages_id, Object::Dictionary(Dictionary::from_iter(vec![
        ("Type", Object::Name(b"Pages".to_vec())),
        ("Kids", Object::Array(vec![Object::Reference(page_id)])),
        ("Count", Object::Integer(1)),
    ])));
    let cat = out.add_object(Dictionary::from_iter(vec![("Type", Object::Name(b"Catalog".to_vec())), ("Pages", Object::Reference(pages_id))]));
    out.trailer.set("Root", Object::Reference(cat));
    (out, page_id, cid)
}

/// Every page as one picture of the whole MediaBox (the explicit "fully flattened" choice).
pub fn full_page(src: &Path, out: &Path, dpi: f64, cmyk: bool, cancel: &AtomicBool) -> Result<()> {
    let mut doc = Document::load(src)?;
    let pages: Vec<ObjectId> = doc.get_pages().into_values().collect();
    let mut pictures: Vec<ObjectId> = Vec::new();
    for pid in pages {
        if cancel.load(std::sync::atomic::Ordering::Relaxed) {
            return Err(Error::Cancelled);
        }
        let mb = pdf::media_box(&doc, pid);
        let res = pdf::resources(&doc, pid);
        let (mut probe, pp, cid) = one_page(&doc, pid, &res);
        if let Ok(Object::Stream(st)) = probe.get_object_mut(cid) {
            st.set_plain_content(pdf::page_content(&doc, pid));
        }
        if let Ok(d) = probe.get_dictionary_mut(pp) {
            d.set("MediaBox", Object::Array(mb.iter().map(|v| Object::Real(*v as f32)).collect()));
        }
        let mut buf = Vec::new();
        probe.save_to(&mut buf)?;
        let mut img = engine::render_bytes(buf, dpi)?;
        if cmyk {
            img = img.to_cmyk();
        }
        let mut sd = Dictionary::new();
        sd.set("Type", Object::Name(b"XObject".to_vec()));
        sd.set("Subtype", Object::Name(b"Image".to_vec()));
        sd.set("Width", img.w as i64);
        sd.set("Height", img.h as i64);
        sd.set("BitsPerComponent", 8);
        sd.set("ColorSpace", Object::Name(if img.n == 4 { b"DeviceCMYK".to_vec() } else { b"DeviceRGB".to_vec() }));
        let iid = doc.add_object(Stream::new(sd, img.data));
        pictures.push(iid);
        let mut res = Dictionary::new();
        res.set("XObject", Object::Dictionary(Dictionary::from_iter(vec![("VpPage", Object::Reference(iid))])));
        let c = format!("q {} 0 0 {} {} {} cm /VpPage Do Q", fmt(mb[2] - mb[0]), fmt(mb[3] - mb[1]), fmt(mb[0]), fmt(mb[1]));
        set_content(&mut doc, pid, c.into_bytes(), res);
        if let Ok(d) = doc.get_dictionary_mut(pid) {
            d.remove(b"Group");
        }
    }
    pack(&mut doc, &pictures);
    doc.prune_objects();
    doc.save(out)?;
    Ok(())
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn numbers_print_short() {
        assert_eq!(fmt(1.0), "1");
        assert_eq!(fmt(-0.0000001), "0");
        assert_eq!(fmt(12.5), "12.5");
    }

    #[test]
    fn prefix_closes_states() {
        let b = b"q 1 0 0 1 5 5 cm q 0 0 10 10 re f Q 0 0 1 1 re f Q".to_vec();
        let ops = content::parse(&b);
        let i = ops.iter().position(|o| o.name == "f").unwrap();
        let p = String::from_utf8(prefix(&b, &ops, i)).unwrap();
        assert!(p.ends_with("f\nQ\nQ\n"), "{p}");
    }

    #[test]
    fn names_are_escaped() {
        let mut o = Vec::new();
        write_name(&mut o, b"A B#");
        assert_eq!(o, b"/A#20B#23");
    }
}
