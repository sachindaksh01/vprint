//! N-up imposition: lay multiple copies of a source page out on a grid on a
//! larger sheet (e.g. 8 business cards on one A4 sheet).
//!
//! This is a from-scratch design: only the *behaviour* (grid math, gap/margin
//! handling, scale modes, sheet-growing placement) was studied from our own
//! recovered Printji binary for reference; nothing here is copied code.
//!
//! Everything is computed in millimetres. Conversion to PDF points happens at
//! render time, in whichever crate writes the PDF.

use thiserror::Error;

pub mod render;

/// How a source page is sized onto its grid cell.
#[derive(Debug, Clone, Copy, PartialEq, Eq, Default)]
pub enum ScaleMode {
    /// Scale the page to exactly fill its cell (ignoring aspect ratio).
    #[default]
    FitToCell,
    /// Keep the page at its own size; the cell is sized to match it.
    Native,
}

/// How source pages are assigned to the grid's cells.
#[derive(Debug, Clone, Copy, PartialEq, Eq, Default)]
pub enum ContentMode {
    /// Standard N-up: consecutive source pages fill consecutive cells,
    /// sheet after sheet (page 1 in the first cell, page 2 in the next,
    /// and so on, wrapping to a new sheet once one is full). This is what
    /// "N-up" means for a multi-page document.
    #[default]
    Sequential,
    /// Every source page gets its own sheet(s), repeated to fill every
    /// cell. For printing many copies of a single design (business cards,
    /// labels) rather than imposing a multi-page document.
    RepeatEachPage,
}

/// Where the filled grid sits on the sheet.
#[derive(Debug, Clone, Copy, PartialEq, Eq, Default)]
pub enum Placement {
    /// Centre the grid within the margins (default).
    #[default]
    Center,
    /// Anchor the grid to the top-left margin.
    TopLeft,
    /// Grow the sheet so it is exactly margins + grid, no leftover space.
    ShrinkSheetToFit,
}

/// Settings for one N-up layout. All lengths are millimetres.
#[derive(Debug, Clone)]
pub struct NUpSettings {
    pub sheet_width_mm: f64,
    pub sheet_height_mm: f64,
    pub landscape: bool,

    pub rows: u32,
    pub columns: u32,

    /// Uniform gap between cells, used when `column_gaps_mm` is empty.
    pub gap_mm: f64,
    /// Per-column-boundary gaps (cycled if shorter than `columns - 1`).
    /// Empty means "use `gap_mm` for every gap".
    pub column_gaps_mm: Vec<f64>,
    pub row_gap_mm: f64,

    pub margin_top_mm: f64,
    pub margin_bottom_mm: f64,
    pub margin_left_mm: f64,
    pub margin_right_mm: f64,

    pub scale_mode: ScaleMode,
    pub placement: Placement,

    /// Source page size, used directly in [`ScaleMode::Native`] and to
    /// compute the cell's aspect-matched content area in [`ScaleMode::FitToCell`].
    pub page_width_mm: f64,
    pub page_height_mm: f64,

    pub content_mode: ContentMode,
    /// Whole-job copies: in [`ContentMode::Sequential`], the source page
    /// sequence repeats this many times before being split across sheets.
    pub copies: u32,
}

impl Default for NUpSettings {
    fn default() -> Self {
        Self {
            sheet_width_mm: 210.0, // A4
            sheet_height_mm: 297.0,
            landscape: false,
            rows: 1,
            columns: 1,
            gap_mm: 0.0,
            column_gaps_mm: Vec::new(),
            row_gap_mm: 0.0,
            margin_top_mm: 0.0,
            margin_bottom_mm: 0.0,
            margin_left_mm: 0.0,
            margin_right_mm: 0.0,
            scale_mode: ScaleMode::FitToCell,
            placement: Placement::Center,
            page_width_mm: 210.0,
            page_height_mm: 297.0,
            content_mode: ContentMode::Sequential,
            copies: 1,
        }
    }
}

#[derive(Debug, Error, PartialEq)]
pub enum ImposeError {
    #[error("rows and columns must each be at least 1")]
    EmptyGrid,
    #[error(
        "sheet is too small for {rows}x{columns} cells with the given gaps and margins \
         (cell would be {width_mm:.2} x {height_mm:.2} mm)"
    )]
    SheetTooSmall {
        rows: u32,
        columns: u32,
        width_mm: f64,
        height_mm: f64,
    },
}

/// One source page placed on the sheet.
#[derive(Debug, Clone, Copy, PartialEq)]
pub struct PagePlacement {
    pub row: u32,
    pub col: u32,
    pub x_mm: f64,
    pub y_mm: f64,
    pub w_mm: f64,
    pub h_mm: f64,
}

/// The computed layout for one sheet.
#[derive(Debug, Clone, PartialEq)]
pub struct SheetLayout {
    pub sheet_width_mm: f64,
    pub sheet_height_mm: f64,
    pub cell_width_mm: f64,
    pub cell_height_mm: f64,
    pub placements: Vec<PagePlacement>,
}

/// Compute the grid layout for one N-up sheet.
///
/// Column gaps may vary (an uneven cut layout); row gaps are uniform.
/// Scaling and margins follow [`ScaleMode`] / [`Placement`].
pub fn layout(settings: &NUpSettings) -> Result<SheetLayout, ImposeError> {
    let s = settings;
    if s.rows == 0 || s.columns == 0 {
        return Err(ImposeError::EmptyGrid);
    }
    let rows = s.rows;
    let cols = s.columns;

    let (mut sheet_w, mut sheet_h) = (s.sheet_width_mm, s.sheet_height_mm);
    if s.landscape && sheet_w < sheet_h {
        std::mem::swap(&mut sheet_w, &mut sheet_h);
    }

    let col_gaps = column_gaps(s, cols);
    let total_col_gap: f64 = col_gaps.iter().sum();
    let total_row_gap = s.row_gap_mm * (rows.saturating_sub(1)) as f64;

    let available_w = sheet_w - s.margin_left_mm - s.margin_right_mm - total_col_gap;
    let available_h = sheet_h - s.margin_top_mm - s.margin_bottom_mm - total_row_gap;

    let (cell_w, cell_h) = match s.scale_mode {
        ScaleMode::FitToCell => (available_w / cols as f64, available_h / rows as f64),
        ScaleMode::Native => (s.page_width_mm, s.page_height_mm),
    };

    if cell_w <= 0.0 || cell_h <= 0.0 {
        return Err(ImposeError::SheetTooSmall {
            rows,
            columns: cols,
            width_mm: cell_w,
            height_mm: cell_h,
        });
    }

    // Column left-edges, relative to the grid's own origin (x grows right).
    let mut col_x = vec![0.0f64; cols as usize];
    for i in 1..cols as usize {
        col_x[i] = col_x[i - 1] + cell_w + col_gaps[i - 1];
    }
    // Row bottom-edges, relative to the grid's own origin. PDF/sheet space
    // has y growing *upward* from the bottom, but row 0 must be the
    // top-most row (reading order: row 0 is page 1, which belongs at the
    // top of the sheet) — so row 0 gets the *largest* y, built by walking
    // from the last (bottom) row upward.
    let mut row_y = vec![0.0f64; rows as usize];
    for i in (0..rows as usize - 1).rev() {
        row_y[i] = row_y[i + 1] + cell_h + s.row_gap_mm;
    }

    let grid_w = col_x[cols as usize - 1] + cell_w;
    let grid_h = row_y[0] + cell_h;

    let (origin_x, origin_y, out_sheet_w, out_sheet_h) = match s.placement {
        Placement::TopLeft => (
            s.margin_left_mm,
            sheet_h - s.margin_top_mm - grid_h,
            sheet_w,
            sheet_h,
        ),
        Placement::ShrinkSheetToFit => (
            s.margin_left_mm,
            s.margin_bottom_mm,
            grid_w + s.margin_left_mm + s.margin_right_mm,
            grid_h + s.margin_top_mm + s.margin_bottom_mm,
        ),
        Placement::Center => (
            s.margin_left_mm + (available_w - grid_w) / 2.0,
            s.margin_bottom_mm + (available_h - grid_h) / 2.0,
            sheet_w,
            sheet_h,
        ),
    };

    let mut placements = Vec::with_capacity((rows * cols) as usize);
    for r in 0..rows {
        for c in 0..cols {
            placements.push(PagePlacement {
                row: r,
                col: c,
                x_mm: origin_x + col_x[c as usize],
                y_mm: origin_y + row_y[r as usize],
                w_mm: cell_w,
                h_mm: cell_h,
            });
        }
    }

    Ok(SheetLayout {
        sheet_width_mm: out_sheet_w,
        sheet_height_mm: out_sheet_h,
        cell_width_mm: cell_w,
        cell_height_mm: cell_h,
        placements,
    })
}

/// Works out the rows x columns that fit the most copies of
/// `page_width_mm` x `page_height_mm` onto the sheet, given its margins and
/// gap ("Fill sheet — best fit"). When `allow_rotate` is true, also tries
/// the page turned 90 degrees and returns whichever orientation fits more
/// cells; the returned `bool` says whether that was the rotated one.
/// Returns `None` if not even one cell fits.
pub fn best_fit(settings: &NUpSettings, allow_rotate: bool) -> Option<(u32, u32, bool)> {
    let s = settings;
    let (mut sheet_w, mut sheet_h) = (s.sheet_width_mm, s.sheet_height_mm);
    if s.landscape && sheet_w < sheet_h {
        std::mem::swap(&mut sheet_w, &mut sheet_h);
    }
    let avail_w = sheet_w - s.margin_left_mm - s.margin_right_mm;
    let avail_h = sheet_h - s.margin_top_mm - s.margin_bottom_mm;
    if avail_w <= 0.0 || avail_h <= 0.0 {
        return None;
    }

    let fit = |page_w: f64, page_h: f64| -> Option<(u32, u32)> {
        if page_w <= 0.0 || page_h <= 0.0 {
            return None;
        }
        let cols = ((avail_w + s.gap_mm) / (page_w + s.gap_mm)).floor();
        let rows = ((avail_h + s.row_gap_mm) / (page_h + s.row_gap_mm)).floor();
        if cols < 1.0 || rows < 1.0 {
            None
        } else {
            Some((rows as u32, cols as u32))
        }
    };

    let normal = fit(s.page_width_mm, s.page_height_mm).map(|(r, c)| (r, c, false));
    let rotated = if allow_rotate {
        fit(s.page_height_mm, s.page_width_mm).map(|(r, c)| (r, c, true))
    } else {
        None
    };

    match (normal, rotated) {
        (Some(n), Some(r)) => Some(if r.0 * r.1 > n.0 * n.1 { r } else { n }),
        (Some(n), None) => Some(n),
        (None, Some(r)) => Some(r),
        (None, None) => None,
    }
}

/// Works out which source page (1-based) goes in each cell of each sheet,
/// for `page_count` source pages and `cells_per_sheet` cells. Shared by the
/// real PDF renderer and by a UI preview that wants the same plan without
/// touching a PDF. `None` means an empty cell (the tail of the last sheet).
pub fn plan_sheets(
    page_count: u32,
    cells_per_sheet: u32,
    content_mode: ContentMode,
    copies: u32,
) -> Vec<Vec<Option<u32>>> {
    let cells_per_sheet = cells_per_sheet.max(1) as usize;
    if page_count == 0 {
        return Vec::new();
    }

    match content_mode {
        ContentMode::RepeatEachPage => (1..=page_count)
            .map(|page| vec![Some(page); cells_per_sheet])
            .collect(),
        ContentMode::Sequential => {
            let copies = copies.max(1);
            let mut sequence = Vec::with_capacity(page_count as usize * copies as usize);
            for _ in 0..copies {
                sequence.extend(1..=page_count);
            }
            sequence
                .chunks(cells_per_sheet)
                .map(|chunk| {
                    let mut cells: Vec<Option<u32>> = chunk.iter().map(|&p| Some(p)).collect();
                    cells.resize(cells_per_sheet, None);
                    cells
                })
                .collect()
        }
    }
}

fn column_gaps(s: &NUpSettings, cols: u32) -> Vec<f64> {
    let n = cols.saturating_sub(1) as usize;
    if s.column_gaps_mm.is_empty() {
        vec![s.gap_mm; n]
    } else {
        (0..n)
            .map(|i| s.column_gaps_mm[i % s.column_gaps_mm.len()])
            .collect()
    }
}

/// How many sheets are needed to place `page_count` source pages at
/// `copies` copies each, `per_sheet` pages per sheet (rows * columns),
/// doubling up for duplex (two logical sides share one physical sheet).
pub fn sheets_needed(page_count: u32, per_sheet: u32, copies: u32, duplex: bool) -> u32 {
    let per_sheet = per_sheet.max(1);
    let copies = copies.max(1);
    if page_count == 0 {
        return 1;
    }
    if !duplex {
        return (page_count * copies).div_ceil(per_sheet).max(1);
    }
    let sides = page_count.div_ceil(2); // front+back pairs
    let logical_sheets = (sides * copies).div_ceil(per_sheet).max(1);
    // round up to an even number of physical sheet-sides (front, back)
    logical_sheets.div_ceil(2) * 2
}

#[cfg(test)]
#[allow(clippy::unwrap_used)]
mod tests {
    use super::*;

    fn cards(rows: u32, columns: u32) -> NUpSettings {
        NUpSettings {
            sheet_width_mm: 210.0,
            sheet_height_mm: 297.0,
            rows,
            columns,
            gap_mm: 3.0,
            row_gap_mm: 3.0,
            margin_top_mm: 10.0,
            margin_bottom_mm: 10.0,
            margin_left_mm: 10.0,
            margin_right_mm: 10.0,
            page_width_mm: 90.0,
            page_height_mm: 55.0,
            ..Default::default()
        }
    }

    #[test]
    fn simple_grid_fills_available_area() {
        let s = cards(4, 2);
        let out = layout(&s).unwrap();
        assert_eq!(out.placements.len(), 8);
        // available width = 210 - 20 - 3 = 187, / 2 = 93.5
        assert!((out.cell_width_mm - 93.5).abs() < 1e-9);
        // available height = 297 - 20 - 3*3 = 268, / 4 = 67.0
        assert!((out.cell_height_mm - 67.0).abs() < 1e-9);
    }

    #[test]
    fn centered_grid_is_centered() {
        let s = cards(1, 1);
        let out = layout(&s).unwrap();
        let p = out.placements[0];
        // one cell fills the whole available area, so it sits exactly at the margin
        assert!((p.x_mm - 10.0).abs() < 1e-6);
        assert!((p.y_mm - 10.0).abs() < 1e-6);
    }

    #[test]
    fn landscape_swaps_sheet_dimensions() {
        let mut s = cards(1, 1);
        s.landscape = true;
        let out = layout(&s).unwrap();
        assert_eq!(out.sheet_width_mm, 297.0);
        assert_eq!(out.sheet_height_mm, 210.0);
    }

    #[test]
    fn top_left_placement_ignores_centering() {
        let mut s = cards(2, 2);
        s.placement = Placement::TopLeft;
        let out = layout(&s).unwrap();
        // Row 0 is the top row: its cell sits at the top margin, not the
        // bottom, even though PDF y grows upward from the sheet's bottom.
        let first = out
            .placements
            .iter()
            .find(|p| p.row == 0 && p.col == 0)
            .unwrap();
        assert!((first.x_mm - 10.0).abs() < 1e-6);
        let expected_y = s.sheet_height_mm - s.margin_top_mm - out.cell_height_mm;
        assert!((first.y_mm - expected_y).abs() < 1e-6);

        // The bottom row (highest row index) sits just above the bottom margin.
        let last_row = s.rows - 1;
        let bottom = out
            .placements
            .iter()
            .find(|p| p.row == last_row && p.col == 0)
            .unwrap();
        assert!((bottom.y_mm - s.margin_bottom_mm).abs() < 1e-6);
    }

    #[test]
    fn row_zero_is_the_top_row_not_the_bottom() {
        // With 4 rows, row 0's cell must sit strictly above row 3's.
        let s = cards(4, 2);
        let out = layout(&s).unwrap();
        let y = |r: u32| out.placements.iter().find(|p| p.row == r).unwrap().y_mm;
        assert!(y(0) > y(1));
        assert!(y(1) > y(2));
        assert!(y(2) > y(3));
    }

    #[test]
    fn shrink_sheet_to_fit_grows_with_content() {
        let mut s = cards(2, 2);
        s.placement = Placement::ShrinkSheetToFit;
        let out = layout(&s).unwrap();
        let expected_w = out.cell_width_mm * 2.0 + s.gap_mm + s.margin_left_mm + s.margin_right_mm;
        assert!((out.sheet_width_mm - expected_w).abs() < 1e-6);
    }

    #[test]
    fn native_scale_keeps_page_size() {
        let mut s = cards(1, 1);
        s.scale_mode = ScaleMode::Native;
        let out = layout(&s).unwrap();
        assert_eq!(out.cell_width_mm, 90.0);
        assert_eq!(out.cell_height_mm, 55.0);
    }

    #[test]
    fn too_many_cells_errors_instead_of_negative_size() {
        let s = cards(100, 100);
        assert!(matches!(layout(&s), Err(ImposeError::SheetTooSmall { .. })));
    }

    #[test]
    fn zero_rows_or_columns_errors() {
        let mut s = cards(0, 2);
        assert_eq!(layout(&s), Err(ImposeError::EmptyGrid));
        s.rows = 2;
        s.columns = 0;
        assert_eq!(layout(&s), Err(ImposeError::EmptyGrid));
    }

    #[test]
    fn per_column_gaps_cycle() {
        let mut s = cards(1, 3);
        s.column_gaps_mm = vec![2.0, 5.0];
        let out = layout(&s).unwrap();
        let by_col = |c: u32| out.placements.iter().find(|p| p.col == c).unwrap();
        let gap0 = by_col(1).x_mm - (by_col(0).x_mm + out.cell_width_mm);
        let gap1 = by_col(2).x_mm - (by_col(1).x_mm + out.cell_width_mm);
        assert!((gap0 - 2.0).abs() < 1e-6);
        assert!((gap1 - 5.0).abs() < 1e-6);
    }

    #[test]
    fn sheets_needed_simplex() {
        assert_eq!(sheets_needed(10, 4, 1, false), 3); // ceil(10/4)
        assert_eq!(sheets_needed(8, 4, 1, false), 2);
        assert_eq!(sheets_needed(0, 4, 1, false), 1);
    }

    #[test]
    fn sheets_needed_with_copies() {
        assert_eq!(sheets_needed(1, 4, 24, false), 6); // 24 copies of 1 page, 4-up
    }

    #[test]
    fn sheets_needed_duplex_rounds_to_even() {
        // 3 pages duplex -> 2 sides (page1+2, page3+blank), 1-up -> 2 sheet-sides -> stays 2
        assert_eq!(sheets_needed(3, 1, 1, true), 2);
    }

    #[test]
    fn best_fit_packs_more_than_a_guessed_grid() {
        // A4 (210x297mm), 10mm margins, 3mm gap, 90x55mm card.
        let s = cards(1, 1);
        let (rows, cols, rotated) = best_fit(&s, false).unwrap();
        // available 190x277mm; cols = floor((190+3)/(90+3)) = 2, rows = floor((277+3)/(55+3)) = 4
        assert_eq!((rows, cols), (4, 2));
        assert!(!rotated);
    }

    #[test]
    fn best_fit_tries_rotation_when_allowed() {
        let mut s = cards(1, 1);
        // Too wide to fit upright (avail width is 190mm), but fits turned.
        s.page_width_mm = 200.0;
        s.page_height_mm = 50.0;
        assert_eq!(best_fit(&s, false), None);
        let (rows, cols, rotated) = best_fit(&s, true).unwrap();
        assert!(rotated);
        assert_eq!((rows, cols), (1, 3));
    }

    #[test]
    fn plan_sheets_sequential_wraps_to_new_sheets() {
        let plan = plan_sheets(6, 4, ContentMode::Sequential, 1);
        assert_eq!(plan.len(), 2);
        assert_eq!(plan[0], vec![Some(1), Some(2), Some(3), Some(4)]);
        assert_eq!(plan[1], vec![Some(5), Some(6), None, None]);
    }

    #[test]
    fn plan_sheets_sequential_repeats_for_copies() {
        let plan = plan_sheets(2, 4, ContentMode::Sequential, 3);
        // 2 pages x 3 copies = 6 "slots" -> ceil(6/4) = 2 sheets
        assert_eq!(plan.len(), 2);
        assert_eq!(plan[0], vec![Some(1), Some(2), Some(1), Some(2)]);
        assert_eq!(plan[1], vec![Some(1), Some(2), None, None]);
    }

    #[test]
    fn plan_sheets_repeat_each_page_gives_each_page_its_own_sheet() {
        let plan = plan_sheets(3, 4, ContentMode::RepeatEachPage, 1);
        assert_eq!(plan.len(), 3);
        assert_eq!(plan[0], vec![Some(1); 4]);
        assert_eq!(plan[2], vec![Some(3); 4]);
    }

    #[test]
    fn best_fit_none_when_page_too_big() {
        let mut s = cards(1, 1);
        s.page_width_mm = 1000.0;
        assert_eq!(best_fit(&s, false), None);
    }
}
