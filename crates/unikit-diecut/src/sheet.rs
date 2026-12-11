//! Gang sheet: many dielines (each with copies) packed onto sheets, largest first, turned 90°
//! when that fits better, keeping a gap between pieces and a margin to the sheet edge. Every
//! piece stays at 1:1 and keeps its own cut / crease / glue / bleed layers.

use serde::{Deserialize, Serialize};

use crate::geom::{self, P};
use crate::model::{Dieline, Kind, Line};
use crate::{Error, Values};

#[derive(Debug, Clone, Deserialize)]
#[serde(rename_all = "camelCase")]
pub struct SheetItem {
    pub id: String,
    pub values: Values,
    pub copies: usize,
}

#[derive(Debug, Clone, Deserialize)]
#[serde(rename_all = "camelCase", default)]
pub struct SheetOpts {
    pub width: f64,
    pub height: f64,
    pub gap: f64,
    pub margin: f64,
    pub rotate: bool,
    pub crop_marks: bool,
}

impl Default for SheetOpts {
    fn default() -> Self {
        Self { width: 304.8, height: 304.8, gap: 3.81, margin: 6.35, rotate: true, crop_marks: false }
    }
}

#[derive(Debug, Clone, Serialize)]
#[serde(rename_all = "camelCase")]
pub struct Placement {
    pub item: usize,
    pub x: f64,
    pub y: f64,
    pub w: f64,
    pub h: f64,
    pub rot: bool,
}

#[derive(Debug, Clone, Serialize)]
#[serde(rename_all = "camelCase")]
pub struct Plan {
    pub sheets: Vec<Vec<Placement>>,
    pub placed: usize,
    /// pieces bigger than the sheet
    pub too_big: Vec<usize>,
    pub problems: Vec<String>,
}

/// Packs the pieces. Shelf packing: fill a row left to right, start a new row below when full,
/// a new sheet when the rows run out.
pub fn plan(dielines: &[Dieline], copies: &[usize], o: &SheetOpts) -> Plan {
    let (uw, uh) = (o.width - 2.0 * o.margin, o.height - 2.0 * o.margin);
    let mut pieces: Vec<(usize, f64, f64)> = Vec::new();
    for (i, d) in dielines.iter().enumerate() {
        for _ in 0..copies.get(i).copied().unwrap_or(1) {
            pieces.push((i, d.width, d.height));
        }
    }
    pieces.sort_by(|a, b| (b.1 * b.2).total_cmp(&(a.1 * a.2)));
    let fits = |w: f64, h: f64| w <= uw + 1e-6 && h <= uh + 1e-6;
    let mut too_big = Vec::new();
    let mut sheets: Vec<Vec<Placement>> = vec![];
    let (mut x, mut y, mut row_h) = (0.0, 0.0, 0.0f64);
    let mut placed = 0;
    for (item, w0, h0) in pieces {
        let can0 = fits(w0, h0);
        let can1 = o.rotate && fits(h0, w0);
        if !can0 && !can1 {
            if !too_big.contains(&item) {
                too_big.push(item);
            }
            continue;
        }
        if sheets.is_empty() {
            sheets.push(vec![]);
        }
        // try the current row in either orientation, preferring the one that adds less height
        let try_at = |x: f64, y: f64, row_h: f64, w: f64, h: f64| x + w <= uw + 1e-6 && y + h <= uh + 1e-6 && (row_h == 0.0 || h <= row_h + 1e-6 || y + h <= uh);
        let mut options: Vec<(bool, f64, f64)> = vec![];
        if can0 {
            options.push((false, w0, h0));
        }
        if can1 {
            options.push((true, h0, w0));
        }
        options.sort_by(|a, b| {
            let grow = |h: f64| (h - row_h).max(0.0);
            grow(a.2).total_cmp(&grow(b.2)).then(a.1.total_cmp(&b.1))
        });
        let mut done = false;
        for pass in 0..3 {
            if pass == 1 {
                // new row
                y += row_h + o.gap;
                x = 0.0;
                row_h = 0.0;
            } else if pass == 2 {
                sheets.push(vec![]);
                x = 0.0;
                y = 0.0;
                row_h = 0.0;
            }
            if let Some(&(rot, w, h)) = options.iter().find(|(_, w, h)| try_at(x, y, row_h, *w, *h)) {
                if let Some(s) = sheets.last_mut() {
                    s.push(Placement { item, x: o.margin + x, y: o.margin + y, w, h, rot });
                }
                x += w + o.gap;
                row_h = row_h.max(h);
                placed += 1;
                done = true;
                break;
            }
        }
        if !done && !too_big.contains(&item) {
            too_big.push(item);
        }
    }
    let mut problems = Vec::new();
    if !too_big.is_empty() {
        problems.push(format!("{} design(s) are bigger than the usable sheet and were left off.", too_big.len()));
    }
    Plan { sheets, placed, too_big, problems }
}

fn place(pts: &[P], pl: &Placement, src_h: f64) -> Vec<P> {
    pts.iter()
        .map(|p| {
            let q = if pl.rot { [src_h - p[1], p[0]] } else { *p };
            [q[0] + pl.x, q[1] + pl.y]
        })
        .collect()
}

/// One sheet as a single dieline, ready for the normal exporters.
pub fn compose(sheet: &[Placement], dielines: &[Dieline], o: &SheetOpts) -> Dieline {
    let mut lines: Vec<Line> = Vec::new();
    for pl in sheet {
        let d = &dielines[pl.item];
        for l in &d.lines {
            lines.push(Line { kind: l.kind, pts: place(&l.pts, pl, d.height), closed: l.closed });
        }
        if o.crop_marks {
            let (x0, y0, x1, y1) = (pl.x, pl.y, pl.x + pl.w, pl.y + pl.h);
            let k = 3.0_f64.min(o.gap.max(1.5));
            for (cx, cy, sx, sy) in [(x0, y0, -1.0, -1.0), (x1, y0, 1.0, -1.0), (x1, y1, 1.0, 1.0), (x0, y1, -1.0, 1.0)] {
                lines.push(Line { kind: Kind::Guide, pts: vec![[cx + sx * 0.5, cy], [cx + sx * (0.5 + k), cy]], closed: false });
                lines.push(Line { kind: Kind::Guide, pts: vec![[cx, cy + sy * 0.5], [cx, cy + sy * (0.5 + k)]], closed: false });
            }
        }
    }
    let cut = geom::bbox(lines.iter().filter(|l| l.kind == Kind::Cut).flat_map(|l| l.pts.iter().copied())).unwrap_or([0.0; 4]);
    Dieline {
        lines,
        panels: vec![],
        dims: vec![],
        pieces: vec![],
        width: o.width,
        height: o.height,
        cut_w: cut[2] - cut[0],
        cut_h: cut[3] - cut[1],
        warnings: vec![],
        fold3d: false,
    }
}

/// Builds every item, then packs them.
pub fn build(items: &[SheetItem], o: &SheetOpts) -> Result<(Plan, Vec<Dieline>), Error> {
    if o.width <= 2.0 * o.margin || o.height <= 2.0 * o.margin {
        return Err(Error::Geometry("The margins leave no room on the sheet.".into()));
    }
    let mut dls = Vec::new();
    for it in items {
        dls.push(crate::generate(&it.id, &it.values)?.dieline);
    }
    let copies: Vec<usize> = items.iter().map(|i| i.copies.max(1)).collect();
    Ok((plan(&dls, &copies, o), dls))
}

#[cfg(test)]
mod tests {
    use super::*;

    fn item(id: &str, copies: usize) -> SheetItem {
        SheetItem { id: id.into(), values: Values::new(), copies }
    }

    #[test]
    fn pieces_never_overlap_and_stay_inside_the_margin() {
        let o = SheetOpts { width: 304.8, height: 304.8, gap: 3.0, margin: 6.0, rotate: true, crop_marks: true };
        let (p, dls) = build(&[item("gift-tag", 9), item("bookmark", 4)], &o).unwrap();
        assert_eq!(p.placed, 13);
        for s in &p.sheets {
            for (i, a) in s.iter().enumerate() {
                assert!(a.x >= 6.0 - 1e-6 && a.y >= 6.0 - 1e-6 && a.x + a.w <= 304.8 - 6.0 + 1e-6 && a.y + a.h <= 304.8 - 6.0 + 1e-6);
                for b in &s[i + 1..] {
                    let apart = a.x + a.w + 3.0 <= b.x + 1e-6 || b.x + b.w + 3.0 <= a.x + 1e-6 || a.y + a.h + 3.0 <= b.y + 1e-6 || b.y + b.h + 3.0 <= a.y + 1e-6;
                    assert!(apart, "{a:?} {b:?}");
                }
            }
            let d = compose(s, &dls, &o);
            assert!(d.lines_of(Kind::Guide).count() > 0);
        }
    }

    #[test]
    fn too_big_pieces_are_reported() {
        let o = SheetOpts { width: 100.0, height: 100.0, ..Default::default() };
        let (p, _) = build(&[item("rsc", 1)], &o).unwrap();
        assert_eq!(p.placed, 0);
        assert_eq!(p.too_big, vec![0]);
    }
}
