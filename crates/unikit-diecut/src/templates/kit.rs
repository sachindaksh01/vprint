//! Building blocks shared by the box templates: a glued tube of wall panels and the ways its
//! ends close (tuck lid, dust flaps, crash-lock auto bottom, 1-2-3 snap lock, glued seal).

use super::flap;
use crate::geom::{self, P};
use crate::model::Draft;
use crate::params::{IN, Params};

/// A row of wall panels side by side, y from 0 (top crease) to `h` (bottom crease).
pub(crate) struct Body {
    pub x: Vec<f64>,
    pub w: Vec<f64>,
    pub id: Vec<usize>,
    pub h: f64,
}

impl Body {
    pub fn x1(&self, i: usize) -> f64 {
        self.x[i] + self.w[i]
    }
    pub fn right(&self) -> f64 {
        self.x1(self.x.len() - 1)
    }
}

/// glue flap · panel 0 · panel 1 · …; panel 0 is the piece's root. `fold` is the angle between
/// neighbouring walls when closed (90 for a rectangle, 60 for a hexagon, 120 for a triangle).
/// `shape(i, x0, x1)` may replace a panel's rectangle (e.g. a front panel with a head on top);
/// the replacement must keep the corners (x0, 0) … (x1, h).
pub(crate) fn body(d: &mut Draft, piece: &str, panels: &[(&str, f64)], h: f64, glue: f64, fold: f64, ox: f64, oy: f64, shape: &dyn Fn(usize, f64, f64) -> Option<Vec<P>>) -> Body {
    let folds = vec![fold; panels.len()];
    body_folds(d, piece, panels, h, glue, &folds, ox, oy, shape)
}

/// `body` with its own fold angle per seam: `folds[i]` joins panel i to panel i − 1 (`folds[0]`
/// is the glue flap's, which closes the tube onto the last panel).
pub(crate) fn body_folds(d: &mut Draft, piece: &str, panels: &[(&str, f64)], h: f64, glue: f64, folds: &[f64], ox: f64, oy: f64, shape: &dyn Fn(usize, f64, f64) -> Option<Vec<P>>) -> Body {
    let fold = folds[0];
    let mut x = ox + glue;
    let (mut xs, mut ws, mut ids) = (vec![], vec![], vec![]);
    for (i, (name, w)) in panels.iter().enumerate() {
        let poly = shape(i, x, x + w).unwrap_or_else(|| geom::rect(x, oy, *w, h));
        let id = if i == 0 { d.piece(piece, name, poly) } else { d.child(name, poly, ids[i - 1], [x, oy], [x, oy + h], folds[i]) };
        xs.push(x);
        ws.push(*w);
        ids.push(id);
        x += w;
    }
    if glue > 0.0 {
        let gi = (glue * 0.6).min(h * 0.2);
        let x0 = ox + glue;
        let g = d.child("Glue flap", vec![[x0, oy], [x0, oy + h], [ox, oy + h - gi], [ox, oy + gi]], ids[0], [x0, oy], [x0, oy + h], fold);
        d.glue(g);
    }
    Body { x: xs, w: ws, id: ids, h }
}

/// Default tuck tongue: 0.55 in, shorter on low boxes. `tongue` param 0 = automatic.
pub(crate) fn tongue(p: &Params, h: f64) -> f64 {
    if p.n("tongue") > 0.0 { p.n("tongue") } else { (0.55 * IN).min(h * 0.4) }
}

pub(crate) fn clearance(t: f64) -> f64 {
    (t * 2.0).max(0.8)
}

/// Edge y of an end: top = the body's top crease (flaps go up), else the bottom crease (down).
fn end_y(b: &Body, oy: f64, top: bool) -> (f64, f64) {
    if top { (oy, -1.0) } else { (oy + b.h, 1.0) }
}

/// Tuck lid `depth` deep on panel `lid` with a rounded tongue; dust flaps on `dust`.
pub(crate) fn tuck(d: &mut Draft, b: &Body, oy: f64, top: bool, lid: usize, dust: &[usize], depth: f64, tg: f64, t: f64) {
    let (y, dir) = end_y(b, oy, top);
    let (x0, x1) = (b.x[lid], b.x1(lid));
    let l = x1 - x0;
    let yl = y + dir * depth;
    let lp = d.child(if top { "Top lid" } else { "Bottom lid" }, vec![[x0, y], [x0, yl], [x1, yl], [x1, y]], b.id[lid], [x0, y], [x1, y], 90.0);
    let cl = clearance(t);
    if tg > 0.0 {
        let r = (tg * 0.7).min(l * 0.2);
        d.child(if top { "Top tongue" } else { "Bottom tongue" }, flap(x0 + cl, x1 - cl, yl, tg, dir, tg * 0.15, tg * 0.15, r), lp, [x0 + cl, yl], [x1 - cl, yl], 90.0);
    }
    dust_flaps(d, b, oy, top, dust, (l * 0.45).min(depth.max(8.0)).min(depth + tg));
}

pub(crate) fn dust_flaps(d: &mut Draft, b: &Body, oy: f64, top: bool, dust: &[usize], depth: f64) {
    let (y, dir) = end_y(b, oy, top);
    for &i in dust {
        let (x0, w) = (b.x[i], b.w[i]);
        let slant = (w * 0.25).min(depth * 0.5);
        d.child("Dust flap", flap(x0, x0 + w, y, depth, dir, slant, slant * 0.4, 0.0), b.id[i], [x0, y], [x0 + w, y], 90.0);
    }
}

/// Glued end: an outer flap almost the full depth on panel `a`, a short inner flap on panel `c`,
/// dust flaps on the rest (sealed-end carton).
pub(crate) fn seal(d: &mut Draft, b: &Body, oy: f64, top: bool, a: usize, c: usize, dust: &[usize], depth: f64, t: f64) {
    let (y, dir) = end_y(b, oy, top);
    let cl = clearance(t);
    let o = d.child("Outer seal flap", flap(b.x[a], b.x1(a), y, depth - t, dir, cl, cl, 0.0), b.id[a], [b.x[a], y], [b.x1(a), y], 90.0);
    d.glue(o);
    d.child("Inner seal flap", flap(b.x[c], b.x1(c), y, depth * 0.6, dir, cl, cl, 0.0), b.id[c], [b.x[c], y], [b.x1(c), y], 90.0);
    dust_flaps(d, b, oy, top, dust, depth * 0.45);
}

/// Crash-lock (auto) bottom for a four-wall tube L · W · L · W: every wall carries a flap about
/// W/2 + a little deep, split by a 45° crease into the flap and a glue triangle that sticks to the
/// next flap, so the bottom springs square when the flat tube is opened. Proportions are Vprint's own.
pub(crate) fn crash_lock(d: &mut Draft, b: &Body, oy: f64, top: bool, t: f64) {
    let (y, dir) = end_y(b, oy, top);
    let wd = b.w[1].min(b.w[0]);
    let dd = (wd * 0.5 + (wd * 0.25).min(0.3 * IN)).min(b.w[0].min(b.w[1]) * 0.9);
    for i in 0..b.x.len() {
        let (x0, x1) = (b.x[i], b.x1(i));
        let e = clearance(t);
        let g = dd.min((x1 - x0) * 0.5);
        let main = vec![[x0, y], [x0 + e, y + dir * dd], [x1 - g, y + dir * dd], [x1, y]];
        let f = d.child("Lock flap", main, b.id[i], [x0, y], [x1, y], 90.0);
        let tri = vec![[x1, y], [x1 - g, y + dir * dd], [x1, y + dir * dd]];
        let gt = d.child("Glue triangle", tri, f, [x1, y], [x1 - g, y + dir * dd], 180.0);
        d.glue(gt);
    }
}

/// 1-2-3 snap-lock bottom for L · W · L · W: a tab on the first L flap locks into a notch on the
/// other; the W flaps tuck under. Proportions are Vprint's own.
pub(crate) fn snap_lock(d: &mut Draft, b: &Body, oy: f64, top: bool, t: f64) {
    let (y, dir) = end_y(b, oy, top);
    let (l, w) = (b.w[0], b.w[1]);
    let half = w * 0.5;
    let tw = (l * 0.3).max(4.0);
    let tab = (w * 0.25).clamp(2.0, 0.4 * IN);
    let e = clearance(t);
    for i in [0usize, 2] {
        let (x0, x1) = (b.x[i], b.x1(i));
        let m = (x0 + x1) / 2.0;
        let yf = y + dir * half;
        let mut v = vec![[x0, y], [x0 + e, yf]];
        if i == 0 {
            v.extend([[m - tw / 2.0, yf], [m - tw / 2.0 + tab * 0.3, yf + dir * tab], [m + tw / 2.0 - tab * 0.3, yf + dir * tab], [m + tw / 2.0, yf]]);
        } else {
            let s = tw / 2.0 + t;
            v.extend([[m - s, yf], [m - s, yf - dir * tab], [m + s, yf - dir * tab], [m + s, yf]]);
        }
        v.extend([[x1 - e, yf], [x1, y]]);
        d.child(if i == 0 { "Lock flap (tab)" } else { "Lock flap (notch)" }, v, b.id[i], [x0, y], [x1, y], 90.0);
    }
    for i in [1usize, 3] {
        let (x0, x1) = (b.x[i], b.x1(i));
        d.child("Side flap", flap(x0, x1, y, w * 0.45, dir, w * 0.15, w * 0.15, 0.0), b.id[i], [x0, y], [x1, y], 90.0);
    }
}

/// End closures offered by several boxes.
pub(crate) fn end_choice(key: &str, label: &str, default: &str) -> crate::params::ParamSpec {
    crate::params::choice(key, label, "Closures", default, &[("tuck", "Tuck lid"), ("auto", "Auto (crash-lock)"), ("snap", "1-2-3 snap lock"), ("seal", "Glued"), ("open", "Open")], "")
}

/// Applies a closure chosen with `end_choice` to a four-wall tube (lid on panel 0).
pub(crate) fn close(d: &mut Draft, b: &Body, oy: f64, top: bool, how: &str, tg: f64, t: f64) {
    let w = b.w[1];
    match how {
        "auto" => crash_lock(d, b, oy, top, t),
        "snap" => snap_lock(d, b, oy, top, t),
        "seal" => seal(d, b, oy, top, 0, 2, &[1, 3], w, t),
        "open" => {}
        _ => tuck(d, b, oy, top, 0, &[1, 3], w, tg, t),
    }
}

/// Closed polygon with every edge split into steps no longer than `step`.
pub(crate) fn dense(poly: &[P], step: f64) -> Vec<P> {
    let n = poly.len();
    let mut out = Vec::new();
    for i in 0..n {
        let (a, b) = (poly[i], poly[(i + 1) % n]);
        let k = (geom::dist(a, b) / step).ceil().max(1.0) as usize;
        for j in 0..k {
            out.push(geom::lerp(a, b, j as f64 / k as f64));
        }
    }
    out
}

/// Star polygon with `n` points, outer radius `r`, inner radius `ri`, first point straight up.
pub(crate) fn star(c: P, r: f64, ri: f64, n: usize) -> Vec<P> {
    (0..2 * n)
        .map(|k| {
            let a = (-90.0 + 180.0 * k as f64 / n as f64).to_radians();
            let rr = if k % 2 == 0 { r } else { ri };
            [c[0] + rr * a.cos(), c[1] + rr * a.sin()]
        })
        .collect()
}

/// Heart outline of width `w`, top-left at (x, y): two lobes and a point, screen-clockwise.
pub(crate) fn heart(x: f64, y: f64, w: f64) -> Vec<P> {
    let h = w * 0.9;
    let r = w * 0.25;
    let mut v = Vec::new();
    v.extend(geom::arc([x + r, y + r], r, 135.0, 360.0));
    v.extend(geom::arc([x + 3.0 * r, y + r], r, 180.0, 405.0));
    v.push([x + w / 2.0, y + h]);
    geom::dedupe(v)
}

/// Regular polygon with `n` sides of circumradius `r`, first vertex at angle `a0` (degrees).
pub(crate) fn ngon(c: P, r: f64, n: usize, a0: f64) -> Vec<P> {
    (0..n)
        .map(|k| {
            let a = (a0 + 360.0 * k as f64 / n as f64).to_radians();
            [c[0] + r * a.cos(), c[1] + r * a.sin()]
        })
        .collect()
}

/// Trapezoid flap on the edge a→b, `depth` out on the side away from `inside`, inset `ia` at a
/// and `ib` at b.
pub(crate) fn edge_flap(a: P, b: P, inside: P, depth: f64, ia: f64, ib: f64) -> Vec<P> {
    let len = geom::dist(a, b);
    let u = geom::scale(geom::sub(b, a), 1.0 / len);
    let mut n = [u[1], -u[0]];
    if geom::dot(n, geom::sub(inside, a)) > 0.0 {
        n = [-n[0], -n[1]];
    }
    vec![a, geom::add(geom::add(a, geom::scale(u, ia)), geom::scale(n, depth)), geom::add(geom::sub(b, geom::scale(u, ib)), geom::scale(n, depth)), b]
}

/// Points along a→b (a included, b not) shaped as `kind`: "scallop", "wave", "crown", "zigzag"
/// or straight; bumps of about `size` rise to the left of a→b (up for a left-to-right top edge).
pub(crate) fn deco(a: P, b: P, kind: &str, size: f64) -> Vec<P> {
    let len = geom::dist(a, b);
    let k = (len / size).round().max(1.0) as usize;
    let u = geom::scale(geom::sub(b, a), 1.0 / len);
    let n = [u[1], -u[0]];
    let mut v = Vec::new();
    for j in 0..k {
        let s = geom::lerp(a, b, j as f64 / k as f64);
        let e = geom::lerp(a, b, (j + 1) as f64 / k as f64);
        let step = geom::dist(s, e);
        match kind {
            "scallop" => {
                let mut arc = geom::arc_sagitta(s, e, step * 0.4);
                arc.pop();
                v.extend(arc);
            }
            "wave" => {
                for q in 0..12 {
                    let f = q as f64 / 12.0;
                    let off = (f * std::f64::consts::TAU).sin() * step * 0.18;
                    v.push(geom::add(geom::lerp(s, e, f), geom::scale(n, off)));
                }
            }
            "crown" | "zigzag" => {
                v.push(s);
                v.push(geom::add(geom::lerp(s, e, 0.5), geom::scale(n, step * if kind == "crown" { 0.6 } else { 0.35 })));
            }
            _ => v.push(s),
        }
    }
    v
}

/// Regular `n`-gon whose first edge is a→b, lying on the side of `toward`. Vertices start a, b, …
pub(crate) fn ngon_on_edge(a: P, b: P, n: usize, toward: P) -> Vec<P> {
    let s = geom::dist(a, b);
    let m = geom::lerp(a, b, 0.5);
    let u = geom::scale(geom::sub(b, a), 1.0 / s);
    let mut nn = [u[1], -u[0]];
    if geom::dot(nn, geom::sub(toward, m)) < 0.0 {
        nn = [-nn[0], -nn[1]];
    }
    let k = std::f64::consts::PI / n as f64;
    let c = geom::add(m, geom::scale(nn, s / (2.0 * k.tan())));
    let r = s / (2.0 * k.sin());
    let ang = |p: P| (p[1] - c[1]).atan2(p[0] - c[0]);
    let (a0, a1) = (ang(a), ang(b));
    let step = 2.0 * k;
    let mut d = a1 - a0;
    while d > std::f64::consts::PI {
        d -= std::f64::consts::TAU;
    }
    while d < -std::f64::consts::PI {
        d += std::f64::consts::TAU;
    }
    let sg = if d > 0.0 { 1.0 } else { -1.0 };
    (0..n).map(|i| if i == 0 { a } else if i == 1 { b } else { [c[0] + r * (a0 + sg * step * i as f64).cos(), c[1] + r * (a0 + sg * step * i as f64).sin()] }).collect()
}

/// A wall band `len` long and `h` tall at (x, y) with glue tabs along its bottom edge and a glue
/// overlap at its end, for walls that follow a curved base (heart box, round tins).
pub(crate) fn band(d: &mut Draft, piece: &str, x: f64, y: f64, len: f64, h: f64, tab: f64, overlap: f64) -> usize {
    let root = d.piece(piece, "Wall band", geom::rect(x, y, len + overlap, h));
    d.glue_area(geom::rect(x + len, y, overlap, h));
    let tw = (tab * 1.6).max(4.0);
    let k = (len / tw).floor().max(1.0) as usize;
    let step = len / k as f64;
    for i in 0..k {
        let (x0, x1) = (x + i as f64 * step, x + (i + 1) as f64 * step);
        let tb = d.child("Glue tab", flap(x0, x1, y + h, tab, 1.0, step * 0.18, step * 0.18, 0.0), root, [x0, y + h], [x1, y + h], 90.0);
        d.glue(tb);
    }
    root
}

/// Shrinks `poly` about its centroid by `f` (0..1), for overlap tests that must not count touching edges.
pub(crate) fn shrink(poly: &[P], f: f64) -> Vec<P> {
    let c = geom::centroid(poly);
    poly.iter().map(|p| geom::lerp(c, *p, f)).collect()
}

/// True when two polygons overlap by more than touching along an edge.
pub(crate) fn overlap(a: &[P], b: &[P]) -> bool {
    let (a, b) = (shrink(a, 0.995), shrink(b, 0.995));
    if a.iter().any(|p| geom::point_in_poly(*p, &b)) || b.iter().any(|p| geom::point_in_poly(*p, &a)) {
        return true;
    }
    let (n, m) = (a.len(), b.len());
    (0..n).any(|i| (0..m).any(|j| geom::seg_intersect(a[i], a[(i + 1) % n], b[j], b[(j + 1) % m]).is_some()))
}

/// Three-tier Christmas tree, `w` wide and `h` tall, apex at (cx, top), screen-clockwise.
pub(crate) fn tree(cx: f64, top: f64, w: f64, h: f64) -> Vec<P> {
    let r: [P; 7] = [[0.0, 0.0], [0.3, 0.34], [0.15, 0.34], [0.4, 0.63], [0.22, 0.63], [0.5, 0.88], [0.09, 0.88]];
    let mut v: Vec<P> = r.iter().map(|q| [cx + q[0] * w, top + q[1] * h]).collect();
    v.push([cx + 0.09 * w, top + h]);
    v.push([cx - 0.09 * w, top + h]);
    v.extend(r[1..].iter().rev().map(|q| [cx - q[0] * w, top + q[1] * h]));
    v
}

/// `poly` moved (rotated, mirrored if needed) so its edge i → i+1 lies on a→b and the polygon
/// sits on the side of `toward`.
pub(crate) fn on_edge(poly: &[P], i: usize, a: P, b: P, toward: P) -> Vec<P> {
    let n = poly.len();
    let (p, q) = (poly[i], poly[(i + 1) % n]);
    let fit = |src: &[P], p: P, q: P| -> Vec<P> {
        let ang = (b[1] - a[1]).atan2(b[0] - a[0]) - (q[1] - p[1]).atan2(q[0] - p[0]);
        let (s, c) = ang.sin_cos();
        src.iter().map(|v| {
            let (x, y) = (v[0] - p[0], v[1] - p[1]);
            [a[0] + x * c - y * s, a[1] + x * s + y * c]
        }).collect()
    };
    let side = |v: &[P]| geom::cross(geom::sub(b, a), geom::sub(geom::centroid(v), a)) * geom::cross(geom::sub(b, a), geom::sub(toward, a));
    let out = fit(poly, p, q);
    if side(&out) > 0.0 {
        return out;
    }
    let m: Vec<P> = poly.iter().map(|v| [-v[0], v[1]]).collect();
    fit(&m, [-p[0], p[1]], [-q[0], q[1]])
}
