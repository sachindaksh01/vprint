//! Printer's marks, ported from the original `SheetMarks`: outer crop marks,
//! registration targets (edge middles), CMYK colour bar and the job slug.
//! Coordinates are points, y down, matching the placed pages.

use serde::Serialize;

use super::{PlacedPage, Settings, mm_to_pt};

#[derive(Debug, Clone, Serialize, PartialEq)]
#[serde(tag = "t", rename_all = "camelCase")]
pub enum MarkOp {
    Line { x1: f64, y1: f64, x2: f64, y2: f64, w: f64 },
    Circle { cx: f64, cy: f64, r: f64, w: f64 },
    /// Filled CMYK rectangle with a thin black outline.
    Patch { x: f64, y: f64, w: f64, h: f64, cmyk: [f64; 4] },
    /// `y` is the baseline.
    Text { x: f64, y: f64, size: f64, text: String },
}

#[derive(Clone, Copy)]
struct R {
    x: f64,
    y: f64,
    w: f64,
    h: f64,
}

fn overlap(a: R, b: R) -> bool {
    a.x < b.x + b.w && a.x + a.w > b.x && a.y < b.y + b.h && a.y + a.h > b.y
}

fn inflate(r: R, d: f64) -> R {
    R { x: r.x - d, y: r.y - d, w: r.w + 2.0 * d, h: r.h + 2.0 * d }
}

struct Ctx {
    sw: f64,
    sh: f64,
    pieces: Vec<R>,
    taken: Vec<R>,
    ops: Vec<MarkOp>,
}

impl Ctx {
    fn on_sheet(&self, r: R) -> bool {
        r.x >= -0.5 && r.y >= -0.5 && r.x + r.w <= self.sw + 0.5 && r.y + r.h <= self.sh + 0.5
    }

    fn clear(&self, r: R, clear_mm: f64, info: bool) -> bool {
        let d = mm_to_pt(clear_mm);
        for p in &self.pieces {
            let shrunk = R { x: p.x + 0.2, y: p.y + 0.2, w: (p.w - 0.4).max(0.0), h: (p.h - 0.4).max(0.0) };
            if overlap(r, inflate(shrunk, d)) {
                return false;
            }
        }
        if info {
            for t in &self.taken {
                if overlap(r, inflate(*t, mm_to_pt(0.5))) {
                    return false;
                }
            }
        }
        true
    }

    fn tick(&mut self, x1: f64, y1: f64, x2: f64, y2: f64, w: f64) {
        let r = R { x: x1.min(x2) - w / 2.0, y: y1.min(y2) - w / 2.0, w: (x2 - x1).abs() + w, h: (y2 - y1).abs() + w };
        if self.on_sheet(r) && self.clear(r, 0.0, false) {
            self.ops.push(MarkOp::Line { x1, y1, x2, y2, w });
            self.taken.push(r);
        }
    }
}

fn expand(text: &str, vars: &[(&str, String)]) -> String {
    let mut out = text.to_string();
    for (k, v) in vars {
        out = out.replace(&format!("{{{k}}}"), v).replace(&format!("({k})"), v);
    }
    out
}

pub struct MarkJob<'a> {
    pub sheet_no: usize,
    pub sheets: usize,
    pub back: bool,
    pub s: &'a Settings,
}

pub fn build(sw: f64, sh: f64, pages: &[PlacedPage], job: &MarkJob) -> Vec<MarkOp> {
    let s = job.s;
    if !(s.crop_marks || s.target_marks || s.colour_bar || s.job_slug) || pages.is_empty() {
        return vec![];
    }
    let mut c = Ctx {
        sw,
        sh,
        pieces: pages.iter().map(|p| R { x: p.x, y: p.y, w: p.w, h: p.h }).collect(),
        taken: vec![],
        ops: vec![],
    };
    let (mut l, mut t, mut r, mut b) = (f64::MAX, f64::MAX, f64::MIN, f64::MIN);
    for p in &c.pieces {
        l = l.min(p.x);
        t = t.min(p.y);
        r = r.max(p.x + p.w);
        b = b.max(p.y + p.h);
    }

    // Crop marks — outer corners, 4 mm long, 2 mm clear, 0.25 pt.
    if s.crop_marks {
        let (d, n, w) = (mm_to_pt(2.0), mm_to_pt(4.0), 0.25);
        for x in [l, r] {
            c.tick(x, t - d - n, x, t - d, w);
            c.tick(x, b + d, x, b + d + n, w);
        }
        for y in [t, b] {
            c.tick(l - d - n, y, l - d, y, w);
            c.tick(r + d, y, r + d + n, y, w);
        }
    }

    // Registration targets — the four edge middles, 8 mm, 6 mm in from the edge.
    let target_mm = 8.0;
    if s.target_marks {
        let size = mm_to_pt(target_mm);
        let d = mm_to_pt(6.0);
        let (cx, cy) = (sw / 2.0, sh / 2.0);
        for (x, y) in [(cx, d), (cx, sh - d), (d, cy), (sw - d, cy)] {
            let rect = R { x: x - size / 2.0, y: y - size / 2.0, w: size, h: size };
            if !c.on_sheet(rect) || !c.clear(rect, 0.3, true) {
                continue;
            }
            let half = size / 2.0;
            c.ops.push(MarkOp::Circle { cx: x, cy: y, r: half * 0.6, w: 0.4 });
            c.ops.push(MarkOp::Line { x1: x - half, y1: y, x2: x + half, y2: y, w: 0.4 });
            c.ops.push(MarkOp::Line { x1: x, y1: y - half, x2: x, y2: y + half, w: 0.4 });
            c.taken.push(rect);
        }
    }

    // CMYK colour bar — solids then 50 % tints, centred along the bottom edge
    // (top if the bottom touches artwork), leaving room for the middle target.
    if s.colour_bar {
        let mut swatches: Vec<[f64; 4]> = vec![
            [1.0, 0.0, 0.0, 0.0],
            [0.0, 1.0, 0.0, 0.0],
            [0.0, 0.0, 1.0, 0.0],
            [0.0, 0.0, 0.0, 1.0],
        ];
        swatches.extend([[0.5, 0.0, 0.0, 0.0], [0.0, 0.5, 0.0, 0.0], [0.0, 0.0, 0.5, 0.0], [0.0, 0.0, 0.0, 0.5]]);
        let (pw, ph, d) = (mm_to_pt(6.0), mm_to_pt(4.0), mm_to_pt(2.0));
        let (lo, hi) = (mm_to_pt(12.0), sw - mm_to_pt(12.0));
        let count = swatches.len();
        if hi - lo >= pw * 2.0 {
            let mid_gap = if s.target_marks { mm_to_pt((target_mm + 6.0_f64).max(16.0)) } else { 0.0 };
            let total = count as f64 * pw;
            let start = (lo + hi - total - mid_gap) / 2.0;
            let boxes = |y: f64| -> Vec<R> {
                let mut x = start;
                (0..count)
                    .map(|k| {
                        if mid_gap > 0.0 && k == count / 2 {
                            x += mid_gap;
                        }
                        let r = R { x, y, w: pw, h: ph };
                        x += pw;
                        r
                    })
                    .collect()
            };
            for y in [sh - d - ph, d] {
                let bx = boxes(y);
                if bx.iter().all(|&r| c.on_sheet(r) && c.clear(r, 0.3, true)) {
                    for (r, cmyk) in bx.into_iter().zip(&swatches) {
                        c.ops.push(MarkOp::Patch { x: r.x, y: r.y, w: r.w, h: r.h, cmyk: *cmyk });
                        c.taken.push(r);
                    }
                    break;
                }
            }
        }
    }

    // Job slug — bottom left, 8 pt.
    if s.job_slug {
        let side = if s.duplex && job.back { "Back" } else { "Front" };
        let text = expand(
            "{filename} · Sheet {sheet} of {sheets} · {side} · {date}",
            &[
                ("filename", s.job_name.clone()),
                ("sheet", job.sheet_no.to_string()),
                ("sheets", job.sheets.to_string()),
                ("side", side.to_string()),
                ("date", s.job_date.clone()),
            ],
        );
        let size = 8.0;
        let (w, h) = (text.chars().count() as f64 * size * 0.5, size * 1.15);
        let (x, y) = (mm_to_pt(5.0), sh - mm_to_pt(5.0) - h);
        let rect = R { x, y, w, h };
        if c.on_sheet(rect) && c.clear(rect, 0.3, true) {
            c.ops.push(MarkOp::Text { x, y: y + h * 0.8, size, text });
        }
    }
    c.ops
}

#[cfg(test)]
mod tests {
    use super::*;

    fn page(x: f64, y: f64, w: f64, h: f64) -> PlacedPage {
        PlacedPage { page_number: 1, link_id: 0, x, y, w, h, rot: 0, fine: 0.0 }
    }

    fn job(s: &Settings) -> MarkJob<'_> {
        MarkJob { sheet_no: 1, sheets: 3, back: false, s }
    }

    #[test]
    fn crop_marks_sit_outside_the_block_corners() {
        let s = Settings { crop_marks: true, ..Settings::default() };
        let ops = build(600.0, 800.0, &[page(100.0, 100.0, 200.0, 300.0)], &job(&s));
        assert_eq!(ops.len(), 8);
        assert!(ops.contains(&MarkOp::Line { x1: 100.0, y1: 100.0 - mm_to_pt(2.0) - mm_to_pt(4.0), x2: 100.0, y2: 100.0 - mm_to_pt(2.0), w: 0.25 }));
    }

    #[test]
    fn marks_that_would_cover_the_art_are_skipped() {
        let s = Settings { crop_marks: true, ..Settings::default() };
        // the page fills the sheet, so no tick fits on it
        assert!(build(200.0, 300.0, &[page(0.0, 0.0, 200.0, 300.0)], &job(&s)).is_empty());
    }

    #[test]
    fn registration_targets_are_four_edge_middles() {
        let s = Settings { target_marks: true, ..Settings::default() };
        let ops = build(600.0, 800.0, &[page(200.0, 300.0, 200.0, 200.0)], &job(&s));
        assert_eq!(ops.iter().filter(|o| matches!(o, MarkOp::Circle { .. })).count(), 4);
    }

    #[test]
    fn colour_bar_has_eight_patches_with_a_gap_for_the_middle_target() {
        let s = Settings { colour_bar: true, target_marks: true, ..Settings::default() };
        let ops = build(700.0, 800.0, &[page(200.0, 300.0, 200.0, 200.0)], &job(&s));
        let xs: Vec<f64> = ops.iter().filter_map(|o| if let MarkOp::Patch { x, .. } = o { Some(*x) } else { None }).collect();
        assert_eq!(xs.len(), 8);
        let gap = xs[4] - (xs[3] + mm_to_pt(6.0));
        assert!((gap - mm_to_pt(16.0)).abs() < 1e-6);
    }

    #[test]
    fn slug_fills_in_the_job_variables() {
        let s = Settings { job_slug: true, job_name: "card".into(), job_date: "2026-12-09".into(), ..Settings::default() };
        let ops = build(600.0, 800.0, &[page(200.0, 300.0, 200.0, 200.0)], &job(&s));
        match &ops[0] {
            MarkOp::Text { text, .. } => assert_eq!(text, "card · Sheet 1 of 3 · Front · 2026-12-09"),
            o => panic!("{o:?}"),
        }
    }
}
