//! Folding cartons with a glued side seam: Straight Tuck End, Reverse Tuck End, Sealed-End.
//!
//! Flat layout, left to right: glue flap · back (L) · side (W) · front (L) · side (W); the body is
//! H tall. Tuck lids are W deep with a tongue past them; dust flaps sit on the side panels.
//! Flat size = (glue + 2L + 2W) × (H + 2(W + tongue)) — checked against the reference's flat
//! size readout (3 × 0.6 × 5 in → 7.70 × 7.30 in without bleed).

use super::{Template, flap, measure_param, outer};
use crate::geom::{self, P};
use crate::model::Draft;
use crate::params::{self, IN, ParamSpec, Params};

#[derive(Clone, Copy, PartialEq)]
enum Style {
    Straight,
    Reverse,
    Sealed,
}

fn specs(style: Style, l: f64, w: f64, h: f64) -> Vec<ParamSpec> {
    let mut v = vec![
        params::len("L", "Length (L)", "Dimensions", l, 0.5, 20.0, "Front panel width."),
        params::len("W", "Width / depth (W)", "Dimensions", w, 0.25, 12.0, "Side panel width — the box depth."),
        params::len("H", "Height (H)", "Dimensions", h, 0.5, 24.0, "Body height, top crease to bottom crease."),
        measure_param(),
        params::len("glue", "Glue flap", "Flaps", 0.5, 0.25, 1.25, "Side-seam flap glued inside the last side panel."),
    ];
    if style != Style::Sealed {
        v.push(params::len("tongue", "Tuck tongue", "Flaps", 0.0, 0.0, 2.5, "0 = automatic (0.55 in, less on short boxes). Longer holds tighter; the flat gets taller."));
        v.push(params::flag("topNotch", "Top thumb notch", "Thumb notch", true, "Half-round finger notch where the top tongue tucks in."));
        v.push(params::flag("bottomNotch", "Bottom thumb notch", "Thumb notch", true, "Half-round finger notch where the bottom tongue tucks in."));
    }
    v.push(params::flag("windowCut", "Window (front panel)", "Features", false, "Rounded window in the front panel."));
    v.push(params::flag("euroHanger", "Euro hanger slot (back panel)", "Features", false, "Hang slot near the top of the back panel."));
    v
}

fn build(style: Style, p: &Params, d: &mut Draft) -> Result<(), String> {
    let (l, w, h) = outer(p);
    let t = p.n("t");
    let g = p.n("glue");
    let tg = if style == Style::Sealed {
        0.0
    } else if p.n("tongue") > 0.0 {
        p.n("tongue")
    } else {
        (0.55 * IN).min(h * 0.4)
    };
    if g > w * 0.95 + IN * 0.5 {
        d.warn("The glue flap is wider than the side panel it glues to.");
    }
    if tg > h * 0.45 {
        return Err(format!("The tongue ({tg:.1} mm) is too long for a {h:.1} mm tall box — at most {:.1} mm.", h * 0.45));
    }
    let xb = g; // back
    let xs1 = xb + l; // side 1
    let xf = xs1 + w; // front
    let xs2 = xf + l; // side 2
    let xe = xs2 + w;

    let notch_r = (l * 0.2).min(9.5).min(w * 1.2).max(3.0);
    let notch_ok = l > notch_r * 3.0;
    // which free L-panel edges carry a thumb notch: (panel x, top?)
    let (back_top_notch, back_bot_notch, front_top_notch, front_bot_notch) = match style {
        Style::Straight => (false, false, p.b("topNotch"), p.b("bottomNotch")),
        Style::Reverse => (false, p.b("bottomNotch"), p.b("topNotch"), false),
        Style::Sealed => (false, false, false, false),
    };
    let body = |x0: f64, top_notch: bool, bot_notch: bool| -> Vec<P> {
        let m = x0 + l / 2.0;
        let mut v = vec![[x0, 0.0]];
        if top_notch && notch_ok {
            v.extend(geom::arc([m, 0.0], notch_r, 180.0, 0.0));
        }
        v.push([x0 + l, 0.0]);
        v.push([x0 + l, h]);
        if bot_notch && notch_ok {
            v.extend(geom::arc([m, h], notch_r, 0.0, -180.0));
        }
        v.push([x0, h]);
        v
    };
    let back = d.piece("Carton", "Back", body(xb, back_top_notch, back_bot_notch));
    let side1 = d.child("Side", geom::rect(xs1, 0.0, w, h), back, [xs1, 0.0], [xs1, h], 90.0);
    let front = d.child("Front", body(xf, front_top_notch, front_bot_notch), side1, [xf, 0.0], [xf, h], 90.0);
    let side2 = d.child("Side", geom::rect(xs2, 0.0, w, h), front, [xs2, 0.0], [xs2, h], 90.0);
    let gi = (g * 0.6).min(h * 0.2);
    let glue = d.child("Glue flap", vec![[xb, 0.0], [xb, h], [0.0, h - gi], [0.0, gi]], back, [xb, 0.0], [xb, h], 90.0);
    d.glue(glue);

    // ends: (y of the crease, direction away from the body)
    for (y, dir, top) in [(0.0, -1.0, true), (h, 1.0, false)] {
        let lid_on_back = match style {
            Style::Straight => true,
            Style::Reverse => top,
            Style::Sealed => true,
        };
        let (lid_x, lid_parent, other_x, other_parent) = if lid_on_back { (xb, back, xf, front) } else { (xf, front, xb, back) };
        let cl = (t * 2.0).max(0.8);
        if style == Style::Sealed {
            // outer glue flap W deep on one L panel, inner flap 0.6 W on the other
            let outer_flap = d.child(if top { "Top outer flap" } else { "Bottom outer flap" }, flap(lid_x, lid_x + l, y, w - t, dir, cl, cl, 0.0), lid_parent, [lid_x, y], [lid_x + l, y], 90.0);
            d.glue(outer_flap);
            d.child(if top { "Top inner flap" } else { "Bottom inner flap" }, flap(other_x, other_x + l, y, w * 0.6, dir, cl, cl, 0.0), other_parent, [other_x, y], [other_x + l, y], 90.0);
        } else {
            let lid = d.child(if top { "Top lid" } else { "Bottom lid" }, vec![[lid_x, y], [lid_x, y + dir * w], [lid_x + l, y + dir * w], [lid_x + l, y]], lid_parent, [lid_x, y], [lid_x + l, y], 90.0);
            let tc = cl;
            let yt = y + dir * w;
            let r = (tg * 0.7).min(l * 0.2);
            d.child(if top { "Top tongue" } else { "Bottom tongue" }, flap(lid_x + tc, lid_x + l - tc, yt, tg, dir, tg * 0.15, tg * 0.15, r), lid, [lid_x + tc, yt], [lid_x + l - tc, yt], 90.0);
        }
        // dust flaps on both side panels
        let dd = if style == Style::Sealed { w * 0.45 } else { (l * 0.45).min(w.max(8.0)).min(w + tg) };
        for (sx, parent) in [(xs1, side1), (xs2, side2)] {
            let slant = (w * 0.25).min(dd * 0.5);
            d.child("Dust flap", flap(sx, sx + w, y, dd, dir, slant, slant * 0.4, 0.0), parent, [sx, y], [sx + w, y], 90.0);
        }
    }

    if p.b("windowCut") {
        let (mx, my) = ((l * 0.18).max(6.0), (h * 0.18).max(8.0));
        if l - 2.0 * mx > 6.0 && h - 2.0 * my > 6.0 {
            d.cut(geom::rounded_rect(xf + mx, my, l - 2.0 * mx, h - 2.0 * my, 3.0), true);
        } else {
            d.warn("The front panel is too small for a window.");
        }
    }
    if p.b("euroHanger") {
        let sw = (l * 0.6).min(32.0);
        let sh = 6.5;
        if sw > 10.0 && h > 30.0 {
            d.cut(geom::rounded_rect(xb + (l - sw) / 2.0, 7.0, sw, sh, sh / 2.0), true);
        } else {
            d.warn("The back panel is too small for a hang slot.");
        }
    }
    let ybot = h + w + tg + 6.0;
    d.dim([xf, ybot], [xf + l, ybot], "L", 0.0);
    d.dim([xs2, ybot], [xe, ybot], "W", 0.0);
    d.dim([xe + 6.0, 0.0], [xe + 6.0, h], "H", 0.0);
    Ok(())
}

pub struct StraightTuck;
impl Template for StraightTuck {
    fn id(&self) -> &'static str {
        "tuck-end"
    }
    fn name(&self) -> &'static str {
        "Straight Tuck End"
    }
    fn summary(&self) -> &'static str {
        "Card / tuck box — both tuck lids hang off the back panel."
    }
    fn params(&self) -> Vec<ParamSpec> {
        specs(Style::Straight, 3.0, 0.6, 5.0)
    }
    fn build(&self, p: &Params, d: &mut Draft) -> Result<(), String> {
        build(Style::Straight, p, d)
    }
}

pub struct ReverseTuck;
impl Template for ReverseTuck {
    fn id(&self) -> &'static str {
        "reverse-tuck-end"
    }
    fn name(&self) -> &'static str {
        "Reverse Tuck End"
    }
    fn summary(&self) -> &'static str {
        "Top lid off the back panel, bottom lid off the front — cosmetics and pharma cartons."
    }
    fn params(&self) -> Vec<ParamSpec> {
        specs(Style::Reverse, 4.43, 0.98, 7.29)
    }
    fn build(&self, p: &Params, d: &mut Draft) -> Result<(), String> {
        build(Style::Reverse, p, d)
    }
}

pub struct SealedEnd;
impl Template for SealedEnd {
    fn id(&self) -> &'static str {
        "glue-carton"
    }
    fn name(&self) -> &'static str {
        "Sealed-End Carton"
    }
    fn summary(&self) -> &'static str {
        "Glued tube, both ends closed by glued flaps — no tuck, no lock."
    }
    fn params(&self) -> Vec<ParamSpec> {
        specs(Style::Sealed, 2.5, 1.4, 5.0)
    }
    fn build(&self, p: &Params, d: &mut Draft) -> Result<(), String> {
        build(Style::Sealed, p, d)
    }
}

#[cfg(test)]
mod tests {
    use crate::params::{IN, Values};

    fn build_at(id: &str, l: f64, w: f64, h: f64) -> crate::model::Dieline {
        let mut v = Values::new();
        v.insert("L".into(), serde_json::json!(l * IN));
        v.insert("W".into(), serde_json::json!(w * IN));
        v.insert("H".into(), serde_json::json!(h * IN));
        crate::generate(id, &v).unwrap().dieline
    }

    #[test]
    fn straight_tuck_flat_size_matches_the_reference() {
        // reference readout: 7.95 × 7.55 in including 0.125 in bleed all round
        let d = build_at("tuck-end", 3.0, 0.6, 5.0);
        assert!((d.cut_w / IN - 7.70).abs() < 0.01, "w {}", d.cut_w / IN);
        assert!((d.cut_h / IN - 7.30).abs() < 0.01, "h {}", d.cut_h / IN);
        assert!((d.width / IN - 7.95).abs() < 0.01 && (d.height / IN - 7.55).abs() < 0.01);
    }

    #[test]
    fn straight_tuck_creases_are_where_the_box_folds() {
        let d = build_at("tuck-end", 3.0, 0.6, 5.0);
        let (l, w, h) = (3.0 * IN, 0.6 * IN, 5.0 * IN);
        let tg = 0.55 * IN;
        let cl = 0.914; // 2 × 0.457 mm
        // 4 vertical body creases (H each) + 2 lid creases (L) + 2 tongue creases + 4 dust-flap creases (W)
        let expect = 4.0 * h + 2.0 * l + 2.0 * (l - 2.0 * cl) + 4.0 * w;
        let got = d.length_of(crate::model::Kind::Crease);
        assert!((got - expect).abs() < 0.05, "crease {got} vs {expect}");
        let _ = tg;
    }

    #[test]
    fn reverse_tuck_puts_lids_on_opposite_panels() {
        let d = build_at("reverse-tuck-end", 4.43, 0.98, 7.29);
        let top = d.panels.iter().find(|p| p.name == "Top lid").unwrap();
        let bottom = d.panels.iter().find(|p| p.name == "Bottom lid").unwrap();
        assert_ne!(d.panels[top.parent.unwrap()].name, d.panels[bottom.parent.unwrap()].name);
    }

    #[test]
    fn too_long_tongue_is_refused() {
        let mut v = Values::new();
        v.insert("H".into(), serde_json::json!(20.0));
        v.insert("tongue".into(), serde_json::json!(20.0));
        assert!(crate::generate("tuck-end", &v).is_err());
    }
}
