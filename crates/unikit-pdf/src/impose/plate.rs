//! Plate: offset imposition for CTP. Several jobs on the press sheet, front and
//! back (sheetwise, work & turn, work & tumble), gripper edge, press marks.
//! Port of `PlateLayout`, `PlateRender`, `PlatePress`.

use std::collections::BTreeMap;
use std::path::Path;

use lopdf::content::{Content, Operation};
use lopdf::{Dictionary, Object, Stream};
use serde::{Deserialize, Serialize};

use super::gang::{self, GangInput};
use super::marks::MarkOp;
use super::render::{self, RenderError, Source, mark_operations, mul, real, translate};
use super::{mm_to_pt, pt_to_mm};

/// A press: biggest sheet (mm) and its gripper margin (mm).
pub const PRESSES: [(&str, f64, f64, f64); 12] = [
    ("Heidelberg GTO 52", 360.0, 520.0, 10.0),
    ("Heidelberg SM 52 / Printmaster 52", 370.0, 520.0, 10.0),
    ("Heidelberg SORM / MO", 480.0, 650.0, 10.0),
    ("Heidelberg SM 74 / CD 74", 530.0, 740.0, 10.0),
    ("Heidelberg SM 102 / CD 102", 720.0, 1020.0, 11.0),
    ("Komori Lithrone 26", 480.0, 660.0, 10.0),
    ("Komori Lithrone 28 / 29", 520.0, 740.0, 10.0),
    ("Komori Lithrone 40", 720.0, 1030.0, 11.0),
    ("Ryobi 520 / 524", 360.0, 520.0, 9.0),
    ("Adast Dominant 715 / 725", 485.0, 660.0, 10.0),
    ("Mitsubishi Diamond 1000 / 3000", 720.0, 1020.0, 11.0),
    ("Custom press", 0.0, 0.0, 10.0),
];

/// Paper sizes offered besides "the press's biggest sheet" and "custom".
pub const PAPERS: [(&str, f64, f64); 9] = [
    ("18 × 23 in", 457.2, 584.2),
    ("18 × 25 in", 457.2, 635.0),
    ("19 × 25 in", 482.6, 635.0),
    ("19 × 26 in", 482.6, 660.4),
    ("20 × 30 in", 508.0, 762.0),
    ("23 × 36 in", 584.2, 914.4),
    ("25 × 36 in", 635.0, 914.4),
    ("A3", 297.0, 420.0),
    ("A2", 420.0, 594.0),
];

#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub enum Scheme {
    Single,
    Sheetwise,
    WorkAndTurn,
    WorkAndTumble,
}

impl Scheme {
    pub fn from_u8(v: u8) -> Self {
        match v {
            0 => Scheme::Single,
            2 => Scheme::WorkAndTurn,
            3 => Scheme::WorkAndTumble,
            _ => Scheme::Sheetwise,
        }
    }
}

/// One job on the plate.
#[derive(Debug, Clone, Deserialize)]
#[serde(rename_all = "camelCase", default)]
pub struct DesignIn {
    pub front: String,
    pub back: Option<String>,
    pub trim_w_mm: f64,
    pub trim_h_mm: f64,
    pub bleed_mm: f64,
    pub file_has_bleed: bool,
    pub mirror_edges: bool,
    pub qty: i32,
    /// 0 turn if it fits more, 1 upright, 2 turned 90°.
    pub turn: u8,
}

impl Default for DesignIn {
    fn default() -> Self {
        Self { front: String::new(), back: None, trim_w_mm: 0.0, trim_h_mm: 0.0, bleed_mm: 0.0, file_has_bleed: false, mirror_edges: false, qty: 1, turn: 0 }
    }
}

impl DesignIn {
    fn piece_w_mm(&self) -> f64 {
        self.trim_w_mm + 2.0 * self.bleed_mm
    }
    fn piece_h_mm(&self) -> f64 {
        self.trim_h_mm + 2.0 * self.bleed_mm
    }
}

#[derive(Debug, Clone, Deserialize)]
#[serde(rename_all = "camelCase", default)]
pub struct MarksIn {
    pub registration: bool,
    pub colour_bar: bool,
    pub centre: bool,
    pub cut_ticks: bool,
    pub slug: bool,
    pub side_lay: bool,
}

impl Default for MarksIn {
    fn default() -> Self {
        Self { registration: true, colour_bar: true, centre: true, cut_ticks: true, slug: true, side_lay: true }
    }
}

#[derive(Debug, Clone, Deserialize)]
#[serde(rename_all = "camelCase", default)]
pub struct Job {
    pub designs: Vec<DesignIn>,
    pub sheet_w_mm: f64,
    pub sheet_h_mm: f64,
    pub gripper_mm: f64,
    pub margin_mm: f64,
    pub gap_mm: f64,
    /// 0 single, 1 sheetwise, 2 work & turn, 3 work & tumble.
    pub scheme: u8,
    pub auto_fill: bool,
    pub allow_rotate: bool,
    pub back_rotated: bool,
    pub marks: MarksIn,
    pub job_name: String,
    pub press_name: String,
    /// Preview the back plate (sheetwise only).
    pub show_back: bool,
}

impl Default for Job {
    fn default() -> Self {
        Self {
            designs: vec![],
            sheet_w_mm: 740.0,
            sheet_h_mm: 530.0,
            gripper_mm: 10.0,
            margin_mm: 3.0,
            gap_mm: 3.0,
            scheme: 1,
            auto_fill: false,
            allow_rotate: true,
            back_rotated: false,
            marks: MarksIn::default(),
            job_name: String::new(),
            press_name: String::new(),
            show_back: false,
        }
    }
}

#[derive(Debug, Clone, Copy, PartialEq, Serialize)]
#[serde(rename_all = "camelCase")]
pub struct Piece {
    pub design: usize,
    pub is_back: bool,
    pub x: f64,
    pub y: f64,
    pub w: f64,
    pub h: f64,
    pub rotation: i32,
}

#[derive(Debug, Clone, Serialize)]
#[serde(rename_all = "camelCase")]
pub struct PlateResult {
    pub sheet_w: f64,
    pub sheet_h: f64,
    pub gripper: f64,
    pub scheme: u8,
    pub back_rotated: bool,
    pub run_length: i32,
    pub front: Vec<Piece>,
    pub back_plate: Vec<Piece>,
    pub placed: BTreeMap<usize, i32>,
    pub overflow: BTreeMap<usize, i32>,
}

impl PlateResult {
    pub fn scheme(&self) -> Scheme {
        Scheme::from_u8(self.scheme)
    }
    pub fn one_plate(&self) -> bool {
        self.scheme() != Scheme::Sheetwise
    }
    /// Pieces counted once (backs sharing the plate are not extra pieces).
    pub fn pieces(&self) -> usize {
        self.front.iter().filter(|p| !p.is_back).count()
    }
    pub fn waste_fraction(&self) -> f64 {
        let used: f64 = self.front.iter().chain(&self.back_plate).map(|p| p.w * p.h).sum();
        let all = self.sheet_w * self.sheet_h * if self.one_plate() { 1.0 } else { 2.0 };
        if all <= 0.0 { 0.0 } else { (1.0 - used / all).max(0.0) }
    }
}

/// Where the pieces go (`PlateLayout.Compute`). Gripper at the bottom.
pub fn compute(job: &Job) -> PlateResult {
    let scheme = Scheme::from_u8(job.scheme);
    let mut r = PlateResult {
        sheet_w: mm_to_pt(job.sheet_w_mm),
        sheet_h: mm_to_pt(job.sheet_h_mm),
        gripper: mm_to_pt(job.gripper_mm),
        scheme: job.scheme.min(3),
        back_rotated: job.back_rotated,
        run_length: 1,
        front: vec![],
        back_plate: vec![],
        placed: BTreeMap::new(),
        overflow: BTreeMap::new(),
    };
    let margin = mm_to_pt(job.margin_mm);
    let gap = mm_to_pt(job.gap_mm);
    let (ax, mut ay) = (margin, margin);
    let aw0 = r.sheet_w - 2.0 * margin;
    let ah0 = r.sheet_h - margin - margin.max(r.gripper);
    let (mut aw, mut ah) = (aw0, ah0);
    if scheme == Scheme::WorkAndTurn {
        aw = (aw0 - gap) / 2.0;
    }
    if scheme == Scheme::WorkAndTumble {
        ay = r.sheet_h / 2.0 + gap / 2.0;
        ah = r.sheet_h - margin.max(r.gripper) - ay;
    }
    let items: Vec<GangInput> = job
        .designs
        .iter()
        .enumerate()
        .map(|(i, d)| {
            let (mut w, mut h) = (mm_to_pt(d.piece_w_mm()), mm_to_pt(d.piece_h_mm()));
            if d.turn == 2 {
                std::mem::swap(&mut w, &mut h);
            }
            GangInput { id: i, w, h, qty: d.qty.max(0), can_rotate: d.turn == 0 && job.allow_rotate }
        })
        .collect();
    let res = if job.auto_fill {
        gang::optimize_one_sheet(&items, aw, ah, gap, 0.0, job.allow_rotate, 0.0)
    } else {
        gang::pack_one_sheet(&items, aw, ah, gap, 0.0, job.allow_rotate, 0.0)
    };
    r.run_length = res.run_length;
    r.placed = res.placed.clone();
    r.overflow = res.overflow.clone();
    for pl in &res.placements {
        let rot = ((if job.designs[pl.id].turn == 2 { 90 } else { 0 }) + pl.rotation) % 360;
        let item = Piece { design: pl.id, is_back: false, x: ax + pl.x, y: ay + pl.y, w: pl.w, h: pl.h, rotation: rot };
        r.front.push(item);
        if scheme == Scheme::Single {
            continue;
        }
        let sideways = rot == 90 || rot == 270;
        let brot = if job.back_rotated != sideways { (rot + 180) % 360 } else { rot };
        match scheme {
            Scheme::Sheetwise => r.back_plate.push(Piece { is_back: true, x: r.sheet_w - item.x - item.w, rotation: brot, ..item }),
            Scheme::WorkAndTurn => r.front.push(Piece { is_back: true, x: r.sheet_w - item.x - item.w, rotation: brot, ..item }),
            Scheme::WorkAndTumble => r.front.push(Piece { is_back: true, y: r.sheet_h - item.y - item.h, rotation: brot, ..item }),
            Scheme::Single => {}
        }
    }
    r
}

// ───────────────────────── marks ─────────────────────────

const BLACK: [f64; 4] = [0.0, 0.0, 0.0, 1.0];
const REG: [f64; 4] = [1.0, 1.0, 1.0, 1.0];

#[derive(Clone, Copy)]
struct R {
    x: f64,
    y: f64,
    w: f64,
    h: f64,
}

fn hits(a: R, b: R) -> bool {
    a.x < b.x + b.w && a.x + a.w > b.x && a.y < b.y + b.h && a.y + a.h > b.y
}

fn today() -> String {
    let secs = std::time::SystemTime::now().duration_since(std::time::UNIX_EPOCH).map(|d| d.as_secs()).unwrap_or(0) as i64;
    let z = secs / 86_400 + 719_468;
    let era = z.div_euclid(146_097);
    let doe = z.rem_euclid(146_097);
    let yoe = (doe - doe / 1460 + doe / 36_524 - doe / 146_096) / 365;
    let doy = doe - (365 * yoe + yoe / 4 - yoe / 100);
    let mp = (5 * doy + 2) / 153;
    let d = doy - (153 * mp + 2) / 5 + 1;
    let m = if mp < 10 { mp + 3 } else { mp - 9 };
    let y = yoe + era * 400 + i64::from(m <= 2);
    let names = ["Jan", "Feb", "Mar", "Apr", "May", "Jun", "Jul", "Aug", "Sep", "Oct", "Nov", "Dec"];
    format!("{d} {} {y}", names[(m - 1) as usize])
}

fn line(x1: f64, y1: f64, x2: f64, y2: f64, w: f64, col: [f64; 4]) -> MarkOp {
    MarkOp::Line { x1, y1, x2, y2, w, dashed: false, col }
}

fn rect_poly(x: f64, y: f64, w: f64, h: f64, col: [f64; 4]) -> MarkOp {
    MarkOp::Poly { pts: vec![(x, y), (x + w, y), (x + w, y + h), (x, y + h)], col }
}

/// The printers' marks of one plate (sheet points, y down, moved by `(ox, oy)`).
fn plate_marks(job: &Job, r: &PlateResult, pieces: &[Piece], back_plate: bool, ox: f64, oy: f64) -> Vec<MarkOp> {
    let (w, h, grip) = (r.sheet_w, r.sheet_h, r.gripper);
    let area_h = h - grip;
    let m = &job.marks;
    let rects: Vec<R> = pieces.iter().map(|p| R { x: p.x, y: p.y, w: p.w, h: p.h }).collect();
    let free = |b: R| rects.iter().all(|&p| !hits(b, p));
    let mut ops = Vec::new();

    if m.cut_ticks {
        let (off, len) = (mm_to_pt(1.5), mm_to_pt(4.0));
        let covered = |px: f64, py: f64| rects.iter().any(|q| px > q.x + 0.2 && px < q.x + q.w - 0.2 && py > q.y + 0.2 && py < q.y + q.h - 0.2);
        let mut hl = |x1: f64, x2: f64, y: f64| {
            if !covered((x1 + x2) / 2.0, y) {
                ops.push(line(ox + x1, oy + y, ox + x2, oy + y, 0.5, BLACK));
            }
        };
        let mut vls: Vec<(f64, f64, f64)> = vec![];
        for p in pieces {
            let bl = job.designs.get(p.design).map_or(0.0, |d| mm_to_pt(d.bleed_mm));
            let (l, rr, t, b) = (p.x + bl, p.x + p.w - bl, p.y + bl, p.y + p.h - bl);
            let o = off + bl;
            hl(l - o - len, l - o, t);
            hl(rr + o, rr + o + len, t);
            hl(l - o - len, l - o, b);
            hl(rr + o, rr + o + len, b);
            vls.extend([(l, t - o - len, t - o), (rr, t - o - len, t - o), (l, b + o, b + o + len), (rr, b + o, b + o + len)]);
        }
        for (x, y1, y2) in vls {
            if !covered(x, (y1 + y2) / 2.0) {
                ops.push(line(ox + x, oy + y1, ox + x, oy + y2, 0.5, BLACK));
            }
        }
    }

    if m.registration {
        let inset = mm_to_pt(5.0);
        let reach = mm_to_pt(4.5);
        let spots = [(w / 2.0, inset, true), (inset, area_h / 2.0, false), (w - inset, area_h / 2.0, false), (w / 2.0, area_h - inset, true)];
        for (cx, cy, along_x) in spots {
            for k in 0..=60 {
                let d = if k == 0 { 0.0 } else { f64::from((k + 1) / 2) * mm_to_pt(1.0) * if k % 2 == 1 { 1.0 } else { -1.0 } };
                let (x, y) = if along_x { (cx + d, cy) } else { (cx, cy + d) };
                if x - reach < 0.0 || x + reach > w || y - reach < 0.0 || y + reach > area_h {
                    continue;
                }
                if free(R { x: x - reach, y: y - reach, w: 2.0 * reach, h: 2.0 * reach }) {
                    let (gx, gy) = (ox + x, oy + y);
                    let arm = mm_to_pt(4.0);
                    ops.push(MarkOp::Circle { cx: gx, cy: gy, r: mm_to_pt(2.0), w: 0.4, fill: false, col: REG });
                    ops.push(MarkOp::Circle { cx: gx, cy: gy, r: mm_to_pt(0.7), w: 0.4, fill: true, col: REG });
                    ops.push(line(gx - arm, gy, gx + arm, gy, 0.4, REG));
                    ops.push(line(gx, gy - arm, gx, gy + arm, 0.4, REG));
                    break;
                }
            }
        }
    }

    if m.colour_bar {
        let (pw, ph) = (mm_to_pt(5.0), mm_to_pt(4.0));
        let patches: [[f64; 4]; 8] = [
            [1.0, 0.0, 0.0, 0.0],
            [0.0, 1.0, 0.0, 0.0],
            [0.0, 0.0, 1.0, 0.0],
            [0.0, 0.0, 0.0, 1.0],
            [0.5, 0.0, 0.0, 0.0],
            [0.0, 0.5, 0.0, 0.0],
            [0.0, 0.0, 0.5, 0.0],
            [0.0, 0.0, 0.0, 0.5],
        ];
        let x0 = mm_to_pt(8.0) + if m.registration { 16.0 } else { 0.0 };
        let total = pw * patches.len() as f64;
        let mut spots: Vec<f64> = vec![];
        let mut y = mm_to_pt(2.0);
        while y + ph <= area_h - mm_to_pt(1.0) {
            spots.push(y);
            y += mm_to_pt(1.0);
        }
        let from_bottom: Vec<f64> = spots.iter().rev().copied().collect();
        'found: for ys in [spots, from_bottom] {
            for y in ys {
                let mut x = x0;
                while x + total <= w - mm_to_pt(6.0) {
                    if free(R { x: x - 1.0, y: y - 1.0, w: total + 2.0, h: ph + 2.0 }) {
                        for (i, c) in patches.iter().enumerate() {
                            ops.push(MarkOp::Patch { x: ox + x + i as f64 * pw, y: oy + y, w: pw, h: ph, cmyk: *c });
                        }
                        break 'found;
                    }
                    x += mm_to_pt(5.0);
                }
            }
        }
    }

    if m.centre {
        let (len, off) = (mm_to_pt(5.0), mm_to_pt(1.5));
        ops.push(line(ox + w / 2.0, oy + off, ox + w / 2.0, oy + off + len, 0.5, BLACK));
        ops.push(line(ox + off, oy + area_h / 2.0, ox + off + len, oy + area_h / 2.0, 0.5, BLACK));
        ops.push(line(ox + w - off - len, oy + area_h / 2.0, ox + w - off, oy + area_h / 2.0, 0.5, BLACK));
    }

    if m.side_lay {
        let s = mm_to_pt(3.0);
        let (x, y) = (ox + mm_to_pt(4.0), oy + h - grip / 2.0);
        ops.push(MarkOp::Poly { pts: vec![(x, y - s), (x, y + s), (x + s * 1.3, y)], col: BLACK });
    }

    if m.slug {
        let side = match r.scheme() {
            Scheme::Single => "single-sided".to_string(),
            Scheme::Sheetwise => if back_plate { "BACK plate (sheetwise)" } else { "FRONT plate (sheetwise)" }.to_string(),
            Scheme::WorkAndTurn => "work & turn (side lot-pit) · one plate, both sides".to_string(),
            Scheme::WorkAndTumble => "work & tumble (gripper lot-pit) · one plate, both sides".to_string(),
        };
        let name = if job.job_name.trim().is_empty() { "Vprint plate" } else { job.job_name.trim() };
        let parts = [name.to_string(), side, format!("sheet {:.0} × {:.0} mm", pt_to_mm(w), pt_to_mm(h)), job.press_name.clone(), today()];
        let text = parts.iter().filter(|s| !s.is_empty()).cloned().collect::<Vec<_>>().join("   ·   ");
        ops.push(MarkOp::Text { ax: ox + mm_to_pt(12.0), ay: oy + h - grip, turn: 0, dx: 0.0, base: grip / 2.0 + 2.3, size: 6.5, bold: false, text, col: BLACK });
    }
    ops
}

// ───────────────────────── drawing ─────────────────────────

/// Art frame (y down, origin at the unturned piece's top-left) → sheet, turned `rot` clockwise about the piece centre.
fn frame_matrix(px: f64, py: f64, pw: f64, ph: f64, rot: i32, canvas_h: f64) -> [f64; 6] {
    let (aw, ah) = if rot % 180 != 0 { (ph, pw) } else { (pw, ph) };
    let (s, c) = f64::from(rot).to_radians().sin_cos();
    let turn = [c, s, -s, c, 0.0, 0.0];
    let a = mul(mul(translate(-aw / 2.0, -ah / 2.0), turn), translate(px + pw / 2.0, py + ph / 2.0));
    mul(a, [1.0, 0.0, 0.0, -1.0, 0.0, canvas_h])
}

/// A form (`fw`×`fh`, y up) laid into the art-frame box, optionally mirrored in it.
fn form_matrix(form: (f64, f64), bx: f64, by: f64, bw: f64, bh: f64, flip_x: bool, flip_y: bool) -> [f64; 6] {
    let (sx, tx) = if flip_x { (-bw / form.0, bx + bw) } else { (bw / form.0, bx) };
    let (sy, ty) = if flip_y { (bh / form.1, by) } else { (-bh / form.1, by + bh) };
    [sx, 0.0, 0.0, sy, tx, ty]
}

fn cm(m: [f64; 6]) -> Operation {
    Operation::new("cm", m.iter().map(|&v| real(v)).collect())
}

fn q() -> Operation {
    Operation::new("q", vec![])
}

fn big_q() -> Operation {
    Operation::new("Q", vec![])
}

#[allow(clippy::too_many_arguments)]
fn art_ops(ops: &mut Vec<Operation>, name: &[u8], form: (f64, f64), p: &Piece, d: &DesignIn, ox: f64, oy: f64, canvas_h: f64) {
    let (pw, ph) = (p.w, p.h);
    let (aw, ah) = if p.rotation % 180 != 0 { (ph, pw) } else { (pw, ph) };
    let m = frame_matrix(ox + p.x, oy + p.y, pw, ph, p.rotation, canvas_h);
    let bl = mm_to_pt(d.bleed_mm);
    let draw = |ops: &mut Vec<Operation>, bx: f64, by: f64, bw: f64, bh: f64, fx: bool, fy: bool, clip: Option<(f64, f64, f64, f64)>| {
        ops.push(q());
        ops.push(cm(m));
        if let Some((x, y, w, h)) = clip {
            ops.push(Operation::new("re", vec![real(x), real(y), real(w), real(h)]));
            ops.push(Operation::new("W", vec![]));
            ops.push(Operation::new("n", vec![]));
        }
        ops.push(cm(form_matrix(form, bx, by, bw, bh, fx, fy)));
        ops.push(Operation::new("Do", vec![Object::Name(name.to_vec())]));
        ops.push(big_q());
    };
    if d.file_has_bleed || bl <= 0.01 {
        draw(ops, 0.0, 0.0, aw, ah, false, false, None);
        return;
    }
    let (iw, ih) = (aw - 2.0 * bl, ah - 2.0 * bl);
    if iw <= 0.0 || ih <= 0.0 {
        return;
    }
    if d.mirror_edges {
        // (clip x, clip y, clip w, clip h), box x, box y, flip x, flip y
        let strips = [
            ((0.0, bl, bl, ih), (bl - iw, bl), true, false),
            ((bl + iw, bl, bl, ih), (bl + iw, bl), true, false),
            ((bl, 0.0, iw, bl), (bl, bl - ih), false, true),
            ((bl, bl + ih, iw, bl), (bl, bl + ih), false, true),
            ((0.0, 0.0, bl, bl), (bl - iw, bl - ih), true, true),
            ((bl + iw, 0.0, bl, bl), (bl + iw, bl - ih), true, true),
            ((0.0, bl + ih, bl, bl), (bl - iw, bl + ih), true, true),
            ((bl + iw, bl + ih, bl, bl), (bl + iw, bl + ih), true, true),
        ];
        for (clip, (bx, by), fx, fy) in strips {
            draw(ops, bx, by, iw, ih, fx, fy, Some(clip));
        }
    }
    draw(ops, bl, bl, iw, ih, false, false, None);
}

#[derive(Debug, Clone, Copy, PartialEq)]
pub struct Built {
    pub pages: usize,
    pub canvas_w: f64,
    pub canvas_h: f64,
}

fn font_resources() -> Dictionary {
    let mut font = Dictionary::new();
    font.set("Type", Object::Name(b"Font".to_vec()));
    font.set("Subtype", Object::Name(b"Type1".to_vec()));
    font.set("BaseFont", Object::Name(b"Helvetica".to_vec()));
    font.set("Encoding", Object::Name(b"WinAnsiEncoding".to_vec()));
    let mut bold = font.clone();
    bold.set("BaseFont", Object::Name(b"Helvetica-Bold".to_vec()));
    let mut fonts = Dictionary::new();
    fonts.set("MF", Object::Dictionary(font));
    fonts.set("MB", Object::Dictionary(bold));
    fonts
}

/// Writes the plate(s). `preview` makes one on-screen page (shadow, gripper
/// band, trim outlines); otherwise the real plates, one per side of plate.
pub fn build(job: &Job, r: &PlateResult, out: &Path, preview: bool) -> Result<Built, RenderError> {
    // one working PDF: for every job its front, then its back (if any)
    let mut paths = Vec::new();
    let mut idx: Vec<(usize, Option<usize>)> = Vec::new();
    for d in &job.designs {
        let f = paths.len();
        paths.push(std::path::PathBuf::from(&d.front));
        let b = d.back.as_ref().filter(|s| !s.is_empty()).map(|s| {
            paths.push(std::path::PathBuf::from(s));
            paths.len() - 1
        });
        idx.push((f, b));
    }
    if paths.is_empty() {
        return Err(RenderError::Message("Add the jobs for this plate".into()));
    }
    let tmp = std::env::temp_dir().join(format!("vprint-plate-{}.pdf", std::process::id()));
    gang::merge_first_pages(&paths, &tmp)?;
    let source = Source::load(&tmp);
    let _ = std::fs::remove_file(&tmp);
    let source = source?;

    let mut doc = source.doc.clone();
    let forms: Vec<_> = source.page_ids.iter().map(|&id| render::page_to_form(&mut doc, id)).collect::<Result<_, _>>()?;
    let root = doc
        .catalog()
        .ok()
        .and_then(|c| c.get(b"Pages").ok().cloned())
        .and_then(|o| o.as_reference().ok())
        .ok_or(RenderError::NoPages)?;

    let pad = if preview { mm_to_pt(10.0) } else { 0.0 };
    let (cw, ch) = (r.sheet_w + 2.0 * pad, r.sheet_h + 2.0 * pad);
    let sides: Vec<bool> = if preview { vec![job.show_back && !r.one_plate()] } else if r.one_plate() { vec![false] } else { vec![false, true] };

    let mut kids = Vec::new();
    for back_plate in sides {
        let pieces = if back_plate { &r.back_plate } else { &r.front };
        let mut ops = Vec::new();
        let mut xobjects = Dictionary::new();
        let mut under: Vec<MarkOp> = Vec::new();
        if preview {
            under.push(rect_poly(0.0, 0.0, cw, ch, [0.0, 0.0, 0.0, 0.08]));
            under.push(rect_poly(pad + 3.0, pad + 3.0, r.sheet_w, r.sheet_h, [0.0, 0.0, 0.0, 0.2]));
            under.push(rect_poly(pad, pad, r.sheet_w, r.sheet_h, [0.0, 0.0, 0.0, 0.0]));
        }
        ops.extend(mark_operations(&under, cw, ch, (0.0, 0.0, 0.0), &Default::default()));
        let mut over: Vec<MarkOp> = Vec::new();
        for (i, p) in pieces.iter().enumerate() {
            let Some(d) = job.designs.get(p.design) else { continue };
            let page = if p.is_back { idx[p.design].1 } else { Some(idx[p.design].0) };
            match page {
                Some(pg) => {
                    let name = format!("P{i}").into_bytes();
                    xobjects.set(name.clone(), Object::Reference(forms[pg]));
                    art_ops(&mut ops, &name, source.sizes[pg], p, d, pad, pad, ch);
                }
                None if preview => {
                    over.push(rect_poly(pad + p.x, pad + p.y, p.w, p.h, [0.0, 0.0, 0.0, 0.05]));
                    over.push(MarkOp::Text { ax: pad + p.x, ay: pad + p.y, turn: 0, dx: 3.0, base: p.h / 2.0 + 2.0, size: 7.0, bold: false, text: "back: blank".into(), col: [0.0, 0.0, 0.0, 0.5] });
                }
                None => {}
            }
            if preview {
                let bl = mm_to_pt(d.bleed_mm);
                let (x, y, w, h) = (pad + p.x + bl, pad + p.y + bl, p.w - 2.0 * bl, p.h - 2.0 * bl);
                let col = [1.0, 0.0, 0.3, 0.1];
                for (x1, y1, x2, y2) in [(x, y, x + w, y), (x + w, y, x + w, y + h), (x + w, y + h, x, y + h), (x, y + h, x, y)] {
                    over.push(MarkOp::Line { x1, y1, x2, y2, w: 0.8, dashed: true, col });
                }
                if p.is_back {
                    over.push(MarkOp::Text { ax: x, ay: y, turn: 0, dx: 2.0, base: 8.0, size: 6.5, bold: true, text: "B".into(), col: [0.0, 0.7, 0.9, 0.1] });
                }
            }
        }
        if preview {
            let g = r.gripper;
            over.push(rect_poly(pad, pad + r.sheet_h - g, r.sheet_w, g, [0.0, 0.1, 0.25, 0.0]));
            over.push(MarkOp::Text { ax: pad, ay: pad + r.sheet_h - g, turn: 0, dx: r.sheet_w - 90.0, base: g / 2.0 + 2.3, size: 7.0, bold: false, text: format!("GRIPPER  {:.0} mm", pt_to_mm(g)), col: [0.0, 0.6, 0.9, 0.2] });
        }
        over.extend(plate_marks(job, r, pieces, back_plate, pad, pad));
        if preview {
            let dash = [0.0, 0.7, 0.9, 0.1];
            match r.scheme() {
                Scheme::WorkAndTurn => over.push(MarkOp::Line { x1: pad + r.sheet_w / 2.0, y1: pad, x2: pad + r.sheet_w / 2.0, y2: pad + r.sheet_h, w: 0.9, dashed: true, col: dash }),
                Scheme::WorkAndTumble => over.push(MarkOp::Line { x1: pad, y1: pad + r.sheet_h / 2.0, x2: pad + r.sheet_w, y2: pad + r.sheet_h / 2.0, w: 0.9, dashed: true, col: dash }),
                _ => {}
            }
            let c = [0.0, 0.0, 0.0, 0.5];
            for (x1, y1, x2, y2) in [(pad, pad, pad + r.sheet_w, pad), (pad + r.sheet_w, pad, pad + r.sheet_w, pad + r.sheet_h), (pad + r.sheet_w, pad + r.sheet_h, pad, pad + r.sheet_h), (pad, pad + r.sheet_h, pad, pad)] {
                over.push(line(x1, y1, x2, y2, 1.0, c));
            }
        }
        ops.extend(mark_operations(&over, cw, ch, (0.0, 0.0, 0.0), &Default::default()));
        let content_id = doc.add_object(Object::Stream(Stream::new(Dictionary::new(), Content { operations: ops }.encode()?)));
        let mut resources = Dictionary::new();
        resources.set("XObject", Object::Dictionary(xobjects));
        resources.set("Font", Object::Dictionary(font_resources()));
        let mut page = Dictionary::new();
        page.set("Type", Object::Name(b"Page".to_vec()));
        page.set("Parent", Object::Reference(root));
        page.set("MediaBox", Object::Array(vec![Object::Real(0.0), Object::Real(0.0), Object::Real(cw as f32), Object::Real(ch as f32)]));
        page.set("Resources", Object::Dictionary(resources));
        page.set("Contents", Object::Reference(content_id));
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
    doc.save(out)?;
    Ok(Built { pages: n, canvas_w: cw, canvas_h: ch })
}

#[cfg(test)]
mod tests {
    use super::*;

    fn job(scheme: u8) -> Job {
        Job {
            designs: vec![DesignIn { trim_w_mm: 90.0, trim_h_mm: 55.0, bleed_mm: 3.0, qty: 20, ..DesignIn::default() }],
            sheet_w_mm: 740.0,
            sheet_h_mm: 530.0,
            scheme,
            ..Job::default()
        }
    }

    #[test]
    fn sheetwise_gives_front_and_back_plates_mirrored() {
        let r = compute(&job(1));
        assert!(r.pieces() > 0);
        assert_eq!(r.front.len(), r.back_plate.len());
        assert!(!r.one_plate());
        let (f, b) = (r.front[0], r.back_plate[0]);
        assert!((b.x - (r.sheet_w - f.x - f.w)).abs() < 1e-6);
        assert!((b.y - f.y).abs() < 1e-6);
    }

    #[test]
    fn work_and_turn_fills_one_half_and_mirrors_the_other() {
        let r = compute(&job(2));
        assert!(r.one_plate());
        let fronts: Vec<_> = r.front.iter().filter(|p| !p.is_back).collect();
        assert!(!fronts.is_empty());
        assert!(fronts.iter().all(|p| p.x + p.w <= r.sheet_w / 2.0 + 0.01));
        assert_eq!(r.front.iter().filter(|p| p.is_back).count(), fronts.len());
    }

    #[test]
    fn work_and_tumble_keeps_the_gripper_edge_clear_on_both_halves() {
        let r = compute(&job(3));
        let top: Vec<_> = r.front.iter().filter(|p| p.is_back).collect();
        assert!(!top.is_empty());
        assert!(r.front.iter().all(|p| p.y + p.h <= r.sheet_h - r.gripper + 0.01));
        assert!(top.iter().all(|p| p.y >= 0.0));
    }

    #[test]
    fn single_side_has_no_backs_and_waste_is_a_fraction() {
        let r = compute(&job(0));
        assert!(r.back_plate.is_empty() && r.front.iter().all(|p| !p.is_back));
        let w = r.waste_fraction();
        assert!((0.0..1.0).contains(&w));
    }

    #[test]
    fn auto_fill_reports_a_run_length() {
        let mut j = job(1);
        j.auto_fill = true;
        j.designs[0].qty = 1000;
        let r = compute(&j);
        assert!(r.run_length > 1, "run {}", r.run_length);
    }

    #[test]
    fn export_and_preview_write_pdfs() {
        let src = super::super::render::tests::source(1, 96.0, 61.0);
        let dir = std::env::temp_dir();
        let a = dir.join("vprint-plate-test-art.pdf");
        let mut d = src.doc.clone();
        d.save(&a).unwrap();
        let mut j = job(1);
        j.designs[0].front = a.to_string_lossy().into_owned();
        j.designs[0].back = Some(a.to_string_lossy().into_owned());
        j.designs[0].mirror_edges = true;
        let r = compute(&j);
        let out = dir.join("vprint-plate-test-out.pdf");
        let b = build(&j, &r, &out, false).unwrap();
        assert_eq!(b.pages, 2);
        let p = dir.join("vprint-plate-test-prev.pdf");
        let b = build(&j, &r, &p, true).unwrap();
        assert_eq!(b.pages, 1);
        assert!(b.canvas_w > r.sheet_w);
        for f in [&a, &out, &p] {
            assert!(lopdf::Document::load(f).is_ok());
            let _ = std::fs::remove_file(f);
        }
    }

    #[test]
    fn the_panel_json_reads_into_a_job() {
        let j = r#"{"designs":[{"front":"a.pdf","back":null,"trimWMm":90,"trimHMm":55,"bleedMm":3,"fileHasBleed":false,"mirrorEdges":true,"qty":50,"turn":0}],
            "sheetWMm":740,"sheetHMm":530,"gripperMm":10,"marginMm":3,"gapMm":3,"scheme":3,"autoFill":false,"allowRotate":true,"backRotated":true,
            "marks":{"registration":true,"colourBar":false,"centre":true,"cutTicks":true,"slug":true,"sideLay":true},"jobName":"x","pressName":"","showBack":false}"#;
        let job: Job = serde_json::from_str(j).unwrap();
        assert_eq!(job.scheme, 3);
        assert!(job.back_rotated && !job.marks.colour_bar && job.designs[0].mirror_edges);
        let out = serde_json::to_string(&compute(&job)).unwrap();
        assert!(out.contains("\"runLength\"") && out.contains("\"backPlate\""));
    }

    /// `PLATE_OUT=<dir> cargo test -p unikit-pdf plate_visual -- --ignored`
    #[test]
    #[ignore]
    fn plate_visual() {
        let dir = std::path::PathBuf::from(std::env::var("PLATE_OUT").unwrap());
        let src = super::super::render::tests::source(1, 96.0, 61.0);
        let a = dir.join("art.pdf");
        src.doc.clone().save(&a).unwrap();
        for scheme in [1u8, 3] {
            let mut j = job(scheme);
            j.designs[0].front = a.to_string_lossy().into_owned();
            j.designs[0].back = Some(a.to_string_lossy().into_owned());
            j.designs[0].mirror_edges = true;
            j.designs[0].qty = 40;
            j.job_name = "Visiting cards".into();
            j.press_name = "Heidelberg SM 74".into();
            let r = compute(&j);
            build(&j, &r, &dir.join(format!("prev{scheme}.pdf")), true).unwrap();
            build(&j, &r, &dir.join(format!("out{scheme}.pdf")), false).unwrap();
        }
    }
}
