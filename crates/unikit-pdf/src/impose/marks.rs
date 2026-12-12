//! Printer's marks, ported from the original `SheetMarks`. A job carries a
//! list of marks ([`MarkSpec`]); every sheet module draws that same list.
//! Kinds drawn here: crop, gap, trim, perf, fold, target, angle, bar, text,
//! code (QR / barcode) and pic (picture or PDF). Coordinates are points, y
//! down, matching the placed pages.

use serde::{Deserialize, Serialize};

use super::{PlacedPage, Settings, mm_to_pt};

/// One entry of the marks list (the original `SheetMark`).
#[derive(Debug, Clone, Deserialize, PartialEq)]
#[serde(rename_all = "camelCase", default)]
pub struct MarkSpec {
    pub kind: String,
    pub name: String,
    pub on: bool,
    /// 0 both sides, 1 fronts only, 2 backs only
    pub print_on: u8,
    /// 0 registration (every plate), 1 K, 2 C, 3 M, 4 Y
    pub ink: u8,
    /// crop: 0 outer, 1 inner, 2 both
    #[serde(rename = "where")]
    pub where_: u8,
    pub length_mm: f64,
    pub distance_mm: f64,
    pub line_width_pt: f64,
    pub skip_empty: bool,
    pub outside_only: bool,
    pub dashed: bool,
    pub mirror_backs: bool,
    /// target: 0 registration, 1 bull's-eye, 2 star
    pub style: u8,
    /// target: 0 edge middles, 1 corners, 2 both. angle: 0 TL, 1 TR, 2 BL, 3 BR
    pub spots: u8,
    pub size_mm: f64,
    pub bar_inks: u8,
    pub tints: u8,
    pub patch_w_mm: f64,
    pub patch_h_mm: f64,
    /// bar: 0 bottom, 1 top, 2 left, 3 right
    pub edge: u8,
    /// bar: 0 start, 1 centre, 2 end
    pub along: u8,
    pub tiled: bool,
    pub text: String,
    pub font_pt: f64,
    pub bold: bool,
    /// text: 0..8 = top-left .. bottom-right
    pub pos: u8,
    pub turn: u8,
    pub off_x_mm: f64,
    pub off_y_mm: f64,
    pub from_block: bool,
    /// perf / fold: positions in mm from each piece's left (dir 1) or top (dir 0) edge, "20, 40"
    pub at: String,
    /// perf / fold: 0 lines across (horizontal), 1 lines down (vertical)
    pub dir: u8,
    /// code: qr, code128, code39, ean13, ean8, upca, itf, …
    pub code: String,
    /// code: bar height for 1-D barcodes
    pub code_h_mm: f64,
    /// pic: the picture (PNG, JPEG, …) or PDF (first page)
    pub file: String,
    /// pic: height / width of the picture
    pub aspect: f64,
}

impl Default for MarkSpec {
    fn default() -> Self {
        Self {
            kind: "crop".into(),
            name: String::new(),
            on: true,
            print_on: 0,
            ink: 1,
            where_: 2,
            length_mm: 4.0,
            distance_mm: 2.0,
            line_width_pt: 0.25,
            skip_empty: true,
            outside_only: true,
            dashed: false,
            mirror_backs: true,
            style: 0,
            spots: 0,
            size_mm: 8.0,
            bar_inks: 0,
            tints: 1,
            patch_w_mm: 6.0,
            patch_h_mm: 4.0,
            edge: 0,
            along: 1,
            tiled: false,
            text: String::new(),
            font_pt: 8.0,
            bold: false,
            pos: 7,
            turn: 0,
            off_x_mm: 0.0,
            off_y_mm: 0.0,
            from_block: false,
            at: String::new(),
            dir: 0,
            code: "qr".into(),
            code_h_mm: 10.0,
            file: String::new(),
            aspect: 1.0,
        }
    }
}

const INK_CMYK: [[f64; 4]; 5] = [
    [1.0, 1.0, 1.0, 1.0],
    [0.0, 0.0, 0.0, 1.0],
    [1.0, 0.0, 0.0, 0.0],
    [0.0, 1.0, 0.0, 0.0],
    [0.0, 0.0, 1.0, 0.0],
];

#[derive(Debug, Clone, Serialize, PartialEq)]
#[serde(tag = "t", rename_all = "camelCase")]
pub enum MarkOp {
    Line { x1: f64, y1: f64, x2: f64, y2: f64, w: f64, dashed: bool, col: [f64; 4] },
    Circle { cx: f64, cy: f64, r: f64, w: f64, fill: bool, col: [f64; 4] },
    Poly { pts: Vec<(f64, f64)>, col: [f64; 4] },
    /// Filled CMYK rectangle with a thin black outline.
    Patch { x: f64, y: f64, w: f64, h: f64, cmyk: [f64; 4] },
    /// Drawn at `(ax, ay)`, turned `turn` x 90° clockwise; `(dx, base)` is the
    /// baseline start in that turned frame.
    Text { ax: f64, ay: f64, turn: u8, dx: f64, base: f64, size: f64, bold: bool, text: String, col: [f64; 4] },
    /// Filled rectangles (QR modules, barcode bars) at `(ax, ay)` turned like text;
    /// each is `(x, y, w, h)` y down in that turned frame.
    Rects { ax: f64, ay: f64, turn: u8, rects: Vec<(f64, f64, f64, f64)>, col: [f64; 4] },
    /// A picture or the first page of a PDF, filling `(dx, dy, w, h)` in the turned frame.
    Image { ax: f64, ay: f64, turn: u8, dx: f64, dy: f64, w: f64, h: f64, file: String },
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

fn p(mm: f64) -> f64 {
    mm_to_pt(mm)
}

fn distinct(v: impl Iterator<Item = f64>) -> Vec<f64> {
    let mut out: Vec<f64> = v.map(|x| (x * 100.0).round() / 100.0).collect();
    out.sort_by(|a, b| a.partial_cmp(b).unwrap_or(std::cmp::Ordering::Equal));
    out.dedup();
    out
}

struct Ctx {
    sw: f64,
    sh: f64,
    pieces: Vec<R>,
    taken: Vec<R>,
    ops: Vec<MarkOp>,
    back: bool,
    tumble: bool,
    tick_band_mm: f64,
    mid_target_mm: f64,
}

impl Ctx {
    fn on_sheet(&self, r: R) -> bool {
        r.x >= -0.5 && r.y >= -0.5 && r.x + r.w <= self.sw + 0.5 && r.y + r.h <= self.sh + 0.5
    }

    fn clear(&self, r: R, clear_mm: f64, info: bool) -> bool {
        let d = p(clear_mm);
        for pc in &self.pieces {
            let shrunk = R { x: pc.x + 0.2, y: pc.y + 0.2, w: (pc.w - 0.4).max(0.0), h: (pc.h - 0.4).max(0.0) };
            if overlap(r, inflate(shrunk, d)) {
                return false;
            }
        }
        if info {
            for t in &self.taken {
                if overlap(r, inflate(*t, p(0.5))) {
                    return false;
                }
            }
        }
        true
    }

    fn bounds(&self) -> (f64, f64, f64, f64) {
        let (mut l, mut t, mut r, mut b) = (f64::MAX, f64::MAX, f64::MIN, f64::MIN);
        for pc in &self.pieces {
            l = l.min(pc.x);
            t = t.min(pc.y);
            r = r.max(pc.x + pc.w);
            b = b.max(pc.y + pc.h);
        }
        (l, t, r, b)
    }

    fn line(&mut self, x1: f64, y1: f64, x2: f64, y2: f64, w: f64, dashed: bool, col: [f64; 4]) {
        self.ops.push(MarkOp::Line { x1, y1, x2, y2, w, dashed, col });
    }

    fn tick(&mut self, m: &MarkSpec, x1: f64, y1: f64, x2: f64, y2: f64, quiet: bool) {
        let w = m.line_width_pt.max(0.05);
        let r = R { x: x1.min(x2) - w / 2.0, y: y1.min(y2) - w / 2.0, w: (x2 - x1).abs() + w, h: (y2 - y1).abs() + w };
        if self.on_sheet(r) && self.clear(r, 0.0, false) {
            self.line(x1, y1, x2, y2, w, m.dashed, INK_CMYK[usize::from(m.ink.min(4))]);
            self.taken.push(r);
        } else {
            let _ = quiet;
        }
    }
}

fn corner_ticks(c: &mut Ctx, m: &MarkSpec, rects: &[R], off: f64, len: f64) {
    for r in rects {
        let (x, x2, y, y2) = (r.x, r.x + r.w, r.y, r.y + r.h);
        for (a, b, cc, d) in [
            (x - off - len, y, x - off, y),
            (x, y - off - len, x, y - off),
            (x2 + off, y, x2 + off + len, y),
            (x2, y - off - len, x2, y - off),
            (x - off - len, y2, x - off, y2),
            (x, y2 + off, x, y2 + off + len),
            (x2 + off, y2, x2 + off + len, y2),
            (x2, y2 + off, x2, y2 + off + len),
        ] {
            c.tick(m, a, b, cc, d, true);
        }
    }
}

fn crop(c: &mut Ctx, m: &MarkSpec) {
    let (d, n) = (p(m.distance_mm.max(0.0)), p(m.length_mm.max(0.5)));
    if c.pieces.is_empty() {
        return;
    }
    let (l, t, r, b) = c.bounds();
    let xs = distinct(c.pieces.iter().flat_map(|q| [q.x, q.x + q.w]));
    let ys = distinct(c.pieces.iter().flat_map(|q| [q.y, q.y + q.h]));
    let outer = |v: f64, lo: f64, hi: f64| (v - lo).abs() < 0.5 || (v - hi).abs() < 0.5;
    let want = |o: bool| m.where_ == 2 || ((m.where_ == 0) == o);
    for &x in &xs {
        if want(outer(x, l, r)) {
            c.tick(m, x, t - d - n, x, t - d, false);
            c.tick(m, x, b + d, x, b + d + n, false);
        }
    }
    for &y in &ys {
        if want(outer(y, t, b)) {
            c.tick(m, l - d - n, y, l - d, y, false);
            c.tick(m, r + d, y, r + d + n, y, false);
        }
    }
    if !m.outside_only && m.where_ != 0 {
        let pieces = c.pieces.clone();
        corner_ticks(c, m, &pieces, d, n);
    }
}

fn trim(c: &mut Ctx, m: &MarkSpec) {
    if c.pieces.is_empty() {
        return;
    }
    let w = m.line_width_pt.max(0.05);
    let col = INK_CMYK[usize::from(m.ink.min(4))];
    let boxes: Vec<R> = if m.outside_only {
        let (l, t, r, b) = c.bounds();
        vec![R { x: l, y: t, w: r - l, h: b - t }]
    } else {
        c.pieces.clone()
    };
    for r in boxes {
        c.line(r.x, r.y, r.x + r.w, r.y, w, m.dashed, col);
        c.line(r.x + r.w, r.y, r.x + r.w, r.y + r.h, w, m.dashed, col);
        c.line(r.x + r.w, r.y + r.h, r.x, r.y + r.h, w, m.dashed, col);
        c.line(r.x, r.y + r.h, r.x, r.y, w, m.dashed, col);
    }
}

fn target(c: &mut Ctx, m: &MarkSpec) {
    let size = p(m.size_mm.max(2.0));
    let d = p(m.distance_mm.max(0.0));
    let (mut x0, mut y0, mut x1, mut y1, mut inset) = (0.0, 0.0, c.sw, c.sh, d);
    if m.from_block && !c.pieces.is_empty() {
        let (l, t, r, b) = c.bounds();
        (x0, y0, x1, y1) = (l, t, r, b);
        inset = -(d.max(p(c.tick_band_mm + 2.0) + size / 2.0));
    }
    let (cx, cy) = ((x0 + x1) / 2.0, (y0 + y1) / 2.0);
    let mut spots = vec![];
    if m.spots == 0 || m.spots == 2 {
        spots.extend([(cx, y0 + inset), (cx, y1 - inset), (x0 + inset, cy), (x1 - inset, cy)]);
    }
    if m.spots == 1 || m.spots == 2 {
        spots.extend([(x0 + inset, y0 + inset), (x1 - inset, y0 + inset), (x0 + inset, y1 - inset), (x1 - inset, y1 - inset)]);
    }
    let col = INK_CMYK[usize::from(m.ink.min(4))];
    for (x, y) in spots {
        let rect = R { x: x - size / 2.0, y: y - size / 2.0, w: size, h: size };
        if !c.on_sheet(rect) || !c.clear(rect, 0.3, true) {
            continue;
        }
        let (w, half) = (m.line_width_pt.max(0.1), size / 2.0);
        match m.style {
            1 => {
                c.ops.push(MarkOp::Circle { cx: x, cy: y, r: half * 0.78, w, fill: true, col });
                c.ops.push(MarkOp::Circle { cx: x, cy: y, r: half * 0.52, w, fill: true, col: [0.0; 4] });
                c.ops.push(MarkOp::Circle { cx: x, cy: y, r: half * 0.26, w, fill: true, col });
                c.line(x - half, y, x + half, y, w, false, col);
                c.line(x, y - half, x, y + half, w, false, col);
            }
            2 => {
                for i in (0..16).step_by(2) {
                    let a = f64::from(i) * std::f64::consts::TAU / 16.0;
                    let b = f64::from(i + 1) * std::f64::consts::TAU / 16.0;
                    let mid = (a + b) / 2.0;
                    let r = half * 0.9;
                    c.ops.push(MarkOp::Poly {
                        pts: vec![(x, y), (x + r * a.cos(), y + r * a.sin()), (x + r * mid.cos(), y + r * mid.sin()), (x + r * b.cos(), y + r * b.sin())],
                        col,
                    });
                }
                c.ops.push(MarkOp::Circle { cx: x, cy: y, r: half * 0.9, w, fill: false, col });
            }
            _ => {
                c.ops.push(MarkOp::Circle { cx: x, cy: y, r: half * 0.6, w, fill: false, col });
                c.line(x - half, y, x + half, y, w, false, col);
                c.line(x, y - half, x, y + half, w, false, col);
            }
        }
        c.taken.push(rect);
    }
}

fn angle(c: &mut Ctx, m: &MarkSpec) {
    let size = p(m.size_mm.max(2.0));
    let d = p(m.distance_mm.max(0.0));
    let n = m.spots.min(3);
    let mut right = n == 1 || n == 3;
    let mut bottom = n >= 2;
    if c.back && m.mirror_backs {
        if c.tumble {
            bottom = !bottom;
        } else {
            right = !right;
        }
    }
    let ax = if right { c.sw - d } else { d };
    let ay = if bottom { c.sh - d } else { d };
    let (sx, sy) = (if right { -1.0 } else { 1.0 }, if bottom { -1.0 } else { 1.0 });
    let rect = R { x: ax.min(ax + sx * size), y: ay.min(ay + sy * size), w: size, h: size };
    if !c.on_sheet(rect) || !c.clear(rect, 0.3, true) {
        return;
    }
    c.ops.push(MarkOp::Poly { pts: vec![(ax, ay), (ax + sx * size, ay), (ax, ay + sy * size)], col: INK_CMYK[usize::from(m.ink.min(4))] });
    c.taken.push(rect);
}

fn bar(c: &mut Ctx, m: &MarkSpec) {
    let mut sw: Vec<[f64; 4]> = vec![[1.0, 0.0, 0.0, 0.0], [0.0, 1.0, 0.0, 0.0], [0.0, 0.0, 1.0, 0.0], [0.0, 0.0, 0.0, 1.0]];
    if m.tints >= 1 {
        sw.extend([[0.5, 0.0, 0.0, 0.0], [0.0, 0.5, 0.0, 0.0], [0.0, 0.0, 0.5, 0.0], [0.0, 0.0, 0.0, 0.5]]);
    }
    if m.tints >= 2 {
        sw.extend([[1.0, 1.0, 0.0, 0.0], [1.0, 0.0, 1.0, 0.0], [0.0, 1.0, 1.0, 0.0], [1.0, 1.0, 1.0, 0.0]]);
    }
    let (pw, ph, d) = (p(m.patch_w_mm.max(1.0)), p(m.patch_h_mm.max(1.0)), p(m.distance_mm.max(0.0)));
    let edge = m.edge.min(3);
    let horizontal = edge <= 1;
    let span = if horizontal { c.sw } else { c.sh };
    let (mut lo, mut hi) = (p(12.0), span - p(12.0));
    let block = if m.from_block && !c.pieces.is_empty() { Some(c.bounds()) } else { None };
    if let Some((l, t, r, b)) = block {
        (lo, hi) = if horizontal { (l, r) } else { (t, b) };
    }
    if hi - lo < pw * 2.0 {
        return;
    }
    let mut count = if m.tiled { sw.len().max(((hi - lo) / pw).floor() as usize) } else { sw.len() };
    if count as f64 * pw > hi - lo {
        count = ((hi - lo) / pw).floor() as usize;
    }
    let total = count as f64 * pw;
    let mid_gap = if !m.tiled && m.along == 1 && !m.from_block && c.mid_target_mm > 0.0 { p((c.mid_target_mm + 6.0).max(16.0)) } else { 0.0 };
    let start = match m.along {
        0 => lo,
        2 => hi - total - mid_gap,
        _ => (lo + hi - total - mid_gap) / 2.0,
    };
    let try_edge = |c: &Ctx, e: u8| -> Option<Vec<R>> {
        let fixed = if let Some((l, t, r, b)) = block {
            let band = d.max(p(c.tick_band_mm + 2.0));
            match e {
                0 => b + band,
                1 => t - band - ph,
                2 => l - band - ph,
                _ => r + band,
            }
        } else {
            match e {
                0 => c.sh - d - ph,
                1 | 2 => d,
                _ => c.sw - d - ph,
            }
        };
        let mut pos = start;
        let mut boxes = vec![];
        for k in 0..count {
            if mid_gap > 0.0 && k == count / 2 {
                pos += mid_gap;
            }
            boxes.push(if e <= 1 { R { x: pos, y: fixed, w: pw, h: ph } } else { R { x: fixed, y: pos, w: ph, h: pw } });
            pos += pw;
        }
        boxes.iter().all(|&b| c.on_sheet(b) && c.clear(b, 0.3, true)).then_some(boxes)
    };
    let opposite = [1, 0, 3, 2][usize::from(edge)];
    let Some(boxes) = try_edge(c, edge).or_else(|| try_edge(c, opposite)) else { return };
    for (r, cmyk) in boxes.into_iter().zip(sw.iter().cycle()) {
        c.ops.push(MarkOp::Patch { x: r.x, y: r.y, w: r.w, h: r.h, cmyk: *cmyk });
        c.taken.push(r);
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
    pub page_count: usize,
    pub page_size_mm: (f64, f64),
    pub s: &'a Settings,
}

fn vars(c: &Ctx, job: &MarkJob) -> Vec<(&'static str, String)> {
    let s = job.s;
    let f = |v: f64| format!("{}", (v * 100.0).round() / 100.0);
    vec![
        ("filename", s.job_name.clone()),
        ("sheet", job.sheet_no.to_string()),
        ("sheets", job.sheets.to_string()),
        ("side", if job.back { "Back" } else { "Front" }.to_string()),
        ("date", s.job_date.clone()),
        ("time", s.job_time.clone()),
        ("pages", job.page_count.to_string()),
        ("pagesize", format!("{} × {} mm", f(job.page_size_mm.0), f(job.page_size_mm.1))),
        ("sheetsize", format!("{} × {} mm", f(c.sw / super::PT_PER_MM), f(c.sh / super::PT_PER_MM))),
        ("copies", s.copies.to_string()),
        ("rows", s.rows.to_string()),
        ("columns", s.columns.to_string()),
        ("layout", format!("{} × {}", s.rows, s.columns)),
    ]
}

/// Finds the place of a `w x h` box for an information mark (position, beside the
/// block or at the sheet edge, turn, nudge). Returns the anchor and the box's
/// top-left in the turned frame, or None when it would leave the sheet or cover art.
fn place(c: &mut Ctx, m: &MarkSpec, w: f64, h: f64) -> Option<(f64, f64, f64, f64)> {
    let pos = usize::from(m.pos.min(8));
    let (col_i, row_i) = (pos % 3, pos / 3);
    let (ax, ay, dx, dy);
    if m.from_block && !c.pieces.is_empty() {
        let (l, tt, r, b) = c.bounds();
        let band = p((c.tick_band_mm + 2.0).max(2.0));
        let mut x = [l, (l + r) / 2.0, r][col_i];
        let y = [tt - band, (tt + b) / 2.0, b + band][row_i];
        let mut ddx = [0.0, -w / 2.0, -w][col_i];
        let ddy = [-h, -h / 2.0, 0.0][row_i];
        if row_i == 1 && col_i != 1 {
            x = if col_i == 0 { l - band } else { r + band };
            ddx = if col_i == 0 { -w } else { 0.0 };
        }
        (ax, ay, dx, dy) = (x, y, ddx, ddy);
    } else {
        let edge = p(5.0);
        let x = [edge, c.sw / 2.0, c.sw - edge][col_i];
        let y = [edge, c.sh / 2.0, c.sh - edge][row_i];
        (ax, ay) = (x, y);
        dx = [0.0, -w / 2.0, -w][col_i];
        dy = [0.0, -h / 2.0, -h][row_i];
    }
    let (ax, ay) = (ax + p(m.off_x_mm), ay + p(m.off_y_mm));
    let turn = m.turn % 4;
    let corners = [(dx, dy), (dx + w, dy), (dx, dy + h), (dx + w, dy + h)].map(|(px, py)| match turn {
        1 => (-py, px),
        2 => (-px, -py),
        3 => (py, -px),
        _ => (px, py),
    });
    let minx = corners.iter().map(|q| q.0).fold(f64::MAX, f64::min) + ax;
    let miny = corners.iter().map(|q| q.1).fold(f64::MAX, f64::min) + ay;
    let maxx = corners.iter().map(|q| q.0).fold(f64::MIN, f64::max) + ax;
    let maxy = corners.iter().map(|q| q.1).fold(f64::MIN, f64::max) + ay;
    let rect = R { x: minx, y: miny, w: maxx - minx, h: maxy - miny };
    if !c.on_sheet(rect) || !c.clear(rect, 0.3, true) {
        return None;
    }
    c.taken.push(rect);
    Some((ax, ay, dx, dy))
}

fn text(c: &mut Ctx, m: &MarkSpec, job: &MarkJob) {
    let t = expand(&m.text, &vars(c, job));
    if t.trim().is_empty() {
        return;
    }
    let size = if m.font_pt <= 0.0 { 8.0 } else { m.font_pt.clamp(3.0, 200.0) };
    let (w, h) = (t.chars().count() as f64 * size * if m.bold { 0.55 } else { 0.5 }, size * 1.15);
    let Some((ax, ay, dx, dy)) = place(c, m, w, h) else { return };
    c.ops.push(MarkOp::Text { ax, ay, turn: m.turn % 4, dx, base: dy + h * 0.8, size, bold: m.bold, text: t, col: INK_CMYK[usize::from(m.ink.min(4))] });
}

/// The dark modules of a QR code (`n x n`) or the bars of a 1-D barcode.
enum Code {
    Qr(usize, Vec<bool>),
    Bars(Vec<u8>),
}

fn encode(kind: &str, value: &str) -> Result<Code, String> {
    if kind.eq_ignore_ascii_case("qr") || kind.is_empty() {
        let code = qrcode::QrCode::with_error_correction_level(value.as_bytes(), qrcode::EcLevel::M).map_err(|e| e.to_string())?;
        let n = code.width();
        Ok(Code::Qr(n, code.to_colors().into_iter().map(|c| c == qrcode::Color::Dark).collect()))
    } else {
        super::vdp::barcode_modules(kind, value).map(Code::Bars)
    }
}

/// QR code or barcode of the expanded text (job name, sheet number, …).
fn code(c: &mut Ctx, m: &MarkSpec, job: &MarkJob) {
    let value = expand(&m.text, &vars(c, job));
    if value.trim().is_empty() {
        return;
    }
    let Ok(code) = encode(m.code.trim(), value.trim()) else { return };
    let w = p(m.size_mm.max(3.0));
    let (h, rects) = match code {
        Code::Qr(n, dark) => {
            let quiet = 1.0; // one module of white all round, inside the box
            let cell = w / (n as f64 + 2.0 * quiet);
            let mut rects = vec![];
            for row in 0..n {
                let mut col = 0;
                while col < n {
                    if dark[row * n + col] {
                        let start = col;
                        while col < n && dark[row * n + col] {
                            col += 1;
                        }
                        rects.push(((start as f64 + quiet) * cell, (row as f64 + quiet) * cell, (col - start) as f64 * cell, cell));
                    } else {
                        col += 1;
                    }
                }
            }
            (w, rects)
        }
        Code::Bars(bars) => {
            let h = p(m.code_h_mm.max(3.0));
            let module = w / bars.len().max(1) as f64;
            let mut rects = vec![];
            let mut i = 0;
            while i < bars.len() {
                if bars[i] == 1 {
                    let start = i;
                    while i < bars.len() && bars[i] == 1 {
                        i += 1;
                    }
                    rects.push((start as f64 * module, 0.0, (i - start) as f64 * module, h));
                } else {
                    i += 1;
                }
            }
            (h, rects)
        }
    };
    let Some((ax, ay, dx, dy)) = place(c, m, w, h) else { return };
    let rects = rects.into_iter().map(|(x, y, rw, rh)| (x + dx, y + dy, rw, rh)).collect();
    c.ops.push(MarkOp::Rects { ax, ay, turn: m.turn % 4, rects, col: INK_CMYK[usize::from(m.ink.min(4))] });
}

/// A logo, stamp or PDF on every sheet, `size_mm` wide.
fn pic(c: &mut Ctx, m: &MarkSpec) {
    if m.file.trim().is_empty() {
        return;
    }
    let w = p(m.size_mm.max(2.0));
    let h = w * if m.aspect > 0.0 { m.aspect } else { 1.0 };
    let Some((ax, ay, dx, dy)) = place(c, m, w, h) else { return };
    c.ops.push(MarkOp::Image { ax, ay, turn: m.turn % 4, dx, dy, w, h, file: m.file.clone() });
}

/// Bands of empty space between the pieces: `(from, to)` along x when `across`
/// is false (vertical gaps between columns), along y when true.
fn gap_bands(c: &Ctx, across: bool) -> Vec<(f64, f64)> {
    let edges = distinct(c.pieces.iter().flat_map(|q| if across { [q.y, q.y + q.h] } else { [q.x, q.x + q.w] }));
    let mut out = vec![];
    for w in edges.windows(2) {
        let (a, b) = (w[0], w[1]);
        if b - a < p(0.5) {
            continue;
        }
        let mid = (a + b) / 2.0;
        let covered = c.pieces.iter().any(|q| if across { q.y < mid && mid < q.y + q.h } else { q.x < mid && mid < q.x + q.w });
        if !covered {
            out.push((a, b));
        }
    }
    out
}

/// A tick centred in each gap on every cut line that meets it.
fn gap_ticks(c: &mut Ctx, m: &MarkSpec, only_x: Option<&[f64]>, only_y: Option<&[f64]>, dotted: bool) {
    let (d, n) = (p(m.distance_mm.max(0.0)), p(m.length_mm.max(0.5)));
    // vertical gaps (between columns) get horizontal ticks on the cut lines y
    for (a, b) in gap_bands(c, false) {
        let len = n.min(b - a - 2.0 * d);
        if len < p(0.5) {
            continue;
        }
        let mid = (a + b) / 2.0;
        let ys: Vec<f64> = match only_y {
            Some(v) => v.to_vec(),
            None => distinct(c.pieces.iter().filter(|q| (q.x + q.w - a).abs() < 0.5 || (q.x - b).abs() < 0.5).flat_map(|q| [q.y, q.y + q.h])),
        };
        for y in ys {
            seg(c, m, mid - len / 2.0, y, mid + len / 2.0, y, dotted);
        }
    }
    for (a, b) in gap_bands(c, true) {
        let len = n.min(b - a - 2.0 * d);
        if len < p(0.5) {
            continue;
        }
        let mid = (a + b) / 2.0;
        let xs: Vec<f64> = match only_x {
            Some(v) => v.to_vec(),
            None => distinct(c.pieces.iter().filter(|q| (q.y + q.h - a).abs() < 0.5 || (q.y - b).abs() < 0.5).flat_map(|q| [q.x, q.x + q.w])),
        };
        for x in xs {
            seg(c, m, x, mid - len / 2.0, x, mid + len / 2.0, dotted);
        }
    }
}

/// One tick; dotted ones are drawn as short dashes so they read as perforation.
fn seg(c: &mut Ctx, m: &MarkSpec, x1: f64, y1: f64, x2: f64, y2: f64, dotted: bool) {
    if !dotted {
        c.tick(m, x1, y1, x2, y2, true);
        return;
    }
    let len = ((x2 - x1).powi(2) + (y2 - y1).powi(2)).sqrt();
    let (dash, gap) = (p(0.8), p(0.6));
    let steps = ((len + gap) / (dash + gap)).floor().max(1.0) as usize;
    let used = steps as f64 * dash + (steps - 1) as f64 * gap;
    let (ux, uy) = ((x2 - x1) / len.max(1e-9), (y2 - y1) / len.max(1e-9));
    let start = (len - used) / 2.0;
    for k in 0..steps {
        let s0 = start + k as f64 * (dash + gap);
        let s1 = s0 + dash;
        c.tick(m, x1 + ux * s0, y1 + uy * s0, x1 + ux * s1, y1 + uy * s1, true);
    }
}

fn gap_crop(c: &mut Ctx, m: &MarkSpec) {
    if !c.pieces.is_empty() {
        gap_ticks(c, m, None, None, false);
    }
}

fn parse_at(s: &str) -> Vec<f64> {
    s.split([',', ';', ' ']).filter_map(|t| t.trim().parse::<f64>().ok()).filter(|v| *v > 0.0).collect()
}

/// Perforation (dotted) or fold (dashed) lines: ticks outside the block on every
/// line, and in the gaps between pieces unless "outside the block only".
fn lines(c: &mut Ctx, m: &MarkSpec, fold: bool) {
    if c.pieces.is_empty() {
        return;
    }
    let at = parse_at(&m.at);
    let (mut xs, mut ys) = (vec![], vec![]);
    for q in &c.pieces {
        for a in &at {
            let v = p(*a);
            if m.dir == 1 && v < q.w {
                xs.push(q.x + v);
            } else if m.dir == 0 && v < q.h {
                ys.push(q.y + v);
            }
        }
    }
    if fold && at.is_empty() {
        // the spine of each spread: where two pieces touch with no gap
        for a in &c.pieces {
            for b in &c.pieces {
                let vertical_overlap = a.y < b.y + b.h - 0.5 && b.y < a.y + a.h - 0.5;
                let horizontal_overlap = a.x < b.x + b.w - 0.5 && b.x < a.x + a.w - 0.5;
                if vertical_overlap && (a.x + a.w - b.x).abs() < 0.5 {
                    xs.push(b.x);
                }
                if horizontal_overlap && (a.y + a.h - b.y).abs() < 0.5 {
                    ys.push(b.y);
                }
            }
        }
    }
    let (xs, ys) = (distinct(xs.into_iter()), distinct(ys.into_iter()));
    if xs.is_empty() && ys.is_empty() {
        return;
    }
    let (d, n) = (p(m.distance_mm.max(0.0)), p(m.length_mm.max(0.5)));
    let (l, t, r, b) = c.bounds();
    let mut mm = m.clone();
    mm.dashed = fold;
    let dotted = !fold;
    for &x in &xs {
        seg(c, &mm, x, t - d - n, x, t - d, dotted);
        seg(c, &mm, x, b + d, x, b + d + n, dotted);
    }
    for &y in &ys {
        seg(c, &mm, l - d - n, y, l - d, y, dotted);
        seg(c, &mm, r + d, y, r + d + n, y, dotted);
    }
    if !m.outside_only {
        gap_ticks(c, &mm, Some(&xs), Some(&ys), dotted);
    }
}

pub fn build(sw: f64, sh: f64, pages: &[PlacedPage], job: &MarkJob) -> Vec<MarkOp> {
    let s = job.s;
    if pages.is_empty() || (s.marks.is_empty() && !s.die_marks) {
        return vec![];
    }
    let prints = |m: &MarkSpec| m.on && !(m.print_on == 1 && job.back) && !(m.print_on == 2 && !job.back);
    let cutting = |m: &MarkSpec| matches!(m.kind.as_str(), "crop" | "gap" | "trim" | "fold" | "perf");
    let tick_band_mm = s
        .marks
        .iter()
        .filter(|m| prints(m) && matches!(m.kind.as_str(), "crop" | "perf" | "fold"))
        .map(|m| m.distance_mm.max(0.0) + m.length_mm)
        .fold(0.0, f64::max);
    let mid_target_mm = s
        .marks
        .iter()
        .filter(|m| prints(m) && m.kind == "target" && !m.from_block && m.spots != 1)
        .map(|m| m.size_mm)
        .fold(0.0, f64::max);
    let mut c = Ctx {
        sw,
        sh,
        pieces: pages.iter().map(|q| R { x: q.x, y: q.y, w: q.w, h: q.h }).collect(),
        taken: vec![],
        ops: vec![],
        back: job.back,
        tumble: s.tumble_back,
        tick_band_mm,
        mid_target_mm,
    };
    let ordered = s.marks.iter().filter(|m| cutting(m)).chain(s.marks.iter().filter(|m| !cutting(m)));
    for m in ordered.filter(|m| prints(m)) {
        match m.kind.as_str() {
            "crop" => crop(&mut c, m),
            "gap" => gap_crop(&mut c, m),
            "trim" => trim(&mut c, m),
            "perf" => lines(&mut c, m, false),
            "fold" => lines(&mut c, m, true),
            "target" => target(&mut c, m),
            "angle" => angle(&mut c, m),
            "bar" => bar(&mut c, m),
            "text" => text(&mut c, m, job),
            "code" => code(&mut c, m, job),
            "pic" => pic(&mut c, m),
            _ => {}
        }
    }
    if s.die_marks {
        let (r, inset) = (p(2.5), p(12.5));
        for (x, y) in [(inset, inset), (sw - inset, inset), (inset, sh - inset), (sw - inset, sh - inset)] {
            c.ops.push(MarkOp::Circle { cx: x, cy: y, r, w: 0.25, fill: true, col: INK_CMYK[1] });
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

    fn mark(kind: &str) -> MarkSpec {
        // the kind defaults the original's MarkKinds.New gives
        let mut m = MarkSpec { kind: kind.into(), ..MarkSpec::default() };
        match kind {
            "crop" => {
                m.where_ = 0;
                m.ink = 0;
            }
            "target" => {
                m.size_mm = 8.0;
                m.distance_mm = 6.0;
                m.line_width_pt = 0.4;
                m.ink = 0;
            }
            "bar" => {
                m.distance_mm = 2.0;
            }
            "text" => {
                m.text = "{filename} · Sheet {sheet} of {sheets} · {side} · {date}".into();
                m.pos = 6;
            }
            _ => {}
        }
        m
    }

    fn with(marks: Vec<MarkSpec>) -> Settings {
        Settings { marks, job_name: "card".into(), job_date: "2026-12-09".into(), ..Settings::default() }
    }

    fn run(s: &Settings, sw: f64, sh: f64, pages: &[PlacedPage]) -> Vec<MarkOp> {
        build(sw, sh, pages, &MarkJob { sheet_no: 1, sheets: 3, back: false, page_count: 1, page_size_mm: (90.0, 55.0), s })
    }

    #[test]
    fn crop_marks_sit_outside_the_block_corners() {
        let s = with(vec![mark("crop")]);
        let ops = run(&s, 600.0, 800.0, &[page(100.0, 100.0, 200.0, 300.0)]);
        assert_eq!(ops.len(), 8);
    }

    #[test]
    fn inner_crop_marks_appear_between_pages() {
        let mut m = mark("crop");
        m.where_ = 2;
        let s = with(vec![m]);
        let pages = [page(100.0, 100.0, 100.0, 100.0), page(220.0, 100.0, 100.0, 100.0)];
        let outer = run(&with(vec![mark("crop")]), 600.0, 800.0, &pages).len();
        assert!(run(&s, 600.0, 800.0, &pages).len() > outer);
    }

    #[test]
    fn marks_that_would_cover_the_art_are_skipped() {
        assert!(run(&with(vec![mark("crop")]), 200.0, 300.0, &[page(0.0, 0.0, 200.0, 300.0)]).is_empty());
    }

    #[test]
    fn fronts_only_marks_vanish_on_the_back() {
        let mut m = mark("crop");
        m.print_on = 1;
        let s = with(vec![m]);
        let ops = build(600.0, 800.0, &[page(100.0, 100.0, 200.0, 300.0)], &MarkJob { sheet_no: 1, sheets: 1, back: true, page_count: 1, page_size_mm: (1.0, 1.0), s: &s });
        assert!(ops.is_empty());
    }

    #[test]
    fn registration_targets_default_to_four_edge_middles() {
        let ops = run(&with(vec![mark("target")]), 600.0, 800.0, &[page(200.0, 300.0, 200.0, 200.0)]);
        assert_eq!(ops.iter().filter(|o| matches!(o, MarkOp::Circle { .. })).count(), 4);
    }

    #[test]
    fn corner_targets_use_the_corners() {
        let mut m = mark("target");
        m.spots = 1;
        let ops = run(&with(vec![m]), 600.0, 800.0, &[page(200.0, 300.0, 200.0, 200.0)]);
        assert_eq!(ops.iter().filter(|o| matches!(o, MarkOp::Circle { .. })).count(), 4);
    }

    #[test]
    fn colour_bar_has_eight_patches_with_a_gap_for_the_middle_target() {
        let ops = run(&with(vec![mark("target"), mark("bar")]), 700.0, 800.0, &[page(200.0, 300.0, 200.0, 200.0)]);
        let xs: Vec<f64> = ops.iter().filter_map(|o| if let MarkOp::Patch { x, .. } = o { Some(*x) } else { None }).collect();
        assert_eq!(xs.len(), 8);
        assert!((xs[4] - (xs[3] + p(6.0)) - p(16.0)).abs() < 1e-6);
    }

    #[test]
    fn more_tints_mean_more_patches() {
        let mut m = mark("bar");
        m.tints = 2;
        let ops = run(&with(vec![m]), 900.0, 800.0, &[page(300.0, 300.0, 200.0, 200.0)]);
        assert_eq!(ops.iter().filter(|o| matches!(o, MarkOp::Patch { .. })).count(), 12);
    }

    #[test]
    fn angle_mark_is_a_triangle_in_the_chosen_corner() {
        let mut m = mark("angle");
        m.size_mm = 12.0;
        m.distance_mm = 8.0;
        let ops = run(&with(vec![m]), 600.0, 800.0, &[page(200.0, 300.0, 200.0, 200.0)]);
        match &ops[0] {
            MarkOp::Poly { pts, .. } => assert_eq!(pts[0], (p(8.0), p(8.0))),
            o => panic!("{o:?}"),
        }
    }

    #[test]
    fn trim_line_boxes_the_block() {
        let ops = run(&with(vec![MarkSpec { kind: "trim".into(), ..MarkSpec::default() }]), 600.0, 800.0, &[page(100.0, 100.0, 200.0, 300.0)]);
        assert_eq!(ops.len(), 4);
    }

    #[test]
    fn slug_fills_in_the_job_variables() {
        let ops = run(&with(vec![mark("text")]), 600.0, 800.0, &[page(200.0, 300.0, 200.0, 200.0)]);
        match &ops[0] {
            MarkOp::Text { text, .. } => assert_eq!(text, "card · Sheet 1 of 3 · Front · 2026-12-09"),
            o => panic!("{o:?}"),
        }
    }

    #[test]
    fn die_cutter_dots_sit_in_the_four_corners() {
        let s = Settings { die_marks: true, ..Settings::default() };
        let ops = run(&s, 600.0, 800.0, &[page(200.0, 300.0, 200.0, 200.0)]);
        assert_eq!(ops.len(), 4);
        assert!(matches!(&ops[0], MarkOp::Circle { cx, cy, .. } if (*cx - p(12.5)).abs() < 1e-9 && (*cy - p(12.5)).abs() < 1e-9));
    }

    #[test]
    fn switched_off_marks_draw_nothing() {
        let mut m = mark("crop");
        m.on = false;
        assert!(run(&with(vec![m]), 600.0, 800.0, &[page(100.0, 100.0, 200.0, 300.0)]).is_empty());
    }

    #[test]
    fn gap_crop_marks_sit_in_the_gaps_only() {
        let mut m = MarkSpec { kind: "gap".into(), length_mm: 3.0, distance_mm: 0.5, ..MarkSpec::default() };
        m.ink = 1;
        // two pieces side by side with a 10 mm gap
        let g = p(10.0);
        let pages = [page(100.0, 100.0, 100.0, 100.0), page(200.0 + g, 100.0, 100.0, 100.0)];
        let ops = run(&with(vec![m]), 800.0, 800.0, &pages);
        assert_eq!(ops.len(), 2, "{ops:?}"); // top and bottom cut lines, in the gap
        for o in &ops {
            let MarkOp::Line { x1, x2, y1, y2, .. } = o else { panic!() };
            assert!(*x1 > 200.0 && *x2 < 200.0 + g);
            assert!((y1 - y2).abs() < 1e-9);
        }
    }

    #[test]
    fn no_gap_no_gap_marks() {
        let m = MarkSpec { kind: "gap".into(), ..MarkSpec::default() };
        let pages = [page(100.0, 100.0, 100.0, 100.0), page(200.0, 100.0, 100.0, 100.0)];
        assert!(run(&with(vec![m]), 800.0, 800.0, &pages).is_empty());
    }

    #[test]
    fn fold_marks_find_the_spine_of_a_spread() {
        let m = MarkSpec { kind: "fold".into(), length_mm: 4.0, distance_mm: 2.0, ..MarkSpec::default() };
        let pages = [page(100.0, 100.0, 150.0, 200.0), page(250.0, 100.0, 150.0, 200.0)];
        let ops = run(&with(vec![m]), 800.0, 800.0, &pages);
        assert_eq!(ops.len(), 2);
        assert!(ops.iter().all(|o| matches!(o, MarkOp::Line { x1, dashed: true, .. } if (*x1 - 250.0).abs() < 1e-9)));
    }

    #[test]
    fn perforation_is_dotted_at_the_given_distance() {
        let m = MarkSpec { kind: "perf".into(), at: "20".into(), dir: 0, length_mm: 4.0, ..MarkSpec::default() };
        let ops = run(&with(vec![m]), 800.0, 800.0, &[page(100.0, 100.0, 200.0, 200.0)]);
        assert!(ops.len() > 2, "short dashes on both sides");
        assert!(ops.iter().all(|o| matches!(o, MarkOp::Line { y1, .. } if (*y1 - (100.0 + p(20.0))).abs() < 0.01)));
    }

    #[test]
    fn qr_code_mark_draws_modules() {
        let m = MarkSpec { kind: "code".into(), code: "qr".into(), text: "{filename} {sheet}/{sheets}".into(), size_mm: 15.0, pos: 6, ..MarkSpec::default() };
        let ops = run(&with(vec![m]), 600.0, 800.0, &[page(200.0, 300.0, 200.0, 200.0)]);
        match &ops[0] {
            MarkOp::Rects { rects, .. } => assert!(rects.len() > 20),
            o => panic!("{o:?}"),
        }
    }

    #[test]
    fn barcode_mark_draws_bars() {
        let m = MarkSpec { kind: "code".into(), code: "code128".into(), text: "JOB-{sheet}".into(), size_mm: 40.0, code_h_mm: 8.0, pos: 7, ..MarkSpec::default() };
        let ops = run(&with(vec![m]), 600.0, 800.0, &[page(200.0, 300.0, 200.0, 200.0)]);
        match &ops[0] {
            MarkOp::Rects { rects, .. } => assert!(rects.iter().all(|r| (r.3 - p(8.0)).abs() < 1e-9)),
            o => panic!("{o:?}"),
        }
    }

    #[test]
    fn picture_mark_keeps_its_shape() {
        let m = MarkSpec { kind: "pic".into(), file: "logo.png".into(), size_mm: 20.0, aspect: 0.5, pos: 2, ..MarkSpec::default() };
        let ops = run(&with(vec![m]), 600.0, 800.0, &[page(200.0, 300.0, 200.0, 200.0)]);
        match &ops[0] {
            MarkOp::Image { w, h, .. } => assert!((h / w - 0.5).abs() < 1e-9),
            o => panic!("{o:?}"),
        }
    }
}
