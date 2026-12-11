//! More boxes: auto and snap-lock bottoms, gable boxes, drawer, heart, hexagon, shoulder,
//! exploding box, mailers, triangle, handbag, pyramid and gingerbread houses.
//! Proportions that do not come from a measured reference are Vprint's own (UNVERIFIED).

use super::kit::{self, Body};
use super::{Fx, flap, measure_param, outer};
use crate::geom::{self, P};
use crate::model::Draft;
use crate::params::{self, IN, ParamSpec, Params};

type R = Result<(), String>;

fn none(_: usize, _: f64, _: f64) -> Option<Vec<P>> {
    None
}

fn lwh(l: (f64, f64, f64), w: (f64, f64, f64), h: (f64, f64, f64)) -> Vec<ParamSpec> {
    vec![
        params::len("L", "Length (L)", "Dimensions", l.0, l.1, l.2, ""),
        params::len("W", "Width (W)", "Dimensions", w.0, w.1, w.2, ""),
        params::len("H", "Height (H)", "Dimensions", h.0, h.1, h.2, ""),
    ]
}

fn glue_param() -> ParamSpec {
    params::len("glue", "Glue flap", "Flaps", 0.5, 0.25, 1.0, "")
}

fn check_tongue(tg: f64, h: f64) -> R {
    if tg > h * 0.45 { Err(format!("The tuck tongue ({tg:.1} mm) is too long for a {h:.1} mm tall box.")) } else { Ok(()) }
}

fn dims(d: &mut Draft, b: &Body, front: usize) {
    d.dim([b.x[front], b.h * 0.5], [b.x1(front), b.h * 0.5], "L", 0.0);
    d.dim([b.x[front + 1] + b.w[front + 1] * 0.5, 0.0], [b.x[front + 1] + b.w[front + 1] * 0.5, b.h], "H", 0.0);
}

/* ───────── four-wall cartons with a choice of ends ───────── */

fn carton_params(top: &str, bottom: &str) -> Vec<ParamSpec> {
    let mut v = lwh((4.5, 0.75, 16.0), (2.2, 0.75, 12.0), (6.5, 0.75, 20.0));
    v.extend([measure_param(), glue_param(), params::len("tongue", "Tuck tongue", "Flaps", 0.0, 0.0, 1.5, "0 = automatic."), kit::end_choice("top", "Top", top), kit::end_choice("bottom", "Bottom", bottom)]);
    v
}

fn carton(p: &Params, d: &mut Draft) -> R {
    let (l, w, h) = outer(p);
    let t = p.n("t");
    let tg = kit::tongue(p, h);
    check_tongue(tg, h)?;
    let b = kit::body(d, "Carton", &[("Back", l), ("Side", w), ("Front", l), ("Side", w)], h, p.n("glue"), 90.0, 0.0, 0.0, &none);
    kit::close(d, &b, 0.0, true, p.s("top"), tg, t);
    kit::close(d, &b, 0.0, false, p.s("bottom"), tg, t);
    dims(d, &b, 2);
    Ok(())
}

pub static TUCK_TOP_AUTO_BOTTOM: Fx = Fx {
    id: "tuck-top-auto-bottom",
    name: "Tuck-Top Auto-Bottom",
    summary: "Carton with a tuck lid and a crash-lock bottom that springs square when opened.",
    params: || carton_params("tuck", "auto"),
    build: carton,
};
pub static AUTO_BOTTOM: Fx = Fx {
    id: "auto-bottom",
    name: "Auto-Bottom Lock",
    summary: "Crash-lock (auto) bottom carton with a glued top; every end can be changed.",
    params: || carton_params("seal", "auto"),
    build: carton,
};
pub static SNAP_LOCK_BOTTOM: Fx = Fx {
    id: "snap-lock-bottom",
    name: "Tuck-Top Snap-Lock",
    summary: "Carton with a tuck lid and a 1-2-3 snap-lock bottom, no glue at the bottom.",
    params: || carton_params("tuck", "snap"),
    build: carton,
};

/* ───────── gable boxes ───────── */

const GABLE_PITCH: f64 = 50.0;

fn gable_params(carton: bool) -> Vec<ParamSpec> {
    let mut v = lwh((3.0, 1.25, 12.0), (2.0, 1.0, 8.0), (3.0, 1.25, 14.0));
    v.push(measure_param());
    if carton {
        v.push(params::len("fin", "Top seal strip", "Top", 0.375, 0.25, 1.0, "The strip the four sides are glued together at the top."));
    } else {
        v.push(params::len("handle", "Handle height", "Top", 1.25, 0.6, 3.0, "Height of the handle strips above the roof."));
        v.push(params::choice("gableTop", "Handle", "Top", "plain", &[("plain", "Plain with hand slot"), ("ribbon", "Scalloped with ribbon holes")], ""));
        v.push(params::choice("gableFront", "Front window", "Features", "none", &[("none", "None"), ("starburst", "Starburst"), ("heart", "Heart"), ("circle", "Circle")], "A window cut in the front panel."));
    }
    v.push(glue_param());
    v.push(kit::end_choice("bottom", "Bottom", "auto"));
    v
}

fn gable(p: &Params, d: &mut Draft, carton: bool) -> R {
    let (l, w, h) = outer(p);
    let t = p.n("t");
    let a = GABLE_PITCH.to_radians();
    let gh = (w / 2.0) / a.sin();
    let glue = p.n("glue");
    let b = kit::body(d, if carton { "Gable carton" } else { "Gable box" }, &[("Back", l), ("Side", w), ("Front", l), ("Side", w)], h, glue, 90.0, 0.0, 0.0, &none);
    let top = if carton { p.n("fin") } else { p.n("handle") };
    let mut roofs = [0usize; 4];
    for i in [0usize, 2] {
        let (x0, x1) = (b.x[i], b.x1(i));
        let roof = d.child("Roof", geom::rect(x0, -gh, l, gh), b.id[i], [x0, 0.0], [x1, 0.0], GABLE_PITCH);
        roofs[i] = roof;
        let mut hp = vec![[x0, -gh], [x0, -gh - top]];
        let ribbon = !carton && p.s("gableTop") == "ribbon";
        if ribbon {
            hp.extend(kit::deco([x0, -gh - top], [x1, -gh - top], "scallop", (0.45 * IN).min(l / 3.0)));
        }
        hp.extend([[x1, -gh - top], [x1, -gh]]);
        d.child(if carton { "Seal strip" } else { "Handle" }, geom::dedupe(hp), roof, [x0, -gh], [x1, -gh], -GABLE_PITCH);
        if !carton {
            let yc = -gh - top * 0.5;
            if ribbon {
                let r = (0.08 * IN).min(top * 0.15);
                for xc in [x0 + l * 0.4, x1 - l * 0.4] {
                    d.cut(geom::circle([xc, yc], r), true);
                }
            } else {
                let (sw, sh) = ((3.5 * IN).min(l * 0.5), (0.8 * IN).min(top * 0.4));
                d.cut(geom::rounded_rect(x0 + (l - sw) / 2.0, yc - sh / 2.0, sw, sh, sh / 2.0), true);
            }
        }
    }
    // the gussets: a centre triangle and two side triangles that fold under the roofs
    let side_fold = -(180.0 - (a.sin() * a.sin()).acos().to_degrees());
    for i in [1usize, 3] {
        let (x0, x1) = (b.x[i], b.x1(i));
        let xm = (x0 + x1) / 2.0;
        let c = d.child("Gusset", vec![[x0, 0.0], [x1, 0.0], [xm, -gh]], b.id[i], [x0, 0.0], [x1, 0.0], GABLE_PITCH);
        let lt = d.child("Gusset fold", vec![[x0, 0.0], [xm, -gh], [x0, -gh]], c, [x0, 0.0], [xm, -gh], side_fold);
        let rt = d.child("Gusset fold", vec![[x1, 0.0], [x1, -gh], [xm, -gh]], c, [x1, 0.0], [xm, -gh], side_fold);
        d.fold_line([x0, 0.0], [x0, -gh]);
        if i == 1 {
            d.fold_line([x1, 0.0], [x1, -gh]);
        }
        if carton {
            for (s, e, par) in [(x0, xm, lt), (xm, x1, rt)] {
                d.child("Seal strip", geom::rect(s, -gh - top, e - s, top), par, [s, -gh], [e, -gh], -GABLE_PITCH);
            }
        }
    }
    // the glue flap carries on up the back roof's free edge
    let x0 = b.x[0];
    let gi = (glue * 0.6).min(gh * 0.2);
    let g = d.child("Glue flap", vec![[x0, 0.0], [x0 - glue, -gi], [x0 - glue, -gh + gi], [x0, -gh]], roofs[0], [x0, 0.0], [x0, -gh], 90.0);
    d.glue(g);
    if !carton {
        let (x0, x1) = (b.x[2], b.x1(2));
        let c = [(x0 + x1) / 2.0, h * 0.45];
        let r = (l.min(h) * 0.28).min(1.5 * IN);
        match p.s("gableFront") {
            "starburst" => d.cut(kit::star(c, r, r * 0.72, 12), true),
            "heart" => d.cut(kit::heart(c[0] - r, c[1] - r * 0.9, 2.0 * r), true),
            "circle" => d.cut(geom::circle(c, r * 0.9), true),
            _ => {}
        }
    }
    kit::close(d, &b, 0.0, false, p.s("bottom"), kit::tongue(p, h), t);
    dims(d, &b, 2);
    Ok(())
}

pub static GABLE_BOX: Fx = Fx {
    id: "gable-box",
    name: "Gable Top Box",
    summary: "Gift box whose roof panels meet in a handle; the sides fold in as gussets.",
    params: || gable_params(false),
    build: |p, d| gable(p, d, false),
};
pub static GABLE_CARTON: Fx = Fx {
    id: "gable-carton",
    name: "Gable Carton Box",
    summary: "Milk-carton style gable top with a glued seal strip; crash-lock bottom.",
    params: || gable_params(true),
    build: |p, d| gable(p, d, true),
};

/* ───────── drawer box ───────── */

pub static DRAWER_BOX: Fx = Fx {
    id: "drawer-box",
    name: "Drawer Box",
    summary: "A tray that slides in a sleeve, with a pull and thumb notches.",
    params: || {
        let mut v = lwh((4.5, 1.0, 14.0), (3.0, 1.0, 12.0), (1.3, 0.4, 6.0));
        v.extend([
            measure_param(),
            params::len("gap", "Sleeve clearance", "Fit", 0.04, 0.0, 0.2, "Room between the drawer and the sleeve, each side."),
            params::choice("pull", "Pull", "Features", "hole", &[("hole", "Finger hole"), ("ribbon", "Ribbon holes"), ("none", "None")], ""),
            params::flag("notch", "Thumb notches", "Features", true, "Half-round notches at both ends of the sleeve top."),
            glue_param(),
        ]);
        v
    },
    build: |p, d| {
        let (l, w, h) = outer(p);
        let t = p.n("t");
        super::tray::tray(d, "Drawer", 0.0, 0.0, l, w, h, t);
        let yc = h + w / 2.0;
        match p.s("pull") {
            "hole" => d.cut(geom::circle([h * 0.5, yc], (h * 0.22).min(w * 0.12).min(0.25 * IN)), true),
            "ribbon" => {
                let r = (h * 0.08).min(0.06 * IN);
                for dy in [-1.0, 1.0] {
                    d.cut(geom::circle([h * 0.5, yc + dy * (w * 0.08).max(3.0 * r)], r), true);
                }
            }
            _ => {}
        }
        let c = p.n("gap");
        let (sw, sh, sl) = (w + 2.0 * c + t, h + 2.0 * c + t, l + t);
        let notch = p.b("notch");
        let r = (0.35 * IN).min(sw * 0.2).min(sl * 0.15);
        let shape = move |i: usize, x0: f64, x1: f64| -> Option<Vec<P>> {
            (notch && i == 2).then(|| {
                let xm = (x0 + x1) / 2.0;
                let mut v = vec![[x0, 0.0], [xm - r, 0.0]];
                v.extend(geom::arc([xm, 0.0], r, 180.0, 0.0));
                v.extend([[x1, 0.0], [x1, sl], [xm + r, sl]]);
                v.extend(geom::arc([xm, sl], r, 0.0, -180.0));
                v.push([x0, sl]);
                geom::dedupe(v)
            })
        };
        let ox = l + 2.0 * h + 12.0;
        let b = kit::body(d, "Sleeve", &[("Bottom", sw), ("Side", sh), ("Top", sw), ("Side", sh)], sl, p.n("glue"), 90.0, ox, 0.0, &shape);
        d.dim([h, -6.0], [h + l, -6.0], "L", 0.0);
        d.dim([b.x[2], sl + 6.0], [b.x1(2), sl + 6.0], "Sleeve", 0.0);
        Ok(())
    },
};

/* ───────── heart box ───────── */

fn heart_shape(x: f64, y: f64, l: f64, w: f64) -> Vec<P> {
    let k = w / (0.9 * l);
    kit::heart(0.0, 0.0, l).into_iter().map(|p| [x + p[0], y + p[1] * k]).collect()
}

pub static HEART_BOX: Fx = Fx {
    id: "heart-box",
    name: "Heart Box",
    summary: "Heart base and lid with wall bands glued on with tabs.",
    params: || {
        let mut v = lwh((5.0, 1.5, 12.0), (5.0, 1.5, 12.0), (1.5, 0.4, 6.0));
        v.extend([params::len("lid", "Lid rim", "Lid", 0.6, 0.25, 3.0, "Height of the lid's wall band."), params::len("gap", "Lid clearance", "Lid", 0.04, 0.0, 0.2, "")]);
        v
    },
    build: |p, d| {
        let (l, w, h) = (p.n("L"), p.n("W"), p.n("H"));
        let t = p.n("t");
        let lid = p.n("lid").min(h);
        let base = heart_shape(0.0, 0.0, l, w);
        let grow = t + p.n("gap");
        // the lid heart: the base grown by the clearance all round (scaled, so the cusp stays clean)
        let top = heart_shape(l + 20.0, 0.0, l + 2.0 * grow, w + 2.0 * grow);
        let (bl, tl) = (geom::length(&base, true), geom::length(&top, true));
        d.piece("Base", "Base", base);
        d.piece("Lid", "Lid", top);
        let tab = (0.3 * IN).min(h * 0.4);
        let y0 = w + 2.0 * grow + 15.0;
        kit::band(d, "Base wall", 0.0, y0, bl, h, tab, 0.5 * IN);
        kit::band(d, "Lid rim", 0.0, y0 + h + tab + 12.0, tl, lid, (0.3 * IN).min(lid * 0.5), 0.5 * IN);
        d.flat_only();
        d.dim([0.0, -6.0], [l, -6.0], "L", 0.0);
        Ok(())
    },
};

/* ───────── prisms (hexagon) ───────── */

fn check_hex(l: f64, w: f64) -> R {
    if w < l * 0.5 || w > l * 1.2 {
        return Err(format!("Across flats ({w:.1} mm) must be between half and 1.2 × across corners ({l:.1} mm); a regular hexagon is 0.866 ×."));
    }
    Ok(())
}

/// Hexagon L across the corners and W across the flats, clockwise on screen, top edge first.
fn hexagon(l: f64, w: f64) -> Vec<P> {
    vec![[-l / 4.0, -w / 2.0], [l / 4.0, -w / 2.0], [l / 2.0, 0.0], [l / 4.0, w / 2.0], [-l / 4.0, w / 2.0], [-l / 2.0, 0.0]]
}

fn interior(poly: &[P], i: usize) -> f64 {
    let n = poly.len();
    let (a, b, c) = (poly[(i + n - 1) % n], poly[i], poly[(i + 1) % n]);
    let (u, v) = (geom::sub(a, b), geom::sub(c, b));
    (geom::dot(u, v) / (geom::dist(a, b) * geom::dist(c, b))).clamp(-1.0, 1.0).acos().to_degrees()
}

/// Closed end of a prism: the base polygon hinged on panel `k` with a tongue on the far edge,
/// small dust flaps on every other wall, insets kept clear of the base polygon.
fn prism_end(d: &mut Draft, b: &Body, poly: &[P], top: bool, k: usize, tg: f64) {
    let n = poly.len();
    let y = if top { 0.0 } else { b.h };
    let dir = if top { -1.0 } else { 1.0 };
    let (x0, x1) = (b.x[k], b.x1(k));
    let lid = kit::on_edge(poly, k, [x0, y], [x1, y], [x0, y + dir]);
    let li = d.child(if top { "Top lid" } else { "Bottom" }, lid.clone(), b.id[k], [x0, y], [x1, y], 90.0);
    let far = (k + n / 2) % n;
    let (fa, fb) = (lid[far], lid[(far + 1) % n]);
    let c = geom::centroid(&lid);
    let tl = geom::dist(fa, fb);
    if tg > 0.0 {
        d.child("Tongue", kit::edge_flap(fa, fb, c, tg, tg.min(tl * 0.25), tg.min(tl * 0.25)), li, fa, fb, 90.0);
    }
    let minw = b.w.iter().copied().fold(f64::MAX, f64::min);
    let depth = (minw * 0.3).min(0.6 * IN);
    for j in 0..n {
        if j == k {
            continue;
        }
        let clear = |vert: usize| {
            let phi = interior(poly, vert);
            (depth / (180.0 - phi).to_radians().tan().max(0.05)).min(b.w[j] * 0.45)
        };
        let in0 = if (j + n - 1) % n == k { clear(j) } else { depth * 0.35 };
        let in1 = if (j + 1) % n == k { clear((j + 1) % n) } else { depth * 0.35 };
        d.child("Dust flap", flap(b.x[j], b.x1(j), y, depth, dir, in0.min(b.w[j] * 0.45), in1.min(b.w[j] * 0.45), 0.0), b.id[j], [b.x[j], y], [b.x1(j), y], 90.0);
    }
}

fn prism(d: &mut Draft, piece: &str, poly: &[P], h: f64, glue: f64, ox: f64) -> Body {
    let n = poly.len();
    let names: Vec<String> = (0..n).map(|i| format!("Wall {}", i + 1)).collect();
    let panels: Vec<(&str, f64)> = (0..n).map(|i| (names[i].as_str(), geom::dist(poly[i], poly[(i + 1) % n]))).collect();
    let folds: Vec<f64> = (0..n).map(|i| 180.0 - interior(poly, i)).collect();
    kit::body_folds(d, piece, &panels, h, glue, &folds, ox, 0.0, &none)
}

pub static HEX_BOX: Fx = Fx {
    id: "hex-box",
    name: "Hexagon Box",
    summary: "Six-sided box with tuck lids top and bottom; L across the corners, W across the flats.",
    params: || {
        let mut v = vec![
            params::len("L", "Across corners (L)", "Dimensions", 5.0, 1.5, 14.0, ""),
            params::len("W", "Across flats (W)", "Dimensions", 4.3, 1.0, 12.0, "L × 0.866 makes a regular hexagon."),
            params::len("H", "Height (H)", "Dimensions", 3.5, 0.75, 14.0, ""),
        ];
        v.extend([glue_param(), params::len("tongue", "Tuck tongue", "Flaps", 0.0, 0.0, 1.5, "0 = automatic.")]);
        v
    },
    build: |p, d| {
        let (l, w, h) = (p.n("L"), p.n("W"), p.n("H"));
        check_hex(l, w)?;
        let poly = hexagon(l, w);
        let tg = kit::tongue(p, h).min(w * 0.3);
        check_tongue(tg, h)?;
        let b = prism(d, "Hexagon box", &poly, h, p.n("glue"), 0.0);
        prism_end(d, &b, &poly, true, 3, tg);
        prism_end(d, &b, &poly, false, 0, tg);
        d.dim([b.x[0], h * 0.5], [b.x1(0), h * 0.5], "side", 0.0);
        Ok(())
    },
};

/// A tray on any convex polygon: the base, a wall on every edge, a glue flap on each wall's
/// right-hand side tucked into the gap before the next wall.
fn poly_tray(d: &mut Draft, piece: &str, poly: &[P], h: f64) {
    let n = poly.len();
    let base = d.piece(piece, "Base", poly.to_vec());
    let c = geom::centroid(poly);
    for i in 0..n {
        let (a, b) = (poly[i], poly[(i + 1) % n]);
        let len = geom::dist(a, b);
        let u = geom::scale(geom::sub(b, a), 1.0 / len);
        let mut nn = [u[1], -u[0]];
        if geom::dot(nn, geom::sub(a, c)) < 0.0 {
            nn = [-nn[0], -nn[1]];
        }
        let up = |p: P, r: f64| geom::add(p, geom::scale(nn, r));
        let wall = d.child("Wall", vec![a, b, up(b, h), up(a, h)], base, a, b, 90.0);
        let psi = 180.0 - interior(poly, (i + 1) % n);
        let f = (0.5 * IN).min(len * 0.45).min(h * 0.8 / 1.9);
        let e = (h * 0.06).min(2.0);
        let cot = 1.0 / (psi * 0.8).to_radians().tan();
        let side = |r: f64, k: f64| geom::add(up(b, r), geom::scale(u, k));
        let fl = vec![side(e, 0.0), side(e + f * cot, f), side(h - e, f), side(h, 0.0)];
        let g = d.child("Glue flap", fl, wall, up(b, e), up(b, h), psi);
        d.glue(g);
    }
}

pub static HEX_TRAY_LID: Fx = Fx {
    id: "hex-tray-lid",
    name: "Hexagon Box + Lid",
    summary: "Hexagonal tray and a lid that fits over it, each with glued corner flaps.",
    params: || {
        vec![
            params::len("L", "Across corners (L)", "Dimensions", 5.0, 1.5, 14.0, ""),
            params::len("W", "Across flats (W)", "Dimensions", 4.3, 1.0, 12.0, "L × 0.866 makes a regular hexagon."),
            params::len("H", "Height (H)", "Dimensions", 3.5, 0.5, 10.0, ""),
            params::len("lid", "Lid depth", "Lid", 1.0, 0.25, 4.0, ""),
            params::len("gap", "Lid clearance", "Lid", 0.04, 0.0, 0.2, ""),
        ]
    },
    build: |p, d| {
        let (l, w, h) = (p.n("L"), p.n("W"), p.n("H"));
        let grow = p.n("t") + p.n("gap");
        check_hex(l, w)?;
        let base = hexagon(l, w);
        poly_tray(d, "Tray", &base, h);
        let lid: Vec<P> = geom::offset(&base, grow).into_iter().map(|q| [q[0] + l + 2.0 * h + p.n("lid") * 2.0 + 20.0, q[1]]).collect();
        poly_tray(d, "Lid", &lid, p.n("lid").min(h));
        d.dim([-l / 2.0, w / 2.0 + h + 8.0], [l / 2.0, w / 2.0 + h + 8.0], "L", 0.0);
        Ok(())
    },
};

/* ───────── shoulder box ───────── */

pub static SHOULDER_BOX: Fx = Fx {
    id: "shoulder-box",
    name: "Shoulder Box",
    summary: "Base, neck and lid: the lid rests on the base's shoulder, leaving a band of neck showing.",
    params: || {
        let mut v = lwh((3.0, 1.0, 12.0), (3.0, 1.0, 12.0), (4.5, 1.5, 14.0));
        v.extend([
            params::len("lid", "Lid height", "Lid", 1.5, 0.5, 5.0, ""),
            params::len("shoulder", "Neck showing", "Lid", 0.375, 0.125, 1.0, "The band of neck between base and lid."),
            glue_param(),
        ]);
        v
    },
    build: |p, d| {
        let (l, w, h) = (p.n("L"), p.n("W"), p.n("H"));
        let t = p.n("t");
        let (lid, sh) = (p.n("lid"), p.n("shoulder"));
        let hb = h - lid - sh;
        if hb < 0.5 * IN {
            return Err(format!("Lid ({lid:.1} mm) and neck band ({sh:.1} mm) leave no room for the base in a {h:.1} mm box."));
        }
        let glue = p.n("glue");
        let tg = kit::tongue(p, hb).min(hb * 0.4);
        let b = kit::body(d, "Base", &[("Back", l), ("Side", w), ("Front", l), ("Side", w)], hb, glue, 90.0, 0.0, 0.0, &none);
        kit::close(d, &b, 0.0, false, "tuck", tg, t);
        let ox = b.right() + 12.0;
        let nk = h - 2.0 * t;
        let n = kit::body(d, "Neck", &[("Back", l - 2.0 * t), ("Side", w - 2.0 * t), ("Front", l - 2.0 * t), ("Side", w - 2.0 * t)], nk, glue, 90.0, ox, 0.0, &none);
        let ox = n.right() + 12.0;
        let tl = kit::tongue(p, lid).min(lid * 0.4);
        let c = kit::body(d, "Lid", &[("Back", l), ("Side", w), ("Front", l), ("Side", w)], lid, glue, 90.0, ox, 0.0, &none);
        kit::close(d, &c, 0.0, true, "tuck", tl, t);
        dims(d, &b, 2);
        Ok(())
    },
};

/* ───────── exploding box ───────── */

pub static EXPLODING_BOX: Fx = Fx {
    id: "exploding-box",
    name: "Exploding Box",
    summary: "Nested crosses whose walls fall open when the lid is lifted, plus the lid.",
    params: || {
        let mut v = lwh((3.75, 2.0, 10.0), (3.75, 2.0, 10.0), (3.75, 1.5, 10.0));
        v.extend([
            params::count("layers", "Layers", "Layers", 2.0, 1.0, 3.0, "Nested crosses, each a little smaller."),
            params::len("lid", "Lid depth", "Lid", 0.75, 0.3, 2.0, ""),
            params::len("gap", "Clearance", "Lid", 0.04, 0.0, 0.2, ""),
        ]);
        v
    },
    build: |p, d| {
        let (l, w, h) = (p.n("L"), p.n("W"), p.n("H"));
        let t = p.n("t");
        let c = p.n("gap");
        let mut ox = 0.0;
        for k in 0..p.n("layers") as usize {
            let s = k as f64 * 2.0 * (t + c + 1.0);
            let (lk, wk, hk) = (l - s, w - s, h - k as f64 * 0.25 * IN);
            let (bx, by) = (ox + hk, hk);
            let name = format!("Layer {}", k + 1);
            let base = d.piece(&name, "Base", geom::rect(bx, by, lk, wk));
            d.child("Wall", geom::rect(bx, 0.0, lk, hk), base, [bx, by], [bx + lk, by], 90.0);
            d.child("Wall", geom::rect(bx, by + wk, lk, hk), base, [bx, by + wk], [bx + lk, by + wk], 90.0);
            d.child("Wall", geom::rect(ox, by, hk, wk), base, [bx, by], [bx, by + wk], 90.0);
            d.child("Wall", geom::rect(bx + lk, by, hk, wk), base, [bx + lk, by], [bx + lk, by + wk], 90.0);
            ox += lk + 2.0 * hk + 10.0;
        }
        let g = 2.0 * (t + c);
        super::tray::tray(d, "Lid", ox, 0.0, l + g, w + g, p.n("lid"), t);
        d.dim([h, -6.0], [h + l, -6.0], "L", 0.0);
        Ok(())
    },
};

/* ───────── mailers ───────── */

fn mailer(p: &Params, d: &mut Draft, roll: bool) -> R {
    let (l, w, h) = outer(p);
    let t = p.n("t");
    if h > w * 0.9 {
        return Err(format!("A {h:.1} mm tall mailer needs to be deeper than {w:.1} mm — the side flaps would not fit."));
    }
    let cl = kit::clearance(t);
    let base = d.piece("Mailer", "Base", geom::rect(0.0, 0.0, l, w));
    let back = d.child("Back wall", geom::rect(0.0, -h, l, h), base, [0.0, 0.0], [l, 0.0], 90.0);
    let wl = w + t;
    let lid = d.child("Lid", geom::rect(0.0, -h - wl, l, wl), back, [0.0, -h], [l, -h], 90.0);
    let hf = h - t;
    let yf = -h - wl;
    let lf = d.child("Lid front", geom::rect(0.0, yf - hf, l, hf), lid, [0.0, yf], [l, yf], 90.0);
    let ylf = yf - hf;
    if roll {
        let tf = (h * 0.8).min(1.0 * IN);
        d.child("Tuck flap", flap(cl, l - cl, ylf, tf, -1.0, tf * 0.3, tf * 0.3, tf * 0.4), lf, [cl, ylf], [l - cl, ylf], 90.0);
    } else {
        let (tw, td) = ((l * 0.12).min(1.0 * IN), (0.25 * IN).min(h * 0.3));
        for xc in [l * 0.25, l * 0.75] {
            d.child("Lock tab", flap(xc - tw / 2.0, xc + tw / 2.0, ylf, td, -1.0, td * 0.3, td * 0.3, 0.0), lf, [xc - tw / 2.0, ylf], [xc + tw / 2.0, ylf], 90.0);
            d.cut(geom::rect(xc - tw / 2.0 - t, w - t, tw + 2.0 * t, 2.0 * t), true);
        }
    }
    // lid dust flaps
    let lc = [l / 2.0, -h - wl / 2.0];
    let dd = h - 2.0 * t;
    for x in [0.0, l] {
        d.child("Lid flap", kit::edge_flap([x, -h - wl], [x, -h], lc, dd, dd * 0.6, dd * 0.3), lid, [x, -h - wl], [x, -h], 90.0);
    }
    // front wall (doubled on the roll-end)
    let front = d.child("Front wall", geom::rect(0.0, w, l, h), base, [0.0, w], [l, w], 90.0);
    if roll {
        d.child("Front lining", geom::rect(0.0, w + h, l, h - t), front, [0.0, w + h], [l, w + h], 180.0);
    }
    // side walls, doubled with lock tabs into slots in the base
    let ed = (w * 0.4).min(h * 2.0);
    for (x, s) in [(0.0, -1.0), (l, 1.0)] {
        let sw = d.child("Side wall", geom::rect(if s < 0.0 { -h } else { l }, 0.0, h, w), base, [x, 0.0], [x, w], 90.0);
        let xo = x + s * h;
        let lin = d.child("Side lining", geom::rect(if s < 0.0 { xo - (h - t) } else { xo }, 0.0, h - t, w), sw, [xo, 0.0], [xo, w], 180.0);
        let xe = xo + s * (h - t);
        let (tw, td) = ((w * 0.18).min(1.25 * IN), (0.2 * IN).min(h * 0.25));
        for yc in [w * 0.3, w * 0.7] {
            let tab = vec![[xe, yc - tw / 2.0], [xe + s * td, yc - tw / 2.0 + td * 0.4], [xe + s * td, yc + tw / 2.0 - td * 0.4], [xe, yc + tw / 2.0]];
            d.child("Lock tab", tab, lin, [xe, yc - tw / 2.0], [xe, yc + tw / 2.0], 90.0);
            let xs = if s < 0.0 { x + t } else { x - 3.0 * t };
            d.cut(geom::rect(xs, yc - tw / 2.0 - t, 2.0 * t, tw + 2.0 * t), true);
        }
        // ears on the back and front walls fold in between the side wall and its lining
        let back_c = [l / 2.0, -h / 2.0];
        let front_c = [l / 2.0, w + h / 2.0];
        let e1 = d.child("Ear", kit::edge_flap([x, -h], [x, 0.0], back_c, ed, ed * 0.15, ed * 0.5), back, [x, -h], [x, 0.0], 90.0);
        let e2 = d.child("Ear", kit::edge_flap([x, w], [x, w + h], front_c, ed, ed * 0.5, ed * 0.15), front, [x, w], [x, w + h], 90.0);
        if !roll {
            d.glue(e1);
            d.glue(e2);
        }
    }
    d.dim([0.0, w / 2.0], [l, w / 2.0], "L", 0.0);
    d.dim([l / 2.0, 0.0], [l / 2.0, w], "W", 0.0);
    Ok(())
}

fn mailer_params() -> Vec<ParamSpec> {
    let mut v = lwh((8.0, 3.0, 24.0), (6.0, 2.0, 18.0), (2.0, 0.75, 8.0));
    v.push(measure_param());
    v
}

pub static ROLL_END_MAILER: Fx = Fx {
    id: "roll-end-mailer",
    name: "Roll-End Mailer",
    summary: "Roll-end tuck-front mailer: doubled walls lock into the base, the lid tucks in front.",
    params: mailer_params,
    build: |p, d| mailer(p, d, true),
};
pub static FLIP_TOP_MAILER: Fx = Fx {
    id: "flip-top-mailer",
    name: "Flip-Top Mailer",
    summary: "Mailer whose lid front locks into slots along the front crease; corner ears are glued.",
    params: mailer_params,
    build: |p, d| mailer(p, d, false),
};

/* ───────── triangle tent box ───────── */

fn fan(c: P, r: f64) -> Vec<P> {
    let mut v = vec![[c[0], c[1] + r * 0.35]];
    for k in 0..=70 {
        let a = (200.0 + 2.0 * k as f64).to_radians();
        let rr = r * (0.9 + 0.1 * ((k as f64) * std::f64::consts::PI / 7.0).cos().abs());
        v.push([c[0] + rr * a.cos(), c[1] + r * 0.35 + rr * a.sin()]);
    }
    v
}

pub static TRIANGLE_BOX: Fx = Fx {
    id: "triangle-box",
    name: "Triangle Tent Box",
    summary: "Triangular prism box: base, two sloping walls, triangle ends that tuck or glue.",
    params: || {
        vec![
            params::len("L", "Length (L)", "Dimensions", 3.0, 1.0, 14.0, "Length of the tent."),
            params::len("W", "Base (W)", "Dimensions", 2.5, 0.75, 10.0, ""),
            params::len("H", "Height (H)", "Dimensions", 2.165, 0.5, 10.0, "Height of the triangle; W × 0.866 is equilateral."),
            glue_param(),
            params::choice("triDesign", "Design", "Features", "plain", &[("plain", "Plain"), ("fan", "Fan window")], ""),
            params::choice("triClosure", "Ends", "Closures", "tuck", &[("tuck", "Tuck"), ("glue", "Glued")], ""),
        ]
    },
    build: |p, d| {
        let (l, w, h) = (p.n("L"), p.n("W"), p.n("H"));
        let s = ((w / 2.0).powi(2) + h * h).sqrt();
        let beta = h.atan2(w / 2.0).to_degrees();
        let gamma = 180.0 - 2.0 * beta;
        let b = kit::body_folds(d, "Triangle box", &[("Base", w), ("Front", s), ("Back", s)], l, p.n("glue"), &[180.0 - beta, 180.0 - beta, 180.0 - gamma], 0.0, 0.0, &none);
        let glued = p.s("triClosure") == "glue";
        let r_in = w * h / (w + 2.0 * s);
        let dd = r_in * 0.7;
        let cot = |deg: f64| 1.0 / (deg / 2.0).to_radians().tan();
        for top in [true, false] {
            let (y, dir) = if top { (0.0, -1.0) } else { (l, 1.0) };
            let (x0, x1) = (b.x[0], b.x1(0));
            let apex = [(x0 + x1) / 2.0, y + dir * h];
            let tri = vec![[x0, y], [x1, y], apex];
            let c = geom::centroid(&tri);
            let e = d.child("End", tri, b.id[0], [x0, y], [x1, y], 90.0);
            if !glued {
                let tg = (0.5 * IN).min(s * 0.3);
                d.child("Tongue", kit::edge_flap(apex, [x0, y], c, tg, tg * 1.2, tg * 0.5), e, apex, [x0, y], 90.0);
            }
            for (j, a0, a1) in [(1usize, beta, gamma), (2, gamma, beta)] {
                let f = d.child("Dust flap", flap(b.x[j], b.x1(j), y, dd, dir, dd * cot(a0), dd * cot(a1), 0.0), b.id[j], [b.x[j], y], [b.x1(j), y], 90.0);
                if glued {
                    d.glue(f);
                }
            }
        }
        if p.s("triDesign") == "fan" {
            d.cut(fan([b.x[1] + s / 2.0, l / 2.0], (s * 0.35).min(l * 0.3)), true);
        }
        d.dim([b.x[0], l * 0.5], [b.x1(0), l * 0.5], "W", 0.0);
        Ok(())
    },
};

/* ───────── handbag favor box ───────── */

fn ellipse_top(c: P, rx: f64, ry: f64) -> Vec<P> {
    (0..=72).map(|k| {
        let a = (180.0 + 2.5 * k as f64).to_radians();
        [c[0] + rx * a.cos(), c[1] + ry * a.sin()]
    }).collect()
}

pub static HANDBAG_BOX: Fx = Fx {
    id: "handbag-box",
    name: "Handbag Favor Box",
    summary: "Favor bag with a handle on front and back, gusset sides and a lock bottom.",
    params: || {
        vec![
            params::len("L", "Width (L)", "Dimensions", 3.0, 1.25, 10.0, ""),
            params::len("W", "Gusset (W)", "Dimensions", 1.0, 0.5, 4.0, ""),
            params::len("H", "Height (H)", "Dimensions", 3.0, 1.0, 10.0, "Body height below the shoulders."),
            params::len("shoulder", "Top panels", "Dimensions", 1.0, 0.4, 3.0, "Height of the panels that close over the top."),
            glue_param(),
            params::choice("bagShape", "Shape", "Features", "straight", &[("straight", "Straight"), ("flared", "Flared")], "Flared: wider at the top, gussets narrower."),
            params::choice("bagHandle", "Handle", "Features", "arch", &[("arch", "Arch"), ("slot", "Hand slot"), ("none", "None")], ""),
            params::choice("bagEdge", "Top edge", "Features", "straight", &[("straight", "Straight"), ("scallop", "Scallop"), ("wave", "Wave"), ("crown", "Crown")], ""),
            params::choice("bagCutout", "Window", "Features", "none", &[("none", "None"), ("dots", "Dots"), ("tree", "Tree"), ("heart", "Heart")], "Cut-out on the front."),
            kit::end_choice("bottom", "Bottom", "auto"),
        ]
    },
    build: |p, d| {
        let (l, w, h) = (p.n("L"), p.n("W"), p.n("H"));
        let t = p.n("t");
        let hs = p.n("shoulder");
        let f = if p.s("bagShape") == "flared" { (l * 0.12).min(w * 0.3) } else { 0.0 };
        let wt = w - 2.0 * f;
        if hs <= wt / 2.0 + 1.0 {
            return Err(format!("The top panels ({hs:.1} mm) must be taller than half the gusset ({:.1} mm) to close.", wt / 2.0));
        }
        let g = (hs * hs - wt * wt / 4.0).sqrt();
        let glue = p.n("glue");
        let xs = [glue, glue + l, glue + l + w, glue + 2.0 * l + w];
        let ws = [l, w, l, w];
        let tops: Vec<(f64, f64)> = (0..4).map(|i| if i % 2 == 0 { (xs[i] - f, xs[i] + l + f) } else { (xs[i] + f, xs[i] + w - f) }).collect();
        let polys: Vec<Vec<P>> = (0..4).map(|i| vec![[tops[i].0, 0.0], [tops[i].1, 0.0], [xs[i] + ws[i], h], [xs[i], h]]).collect();
        let names = ["Back", "Side", "Front", "Side"];
        let mut ids = vec![d.piece("Handbag", names[0], polys[0].clone())];
        for i in 1..4 {
            let id = d.child(names[i], polys[i].clone(), ids[i - 1], [tops[i].0, 0.0], [xs[i], h], 90.0);
            ids.push(id);
        }
        let gi = (glue * 0.6).min(h * 0.2);
        let gf = d.child("Glue flap", kit::edge_flap([xs[0] - f, 0.0], [xs[0], h], geom::centroid(&polys[0]), glue, gi, gi), ids[0], [xs[0] - f, 0.0], [xs[0], h], 90.0);
        d.glue(gf);
        let body = Body { x: xs.to_vec(), w: ws.to_vec(), id: ids.clone(), h };
        kit::close(d, &body, 0.0, false, p.s("bottom"), kit::tongue(p, h), t);
        // top panels with the handle
        let tilt = (wt / 2.0 / hs).asin().to_degrees();
        let edge = p.s("bagEdge");
        let step = (0.3 * IN).min(l / 6.0);
        for i in [0usize, 2] {
            let (xl, xr) = tops[i];
            let xm = (xl + xr) / 2.0;
            let (rx, ry) = ((xr - xl) * 0.3, (l * 0.4).min(1.5 * IN));
            let mut v = vec![[xl, 0.0]];
            match p.s("bagHandle") {
                "arch" => {
                    v.extend(kit::deco([xl, -hs], [xm - rx, -hs], edge, step));
                    v.extend(ellipse_top([xm, -hs], rx, ry));
                    v.extend(kit::deco([xm + rx, -hs], [xr, -hs], edge, step));
                    let bw = (0.3 * IN).min(rx * 0.3);
                    let mut hole = vec![[xm - rx + bw, -hs + bw * 0.6]];
                    hole.extend(ellipse_top([xm, -hs], rx - bw, ry - bw));
                    hole.push([xm + rx - bw, -hs + bw * 0.6]);
                    d.cut(geom::dedupe(hole), true);
                }
                other => {
                    v.extend(kit::deco([xl, -hs], [xr, -hs], edge, step));
                    if other == "slot" {
                        let (sw, sh) = (rx * 1.6, (0.35 * IN).min(hs * 0.25));
                        d.cut(geom::rounded_rect(xm - sw / 2.0, -hs * 0.72 - sh / 2.0, sw, sh, sh / 2.0), true);
                    }
                }
            }
            v.extend([[xr, -hs], [xr, 0.0]]);
            d.child("Top panel", geom::dedupe(v), ids[i], [xl, 0.0], [xr, 0.0], tilt);
        }
        for i in [1usize, 3] {
            let (xa, xb) = tops[i];
            d.child("Gusset top", vec![[xa, 0.0], [xb, 0.0], [(xa + xb) / 2.0, -g]], ids[i], [xa, 0.0], [xb, 0.0], 0.0);
        }
        let (cx, cy) = (xs[2] + l / 2.0, h * 0.42);
        match p.s("bagCutout") {
            "dots" => {
                let r = (l * 0.06).min(0.15 * IN);
                for k in [-1.0, 0.0, 1.0] {
                    d.cut(geom::circle([cx + k * l * 0.22, cy], r), true);
                }
            }
            "tree" => d.cut(kit::tree(cx, cy - h * 0.22, l * 0.4, h * 0.44), true),
            "heart" => d.cut(kit::heart(cx - l * 0.18, cy - l * 0.15, l * 0.36), true),
            _ => {}
        }
        d.dim([xs[2], h * 0.85], [xs[2] + l, h * 0.85], "L", 0.0);
        Ok(())
    },
};

/* ───────── pyramid favor box ───────── */

pub static FAVOR_POUCH: Fx = Fx {
    id: "favor-pouch",
    name: "Pyramid Favor Box",
    summary: "Square base with four triangle sides that meet at the top; tie with ribbon.",
    params: || {
        vec![
            params::len("L", "Base (L)", "Dimensions", 2.5, 1.0, 8.0, ""),
            params::len("W", "Side height (W)", "Dimensions", 2.75, 1.0, 10.0, "Slant height of each triangle, base to tip."),
            params::flag("ribbon", "Ribbon holes", "Features", true, "A hole near each tip to tie the top."),
            params::len("glue", "Glue flap", "Flaps", 0.3, 0.15, 0.75, ""),
        ]
    },
    build: |p, d| {
        let (l, s) = (p.n("L"), p.n("W"));
        if s <= l * 0.55 {
            return Err(format!("The sides ({s:.1} mm) are too short to meet over a {l:.1} mm base."));
        }
        let fold = 180.0 - (l / (2.0 * s)).acos().to_degrees();
        let base = d.piece("Pyramid", "Base", geom::rect(0.0, 0.0, l, l));
        let corners = geom::rect(0.0, 0.0, l, l);
        let c = [l / 2.0, l / 2.0];
        let gd = p.n("glue").min(s * 0.2);
        for i in 0..4 {
            let (a, b) = (corners[i], corners[(i + 1) % 4]);
            let m = geom::lerp(a, b, 0.5);
            let out = geom::scale(geom::sub(m, c), 2.0 / l);
            let apex = geom::add(m, geom::scale(out, s));
            let tri = vec![a, b, apex];
            let tc = geom::centroid(&tri);
            let id = d.child("Side", tri, base, a, b, fold);
            let g = d.child("Glue flap", kit::edge_flap(b, apex, tc, gd, gd * 0.9, gd * 1.5), id, b, apex, 90.0);
            d.glue(g);
            if p.b("ribbon") {
                let dh = (0.45 * IN).min(s * 0.2);
                d.cut(geom::circle(geom::add(apex, geom::scale(out, -dh)), (0.06 * IN).min(l * 0.03)), true);
            }
        }
        d.dim([0.0, l / 2.0], [l, l / 2.0], "L", 0.0);
        Ok(())
    },
};

/* ───────── gingerbread houses ───────── */

fn ginger_params(roof_piece: bool) -> Vec<ParamSpec> {
    let mut v = lwh((2.25, 1.0, 10.0), (1.75, 0.75, 10.0), (2.5, 1.0, 10.0));
    v.push(params::count("pitch", "Roof pitch (°)", "Roof", 45.0, 30.0, 60.0, ""));
    if roof_piece {
        v.push(params::choice("gingerRoof", "Roof", "Roof", "gabled", &[("gabled", "Gabled"), ("steep", "Steep gabled")], "The lift-off roof."));
        v.push(params::len("overhang", "Roof overhang", "Roof", 0.125, 0.0, 0.5, ""));
    }
    v.push(params::choice("gingerTheme", "Theme", "Features", "classic", &[("classic", "Door and windows"), ("candy", "Round windows"), ("plain", "Plain")], "Cut-outs on the front."));
    v.push(glue_param());
    v
}

fn ginger(p: &Params, d: &mut Draft, roof_piece: bool) -> R {
    let (l, w, h) = (p.n("L"), p.n("W"), p.n("H"));
    let t = p.n("t");
    let mut pitch = p.n("pitch");
    if roof_piece && p.s("gingerRoof") == "steep" {
        pitch = pitch.max(55.0);
    }
    let pr = pitch.to_radians();
    let (rp, rs) = (l / 2.0 * pr.tan(), l / 2.0 / pr.cos());
    let shape = |i: usize, x0: f64, x1: f64| (i == 0 || i == 2).then(|| vec![[x0, h], [x0, 0.0], [(x0 + x1) / 2.0, -rp], [x1, 0.0], [x1, h]]);
    let b = kit::body(d, "House", &[("Front", l), ("Side", w), ("Back", l), ("Side", w)], h, p.n("glue"), 90.0, 0.0, 0.0, &shape);
    if !roof_piece {
        for i in [1usize, 3] {
            let (x0, x1) = (b.x[i], b.x1(i));
            let r = d.child("Roof", geom::rect(x0, -rs, w, rs), b.id[i], [x0, 0.0], [x1, 0.0], 90.0 - pitch);
            if i == 1 {
                let gd = (0.3 * IN).min(rs * 0.3);
                let g = d.child("Ridge flap", flap(x0, x1, -rs, gd, -1.0, gd * 0.3, gd * 0.3, 0.0), r, [x0, -rs], [x1, -rs], 2.0 * pitch);
                d.glue(g);
            }
        }
    }
    let tg = kit::tongue(p, h);
    kit::close(d, &b, 0.0, false, "tuck", tg, t);
    // cut-outs on the front
    let xm = b.x[0] + l / 2.0;
    match p.s("gingerTheme") {
        "classic" => {
            let (dw, dh) = (l * 0.28, h * 0.42);
            let yb = h - (0.12 * IN).min(h * 0.06);
            let mut door = vec![[xm - dw / 2.0, yb], [xm - dw / 2.0, yb - dh + dw / 2.0]];
            door.extend(geom::arc([xm, yb - dh + dw / 2.0], dw / 2.0, 180.0, 360.0));
            door.push([xm + dw / 2.0, yb]);
            d.cut(geom::dedupe(door), true);
            let ws = l * 0.16;
            for k in [-1.0, 1.0] {
                d.cut(geom::rect(xm + k * l * 0.28 - ws / 2.0, h * 0.2, ws, ws), true);
            }
            if rp > 0.5 * IN {
                d.cut(geom::circle([xm, -rp * 0.38], (rp * 0.18).min(l * 0.1)), true);
            }
        }
        "candy" => {
            for k in [-1.0, 0.0, 1.0] {
                d.cut(geom::circle([xm + k * l * 0.28, h * 0.32], l * 0.09), true);
            }
            d.cut(kit::heart(xm - l * 0.12, -rp * 0.45, l * 0.24), true);
        }
        _ => {}
    }
    if roof_piece {
        let ov = p.n("overhang");
        let (rw, rd) = (w + 2.0 * ov, rs + ov);
        let ox = b.right() + 15.0;
        let a = d.piece("Roof", "Roof", geom::rect(ox, 0.0, rw, rd));
        d.child("Roof", geom::rect(ox, rd, rw, rd), a, [ox, rd], [ox + rw, rd], 2.0 * pitch);
    }
    d.dim([b.x[0], h * 0.9], [b.x1(0), h * 0.9], "L", 0.0);
    Ok(())
}

pub static GINGERBREAD_HOUSE: Fx = Fx {
    id: "gingerbread-house",
    name: "Gingerbread House Box",
    summary: "House-shaped box: gabled front and back, roof panels glued at the ridge, tuck bottom.",
    params: || ginger_params(false),
    build: |p, d| ginger(p, d, false),
};
pub static GINGERBREAD_ROOF_HOUSE: Fx = Fx {
    id: "gingerbread-roof-house",
    name: "Gingerbread House with Lift-Off Roof",
    summary: "Open-topped house with a separate folded roof that lifts off.",
    params: || ginger_params(true),
    build: |p, d| ginger(p, d, true),
};

#[cfg(test)]
pub(crate) mod tests {
    use super::super::calendar::{M3, V3, apply, compose, rot};
    use crate::model::Dieline;

    /// The panels folded shut the way the 3D view folds them (turn by −angle about each hinge).
    pub(crate) fn folded(d: &Dieline) -> Vec<Vec<V3>> {
        let id: M3 = ([[1.0, 0.0, 0.0], [0.0, 1.0, 0.0], [0.0, 0.0, 1.0]], [0.0; 3]);
        let mut m: Vec<Option<M3>> = vec![None; d.panels.len()];
        fn world(d: &Dieline, i: usize, m: &mut Vec<Option<M3>>, id: &M3) -> M3 {
            if let Some(x) = m[i] {
                return x;
            }
            let p = &d.panels[i];
            let w = match (p.parent, p.hinge) {
                (Some(par), Some([a, b])) => compose(&world(d, par, m, id), &rot(a, b, -p.angle)),
                _ => *id,
            };
            m[i] = Some(w);
            w
        }
        (0..d.panels.len()).map(|i| {
            let w = world(d, i, &mut m, &id);
            d.panels[i].poly.iter().map(|q| apply(&w, [q[0], q[1], 0.0])).collect()
        }).collect()
    }

    fn top(v: &[V3]) -> f64 {
        v.iter().map(|p| p[2]).fold(f64::MIN, f64::max)
    }

    #[test]
    fn gable_roofs_meet_at_the_handle() {
        for id in ["gable-box", "gable-carton"] {
            let d = crate::generate(id, &Default::default()).unwrap().dieline;
            let f = folded(&d);
            let strips: Vec<usize> = d.panels.iter().enumerate().filter(|(_, p)| p.name == "Handle" || (p.name == "Seal strip")).map(|(i, _)| i).collect();
            let roofs: Vec<usize> = d.panels.iter().enumerate().filter(|(_, p)| p.name == "Roof").map(|(i, _)| i).collect();
            let c = |v: &Vec<V3>| { let n = v.len() as f64; [0, 1, 2].map(|k| v.iter().map(|p| p[k]).sum::<f64>() / n) };
            let (a, b) = (c(&f[roofs[0]]), c(&f[roofs[1]]));
            eprintln!("{id} roofs {a:?} {b:?}");
            for s in &strips { eprintln!("  strip {:?} top {}", c(&f[*s]), top(&f[*s])); }
            // the two handle strips end up back to back
            let (h0, h1) = (c(&f[strips[0]]), c(&f[strips[1]]));
            let gap = ((h0[0] - h1[0]).powi(2) + (h0[1] - h1[1]).powi(2) + (h0[2] - h1[2]).powi(2)).sqrt();
            assert!(gap < 2.0, "{id}: handle strips {gap:.1} mm apart");
        }
    }
}
