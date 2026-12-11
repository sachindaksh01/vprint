//! Envelopes, folders, folded cards, display cards, labels, tags and wraps.
//! Proportions not taken from a measured reference are Vprint's own (UNVERIFIED).

use super::kit;
use super::{Fx, flap};
use crate::geom::{self, P};
use crate::model::Draft;
use crate::params::{self, IN, ParamSpec, Params};

fn lw(l: (f64, f64, f64), w: (f64, f64, f64), ll: &str, wl: &str) -> Vec<ParamSpec> {
    vec![params::len("L", ll, "Dimensions", l.0, l.1, l.2, ""), params::len("W", wl, "Dimensions", w.0, w.1, w.2, "")]
}

fn ellipse(c: P, rx: f64, ry: f64) -> Vec<P> {
    (0..144).map(|k| {
        let a = (k as f64 * 2.5).to_radians();
        [c[0] + rx * a.cos(), c[1] + ry * a.sin()]
    }).collect()
}

/// Euro hang slot centred at (cx, y): a rounded slot with a round head above it.
pub(crate) fn euro(cx: f64, y: f64) -> Vec<P> {
    let (a, b, rc) = (0.5 * IN, 0.0625 * IN, 0.125 * IN);
    let mut v = geom::arc([cx - a + b, y], b, 90.0, 270.0);
    v.push([cx - rc, y - b]);
    v.extend(geom::arc([cx, y - b], rc, 180.0, 360.0));
    v.push([cx + a - b, y - b]);
    v.extend(geom::arc([cx + a - b, y], b, 270.0, 450.0));
    geom::dedupe(v)
}

fn hang_param() -> ParamSpec {
    params::choice("hang", "Hanger", "Features", "euro", &[("euro", "Euro slot"), ("hole", "Round hole"), ("none", "None")], "For peg-board display.")
}

fn hang(d: &mut Draft, p: &Params, cx: f64, y: f64) {
    match p.s("hang") {
        "euro" => d.cut(euro(cx, y), true),
        "hole" => d.cut(geom::circle([cx, y], 0.125 * IN), true),
        _ => {}
    }
}

/// Card outline `w` × `h` at the origin in the given style.
fn card_shape(style: &str, w: f64, h: f64) -> Vec<P> {
    let r = (0.1 * IN).min(w * 0.08);
    match style {
        "arch" => {
            let mut v = vec![[w, h], [0.0, h], [0.0, w / 2.0]];
            v.extend(geom::arc([w / 2.0, w / 2.0], w / 2.0, 180.0, 360.0));
            geom::dedupe(v)
        }
        "tag" => {
            let c = (w * 0.22).min(h * 0.2);
            vec![[c, 0.0], [w - c, 0.0], [w, c], [w, h], [0.0, h], [0.0, c]]
        }
        _ => geom::rounded_rect(0.0, 0.0, w, h, r),
    }
}

/* ───────── envelope ───────── */

pub static ENVELOPE: Fx = Fx {
    id: "envelope",
    name: "Envelope (A-style)",
    summary: "Envelope with side flaps, a glued bottom flap and a seal flap in four shapes.",
    params: || {
        let mut v = lw((5.75, 2.0, 14.0), (4.375, 1.5, 12.0), "Width (L)", "Height (W)");
        v.push(params::choice("flap", "Seal flap", "Features", "square", &[("square", "Square"), ("pointed", "Pointed"), ("round", "Round"), ("euro", "Euro (shallow V)")], ""));
        v
    },
    build: |p, d| {
        let (l, w) = (p.n("L"), p.n("W"));
        let front = d.piece("Envelope", "Back", geom::rect(0.0, 0.0, l, w));
        let fd = w * 0.45;
        let ins = l * 0.06;
        let seal = match p.s("flap") {
            "pointed" => vec![[0.0, 0.0], [ins, -fd * 0.2], [l / 2.0, -fd * 1.25], [l - ins, -fd * 0.2], [l, 0.0]],
            "euro" => vec![[0.0, 0.0], [ins, -fd * 0.35], [l / 2.0, -fd * 0.8], [l - ins, -fd * 0.35], [l, 0.0]],
            "round" => {
                let mut v = vec![[0.0, 0.0], [ins, -fd * 0.35]];
                v.extend(geom::arc_sagitta([ins, -fd * 0.35], [l - ins, -fd * 0.35], fd * 0.65));
                v.push([l, 0.0]);
                geom::dedupe(v)
            }
            _ => flap(0.0, l, 0.0, fd, -1.0, ins, ins, fd * 0.25),
        };
        d.child("Seal flap", seal, front, [0.0, 0.0], [l, 0.0], 175.0);
        let bd = w * 0.6;
        let b = d.child("Bottom flap", flap(0.0, l, w, bd, 1.0, l * 0.12, l * 0.12, bd * 0.2), front, [0.0, w], [l, w], 178.0);
        d.glue(b);
        let sd = l * 0.14;
        let c = [l / 2.0, w / 2.0];
        for x in [0.0, l] {
            d.child("Side flap", kit::edge_flap([x, 0.0], [x, w], c, sd, w * 0.12, w * 0.25), front, [x, 0.0], [x, w], 179.0);
        }
        d.dim([0.0, w / 2.0], [l, w / 2.0], "L", 0.0);
        d.dim([l / 2.0, 0.0], [l / 2.0, w], "W", 0.0);
        Ok(())
    },
};

/* ───────── presentation folder ───────── */

pub static PRESENTATION_FOLDER: Fx = Fx {
    id: "presentation-folder",
    name: "Presentation Folder",
    summary: "Two covers with glued pockets inside and business-card slits.",
    params: || {
        vec![
            params::len("L", "Cover width (L)", "Dimensions", 9.0, 4.0, 14.0, ""),
            params::len("W", "Cover height (W)", "Dimensions", 12.0, 5.0, 18.0, ""),
            params::len("H", "Pocket height (H)", "Dimensions", 4.0, 1.5, 8.0, ""),
            params::len("spine", "Spine", "Dimensions", 0.0, 0.0, 1.0, "0 = a single fold."),
            params::choice("pockets", "Pockets", "Features", "two", &[("two", "Both sides"), ("right", "Right only")], ""),
            params::flag("cardSlits", "Card slits", "Features", true, "Slits for a 3.5 × 2 in business card on the right pocket."),
        ]
    },
    build: |p, d| {
        let (l, w, h, sp) = (p.n("L"), p.n("W"), p.n("H"), p.n("spine"));
        if h > w * 0.6 {
            return Err(format!("A {h:.1} mm pocket is too tall for a {w:.1} mm cover."));
        }
        let xr = l + sp;
        let right = d.piece("Folder", "Inside right", geom::rect(xr, 0.0, l, w));
        let left = if sp > 0.0 {
            let s = d.child("Spine", geom::rect(l, 0.0, sp, w), right, [xr, 0.0], [xr, w], 180.0);
            d.child("Inside left", geom::rect(0.0, 0.0, l, w), s, [l, 0.0], [l, w], 0.0)
        } else {
            d.child("Inside left", geom::rect(0.0, 0.0, l, w), right, [l, 0.0], [l, w], 180.0)
        };
        let tw = (0.4 * IN).min(h * 0.2);
        let ins = tw + 1.0;
        let mut pockets = vec![(right, xr + ins, xr + l)];
        if p.s("pockets") == "two" {
            pockets.push((left, 0.0, l - ins));
        }
        for (k, &(cover, xa, xb)) in pockets.iter().enumerate() {
            let mut v = vec![[xa, w], [xb, w], [xb, w + h]];
            v.extend(geom::arc_sagitta([xb, w + h], [xa, w + h], -h * 0.12));
            let poly = geom::dedupe(v);
            let c = geom::centroid(&poly);
            let pk = d.child("Pocket", poly, cover, [xa, w], [xb, w], 180.0);
            for x in [xa, xb] {
                let (a, b) = ([x, w + 1.0], [x, w + h * 0.8]);
                let g = d.child("Glue tab", kit::edge_flap(a, b, c, tw, tw, tw), pk, a, b, 180.0);
                d.glue(g);
            }
            if k == 0 && p.b("cardSlits") && h >= 2.6 * IN && xb - xa >= 4.0 * IN {
                let (cw, ch) = (3.5 * IN, 2.0 * IN);
                let (cx, cy) = ((xa + xb) / 2.0, w + h * 0.5);
                let sl = 0.3 * IN;
                for (sx, sy) in [(-1.0, -1.0), (1.0, -1.0), (1.0, 1.0), (-1.0, 1.0)] {
                    let corner = [cx + sx * cw / 2.0, cy + sy * ch / 2.0];
                    d.cut(vec![geom::add(corner, [-sx * sl * 0.7, sy * sl * 0.7]), geom::add(corner, [sx * sl * 0.3, -sy * sl * 0.3])], false);
                }
            }
        }
        d.dim([xr, w / 2.0], [xr + l, w / 2.0], "L", 0.0);
        Ok(())
    },
};

/* ───────── window card ───────── */

fn window_shape(kind: &str, c: P, s: f64) -> Vec<P> {
    match kind {
        "tree" => kit::tree(c[0], c[1] - s / 2.0, s * 0.8, s),
        "heart" => kit::heart(c[0] - s / 2.0, c[1] - s * 0.45, s),
        "star" => kit::star(c, s / 2.0, s * 0.2, 5),
        "rect" => geom::rounded_rect(c[0] - s * 0.4, c[1] - s / 2.0, s * 0.8, s, s * 0.05),
        _ => geom::circle(c, s / 2.0),
    }
}

pub static WINDOW_CARD: Fx = Fx {
    id: "window-card",
    name: "Tree Window Card",
    summary: "Folded greeting card with a shaped window cut in the front.",
    params: || {
        let mut v = lw((4.25, 2.5, 10.0), (5.5, 2.5, 12.0), "Card width (L)", "Card height (W)");
        v.push(params::choice("windowShape", "Window", "Features", "tree", &[("tree", "Tree"), ("heart", "Heart"), ("star", "Star"), ("circle", "Circle"), ("rect", "Rectangle")], ""));
        v.push(params::count("windowSize", "Window size (%)", "Features", 55.0, 25.0, 80.0, "Of the card's smaller side."));
        v
    },
    build: |p, d| {
        let (l, w) = (p.n("L"), p.n("W"));
        let back = d.piece("Card", "Inside", geom::rect(l, 0.0, l, w));
        d.child("Front", geom::rect(0.0, 0.0, l, w), back, [l, 0.0], [l, w], 178.0);
        let s = l.min(w) * p.n("windowSize") / 100.0;
        d.cut(window_shape(p.s("windowShape"), [l / 2.0, w * 0.45], s), true);
        d.dim([0.0, w + 6.0], [l, w + 6.0], "L", 0.0);
        Ok(())
    },
};

/* ───────── display cards ───────── */

fn shape_param(default: &str) -> ParamSpec {
    params::choice("cardShape", "Card shape", "Features", default, &[("rect", "Rectangle"), ("arch", "Arch top"), ("tag", "Tag")], "")
}

pub static EARRING_CARD: Fx = Fx {
    id: "earring-card",
    name: "Earring Card",
    summary: "Display card with two earring holes and a hanger.",
    params: || {
        let mut v = lw((2.0, 1.0, 6.0), (3.0, 1.5, 8.0), "Width (L)", "Height (W)");
        v.extend([shape_param("rect"), hang_param(), params::len("spacing", "Hole spacing", "Features", 0.7, 0.25, 3.0, "Distance between the earring holes.")]);
        v
    },
    build: |p, d| {
        let (l, w) = (p.n("L"), p.n("W"));
        d.piece("Card", "Card", card_shape(p.s("cardShape"), l, w));
        let sp = p.n("spacing").min(l * 0.7);
        for k in [-0.5, 0.5] {
            d.cut(geom::circle([l / 2.0 + k * sp, w * 0.5], 0.035 * IN), true);
        }
        hang(d, p, l / 2.0, (0.3 * IN).max(w * 0.1));
        d.flat_only();
        d.dim([0.0, w + 6.0], [l, w + 6.0], "L", 0.0);
        Ok(())
    },
};

pub static NECKLACE_CARD: Fx = Fx {
    id: "necklace-card",
    name: "Necklace Card",
    summary: "Display card with chain slits and a pendant slot; flat or with a fold-over header.",
    params: || {
        let mut v = lw((2.5, 1.25, 6.0), (3.5, 2.0, 8.0), "Width (L)", "Height (W)");
        v.extend([
            params::choice("necklaceStyle", "Style", "Features", "flat", &[("flat", "Flat card"), ("fold", "Fold-over header")], ""),
            hang_param(),
        ]);
        v
    },
    build: |p, d| {
        let (l, w) = (p.n("L"), p.n("W"));
        let card = d.piece("Card", "Card", geom::rounded_rect(0.0, 0.0, l, w, (0.1 * IN).min(l * 0.06)));
        let ys = w * 0.2;
        let sl = (0.25 * IN).min(l * 0.12);
        for k in [-1.0, 1.0] {
            let x = l / 2.0 + k * l * 0.3;
            d.cut(vec![[x - sl / 2.0, ys], [x + sl / 2.0, ys]], false);
        }
        d.cut(vec![[l / 2.0, w * 0.55 - sl / 2.0], [l / 2.0, w * 0.55 + sl / 2.0]], false);
        if p.s("necklaceStyle") == "fold" {
            let hd = (0.75 * IN).min(w * 0.3);
            let r = (0.1 * IN).min(l * 0.06);
            let mut v = vec![[0.0, 0.0], [0.0, -hd + r]];
            v.extend(geom::arc([r, -hd + r], r, 180.0, 270.0));
            v.extend(geom::arc([l - r, -hd + r], r, 270.0, 360.0));
            v.push([l, 0.0]);
            d.child("Header", geom::dedupe(v), card, [0.0, 0.0], [l, 0.0], 178.0);
            hang(d, p, l / 2.0, -hd / 2.0);
        } else {
            hang(d, p, l / 2.0, (0.3 * IN).min(w * 0.1).max(0.2 * IN));
        }
        d.flat_only();
        Ok(())
    },
};

pub static HAIR_BOW_CARD: Fx = Fx {
    id: "hair-bow-card",
    name: "Hair-Bow / Clip Card",
    summary: "Display card with pairs of slots that hold hair clips or bows.",
    params: || {
        let mut v = lw((2.75, 1.25, 6.0), (4.5, 2.0, 9.0), "Width (L)", "Height (W)");
        v.extend([shape_param("rect"), params::count("clips", "Clips", "Features", 2.0, 1.0, 4.0, "Rows of slot pairs."), hang_param()]);
        v
    },
    build: |p, d| {
        let (l, w) = (p.n("L"), p.n("W"));
        d.piece("Card", "Card", card_shape(p.s("cardShape"), l, w));
        let n = p.n("clips") as usize;
        let top = (0.75 * IN).min(w * 0.25);
        let row = (w - top - 0.25 * IN) / n as f64;
        let sw = (1.0 * IN).min(l * 0.5);
        let st = 0.06 * IN;
        for i in 0..n {
            let y = top + row * (i as f64 + 0.5);
            for k in [-1.0, 1.0] {
                let yy = y + k * (row * 0.22).min(0.35 * IN);
                d.cut(geom::rounded_rect(l / 2.0 - sw / 2.0, yy - st / 2.0, sw, st, st / 2.0), true);
            }
        }
        hang(d, p, l / 2.0, (0.3 * IN).min(top * 0.5));
        d.flat_only();
        Ok(())
    },
};

pub static FLOSS_BOBBIN: Fx = Fx {
    id: "floss-bobbin",
    name: "Floss Bobbin",
    summary: "Card bobbin with a waist to wind thread, end notches and a ring hole.",
    params: || lw((1.75, 0.75, 4.0), (2.0, 1.0, 5.0), "Width (L)", "Height (W)"),
    build: |p, d| {
        let (l, w) = (p.n("L"), p.n("W"));
        let waist = l * 0.15;
        let (nw, nd) = ((0.06 * IN).max(p.n("t") * 2.0), (0.25 * IN).min(w * 0.12));
        let xm = l / 2.0;
        let v = vec![
            [0.0, 0.0], [xm - nw / 2.0, 0.0], [xm - nw / 2.0, nd], [xm + nw / 2.0, nd], [xm + nw / 2.0, 0.0], [l, 0.0],
            [l, w * 0.22], [l - waist, w * 0.3], [l - waist, w * 0.7], [l, w * 0.78], [l, w],
            [xm + nw / 2.0, w], [xm + nw / 2.0, w - nd], [xm - nw / 2.0, w - nd], [xm - nw / 2.0, w], [0.0, w],
            [0.0, w * 0.78], [waist, w * 0.7], [waist, w * 0.3], [0.0, w * 0.22],
        ];
        d.piece("Bobbin", "Bobbin", v);
        d.cut(geom::circle([l * 0.25, w * 0.14], (0.1 * IN).min(w * 0.06)), true);
        d.flat_only();
        Ok(())
    },
};

/* ───────── labels and tags ───────── */

pub static JAR_LABEL: Fx = Fx {
    id: "jar-label",
    name: "Jar / Product Label",
    summary: "Label outline: oval, rectangle, circle, scalloped, arch or banner.",
    params: || {
        let mut v = lw((3.0, 0.75, 12.0), (2.0, 0.5, 12.0), "Width (L)", "Height (W)");
        v.push(params::choice("labelShape", "Shape", "Features", "oval", &[("oval", "Oval"), ("rect", "Rounded rectangle"), ("circle", "Circle"), ("scallop", "Scalloped"), ("arch", "Arch top"), ("banner", "Banner")], ""));
        v
    },
    build: |p, d| {
        let (l, w) = (p.n("L"), p.n("W"));
        let c = [l / 2.0, w / 2.0];
        let poly = match p.s("labelShape") {
            "rect" => geom::rounded_rect(0.0, 0.0, l, w, (0.125 * IN).min(w * 0.2)),
            "circle" => geom::circle(c, l.min(w) / 2.0),
            "scallop" => (0..360).map(|k| {
                let a = (k as f64).to_radians();
                let f = 0.92 + 0.08 * (a * 8.0).sin().abs();
                [c[0] + l / 2.0 * f * a.cos(), c[1] + w / 2.0 * f * a.sin()]
            }).collect(),
            "arch" => {
                let r = (l / 2.0).min(w * 0.6);
                let mut v = vec![[l, w], [0.0, w], [0.0, r]];
                v.extend(geom::arc_sagitta([0.0, r], [l, r], r.min(l / 2.0)));
                geom::dedupe(v)
            }
            "banner" => {
                let n = (w * 0.3).min(l * 0.1);
                vec![[0.0, 0.0], [l, 0.0], [l - n, w / 2.0], [l, w], [0.0, w], [n, w / 2.0]]
            }
            _ => ellipse(c, l / 2.0, w / 2.0),
        };
        d.piece("Label", "Label", poly);
        d.flat_only();
        d.dim([0.0, w + 6.0], [l, w + 6.0], "L", 0.0);
        Ok(())
    },
};

pub static BOTTLE_NECK_TAG: Fx = Fx {
    id: "bottle-neck-tag",
    name: "Bottle Neck Tag",
    summary: "Hang tag with a neck hole and relief slits that stretch over the bottle.",
    params: || {
        let mut v = lw((2.75, 1.5, 6.0), (5.0, 2.5, 10.0), "Width (L)", "Height (W)");
        v.push(params::len("neck", "Neck diameter", "Features", 1.25, 0.5, 3.0, ""));
        v
    },
    build: |p, d| {
        let (l, w) = (p.n("L"), p.n("W"));
        let rn = p.n("neck") / 2.0;
        if rn * 2.0 > l * 0.75 {
            return Err(format!("A {:.1} mm neck hole does not fit a {l:.1} mm wide tag.", rn * 2.0));
        }
        let r = l / 2.0;
        let mut v = vec![[l, w], [0.0, w], [0.0, r]];
        v.extend(geom::arc([r, r], r, 180.0, 360.0));
        d.piece("Tag", "Tag", geom::dedupe(v));
        let c = [r, r];
        d.cut(geom::circle(c, rn), true);
        let sl = (0.15 * IN).min((r - rn) * 0.5);
        for k in 0..8 {
            let a = (k as f64 * 45.0 + 22.5).to_radians();
            let u = [a.cos(), a.sin()];
            d.cut(vec![geom::add(c, geom::scale(u, rn)), geom::add(c, geom::scale(u, rn + sl))], false);
        }
        d.flat_only();
        Ok(())
    },
};

pub static NAPKIN_RING: Fx = Fx {
    id: "napkin-ring",
    name: "Napkin Ring",
    summary: "Band with an arrow tab that locks into a slot at the other end.",
    params: || {
        let mut v = lw((6.0, 3.0, 12.0), (1.75, 0.5, 4.0), "Band length (L)", "Band height (W)");
        v.push(params::choice("edge", "Edges", "Features", "straight", &[("straight", "Straight"), ("scallop", "Scallop"), ("wave", "Wave")], ""));
        v
    },
    build: |p, d| {
        let (l, w) = (p.n("L"), p.n("W"));
        let t = p.n("t");
        let tl = (0.5 * IN).min(l * 0.1);
        let step = (0.35 * IN).min(w * 0.4);
        let e = p.s("edge");
        let mut v = vec![[0.0, 0.0]];
        v.extend(kit::deco([0.0, 0.0], [l, 0.0], e, step));
        v.push([l, 0.0]);
        v.push([l, w]);
        v.extend(kit::deco([l, w], [0.0, w], e, step));
        v.extend([[0.0, w], [0.0, w * 0.7], [-tl * 0.4, w * 0.7], [-tl * 0.4, w * 0.85], [-tl, w / 2.0], [-tl * 0.4, w * 0.15], [-tl * 0.4, w * 0.3], [0.0, w * 0.3]]);
        d.piece("Napkin ring", "Band", geom::dedupe(v));
        let xs = l - tl * 0.6;
        d.cut(geom::rect(xs - t, w * 0.26, 2.0 * t, w * 0.48), true);
        d.flat_only();
        d.dim([0.0, w + 6.0], [l, w + 6.0], "L", 0.0);
        Ok(())
    },
};

/* ───────── wraps ───────── */

/// Unrolled cone frustum between radii r1 and r2, `slant` long, as one outline that runs on
/// past the band by `overlap` (true cone development: sector angle 2π(r2 − r1)/slant). Returns
/// (outline, the overlap strip). `top(f, len)` lifts the wide edge at fraction f of its length.
fn frustum(r1: f64, r2: f64, slant: f64, overlap: f64, top: &dyn Fn(f64, f64) -> f64) -> Result<(Vec<P>, Vec<P>), String> {
    let (r1, r2) = (r1.min(r2), r1.max(r2));
    if r2 - r1 < slant * 1e-3 {
        let len = std::f64::consts::TAU * r1;
        let mut v: Vec<P> = (0..=200).map(|k| [len * k as f64 / 200.0, -top(k as f64 / 200.0, len)]).collect();
        v.extend([[len + overlap, 0.0], [len + overlap, slant], [0.0, slant]]);
        return Ok((geom::dedupe(v), geom::rect(len, 0.0, overlap, slant)));
    }
    let big1 = r1 * slant / (r2 - r1);
    let big2 = big1 + slant;
    let theta = std::f64::consts::TAU * (r2 - r1) / slant;
    let extra = overlap / big1;
    if theta + extra > 330f64.to_radians() {
        return Err("The taper is too steep to unroll into one piece.".into());
    }
    let a0 = std::f64::consts::FRAC_PI_2 - (theta + extra) / 2.0;
    let pt = |r: f64, a: f64| [r * a.cos(), r * a.sin()];
    let n = ((theta * big2 / 1.5).ceil() as usize).clamp(24, 1440);
    let m = 24;
    let mut v: Vec<P> = (0..=n).map(|k| {
        let f = k as f64 / n as f64;
        pt(big2 + top(f, big2 * theta), a0 + theta * f)
    }).collect();
    v.extend((1..=m).map(|k| pt(big2, a0 + theta + extra * k as f64 / m as f64)));
    v.extend((0..=n + m).rev().map(|k| pt(big1, a0 + (theta + extra) * k as f64 / (n + m) as f64)));
    let mut ov: Vec<P> = (0..=m).map(|k| pt(big2, a0 + theta + extra * k as f64 / m as f64)).collect();
    ov.extend((0..=m).rev().map(|k| pt(big1, a0 + theta + extra * k as f64 / m as f64)));
    Ok((geom::dedupe(v), ov))
}

/// Edge profile: `kind` bumps about `size` long along an edge `len` long, at fraction f.
fn profile(kind: &str, f: f64, len: f64, size: f64) -> f64 {
    let k = (len / size).round().max(1.0);
    let x = f * k;
    let fr = x - x.floor();
    match kind {
        "scallop" => size * 0.35 * (fr * std::f64::consts::PI).sin(),
        "wave" => size * 0.2 * (1.0 + (fr * std::f64::consts::TAU).sin()),
        "zigzag" => size * 0.4 * (1.0 - (2.0 * fr - 1.0).abs()),
        _ => 0.0,
    }
}

pub static CUP_SLEEVE: Fx = Fx {
    id: "cup-sleeve",
    name: "Coffee Cup Sleeve",
    summary: "Sleeve unrolled from the cup's taper (true cone development) with a glue overlap.",
    params: || {
        vec![
            params::len("L", "Cup bottom diameter (L)", "Cup", 2.375, 1.0, 6.0, ""),
            params::len("W", "Cup top diameter (W)", "Cup", 3.5, 1.0, 8.0, ""),
            params::len("H", "Cup height (H)", "Cup", 4.5, 1.0, 10.0, ""),
            params::len("band", "Sleeve height", "Sleeve", 2.5, 0.5, 6.0, ""),
            params::len("from", "Sleeve starts above the bottom", "Sleeve", 0.75, 0.0, 4.0, ""),
            params::len("overlap", "Glue overlap", "Sleeve", 0.5, 0.25, 1.0, ""),
        ]
    },
    build: |p, d| {
        let (l, w, h) = (p.n("L"), p.n("W"), p.n("H"));
        let (band, from) = (p.n("band"), p.n("from"));
        if from + band > h + 1e-6 {
            return Err(format!("The sleeve ({:.1} mm from the bottom, {band:.1} mm tall) runs past the top of a {h:.1} mm cup.", from));
        }
        let r = |y: f64| l / 2.0 + (w - l) / 2.0 * y / h;
        let slant = band * (h * h + ((w - l) / 2.0).powi(2)).sqrt() / h;
        let (poly, ov) = frustum(r(from), r(from + band), slant, p.n("overlap"), &|_, _| 0.0)?;
        d.piece("Sleeve", "Sleeve", poly);
        d.glue_area(ov);
        d.flat_only();
        Ok(())
    },
};

pub static CUPCAKE_WRAPPER: Fx = Fx {
    id: "cupcake-wrapper",
    name: "Cupcake Wrapper",
    summary: "Wrapper unrolled from the liner's taper with a decorative top edge and glue overlap.",
    params: || {
        vec![
            params::len("L", "Bottom diameter (L)", "Cupcake", 2.0, 1.0, 5.0, ""),
            params::len("W", "Top diameter (W)", "Cupcake", 3.0, 1.0, 6.0, ""),
            params::len("H", "Height (H)", "Cupcake", 1.5, 0.75, 4.0, ""),
            params::choice("edge", "Top edge", "Features", "scallop", &[("scallop", "Scallop"), ("wave", "Wave"), ("zigzag", "Zigzag"), ("straight", "Straight")], ""),
            params::len("overlap", "Glue overlap", "Features", 0.375, 0.2, 1.0, ""),
        ]
    },
    build: |p, d| {
        let (l, w, h) = (p.n("L"), p.n("W"), p.n("H"));
        let slant = (h * h + ((w - l) / 2.0).powi(2)).sqrt();
        let kind = p.s("edge").to_string();
        let size = (0.45 * IN).min(slant * 0.4);
        let (poly, ov) = frustum(l / 2.0, w / 2.0, slant, p.n("overlap"), &|f, len| profile(&kind, f, len, size))?;
        d.piece("Wrapper", "Wrapper", poly);
        d.glue_area(ov);
        d.flat_only();
        Ok(())
    },
};

pub static CANDY_BAR_WRAPPER: Fx = Fx {
    id: "candy-bar-wrapper",
    name: "Candy Bar Wrapper",
    summary: "Sleeve that wraps a candy bar: front, edge, back, edge and a glue flap.",
    params: || {
        vec![
            params::len("L", "Bar length (L)", "Dimensions", 5.5, 2.0, 12.0, ""),
            params::len("W", "Bar width (W)", "Dimensions", 2.25, 0.75, 6.0, ""),
            params::len("H", "Bar thickness (H)", "Dimensions", 0.25, 0.0625, 1.5, ""),
            params::len("cover", "Wrapper length", "Dimensions", 0.0, 0.0, 12.0, "0 = the full bar length."),
            params::len("glue", "Glue flap", "Flaps", 0.5, 0.25, 1.0, ""),
        ]
    },
    build: |p, d| {
        let (l, w, h) = (p.n("L"), p.n("W"), p.n("H"));
        let t = p.n("t");
        let cover = if p.n("cover") > 0.0 { p.n("cover").min(l) } else { l };
        let (w, h) = (w + t, h + t);
        let b = kit::body(d, "Wrapper", &[("Front", w), ("Edge", h), ("Back", w), ("Edge", h)], cover, p.n("glue"), 90.0, 0.0, 0.0, &|_, _, _| None);
        d.dim([b.x[0], cover / 2.0], [b.x1(0), cover / 2.0], "W", 0.0);
        Ok(())
    },
};
