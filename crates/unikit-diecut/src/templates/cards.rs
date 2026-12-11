//! Flat and folded cards: Gift-Card Holder, Place Card / Table Tent, Belly Band, Gift Tag,
//! Bookmark. These are cut shapes with at most one fold, so they share small helpers.

use super::{Template, scalloped};
use crate::geom::{self, P};
use crate::model::Draft;
use crate::params::{self, IN, ParamSpec, Params};

/// Closed rectangle outline with optional rounded corners (screen-clockwise).
fn card(x: f64, y: f64, w: f64, h: f64, r: f64) -> Vec<P> {
    geom::rounded_rect(x, y, w, h, r)
}

/* ───────── Gift-card holder ───────── */

pub struct GiftCardHolder;
impl Template for GiftCardHolder {
    fn id(&self) -> &'static str {
        "gift-card-holder"
    }
    fn name(&self) -> &'static str {
        "Gift-Card Holder"
    }
    fn summary(&self) -> &'static str {
        "Folds like a book; four corner slits hold a standard card on the right-hand panel."
    }
    fn params(&self) -> Vec<ParamSpec> {
        vec![
            params::len("L", "Panel width (L)", "Dimensions", 4.0, 3.6, 9.0, "Width of one folded panel; the blank is twice as wide."),
            params::len("W", "Panel height (W)", "Dimensions", 3.0, 2.4, 9.0, "Height of the holder."),
            params::len_mm("cardW", "Card width", "Features", 85.6, 50.0, 120.0, "ISO/ID-1 card = 85.6 × 54 mm."),
            params::len_mm("cardH", "Card height", "Features", 53.98, 30.0, 90.0, ""),
            params::len_mm("radius", "Corner radius", "Features", 3.0, 0.0, 15.0, "Outer corners."),
        ]
    }
    fn build(&self, p: &Params, d: &mut Draft) -> Result<(), String> {
        let (l, w) = (p.n("L"), p.n("W"));
        let (cw, ch) = (p.n("cardW"), p.n("cardH"));
        if cw + 8.0 > l || ch + 8.0 > w {
            return Err(format!("A {cw:.1} × {ch:.1} mm card needs a panel of at least {:.1} × {:.1} mm.", cw + 8.0, ch + 8.0));
        }
        let r = p.n("radius").min(w / 4.0);
        // outline as two panels: left (rounded on the left), right (rounded on the right)
        let left: Vec<P> = {
            let mut v = vec![[l, 0.0], [l, w]];
            v.extend(geom::arc([r, w - r], r, 90.0, 180.0));
            v.extend(geom::arc([r, r], r, 180.0, 270.0));
            geom::dedupe(v)
        };
        let right: Vec<P> = {
            let mut v = vec![[l, 0.0]];
            v.extend(geom::arc([2.0 * l - r, r], r, 270.0, 360.0));
            v.extend(geom::arc([2.0 * l - r, w - r], r, 0.0, 90.0));
            v.push([l, w]);
            geom::dedupe(v)
        };
        let a = d.piece("Holder", "Cover", left);
        let b = d.child("Card panel", right, a, [l, 0.0], [l, w], 150.0);
        let _ = b;
        // corner slits across each card corner, square to the diagonal
        let (cx, cy) = (l + l / 2.0, w / 2.0);
        let s = 7.0; // half slit length
        let inset = 4.0;
        for (sx, sy) in [(-1.0, -1.0), (1.0, -1.0), (1.0, 1.0), (-1.0, 1.0)] {
            let corner = [cx + sx * cw / 2.0, cy + sy * ch / 2.0];
            let k = std::f64::consts::FRAC_1_SQRT_2;
            let c = [corner[0] - sx * inset * k, corner[1] - sy * inset * k];
            let along = [sx * k, -sy * k];
            d.cut(vec![geom::sub(c, geom::scale(along, s)), geom::add(c, geom::scale(along, s))], false);
        }
        d.guide(geom::rect(cx - cw / 2.0, cy - ch / 2.0, cw, ch), true);
        d.dim([0.0, w + 6.0], [l, w + 6.0], "L", 0.0);
        d.dim([2.0 * l + 6.0, 0.0], [2.0 * l + 6.0, w], "W", 0.0);
        Ok(())
    }
}

/* ───────── Place card / table tent ───────── */

pub struct PlaceCard;
impl Template for PlaceCard {
    fn id(&self) -> &'static str {
        "place-card"
    }
    fn name(&self) -> &'static str {
        "Place Card / Table Tent"
    }
    fn summary(&self) -> &'static str {
        "Folded in half to stand on a table; the blank is twice the finished height."
    }
    fn params(&self) -> Vec<ParamSpec> {
        vec![
            params::len("L", "Width (L)", "Dimensions", 3.5, 1.5, 12.0, "Finished width."),
            params::len("W", "Height (W)", "Dimensions", 2.0, 1.0, 9.0, "Finished (folded) height."),
            params::len_mm("radius", "Corner radius", "Features", 0.0, 0.0, 15.0, ""),
        ]
    }
    fn build(&self, p: &Params, d: &mut Draft) -> Result<(), String> {
        let (l, w) = (p.n("L"), p.n("W"));
        let r = p.n("radius").min(w / 3.0).min(l / 3.0);
        let mut top = vec![[0.0, w]];
        top.extend(geom::arc([r, r], r, 180.0, 270.0));
        top.extend(geom::arc([l - r, r], r, 270.0, 360.0));
        top.push([l, w]);
        let mut bottom = vec![[l, w]];
        bottom.extend(geom::arc([l - r, 2.0 * w - r], r, 0.0, 90.0));
        bottom.extend(geom::arc([r, 2.0 * w - r], r, 90.0, 180.0));
        bottom.push([0.0, w]);
        let a = d.piece("Card", "Front", geom::dedupe(top));
        d.child("Back", geom::dedupe(bottom), a, [0.0, w], [l, w], 120.0);
        d.dim([0.0, 2.0 * w + 6.0], [l, 2.0 * w + 6.0], "L", 0.0);
        d.dim([l + 6.0, 0.0], [l + 6.0, w], "W", 0.0);
        Ok(())
    }
}

/* ───────── Belly band ───────── */

pub struct BellyBand;
impl Template for BellyBand {
    fn id(&self) -> &'static str {
        "belly-band"
    }
    fn name(&self) -> &'static str {
        "Belly Band"
    }
    fn summary(&self) -> &'static str {
        "A strip the length of the product's girth, closed with glue or a tuck lock."
    }
    fn params(&self) -> Vec<ParamSpec> {
        vec![
            params::len("L", "Girth (L)", "Dimensions", 9.0, 2.0, 40.0, "Distance around the product."),
            params::len("W", "Band height (W)", "Dimensions", 2.0, 0.5, 12.0, ""),
            params::choice("closure", "Closure", "Features", "glue", &[("glue", "Glue overlap"), ("tuck", "Tuck lock")], ""),
            params::len("overlap", "Glue overlap", "Features", 0.5, 0.25, 2.0, "Extra length glued under the other end."),
            params::len_mm("radius", "Corner radius", "Features", 2.0, 0.0, 10.0, ""),
        ]
    }
    fn build(&self, p: &Params, d: &mut Draft) -> Result<(), String> {
        let (l, w) = (p.n("L"), p.n("W"));
        let r = p.n("radius").min(w / 3.0);
        d.flat_only();
        if p.s("closure") == "tuck" {
            // a narrower tab on the right end slides through a slit near the left end
            let tab_w = w * 0.5;
            let tab_l = (w * 0.45).clamp(8.0, 25.0);
            let (y0, y1) = ((w - tab_w) / 2.0, (w + tab_w) / 2.0);
            let tr = (tab_w * 0.3).min(tab_l * 0.5);
            let mut v = vec![[0.0, 0.0], [l, 0.0], [l, y0]];
            v.extend(geom::arc([l + tab_l - tr, y0 + tr], tr, 270.0, 360.0));
            v.extend(geom::arc([l + tab_l - tr, y1 - tr], tr, 0.0, 90.0));
            v.extend([[l, y1], [l, w], [0.0, w]]);
            d.piece("Band", "Band", geom::dedupe(v));
            let sx = 10.0_f64.min(l * 0.05);
            d.cut(vec![[sx, (w - tab_w) / 2.0 - 1.0], [sx, (w + tab_w) / 2.0 + 1.0]], false);
        } else {
            let o = p.n("overlap");
            d.piece("Band", "Band", card(0.0, 0.0, l + o, w, r));
            d.glue_area(geom::rect(l, 0.0, o, w));
        }
        d.dim([0.0, w + 6.0], [l, w + 6.0], "L", 0.0);
        d.dim([-6.0, 0.0], [-6.0, w], "W", 0.0);
        Ok(())
    }
}

/* ───────── Gift tag ───────── */

pub struct GiftTag;
impl Template for GiftTag {
    fn id(&self) -> &'static str {
        "gift-tag"
    }
    fn name(&self) -> &'static str {
        "Gift Tag"
    }
    fn summary(&self) -> &'static str {
        "Luggage, ticket, scallop or rounded tag with a hang hole and an optional reinforcing ring."
    }
    fn params(&self) -> Vec<ParamSpec> {
        vec![
            params::len("L", "Width (L)", "Dimensions", 2.0, 0.75, 8.0, ""),
            params::len("W", "Height (W)", "Dimensions", 3.5, 1.0, 10.0, ""),
            params::choice("tagShape", "Shape", "Features", "luggage", &[("luggage", "Luggage"), ("ticket", "Ticket"), ("scallop", "Scallop"), ("rect", "Rounded")], ""),
            params::len("hole", "Hole diameter", "Features", 0.25, 0.0, 0.6, "0 = no hole."),
            params::flag("ring", "Reinforcing ring", "Features", true, "A separate ring to glue round the hole."),
        ]
    }
    fn build(&self, p: &Params, d: &mut Draft) -> Result<(), String> {
        let (l, w) = (p.n("L"), p.n("W"));
        d.flat_only();
        let outline: Vec<P> = match p.s("tagShape") {
            "luggage" => {
                let c = l * 0.22;
                vec![[c, 0.0], [l - c, 0.0], [l, c], [l, w], [0.0, w], [0.0, c]]
            }
            "ticket" => {
                let r = l.min(w) * 0.12;
                let mut v = Vec::new();
                v.extend(geom::arc([l, 0.0], r, 180.0, 90.0));
                v.extend(geom::arc([l, w], r, 270.0, 180.0));
                v.extend(geom::arc([0.0, w], r, 0.0, -90.0));
                v.extend(geom::arc([0.0, 0.0], r, 90.0, 0.0));
                geom::dedupe(v)
            }
            "scallop" => scalloped(&geom::rect(0.0, 0.0, l, w), (l.min(w) / 6.0).clamp(4.0, 10.0)),
            _ => card(0.0, 0.0, l, w, (l.min(w) * 0.08).min(6.0)),
        };
        d.piece("Tag", "Tag", outline);
        let hd = p.n("hole");
        if hd > 0.0 {
            let c = [l / 2.0, (l * 0.22).max(hd) + hd * 0.6 + 2.0];
            d.cut(geom::circle(c, hd / 2.0), true);
            if p.b("ring") {
                let ro = hd * 1.5 + 3.0;
                let rc = [l + 6.0 + ro, ro];
                d.piece("Ring", "Ring", geom::circle(rc, ro));
                d.cut(geom::circle(rc, hd / 2.0), true);
            }
        }
        d.dim([0.0, w + 6.0], [l, w + 6.0], "L", 0.0);
        d.dim([-6.0, 0.0], [-6.0, w], "W", 0.0);
        let _ = IN;
        Ok(())
    }
}

/* ───────── Bookmark ───────── */

pub struct Bookmark;
impl Template for Bookmark {
    fn id(&self) -> &'static str {
        "bookmark"
    }
    fn name(&self) -> &'static str {
        "Bookmark"
    }
    fn summary(&self) -> &'static str {
        "Rounded, pointed or scalloped bookmark with a tassel hole."
    }
    fn params(&self) -> Vec<ParamSpec> {
        vec![
            params::len("L", "Width (L)", "Dimensions", 1.5, 0.75, 4.0, ""),
            params::len("W", "Height (W)", "Dimensions", 6.0, 3.0, 12.0, ""),
            params::choice("bookmarkShape", "Shape", "Features", "rounded", &[("rounded", "Rounded"), ("pointed", "Pointed"), ("scallop", "Scallop")], ""),
            params::len("hole", "Tassel hole", "Features", 0.2, 0.0, 0.5, "0 = no hole."),
        ]
    }
    fn build(&self, p: &Params, d: &mut Draft) -> Result<(), String> {
        let (l, w) = (p.n("L"), p.n("W"));
        d.flat_only();
        let outline = match p.s("bookmarkShape") {
            "pointed" => {
                let pd = l * 0.5;
                let r = (l * 0.1).min(4.0);
                let mut v = Vec::new();
                v.extend(geom::arc([r, r], r, 180.0, 270.0));
                v.extend(geom::arc([l - r, r], r, 270.0, 360.0));
                v.extend([[l, w - pd], [l / 2.0, w], [0.0, w - pd]]);
                geom::dedupe(v)
            }
            "scallop" => scalloped(&geom::rect(0.0, 0.0, l, w), (l / 5.0).clamp(3.0, 8.0)),
            _ => card(0.0, 0.0, l, w, (l * 0.1).min(4.0)),
        };
        d.piece("Bookmark", "Bookmark", outline);
        let hd = p.n("hole");
        if hd > 0.0 {
            d.cut(geom::circle([l / 2.0, 0.35 * IN + hd / 2.0], hd / 2.0), true);
        }
        d.dim([0.0, w + 6.0], [l, w + 6.0], "L", 0.0);
        d.dim([-6.0, 0.0], [-6.0, w], "W", 0.0);
        Ok(())
    }
}

#[cfg(test)]
mod tests {
    use crate::model::Kind;
    use crate::params::Values;

    #[test]
    fn gift_card_holder_has_four_slits_and_a_fold() {
        let d = crate::generate("gift-card-holder", &Values::new()).unwrap().dieline;
        assert_eq!(d.lines_of(Kind::Cut).filter(|l| !l.closed).count(), 4);
        assert_eq!(d.lines_of(Kind::Crease).count(), 1);
    }

    #[test]
    fn card_too_big_for_panel_is_refused() {
        let mut v = Values::new();
        v.insert("cardW".into(), serde_json::json!(110.0));
        assert!(crate::generate("gift-card-holder", &v).is_err());
    }

    #[test]
    fn tag_ring_is_a_second_piece() {
        let d = crate::generate("gift-tag", &Values::new()).unwrap().dieline;
        assert_eq!(d.pieces.len(), 2);
        let mut v = Values::new();
        v.insert("ring".into(), serde_json::json!(false));
        assert_eq!(crate::generate("gift-tag", &v).unwrap().dieline.pieces.len(), 1);
    }

    #[test]
    fn every_tag_and_bookmark_shape_builds() {
        for s in ["luggage", "ticket", "scallop", "rect"] {
            let mut v = Values::new();
            v.insert("tagShape".into(), serde_json::json!(s));
            crate::generate("gift-tag", &v).unwrap();
        }
        for s in ["rounded", "pointed", "scallop"] {
            let mut v = Values::new();
            v.insert("bookmarkShape".into(), serde_json::json!(s));
            crate::generate("bookmark", &v).unwrap();
        }
    }

    #[test]
    fn belly_band_glue_overlap_is_marked() {
        let d = crate::generate("belly-band", &Values::new()).unwrap().dieline;
        assert_eq!(d.lines_of(Kind::Glue).count(), 1);
        let mut v = Values::new();
        v.insert("closure".into(), serde_json::json!("tuck"));
        let d = crate::generate("belly-band", &v).unwrap().dieline;
        assert_eq!(d.lines_of(Kind::Glue).count(), 0);
        assert_eq!(d.lines_of(Kind::Cut).filter(|l| !l.closed).count(), 1);
    }
}
