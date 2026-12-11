//! Pillow box: two faces W wide and L long joined by a glue flap; each end is a lens-shaped flap
//! between a curved crease (bowing into the face) and a curved cut (bowing out), both with a
//! sagitta of H/2, so the flat is (glue + 2W) × (L + H). Checked against the reference's readout
//! (5.5 × 3.5 × 1.2 in → 7.63 × 6.70 in without bleed, glue flap 5/8 in).

use super::{Template, measure_param, outer};
use crate::geom::{self, P};
use crate::model::Draft;
use crate::params::{self, ParamSpec, Params};

pub struct Pillow;

impl Template for Pillow {
    fn id(&self) -> &'static str {
        "pillow-box"
    }
    fn name(&self) -> &'static str {
        "Pillow Box"
    }
    fn summary(&self) -> &'static str {
        "Curved-end gift box: H is the box depth and sets how far the ends bow."
    }
    fn params(&self) -> Vec<ParamSpec> {
        vec![
            params::len("L", "Length (L)", "Dimensions", 5.5, 1.5, 16.0, "Length along the box, end crease to end crease."),
            params::len("W", "Width (W)", "Dimensions", 3.5, 1.0, 10.0, "Face width."),
            params::len("H", "Depth (H)", "Dimensions", 1.2, 0.3, 4.0, "How thick the box opens; the ends bow H/2."),
            measure_param(),
            params::len("glue", "Glue flap", "Flaps", 0.625, 0.375, 1.0, "Side-seam flap."),
        ]
    }
    fn build(&self, p: &Params, d: &mut Draft) -> Result<(), String> {
        let (l, w, h) = outer(p);
        if h > w * 0.8 {
            return Err(format!("Depth H ({h:.1} mm) must stay under 0.8 × W ({:.1} mm) or the ends cannot close.", w * 0.8));
        }
        let g = p.n("glue");
        let s = h / 2.0;
        let mut faces = Vec::new();
        for i in 0..2 {
            let x0 = g + w * i as f64;
            let x1 = x0 + w;
            // top crease runs x0 → x1 bowing down into the face; bottom crease x1 → x0 bowing up
            let top_crease = geom::arc_sagitta([x0, 0.0], [x1, 0.0], -s);
            let bot_crease = geom::arc_sagitta([x1, l], [x0, l], -s);
            let mut face: Vec<P> = top_crease.clone();
            face.extend(bot_crease.iter().copied());
            let parent = if i == 0 { None } else { Some(faces[0]) };
            let idx = match parent {
                None => d.piece("Pillow", "Back face", face),
                Some(pi) => d.child("Front face", face, pi, [x0, 0.0], [x0, l], 0.0),
            };
            faces.push(idx);
            // end flaps: crease + outer cut arc
            let top_cut = geom::arc_sagitta([x1, 0.0], [x0, 0.0], -s);
            let mut lens: Vec<P> = top_crease.clone();
            lens.extend(top_cut.iter().skip(1).take(top_cut.len().saturating_sub(2)).copied());
            d.child_curved("Top end", lens, idx, top_crease, 90.0);
            let bot_cut = geom::arc_sagitta([x0, l], [x1, l], -s);
            let mut lens: Vec<P> = bot_crease.clone();
            lens.extend(bot_cut.iter().skip(1).take(bot_cut.len().saturating_sub(2)).copied());
            d.child_curved("Bottom end", lens, idx, bot_crease, 90.0);
        }
        let gi = (g * 0.6).min(l * 0.15);
        let glue = d.child("Glue flap", vec![[g, 0.0], [g, l], [0.0, l - gi], [0.0, gi]], faces[0], [g, 0.0], [g, l], 0.0);
        d.glue(glue);
        d.dim([g + w, l + s + 6.0], [g + 2.0 * w, l + s + 6.0], "W", 0.0);
        d.dim([g + 2.0 * w + 6.0, 0.0], [g + 2.0 * w + 6.0, l], "L", 0.0);
        Ok(())
    }
}

#[cfg(test)]
mod tests {
    use crate::params::{IN, Values};

    #[test]
    fn pillow_flat_size_matches_the_reference() {
        let mut v = Values::new();
        for (k, x) in [("L", 5.5), ("W", 3.5), ("H", 1.2)] {
            v.insert(k.into(), serde_json::json!(x * IN));
        }
        let d = crate::generate("pillow-box", &v).unwrap().dieline;
        assert!((d.cut_w / IN - 7.625).abs() < 0.01, "w {}", d.cut_w / IN);
        assert!((d.cut_h / IN - 6.70).abs() < 0.01, "h {}", d.cut_h / IN);
        // the curved creases are creases, not cuts: four of them, each a bit longer than W
        let creases: Vec<_> = d.lines_of(crate::model::Kind::Crease).collect();
        let curved: f64 = creases.iter().map(|c| crate::geom::length(&c.pts, false)).sum();
        assert!(curved > 4.0 * 3.5 * IN, "crease length {curved}");
        assert!(!d.fold3d);
    }
}
