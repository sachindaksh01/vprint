//! Open sleeve: a rectangular tube open at both ends. Panels W · H · W · H and a glue flap,
//! L long. Sized from the product: the sleeve is made a thickness bigger all round so it slides.

use super::{Template, measure_param, outer};
use crate::geom;
use crate::model::Draft;
use crate::params::{self, ParamSpec, Params};

pub struct OpenSleeve;

impl Template for OpenSleeve {
    fn id(&self) -> &'static str {
        "open-sleeve"
    }
    fn name(&self) -> &'static str {
        "Open Sleeve"
    }
    fn summary(&self) -> &'static str {
        "Open-ended wrap that slides over a tray or product."
    }
    fn params(&self) -> Vec<ParamSpec> {
        vec![
            params::len("L", "Length (L)", "Dimensions", 5.0, 0.75, 24.0, "Along the tube, open end to open end."),
            params::len("W", "Width (W)", "Dimensions", 3.0, 0.5, 16.0, "Wide face of the product."),
            params::len("H", "Height (H)", "Dimensions", 1.4, 0.2, 12.0, "Thickness of the product."),
            measure_param(),
            params::len("glue", "Glue flap", "Flaps", 0.5, 0.25, 1.25, "Side-seam flap."),
            params::flag("thumbCut", "Thumb cut-outs", "Features", true, "Half-round cuts on both open ends of the top face, to push the tray out."),
        ]
    }
    fn build(&self, p: &Params, d: &mut Draft) -> Result<(), String> {
        let (l, w, h) = outer(p);
        let g = p.n("glue");
        let xs = [g, g + w, g + w + h, g + 2.0 * w + h, g + 2.0 * w + 2.0 * h];
        let r = (w * 0.15).min(12.0);
        let thumb = p.b("thumbCut") && l > 4.0 * r;
        // top face with optional half-round cut-outs on both ends
        let m = xs[0] + w / 2.0;
        let mut top = vec![[xs[0], 0.0]];
        if thumb {
            top.extend(geom::arc([m, 0.0], r, 180.0, 0.0));
        }
        top.push([xs[1], 0.0]);
        top.push([xs[1], l]);
        if thumb {
            top.extend(geom::arc([m, l], r, 0.0, -180.0));
        }
        top.push([xs[0], l]);
        let a = d.piece("Sleeve", "Top face", top);
        let b = d.child("Side", geom::rect(xs[1], 0.0, h, l), a, [xs[1], 0.0], [xs[1], l], 90.0);
        let c = d.child("Bottom face", geom::rect(xs[2], 0.0, w, l), b, [xs[2], 0.0], [xs[2], l], 90.0);
        d.child("Side", geom::rect(xs[3], 0.0, h, l), c, [xs[3], 0.0], [xs[3], l], 90.0);
        let gi = (g * 0.6).min(l * 0.2);
        let glue = d.child("Glue flap", vec![[g, 0.0], [g, l], [0.0, l - gi], [0.0, gi]], a, [g, 0.0], [g, l], 90.0);
        d.glue(glue);
        d.dim([xs[0], l + 6.0], [xs[1], l + 6.0], "W", 0.0);
        d.dim([xs[1], l + 6.0], [xs[2], l + 6.0], "H", 0.0);
        d.dim([xs[4] + 6.0, 0.0], [xs[4] + 6.0, l], "L", 0.0);
        Ok(())
    }
}
