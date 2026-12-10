//! Dutch cut: one design, auto-arranged (some pieces turned 90°) for the most
//! pieces per sheet, every piece a straight guillotine cut. Port of
//! `ImpositionEngine.GangArrange` / `NestRegion` / `GuillotineBest` (9.5.8).

use super::{PlacedPage, Settings, mm_to_pt};

#[derive(Debug, Clone, Copy, PartialEq)]
pub struct Slot {
    pub x: f64,
    pub y: f64,
    pub w: f64,
    pub h: f64,
    pub rot: i32,
}

fn nest_region(ox: f64, oy: f64, reg_w: f64, reg_h: f64, cw: f64, ch: f64, gap: f64, depth: u32) -> Vec<Slot> {
    let mut best: Vec<Slot> = Vec::new();
    let min_side = cw.min(ch);
    if reg_w < min_side - 0.01 || reg_h < min_side - 0.01 {
        return best;
    }
    let orients: Vec<(f64, f64, i32)> = if (cw - ch).abs() < 0.01 { vec![(cw, ch, 0)] } else { vec![(cw, ch, 0), (ch, cw, 90)] };
    for (w, h, rot) in orients {
        let nx = ((reg_w + gap) / (w + gap)).floor() as i64;
        let ny = ((reg_h + gap) / (h + gap)).floor() as i64;
        if nx <= 0 || ny <= 0 {
            continue;
        }
        let mut grid = Vec::with_capacity((nx * ny) as usize);
        for j in 0..ny {
            for k in 0..nx {
                grid.push(Slot { x: ox + k as f64 * (w + gap), y: oy + j as f64 * (h + gap), w, h, rot });
            }
        }
        let bw = nx as f64 * w + (nx - 1) as f64 * gap;
        let bh = ny as f64 * h + (ny - 1) as f64 * gap;
        let mut all = grid;
        if depth > 0 {
            let mut a = nest_region(ox + bw + gap, oy, reg_w - bw - gap, reg_h, cw, ch, gap, depth - 1);
            a.extend(nest_region(ox, oy + bh + gap, bw, reg_h - bh - gap, cw, ch, gap, depth - 1));
            let mut b = nest_region(ox, oy + bh + gap, reg_w, reg_h - bh - gap, cw, ch, gap, depth - 1);
            b.extend(nest_region(ox + bw + gap, oy, reg_w - bw - gap, bh, cw, ch, gap, depth - 1));
            all.extend(if a.len() >= b.len() { a } else { b });
        }
        if all.len() > best.len() {
            best = all;
        }
    }
    best
}


/// Exact best guillotine packing (port of `GuillotineBest`): dynamic programme
/// over every reachable region size, each cut straight across.
fn guillotine_best(reg_w: f64, reg_h: f64, cw: f64, ch: f64, gap: f64) -> Option<Vec<Slot>> {
    let (rw, rh) = (reg_w + gap, reg_h + gap);
    let (a, b) = (cw + gap, ch + gap);
    if a <= 0.0 || b <= 0.0 || rw < a.min(b) || rh < a.min(b) {
        return None;
    }
    let sums = |l: f64| -> Option<Vec<f64>> {
        let mut set = std::collections::BTreeSet::new();
        let mut m = 0.0;
        while m * a <= l + 1e-6 {
            let mut n = 0.0;
            while m * a + n * b <= l + 1e-6 {
                let v = ((m * a + n * b) * 1e6).round() as i64;
                if v > 0 {
                    set.insert(v);
                }
                if set.len() > 160 {
                    return None;
                }
                n += 1.0;
            }
            m += 1.0;
        }
        Some(set.into_iter().map(|v| v as f64 / 1e6).collect())
    };
    let xs = sums(rw)?;
    let ys = sums(rh)?;
    if xs.is_empty() || ys.is_empty() {
        return None;
    }
    // Index of the largest entry <= l (rounded), or -1.
    let down = |v: &[f64], l: f64| -> isize {
        let l = (l * 1e6).round() / 1e6;
        let i = v.partition_point(|&x| x < l - 1e-9);
        if i < v.len() && (v[i] - l).abs() < 1e-9 { i as isize } else { i as isize - 1 }
    };
    let fl = |v: f64, d: f64| ((v + 1e-6) / d).floor() as i64;
    let (nx, ny) = (xs.len(), ys.len());
    let mut best = vec![vec![0i64; ny]; nx];
    let mut how = vec![vec![0u8; ny]; nx];
    let mut at = vec![vec![0usize; ny]; nx];
    for i in 0..nx {
        for j in 0..ny {
            let (x, y) = (xs[i], ys[j]);
            let n0 = fl(x, a) * fl(y, b);
            let n1 = fl(x, b) * fl(y, a);
            let (mut top, mut h, mut k_at) = (n0, 0u8, 0usize);
            if n1 > top {
                top = n1;
                h = 1;
            }
            let mut k = 0;
            while k < i && xs[k] <= x / 2.0 + 1e-6 {
                let d = down(&xs, x - xs[k]);
                let v = best[k][j] + if d >= 0 { best[d as usize][j] } else { 0 };
                if v > top {
                    top = v;
                    h = 2;
                    k_at = k;
                }
                k += 1;
            }
            let mut l = 0;
            while l < j && ys[l] <= y / 2.0 + 1e-6 {
                let d = down(&ys, y - ys[l]);
                let v = best[i][l] + if d >= 0 { best[i][d as usize] } else { 0 };
                if v > top {
                    top = v;
                    h = 3;
                    k_at = l;
                }
                l += 1;
            }
            best[i][j] = top;
            how[i][j] = h;
            at[i][j] = k_at;
        }
    }
    let (ix, iy) = (down(&xs, rw), down(&ys, rh));
    if ix < 0 || iy < 0 || best[ix as usize][iy as usize] == 0 {
        return None;
    }
    #[allow(clippy::too_many_arguments)]
    fn lay(
        i: isize, j: isize, ox: f64, oy: f64, xs: &[f64], ys: &[f64], best: &[Vec<i64>], how: &[Vec<u8>], at: &[Vec<usize>],
        dims: (f64, f64, f64, f64), down: &dyn Fn(&[f64], f64) -> isize, out: &mut Vec<Slot>,
    ) {
        if i < 0 || j < 0 || best[i as usize][j as usize] == 0 {
            return;
        }
        let (iu, ju) = (i as usize, j as usize);
        let (a, b, cw, ch) = dims;
        let (x, y) = (xs[iu], ys[ju]);
        match how[iu][ju] {
            0 | 1 => {
                let turned = how[iu][ju] == 1;
                let (cwid, chei) = if turned { (b, a) } else { (a, b) };
                let nxx = ((x + 1e-6) / cwid).floor() as i64;
                let nyy = ((y + 1e-6) / chei).floor() as i64;
                for m in 0..nyy {
                    for n in 0..nxx {
                        let (px, py) = (ox + n as f64 * cwid, oy + m as f64 * chei);
                        out.push(if turned { Slot { x: px, y: py, w: ch, h: cw, rot: 90 } } else { Slot { x: px, y: py, w: cw, h: ch, rot: 0 } });
                    }
                }
            }
            2 => {
                let k = at[iu][ju];
                lay(k as isize, j, ox, oy, xs, ys, best, how, at, dims, down, out);
                lay(down(xs, x - xs[k]), j, ox + xs[k], oy, xs, ys, best, how, at, dims, down, out);
            }
            _ => {
                let l = at[iu][ju];
                lay(i, l as isize, ox, oy, xs, ys, best, how, at, dims, down, out);
                lay(i, down(ys, y - ys[l]), ox, oy + ys[l], xs, ys, best, how, at, dims, down, out);
            }
        }
    }
    let mut out = Vec::new();
    lay(ix, iy, 0.0, 0.0, &xs, &ys, &best, &how, &at, (a, b, cw, ch), &down, &mut out);
    Some(out)
}

/// All the pieces that fit, centred on the sheet, in reading order.
pub fn arrange(src_w: f64, src_h: f64, s: &Settings) -> (Vec<Slot>, f64, f64) {
    let (mut sw, mut sh) = (s.sheet_width_mm, s.sheet_height_mm);
    if s.landscape && sw < sh {
        std::mem::swap(&mut sw, &mut sh);
    }
    let (sheet_w, sheet_h) = (mm_to_pt(sw), mm_to_pt(sh));
    let gap = mm_to_pt(s.gap_mm);
    let margin = mm_to_pt(s.margin_mm);
    let (cw, ch) = match s.resize_mm {
        Some((w, h)) => (mm_to_pt(w).max(1.0), mm_to_pt(h).max(1.0)),
        None => (src_w.max(1.0), src_h.max(1.0)),
    };
    let reg_w = (sheet_w - 2.0 * margin).max(0.0);
    let reg_h = (sheet_h - 2.0 * margin).max(0.0);
    let mut list = nest_region(0.0, 0.0, reg_w, reg_h, cw, ch, gap, 4);
    if let Some(g) = guillotine_best(reg_w, reg_h, cw, ch, gap) {
        if g.len() > list.len() {
            list = g;
        }
    }
    if !list.is_empty() {
        let x0 = list.iter().map(|p| p.x).fold(f64::MAX, f64::min);
        let y0 = list.iter().map(|p| p.y).fold(f64::MAX, f64::min);
        let x1 = list.iter().map(|p| p.x + p.w).fold(f64::MIN, f64::max);
        let y1 = list.iter().map(|p| p.y + p.h).fold(f64::MIN, f64::max);
        let dx = (sheet_w - (x1 - x0)) / 2.0 - x0;
        let dy = (sheet_h - (y1 - y0)) / 2.0 - y0;
        for p in &mut list {
            p.x += dx;
            p.y += dy;
        }
        let r1 = |v: f64| (v * 10.0).round() / 10.0;
        list.sort_by(|a, b| (r1(a.y), r1(a.x)).partial_cmp(&(r1(b.y), r1(b.x))).unwrap_or(std::cmp::Ordering::Equal));
    }
    (list, sheet_w, sheet_h)
}

/// How many pieces will really be printed: the wanted number, capped by what fits.
pub fn placed_count(capacity: usize, s: &Settings) -> usize {
    (s.copies.max(1) as usize).min(capacity.max(1))
}

/// The pieces of one sheet: fronts use page 1, backs page 2 (mirrored).
pub fn place(page_sizes: &[(f64, f64)], s: &Settings, sheet_index: usize) -> Vec<PlacedPage> {
    let first = page_sizes.first().copied().unwrap_or((0.0, 0.0));
    let (slots, sheet_w, _) = arrange(first.0, first.1, s);
    let n = placed_count(slots.len(), s);
    let back = s.duplex && sheet_index % 2 == 1;
    let page = if back { 2 } else { 1 };
    if page > page_sizes.len() {
        return Vec::new();
    }
    let extra = if back && s.gang_back_rotate { 180 } else { 0 };
    slots
        .iter()
        .take(n)
        .enumerate()
        .map(|(i, p)| {
            let x = if back { sheet_w - p.x - p.w } else { p.x };
            let mut rot = p.rot + extra;
            if back && (p.rot == 90 || p.rot == 270) {
                rot += 180;
            }
            PlacedPage { page_number: page as u32, link_id: i as i64, x, y: p.y, w: p.w, h: p.h, rot: rot % 360, fine: 0.0 }
        })
        .collect()
}

#[cfg(test)]
mod tests {
    use super::*;

    fn s(w: f64, h: f64) -> Settings {
        Settings { sheet_width_mm: w, sheet_height_mm: h, landscape: false, ..Settings::default() }
    }

    #[test]
    fn square_cards_form_a_plain_grid() {
        let (slots, ..) = arrange(mm_to_pt(50.0), mm_to_pt(50.0), &s(200.0, 100.0));
        assert_eq!(slots.len(), 8);
        assert!(slots.iter().all(|p| p.rot == 0));
    }

    #[test]
    fn turning_pieces_beats_a_plain_grid() {
        // 70x40 cards on 200x200: plain grid is 2x5=10; a turned column in the leftover strip adds more.
        let (slots, ..) = arrange(mm_to_pt(70.0), mm_to_pt(40.0), &s(200.0, 200.0));
        assert!(slots.len() >= 12, "got {}", slots.len());
        assert!(slots.iter().any(|p| p.rot == 90));
    }

    #[test]
    fn guillotine_dp_packs_visiting_cards_on_13x19() {
        // Printji 9.5.8: 3.5 x 2 inch cards on 13 x 19 inch, no gap, no margin -> 33.
        let (slots, ..) = arrange(mm_to_pt(88.9), mm_to_pt(50.8), &s(330.2, 482.6));
        assert!(slots.len() >= 33, "got {}", slots.len());
    }

    #[test]
    fn pieces_stay_on_the_sheet_and_apart() {
        let (slots, w, h) = arrange(mm_to_pt(90.0), mm_to_pt(55.0), &s(210.0, 297.0));
        for p in &slots {
            assert!(p.x >= -1e-6 && p.y >= -1e-6 && p.x + p.w <= w + 1e-6 && p.y + p.h <= h + 1e-6);
        }
        for (i, a) in slots.iter().enumerate() {
            for b in &slots[i + 1..] {
                let apart = a.x + a.w <= b.x + 1e-6 || b.x + b.w <= a.x + 1e-6 || a.y + a.h <= b.y + 1e-6 || b.y + b.h <= a.y + 1e-6;
                assert!(apart);
            }
        }
    }

    #[test]
    fn copies_cap_the_count_and_backs_mirror() {
        let mut st = s(200.0, 100.0);
        st.copies = 3;
        st.duplex = true;
        let sizes = [(mm_to_pt(50.0), mm_to_pt(50.0)), (mm_to_pt(50.0), mm_to_pt(50.0))];
        let f = place(&sizes, &st, 0);
        let b = place(&sizes, &st, 1);
        assert_eq!((f.len(), b.len()), (3, 3));
        assert_eq!((f[0].page_number, b[0].page_number), (1, 2));
        assert!((b[0].x - (mm_to_pt(200.0) - f[0].x - f[0].w)).abs() < 1e-6);
    }
}
