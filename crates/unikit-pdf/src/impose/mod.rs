//! N-up / Cut & Stack imposition engine.
//!
//! This is a line-by-line port of the behaviour of our own lost Printji
//! `ImpositionEngine` (recovered, decompiled source in
//! `docs/recovered-printji/`): `SheetGeometry`, `ForEachSlot`,
//! `CountSheetsCore`, `SheetOrder`, `FillSheet`, and the gap/flip/shuffle rule
//! parsers. Names follow the original so the two can be read side by side.
//!
//! Coordinates are in points, origin at the sheet's TOP-LEFT with y growing
//! DOWN (like the original's PdfSharp). Converting to PDF's bottom-up space is
//! the renderer's job ([`render`]).

use thiserror::Error;

pub mod booklet;
pub mod dutch;
pub mod gang;
pub mod plate;
pub mod press;
pub mod sidebind;
pub mod vdp;
pub mod marks;
pub mod pdftools;
pub mod render;
pub mod steps;

pub const PT_PER_MM: f64 = 2.834645669291339;

pub fn mm_to_pt(mm: f64) -> f64 {
    mm * PT_PER_MM
}

pub fn pt_to_mm(pt: f64) -> f64 {
    pt / PT_PER_MM
}

#[derive(Debug, Error, PartialEq)]
pub enum ImposeError {
    #[error("Sheet is too small for the chosen rows, columns, gap and margin.")]
    SheetTooSmall,
}

#[derive(Debug, Clone, Copy, PartialEq, Eq, Default)]
pub enum LayoutMode {
    #[default]
    NUp,
    CutStack,
    SaddleStitch,
    GangUp,
    Dutch,
}

/// `ScaleMode.ActualSize` is what the N-up tab always uses: pages go in at
/// their real size, centred in the slot. `FitToCell` makes the slots fill the
/// sheet and scales each page uniformly to fit its slot.
#[derive(Debug, Clone, Copy, PartialEq, Eq, Default)]
pub enum ScaleMode {
    #[default]
    ActualSize,
    FitToCell,
}

/// "Where the pages sit".
#[derive(Debug, Clone, Copy, PartialEq, Eq, Default)]
pub enum Placement {
    #[default]
    Centred,
    TopLeft,
    /// The sheet shrinks to the block plus margins.
    TrimToPages,
}

#[derive(Debug, Clone, PartialEq)]
pub struct Settings {
    pub layout_mode: LayoutMode,
    pub sheet_width_mm: f64,
    pub sheet_height_mm: f64,
    pub landscape: bool,
    pub rows: i32,
    pub columns: i32,
    /// "Space across". `gap_y_mm` ("Space down") follows it until set.
    pub gap_mm: f64,
    pub gap_y_mm: Option<f64>,
    /// "Edge margin" — used for all four sides unless `side_margins`.
    pub margin_mm: f64,
    pub side_margins: bool,
    pub margin_top_mm: f64,
    pub margin_bottom_mm: f64,
    pub margin_left_mm: f64,
    pub margin_right_mm: f64,
    pub scale_mode: ScaleMode,
    /// "Turn pieces 90°".
    pub rotate_pages: bool,
    pub copies: i32,
    pub duplex: bool,
    /// "Flip back side 180° (manual duplex)".
    pub tumble_back: bool,
    /// 0 front/back interleaved, 1 reversed, 2 all fronts then backs,
    /// 3 all fronts then backs reversed.
    pub sheet_order: u8,
    pub placement: Placement,
    /// "Turn the whole block": 0, 90 or 180.
    pub block_turn: i32,
    pub gap_list: String,
    pub flip_rule: String,
    pub shuffle_rule: String,
    pub layout_copies_x: i32,
    pub layout_copies_y: i32,
    pub cut_flow: String,
    pub cut_right_to_left: bool,
    pub cut_bottom_to_top: bool,
    /// "Resize pages" (Global settings): every page is treated as this size.
    pub resize_mm: Option<(f64, f64)>,
    /// Booklet "Book page size" (Printji 9.5.8): 0 as in the file, 1 fill the
    /// sheet (biggest that fits), 2 custom `book_page_mm`.
    pub book_page_mode: u8,
    pub book_page_mm: Option<(f64, f64)>,
    /// Custom size: keep the page's proportions (white around) instead of stretching.
    pub book_keep_ratio: bool,
    /// "Press alignment": nudge the whole sheet (mm, mm, degrees clockwise).
    pub press_x_mm: f64,
    pub press_y_mm: f64,
    pub press_rot_deg: f64,
    /// 0 both sides, 1 front only, 2 back only.
    pub press_target: u8,
    /// Printer's marks (see [`marks`]).
    pub marks: Vec<marks::MarkSpec>,
    pub job_name: String,
    pub job_date: String,
    pub job_time: String,
    /// Vulcan die-cutter camera dots: four 5 mm dots, 12.5 mm in from each corner.
    pub die_marks: bool,
    /// Gang up: how many of each design (one design per source page).
    pub gang_qty: Vec<i32>,
    pub gang_auto: bool,
    /// Dutch cut: turn the back side 180°.
    pub gang_back_rotate: bool,
    /// Booklet: pages up on one side (2, 4, 8, 16 or 32).
    pub booklet_up: i32,
    pub perfect_bound: bool,
    pub sheets_per_signature: i32,
    pub even_signatures: bool,
    pub collating_marks: bool,
    /// 0 sheetwise (front and back on separate sheets), 1 turn, 2 tumble.
    pub booklet_print_as: u8,
    pub right_to_left: bool,
    pub blanks_in_middle: bool,
    /// 0 inward, 1 outward, 2 centred.
    pub creep_mode: u8,
    pub creep_mm: f64,
    pub creep_total_mm: f64,
}

impl Default for Settings {
    fn default() -> Self {
        Self {
            layout_mode: LayoutMode::NUp,
            sheet_width_mm: 330.2,
            sheet_height_mm: 482.6,
            landscape: false,
            rows: 1,
            columns: 1,
            gap_mm: 0.0,
            gap_y_mm: None,
            margin_mm: 0.0,
            side_margins: false,
            margin_top_mm: 0.0,
            margin_bottom_mm: 0.0,
            margin_left_mm: 0.0,
            margin_right_mm: 0.0,
            scale_mode: ScaleMode::ActualSize,
            rotate_pages: false,
            copies: 1,
            duplex: false,
            tumble_back: false,
            sheet_order: 0,
            placement: Placement::Centred,
            block_turn: 0,
            gap_list: String::new(),
            flip_rule: String::new(),
            shuffle_rule: String::new(),
            layout_copies_x: 1,
            layout_copies_y: 1,
            cut_flow: String::new(),
            cut_right_to_left: false,
            cut_bottom_to_top: false,
            resize_mm: None,
            book_page_mode: 0,
            book_page_mm: None,
            book_keep_ratio: true,
            press_x_mm: 0.0,
            press_y_mm: 0.0,
            press_rot_deg: 0.0,
            press_target: 0,
            marks: Vec::new(),
            job_name: String::new(),
            job_date: String::new(),
            job_time: String::new(),
            die_marks: false,
            gang_qty: Vec::new(),
            gang_auto: false,
            gang_back_rotate: false,
            booklet_up: 2,
            perfect_bound: false,
            sheets_per_signature: 1,
            even_signatures: true,
            collating_marks: true,
            booklet_print_as: 0,
            right_to_left: false,
            blanks_in_middle: false,
            creep_mode: 0,
            creep_mm: 0.0,
            creep_total_mm: 0.0,
        }
    }
}

/// One source page placed on a sheet. `x`/`y` are the top-left of the
/// (already rotated) box, in points, y down; `rot` is the clockwise rotation
/// in degrees applied to the page inside that box.
#[derive(Debug, Clone, Copy, PartialEq)]
pub struct PlacedPage {
    pub page_number: u32,
    pub link_id: i64,
    pub x: f64,
    pub y: f64,
    pub w: f64,
    pub h: f64,
    pub rot: i32,
    /// Extra fine-turn (degrees clockwise) from press alignment.
    pub fine: f64,
}

#[derive(Debug, Clone)]
pub struct Geometry {
    pub sheet_w: f64,
    pub sheet_h: f64,
    pub slot_w: f64,
    pub slot_h: f64,
    pub gap_x: f64,
    pub gap_y: f64,
    pub block_w: f64,
    pub block_h: f64,
    pub full_w: f64,
    pub full_h: f64,
    pub origin_x: f64,
    pub origin_y: f64,
    pub rows: usize,
    pub cols: usize,
    pub copies_x: usize,
    pub copies_y: usize,
    pub turn: i32,
    pub per_sheet: usize,
    pub col_x: Vec<f64>,
    pub row_y: Vec<f64>,
}

impl Geometry {
    fn copy_x(&self, cx: usize) -> f64 {
        cx as f64 * (self.block_w + self.gap_x)
    }

    fn copy_y(&self, cy: usize) -> f64 {
        cy as f64 * (self.block_h + self.gap_y)
    }

    /// Map a rectangle in block space to sheet space, applying the whole-block
    /// turn, and mirroring for the back side. Returns `(x, y, w, h, rot)`.
    fn place(&self, x: f64, y: f64, w: f64, h: f64, back: bool, tumble: bool) -> (f64, f64, f64, f64, i32) {
        let turn = if back { (360 - self.turn) % 360 } else { self.turn };
        let swapped = turn == 90 || turn == 270;
        let (bw, bh) = if swapped {
            (self.full_h, self.full_w)
        } else {
            (self.full_w, self.full_h)
        };
        let mut ox = self.origin_x;
        let mut oy = self.origin_y;
        if back {
            if tumble {
                oy = self.sheet_h - self.origin_y - bh;
            } else {
                ox = self.sheet_w - self.origin_x - bw;
            }
        }
        match turn {
            180 => (ox + self.full_w - x - w, oy + self.full_h - y - h, w, h, 180),
            90 => (ox + self.full_h - y - h, oy + x, h, w, 90),
            270 => (ox + y, oy + self.full_w - x - w, h, w, 270),
            _ => (ox + x, oy + y, w, h, 0),
        }
    }
}

fn gap_y_of(s: &Settings) -> f64 {
    match s.gap_y_mm {
        Some(v) if v >= 0.0 => v,
        _ => s.gap_mm,
    }
}

/// `(left, top, right, bottom)` in points.
fn margins_pt(s: &Settings) -> (f64, f64, f64, f64) {
    if !s.side_margins {
        let m = mm_to_pt(s.margin_mm);
        (m, m, m, m)
    } else {
        (
            mm_to_pt(s.margin_left_mm.max(0.0)),
            mm_to_pt(s.margin_top_mm.max(0.0)),
            mm_to_pt(s.margin_right_mm.max(0.0)),
            mm_to_pt(s.margin_bottom_mm.max(0.0)),
        )
    }
}

fn tokens(t: &str) -> impl Iterator<Item = &str> {
    t.split([' ', ',', ';', '\t']).filter(|x| !x.is_empty())
}

pub fn parse_gap_list(t: &str) -> Option<Vec<f64>> {
    let mut list = Vec::new();
    for item in tokens(t) {
        match item.parse::<f64>() {
            Ok(v) if v >= 0.0 => list.push(v),
            _ => return None,
        }
    }
    if list.is_empty() { None } else { Some(list) }
}

pub fn parse_flip(t: &str) -> Option<Vec<bool>> {
    let list: Vec<bool> = tokens(t)
        .map(|x| x == "1" || x.eq_ignore_ascii_case("y"))
        .collect();
    if list.iter().any(|&b| b) { Some(list) } else { None }
}

#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub struct ShuffleToken {
    pub n: i64,
    pub turn: bool,
    pub blank: bool,
}

pub fn parse_shuffle(t: &str) -> Option<Vec<ShuffleToken>> {
    let mut list = Vec::new();
    for item in tokens(t) {
        if item.eq_ignore_ascii_case("x") {
            list.push(ShuffleToken { n: 0, turn: false, blank: true });
            continue;
        }
        let turn = item.ends_with('*');
        let digits = if turn { &item[..item.len() - 1] } else { item };
        match digits.parse::<i64>() {
            Ok(n) if n >= 1 => list.push(ShuffleToken { n, turn, blank: false }),
            _ => return None,
        }
    }
    if list.is_empty() { None } else { Some(list) }
}

fn normalise_flow(f: &str) -> String {
    let f = f.to_uppercase();
    if f.chars().count() != 3 || !f.contains('D') || !f.contains('R') || !f.contains('W') {
        "DRW".to_string()
    } else {
        f
    }
}

fn sheet_dims_pt(s: &Settings) -> (f64, f64) {
    let (mut w, mut h) = (s.sheet_width_mm, s.sheet_height_mm);
    if s.landscape && w < h {
        std::mem::swap(&mut w, &mut h);
    }
    (mm_to_pt(w), mm_to_pt(h))
}


/// Biggest page (mm) that lets the booklet's pages fit one side of the sheet,
/// proportions kept (`FitBookPage`). `turn_sheet` tries the sheet the other way.
pub fn fit_book_page(src_w_pt: f64, src_h_pt: f64, s: &Settings, turn_sheet: bool) -> (f64, f64) {
    let (src_w, src_h) = (pt_to_mm(src_w_pt), pt_to_mm(src_h_pt));
    if src_w <= 0.0 || src_h <= 0.0 {
        return (0.0, 0.0);
    }
    let (mut sw, mut sh) = (s.sheet_width_mm, s.sheet_height_mm);
    if s.landscape && sw < sh {
        std::mem::swap(&mut sw, &mut sh);
    }
    if turn_sheet {
        std::mem::swap(&mut sw, &mut sh);
    }
    let sc = booklet::scheme_for(s.booklet_up);
    let n5 = (sc.cols * if s.booklet_print_as == 1 { 2 } else { 1 } * s.columns.max(1) as usize) as f64;
    let n6 = (sc.rows * if s.booklet_print_as == 2 { 2 } else { 1 } * s.rows.max(1) as usize) as f64;
    let (ml, mt, mr, mb) = margins_pt(s);
    let w = (sw - pt_to_mm(ml + mr) - (n5 - 1.0) * s.gap_mm) / n5;
    let h = (sh - pt_to_mm(mt + mb) - (n6 - 1.0) * gap_y_of(s)) / n6;
    if w <= 0.0 || h <= 0.0 {
        return (0.0, 0.0);
    }
    let k = (w / src_w).min(h / src_h);
    ((src_w * k * 10.0).floor() / 10.0, (src_h * k * 10.0).floor() / 10.0)
}

/// Does the booklet print its pages at a size of its own (not the file's)?
pub fn book_sized(s: &Settings) -> bool {
    s.layout_mode == LayoutMode::SaddleStitch && (s.book_page_mode == 1 || (s.book_page_mode == 2 && s.book_page_mm.is_some()))
}

/// Pages keep their proportions inside the slot (`KeepRatio`).
pub fn book_keep_ratio(s: &Settings) -> bool {
    book_sized(s) && (s.book_page_mode == 1 || s.book_keep_ratio)
}

/// The settings with the booklet's page size turned into `resize_mm`, so
/// every later step sees plain "resized pages".
fn resolve_book_page(s: &Settings, src: (f64, f64)) -> std::borrow::Cow<'_, Settings> {
    if !book_sized(s) {
        return std::borrow::Cow::Borrowed(s);
    }
    let mut r = s.clone();
    r.resize_mm = if s.book_page_mode == 1 {
        let a = fit_book_page(src.0, src.1, s, false);
        (a.0 > 0.0).then_some(a)
    } else {
        s.book_page_mm
    };
    std::borrow::Cow::Owned(r)
}

/// `SheetGeometry` for the N-up / Cut & Stack modes. `src_w`/`src_h` are the
/// first page's size in points.
pub fn sheet_geometry(src_w: f64, src_h: f64, s: &Settings) -> Result<Geometry, ImposeError> {
    let resolved = resolve_book_page(s, (src_w, src_h));
    let s = &*resolved;
    let (mut sheet_w, mut sheet_h) = sheet_dims_pt(s);
    if s.layout_mode == LayoutMode::Dutch {
        let (slots, sw, sh) = dutch::arrange(src_w, src_h, s);
        if sw <= 0.0 || sh <= 0.0 {
            return Err(ImposeError::SheetTooSmall);
        }
        return Ok(Geometry {
            sheet_w: sw,
            sheet_h: sh,
            slot_w: src_w,
            slot_h: src_h,
            gap_x: mm_to_pt(s.gap_mm),
            gap_y: mm_to_pt(s.gap_mm),
            block_w: sw,
            block_h: sh,
            full_w: sw,
            full_h: sh,
            origin_x: 0.0,
            origin_y: 0.0,
            rows: 1,
            cols: 1,
            copies_x: 1,
            copies_y: 1,
            turn: 0,
            per_sheet: dutch::placed_count(slots.len(), s),
            col_x: vec![0.0],
            row_y: vec![0.0],
        });
    }
    if s.layout_mode == LayoutMode::GangUp {
        if sheet_w <= 0.0 || sheet_h <= 0.0 {
            return Err(ImposeError::SheetTooSmall);
        }
        return Ok(Geometry {
            sheet_w,
            sheet_h,
            slot_w: src_w,
            slot_h: src_h,
            gap_x: 0.0,
            gap_y: 0.0,
            block_w: sheet_w,
            block_h: sheet_h,
            full_w: sheet_w,
            full_h: sheet_h,
            origin_x: 0.0,
            origin_y: 0.0,
            rows: 1,
            cols: 1,
            copies_x: 1,
            copies_y: 1,
            turn: 0,
            per_sheet: 1,
            col_x: vec![0.0],
            row_y: vec![0.0],
        });
    }
    let gap = mm_to_pt(s.gap_mm);
    let gap_y = mm_to_pt(gap_y_of(s));
    let (ml, mt, mr, mb) = margins_pt(s);

    let saddle = s.layout_mode == LayoutMode::SaddleStitch;
    let (rows, cols, copies_x, copies_y) = if saddle {
        let sc = booklet::scheme_for(s.booklet_up);
        (
            sc.rows * if s.booklet_print_as == 2 { 2 } else { 1 },
            sc.cols * if s.booklet_print_as == 1 { 2 } else { 1 },
            s.columns.max(1) as usize,
            s.rows.max(1) as usize,
        )
    } else {
        (s.rows.max(1) as usize, s.columns.max(1) as usize, s.layout_copies_x.max(1) as usize, s.layout_copies_y.max(1) as usize)
    };

    let (mut w0, mut h0) = match s.resize_mm {
        Some((w, h)) => (mm_to_pt(w), mm_to_pt(h)),
        None => (src_w, src_h),
    };
    if s.rotate_pages && !saddle {
        std::mem::swap(&mut w0, &mut h0);
    }

    let (slot_w, slot_h) = if s.scale_mode == ScaleMode::FitToCell {
        (
            (sheet_w - ml - mr - gap * ((cols * copies_x) as f64 - 1.0)) / (cols * copies_x) as f64,
            (sheet_h - mt - mb - gap_y * ((rows * copies_y) as f64 - 1.0)) / (rows * copies_y) as f64,
        )
    } else {
        (w0, h0)
    };
    if slot_w <= 0.0 || slot_h <= 0.0 {
        return Err(ImposeError::SheetTooSmall);
    }

    let gap_list = if saddle { None } else { parse_gap_list(&s.gap_list) };
    let mut col_x = vec![0.0; cols];
    for i in 1..cols {
        let g = match &gap_list {
            Some(list) => mm_to_pt(list[(i - 1) % list.len()]),
            None => gap,
        };
        col_x[i] = col_x[i - 1] + slot_w + g;
    }
    let mut row_y = vec![0.0; rows];
    for i in 1..rows {
        row_y[i] = row_y[i - 1] + slot_h + gap_y;
    }

    let block_w = col_x[cols - 1] + slot_w;
    let block_h = row_y[rows - 1] + slot_h;
    let full_w = copies_x as f64 * block_w + (copies_x as f64 - 1.0) * gap;
    let full_h = copies_y as f64 * block_h + (copies_y as f64 - 1.0) * gap_y;

    let turn = if s.block_turn == 90 || s.block_turn == 180 { s.block_turn } else { 0 };
    let (turned_w, turned_h) = if turn == 90 { (full_h, full_w) } else { (full_w, full_h) };

    let (origin_x, origin_y) = match s.placement {
        Placement::TopLeft => (ml, mt),
        Placement::TrimToPages => {
            sheet_w = turned_w + ml + mr;
            sheet_h = turned_h + mt + mb;
            (ml, mt)
        }
        Placement::Centred => (
            ml + (sheet_w - ml - mr - turned_w) / 2.0,
            mt + (sheet_h - mt - mb - turned_h) / 2.0,
        ),
    };

    Ok(Geometry {
        sheet_w,
        sheet_h,
        slot_w,
        slot_h,
        gap_x: gap,
        gap_y,
        block_w,
        block_h,
        full_w,
        full_h,
        origin_x,
        origin_y,
        rows,
        cols,
        copies_x,
        copies_y,
        turn,
        per_sheet: rows * cols,
        col_x,
        row_y,
    })
}

/// `CountSheetsCore` (N-up / Cut & Stack).
pub fn count_sheets(page_count: usize, s: &Settings, per_sheet: usize) -> usize {
    if page_count == 0 {
        return 1;
    }
    let per_sheet = per_sheet.max(1);
    if s.layout_mode == LayoutMode::GangUp {
        return 1;
    }
    if s.layout_mode == LayoutMode::Dutch {
        return if s.duplex { 2 } else { 1 };
    }
    if s.layout_mode == LayoutMode::SaddleStitch {
        return booklet::Plan::for_pages(page_count, s).physical() * if s.booklet_print_as != 0 { 1 } else { 2 };
    }
    if s.layout_mode == LayoutMode::NUp && parse_shuffle(&s.shuffle_rule).is_some() {
        let n = page_count.div_ceil(per_sheet).max(1);
        return if s.duplex { n.div_ceil(2) * 2 } else { n };
    }
    let copies = s.copies.max(1) as usize;
    if !s.duplex {
        return (page_count * copies).div_ceil(per_sheet).max(1);
    }
    let pairs = page_count.div_ceil(2);
    (pairs * copies).div_ceil(per_sheet).max(1) * 2
}

/// Sheets come as front/back pairs (duplex, or a sheetwise booklet).
pub fn two_sided(s: &Settings) -> bool {
    if s.layout_mode == LayoutMode::SaddleStitch {
        s.booklet_print_as == 0
    } else {
        s.duplex
    }
}

/// `IsBack`: is this output sheet the back of a pair?
pub fn is_back(s: &Settings, sheet_index: usize) -> bool {
    sheet_index % 2 == 1 && two_sided(s)
}

/// Order in which the sheets are written to the PDF ("Sheet order in the PDF").
pub fn sheet_order(s: &Settings, sheets: usize) -> Vec<usize> {
    let all: Vec<usize> = (0..sheets).collect();
    if !two_sided(s) || s.sheet_order == 0 || sheets < 2 {
        return all;
    }
    let fronts: Vec<usize> = all.iter().copied().filter(|i| i % 2 == 0).collect();
    let backs: Vec<usize> = all.iter().copied().filter(|i| i % 2 == 1).collect();
    match s.sheet_order {
        1 => all.into_iter().rev().collect(),
        2 => fronts.into_iter().chain(backs).collect(),
        3 => fronts.into_iter().chain(backs.into_iter().rev()).collect(),
        _ => all,
    }
}

fn cut_unit(
    s: &Settings,
    g: &Geometry,
    flow: &str,
    plain_flow: bool,
    ordinal: usize,
    r: usize,
    c: usize,
    depth: usize,
    depth_count: usize,
) -> usize {
    if plain_flow {
        return ordinal * depth_count + depth;
    }
    let rr = if s.cut_bottom_to_top { g.rows - 1 - r } else { r };
    let cc = if s.cut_right_to_left { g.cols - 1 - c } else { c };
    let mut total = 0;
    let mut mult = 1;
    for ch in flow.chars() {
        total += match ch {
            'R' => cc,
            'D' => depth,
            _ => rr,
        } * mult;
        mult *= match ch {
            'R' => g.cols,
            'D' => depth_count,
            _ => g.rows,
        };
    }
    total
}

/// `ForEachSlot` for N-up / Cut & Stack: every page that lands on sheet
/// `sheet_index`. `page_sizes` are the pages' sizes in points (rotation of the
/// source page already applied), index 0 = page 1.
pub fn place_sheet(
    page_sizes: &[(f64, f64)],
    s: &Settings,
    sheet_index: usize,
    g: &Geometry,
) -> Vec<PlacedPage> {
    if s.layout_mode == LayoutMode::SaddleStitch {
        return booklet_slots(page_sizes, s, sheet_index, g);
    }
    if s.layout_mode == LayoutMode::Dutch {
        return dutch::place(page_sizes, s, sheet_index);
    }
    let mut out = Vec::new();
    let page_count = page_sizes.len();
    let per_sheet = g.per_sheet;
    let copies = s.copies.max(1) as usize;
    let duplex = s.duplex;
    let cut = s.layout_mode == LayoutMode::CutStack;
    let total_sheets = count_sheets(page_count, s, per_sheet);
    let depth_count = if duplex { (total_sheets / 2).max(1) } else { total_sheets };
    let flip = parse_flip(&s.flip_rule);
    let shuffle = if cut { None } else { parse_shuffle(&s.shuffle_rule) };
    let is_back = duplex && sheet_index % 2 == 1;
    let mirror = is_back && shuffle.is_none();
    let flow = normalise_flow(&s.cut_flow);
    let plain_flow = flow == "DRW" && !s.cut_right_to_left && !s.cut_bottom_to_top;

    let mut ordinal: usize = 0;
    for j in 0..g.rows {
        for k in 0..g.cols {
            let slot = ordinal;
            ordinal += 1;
            let cell = j * g.cols + k;
            let mut rot_extra: i32 = 0;
            let mut tumble_flag = false;
            let page: i64;
            let link: i64;

            if let Some(list) = &shuffle {
                let token = list[cell % list.len()];
                if token.blank {
                    continue;
                }
                page = (sheet_index * per_sheet) as i64 + token.n;
                if page < 1 || page > page_count as i64 {
                    continue;
                }
                if token.turn {
                    rot_extra = 180;
                }
                link = (sheet_index * per_sheet + cell) as i64;
            } else if !duplex {
                let n = if cut {
                    cut_unit(s, g, &flow, plain_flow, slot, j, k, sheet_index, total_sheets)
                } else {
                    sheet_index * per_sheet + slot
                };
                if n >= page_count * copies {
                    continue;
                }
                page = (n / copies) as i64 + 1;
                link = n as i64;
            } else {
                let physical = sheet_index / 2;
                let pairs = page_count.div_ceil(2);
                let n = if cut {
                    cut_unit(s, g, &flow, plain_flow, slot, j, k, physical, depth_count)
                } else {
                    physical * per_sheet + slot
                };
                if n >= pairs * copies {
                    continue;
                }
                let u = (n / copies) as i64;
                page = if is_back { 2 * u + 2 } else { 2 * u + 1 };
                if page > page_count as i64 {
                    continue;
                }
                if is_back && s.tumble_back {
                    rot_extra = 180;
                    tumble_flag = true;
                }
                link = n as i64;
            }

            if let Some(f) = &flip {
                if f[cell % f.len()] {
                    rot_extra += 180;
                }
            }

            let (mut w0, mut h0) = match s.resize_mm {
                Some((w, h)) => (mm_to_pt(w), mm_to_pt(h)),
                None => page_sizes[(page - 1) as usize],
            };
            if s.rotate_pages {
                std::mem::swap(&mut w0, &mut h0);
                rot_extra += if is_back { 270 } else { 90 };
            }
            if w0 <= 0.0 || h0 <= 0.0 {
                continue;
            }
            let (pw, ph) = if s.scale_mode == ScaleMode::FitToCell {
                let k = (g.slot_w / w0).min(g.slot_h / h0);
                (w0 * k, h0 * k)
            } else {
                (w0, h0)
            };

            for l in 0..g.copies_y {
                for m in 0..g.copies_x {
                    let mut x = g.copy_x(m) + g.col_x[k] + (g.slot_w - pw) / 2.0;
                    let mut y = g.copy_y(l) + g.row_y[j] + (g.slot_h - ph) / 2.0;
                    if mirror {
                        if tumble_flag {
                            y = g.full_h - y - ph;
                        } else {
                            x = g.full_w - x - pw;
                        }
                    }
                    let (px, py, w, h, r) = g.place(x, y, pw, ph, mirror, tumble_flag && mirror);
                    out.push(PlacedPage {
                        page_number: page as u32,
                        link_id: link,
                        x: px,
                        y: py,
                        w,
                        h,
                        rot: (rot_extra + r) % 360,
                        fine: 0.0,
                    });
                }
            }
        }
    }
    out
}

/// `BookletSlots`: place every cell of a folded sheet.
fn booklet_slots(page_sizes: &[(f64, f64)], s: &Settings, sheet_index: usize, g: &Geometry) -> Vec<PlacedPage> {
    let mut out = Vec::new();
    let plan = booklet::Plan::for_pages(page_sizes.len(), s);
    let print_as = s.booklet_print_as;
    let num = if print_as == 0 { sheet_index / 2 } else { sheet_index };
    if num >= plan.physical() {
        return out;
    }
    let back_sheet = print_as == 0 && sheet_index % 2 == 1;
    let sc = &plan.scheme;
    for i in 0..g.copies_y {
        for j in 0..g.copies_x {
            for k in 0..g.rows {
                for l in 0..g.cols {
                    let (mut back, mut c, mut r, mut extra, mut dir) = (back_sheet, l, k, 0, 1);
                    if print_as == 1 && l >= sc.cols {
                        back = true;
                        c = l - sc.cols;
                    } else if print_as == 2 && k >= sc.rows {
                        back = true;
                        c = sc.cols - 1 - l;
                        r = sc.rows - 1 - (k - sc.rows);
                        extra = 180;
                        dir = -1;
                    }
                    let cell = plan.cell(num, back, c, r);
                    if cell.page < 1 || cell.page > page_sizes.len() {
                        continue;
                    }
                    let (w, h) = match s.resize_mm {
                        Some((w, h)) => (mm_to_pt(w), mm_to_pt(h)),
                        None => page_sizes[cell.page - 1],
                    };
                    if w <= 0.0 || h <= 0.0 {
                        continue;
                    }
                    let x = g.copy_x(j) + g.col_x[l] + (g.slot_w - w) / 2.0
                        + f64::from(cell.spine_dir * dir) * booklet::creep_shift_pt(s, cell.depth, cell.of);
                    let y = g.copy_y(i) + g.row_y[k] + (g.slot_h - h) / 2.0;
                    let (px, py, pw, ph, pr) = g.place(x, y, w, h, back_sheet, false);
                    let slot = if back_sheet { k * g.cols + (g.cols - 1 - l) } else { k * g.cols + l };
                    out.push(PlacedPage {
                        page_number: cell.page as u32,
                        link_id: ((i * g.copies_x + j) * 1000 + slot) as i64,
                        x: px,
                        y: py,
                        w: pw,
                        h: ph,
                        rot: (cell.rot + extra + pr) % 360,
                        fine: 0.0,
                    });
                }
            }
        }
    }
    out
}

/// Black collating rectangles on the spine of every perfect-bound signature's
/// first sheet (`DrawCollating`).
fn collating_marks(page_count: usize, s: &Settings, sheet_index: usize, g: &Geometry) -> Vec<marks::MarkOp> {
    if s.layout_mode != LayoutMode::SaddleStitch || !s.perfect_bound || !s.collating_marks {
        return vec![];
    }
    let plan = booklet::Plan::for_pages(page_count, s);
    let num = if s.booklet_print_as == 0 { sheet_index / 2 } else { sheet_index };
    if num >= plan.physical() || (s.booklet_print_as == 0 && sheet_index % 2 == 1) {
        return vec![];
    }
    let sh = plan.sheets[num];
    if sh.k != 0 {
        return vec![];
    }
    let Some((col, row)) = plan.outside_spine() else { return vec![] };
    if col + 1 >= g.cols {
        return vec![];
    }
    let (w, h, pad) = (mm_to_pt(2.5), mm_to_pt(6.0), mm_to_pt(3.0));
    let room = g.slot_h - h - 2.0 * pad;
    let off = if room > 0.0 { sh.group as f64 * h % (room + 0.001) } else { 0.0 };
    let cx = g.col_x[col] + g.slot_w + (g.col_x[col + 1] - g.col_x[col] - g.slot_w) / 2.0;
    let mut out = vec![];
    for i in 0..g.copies_y {
        for j in 0..g.copies_x {
            let (x, y, pw, ph, _) = g.place(g.copy_x(j) + cx - w / 2.0, g.copy_y(i) + g.row_y[row] + pad + off, w, h, false, false);
            out.push(marks::MarkOp::Patch { x, y, w: pw, h: ph, cmyk: [0.0, 0.0, 0.0, 1.0] });
        }
    }
    out
}

/// "Too big for the sheet" warning for booklets (`BookletFitWarning`).
pub fn booklet_fit_warning(src_w: f64, src_h: f64, s: &Settings) -> Option<String> {
    let resolved = resolve_book_page(s, (src_w, src_h));
    let s = &*resolved;
    if s.layout_mode != LayoutMode::SaddleStitch {
        return None;
    }
    let fit = |print_as: u8| {
        let (sheet_w, sheet_h) = sheet_dims_pt(s);
        let sc = booklet::scheme_for(s.booklet_up);
        let n4 = sc.cols * if print_as == 1 { 2 } else { 1 } * s.columns.max(1) as usize;
        let n5 = sc.rows * if print_as == 2 { 2 } else { 1 } * s.rows.max(1) as usize;
        let (w, h) = match s.resize_mm {
            Some((w, h)) => (mm_to_pt(w), mm_to_pt(h)),
            None => (src_w, src_h),
        };
        let (gx, gy) = (mm_to_pt(s.gap_mm), mm_to_pt(gap_y_of(s)));
        let (ml, mt, mr, mb) = margins_pt(s);
        let need_w = n4 as f64 * w + (n4 as f64 - 1.0) * gx + ml + mr;
        let need_h = n5 as f64 * h + (n5 as f64 - 1.0) * gy + mt + mb;
        let scale = if s.placement == Placement::TrimToPages {
            1.0
        } else {
            1.0_f64.min(((sheet_w - ml - mr - (n4 as f64 - 1.0) * gx).max(0.0) / (n4 as f64 * w).max(1.0)).min((sheet_h - mt - mb - (n5 as f64 - 1.0) * gy).max(0.0) / (n5 as f64 * h).max(1.0)))
        };
        (scale, need_w, need_h, sheet_w, sheet_h)
    };
    let (scale, nw, nh, sw, sh) = fit(s.booklet_print_as);
    if scale >= 0.97 {
        return None;
    }
    let sc = booklet::scheme_for(s.booklet_up);
    let count = sc.cols * sc.rows * if s.booklet_print_as == 0 { 1 } else { 2 } * s.columns.max(1) as usize * s.rows.max(1) as usize;
    let n = |v: f64| format!("{:.0}", pt_to_mm(v));
    let detail = format!("{count} pages on one side need about {} × {} mm; the sheet is {} × {} mm", n(nw), n(nh), n(sw), n(sh));
    let result = "the pages would run off the sheet";
    if s.booklet_print_as != 0 {
        let advice = if fit(0).0 >= 0.97 {
            "Choose Sheetwise (front and back on separate sides) — then it fits at 100 %."
        } else {
            "Choose Sheetwise, fewer pages a side, or a bigger sheet."
        };
        return Some(format!(
            "⚠ {} puts the front and the back on one side: {detail}, so {result}. {advice}",
            if s.booklet_print_as == 1 { "Turn" } else { "Tumble" }
        ));
    }
    Some(format!("⚠ Too big for the sheet: {detail}, so {result}. Choose fewer pages a side or a bigger sheet."))
}

/// Everything the UI needs about one sheet.
#[derive(Debug, Clone)]
pub struct SheetLayout {
    pub sheet_w: f64,
    pub sheet_h: f64,
    pub pages: Vec<PlacedPage>,
    pub marks: Vec<marks::MarkOp>,
    /// Press alignment applied to the marks as a group: (dx, dy, clockwise degrees).
    pub shift: (f64, f64, f64),
}

pub fn layout_sheet(page_sizes: &[(f64, f64)], s: &Settings, sheet_index: usize) -> Result<SheetLayout, ImposeError> {
    let resolved = resolve_book_page(s, page_sizes.first().copied().unwrap_or((0.0, 0.0)));
    let s = &*resolved;
    if s.layout_mode == LayoutMode::GangUp {
        return gang::layout_sheet(page_sizes, s);
    }
    let first = page_sizes.first().copied().unwrap_or((0.0, 0.0));
    let g = sheet_geometry(first.0, first.1, s)?;
    let mut pages = place_sheet(page_sizes, s, sheet_index, &g);
    let shift = apply_press_shift(&mut pages, s, sheet_index, g.sheet_w, g.sheet_h);
    // marks are laid out against the unshifted sheet, then shifted as a group
    let unshifted: Vec<PlacedPage> = pages
        .iter()
        .map(|p| {
            let (cx, cy) = (g.sheet_w / 2.0, g.sheet_h / 2.0);
            let (sin, cos) = (-shift.2).to_radians().sin_cos();
            let (mx, my) = (p.x + p.w / 2.0 - shift.0 - cx, p.y + p.h / 2.0 - shift.1 - cy);
            let (nx, ny) = (cx + mx * cos - my * sin, cy + mx * sin + my * cos);
            PlacedPage { x: nx - p.w / 2.0, y: ny - p.h / 2.0, fine: 0.0, ..*p }
        })
        .collect();
    let sheets = count_sheets(page_sizes.len(), s, g.per_sheet);
    let duplex_sheets = if two_sided(s) { sheets.div_ceil(2) } else { sheets };
    let mut marks = marks::build(
        g.sheet_w,
        g.sheet_h,
        &unshifted,
        &marks::MarkJob {
            sheet_no: if two_sided(s) { sheet_index / 2 + 1 } else { sheet_index + 1 },
            sheets: duplex_sheets,
            back: is_back(s, sheet_index),
            page_count: page_sizes.len(),
            page_size_mm: (pt_to_mm(page_sizes[0].0), pt_to_mm(page_sizes[0].1)),
            s,
        },
    );
    marks.extend(collating_marks(page_sizes.len(), s, sheet_index, &g));
    Ok(SheetLayout {
        sheet_w: g.sheet_w,
        sheet_h: g.sheet_h,
        pages,
        marks,
        shift,
    })
}

/// `PressShift`: translate then rotate (about the sheet centre) everything on
/// the sheet; on the back side with "both sides" the shift mirrors so front and
/// back stay in register.
fn apply_press_shift(pages: &mut [PlacedPage], s: &Settings, sheet_index: usize, sw: f64, sh: f64) -> (f64, f64, f64) {
    if s.press_x_mm == 0.0 && s.press_y_mm == 0.0 && s.press_rot_deg == 0.0 {
        return (0.0, 0.0, 0.0);
    }
    let back = is_back(s, sheet_index);
    let applies = match s.press_target {
        1 => !back,
        2 => back,
        _ => true,
    };
    if !applies {
        return (0.0, 0.0, 0.0);
    }
    let (mut dx, mut dy, mut rot) = (mm_to_pt(s.press_x_mm), mm_to_pt(s.press_y_mm), s.press_rot_deg);
    if s.press_target == 0 && back {
        if s.tumble_back && s.layout_mode != LayoutMode::SaddleStitch {
            dy = -dy;
        } else {
            dx = -dx;
        }
        rot = -rot;
    }
    let (sin, cos) = rot.to_radians().sin_cos();
    let (cx, cy) = (sw / 2.0, sh / 2.0);
    for p in pages {
        let (mx, my) = (p.x + p.w / 2.0 - cx, p.y + p.h / 2.0 - cy);
        let nx = cx + mx * cos - my * sin + dx;
        let ny = cy + mx * sin + my * cos + dy;
        p.x = nx - p.w / 2.0;
        p.y = ny - p.h / 2.0;
        p.fine = rot;
    }
    (dx, dy, rot)
}

/// How many slots a sheet has (`PerSheet`).
pub fn per_sheet(page_sizes: &[(f64, f64)], s: &Settings) -> usize {
    let first = page_sizes.first().copied().unwrap_or((0.0, 0.0));
    match sheet_geometry(first.0, first.1, s) {
        Ok(g) => g.per_sheet,
        Err(_) => (s.rows.max(1) * s.columns.max(1)) as usize,
    }
}

/// "Fill sheet — best fit": rows, columns and whether the pages are turned
/// 90° for the most pieces per sheet. Uses one gap and one margin for both axes
/// exactly like the original.
#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub struct FillResult {
    pub rows: i32,
    pub columns: i32,
    pub rotated: bool,
    pub count: i32,
}

pub fn fill_sheet(src_w: f64, src_h: f64, s: &Settings) -> Option<FillResult> {
    let (sheet_w, sheet_h) = sheet_dims_pt(s);
    let gap = mm_to_pt(s.gap_mm);
    let margin = mm_to_pt(s.margin_mm);
    let (w, h) = match s.resize_mm {
        Some((w, h)) => (mm_to_pt(w), mm_to_pt(h)),
        None => (src_w, src_h),
    };
    let uw = (sheet_w - 2.0 * margin).max(0.0);
    let uh = (sheet_h - 2.0 * margin).max(0.0);
    let fit = |pw: f64, ph: f64| -> (i32, i32) {
        (
            ((uh + gap) / (ph + gap)).floor() as i32,
            ((uw + gap) / (pw + gap)).floor() as i32,
        )
    };
    let upright = fit(w, h);
    let turned = fit(h, w);
    let n_up = upright.0.max(0) * upright.1.max(0);
    let n_turned = turned.0.max(0) * turned.1.max(0);
    if n_up == 0 && n_turned == 0 {
        return None;
    }
    let rotated = n_turned > n_up;
    let (rows, columns) = if rotated { turned } else { upright };
    Some(FillResult {
        rows: rows.max(1),
        columns: columns.max(1),
        rotated,
        count: n_up.max(n_turned),
    })
}

/// "% of the sheet used" as shown in the status bar.
pub fn percent_used(src_w: f64, src_h: f64, s: &Settings, per_sheet: usize) -> Option<i32> {
    let (sheet_w, sheet_h) = sheet_dims_pt(s);
    let (w, h) = match s.resize_mm {
        Some((w, h)) => (mm_to_pt(w), mm_to_pt(h)),
        None => (src_w, src_h),
    };
    if sheet_w <= 0.0 || sheet_h <= 0.0 || w <= 0.0 || h <= 0.0 {
        return None;
    }
    let pct = (100.0 * per_sheet as f64 * w * h / (sheet_w * sheet_h)).round() as i32;
    if (1..=100).contains(&pct) { Some(pct) } else { None }
}

#[cfg(test)]
mod tests {
    use super::*;

    const A4: (f64, f64) = (595.2756, 841.8898);

    fn pages(n: usize) -> Vec<(f64, f64)> {
        vec![A4; n]
    }

    fn two_up() -> Settings {
        Settings {
            sheet_width_mm: 330.2,
            sheet_height_mm: 482.6,
            landscape: true,
            rows: 1,
            columns: 2,
            ..Settings::default()
        }
    }

    fn page_numbers(l: &SheetLayout) -> Vec<u32> {
        l.pages.iter().map(|p| p.page_number).collect()
    }

    #[test]
    fn simplex_fills_slots_in_reading_order() {
        let s = two_up();
        let p = pages(5);
        assert_eq!(count_sheets(5, &s, 2), 3);
        assert_eq!(page_numbers(&layout_sheet(&p, &s, 0).unwrap()), vec![1, 2]);
        assert_eq!(page_numbers(&layout_sheet(&p, &s, 2).unwrap()), vec![5]);
    }

    #[test]
    fn copies_repeat_each_page_in_a_row_not_the_whole_document() {
        let mut s = two_up();
        s.copies = 3;
        let p = pages(2);
        // 2 pages x 3 copies = 6 slots -> 3 sheets: [1 1] [1 2] [2 2]
        assert_eq!(count_sheets(2, &s, 2), 3);
        assert_eq!(page_numbers(&layout_sheet(&p, &s, 0).unwrap()), vec![1, 1]);
        assert_eq!(page_numbers(&layout_sheet(&p, &s, 1).unwrap()), vec![1, 2]);
        assert_eq!(page_numbers(&layout_sheet(&p, &s, 2).unwrap()), vec![2, 2]);
    }

    #[test]
    fn duplex_puts_odd_pages_on_the_front_and_even_on_the_back_mirrored() {
        let mut s = two_up();
        s.duplex = true;
        let p = pages(4);
        assert_eq!(count_sheets(4, &s, 2), 2);
        let front = layout_sheet(&p, &s, 0).unwrap();
        let back = layout_sheet(&p, &s, 1).unwrap();
        assert_eq!(page_numbers(&front), vec![1, 3]);
        assert_eq!(page_numbers(&back), vec![2, 4]);
        // Front: page 1 left, page 3 right. Back is mirrored left-right so
        // page 2 (behind page 1) is on the right and page 4 on the left.
        assert!(front.pages[0].x < front.pages[1].x);
        assert!(back.pages[0].x > back.pages[1].x);
        assert!((front.pages[0].x + front.pages[0].w - (back.sheet_w - back.pages[0].x)).abs() < 1e-6);
    }

    #[test]
    fn duplex_sheet_count_rounds_to_pairs() {
        let mut s = two_up();
        s.duplex = true;
        // 3 pages -> 2 pairs -> ceil(2/2)=1 physical -> 2 sheets
        assert_eq!(count_sheets(3, &s, 2), 2);
        // 1 page: back sheet exists but has nothing on it
        let p = pages(1);
        assert_eq!(count_sheets(1, &s, 2), 2);
        assert!(layout_sheet(&p, &s, 1).unwrap().pages.is_empty());
    }

    #[test]
    fn row_zero_is_the_top_row() {
        let mut s = two_up();
        s.landscape = false;
        s.rows = 2;
        s.columns = 1;
        let p = pages(2);
        let l = layout_sheet(&p, &s, 0).unwrap();
        assert!(l.pages[0].y < l.pages[1].y, "page 1 must be above page 2 (y grows down)");
    }

    #[test]
    fn actual_size_pages_are_centred_on_the_sheet() {
        let s = two_up();
        let l = layout_sheet(&pages(2), &s, 0).unwrap();
        let left = l.pages[0].x;
        let right = l.sheet_w - (l.pages[1].x + l.pages[1].w);
        assert!((left - right).abs() < 1e-6);
    }

    #[test]
    fn top_left_and_trim_placements() {
        let mut s = two_up();
        s.margin_mm = 5.0;
        s.placement = Placement::TopLeft;
        let l = layout_sheet(&pages(2), &s, 0).unwrap();
        assert!((l.pages[0].x - mm_to_pt(5.0)).abs() < 1e-6);
        assert!((l.pages[0].y - mm_to_pt(5.0)).abs() < 1e-6);

        s.placement = Placement::TrimToPages;
        let l = layout_sheet(&pages(2), &s, 0).unwrap();
        assert!((l.sheet_w - (2.0 * A4.0 + 2.0 * mm_to_pt(5.0))).abs() < 1e-6);
    }

    #[test]
    fn gap_down_follows_gap_across_until_set() {
        let mut s = two_up();
        s.landscape = false;
        s.rows = 2;
        s.columns = 1;
        s.gap_mm = 10.0;
        let l = layout_sheet(&pages(2), &s, 0).unwrap();
        let gap = l.pages[1].y - (l.pages[0].y + l.pages[0].h);
        assert!((gap - mm_to_pt(10.0)).abs() < 1e-6);
        s.gap_y_mm = Some(2.0);
        let l = layout_sheet(&pages(2), &s, 0).unwrap();
        let gap = l.pages[1].y - (l.pages[0].y + l.pages[0].h);
        assert!((gap - mm_to_pt(2.0)).abs() < 1e-6);
    }

    #[test]
    fn gap_list_cycles_across_columns() {
        let mut s = two_up();
        s.landscape = true;
        s.columns = 3;
        s.gap_list = "4 8".to_string();
        s.sheet_width_mm = 900.0;
        let l = layout_sheet(&pages(3), &s, 0).unwrap();
        let g1 = l.pages[1].x - (l.pages[0].x + l.pages[0].w);
        let g2 = l.pages[2].x - (l.pages[1].x + l.pages[1].w);
        assert!((g1 - mm_to_pt(4.0)).abs() < 1e-6);
        assert!((g2 - mm_to_pt(8.0)).abs() < 1e-6);
    }

    #[test]
    fn shuffle_rule_orders_pages_and_turns_and_blanks() {
        let mut s = two_up();
        s.shuffle_rule = "2* X".to_string();
        let l = layout_sheet(&pages(2), &s, 0).unwrap();
        assert_eq!(page_numbers(&l), vec![2]);
        assert_eq!(l.pages[0].rot, 180);
    }

    #[test]
    fn flip_rule_turns_every_second_piece() {
        let mut s = two_up();
        s.flip_rule = "0 1".to_string();
        let l = layout_sheet(&pages(2), &s, 0).unwrap();
        assert_eq!(l.pages[0].rot, 0);
        assert_eq!(l.pages[1].rot, 180);
    }

    #[test]
    fn rotate_pages_swaps_the_box_and_adds_90_front_270_back() {
        let mut s = two_up();
        s.rotate_pages = true;
        s.duplex = true;
        let p = pages(2);
        let front = layout_sheet(&p, &s, 0).unwrap();
        assert_eq!(front.pages[0].rot, 90);
        assert!((front.pages[0].w - A4.1).abs() < 1e-6);
        assert!((front.pages[0].h - A4.0).abs() < 1e-6);
        let back = layout_sheet(&p, &s, 1).unwrap();
        assert_eq!(back.pages[0].rot, 270);
    }

    #[test]
    fn layout_copies_repeat_the_block_across_and_down() {
        let mut s = two_up();
        s.landscape = false;
        s.columns = 1;
        s.rows = 1;
        s.layout_copies_x = 2;
        s.layout_copies_y = 1;
        s.sheet_width_mm = 500.0;
        let l = layout_sheet(&pages(1), &s, 0).unwrap();
        assert_eq!(l.pages.len(), 2);
        assert_eq!(page_numbers(&l), vec![1, 1]);
    }

    #[test]
    fn sheet_too_small_is_an_error() {
        let mut s = two_up();
        s.scale_mode = ScaleMode::FitToCell;
        s.margin_mm = 400.0;
        assert_eq!(layout_sheet(&pages(1), &s, 0).unwrap_err(), ImposeError::SheetTooSmall);
    }

    #[test]
    fn sheet_order_variants() {
        let mut s = two_up();
        s.duplex = true;
        assert_eq!(sheet_order(&s, 4), vec![0, 1, 2, 3]);
        s.sheet_order = 1;
        assert_eq!(sheet_order(&s, 4), vec![3, 2, 1, 0]);
        s.sheet_order = 2;
        assert_eq!(sheet_order(&s, 4), vec![0, 2, 1, 3]);
        s.sheet_order = 3;
        assert_eq!(sheet_order(&s, 4), vec![0, 2, 3, 1]);
    }

    #[test]
    fn fill_sheet_tries_both_orientations_and_picks_more() {
        // 330.2 x 482.6 mm sheet, 90 x 55 mm card.
        let s = Settings::default();
        let card = (mm_to_pt(90.0), mm_to_pt(55.0));
        let r = fill_sheet(card.0, card.1, &s).unwrap();
        // upright: 3 cols x 8 rows = 24; turned: 6 cols x 5 rows = 30
        assert!(r.rotated);
        assert_eq!((r.rows, r.columns, r.count), (5, 6, 30));
    }

    #[test]
    fn fill_sheet_none_when_page_is_bigger_than_sheet() {
        let s = Settings::default();
        assert_eq!(fill_sheet(mm_to_pt(2000.0), mm_to_pt(2000.0), &s), None);
    }

    #[test]
    fn percent_used_matches_the_status_bar_formula() {
        let mut s = two_up();
        s.sheet_width_mm = 330.2;
        s.sheet_height_mm = 482.6;
        let pct = percent_used(A4.0, A4.1, &s, 2).unwrap();
        // 2 x A4 on 13x19 landscape
        assert_eq!(pct, 78);
    }

    #[test]
    fn cut_stack_plain_flow_stacks_pages_in_piles() {
        let mut s = two_up();
        s.layout_mode = LayoutMode::CutStack;
        let p = pages(4);
        // 2 slots, 4 pages -> 2 sheets; slot0 holds pages 1,2 (pile), slot1 holds 3,4
        let a = layout_sheet(&p, &s, 0).unwrap();
        let b = layout_sheet(&p, &s, 1).unwrap();
        assert_eq!(page_numbers(&a), vec![1, 3]);
        assert_eq!(page_numbers(&b), vec![2, 4]);
    }

    fn grid(flow: &str, rtl: bool, btu: bool) -> Settings {
        Settings { rows: 2, columns: 2, layout_mode: LayoutMode::CutStack, cut_flow: flow.into(), cut_right_to_left: rtl, cut_bottom_to_top: btu, ..two_up() }
    }

    #[test]
    fn cut_stack_right_first_flow_numbers_across_before_deep() {
        let s = grid("RDW", false, false);
        let p = pages(8);
        assert_eq!(page_numbers(&layout_sheet(&p, &s, 0).unwrap()), vec![1, 2, 5, 6]);
        assert_eq!(page_numbers(&layout_sheet(&p, &s, 1).unwrap()), vec![3, 4, 7, 8]);
    }

    #[test]
    fn cut_stack_bottom_to_top_reverses_row_order() {
        let s = grid("DRW", false, true);
        let p = pages(8);
        assert_eq!(page_numbers(&layout_sheet(&p, &s, 0).unwrap()), vec![5, 7, 1, 3]);
        assert_eq!(page_numbers(&layout_sheet(&p, &s, 1).unwrap()), vec![6, 8, 2, 4]);
    }

    #[test]
    fn cut_stack_right_to_left_reverses_column_order() {
        let s = grid("DRW", true, false);
        let p = pages(8);
        assert_eq!(page_numbers(&layout_sheet(&p, &s, 0).unwrap()), vec![3, 1, 7, 5]);
    }
}

#[cfg(test)]
mod booklet_layout_tests {
    use super::*;

    fn a5s(n: usize) -> Vec<(f64, f64)> {
        vec![(419.5, 595.3); n]
    }

    #[test]
    fn book_page_size_fill_sheet_and_custom() {
        let a6 = (mm_to_pt(105.0), mm_to_pt(148.0));
        // as in the file: pages stay A6
        let base = booklet();
        let l0 = layout_sheet(&[a6; 4], &base, 0).unwrap();
        assert!((pt_to_mm(l0.pages[0].w) - 105.0).abs() < 0.5);
        // fill the sheet: two pages a side grow to the sheet's height
        let fill = Settings { book_page_mode: 1, ..booklet() };
        let l1 = layout_sheet(&[a6; 4], &fill, 0).unwrap();
        assert!(pt_to_mm(l1.pages[0].w) > 140.0, "got {}", pt_to_mm(l1.pages[0].w));
        assert!(pt_to_mm(l1.pages[0].h) <= 210.0 + 0.1);
        // custom
        let custom = Settings { book_page_mode: 2, book_page_mm: Some((120.0, 160.0)), ..booklet() };
        let l2 = layout_sheet(&[a6; 4], &custom, 0).unwrap();
        assert!((pt_to_mm(l2.pages[0].w) - 120.0).abs() < 0.5);
        assert!(!book_keep_ratio(&Settings { book_keep_ratio: false, ..custom.clone() }));
        // not a booklet: never applies
        let nup = Settings { book_page_mode: 1, layout_mode: LayoutMode::NUp, ..Settings::default() };
        assert!(!book_sized(&nup));
    }

    fn booklet() -> Settings {
        Settings { layout_mode: LayoutMode::SaddleStitch, sheet_width_mm: 297.0, sheet_height_mm: 210.0, landscape: true, ..Settings::default() }
    }

    fn nums(l: &SheetLayout) -> Vec<u32> {
        let mut p = l.pages.clone();
        p.sort_by(|a, b| a.x.partial_cmp(&b.x).unwrap());
        p.iter().map(|x| x.page_number).collect()
    }

    #[test]
    fn eight_page_booklet_makes_four_sheets_in_pairs() {
        let (s, p) = (booklet(), a5s(8));
        let g = sheet_geometry(p[0].0, p[0].1, &s).unwrap();
        assert_eq!(count_sheets(8, &s, g.per_sheet), 4);
        assert_eq!(nums(&layout_sheet(&p, &s, 0).unwrap()), vec![8, 1]);
        assert_eq!(nums(&layout_sheet(&p, &s, 1).unwrap()), vec![2, 7]);
        assert_eq!(nums(&layout_sheet(&p, &s, 2).unwrap()), vec![6, 3]);
        assert_eq!(nums(&layout_sheet(&p, &s, 3).unwrap()), vec![4, 5]);
    }

    #[test]
    fn sheetwise_booklet_marks_odd_sheets_as_backs() {
        let s = booklet();
        assert!(!is_back(&s, 0) && is_back(&s, 1));
        let turn = Settings { booklet_print_as: 1, ..booklet() };
        assert!(!is_back(&turn, 1));
    }

    #[test]
    fn creep_moves_inner_sheets_toward_the_spine_edge() {
        let (mut s, p) = (booklet(), a5s(8));
        let base = layout_sheet(&p, &s, 2).unwrap().pages[0].x;
        s.creep_mm = 0.5;
        let moved = layout_sheet(&p, &s, 2).unwrap().pages[0].x;
        assert!((moved - base).abs() > 0.1);
        let outer = layout_sheet(&p, &s, 0).unwrap().pages[0].x;
        s.creep_mm = 0.0;
        assert!((outer - layout_sheet(&p, &s, 0).unwrap().pages[0].x).abs() < 1e-9);
    }

    #[test]
    fn too_big_for_the_sheet_warns() {
        let s = Settings { sheet_width_mm: 210.0, sheet_height_mm: 148.0, ..booklet() };
        assert!(booklet_fit_warning(419.5, 595.3, &s).is_some());
        assert!(booklet_fit_warning(419.5, 595.3, &booklet()).is_none());
    }
}

#[cfg(test)]
mod press_tests {
    use super::*;

    #[test]
    fn press_shift_moves_front_and_mirrors_back() {
        let a4 = (595.0, 842.0);
        let mut s = Settings { rows: 1, columns: 2, landscape: true, duplex: true, ..Settings::default() };
        let base_f = layout_sheet(&[a4, a4], &s, 0).unwrap().pages[0].x;
        let base_b = layout_sheet(&[a4, a4], &s, 1).unwrap().pages[0].x;
        s.press_x_mm = 2.0;
        let f = layout_sheet(&[a4, a4], &s, 0).unwrap().pages[0].x;
        let b = layout_sheet(&[a4, a4], &s, 1).unwrap().pages[0].x;
        assert!((f - base_f - mm_to_pt(2.0)).abs() < 1e-6);
        assert!((b - base_b + mm_to_pt(2.0)).abs() < 1e-6);
        s.press_target = 1;
        let b2 = layout_sheet(&[a4, a4], &s, 1).unwrap().pages[0].x;
        assert!((b2 - base_b).abs() < 1e-6);
    }
}
