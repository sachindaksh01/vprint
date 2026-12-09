//! Booklet imposition, ported from the original `Folding` and `BookletPlan`:
//! which page goes in which cell of a folded sheet, how many sheets and
//! signatures a page count needs, and how creep shifts the pages.

use serde::Serialize;

use super::{Settings, mm_to_pt};

#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub struct Face {
    pub page: i32,
    pub rot: i32,
    pub spine_dir: i32,
}

#[derive(Debug, Clone)]
pub struct Scheme {
    pub up: i32,
    pub cols: usize,
    pub rows: usize,
    pub front: Vec<Face>,
    pub back: Vec<Face>,
    pub steps: Vec<String>,
}

impl Scheme {
    pub fn per_sheet(&self) -> i32 {
        self.up * 2
    }

    pub fn at(&self, back: bool, c: usize, r: usize) -> Face {
        (if back { &self.back } else { &self.front })[r * self.cols + c]
    }
}

struct Cell {
    c: usize,
    r: usize,
    layer: i32,
    x: f64,
    y: f64,
    a: i32,
    d: i32,
}

/// `Folding.For`: pages-up per side snaps to 2, 4, 8, 16 or 32.
pub fn scheme_for(up: i32) -> Scheme {
    let up = match up {
        i32::MIN..=3 => 2,
        4..=7 => 4,
        8..=15 => 8,
        16..=31 => 16,
        _ => 32,
    };
    match up {
        32 => simulate(32, 8, 4, &["L>R", "T>B", "L>R", "T>B", "L>R"]),
        16 => simulate(16, 4, 4, &["T>B", "L>R", "T>B", "L>R"]),
        8 => simulate(8, 4, 2, &["L>R", "T>B", "L>R"]),
        4 => simulate(4, 2, 2, &["T>B", "L>R"]),
        _ => simulate(2, 2, 1, &["L>R"]),
    }
}

fn simulate(up: i32, cols: usize, rows: usize, folds: &[&str]) -> Scheme {
    let mut cells: Vec<Cell> = (0..rows)
        .flat_map(|r| (0..cols).map(move |c| Cell { c, r, layer: 0, x: c as f64 + 0.5, y: r as f64 + 0.5, a: 1, d: 1 }))
        .collect();
    for f in folds {
        let min_x = cells.iter().map(|v| v.x).fold(f64::MAX, f64::min) - 0.5;
        let max_x = cells.iter().map(|v| v.x).fold(f64::MIN, f64::max) + 0.5;
        let min_y = cells.iter().map(|v| v.y).fold(f64::MAX, f64::min) - 0.5;
        let max_y = cells.iter().map(|v| v.y).fold(f64::MIN, f64::max) + 0.5;
        let top = cells.iter().map(|v| v.layer).max().unwrap_or(0);
        for v in &mut cells {
            if *f == "L>R" && v.x < (min_x + max_x) / 2.0 {
                v.x = min_x + max_x - v.x;
                v.a = -v.a;
                v.layer = top + 1 + (top - v.layer);
            } else if *f == "T>B" && v.y < (min_y + max_y) / 2.0 {
                v.y = min_y + max_y - v.y;
                v.d = -v.d;
                v.layer = top + 1 + (top - v.layer);
            }
        }
    }
    let blank = Face { page: 0, rot: 0, spine_dir: 0 };
    let mut front = vec![blank; cols * rows];
    let mut back = vec![blank; cols * rows];
    let mut order: Vec<&Cell> = cells.iter().collect();
    order.sort_by_key(|v| std::cmp::Reverse(v.layer)); // stable, like OrderByDescending
    for (n, v) in order.iter().enumerate() {
        let rot = if v.d != 1 { 180 } else { 0 };
        let same = v.a * v.d > 0;
        let (spine, a) = (-v.a, v.a);
        let i = v.r * cols + v.c;
        let n = n as i32;
        if same {
            front[i] = Face { page: 2 * n + 1, rot, spine_dir: spine };
            back[i] = Face { page: 2 * n + 2, rot, spine_dir: a };
        } else {
            back[i] = Face { page: 2 * n + 1, rot, spine_dir: a };
            front[i] = Face { page: 2 * n + 2, rot, spine_dir: spine };
        }
    }
    let mut mirrored = vec![blank; cols * rows];
    for r in 0..rows {
        for c in 0..cols {
            mirrored[r * cols + c] = back[r * cols + (cols - 1 - c)];
        }
    }
    let has_one = front.iter().any(|f| f.page == 1);
    let (front, back) = if has_one { (front, mirrored) } else { (mirrored, front) };
    let mut steps = vec!["lay the sheet front side down".to_string()];
    steps.extend(folds.iter().map(|f| if *f == "L>R" { "fold left over right" } else { "fold the top half down" }.to_string()));
    Scheme { up, cols, rows, front, back, steps }
}

/// One physical sheet: (signature, index within it, sheets in it, pages in the signature, first slot).
#[derive(Debug, Clone, Copy)]
pub struct SheetInfo {
    pub group: usize,
    pub k: usize,
    pub n: usize,
    pub size: usize,
    pub start: usize,
}

#[derive(Debug, Clone)]
pub struct Plan {
    pub scheme: Scheme,
    pub page_count: usize,
    pub per_sheet: usize,
    pub sig_sheets: usize,
    pub sig_pages: usize,
    pub signatures: usize,
    pub padded: usize,
    pub blanks_in_middle: bool,
    pub right_to_left: bool,
    pub sheets: Vec<SheetInfo>,
}

#[derive(Debug, Clone, Copy)]
pub struct CellInfo {
    pub page: usize,
    pub rot: i32,
    pub spine_dir: i32,
    pub depth: usize,
    pub of: usize,
    pub signature: usize,
}

impl Plan {
    pub fn for_pages(page_count: usize, s: &Settings) -> Plan {
        let scheme = scheme_for(s.booklet_up);
        let n = page_count.max(1);
        let per_sheet = scheme.per_sheet() as usize;
        let (sig_sheets, sig_pages, signatures, padded);
        if !s.perfect_bound {
            sig_sheets = n.div_ceil(per_sheet);
            sig_pages = sig_sheets * per_sheet;
            signatures = 1;
            padded = sig_pages;
        } else {
            sig_sheets = s.sheets_per_signature.max(1) as usize;
            sig_pages = sig_sheets * per_sheet;
            signatures = n.div_ceil(sig_pages);
            let last = n - (signatures - 1) * sig_pages;
            padded = if s.even_signatures { signatures * sig_pages } else { (signatures - 1) * sig_pages + last.div_ceil(per_sheet) * per_sheet };
        }
        let mut p = Plan {
            scheme,
            page_count: n,
            per_sheet,
            sig_sheets,
            sig_pages,
            signatures,
            padded,
            blanks_in_middle: s.blanks_in_middle,
            right_to_left: s.right_to_left,
            sheets: vec![],
        };
        for i in 0..signatures {
            let start = i * sig_pages;
            let size = sig_pages.min(padded - start);
            let count = size / per_sheet;
            for j in 0..count {
                p.sheets.push(SheetInfo { group: i, k: j, n: count, size, start });
            }
        }
        let half = per_sheet / 2;
        let blank = |p: &Plan, sh: &SheetInfo| {
            (1..=half).all(|k| p.real(sh.start + sh.k * half + k) == 0 && p.real(sh.start + sh.size - (sh.k + 1) * half + k) == 0)
        };
        if p.sheets.len() > 1 && p.sheets.iter().any(|sh| blank(&p, sh)) {
            let mut kept: Vec<SheetInfo> = p.sheets.iter().copied().filter(|sh| !blank(&p, sh)).collect();
            if kept.is_empty() {
                kept.push(p.sheets[0]);
            }
            let counts: Vec<usize> = kept.iter().map(|sh| kept.iter().filter(|o| o.group == sh.group).count()).collect();
            p.sheets = kept.iter().zip(counts).map(|(sh, n)| SheetInfo { n, ..*sh }).collect();
        }
        p
    }

    pub fn blanks(&self) -> usize {
        self.padded - self.page_count
    }

    pub fn physical(&self) -> usize {
        self.sheets.len()
    }

    /// The real page number in a padded slot, or 0 for a blank.
    pub fn real(&self, slot: usize) -> usize {
        if !self.blanks_in_middle || self.blanks() == 0 {
            return if slot > self.page_count { 0 } else { slot };
        }
        let before = (self.signatures - 1) * self.sig_pages;
        let last_size = self.padded - before;
        let last_pages = self.page_count - before;
        let first_half = last_pages.div_ceil(2);
        if slot <= before {
            return slot;
        }
        let n = slot - before;
        if n <= first_half {
            return before + n;
        }
        let second_half = last_pages - first_half;
        if n > last_size - second_half {
            return before + first_half + (n - (last_size - second_half));
        }
        0
    }

    pub fn cell(&self, sheet: usize, back: bool, c: usize, r: usize) -> CellInfo {
        let sh = self.sheets[sheet.min(self.sheets.len() - 1)];
        let cols = self.scheme.cols;
        let c2 = if self.right_to_left { cols - 1 - c } else { c };
        let face = self.scheme.at(back, c2, r);
        let half = (self.per_sheet / 2) as i32;
        let k = sh.k as i32;
        let slot = if face.page <= half {
            k * half + face.page
        } else {
            sh.size as i32 - (k + 1) * half + (face.page - half)
        };
        CellInfo {
            page: self.real(sh.start + slot as usize),
            rot: face.rot,
            spine_dir: if self.right_to_left { -face.spine_dir } else { face.spine_dir },
            depth: sh.k,
            of: sh.n,
            signature: sh.group,
        }
    }

    /// `(left column, row)` where page 1 and the last page meet across the spine.
    pub fn outside_spine(&self) -> Option<(usize, usize)> {
        let sc = &self.scheme;
        for i in 0..sc.rows {
            for j in 0..sc.cols.saturating_sub(1) {
                let a = if self.right_to_left { sc.cols - 1 - j } else { j };
                let b = if self.right_to_left { sc.cols - 2 - j } else { j + 1 };
                let (p1, p2) = (sc.at(false, a, i).page, sc.at(false, b, i).page);
                let n = self.per_sheet as i32;
                if (p1 == 1 && p2 == n) || (p1 == n && p2 == 1) {
                    return Some((j, i));
                }
            }
        }
        None
    }

    pub fn fold_words(&self) -> String {
        self.scheme.steps.join(", then ")
    }
}

/// `CreepShiftPt`: how far a sheet's pages slide toward/away from the spine.
pub fn creep_shift_pt(s: &Settings, depth: usize, of: usize) -> f64 {
    if of <= 1 {
        return 0.0;
    }
    let total = if s.creep_total_mm > 0.0 { s.creep_total_mm } else { s.creep_mm * (of - 1) as f64 };
    if total <= 0.0 {
        return 0.0;
    }
    let at = if s.creep_total_mm > 0.0 { total * depth as f64 / (of - 1) as f64 } else { s.creep_mm * depth as f64 };
    mm_to_pt(match s.creep_mode {
        1 => -(total - at),
        2 => at - total / 2.0,
        _ => at,
    })
}

#[derive(Debug, Clone, Serialize)]
#[serde(rename_all = "camelCase")]
pub struct Summary {
    pub padded: usize,
    pub blanks: usize,
    pub physical: usize,
    pub signatures: usize,
    pub sig_sheets: usize,
    pub per_sheet: usize,
    pub folds: String,
    pub plates: usize,
}

pub fn summary(page_count: usize, s: &Settings) -> Summary {
    let p = Plan::for_pages(page_count, s);
    Summary {
        padded: p.padded,
        blanks: p.blanks(),
        physical: p.physical(),
        signatures: p.signatures,
        sig_sheets: p.sig_sheets,
        per_sheet: p.per_sheet,
        folds: p.fold_words(),
        plates: p.physical() * if s.booklet_print_as != 0 { 1 } else { 2 },
    }
}

#[cfg(test)]
mod tests {
    use super::*;

    fn pages_front(sc: &Scheme) -> Vec<i32> {
        sc.front.iter().map(|f| f.page).collect()
    }

    #[test]
    fn two_up_scheme_puts_last_beside_first() {
        let sc = scheme_for(2);
        assert_eq!((sc.cols, sc.rows, sc.per_sheet()), (2, 1, 4));
        // front: last page on the left, page 1 on the right (a saddle-stitched sheet)
        assert_eq!(pages_front(&sc), vec![4, 1]);
        assert_eq!(sc.back.iter().map(|f| f.page).collect::<Vec<_>>(), vec![2, 3]);
    }

    #[test]
    fn up_snaps_to_known_sizes() {
        assert_eq!(scheme_for(0).up, 2);
        assert_eq!(scheme_for(5).up, 4);
        assert_eq!(scheme_for(12).up, 8);
        assert_eq!(scheme_for(20).up, 16);
        assert_eq!(scheme_for(99).up, 32);
    }

    #[test]
    fn every_page_of_a_sheet_appears_once() {
        for up in [2, 4, 8, 16, 32] {
            let sc = scheme_for(up);
            let mut all: Vec<i32> = sc.front.iter().chain(sc.back.iter()).map(|f| f.page).collect();
            all.sort();
            assert_eq!(all, (1..=up * 2).collect::<Vec<_>>(), "up {up}");
        }
    }

    #[test]
    fn eight_page_saddle_stitch_two_up_nests_two_sheets() {
        let s = Settings { booklet_up: 2, ..Settings::default() };
        let p = Plan::for_pages(8, &s);
        assert_eq!((p.physical(), p.padded, p.blanks()), (2, 8, 0));
        // outer sheet: front 8 | 1, back 2 | 7 ; inner sheet: front 6 | 3, back 4 | 5
        let f = |sheet, back, c| p.cell(sheet, back, c, 0).page;
        assert_eq!((f(0, false, 0), f(0, false, 1)), (8, 1));
        assert_eq!((f(0, true, 0), f(0, true, 1)), (2, 7));
        assert_eq!((f(1, false, 0), f(1, false, 1)), (6, 3));
        assert_eq!((f(1, true, 0), f(1, true, 1)), (4, 5));
    }

    #[test]
    fn page_counts_are_padded_with_blanks_at_the_end() {
        let s = Settings { booklet_up: 2, ..Settings::default() };
        let p = Plan::for_pages(6, &s);
        assert_eq!((p.padded, p.blanks()), (8, 2));
        // the outer sheet's front would hold page 8 -> blank
        assert_eq!(p.cell(0, false, 0, 0).page, 0);
    }

    #[test]
    fn perfect_bound_splits_into_signatures() {
        let s = Settings { booklet_up: 2, perfect_bound: true, sheets_per_signature: 2, ..Settings::default() };
        let p = Plan::for_pages(20, &s);
        // 8 pages per signature -> 3 signatures, 24 padded
        assert_eq!((p.signatures, p.padded, p.physical()), (3, 24, 6));
    }

    #[test]
    fn creep_grows_toward_the_inside() {
        let s = Settings { creep_mm: 0.2, ..Settings::default() };
        assert_eq!(creep_shift_pt(&s, 0, 4), 0.0);
        assert!((creep_shift_pt(&s, 3, 4) - mm_to_pt(0.6)).abs() < 1e-9);
        assert_eq!(creep_shift_pt(&s, 1, 1), 0.0);
    }
}
