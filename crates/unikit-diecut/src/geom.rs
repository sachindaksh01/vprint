//! Geometry primitives. Everything is in millimetres, flat-sheet coordinates with y pointing down
//! (the way the dieline is drawn on screen). Curves are built as exact arcs / cubic Béziers and
//! flattened to polylines at a fixed tolerance, so every panel edge two panels share has exactly
//! the same points — that is what lets the engine tell creases from cuts by itself.



pub type P = [f64; 2];

/// Flattening tolerance (mm): the largest gap between a true curve and its polyline.
pub const TOL: f64 = 0.02;
pub const EPS: f64 = 1e-6;

pub fn add(a: P, b: P) -> P {
    [a[0] + b[0], a[1] + b[1]]
}
pub fn sub(a: P, b: P) -> P {
    [a[0] - b[0], a[1] - b[1]]
}
pub fn scale(a: P, s: f64) -> P {
    [a[0] * s, a[1] * s]
}
pub fn dist(a: P, b: P) -> f64 {
    (a[0] - b[0]).hypot(a[1] - b[1])
}
pub fn lerp(a: P, b: P, t: f64) -> P {
    [a[0] + (b[0] - a[0]) * t, a[1] + (b[1] - a[1]) * t]
}
pub fn cross(a: P, b: P) -> f64 {
    a[0] * b[1] - a[1] * b[0]
}
pub fn dot(a: P, b: P) -> f64 {
    a[0] * b[0] + a[1] * b[1]
}

/* ───────── affine transforms ───────── */

/// `[a b c d e f]`: (x, y) → (a·x + c·y + e, b·x + d·y + f)
pub type Mat = [f64; 6];
pub const ID: Mat = [1.0, 0.0, 0.0, 1.0, 0.0, 0.0];

pub fn apply(m: Mat, p: P) -> P {
    [m[0] * p[0] + m[2] * p[1] + m[4], m[1] * p[0] + m[3] * p[1] + m[5]]
}
/// `m` then `n`
pub fn then(m: Mat, n: Mat) -> Mat {
    [
        m[0] * n[0] + m[1] * n[2],
        m[0] * n[1] + m[1] * n[3],
        m[2] * n[0] + m[3] * n[2],
        m[2] * n[1] + m[3] * n[3],
        m[4] * n[0] + m[5] * n[2] + n[4],
        m[4] * n[1] + m[5] * n[3] + n[5],
    ]
}
pub fn translate(x: f64, y: f64) -> Mat {
    [1.0, 0.0, 0.0, 1.0, x, y]
}
pub fn rotate(deg: f64) -> Mat {
    let (s, c) = deg.to_radians().sin_cos();
    [c, s, -s, c, 0.0, 0.0]
}
pub fn mirror_x() -> Mat {
    [-1.0, 0.0, 0.0, 1.0, 0.0, 0.0]
}
pub fn mirror_y() -> Mat {
    [1.0, 0.0, 0.0, -1.0, 0.0, 0.0]
}
pub fn map(m: Mat, pts: &[P]) -> Vec<P> {
    pts.iter().map(|&p| apply(m, p)).collect()
}

/* ───────── curve primitives (all return polylines without the start point duplicated) ───────── */

/// Points along a circular arc from angle `a0` to `a1` (degrees, y-down screen angles), both ends included.
pub fn arc(c: P, r: f64, a0: f64, a1: f64) -> Vec<P> {
    let sweep = (a1 - a0).to_radians();
    let steps = if r <= EPS {
        1
    } else {
        // chord error r(1-cos(θ/2)) ≤ TOL
        let max_step = 2.0 * (1.0 - TOL / r).clamp(-1.0, 1.0).acos();
        ((sweep.abs() / max_step.max(1e-3)).ceil() as usize).clamp(2, 720)
    };
    (0..=steps)
        .map(|i| {
            let a = a0.to_radians() + sweep * i as f64 / steps as f64;
            [c[0] + r * a.cos(), c[1] + r * a.sin()]
        })
        .collect()
}

pub fn circle(c: P, r: f64) -> Vec<P> {
    let mut v = arc(c, r, 0.0, 360.0);
    v.pop();
    v
}

/// Arc through `a` and `b` bulging `sagitta` to the left of a→b (negative = right).
pub fn arc_sagitta(a: P, b: P, sagitta: f64) -> Vec<P> {
    let chord = dist(a, b);
    if sagitta.abs() < EPS || chord < EPS {
        return vec![a, b];
    }
    let h = sagitta.abs();
    let r = (chord * chord / 4.0 + h * h) / (2.0 * h);
    let mid = lerp(a, b, 0.5);
    let dir = scale(sub(b, a), 1.0 / chord);
    // left normal in y-down coordinates
    let left = [dir[1], -dir[0]];
    let n = if sagitta > 0.0 { left } else { scale(left, -1.0) };
    let c = sub(mid, scale(n, r - h));
    let ang = |p: P| (p[1] - c[1]).atan2(p[0] - c[0]).to_degrees();
    let (a0, mut a1) = (ang(a), ang(b));
    let apex = add(mid, scale(n, h));
    // choose the sweep that passes through the apex
    let am = ang(apex);
    let within = |s: f64, e: f64, m: f64| {
        let norm = |x: f64| x.rem_euclid(360.0);
        if e >= s { (norm(m - s)) <= norm(e - s) + 1e-9 } else { norm(s - m) <= norm(s - e) + 1e-9 }
    };
    if a1 > a0 {
        if !within(a0, a1, am) {
            a1 -= 360.0;
        }
    } else if !within(a0, a1, am) {
        a1 += 360.0;
    }
    let mut pts = arc(c, r, a0, a1);
    if let Some(f) = pts.first_mut() {
        *f = a;
    }
    if let Some(l) = pts.last_mut() {
        *l = b;
    }
    pts
}

/// Cubic Bézier from p0 to p3, both ends included.
pub fn cubic(p0: P, p1: P, p2: P, p3: P) -> Vec<P> {
    let len = dist(p0, p1) + dist(p1, p2) + dist(p2, p3);
    let steps = ((len / 0.5).ceil() as usize).clamp(4, 400);
    (0..=steps)
        .map(|i| {
            let t = i as f64 / steps as f64;
            let u = 1.0 - t;
            [
                u * u * u * p0[0] + 3.0 * u * u * t * p1[0] + 3.0 * u * t * t * p2[0] + t * t * t * p3[0],
                u * u * u * p0[1] + 3.0 * u * u * t * p1[1] + 3.0 * u * t * t * p2[1] + t * t * t * p3[1],
            ]
        })
        .collect()
}

pub fn rect(x: f64, y: f64, w: f64, h: f64) -> Vec<P> {
    vec![[x, y], [x + w, y], [x + w, y + h], [x, y + h]]
}

/// Rounded rectangle, clockwise on screen, starting at the top edge.
pub fn rounded_rect(x: f64, y: f64, w: f64, h: f64, r: f64) -> Vec<P> {
    let r = r.min(w / 2.0).min(h / 2.0).max(0.0);
    if r < EPS {
        return rect(x, y, w, h);
    }
    let mut v = Vec::new();
    v.extend(arc([x + w - r, y + r], r, -90.0, 0.0));
    v.extend(arc([x + w - r, y + h - r], r, 0.0, 90.0));
    v.extend(arc([x + r, y + h - r], r, 90.0, 180.0));
    v.extend(arc([x + r, y + r], r, 180.0, 270.0));
    dedupe(v)
}

/// Removes consecutive duplicate points (and a closing duplicate).
pub fn dedupe(v: Vec<P>) -> Vec<P> {
    let mut out: Vec<P> = Vec::with_capacity(v.len());
    for p in v {
        if out.last().is_none_or(|q| dist(*q, p) > 1e-9) {
            out.push(p);
        }
    }
    while out.len() > 2 && out.first().zip(out.last()).is_some_and(|(a, b)| dist(*a, *b) < 1e-9) {
        out.pop();
    }
    out
}

/* ───────── measures ───────── */

pub fn area(poly: &[P]) -> f64 {
    let n = poly.len();
    (0..n).map(|i| cross(poly[i], poly[(i + 1) % n])).sum::<f64>() / 2.0
}

pub fn centroid(poly: &[P]) -> P {
    let n = poly.len() as f64;
    let s = poly.iter().fold([0.0, 0.0], |a, p| add(a, *p));
    scale(s, 1.0 / n.max(1.0))
}

pub fn bbox(pts: impl IntoIterator<Item = P>) -> Option<[f64; 4]> {
    let mut b: Option<[f64; 4]> = None;
    for p in pts {
        b = Some(match b {
            None => [p[0], p[1], p[0], p[1]],
            Some(q) => [q[0].min(p[0]), q[1].min(p[1]), q[2].max(p[0]), q[3].max(p[1])],
        });
    }
    b
}

pub fn point_in_poly(p: P, poly: &[P]) -> bool {
    let mut inside = false;
    let n = poly.len();
    let mut j = n.wrapping_sub(1);
    for i in 0..n {
        let (a, b) = (poly[i], poly[j]);
        if (a[1] > p[1]) != (b[1] > p[1]) && p[0] < (b[0] - a[0]) * (p[1] - a[1]) / (b[1] - a[1]) + a[0] {
            inside = !inside;
        }
        j = i;
    }
    inside
}

/// Distance from p to segment ab, and the segment parameter of the closest point.
pub fn seg_dist(p: P, a: P, b: P) -> (f64, f64) {
    let ab = sub(b, a);
    let l2 = dot(ab, ab);
    if l2 < 1e-18 {
        return (dist(p, a), 0.0);
    }
    let t = (dot(sub(p, a), ab) / l2).clamp(0.0, 1.0);
    (dist(p, lerp(a, b, t)), t)
}

/// Proper intersection point of segments ab and cd (touching ends excluded).
pub fn seg_intersect(a: P, b: P, c: P, d: P) -> Option<P> {
    let r = sub(b, a);
    let s = sub(d, c);
    let den = cross(r, s);
    if den.abs() < 1e-12 {
        return None;
    }
    let t = cross(sub(c, a), s) / den;
    let u = cross(sub(c, a), r) / den;
    let e = 1e-9;
    if t > e && t < 1.0 - e && u > e && u < 1.0 - e { Some(lerp(a, b, t)) } else { None }
}

/// True when a closed polyline crosses itself.
pub fn self_intersects(poly: &[P]) -> bool {
    let n = poly.len();
    for i in 0..n {
        let (a, b) = (poly[i], poly[(i + 1) % n]);
        for j in i + 2..n {
            if i == 0 && j == n - 1 {
                continue;
            }
            if seg_intersect(a, b, poly[j], poly[(j + 1) % n]).is_some() {
                return true;
            }
        }
    }
    false
}

/// Grows a closed polygon by `d` (outward for d > 0) with mitred corners, bevelled past 2·d.
pub fn offset(poly: &[P], d: f64) -> Vec<P> {
    let n = poly.len();
    if n < 3 || d.abs() < EPS {
        return poly.to_vec();
    }
    // outward normal of edge i (y-down): for a clockwise-on-screen (positive area) polygon the
    // left normal [dy, -dx] points out
    let sign = if area(poly) > 0.0 { 1.0 } else { -1.0 };
    let normal = |a: P, b: P| {
        let v = sub(b, a);
        let l = v[0].hypot(v[1]).max(1e-12);
        scale([v[1] / l, -v[0] / l], sign)
    };
    let mut out = Vec::with_capacity(n * 2);
    for i in 0..n {
        let prev = poly[(i + n - 1) % n];
        let cur = poly[i];
        let next = poly[(i + 1) % n];
        let n1 = normal(prev, cur);
        let n2 = normal(cur, next);
        let bis = add(n1, n2);
        let bl = bis[0].hypot(bis[1]);
        let cosh = if bl < 1e-9 { 0.0 } else { dot(scale(bis, 1.0 / bl), n1) };
        if bl < 1e-9 || cosh < 0.5 {
            // sharp corner: bevel
            out.push(add(cur, scale(n1, d)));
            out.push(add(cur, scale(n2, d)));
        } else {
            out.push(add(cur, scale(scale(bis, 1.0 / bl), d / cosh)));
        }
    }
    out
}

/// Length of a polyline.
pub fn length(pts: &[P], closed: bool) -> f64 {
    let mut l: f64 = pts.windows(2).map(|w| dist(w[0], w[1])).sum();
    if closed && pts.len() > 2 {
        l += dist(pts[pts.len() - 1], pts[0]);
    }
    l
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn arcs_are_true_to_radius() {
        let a = arc([0.0, 0.0], 10.0, 0.0, 90.0);
        assert!(a.iter().all(|p| (dist(*p, [0.0, 0.0]) - 10.0).abs() < 1e-9));
        assert!(dist(a[0], [10.0, 0.0]) < 1e-9 && dist(*a.last().unwrap(), [0.0, 10.0]) < 1e-9);
    }

    #[test]
    fn sagitta_arc_bulges_the_right_way() {
        let pts = arc_sagitta([0.0, 0.0], [10.0, 0.0], 2.0);
        let top = pts.iter().map(|p| p[1]).fold(f64::MAX, f64::min);
        assert!((top + 2.0).abs() < 0.03, "apex {top}");
        let pts = arc_sagitta([0.0, 0.0], [10.0, 0.0], -2.0);
        let bottom = pts.iter().map(|p| p[1]).fold(f64::MIN, f64::max);
        assert!((bottom - 2.0).abs() < 0.03);
    }

    #[test]
    fn offset_square_grows_evenly() {
        let sq = rect(0.0, 0.0, 10.0, 10.0);
        let o = offset(&sq, 1.0);
        let b = bbox(o.iter().copied()).unwrap();
        assert!((b[0] + 1.0).abs() < 1e-9 && (b[2] - 11.0).abs() < 1e-9);
        let o = offset(&sq.iter().rev().copied().collect::<Vec<_>>(), 1.0);
        let b = bbox(o.iter().copied()).unwrap();
        assert!((b[3] - 11.0).abs() < 1e-9);
    }

    #[test]
    fn rounded_rect_area_matches_formula() {
        let r = rounded_rect(0.0, 0.0, 20.0, 10.0, 2.0);
        let expect = 200.0 - (4.0 - std::f64::consts::PI) * 4.0;
        assert!((area(&r).abs() - expect).abs() < 0.3);
        assert!(!self_intersects(&r));
    }

    #[test]
    fn transforms_compose() {
        let m = then(rotate(90.0), translate(5.0, 0.0));
        let p = apply(m, [1.0, 0.0]);
        assert!(dist(p, [5.0, 1.0]) < 1e-9);
    }
}
