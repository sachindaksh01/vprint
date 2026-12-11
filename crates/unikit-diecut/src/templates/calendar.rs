//! Advent calendars (a box and a lid whose face carries the doors) and the dodecahedron desk
//! calendar (twelve pentagon faces, one per month).

use super::Fx;
use super::kit;
use crate::geom::{self, P};
use crate::model::Draft;
use crate::params::{self, IN, Params};

/* ───────── advent calendar ───────── */

fn advent(p: &Params, d: &mut Draft, varied: bool) -> Result<(), String> {
    let (l, w, h) = (p.n("L"), p.n("W"), p.n("H"));
    let t = p.n("t");
    let n = p.n("doors") as usize;
    super::tray::tray(d, "Box", 0.0, 0.0, l, w, h, t);
    let g = 2.0 * (t + p.n("gap"));
    let (lf, wf) = (l + g, w + g);
    let ox = l + 2.0 * h + 15.0;
    super::tray::tray(d, "Lid", ox, 0.0, lf, wf, h, t);
    // doors on the lid's face (its base, at (ox + h, h))
    let (fx, fy) = (ox + h, h);
    let m = (0.3 * IN).min(lf * 0.05);
    let cols = ((n as f64 * lf / wf).sqrt().ceil() as usize).clamp(1, n.max(1));
    let rows = n.div_ceil(cols);
    let (cw, ch) = ((lf - 2.0 * m) / cols as f64, (wf - 2.0 * m) / rows as f64);
    let rnd = |k: f64| ((k * 12.9898).sin() * 43758.5453).fract().abs();
    for i in 0..n {
        let (cx, cy) = (fx + m + (i % cols) as f64 * cw + cw / 2.0, fy + m + (i / cols) as f64 * ch + ch / 2.0);
        let f = if varied { 0.5 + 0.3 * rnd(i as f64 + 1.0) } else { 0.68 };
        let (dw, dh) = (cw * f, ch * f);
        let (jx, jy) = if varied { ((rnd(i as f64 + 7.0) - 0.5) * (cw - dw) * 0.8, (rnd(i as f64 + 13.0) - 0.5) * (ch - dh) * 0.8) } else { (0.0, 0.0) };
        let (x0, y0) = (cx - dw / 2.0 + jx, cy - dh / 2.0 + jy);
        d.perf(vec![[x0, y0], [x0 + dw, y0], [x0 + dw, y0 + dh], [x0, y0 + dh]]);
        d.crease(vec![[x0, y0 + dh], [x0, y0]]);
    }
    d.dim([h, -6.0], [h + l, -6.0], "L", 0.0);
    d.dim([-6.0, h], [-6.0, h + w], "W", 0.0);
    Ok(())
}

fn advent_params() -> Vec<crate::params::ParamSpec> {
    vec![
        params::len("L", "Length (L)", "Dimensions", 9.05, 4.0, 24.0, ""),
        params::len("W", "Width (W)", "Dimensions", 6.25, 3.0, 18.0, ""),
        params::len("H", "Depth (H)", "Dimensions", 0.75, 0.3, 4.0, ""),
        params::count("doors", "Doors", "Doors", 24.0, 1.0, 31.0, "Perforated doors on the lid, hinged on the left."),
        params::len("gap", "Lid clearance", "Lid", 0.04, 0.0, 0.2, ""),
    ]
}

pub static ADVENT: Fx = Fx {
    id: "advent-calendar",
    name: "Advent Calendar",
    summary: "Shallow box with a lid whose face has 24 perforated doors of mixed sizes.",
    params: advent_params,
    build: |p, d| advent(p, d, true),
};
pub static BLANK_ADVENT: Fx = Fx {
    id: "blank-advent-calendar",
    name: "Blank Advent Calendar",
    summary: "Shallow box with a lid whose face has an even grid of perforated doors.",
    params: advent_params,
    build: |p, d| advent(p, d, false),
};

/* ───────── dodecahedron ───────── */

pub(crate) type V3 = [f64; 3];
pub(crate) type M3 = ([[f64; 3]; 3], V3);

pub(crate) fn apply(m: &M3, p: V3) -> V3 {
    let r = &m.0;
    [0, 1, 2].map(|i| r[i][0] * p[0] + r[i][1] * p[1] + r[i][2] * p[2] + m.1[i])
}

pub(crate) fn compose(a: &M3, b: &M3) -> M3 {
    let mut r = [[0.0; 3]; 3];
    for i in 0..3 {
        for j in 0..3 {
            r[i][j] = (0..3).map(|k| a.0[i][k] * b.0[k][j]).sum();
        }
    }
    let t = apply(&(a.0, [0.0; 3]), b.1);
    (r, [t[0] + a.1[0], t[1] + a.1[1], t[2] + a.1[2]])
}

/// Rotation by `deg` about the line a→b of the sheet (z = 0).
pub(crate) fn rot(a: P, b: P, deg: f64) -> M3 {
    let l = geom::dist(a, b);
    let (x, y) = ((b[0] - a[0]) / l, (b[1] - a[1]) / l);
    let (s, c) = deg.to_radians().sin_cos();
    let k = 1.0 - c;
    let r = [[c + x * x * k, x * y * k, y * s], [x * y * k, c + y * y * k, -x * s], [-y * s, x * s, c]];
    let a3 = [a[0], a[1], 0.0];
    let ra = apply(&(r, [0.0; 3]), a3);
    (r, [a3[0] - ra[0], a3[1] - ra[1], -ra[2]])
}

const DODECA_FOLD: f64 = 63.434_948_822_922_01;

/// Faces of a dodecahedron net (two flowers joined petal to petal) with, for each face but the
/// first, (parent, edge of the parent, own edge 0). The join is searched so nothing overlaps.
fn dodeca_net(s: f64) -> Option<(Vec<Vec<P>>, Vec<Option<(usize, usize)>>)> {
    let c0 = [0.0, 0.0];
    let r = s / (2.0 * 36f64.to_radians().sin());
    let away = |poly: &[P], a: P, b: P| {
        let m = geom::lerp(a, b, 0.5);
        geom::add(m, geom::sub(m, geom::centroid(poly)))
    };
    let mut base = vec![kit::ngon(c0, r, 5, -90.0)];
    let mut par = vec![None];
    for i in 0..5 {
        let (a, b) = (base[0][i], base[0][(i + 1) % 5]);
        let toward = away(&base[0], a, b);
        base.push(kit::ngon_on_edge(a, b, 5, toward));
        par.push(Some((0, i)));
    }
    for e in [2usize, 3] {
        for f in [2usize, 3] {
            let mut polys = base.clone();
            let mut pr = par.clone();
            let pk = polys[1].clone();
            let (a, b) = (pk[e], pk[(e + 1) % 5]);
            polys.push(kit::ngon_on_edge(a, b, 5, away(&pk, a, b)));
            pr.push(Some((1, e)));
            let bj = polys[6].clone();
            let (a, b) = (bj[f], bj[(f + 1) % 5]);
            polys.push(kit::ngon_on_edge(a, b, 5, away(&bj, a, b)));
            pr.push(Some((6, f)));
            let bc = polys[7].clone();
            for g in 1..5 {
                let (a, b) = (bc[g], bc[(g + 1) % 5]);
                polys.push(kit::ngon_on_edge(a, b, 5, away(&bc, a, b)));
                pr.push(Some((7, g)));
            }
            let clear = (0..12).all(|i| (i + 1..12).all(|j| !kit::overlap(&polys[i], &polys[j])));
            if clear && free_pairs(&polys, &pr).is_some() {
                return Some((polys, pr));
            }
        }
    }
    None
}

/// Folds the net and pairs up its free edges: Some((face, edge) pairs) when every free edge meets
/// exactly one other, so the net closes.
fn free_pairs(polys: &[Vec<P>], par: &[Option<(usize, usize)>]) -> Option<Vec<((usize, usize), (usize, usize))>> {
    let id: M3 = ([[1.0, 0.0, 0.0], [0.0, 1.0, 0.0], [0.0, 0.0, 1.0]], [0.0; 3]);
    let mut m: Vec<M3> = vec![id; polys.len()];
    for i in 1..polys.len() {
        let (pi, pe) = par[i]?;
        let (a, b) = (polys[pi][pe], polys[pi][(pe + 1) % 5]);
        let c = geom::centroid(&polys[i]);
        let mut r = rot(a, b, DODECA_FOLD);
        if apply(&r, [c[0], c[1], 0.0])[2] < 0.0 {
            r = rot(a, b, -DODECA_FOLD);
        }
        m[i] = compose(&m[pi], &r);
    }
    let hinge = |f: usize, e: usize| (f > 0 && e == 0) || par.contains(&Some((f, e)));
    let mut free: Vec<(usize, usize, V3, V3)> = Vec::new();
    for (f, poly) in polys.iter().enumerate() {
        for e in 0..5 {
            if !hinge(f, e) {
                let w = |p: P| apply(&m[f], [p[0], p[1], 0.0]);
                free.push((f, e, w(poly[e]), w(poly[(e + 1) % 5])));
            }
        }
    }
    let near = |a: V3, b: V3| (0..3).all(|k| (a[k] - b[k]).abs() < 1e-6 * 1000.0);
    let mut used = vec![false; free.len()];
    let mut pairs = Vec::new();
    for i in 0..free.len() {
        if used[i] {
            continue;
        }
        let j = (i + 1..free.len()).find(|&j| !used[j] && ((near(free[i].2, free[j].2) && near(free[i].3, free[j].3)) || (near(free[i].2, free[j].3) && near(free[i].3, free[j].2))))?;
        used[i] = true;
        used[j] = true;
        pairs.push(((free[i].0, free[i].1), (free[j].0, free[j].1)));
    }
    Some(pairs)
}

pub static DODECAHEDRON: Fx = Fx {
    id: "dodecahedron-calendar",
    name: "Dodecahedron Calendar 2027",
    summary: "Twelve pentagons, one per month, folded into a dodecahedron with glue tabs.",
    params: || {
        vec![
            params::len("L", "Edge length", "Dimensions", 1.2, 0.5, 4.0, "Length of each pentagon edge."),
            params::len("tab", "Glue tabs", "Flaps", 0.25, 0.1, 0.6, ""),
            params::choice("dodecaStyle", "Faces", "Features", "seasons", &[("seasons", "Seasons (print area marked)"), ("plain", "Plain")], "Seasons marks the safe print area on each face."),
        ]
    },
    build: |p, d| {
        let s = p.n("L");
        let (polys, par) = dodeca_net(s).ok_or("Could not lay out the dodecahedron net.")?;
        let pairs = free_pairs(&polys, &par).ok_or("The dodecahedron net does not close.")?;
        let mut ids = Vec::new();
        for (i, poly) in polys.iter().enumerate() {
            let name = format!("Face {}", i + 1);
            let id = match par[i] {
                None => d.piece("Dodecahedron", &name, poly.clone()),
                Some((pi, pe)) => {
                    let (a, b) = (polys[pi][pe], polys[pi][(pe + 1) % 5]);
                    d.child(&name, poly.clone(), ids[pi], a, b, DODECA_FOLD)
                }
            };
            ids.push(id);
            if p.s("dodecaStyle") == "seasons" {
                d.guide(kit::shrink(poly, 0.72), true);
            }
        }
        // one tab per pair of meeting edges, on whichever side has room
        let mut placed: Vec<Vec<P>> = Vec::new();
        let td0 = p.n("tab").min(s * 0.3);
        for ((f1, e1), (f2, e2)) in pairs {
            let mut done = false;
            // steeper ends first fit the 36° gaps between petals
            for (td, k) in [(td0, 1.0), (td0, 1.8), (td0 * 0.7, 2.2), (td0 * 0.45, 2.8)] {
                for (f, e) in [(f1, e1), (f2, e2)] {
                    let (a, b) = (polys[f][e], polys[f][(e + 1) % 5]);
                    let tab = kit::edge_flap(a, b, geom::centroid(&polys[f]), td, td * k, td * k);
                    if polys.iter().chain(placed.iter()).any(|q| kit::overlap(&tab, q)) {
                        continue;
                    }
                    let g = d.child("Glue tab", tab.clone(), ids[f], a, b, 90.0);
                    d.glue(g);
                    placed.push(tab);
                    done = true;
                    break;
                }
                if done {
                    break;
                }
            }
            if !done {
                d.warn("One edge pair has no room for a glue tab — tape it.");
            }
        }
        Ok(())
    },
};

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn dodecahedron_net_closes_with_nineteen_seams() {
        let (polys, par) = dodeca_net(30.0).unwrap();
        assert_eq!(polys.len(), 12);
        assert_eq!(free_pairs(&polys, &par).unwrap().len(), 19);
        let d = crate::generate("dodecahedron-calendar", &Default::default()).unwrap().dieline;
        assert_eq!(d.panels.iter().filter(|p| p.name == "Glue tab").count(), 19, "{:?}", d.warnings);
        assert!(d.warnings.is_empty());
    }

    #[test]
    fn advent_has_a_door_per_day() {
        let d = crate::generate("advent-calendar", &Default::default()).unwrap().dieline;
        assert_eq!(d.lines_of(crate::model::Kind::Perf).count(), 24);
    }
}
