//! Gang up: different designs share one sheet, each with its own quantity.
//! A port of `GangRun` (guillotine packing, biggest piece first, best-fit
//! free rectangle) — every piece is a straight-cut rectangle.

use std::collections::BTreeMap;

use serde::Serialize;

use super::{ImposeError, PT_PER_MM, PlacedPage, Settings, SheetLayout, marks, mm_to_pt, pt_to_mm};

const EPS: f64 = 1e-6;

#[derive(Debug, Clone, Copy)]
pub struct GangInput {
    pub id: usize,
    pub w: f64,
    pub h: f64,
    pub qty: i32,
    pub can_rotate: bool,
}

#[derive(Debug, Clone, Copy, PartialEq)]
pub struct GangPlacement {
    pub id: usize,
    pub x: f64,
    pub y: f64,
    pub w: f64,
    pub h: f64,
    pub rotation: i32,
}

#[derive(Debug, Clone, Default)]
pub struct SheetResult {
    pub placements: Vec<GangPlacement>,
    pub placed: BTreeMap<usize, i32>,
    pub overflow: BTreeMap<usize, i32>,
    /// How many sheets the whole order needs (auto mode).
    pub run_length: i32,
    pub sheet_counts: BTreeMap<usize, i32>,
}

#[derive(Debug, Clone, Copy)]
struct FRect {
    x: f64,
    y: f64,
    w: f64,
    h: f64,
}

pub fn pack_one_sheet(items: &[GangInput], sheet_w: f64, sheet_h: f64, gap: f64, margin: f64, allow_rotate: bool, corner: f64) -> SheetResult {
    if corner > margin + EPS {
        let a = vec![
            FRect { x: margin, y: corner, w: sheet_w - 2.0 * margin, h: sheet_h - 2.0 * corner },
            FRect { x: corner, y: margin, w: sheet_w - 2.0 * corner, h: corner - margin - gap },
            FRect { x: corner, y: sheet_h - corner + gap, w: sheet_w - 2.0 * corner, h: corner - margin - gap },
        ];
        let b = vec![
            FRect { x: corner, y: margin, w: sheet_w - 2.0 * corner, h: sheet_h - 2.0 * margin },
            FRect { x: margin, y: corner, w: corner - margin - gap, h: sheet_h - 2.0 * corner },
            FRect { x: sheet_w - corner + gap, y: corner, w: corner - margin - gap, h: sheet_h - 2.0 * corner },
        ];
        let ra = pack_into(items, a, gap, allow_rotate);
        let rb = pack_into(items, b, gap, allow_rotate);
        return if rb.placements.len() <= ra.placements.len() { ra } else { rb };
    }
    let w = (sheet_w - 2.0 * margin).max(0.0);
    let h = (sheet_h - 2.0 * margin).max(0.0);
    pack_into(items, vec![FRect { x: margin, y: margin, w, h }], gap, allow_rotate)
}

fn pack_into(items: &[GangInput], start: Vec<FRect>, gap: f64, allow_rotate: bool) -> SheetResult {
    let mut r = SheetResult { run_length: 1, ..Default::default() };
    for it in items {
        r.placed.insert(it.id, 0);
        r.overflow.insert(it.id, it.qty.max(0));
    }
    let mut list: Vec<(usize, f64, f64, bool)> = Vec::new();
    for it in items {
        for _ in 0..it.qty.max(0) {
            list.push((it.id, it.w, it.h, it.can_rotate));
        }
    }
    // stable, biggest area first
    list.sort_by(|a, b| (b.1 * b.2).partial_cmp(&(a.1 * a.2)).unwrap_or(std::cmp::Ordering::Equal));
    let mut free: Vec<FRect> = start.into_iter().filter(|f| f.w > EPS && f.h > EPS).collect();
    for (id, w, h, can) in list {
        if try_place(&mut r.placements, &mut free, id, w, h, gap, allow_rotate && can) {
            *r.placed.entry(id).or_insert(0) += 1;
            *r.overflow.entry(id).or_insert(0) -= 1;
        }
    }
    for it in items {
        r.sheet_counts.insert(it.id, r.placed[&it.id]);
    }
    r
}

fn try_place(placements: &mut Vec<GangPlacement>, free: &mut Vec<FRect>, id: usize, w: f64, h: f64, gap: f64, allow_rotate: bool) -> bool {
    let mut best: Option<usize> = None;
    let mut best_area = f64::MAX;
    let mut rotated = false;
    for (i, f) in free.iter().enumerate() {
        if w <= f.w + EPS && h <= f.h + EPS && f.w * f.h < best_area {
            best_area = f.w * f.h;
            best = Some(i);
            rotated = false;
        }
        if allow_rotate && h <= f.w + EPS && w <= f.h + EPS && f.w * f.h < best_area {
            best_area = f.w * f.h;
            best = Some(i);
            rotated = true;
        }
    }
    let Some(i) = best else { return false };
    let f = free.remove(i);
    let (pw, ph) = if rotated { (h, w) } else { (w, h) };
    placements.push(GangPlacement { id, x: f.x, y: f.y, w: pw, h: ph, rotation: if rotated { 90 } else { 0 } });
    let (dw, dh) = (f.w - pw, f.h - ph);
    let (a, b) = if dw <= dh {
        (
            FRect { x: f.x + pw + gap, y: f.y, w: f.w - pw - gap, h: ph },
            FRect { x: f.x, y: f.y + ph + gap, w: f.w, h: f.h - ph - gap },
        )
    } else {
        (
            FRect { x: f.x + pw + gap, y: f.y, w: f.w - pw - gap, h: f.h },
            FRect { x: f.x, y: f.y + ph + gap, w: pw, h: f.h - ph - gap },
        )
    };
    for r in [a, b] {
        if r.w > EPS && r.h > EPS {
            free.push(r);
        }
    }
    true
}

fn all_fit(counts: &BTreeMap<usize, i32>, input: &[GangInput], sw: f64, sh: f64, gap: f64, margin: f64, rot: bool, corner: f64) -> bool {
    let total: i32 = counts.values().sum();
    let items: Vec<GangInput> = input
        .iter()
        .filter(|d| counts[&d.id] > 0)
        .map(|d| GangInput { qty: counts[&d.id], ..*d })
        .collect();
    pack_one_sheet(&items, sw, sh, gap, margin, rot, corner).placements.len() as i32 == total
}

/// Auto mode: grow the counts of the design that is furthest behind its
/// wanted quantity until the sheet is full; `run_length` is how many sheets
/// the whole order then needs.
pub fn optimize_one_sheet(demand: &[GangInput], sw: f64, sh: f64, gap: f64, margin: f64, rot: bool, corner: f64) -> SheetResult {
    let want: BTreeMap<usize, i32> = demand.iter().map(|d| (d.id, d.qty.max(1))).collect();
    let mut counts: BTreeMap<usize, i32> = demand.iter().map(|d| (d.id, 0)).collect();
    loop {
        let mut order: Vec<usize> = demand.iter().map(|d| d.id).collect();
        let ratio = |id: usize| if counts[&id] != 0 { f64::from(want[&id]) / f64::from(counts[&id]) } else { f64::MAX };
        order.sort_by(|a, b| ratio(*b).partial_cmp(&ratio(*a)).unwrap_or(std::cmp::Ordering::Equal));
        let mut grew = false;
        for id in order {
            *counts.get_mut(&id).unwrap() += 1;
            if all_fit(&counts, demand, sw, sh, gap, margin, rot, corner) {
                grew = true;
                break;
            }
            *counts.get_mut(&id).unwrap() -= 1;
        }
        if !grew {
            break;
        }
    }
    let items: Vec<GangInput> = demand.iter().map(|d| GangInput { qty: counts[&d.id], ..*d }).collect();
    let mut r = pack_one_sheet(&items, sw, sh, gap, margin, rot, corner);
    let mut run = 1;
    for d in demand {
        if counts[&d.id] > 0 {
            run = run.max((f64::from(want[&d.id]) / f64::from(counts[&d.id])).ceil() as i32);
        }
    }
    r.run_length = run;
    r.sheet_counts = counts;
    r
}

/// Packs the designs (one per source page) for the current settings.
pub fn plan(page_sizes: &[(f64, f64)], s: &Settings) -> Result<SheetResult, ImposeError> {
    let (mut sw, mut sh) = (mm_to_pt(s.sheet_width_mm), mm_to_pt(s.sheet_height_mm));
    if s.landscape && sw < sh {
        std::mem::swap(&mut sw, &mut sh);
    }
    let input: Vec<GangInput> = page_sizes
        .iter()
        .enumerate()
        .map(|(id, &(w, h))| GangInput {
            id,
            w,
            h,
            qty: s.gang_qty.get(id).copied().unwrap_or(1).max(0),
            can_rotate: true,
        })
        .collect();
    let (gap, margin) = (mm_to_pt(s.gap_mm), mm_to_pt(s.margin_mm));
    let r = if s.gang_auto {
        optimize_one_sheet(&input, sw, sh, gap, margin, s.rotate_pages, 0.0)
    } else {
        pack_one_sheet(&input, sw, sh, gap, margin, s.rotate_pages, 0.0)
    };
    if sw <= 0.0 || sh <= 0.0 {
        return Err(ImposeError::SheetTooSmall);
    }
    Ok(r)
}

pub fn layout_sheet(page_sizes: &[(f64, f64)], s: &Settings) -> Result<SheetLayout, ImposeError> {
    let (mut sw, mut sh) = (mm_to_pt(s.sheet_width_mm), mm_to_pt(s.sheet_height_mm));
    if s.landscape && sw < sh {
        std::mem::swap(&mut sw, &mut sh);
    }
    let r = plan(page_sizes, s)?;
    let pages: Vec<PlacedPage> = r
        .placements
        .iter()
        .map(|p| PlacedPage { page_number: p.id as u32 + 1, link_id: 0, x: p.x, y: p.y, w: p.w, h: p.h, rot: p.rotation, fine: 0.0 })
        .collect();
    let first = page_sizes.first().copied().unwrap_or((0.0, 0.0));
    let marks = marks::build(
        sw,
        sh,
        &pages,
        &marks::MarkJob {
            sheet_no: 1,
            sheets: 1,
            back: false,
            page_count: page_sizes.len(),
            page_size_mm: (pt_to_mm(first.0), pt_to_mm(first.1)),
            s,
        },
    );
    Ok(SheetLayout { sheet_w: sw, sheet_h: sh, pages, marks, shift: (0.0, 0.0, 0.0) })
}

/// Joins the first page of every design into one PDF (page n = design n), so
/// the rest of the app can treat a gang job like any other multi-page file.
pub fn merge_first_pages(paths: &[std::path::PathBuf], out: &std::path::Path) -> Result<(), super::render::RenderError> {
    use super::render::{RenderError, inherited};
    use lopdf::{Dictionary, Document, Object};

    let mut doc = Document::with_version("1.5");
    let mut max_id = 1;
    let mut kids = Vec::new();
    let pages_id = (0, 0); // patched below
    let _ = pages_id;
    let mut page_ids = Vec::new();
    for p in paths {
        let mut d = Document::load(p)?;
        d.renumber_objects_with(max_id);
        max_id = d.max_id + 1;
        let first = *d.get_pages().values().next().ok_or(RenderError::NoPages)?;
        for key in [&b"MediaBox"[..], b"Resources", b"Rotate"] {
            if let Some(v) = inherited(&d, first, key) {
                if let Ok(Object::Dictionary(pd)) = d.get_object_mut(first) {
                    pd.set(key.to_vec(), v);
                }
            }
        }
        page_ids.push(first);
        doc.objects.extend(d.objects);
    }
    doc.max_id = max_id;
    let pages_id = doc.new_object_id();
    for id in &page_ids {
        if let Ok(Object::Dictionary(pd)) = doc.get_object_mut(*id) {
            pd.set("Parent", Object::Reference(pages_id));
        }
        kids.push(Object::Reference(*id));
    }
    let mut pages = Dictionary::new();
    pages.set("Type", Object::Name(b"Pages".to_vec()));
    pages.set("Count", Object::Integer(kids.len() as i64));
    pages.set("Kids", Object::Array(kids));
    doc.objects.insert(pages_id, Object::Dictionary(pages));
    let mut cat = Dictionary::new();
    cat.set("Type", Object::Name(b"Catalog".to_vec()));
    cat.set("Pages", Object::Reference(pages_id));
    let cat_id = doc.add_object(Object::Dictionary(cat));
    doc.trailer.set("Root", Object::Reference(cat_id));
    doc.prune_objects();
    doc.save(out)?;
    Ok(())
}

#[derive(Debug, Clone, Serialize)]
#[serde(rename_all = "camelCase")]
pub struct Summary {
    pub placed: usize,
    pub wanted: i32,
    /// per design: (on this sheet, wanted)
    pub counts: Vec<(i32, i32)>,
    pub run_length: i32,
    pub percent_used: i32,
}

pub fn summary(page_sizes: &[(f64, f64)], s: &Settings) -> Summary {
    let Ok(r) = plan(page_sizes, s) else {
        return Summary { placed: 0, wanted: 0, counts: vec![], run_length: 1, percent_used: 0 };
    };
    let (mut sw, mut sh) = (s.sheet_width_mm, s.sheet_height_mm);
    if s.landscape && sw < sh {
        std::mem::swap(&mut sw, &mut sh);
    }
    let area: f64 = r.placements.iter().map(|p| p.w * p.h).sum::<f64>() / (PT_PER_MM * PT_PER_MM);
    let wanted: i32 = (0..page_sizes.len()).map(|i| s.gang_qty.get(i).copied().unwrap_or(1).max(0)).sum();
    Summary {
        placed: r.placements.len(),
        wanted,
        counts: (0..page_sizes.len())
            .map(|i| (r.placed.get(&i).copied().unwrap_or(0), s.gang_qty.get(i).copied().unwrap_or(1).max(0)))
            .collect(),
        run_length: r.run_length,
        percent_used: if sw * sh > 0.0 { (100.0 * area / (sw * sh)).round() as i32 } else { 0 },
    }
}

#[cfg(test)]
mod tests {
    use super::*;

    fn inp(id: usize, w: f64, h: f64, qty: i32) -> GangInput {
        GangInput { id, w, h, qty, can_rotate: true }
    }

    #[test]
    fn manual_packs_what_fits_and_reports_overflow() {
        // 100x100 sheet, 40x40 pieces, no gap: exactly 4 fit.
        let r = pack_one_sheet(&[inp(0, 40.0, 40.0, 6)], 100.0, 100.0, 0.0, 0.0, false, 0.0);
        assert_eq!(r.placements.len(), 4);
        assert_eq!(r.placed[&0], 4);
        assert_eq!(r.overflow[&0], 2);
    }

    #[test]
    fn pieces_never_overlap_or_leave_the_sheet() {
        let items = [inp(0, 30.0, 20.0, 5), inp(1, 25.0, 25.0, 4), inp(2, 10.0, 45.0, 3)];
        let r = pack_one_sheet(&items, 100.0, 100.0, 2.0, 3.0, true, 0.0);
        for p in &r.placements {
            assert!(p.x >= 3.0 - 1e-9 && p.y >= 3.0 - 1e-9 && p.x + p.w <= 97.0 + 1e-9 && p.y + p.h <= 97.0 + 1e-9);
        }
        for (i, a) in r.placements.iter().enumerate() {
            for b in &r.placements[i + 1..] {
                let apart = a.x + a.w <= b.x + 1e-9 || b.x + b.w <= a.x + 1e-9 || a.y + a.h <= b.y + 1e-9 || b.y + b.h <= a.y + 1e-9;
                assert!(apart, "{a:?} overlaps {b:?}");
            }
        }
    }

    #[test]
    fn rotation_lets_a_long_piece_fit() {
        let no = pack_one_sheet(&[inp(0, 90.0, 30.0, 1)], 40.0, 100.0, 0.0, 0.0, false, 0.0);
        assert_eq!(no.placements.len(), 0);
        let yes = pack_one_sheet(&[inp(0, 90.0, 30.0, 1)], 40.0, 100.0, 0.0, 0.0, true, 0.0);
        assert_eq!(yes.placements.len(), 1);
        assert_eq!(yes.placements[0].rotation, 90);
        assert!((yes.placements[0].w - 30.0).abs() < 1e-9 && (yes.placements[0].h - 90.0).abs() < 1e-9);
    }

    #[test]
    fn auto_balances_quantities_and_reports_run_length() {
        // A wants 300, B wants 100 -> roughly 3:1 on the sheet; run length covers the bigger need.
        let r = optimize_one_sheet(&[inp(0, 40.0, 40.0, 300), inp(1, 40.0, 40.0, 100)], 100.0, 100.0, 0.0, 0.0, false, 0.0);
        assert_eq!(r.placements.len(), 4);
        assert_eq!(r.sheet_counts[&0], 3);
        assert_eq!(r.sheet_counts[&1], 1);
        assert_eq!(r.run_length, 100);
    }

    #[test]
    fn merging_designs_gives_one_page_per_design() {
        use crate::impose::render::Source;
        let dir = std::env::temp_dir();
        let a = dir.join("unikit_gang_a.pdf");
        let b = dir.join("unikit_gang_b.pdf");
        let m = dir.join("unikit_gang_merged.pdf");
        for (p, n) in [(&a, 2usize), (&b, 3usize)] {
            let src = crate::impose::render::tests::source(n, 100.0, 150.0);
            src.doc.clone().save(p).unwrap();
        }
        merge_first_pages(&[a.clone(), b.clone()], &m).unwrap();
        let merged = Source::load(&m).unwrap();
        assert_eq!(merged.page_count(), 2);
        for p in [a, b, m] {
            let _ = std::fs::remove_file(p);
        }
    }

    #[test]
    fn gang_export_is_one_sheet() {
        use crate::impose::render::{Source, impose_to_file, tests::source};
        let dir = std::env::temp_dir();
        let (a, b, m, out) = (dir.join("ug_a.pdf"), dir.join("ug_b.pdf"), dir.join("ug_m.pdf"), dir.join("unikit_gang_demo.pdf"));
        source(1, 90.0, 55.0).doc.clone().save(&a).unwrap();
        source(1, 50.0, 50.0).doc.clone().save(&b).unwrap();
        merge_first_pages(&[a.clone(), b.clone()], &m).unwrap();
        let s = Settings {
            layout_mode: crate::impose::LayoutMode::GangUp,
            sheet_width_mm: 210.0,
            sheet_height_mm: 297.0,
            gang_qty: vec![6, 4],
            gap_mm: 3.0,
            margin_mm: 5.0,
            ..Settings::default()
        };
        let sum = impose_to_file(&Source::load(&m).unwrap(), &s, &out).unwrap();
        assert_eq!(sum.sheets_written, 1);
        for p in [a, b, m] {
            let _ = std::fs::remove_file(p);
        }
    }

    #[test]
    fn layout_sheet_uses_one_based_design_numbers() {
        let s = Settings { sheet_width_mm: 100.0, sheet_height_mm: 100.0, landscape: false, gang_qty: vec![1, 2], ..Settings::default() };
        let sizes = [(mm_to_pt(40.0), mm_to_pt(40.0)), (mm_to_pt(20.0), mm_to_pt(20.0))];
        let l = layout_sheet(&sizes, &s).unwrap();
        assert_eq!(l.pages.len(), 3);
        assert_eq!(l.pages.iter().filter(|p| p.page_number == 2).count(), 2);
    }
}
