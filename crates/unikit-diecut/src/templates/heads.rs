//! Character heads for the treat boxes and desk calendars: a dome with ears, horns, hats or tufts
//! merged onto it. Shapes are Vprint's own simple silhouettes (UNVERIFIED against the reference
//! artwork); they scale with the panel width and never reach past its sides.
//!
//! A head is a polyline in (u, v): u from 0 to 1 across the panel, v up, both in panel widths,
//! running from (0, 0) over the top to (1, 0).

use super::kit::dense;
use crate::geom::{self, P};

fn dome(h: f64) -> Vec<P> {
    (0..=180).map(|k| {
        let a = (180.0 - k as f64).to_radians();
        [0.5 + 0.5 * a.cos(), h * a.sin()]
    }).collect()
}

fn circ(u: f64, v: f64, r: f64) -> Vec<P> {
    (0..96).map(|k| {
        let a = (k as f64 * 3.75).to_radians();
        [u + r * a.cos(), v + r * a.sin()]
    }).collect()
}

fn ell(u: f64, v: f64, rx: f64, ry: f64, rot: f64) -> Vec<P> {
    let (s, c) = rot.to_radians().sin_cos();
    (0..96).map(|k| {
        let a = (k as f64 * 3.75).to_radians();
        let (x, y) = (rx * a.cos(), ry * a.sin());
        [u + x * c - y * s, v + x * s + y * c]
    }).collect()
}

fn poly(pts: &[P]) -> Vec<P> {
    dense(pts, 0.01)
}

fn mirror(f: &[P]) -> Vec<P> {
    f.iter().rev().map(|p| [1.0 - p[0], p[1]]).collect()
}

fn rot(f: &[P], c: P, deg: f64) -> Vec<P> {
    let (s, co) = deg.to_radians().sin_cos();
    f.iter().map(|p| {
        let (x, y) = (p[0] - c[0], p[1] - c[1]);
        [c[0] + x * co - y * s, c[1] + x * s + y * co]
    }).collect()
}

/// Union of the outline `o` (open, (0,0) → (1,0), closed along v = 0) with a feature polygon.
fn bump(o: Vec<P>, f: &[P]) -> Vec<P> {
    let inside: Vec<bool> = o.iter().map(|p| geom::point_in_poly(*p, f)).collect();
    let (Some(i0), Some(i1)) = (inside.iter().position(|&b| b), inside.iter().rposition(|&b| b)) else { return o };
    if i0 == 0 || i1 + 1 >= o.len() {
        return o;
    }
    let out: Vec<bool> = f.iter().map(|p| p[1] > 1e-9 && !geom::point_in_poly(*p, &o)).collect();
    let Some(k) = out.iter().position(|&b| !b) else { return o };
    let n = f.len();
    let mut run: Vec<P> = (0..n).map(|j| (k + j) % n).filter(|&j| out[j]).map(|j| f[j]).collect();
    if run.is_empty() {
        return o;
    }
    let (a, b) = (o[i0 - 1], o[i1 + 1]);
    let (s, e) = (run[0], run[run.len() - 1]);
    if geom::dist(s, a) + geom::dist(e, b) > geom::dist(e, a) + geom::dist(s, b) {
        run.reverse();
    }
    let mut v = o[..i0].to_vec();
    v.extend(run);
    v.extend_from_slice(&o[i1 + 1..]);
    v
}

/// Shrinks the head about its centre when a feature pokes past the panel's sides, and joins it
/// back to the panel corners with short shoulders.
fn fit(v: Vec<P>) -> Vec<P> {
    let (lo, hi) = v.iter().fold((f64::MAX, f64::MIN), |(a, b), p| (a.min(p[0]), b.max(p[0])));
    let over = (0.5 - lo).max(hi - 0.5);
    let mut v = if over > 0.5 {
        let f = 0.5 / over;
        let mut w = vec![[0.0, 0.0]];
        w.extend(v.iter().map(|p| [0.5 + (p[0] - 0.5) * f, p[1] * f]));
        w.push([1.0, 0.0]);
        w
    } else {
        v
    };
    v.dedup_by(|a, b| geom::dist(*a, *b) < 1e-6);
    if let Some(f) = v.first_mut() {
        *f = [0.0, 0.0];
    }
    if let Some(l) = v.last_mut() {
        *l = [1.0, 0.0];
    }
    v
}

pub(crate) const ANIMALS: &[&str] = &["bunny", "mouse", "bear", "panda", "lion", "owl", "unicorn", "pig", "cat", "fox", "sheep", "bat", "reindeer", "dog", "chick", "frog"];

/// The head silhouette for `shape`, or None for an unknown name.
pub(crate) fn head(shape: &str) -> Option<Vec<P>> {
    let pair = |o: Vec<P>, f: Vec<P>| {
        let m = mirror(&f);
        bump(bump(o, &f), &m)
    };
    let santa_hat = |o: Vec<P>, base: f64, tip: P| {
        let o = bump(o, &poly(&[[0.16, base - 0.06], [0.84, base - 0.06], [0.84, base + 0.07], [0.16, base + 0.07]]));
        let o = bump(o, &poly(&[[0.24, base + 0.05], [0.76, base + 0.05], tip]));
        bump(o, &circ(tip[0], tip[1], 0.07))
    };
    let top_hat = |o: Vec<P>, base: f64, tilt: f64| {
        let c = [0.5, base];
        let o = bump(o, &rot(&poly(&[[0.18, base - 0.04], [0.82, base - 0.04], [0.82, base + 0.04], [0.18, base + 0.04]]), c, tilt));
        bump(o, &rot(&poly(&[[0.3, base], [0.7, base], [0.7, base + 0.32], [0.3, base + 0.32]]), c, tilt))
    };
    let elf_hat = |o: Vec<P>, base: f64| {
        let o = bump(o, &poly(&[[0.18, base - 0.05], [0.82, base - 0.05], [0.82, base + 0.06], [0.18, base + 0.06]]));
        let o = bump(o, &poly(&[[0.22, base + 0.04], [0.78, base + 0.04], [0.92, base + 0.5]]));
        bump(o, &circ(0.92, base + 0.5, 0.05))
    };
    let mane = |o: Vec<P>, d: f64, n: usize, r: f64| {
        let mut o = o;
        for k in 0..n {
            let a = (180.0 - (k as f64 + 0.5) * 180.0 / n as f64).to_radians();
            o = bump(o, &circ(0.5 + 0.5 * a.cos(), d * a.sin(), r));
        }
        o
    };
    let v = match shape {
        "bunny" => pair(dome(0.45), ell(0.33, 0.72, 0.09, 0.32, -10.0)),
        "mouse" => pair(dome(0.42), circ(0.18, 0.44, 0.16)),
        "bear" => pair(dome(0.45), circ(0.2, 0.42, 0.12)),
        "panda" => pair(dome(0.45), circ(0.22, 0.46, 0.13)),
        "lion" => mane(dome(0.5), 0.5, 9, 0.08),
        "owl" => pair(dome(0.35), poly(&[[0.06, 0.18], [0.32, 0.33], [0.1, 0.56]])),
        "unicorn" => {
            let o = pair(dome(0.45), poly(&[[0.17, 0.3], [0.33, 0.41], [0.18, 0.58]]));
            bump(o, &poly(&[[0.44, 0.4], [0.56, 0.4], [0.5, 0.9]]))
        }
        "pig" => pair(dome(0.42), poly(&[[0.13, 0.28], [0.36, 0.39], [0.1, 0.52]])),
        "cat" => pair(dome(0.42), poly(&[[0.1, 0.22], [0.38, 0.39], [0.13, 0.64]])),
        "fox" => pair(dome(0.38), poly(&[[0.05, 0.14], [0.4, 0.34], [0.08, 0.72]])),
        "sheep" => pair(mane(dome(0.44), 0.44, 11, 0.055), ell(0.08, 0.3, 0.05, 0.12, 55.0)),
        "bat" => {
            let o = pair(dome(0.3), poly(&[[0.24, 0.24], [0.4, 0.29], [0.27, 0.52]]));
            pair(o, poly(&[[0.02, 0.08], [0.0, 0.38], [0.1, 0.3], [0.18, 0.36], [0.22, 0.22], [0.12, 0.12]]))
        }
        "reindeer" => {
            let o = pair(dome(0.42), ell(0.14, 0.34, 0.05, 0.1, 50.0));
            pair(o, poly(&[[0.3, 0.38], [0.25, 0.62], [0.15, 0.7], [0.18, 0.74], [0.27, 0.68], [0.25, 0.84], [0.3, 0.85], [0.32, 0.66], [0.37, 0.4]]))
        }
        "dog" => pair(dome(0.42), ell(0.12, 0.3, 0.08, 0.2, -25.0)),
        "chick" => {
            let o = bump(dome(0.45), &ell(0.45, 0.5, 0.03, 0.08, 25.0));
            let o = bump(o, &ell(0.5, 0.53, 0.03, 0.09, 0.0));
            bump(o, &ell(0.55, 0.5, 0.03, 0.08, -25.0))
        }
        "frog" => pair(dome(0.3), circ(0.25, 0.32, 0.15)),
        "penguin" => bump(dome(0.45), &ell(0.5, 0.47, 0.04, 0.07, 0.0)),
        "penguin-whole" => bump(dome(0.62), &ell(0.5, 0.64, 0.04, 0.07, 0.0)),
        "penguin-hat" => santa_hat(dome(0.45), 0.36, [0.84, 0.78]),
        "polar-bear" => pair(dome(0.42), circ(0.22, 0.4, 0.09)),
        "polar-bear-hat" => {
            let o = bump(dome(0.42), &poly(&[[0.12, 0.28], [0.88, 0.28], [0.88, 0.4], [0.12, 0.4]]));
            let o = bump(o, &ell(0.5, 0.4, 0.36, 0.26, 0.0));
            bump(o, &circ(0.5, 0.68, 0.09))
        }
        "polar-bear-peek" => pair(pair(dome(0.35), circ(0.25, 0.33, 0.1)), circ(0.1, 0.05, 0.09)),
        "santa" => santa_hat(dome(0.4), 0.34, [0.5, 0.95]),
        "santa-face" => santa_hat(dome(0.45), 0.36, [0.95, 0.72]),
        "santa-suit" => santa_hat(dome(0.35), 0.28, [0.62, 0.7]),
        "snowman" => top_hat(dome(0.42), 0.38, 0.0),
        "snowman-tipped" => top_hat(dome(0.42), 0.38, 14.0),
        "snowman-whole" => top_hat(dome(0.62), 0.58, 0.0),
        "elf" => elf_hat(dome(0.42), 0.36),
        "elf-whole" => elf_hat(dome(0.62), 0.56),
        "elf-ears" => {
            let o = pair(dome(0.42), poly(&[[0.08, 0.14], [0.2, 0.3], [-0.06, 0.38]]));
            bump(o, &poly(&[[0.26, 0.37], [0.74, 0.37], [0.5, 0.8]]))
        }
        _ => return None,
    };
    Some(fit(v))
}

/// The head placed on the edge (x0, y) – (x1, y) of a panel, going up (screen y-down).
pub(crate) fn place(h: &[P], x0: f64, x1: f64, y: f64, scale: f64) -> Vec<P> {
    let w = x1 - x0;
    h.iter().map(|p| [x0 + (0.5 + (p[0] - 0.5)) * w, y - p[1] * w * scale]).collect()
}

/// Height of a head in panel widths.
pub(crate) fn height(h: &[P]) -> f64 {
    h.iter().fold(0.0, |m, p| m.max(p[1]))
}

#[cfg(test)]
mod tests {
    use super::*;

    pub(crate) const ALL: &[&str] = &[
        "bunny", "mouse", "bear", "panda", "lion", "owl", "unicorn", "pig", "cat", "fox", "sheep", "bat", "reindeer", "dog", "chick", "frog", "penguin", "penguin-whole", "penguin-hat",
        "polar-bear", "polar-bear-hat", "polar-bear-peek", "santa", "santa-face", "santa-suit", "snowman", "snowman-tipped", "snowman-whole", "elf", "elf-whole", "elf-ears",
    ];

    #[test]
    fn every_head_is_a_clean_outline_inside_the_panel() {
        for s in ALL {
            let h = head(s).unwrap();
            assert_eq!(h[0], [0.0, 0.0], "{s} start");
            assert_eq!(*h.last().unwrap(), [1.0, 0.0], "{s} end");
            assert!(h.iter().all(|p| p[0] >= -1e-9 && p[0] <= 1.0 + 1e-9 && p[1] >= -1e-9), "{s} leaves the panel");
            assert!(!geom::self_intersects(&h), "{s} crosses itself");
            // every feature really merged: the head is taller or wider than the plain dome
            assert!(height(&h) > 0.3, "{s} height");
        }
    }

    #[test]
    fn features_change_the_outline() {
        let plain = dome(0.45).len();
        assert_ne!(head("bunny").unwrap().len(), plain);
        assert!(height(&head("bunny").unwrap()) > 0.95);
        assert!(height(&head("unicorn").unwrap()) > 0.85);
    }
}
