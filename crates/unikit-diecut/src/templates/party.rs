//! Party and decor pieces: hat, bunting, cake topper, layered flower, rosette, folded star,
//! slot-together tree, lantern and snowflake. Proportions are Vprint's own (UNVERIFIED) except
//! the hat, which is a true cone development.

use super::Fx;
use super::kit;
use crate::geom::{self, P};
use crate::params::{self, IN, ParamSpec};

fn polar(c: P, n: usize, r: &dyn Fn(f64) -> f64) -> Vec<P> {
    (0..n).map(|k| {
        let a = std::f64::consts::TAU * k as f64 / n as f64 - std::f64::consts::FRAC_PI_2;
        let rr = r(a + std::f64::consts::FRAC_PI_2);
        [c[0] + rr * a.cos(), c[1] + rr * a.sin()]
    }).collect()
}

/* ───────── party hat ───────── */

pub static PARTY_HAT: Fx = Fx {
    id: "party-hat",
    name: "Party Hat",
    summary: "Cone hat unrolled from its base and height, with a glue tab and elastic holes.",
    params: || {
        vec![
            params::len("L", "Base diameter (L)", "Dimensions", 7.0, 2.0, 12.0, ""),
            params::len("W", "Height (W)", "Dimensions", 9.0, 2.0, 14.0, ""),
            params::len("tab", "Glue tab", "Flaps", 0.5, 0.25, 1.0, ""),
            params::flag("elastic", "Elastic holes", "Features", true, ""),
        ]
    },
    build: |p, d| {
        let (l, h) = (p.n("L"), p.n("W"));
        let rad = ((l / 2.0).powi(2) + h * h).sqrt();
        let theta = 360.0 * (l / 2.0) / rad;
        let a0 = 90.0 - theta / 2.0;
        let c = [0.0, 0.0];
        let mut v = vec![c];
        v.extend(geom::arc(c, rad, a0, a0 + theta));
        let sector = geom::dedupe(v);
        let sc = geom::centroid(&sector);
        let hat = d.piece("Hat", "Hat", sector.clone());
        let e = sector[1];
        let tb = p.n("tab");
        let g = d.child("Glue tab", kit::edge_flap(c, e, sc, tb, tb * 3.0, tb * 0.5), hat, c, e, 175.0);
        d.glue(g);
        if p.b("elastic") {
            for f in [0.25, 0.75] {
                let a = (a0 + theta * f).to_radians();
                let r = rad - (0.3 * IN).min(rad * 0.05);
                d.cut(geom::circle([r * a.cos(), r * a.sin()], (0.06 * IN).min(l * 0.02)), true);
            }
        }
        d.flat_only();
        Ok(())
    },
};

/* ───────── bunting ───────── */

pub static BUNTING: Fx = Fx {
    id: "bunting-pennant",
    name: "Bunting Pennant",
    summary: "Pennant with a fold-over header for the string, in four shapes.",
    params: || {
        vec![
            params::len("L", "Width (L)", "Dimensions", 5.0, 1.5, 14.0, ""),
            params::len("W", "Length (W)", "Dimensions", 7.0, 1.5, 18.0, ""),
            params::len("header", "Header", "Dimensions", 0.75, 0.3, 2.0, "The strip that folds over the string."),
            params::choice("pennantShape", "Shape", "Features", "triangle", &[("triangle", "Triangle"), ("swallowtail", "Swallowtail"), ("scallop", "Round bottom"), ("rect", "Flag")], ""),
        ]
    },
    build: |p, d| {
        let (l, w, hd) = (p.n("L"), p.n("W"), p.n("header"));
        let poly = match p.s("pennantShape") {
            "swallowtail" => vec![[0.0, 0.0], [l, 0.0], [l, w], [l / 2.0, w * 0.75], [0.0, w]],
            "scallop" => {
                let r = l / 2.0;
                let y = (w - r).max(0.0);
                let mut v = vec![[0.0, 0.0], [l, 0.0], [l, y]];
                v.extend(geom::arc([r, y], r, 0.0, 180.0));
                geom::dedupe(v)
            }
            "rect" => geom::rect(0.0, 0.0, l, w),
            _ => vec![[0.0, 0.0], [l, 0.0], [l / 2.0, w]],
        };
        let pn = d.piece("Pennant", "Pennant", poly);
        let g = d.child("Header", geom::rect(0.0, -hd, l, hd), pn, [0.0, 0.0], [l, 0.0], 178.0);
        d.glue(g);
        d.dim([0.0, -hd - 6.0], [l, -hd - 6.0], "L", 0.0);
        Ok(())
    },
};

/* ───────── cake topper ───────── */

fn topper_shape(kind: &str, x: f64, l: f64, w: f64) -> Vec<P> {
    let c = [x + l / 2.0, w / 2.0];
    match kind {
        "heart" => kit::heart(0.0, 0.0, l).into_iter().map(|q| [x + q[0], q[1] * w / (0.9 * l)]).collect(),
        "star" => kit::star(c, l.min(w) / 2.0, l.min(w) * 0.2, 5),
        "scallop" => polar(c, 360, &|a| l.min(w) / 2.0 * (0.9 + 0.1 * (a * 8.0).sin().abs())),
        "banner" => {
            let n = (w * 0.3).min(l * 0.1);
            vec![[x, 0.0], [x + l, 0.0], [x + l - n, w / 2.0], [x + l, w], [x, w], [x + n, w / 2.0]]
        }
        _ => (0..144).map(|k| {
            let a = (k as f64 * 2.5).to_radians();
            [c[0] + l / 2.0 * a.cos(), c[1] + w / 2.0 * a.sin()]
        }).collect(),
    }
}

pub static CAKE_TOPPER: Fx = Fx {
    id: "cake-topper",
    name: "Cake Topper",
    summary: "Front and back of a topper shape, glued together over a stick.",
    params: || {
        vec![
            params::len("L", "Width (L)", "Dimensions", 4.0, 1.0, 10.0, ""),
            params::len("W", "Height (W)", "Dimensions", 4.0, 1.0, 10.0, ""),
            params::choice("shape", "Shape", "Features", "circle", &[("circle", "Circle / oval"), ("scallop", "Scalloped"), ("star", "Star"), ("heart", "Heart"), ("banner", "Banner")], ""),
        ]
    },
    build: |p, d| {
        let (l, w) = (p.n("L"), p.n("W"));
        for (i, name) in ["Front", "Back"].iter().enumerate() {
            let x = i as f64 * (l + 10.0);
            d.piece(name, name, topper_shape(p.s("shape"), x, l, w));
            d.guide(vec![[x + l / 2.0, w], [x + l / 2.0, w * 0.55]], false);
        }
        d.flat_only();
        Ok(())
    },
};

/* ───────── layered paper flower ───────── */

pub static PAPER_FLOWER: Fx = Fx {
    id: "paper-flower",
    name: "Layered Paper Flower",
    summary: "Petal layers of shrinking size and a centre, stacked and glued.",
    params: || {
        vec![
            params::len("L", "Diameter (L)", "Dimensions", 6.0, 1.5, 20.0, "Width of the largest layer."),
            params::count("layers", "Layers", "Flower", 4.0, 2.0, 6.0, ""),
            params::count("petals", "Petals", "Flower", 6.0, 4.0, 12.0, ""),
            params::choice("petalShape", "Petals", "Flower", "round", &[("round", "Round"), ("pointed", "Pointed")], ""),
        ]
    },
    build: |p, d| {
        let rad = p.n("L") / 2.0;
        let n = p.n("petals");
        let pointed = p.s("petalShape") == "pointed";
        let mut x = 0.0;
        for k in 0..p.n("layers") as usize {
            let rk = rad * (1.0 - 0.17 * k as f64);
            let rot = if k % 2 == 1 { std::f64::consts::PI / n } else { 0.0 };
            let c = [x + rk, rad];
            let poly = polar(c, 720, &|a| {
                let q = ((n * (a + rot)) / 2.0).cos().abs();
                rk * if pointed { 0.35 + 0.65 * q.powf(2.5) } else { 0.4 + 0.6 * q.powf(0.6) }
            });
            let name = format!("Layer {}", k + 1);
            d.piece(&name, &name, poly);
            x += 2.0 * rk + 8.0;
        }
        d.piece("Centre", "Centre", geom::circle([x + rad * 0.15, rad], rad * 0.15));
        d.flat_only();
        Ok(())
    },
};

/* ───────── rosette ───────── */

pub static PAPER_ROSETTE: Fx = Fx {
    id: "paper-rosette",
    name: "Paper Rosette / Fan Medallion",
    summary: "Accordion strips that open into a round fan, plus the centre discs.",
    params: || {
        vec![
            params::len("L", "Diameter (L)", "Dimensions", 8.0, 3.0, 36.0, ""),
            params::len("W", "Pleat width (W)", "Dimensions", 0.5, 0.25, 1.5, ""),
            params::len("strip", "Longest strip", "Sheet", 11.0, 6.0, 40.0, "Strips are split to fit your sheet."),
        ]
    },
    build: |p, d| {
        let (dia, pw) = (p.n("L"), p.n("W"));
        let h = dia / 2.0;
        // the pleats round the full circle: about π × diameter of strip (UNVERIFIED rule of thumb)
        let pleats = ((std::f64::consts::PI * dia / pw / 2.0).ceil() as usize * 2).max(8);
        let per = (((p.n("strip") - pw) / pw).floor() as usize / 2 * 2).max(2);
        let strips = pleats.div_ceil(per);
        let mut y = 0.0;
        let mut left = pleats;
        for s in 0..strips {
            let k = left.min(per);
            left -= k;
            let len = k as f64 * pw;
            let name = format!("Strip {}", s + 1);
            d.piece(&name, &name, geom::rect(0.0, y, len + pw, h));
            for i in 1..=k {
                d.crease(vec![[i as f64 * pw, y], [i as f64 * pw, y + h]]);
            }
            d.glue_area(geom::rect(len, y, pw, h));
            y += h + 8.0;
        }
        let r = dia * 0.12;
        for i in 0..2 {
            let name = format!("Centre {}", i + 1);
            d.piece(&name, &name, geom::circle([r + i as f64 * (2.0 * r + 8.0), y + r], r));
        }
        d.flat_only();
        Ok(())
    },
};

/* ───────── folded star ───────── */

pub static FOLDED_STAR: Fx = Fx {
    id: "folded-star",
    name: "3D Folded Star",
    summary: "Two five-point stars creased from the centre and glued rim to rim into a 3D star.",
    params: || {
        vec![
            params::len("L", "Diameter (L)", "Dimensions", 5.0, 2.0, 24.0, "Tip to tip."),
            params::count("points", "Points", "Star", 5.0, 4.0, 8.0, ""),
            params::len("tab", "Glue tabs", "Flaps", 0.25, 0.15, 0.6, ""),
        ]
    },
    build: |p, d| {
        let rad = p.n("L") / 2.0;
        let n = p.n("points") as usize;
        let ri = rad * 0.5;
        let tb = p.n("tab").min(rad * 0.1);
        for (i, name) in ["Star A", "Star B"].iter().enumerate() {
            let c = [rad + i as f64 * (2.0 * rad + 12.0 + tb), rad];
            let poly = kit::star(c, rad, ri, n);
            let id = d.piece(name, name, poly.clone());
            for v in &poly {
                d.crease(vec![c, *v]);
            }
            if i == 0 {
                for k in 0..n {
                    let (a, b) = (poly[2 * k], poly[2 * k + 1]);
                    let g = d.child("Glue tab", kit::edge_flap(a, b, c, tb, tb * 0.8, tb * 2.2), id, a, b, 90.0);
                    d.glue(g);
                }
            }
        }
        d.flat_only();
        Ok(())
    },
};

/* ───────── slot-together tree ───────── */

fn tree_outline(kind: &str, cx: f64, w: f64, h: f64) -> Vec<P> {
    match kind {
        "pine" => {
            let tiers = 5;
            let mut right = Vec::new();
            for i in 0..tiers {
                let f = (i + 1) as f64 / tiers as f64;
                let y = h * 0.85 * f;
                right.push([cx + w / 2.0 * f, y]);
                if i + 1 < tiers {
                    right.push([cx + w / 2.0 * f * 0.6, y]);
                }
            }
            right.push([cx + w * 0.08, h * 0.85]);
            right.push([cx + w * 0.08, h]);
            let mut v = vec![[cx, 0.0]];
            v.extend(right.iter().copied());
            v.extend(right.iter().rev().map(|q| [2.0 * cx - q[0], q[1]]));
            v
        }
        "round" => {
            let r = (w / 2.0).min(h * 0.4);
            let tw = w * 0.08;
            let dlt = (tw / r).asin().to_degrees();
            let mut v = geom::arc([cx, r], r, 270.0, 450.0 - dlt);
            v.extend([[cx + tw, h], [cx - tw, h]]);
            v.extend(geom::arc([cx, r], r, 90.0 + dlt, 270.0));
            geom::dedupe(v)
        }
        _ => kit::tree(cx, 0.0, w, h),
    }
}

/// Opens a slot `s` wide on the centre line from the apex (vertex 0) down to `depth`.
fn slot_top(poly: &[P], cx: f64, s: f64, depth: f64) -> Vec<P> {
    let n = poly.len();
    let cross = |i: usize, j: usize, x: f64| -> P {
        let (a, b) = (poly[i], poly[j]);
        let f = ((x - a[0]) / (b[0] - a[0])).clamp(0.0, 1.0);
        geom::lerp(a, b, f)
    };
    let mut r = 1;
    while r < n && poly[r][0] < cx + s / 2.0 {
        r += 1;
    }
    let mut l = n - 1;
    while l > 0 && poly[l][0] > cx - s / 2.0 {
        l -= 1;
    }
    let pr = cross(r - 1, r, cx + s / 2.0);
    let pl = cross((l + 1) % n, l, cx - s / 2.0);
    let mut v = vec![pl, [cx - s / 2.0, depth], [cx + s / 2.0, depth], pr];
    v.extend_from_slice(&poly[r..=l]);
    geom::dedupe(v)
}

/// Opens a slot `s` wide on the centre line from the bottom edge (at y = h) up to `depth`.
fn slot_bottom(poly: &[P], cx: f64, s: f64, h: f64, depth: f64) -> Vec<P> {
    let n = poly.len();
    let mut v = Vec::new();
    for i in 0..n {
        let (a, b) = (poly[i], poly[(i + 1) % n]);
        v.push(a);
        if (a[1] - h).abs() < 1e-9 && (b[1] - h).abs() < 1e-9 && (a[0] - cx) * (b[0] - cx) < 0.0 {
            let sg = if b[0] > a[0] { 1.0 } else { -1.0 };
            v.extend([[cx - sg * s / 2.0, h], [cx - sg * s / 2.0, depth], [cx + sg * s / 2.0, depth], [cx + sg * s / 2.0, h]]);
        }
    }
    v
}

pub static SLOT_TREE: Fx = Fx {
    id: "slot-tree",
    name: "Classic 3D Tree",
    summary: "Two tree shapes slotted halfway, one from the top and one from the bottom.",
    params: || {
        vec![
            params::len("L", "Width (L)", "Dimensions", 3.5, 1.5, 14.0, ""),
            params::len("W", "Height (W)", "Dimensions", 5.0, 2.0, 20.0, ""),
            params::choice("treeShape", "Tree", "Features", "classic", &[("classic", "Classic tiers"), ("pine", "Pine"), ("round", "Round top")], ""),
        ]
    },
    build: |p, d| {
        let (l, w) = (p.n("L"), p.n("W"));
        let s = p.n("t") + 0.2;
        let kind = p.s("treeShape");
        let a = tree_outline(kind, l / 2.0, l, w);
        d.piece("Tree A", "Tree A", slot_top(&a, l / 2.0, s, w / 2.0));
        let x = l + 10.0;
        let b = tree_outline(kind, x + l / 2.0, l, w);
        d.piece("Tree B", "Tree B", slot_bottom(&b, x + l / 2.0, s, w, w / 2.0));
        d.flat_only();
        d.dim([0.0, w + 6.0], [l, w + 6.0], "L", 0.0);
        Ok(())
    },
};

/* ───────── paper lantern ───────── */

pub static PAPER_LANTERN: Fx = Fx {
    id: "paper-lantern",
    name: "Paper Lantern",
    summary: "Slit sheet rolled into a lantern, with a handle strip.",
    params: || {
        vec![
            params::len("L", "Diameter (L)", "Dimensions", 5.0, 1.5, 12.0, ""),
            params::len("W", "Height (W)", "Dimensions", 7.0, 2.0, 18.0, ""),
            params::len("pitch", "Slit spacing", "Slits", 0.5, 0.25, 1.5, ""),
            params::len("overlap", "Glue overlap", "Slits", 0.5, 0.25, 1.0, ""),
        ]
    },
    build: |p, d| {
        let (dia, h, pitch, ov) = (p.n("L"), p.n("W"), p.n("pitch"), p.n("overlap"));
        let len = std::f64::consts::PI * dia;
        d.piece("Lantern", "Lantern", geom::rect(0.0, 0.0, len + ov, h));
        d.glue_area(geom::rect(len, 0.0, ov, h));
        let n = (len / pitch).floor() as usize;
        let step = len / n as f64;
        for k in 1..n {
            let x = k as f64 * step;
            d.cut(vec![[x, h * 0.15], [x, h * 0.85]], false);
        }
        let (hl, hw) = (len * 0.5 + 1.0 * IN, (0.5 * IN).min(h * 0.1));
        d.piece("Handle", "Handle", geom::rect(0.0, h + 10.0, hl, hw));
        for x in [0.0, hl - 0.5 * IN] {
            d.glue_area(geom::rect(x, h + 10.0, 0.5 * IN, hw));
        }
        d.flat_only();
        d.dim([0.0, h + hw + 16.0], [len, h + hw + 16.0], "π × L", 0.0);
        Ok(())
    },
};

/* ───────── snowflake ───────── */

/// One arm pointing up (−y) from radius r0 to `rad`, half-width `a`, with side branches; the
/// left side going out, the right side coming back.
fn arm(rad: f64, r0: f64, a: f64) -> Vec<P> {
    let d = [-(60f64.to_radians().sin()), 60f64.to_radians().cos()];
    let mut left: Vec<P> = vec![[-a, r0]];
    for (bf, lf) in [(0.45, 0.45), (0.72, 0.35)] {
        let b = rad * bf;
        let bl = b * lf;
        let e = [d[0] * bl, b + d[1] * bl];
        left.push([-a, b - 0.577 * a]);
        left.push([e[0] - 0.5 * a, e[1] - 0.866 * a]);
        left.push([e[0] + 0.5 * a, e[1] + 0.866 * a]);
        left.push([-a, b + 1.732 * a]);
    }
    left.push([-a, rad - 2.0 * a]);
    let mut v = left.clone();
    v.push([0.0, rad]);
    v.extend(left.iter().rev().map(|q| [-q[0], q[1]]));
    // flip to point up on screen
    v.into_iter().map(|q| [q[0], -q[1]]).collect()
}

pub static SNOWFLAKE: Fx = Fx {
    id: "snowflake",
    name: "Geometric Snowflake",
    summary: "Six-armed branching snowflake cut in one piece, with a hanging hole.",
    params: || -> Vec<ParamSpec> {
        vec![
            params::len("L", "Diameter (L)", "Dimensions", 6.0, 2.0, 24.0, ""),
            params::count("arm", "Arm width (% of diameter)", "Shape", 4.0, 2.0, 7.0, ""),
            params::flag("hole", "Hanging hole", "Features", true, ""),
        ]
    },
    build: |p, d| {
        let rad = p.n("L") / 2.0;
        let a = p.n("L") * p.n("arm") / 100.0 / 2.0;
        let r0 = a / 30f64.to_radians().tan() * 1.02;
        let one = arm(rad, r0, a);
        let mut v = Vec::new();
        for k in 0..6 {
            let m = geom::rotate(60.0 * k as f64);
            v.extend(geom::map(m, &one));
        }
        let c = [rad, rad];
        d.piece("Snowflake", "Snowflake", v.into_iter().map(|q| [q[0] + c[0], q[1] + c[1]]).collect());
        if p.b("hole") {
            d.cut(geom::circle([rad, rad - rad * 0.86], a * 0.6), true);
        }
        d.flat_only();
        Ok(())
    },
};
