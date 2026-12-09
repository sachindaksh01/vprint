//! Side Binding: every page grows by a strip on its binding side, filled
//! with the page's own colours (edge stretched), a mirror of the design, white
//! or one colour, and optionally pin marks. A vector port of `SideBind` — the
//! "same colours" fill stretches a hair-thin slice of the page's edge into the
//! strip instead of re-sampling pixels, so the file stays vector.

use lopdf::content::{Content, Operation};
use lopdf::{Dictionary, Document, Object, ObjectId, Stream};
use serde::Deserialize;

use super::render::{RenderError, Source, page_to_form};
use super::{PT_PER_MM, mm_to_pt};

#[derive(Debug, Clone, Deserialize)]
#[serde(rename_all = "camelCase", default)]
pub struct SideBindSettings {
    pub duplex: bool,
    pub edge: String,
    pub strip_mm: f64,
    pub fill: String,
    pub color: String,
    pub pin_marks: bool,
    pub pins: i32,
    pub pin_inset_mm: f64,
}

impl Default for SideBindSettings {
    fn default() -> Self {
        Self {
            duplex: false,
            edge: "left".into(),
            strip_mm: 10.0,
            fill: "match".into(),
            color: String::new(),
            pin_marks: false,
            pins: 2,
            pin_inset_mm: 5.0,
        }
    }
}

fn opposite(e: &str) -> &'static str {
    match e {
        "left" => "right",
        "right" => "left",
        "top" => "bottom",
        _ => "top",
    }
}

/// The binding side of page `index` (0-based); with both sides, left/right swap on backs.
pub fn edge_of(s: &SideBindSettings, index: usize) -> &'static str {
    let e = match s.edge.as_str() {
        "right" => "right",
        "top" => "top",
        "bottom" => "bottom",
        _ => "left",
    };
    if s.duplex && index % 2 == 1 && (e == "left" || e == "right") { opposite(e) } else { e }
}

pub fn strip_pt(s: &SideBindSettings) -> f64 {
    mm_to_pt(s.strip_mm.clamp(0.0, 100.0))
}

/// Size of a bound page: (w, h) of the page plus the strip on its binding side.
pub fn bound_size(w: f64, h: f64, s: &SideBindSettings, index: usize) -> (f64, f64) {
    let b = strip_pt(s);
    match edge_of(s, index) {
        "left" | "right" => (w + b, h),
        _ => (w, h + b),
    }
}

fn hex(c: &str) -> Option<(f64, f64, f64)> {
    let t = c.trim().trim_start_matches('#');
    if t.len() != 6 {
        return None;
    }
    let v = u32::from_str_radix(t, 16).ok()?;
    Some((f64::from(v >> 16 & 255) / 255.0, f64::from(v >> 8 & 255) / 255.0, f64::from(v & 255) / 255.0))
}

fn r(v: f64) -> Object {
    Object::Real(v as f32)
}

fn op(name: &str, args: &[f64]) -> Operation {
    Operation::new(name, args.iter().map(|&v| r(v)).collect())
}

/// Pin marks in the bound page's own top-left, y-down coordinates:
/// `(x1, y1, x2, y2)` lines.
pub fn pin_lines(s: &SideBindSettings, edge: &str, w: f64, h: f64) -> Vec<(f64, f64, f64, f64)> {
    let b = strip_pt(s);
    let n = s.pins.clamp(1, 6);
    let inset = mm_to_pt(s.pin_inset_mm).clamp(mm_to_pt(1.0), mm_to_pt(1.0).max(b - mm_to_pt(1.0)));
    let vertical = edge == "left" || edge == "right";
    let len = if vertical { h } else { w };
    let half = mm_to_pt(6.0).min(len / (f64::from(n) * 2.5));
    let (bw, bh) = if vertical { (w + b, h) } else { (w, h + b) };
    (0..n)
        .map(|i| {
            let c = len * (f64::from(i) + 0.5) / f64::from(n);
            match edge {
                "left" => (inset, c - half, inset, c + half),
                "right" => (bw - inset, c - half, bw - inset, c + half),
                "top" => (c - half, inset, c + half, inset),
                _ => (c - half, bh - inset, c + half, bh - inset),
            }
        })
        .collect()
}

fn page_ops(form: &[u8], w: f64, h: f64, edge: &str, s: &SideBindSettings) -> (Vec<Operation>, f64, f64) {
    let b = strip_pt(s);
    let (bw, bh) = match edge {
        "left" | "right" => (w + b, h),
        _ => (w, h + b),
    };
    // where the page itself sits (PDF coords, y up) and the strip rectangle
    let (px, py, sx, sy, sw, sh) = match edge {
        "left" => (b, 0.0, 0.0, 0.0, b, h),
        "right" => (0.0, 0.0, w, 0.0, b, h),
        "top" => (0.0, 0.0, 0.0, h, w, b),
        _ => (0.0, b, 0.0, 0.0, w, b),
    };
    let name = Object::Name(form.to_vec());
    let mut ops = Vec::new();
    let draw_page = |ops: &mut Vec<Operation>, m: [f64; 6]| {
        ops.push(Operation::new("q", vec![]));
        ops.push(op("cm", &m));
        ops.push(Operation::new("Do", vec![name.clone()]));
        ops.push(Operation::new("Q", vec![]));
    };
    if b > 0.0 {
        ops.push(Operation::new("q", vec![]));
        ops.push(op("re", &[sx, sy, sw, sh]));
        ops.push(Operation::new("W", vec![]));
        ops.push(Operation::new("n", vec![]));
        match s.fill.as_str() {
            "white" | "colour" => {
                let (rr, gg, bb) = if s.fill == "colour" { hex(&s.color).unwrap_or((1.0, 1.0, 1.0)) } else { (1.0, 1.0, 1.0) };
                ops.push(op("rg", &[rr, gg, bb]));
                ops.push(op("re", &[sx, sy, sw, sh]));
                ops.push(Operation::new("f", vec![]));
            }
            "mirror" => {
                let m = match edge {
                    "left" => [-1.0, 0.0, 0.0, 1.0, b, py],
                    "right" => [-1.0, 0.0, 0.0, 1.0, 2.0 * w, py],
                    "top" => [1.0, 0.0, 0.0, -1.0, px, 2.0 * h],
                    _ => [1.0, 0.0, 0.0, -1.0, px, b],
                };
                draw_page(&mut ops, m);
            }
            _ => {
                // stretch a thin slice of the edge across the strip
                let eps = 0.5_f64.min(if edge == "left" || edge == "right" { w } else { h });
                let k = b / eps;
                let m = match edge {
                    "left" => [k, 0.0, 0.0, 1.0, 0.0, py],
                    "right" => [k, 0.0, 0.0, 1.0, w - (w - eps) * k, py],
                    "top" => [1.0, 0.0, 0.0, k, px, h - (h - eps) * k],
                    _ => [1.0, 0.0, 0.0, k, px, 0.0],
                };
                draw_page(&mut ops, m);
            }
        }
        ops.push(Operation::new("Q", vec![]));
    }
    draw_page(&mut ops, [1.0, 0.0, 0.0, 1.0, px, py]);
    if s.pin_marks && b > 0.0 {
        ops.push(Operation::new("q", vec![]));
        ops.push(op("K", &[0.0, 0.0, 0.0, 1.0]));
        ops.push(op("w", &[0.4]));
        let t = mm_to_pt(1.2);
        let mut line = |x1: f64, y1: f64, x2: f64, y2: f64| {
            ops.push(op("m", &[x1, bh - y1]));
            ops.push(op("l", &[x2, bh - y2]));
            ops.push(Operation::new("S", vec![]));
        };
        for (x1, y1, x2, y2) in pin_lines(s, edge, w, h) {
            line(x1, y1, x2, y2);
            if (x1 - x2).abs() < 0.01 {
                line(x1 - t, y1, x1 + t, y1);
                line(x2 - t, y2, x2 + t, y2);
            } else {
                line(x1, y1 - t, x1, y1 + t);
                line(x2, y2 - t, x2, y2 + t);
            }
        }
        ops.push(Operation::new("Q", vec![]));
    }
    (ops, bw, bh)
}

/// Builds the bound book: one page per source page.
pub fn bind_document(source: &Source, s: &SideBindSettings) -> Result<Document, RenderError> {
    let mut doc = source.doc.clone();
    let forms: Vec<ObjectId> = source.page_ids.iter().map(|&id| page_to_form(&mut doc, id)).collect::<Result<_, _>>()?;
    let root = doc
        .catalog()
        .ok()
        .and_then(|c| c.get(b"Pages").ok().cloned())
        .and_then(|o| o.as_reference().ok())
        .ok_or(RenderError::NoPages)?;
    let mut kids = Vec::new();
    for (i, form_id) in forms.iter().enumerate() {
        let (w, h) = source.sizes[i];
        let edge = edge_of(s, i);
        let (ops, bw, bh) = page_ops(b"P0", w, h, edge, s);
        let content = doc.add_object(Object::Stream(Stream::new(Dictionary::new(), Content { operations: ops }.encode()?)));
        let mut xo = Dictionary::new();
        xo.set("P0", Object::Reference(*form_id));
        let mut res = Dictionary::new();
        res.set("XObject", Object::Dictionary(xo));
        let mut page = Dictionary::new();
        page.set("Type", Object::Name(b"Page".to_vec()));
        page.set("Parent", Object::Reference(root));
        page.set("MediaBox", Object::Array(vec![r(0.0), r(0.0), r(bw), r(bh)]));
        page.set("Resources", Object::Dictionary(res));
        page.set("Contents", Object::Reference(content));
        kids.push(Object::Reference(doc.add_object(Object::Dictionary(page))));
    }
    let n = kids.len();
    if let Some(Object::Dictionary(d)) = doc.objects.get_mut(&root) {
        d.set("Kids", Object::Array(kids));
        d.set("Count", Object::Integer(n as i64));
        d.remove(b"Rotate");
        d.remove(b"MediaBox");
    }
    doc.prune_objects();
    Ok(doc)
}

pub fn bind_to_file(source: &Source, s: &SideBindSettings, out: &std::path::Path) -> Result<(), RenderError> {
    bind_document(source, s)?.save(out)?;
    Ok(())
}

#[allow(dead_code)]
const _: f64 = PT_PER_MM;

#[cfg(test)]
mod tests {
    use super::*;
    use crate::impose::render::tests::source;

    #[test]
    fn duplex_swaps_left_and_right_on_backs_only() {
        let s = SideBindSettings { duplex: true, ..Default::default() };
        assert_eq!([edge_of(&s, 0), edge_of(&s, 1), edge_of(&s, 2)], ["left", "right", "left"]);
        let t = SideBindSettings { duplex: true, edge: "top".into(), ..Default::default() };
        assert_eq!(edge_of(&t, 1), "top");
    }

    #[test]
    fn pages_grow_by_the_strip_on_the_binding_side() {
        let (w, h) = (mm_to_pt(100.0), mm_to_pt(150.0));
        let s = SideBindSettings::default();
        let (bw, bh) = bound_size(w, h, &s, 0);
        assert!((bw - w - mm_to_pt(10.0)).abs() < 1e-9 && (bh - h).abs() < 1e-9);
        let t = SideBindSettings { edge: "top".into(), ..Default::default() };
        let (bw, bh) = bound_size(w, h, &t, 0);
        assert!((bw - w).abs() < 1e-9 && (bh - h - mm_to_pt(10.0)).abs() < 1e-9);
    }

    #[test]
    fn pins_sit_inside_the_strip() {
        let s = SideBindSettings { pins: 3, ..Default::default() };
        let l = pin_lines(&s, "left", mm_to_pt(100.0), mm_to_pt(150.0));
        assert_eq!(l.len(), 3);
        assert!(l.iter().all(|p| (p.0 - mm_to_pt(5.0)).abs() < 1e-9 && p.1 < p.3));
    }

    #[test]
    fn every_fill_writes_a_page_per_source_page() {
        for fill in ["match", "mirror", "white", "colour"] {
            let s = SideBindSettings { fill: fill.into(), color: "#336699".into(), pin_marks: true, ..Default::default() };
            let out = std::env::temp_dir().join(format!("unikit_sidebind_{fill}.pdf"));
            bind_to_file(&source(3, 100.0, 150.0), &s, &out).unwrap();
            let back = Source::load(&out).unwrap();
            assert_eq!(back.page_count(), 3);
            assert!((back.sizes[0].0 - (mm_to_pt(100.0) + mm_to_pt(10.0))).abs() < 0.01);
        }
    }

    #[test]
    #[ignore]
    fn visual_demo() {
        let src = Source::load(std::path::Path::new(&std::env::var("SB_SRC").unwrap())).unwrap();
        for fill in ["match", "mirror"] {
            let s = SideBindSettings { fill: fill.into(), pin_marks: true, pins: 3, ..Default::default() };
            bind_to_file(&src, &s, &std::env::temp_dir().join(format!("sb_demo_{fill}.pdf"))).unwrap();
        }
    }
}
