//! Selective flattening. Only the page-level objects that the chosen output cannot carry
//! (transparency, blend modes, soft masks, mesh shadings, tiling patterns) are replaced, each
//! by a picture of exactly its own area cut from a Ghostscript render of the page. Everything
//! else stays as vectors, byte for byte. Each replacement is reported with page, kind, place
//! and resolution.

use std::collections::{BTreeMap, BTreeSet};
use std::path::Path;
use std::sync::atomic::AtomicBool;

use lopdf::{Dictionary, Document, Object, Stream};
use serde::{Deserialize, Serialize};

use crate::gs::Ghostscript;
use crate::interp::{At, FormEv, Gs, ImageEv, Interp, PathEv, Sink, TextEv, path_bbox, rect_bbox};
use crate::pdf::{self, M, dict, get, invert, mul};
use crate::render::{PageMap, render};
use crate::{Error, Result};

#[derive(Debug, Clone, Copy, Serialize, Deserialize, Default)]
#[serde(rename_all = "camelCase")]
pub struct What {
    /// Constant alpha below 1 (fill or stroke).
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
        What {
            alpha: true,
            blend: true,
            soft_mask: true,
            image_alpha: true,
            mesh: true,
            tiling: true,
        }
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
    pub pages_changed: Vec<usize>,
    pub notes: Vec<String>,
}

#[derive(Default)]
struct Hit {
    kinds: BTreeSet<String>,
    bbox: Option<[f64; 4]>,
    ctm: Option<M>,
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
        Some(a) => [
            a[0].min(b[0]),
            a[1].min(b[1]),
            a[2].max(b[2]),
            a[3].max(b[3]),
        ],
    }
}
fn inter(a: Option<[f64; 4]>, b: [f64; 4]) -> [f64; 4] {
    match a {
        None => b,
        Some(a) => [
            a[0].max(b[0]),
            a[1].max(b[1]),
            a[2].min(b[2]),
            a[3].min(b[3]),
        ],
    }
}

impl Find<'_> {
    fn reasons(&self, gs: &Gs, fill: bool, stroke: bool) -> Vec<String> {
        let mut r = Vec::new();
        let w = self.what;
        if w.alpha && ((fill && gs.ca < 0.999) || (stroke && gs.sa < 0.999)) {
            r.push(format!(
                "transparency {:.0}%",
                100.0 - 100.0 * if fill { gs.ca } else { gs.sa }
            ));
        }
        if w.blend && !matches!(gs.blend.as_str(), "Normal" | "Compatible") {
            r.push(format!("blend mode {}", gs.blend));
        }
        if w.soft_mask && gs.smask.is_some() {
            r.push("soft mask".into());
        }
        for p in [
            fill.then_some(&gs.fill_pattern),
            stroke.then_some(&gs.stroke_pattern),
        ]
        .into_iter()
        .flatten()
        .flatten()
        {
            if let Some(d) = dict(self.doc, p) {
                match get(self.doc, d, b"PatternType").and_then(|o| o.as_i64().ok()) {
                    Some(1) if w.tiling => r.push("tiling pattern".into()),
                    Some(2) if w.mesh => {
                        let t = pdf::sub(self.doc, d, b"Shading")
                            .and_then(|s| get(self.doc, s, b"ShadingType"))
                            .and_then(|o| o.as_i64().ok())
                            .unwrap_or(0);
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

    fn hit(&mut self, at: At, kinds: Vec<String>, bbox: Option<[f64; 4]>, ctm: Option<M>) {
        if kinds.is_empty() {
            return;
        }
        let clip = self.clip.last().copied().flatten();
        let h = self.hits.entry(at.top).or_default();
        h.kinds.extend(kinds);
        if let Some(b) = bbox {
            h.bbox = Some(union(h.bbox, inter(clip, b)));
        }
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
            let pad = if ev.stroke {
                ev.gs.lw * pdf::scale_of(&ev.gs.ctm) / 2.0 * ev.gs.miter.min(4.0)
            } else {
                0.0
            };
            [b[0] - pad, b[1] - pad, b[2] + pad, b[3] + pad]
        });
        if ev.fill.is_some() || ev.stroke {
            self.colour(ev.gs);
            let k = self.reasons(ev.gs, ev.fill.is_some(), ev.stroke);
            self.hit(ev.at, k, bb, Some(ev.gs.ctm));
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
        // glyph box: advance along x, ascent/descent ≈ 1 em
        let pts = [
            (0.0, -0.3),
            (
                ev.advance / ev.gs.font_size.max(1e-6) / ev.gs.th.max(1e-6),
                -0.3,
            ),
            (0.0, 1.0),
            (
                ev.advance / ev.gs.font_size.max(1e-6) / ev.gs.th.max(1e-6),
                1.0,
            ),
        ];
        let mut b: Option<[f64; 4]> = None;
        for (x, y) in pts {
            let p = pdf::apply(&m, x, y);
            b = Some(union(b, [p.0, p.1, p.0, p.1]));
        }
        let fill = matches!(ev.gs.tr, 0 | 2 | 4 | 6);
        let stroke = matches!(ev.gs.tr, 1 | 2 | 5 | 6);
        let k = if fill || stroke {
            self.reasons(ev.gs, fill, stroke)
        } else {
            vec![]
        };
        self.hit(ev.at, k, b, Some(ev.gs.ctm));
    }
    fn image(&mut self, ev: &ImageEv) {
        let mut k = self.reasons(ev.gs, true, false);
        if self.what.image_alpha && ev.dict.has(b"SMask") {
            k.push("picture with soft mask".into());
        }
        self.hit(
            ev.at,
            k,
            Some(rect_bbox([0.0, 0.0, 1.0, 1.0], &ev.gs.ctm)),
            Some(ev.gs.ctm),
        );
    }
    fn shading(&mut self, gs: &Gs, sh: &Object, _res: &Dictionary, at: At) {
        let t = dict(self.doc, sh)
            .and_then(|d| get(self.doc, d, b"ShadingType"))
            .and_then(|o| o.as_i64().ok())
            .unwrap_or(0);
        let mut k = self.reasons(gs, true, false);
        if self.what.mesh && (t == 1 || t >= 4) {
            k.push(format!("mesh shading (type {t})"));
        }
        // `sh` paints the whole clip; with no clip, the shading's own BBox or the page
        let bb = dict(self.doc, sh)
            .map(|d| pdf::get_nums(self.doc, d, b"BBox"))
            .filter(|v| v.len() == 4)
            .map(|v| rect_bbox([v[0], v[1], v[2], v[3]], &gs.ctm));
        let clip = self.clip.last().copied().flatten();
        let b = match (clip, bb) {
            (Some(c), Some(b)) => Some(inter(Some(c), b)),
            (Some(c), None) => Some(c),
            (None, b) => b,
        };
        self.hit(at, k, b.or(Some([-1e6, -1e6, 1e6, 1e6])), Some(gs.ctm));
    }
    fn form_begin(&mut self, ev: &FormEv) -> bool {
        let b = rect_bbox(ev.bbox, &ev.gs.ctm);
        let c = inter(self.clip.last().copied().flatten(), b);
        self.clip.push(Some(c));
        // the group as a whole is drawn with the alpha / blend / mask in force at the Do
        if ev.group {
            let k = self.reasons(ev.gs, true, true);
            let top_ctm = pdf::invert(&ev.matrix).map(|i| mul(&i, &ev.gs.ctm));
            self.hit(ev.at, k, Some(c), top_ctm);
        }
        if ev.at.depth == 0 {
            if let Some(h) = self.hits.get_mut(&ev.at.top) {
                if h.ctm.is_none() {
                    h.ctm = pdf::invert(&ev.matrix).map(|i| mul(&i, &ev.gs.ctm));
                }
            }
        }
        true
    }
    fn form_end(&mut self, ev: &FormEv) {
        if self.clip.len() > 1 {
            self.clip.pop();
        }
        // any hit from inside is anchored to the Do; make sure it knows the page-level CTM
        if let Some(h) = self.hits.get_mut(&ev.at.top) {
            if h.ctm.is_none() || ev.at.depth == 0 {
                h.ctm = pdf::invert(&ev.matrix).map(|i| mul(&i, &ev.gs.ctm));
            }
        }
    }
}

fn fmt(v: f64) -> String {
    let s = format!("{v:.6}");
    let s = s.trim_end_matches('0').trim_end_matches('.').to_string();
    if s == "-0" { "0".into() } else { s }
}

/// What a page would need flattened, without changing anything (for reports and decisions).
pub fn needs(doc: &Document, what: What) -> Vec<(usize, usize)> {
    let mut out = Vec::new();
    for (n, (_, &pid)) in doc.get_pages().iter().enumerate() {
        let mut f = Find {
            doc,
            what,
            hits: BTreeMap::new(),
            clip: vec![None],
            cmyk_ops: 0,
            rgb_ops: 0,
        };
        Interp::new(doc, &mut f).page(pid, pdf::ID);
        let c = f.hits.values().filter(|h| !h.kinds.is_empty()).count();
        if c > 0 {
            out.push((n + 1, c));
        }
    }
    out
}

/// Flattens `src` into `out`. Rendering uses Ghostscript at `dpi` (lowered for huge pages).
pub fn flatten(
    gs: &Ghostscript,
    src: &Path,
    out: &Path,
    work: &Path,
    what: What,
    dpi: f64,
    color: RasterColor,
    cancel: &AtomicBool,
    on_page: &mut dyn FnMut(usize, usize),
) -> Result<FlattenReport> {
    let mut doc = Document::load(src)?;
    let mut rep = FlattenReport::default();
    let pages: Vec<(u32, lopdf::ObjectId)> = doc.get_pages().into_iter().collect();
    let total = pages.len();
    let mut next_id = 0usize;
    for (idx, (_, pid)) in pages.iter().enumerate() {
        let n = idx + 1;
        on_page(n, total);
        if cancel.load(std::sync::atomic::Ordering::Relaxed) {
            return Err(Error::Cancelled);
        }
        let (hits, ops, cmyk_ops, rgb_ops) = {
            let mut f = Find {
                doc: &doc,
                what,
                hits: BTreeMap::new(),
                clip: vec![None],
                cmyk_ops: 0,
                rgb_ops: 0,
            };
            let ops = Interp::new(&doc, &mut f).page(*pid, pdf::ID);
            (f.hits, ops, f.cmyk_ops, f.rgb_ops)
        };
        let hits: Vec<(usize, Hit)> = hits
            .into_iter()
            .filter(|(_, h)| !h.kinds.is_empty() && h.bbox.is_some())
            .collect();
        if hits.is_empty() {
            continue;
        }
        let bytes = pdf::page_content(&doc, *pid);
        // spans: a flagged op inside BT…ET takes the whole text object with it
        let mut spans: Vec<(usize, usize, usize)> = Vec::new(); // (start op, end op, hit index)
        for (hi, (i, _)) in hits.iter().enumerate() {
            let (mut a, mut b) = (*i, *i);
            let mut k = *i;
            let mut in_text = false;
            while k > 0 {
                k -= 1;
                match ops[k].name.as_str() {
                    "BT" => {
                        in_text = true;
                        a = k;
                        break;
                    }
                    "ET" => break,
                    _ => {}
                }
            }
            if in_text {
                b = (*i..ops.len()).find(|&k| ops[k].name == "ET").unwrap_or(*i);
            }
            spans.push((a, b, hi));
        }
        let mb = pdf::media_box(&doc, *pid);
        let rot = pdf::rotation(&doc, *pid);
        let (wpt, hpt) = (mb[2] - mb[0], mb[3] - mb[1]);
        let mut d = dpi;
        while wpt / 72.0 * d * hpt / 72.0 * d > 150e6 && d > 72.0 {
            d *= 0.8;
        }
        if (d - dpi).abs() > 0.5 {
            rep.notes.push(format!(
                "Page {n}: rendered at {d:.0} dpi instead of {dpi:.0} (very large page)"
            ));
        }
        let cmyk = match color {
            RasterColor::Cmyk => true,
            RasterColor::Rgb => false,
            RasterColor::Auto => cmyk_ops >= rgb_ops,
        };
        let page_raster = render(
            gs,
            src,
            work,
            &format!("flat{n}"),
            Some((n, n)),
            d,
            cmyk,
            false,
            cancel,
        )?;
        let Some(raster) = page_raster.into_iter().next() else {
            continue;
        };
        let map = PageMap {
            mb,
            rot,
            scale: d / 72.0,
        };
        let mut res = pdf::resources(&doc, *pid);
        let mut xobjects = pdf::sub(&doc, &res, b"XObject")
            .cloned()
            .unwrap_or_default();
        let mut egs = pdf::sub(&doc, &res, b"ExtGState")
            .cloned()
            .unwrap_or_default();
        egs.set(
            "VpNorm",
            Object::Dictionary(Dictionary::from_iter(vec![
                ("ca", Object::Real(1.0)),
                ("CA", Object::Real(1.0)),
                ("BM", Object::Name(b"Normal".to_vec())),
                ("SMask", Object::Name(b"None".to_vec())),
                ("OP", Object::Boolean(false)),
                ("op", Object::Boolean(false)),
            ])),
        );
        // replacements, by byte range
        let mut repl: Vec<(usize, usize, Vec<u8>)> = Vec::new();
        for (a, b, hi) in &spans {
            let (_, h) = &hits[*hi];
            let Some(bb) = h.bbox else { continue };
            let bb = [
                bb[0].max(mb[0]),
                bb[1].max(mb[1]),
                bb[2].min(mb[2]),
                bb[3].min(mb[3]),
            ];
            if bb[2] <= bb[0] || bb[3] <= bb[1] {
                // nothing visible: drop the painting, keep the path ending
                let op = &ops[*b];
                let keep_clip = matches!(
                    op.name.as_str(),
                    "f" | "F" | "f*" | "S" | "s" | "B" | "B*" | "b" | "b*"
                );
                repl.push((
                    ops[*a].start,
                    op.end,
                    if keep_clip && a == b {
                        b"n".to_vec()
                    } else {
                        vec![]
                    },
                ));
                continue;
            }
            let (x0, y0, x1, y1) = map.rect(bb);
            let (x0, y0) = (x0.saturating_sub(1), y0.saturating_sub(1));
            let (x1, y1) = ((x1 + 1).min(raster.w), (y1 + 1).min(raster.h));
            if x1 <= x0 || y1 <= y0 {
                continue;
            }
            let piece = raster.crop(x0, y0, x1, y1).unrotate(rot);
            let ub = map.user_rect((x0, y0, x1, y1));
            next_id += 1;
            let name = format!("VpFlat{next_id}");
            let mut sd = Dictionary::new();
            sd.set("Type", Object::Name(b"XObject".to_vec()));
            sd.set("Subtype", Object::Name(b"Image".to_vec()));
            sd.set("Width", piece.w as i64);
            sd.set("Height", piece.h as i64);
            sd.set("BitsPerComponent", 8);
            sd.set(
                "ColorSpace",
                Object::Name(if piece.n == 4 {
                    b"DeviceCMYK".to_vec()
                } else {
                    b"DeviceRGB".to_vec()
                }),
            );
            let mut s = Stream::new(sd, piece.data);
            let _ = s.compress();
            let iid = doc.add_object(s);
            xobjects.set(name.clone(), Object::Reference(iid));
            // image unit square → user rect, expressed in the op's current user space
            let img: M = [ub[2] - ub[0], 0.0, 0.0, ub[3] - ub[1], ub[0], ub[1]];
            let ctm = h.ctm.unwrap_or(pdf::ID);
            let m = invert(&ctm).map(|inv| mul(&img, &inv)).unwrap_or(img);
            let first = &ops[*a];
            let last = &ops[*b];
            let path_paint = a == b
                && matches!(
                    last.name.as_str(),
                    "f" | "F" | "f*" | "S" | "s" | "B" | "B*" | "b" | "b*"
                );
            let snippet = format!(
                "{}q /VpNorm gs {} {} {} {} {} {} cm /{name} Do Q",
                if path_paint { "n " } else { "" },
                fmt(m[0]),
                fmt(m[1]),
                fmt(m[2]),
                fmt(m[3]),
                fmt(m[4]),
                fmt(m[5])
            );
            repl.push((first.start, last.end, snippet.into_bytes()));
            let area = (ub[2] - ub[0]) * (ub[3] - ub[1]) / (wpt * hpt) * 100.0;
            let mm = |v: f64| (v / 72.0 * 25.4 * 10.0).round() / 10.0;
            rep.objects.push(Flattened {
                page: n,
                kinds: h.kinds.iter().cloned().collect(),
                mm: [
                    mm(ub[0] - mb[0]),
                    mm(ub[1] - mb[1]),
                    mm(ub[2] - ub[0]),
                    mm(ub[3] - ub[1]),
                ],
                area_pct: (area * 10.0).round() / 10.0,
                dpi: d.round(),
                color: if piece.n == 4 {
                    "CMYK".into()
                } else {
                    "RGB".into()
                },
            });
        }
        if repl.is_empty() {
            continue;
        }
        // overlapping spans (two hits in one text object): keep the first
        repl.sort_by_key(|r| (r.0, std::cmp::Reverse(r.1)));
        let mut merged: Vec<(usize, usize, Vec<u8>)> = Vec::new();
        for r in repl {
            match merged.last_mut() {
                Some(l) if r.0 < l.1 => {
                    if !r.2.is_empty() {
                        l.2.push(b' ');
                        l.2.extend(r.2);
                    }
                    l.1 = l.1.max(r.1);
                }
                _ => merged.push(r),
            }
        }
        let mut nb = Vec::with_capacity(bytes.len());
        let mut pos = 0;
        for (s, e, r) in merged {
            nb.extend_from_slice(&bytes[pos..s]);
            nb.push(b' ');
            nb.extend_from_slice(&r);
            nb.push(b' ');
            pos = e;
        }
        nb.extend_from_slice(&bytes[pos..]);
        let mut cs = Stream::new(Dictionary::new(), nb);
        let _ = cs.compress();
        let cid = doc.add_object(cs);
        res.set("XObject", Object::Dictionary(xobjects));
        res.set("ExtGState", Object::Dictionary(egs));
        let all_transparency = what.alpha && what.blend && what.soft_mask && what.image_alpha;
        if let Ok(pd) = doc.get_dictionary_mut(*pid) {
            pd.set("Contents", Object::Reference(cid));
            pd.set("Resources", Object::Dictionary(res));
            if all_transparency {
                pd.remove(b"Group");
            }
        }
        rep.pages_changed.push(n);
    }
    doc.prune_objects();
    doc.save(out)?;
    Ok(rep)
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
}
