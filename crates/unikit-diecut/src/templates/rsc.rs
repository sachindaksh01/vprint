//! Regular Slotted Container (RSC): the corrugated shipper. Panels L · W · L · W plus a
//! manufacturer's joint; every panel carries a top and a bottom flap W/2 deep, so the long
//! outer flaps meet in the middle. Flaps are separated by slots.

use super::{Template, flap, measure_param, outer};
use crate::geom;
use crate::model::Draft;
use crate::params::{self, ParamSpec, Params};

pub struct Rsc;

impl Template for Rsc {
    fn id(&self) -> &'static str {
        "rsc"
    }
    fn name(&self) -> &'static str {
        "Shipping Box (RSC)"
    }
    fn summary(&self) -> &'static str {
        "Corrugated shipper: four walls, four flaps top and bottom; outer flaps meet in the middle."
    }
    fn params(&self) -> Vec<ParamSpec> {
        let mut v = vec![
            params::len("L", "Length (L)", "Dimensions", 12.0, 2.0, 48.0, "Long wall."),
            params::len("W", "Width (W)", "Dimensions", 9.0, 2.0, 36.0, "Short wall; the flaps are W/2 deep."),
            params::len("H", "Height (H)", "Dimensions", 6.0, 1.0, 48.0, "Wall height."),
            measure_param(),
            params::len("glue", "Joint", "Flaps", 1.25, 0.75, 2.0, "Manufacturer's joint (glued or taped)."),
            params::len_mm("slot", "Slot width", "Flaps", 6.35, 3.0, 12.7, "Gap between flaps — about twice the board."),
        ];
        // corrugated is thicker than card
        v.push(params::len_mm("tCorr", "Board (for inside sizes)", "Material", 3.2, 1.0, 8.0, "E-flute ≈ 1.6 mm, B ≈ 3.2 mm, C ≈ 4 mm. Used when sizes are inside."));
        v
    }
    fn build(&self, p: &Params, d: &mut Draft) -> Result<(), String> {
        let (mut l, mut w, mut h) = outer(p);
        if p.s("measure") == "inner" {
            // swap the card allowance for the board's
            let (t, tb) = (p.n("t"), p.n("tCorr"));
            l += 2.0 * (tb - t);
            w += 2.0 * (tb - t);
            h += 2.0 * (tb - t);
        }
        let g = p.n("glue");
        let s = p.n("slot");
        let fd = w / 2.0;
        let xs = [g, g + l, g + l + w, g + 2.0 * l + w, g + 2.0 * l + 2.0 * w];
        let widths = [l, w, l, w];
        let names = ["Wall L", "Wall W", "Wall L", "Wall W"];
        let mut prev: Option<usize> = None;
        for i in 0..4 {
            let x0 = xs[i];
            let x1 = x0 + widths[i];
            let idx = match prev {
                None => d.piece("RSC", names[i], geom::rect(x0, 0.0, widths[i], h)),
                Some(pp) => d.child(names[i], geom::rect(x0, 0.0, widths[i], h), pp, [x0, 0.0], [x0, h], 90.0),
            };
            prev = Some(idx);
            let in0 = if i == 0 { 0.0 } else { s / 2.0 };
            let in1 = if i == 3 { 0.0 } else { s / 2.0 };
            for (y, dir, nm) in [(0.0, -1.0, "Top flap"), (h, 1.0, "Bottom flap")] {
                // flaps hinge on the slot-narrowed edge
                let mut poly = flap(x0 + in0, x1 - in1, y, fd, dir, 0.0, 0.0, 0.0);
                poly.dedup();
                d.child(nm, poly, idx, [x0 + in0, y], [x1 - in1, y], 90.0);
            }
            if i == 0 {
                let gi = g * 0.4;
                let joint = d.child("Joint", vec![[g, 0.0], [g, h], [0.0, h - gi], [0.0, gi]], idx, [g, 0.0], [g, h], 90.0);
                d.glue(joint);
            }
        }
        d.dim([xs[0], h + fd + 8.0], [xs[1], h + fd + 8.0], "L", 0.0);
        d.dim([xs[1], h + fd + 8.0], [xs[2], h + fd + 8.0], "W", 0.0);
        d.dim([xs[4] + 8.0, 0.0], [xs[4] + 8.0, h], "H", 0.0);
        Ok(())
    }
}

#[cfg(test)]
mod tests {
    use crate::params::{IN, Values};

    #[test]
    fn rsc_flaps_meet_in_the_middle() {
        let mut v = Values::new();
        for (k, x) in [("L", 12.0), ("W", 9.0), ("H", 6.0)] {
            v.insert(k.into(), serde_json::json!(x * IN));
        }
        let d = crate::generate("rsc", &v).unwrap().dieline;
        // H + 2 × W/2 tall, joint + 2L + 2W wide
        assert!((d.cut_h / IN - 15.0).abs() < 0.005, "{}", d.cut_h / IN);
        assert!((d.cut_w / IN - 43.25).abs() < 0.005, "{}", d.cut_w / IN);
        // 3 slots top + 3 bottom, each W/2 deep on both sides
        let slits = d.lines_of(crate::model::Kind::Cut).filter(|l| !l.closed).count();
        assert_eq!(slits, 0, "slots are part of the outline");
    }
}
