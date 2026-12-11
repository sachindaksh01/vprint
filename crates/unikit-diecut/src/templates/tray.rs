//! Four-corner glued trays: Open Tray, Tray + Lid (full telescope) and Hinged-Lid Tray.
//!
//! Base L × W in the middle, walls H high on all four sides, a glue flap on each end of the two
//! L walls that wraps the corner and glues inside the W wall. Flat = (L + 2H) × (W + 2H) —
//! checked against the reference readout (8 × 6 × 2 in → 12 × 10 in without bleed).

use super::{Template, flap, measure_param, outer};
use crate::geom::{self, P};
use crate::model::Draft;
use crate::params::{self, ParamSpec, Params};

/// Draws one tray with its top-left flat corner at (ox, oy); returns (base, back wall) panels.
pub(crate) fn tray(d: &mut Draft, piece: &str, ox: f64, oy: f64, l: f64, w: f64, h: f64, t: f64) -> (usize, usize) {
    let (bx, by) = (ox + h, oy + h);
    let base = d.piece(piece, "Base", geom::rect(bx, by, l, w));
    let back = d.child("Back wall", geom::rect(bx, oy, l, h), base, [bx, by], [bx + l, by], 90.0);
    let front = d.child("Front wall", geom::rect(bx, by + w, l, h), base, [bx, by + w], [bx + l, by + w], 90.0);
    d.child("Side wall", geom::rect(ox, by, h, w), base, [bx, by], [bx, by + w], 90.0);
    d.child("Side wall", geom::rect(bx + l, by, h, w), base, [bx + l, by], [bx + l, by + w], 90.0);
    // glue flaps on the ends of the L walls
    let cl = (t * 2.0).max(0.8);
    let fd = (h - cl).min(w * 0.45).max(1.0);
    let e = (h * 0.08).min(3.0);
    for (wall, y0, y1) in [(back, oy, by), (front, by + w, by + w + h)] {
        let outer_y = if wall == back { y0 } else { y1 };
        let inner_y = if wall == back { y1 } else { y0 };
        let sgn = if wall == back { 1.0 } else { -1.0 };
        for (x, dir) in [(bx, -1.0), (bx + l, 1.0)] {
            let poly: Vec<P> = vec![
                [x, outer_y + sgn * e],
                [x + dir * fd, outer_y + sgn * (e + fd * 0.25).min(h * 0.4)],
                [x + dir * fd, inner_y - sgn * cl],
                [x, inner_y],
            ];
            let f = d.child("Glue flap", poly, wall, [x, outer_y + sgn * e], [x, inner_y], 90.0);
            d.glue(f);
        }
    }
    (base, back)
}

fn tray_params(l: f64, w: f64, h: f64) -> Vec<ParamSpec> {
    vec![
        params::len("L", "Length (L)", "Dimensions", l, 1.0, 24.0, "Long side of the base."),
        params::len("W", "Width (W)", "Dimensions", w, 1.0, 24.0, "Short side of the base."),
        params::len("H", "Wall height (H)", "Dimensions", h, 0.3, 12.0, "Height of the walls."),
        measure_param(),
    ]
}

pub struct OpenTray;
impl Template for OpenTray {
    fn id(&self) -> &'static str {
        "open-tray"
    }
    fn name(&self) -> &'static str {
        "Open Tray"
    }
    fn summary(&self) -> &'static str {
        "Base and four fold-up walls, corners glued."
    }
    fn params(&self) -> Vec<ParamSpec> {
        tray_params(8.0, 6.0, 2.0)
    }
    fn build(&self, p: &Params, d: &mut Draft) -> Result<(), String> {
        let (l, w, h) = outer(p);
        tray(d, "Tray", 0.0, 0.0, l, w, h, p.n("t"));
        d.dim([h, w + 2.0 * h + 6.0], [h + l, w + 2.0 * h + 6.0], "L", 0.0);
        d.dim([l + 2.0 * h + 6.0, h], [l + 2.0 * h + 6.0, h + w], "W", 0.0);
        d.dim([l + 2.0 * h + 6.0, 0.0], [l + 2.0 * h + 6.0, h], "H", 0.0);
        Ok(())
    }
}

pub struct TrayLid;
impl Template for TrayLid {
    fn id(&self) -> &'static str {
        "tray-lid"
    }
    fn name(&self) -> &'static str {
        "Tray + Lid"
    }
    fn summary(&self) -> &'static str {
        "Two-piece box: a base tray and a lid sized to slide over it."
    }
    fn params(&self) -> Vec<ParamSpec> {
        let mut v = tray_params(9.0, 6.0, 2.5);
        v.push(params::len("lidH", "Lid height", "Dimensions", 2.5, 0.3, 12.0, "Full telescope = the same as H; shorter for a shallow lid."));
        v.push(params::len_mm("clear", "Lid clearance", "Dimensions", 0.5, 0.0, 3.0, "Air between base and lid, each side."));
        v
    }
    fn build(&self, p: &Params, d: &mut Draft) -> Result<(), String> {
        let (l, w, h) = outer(p);
        let t = p.n("t");
        let lh = p.n("lidH");
        if lh > h + 2.0 * t + 0.01 {
            d.warn("The lid is taller than the base; it will not sit on the table.");
        }
        tray(d, "Base", 0.0, 0.0, l, w, h, t);
        // the lid's inside must clear the base's outside
        let grow = 2.0 * (t + p.n("clear"));
        let (ll, lw) = (l + grow, w + grow);
        let ox = l + 2.0 * h + 12.0;
        tray(d, "Lid", ox, 0.0, ll, lw, lh, t);
        d.dim([h, w + 2.0 * h + 6.0], [h + l, w + 2.0 * h + 6.0], "L", 0.0);
        d.dim([ox + lh, lw + 2.0 * lh + 6.0], [ox + lh + ll, lw + 2.0 * lh + 6.0], "Lid L", 0.0);
        Ok(())
    }
}

pub struct HingedLidTray;
impl Template for HingedLidTray {
    fn id(&self) -> &'static str {
        "hinge-lid-tray"
    }
    fn name(&self) -> &'static str {
        "Hinged-Lid Tray"
    }
    fn summary(&self) -> &'static str {
        "One-piece tray with a lid hinged off the back wall that tucks into the front."
    }
    fn params(&self) -> Vec<ParamSpec> {
        let mut v = tray_params(6.0, 4.0, 1.5);
        v.push(params::len("tuck", "Lid tuck flap", "Flaps", 0.0, 0.0, 3.0, "Flap on the lid's front edge. 0 = automatic (¾ of H, at most 1 in)."));
        v
    }
    fn build(&self, p: &Params, d: &mut Draft) -> Result<(), String> {
        let (l, w, h) = outer(p);
        let t = p.n("t");
        let tf = if p.n("tuck") > 0.0 { p.n("tuck").min(h - t) } else { (h * 0.75).min(25.4) };
        // the lid sits above the back wall: shift the tray down by lid + tuck
        let lw = w + t;
        let oy = lw + tf;
        let (_, back) = tray(d, "Tray", 0.0, oy, l, w, h, t);
        let (bx, ly) = (h, oy); // back wall top edge
        let lid = d.child("Lid", geom::rect(bx, ly - lw, l, lw), back, [bx, ly], [bx + l, ly], 90.0);
        let cl = (t * 2.0).max(0.8);
        d.child("Lid tuck", flap(bx + cl, bx + l - cl, ly - lw, tf, -1.0, tf * 0.2, tf * 0.2, (tf * 0.5).min(6.0)), lid, [bx + cl, ly - lw], [bx + l - cl, ly - lw], 90.0);
        // lid side flaps keep the lid square
        let sd = (h * 0.6).min(lw * 0.3);
        for (x, dir) in [(bx, -1.0), (bx + l, 1.0)] {
            let poly: Vec<P> = vec![[x, ly - cl], [x + dir * sd, ly - cl - sd * 0.5], [x + dir * sd, ly - lw + sd * 0.5], [x, ly - lw]];
            d.child("Lid side flap", poly, lid, [x, ly - cl], [x, ly - lw], 90.0);
        }
        d.dim([h, oy + w + 2.0 * h + 6.0], [h + l, oy + w + 2.0 * h + 6.0], "L", 0.0);
        d.dim([l + 2.0 * h + 6.0, oy + h], [l + 2.0 * h + 6.0, oy + h + w], "W", 0.0);
        Ok(())
    }
}

#[cfg(test)]
mod tests {
    use crate::model::Kind;
    use crate::params::{IN, Values};

    fn build_at(id: &str, l: f64, w: f64, h: f64) -> crate::model::Dieline {
        let mut v = Values::new();
        for (k, x) in [("L", l), ("W", w), ("H", h)] {
            v.insert(k.into(), serde_json::json!(x * IN));
        }
        crate::generate(id, &v).unwrap().dieline
    }

    #[test]
    fn open_tray_matches_the_reference() {
        let d = build_at("open-tray", 8.0, 6.0, 2.0);
        assert!((d.cut_w / IN - 12.0).abs() < 0.005 && (d.cut_h / IN - 10.0).abs() < 0.005, "{} × {}", d.cut_w / IN, d.cut_h / IN);
        // four base creases + four glue-flap creases
        let base = 2.0 * (8.0 + 6.0) * IN;
        assert!(d.length_of(Kind::Crease) > base);
        assert_eq!(d.panels.iter().filter(|p| p.glue).count(), 4);
        assert!(d.fold3d);
    }

    #[test]
    fn telescoping_lid_clears_the_base() {
        let d = build_at("tray-lid", 9.0, 6.0, 2.5);
        assert_eq!(d.pieces.len(), 2);
        let base = d.panels.iter().filter(|p| p.name == "Base").map(|p| crate::geom::bbox(p.poly.iter().copied()).unwrap()).collect::<Vec<_>>();
        assert_eq!(base.len(), 2);
        let (bw, lw) = (base[0][2] - base[0][0], base[1][2] - base[1][0]);
        assert!(lw > bw + 2.0 * 0.457, "lid {lw} base {bw}");
    }

    #[test]
    fn hinged_lid_hangs_off_the_back_wall() {
        let d = build_at("hinge-lid-tray", 6.0, 4.0, 1.5);
        let lid = d.panels.iter().find(|p| p.name == "Lid").unwrap();
        assert_eq!(d.panels[lid.parent.unwrap()].name, "Back wall");
        assert_eq!(d.lines_of(Kind::Cut).filter(|l| l.closed).count(), 1);
    }
}
