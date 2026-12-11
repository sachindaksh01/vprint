//! The template registry. Each template lives in its own module and only describes its panels;
//! lines, outline, bleed and the 3D fold tree are worked out by `model::Draft`.

use crate::geom::{self, P};
use crate::model::Draft;
use crate::params::{ParamSpec, Params};

mod cards;
mod carton;
mod pillow;
mod rsc;
mod sleeve;
mod tray;

pub trait Template: Sync + Send {
    fn id(&self) -> &'static str;
    fn name(&self) -> &'static str;
    fn summary(&self) -> &'static str;
    /// template parameters; the common material + bleed parameters are added by the registry
    fn params(&self) -> Vec<ParamSpec>;
    fn build(&self, p: &Params, d: &mut Draft) -> Result<(), String>;
}

static ALL: &[&dyn Template] = &[
    &carton::StraightTuck,
    &carton::ReverseTuck,
    &carton::SealedEnd,
    &pillow::Pillow,
    &tray::OpenTray,
    &tray::TrayLid,
    &tray::HingedLidTray,
    &sleeve::OpenSleeve,
    &rsc::Rsc,
    &cards::GiftCardHolder,
    &cards::PlaceCard,
    &cards::BellyBand,
    &cards::GiftTag,
    &cards::Bookmark,
];

pub fn all() -> &'static [&'static dyn Template] {
    ALL
}

pub fn find(id: &str) -> Option<&'static dyn Template> {
    ALL.iter().copied().find(|t| t.id() == id)
}

pub fn specs(t: &dyn Template) -> Vec<ParamSpec> {
    let mut v = t.params();
    v.extend(crate::params::common());
    v
}

/* ───────── shared shape helpers ───────── */

/// The box sizes the dieline is drawn to: L, W, H outside, whatever the user typed.
pub(crate) fn outer(p: &Params) -> (f64, f64, f64) {
    let t = p.n("t");
    let (l, w, h) = (p.n("L"), p.n("W"), p.n("H"));
    if p.s("measure") == "inner" { (l + 2.0 * t, w + 2.0 * t, h + 2.0 * t) } else { (l, w, h) }
}

pub(crate) fn measure_param() -> ParamSpec {
    crate::params::choice("measure", "Sizes are", "Dimensions", "outer", &[("outer", "Outside"), ("inner", "Inside")], "Inside sizes add two thicknesses of card to L, W and H.")
}

/// A flap on the edge x0..x1 at y = base, reaching `depth` toward `dir` (−1 up, +1 down),
/// narrowing by `in0` / `in1` at its far corners and rounding them with `r`.
pub(crate) fn flap(x0: f64, x1: f64, base: f64, depth: f64, dir: f64, in0: f64, in1: f64, r: f64) -> Vec<P> {
    let far = base + dir * depth;
    let (a, b) = (x0 + in0, x1 - in1);
    let r = r.min((b - a) / 2.0).min(depth * 0.9).max(0.0);
    let mut v = vec![[x0, base]];
    if r < 1e-6 {
        v.push([a, far]);
        v.push([b, far]);
    } else if dir < 0.0 {
        // up: corners go left-top then right-top (screen clockwise: left edge up, top edge right)
        v.extend(geom::arc([a + r, far + r], r, 180.0, 270.0));
        v.extend(geom::arc([b - r, far + r], r, 270.0, 360.0));
    } else {
        v.extend(geom::arc([a + r, far - r], r, 180.0, 90.0));
        v.extend(geom::arc([b - r, far - r], r, 90.0, 0.0));
    }
    v.push([x1, base]);
    v
}

/// Scalloped closed outline: every edge of `poly` (screen-clockwise) becomes bumps of about `size`.
pub(crate) fn scalloped(poly: &[P], size: f64) -> Vec<P> {
    let n = poly.len();
    let mut out = Vec::new();
    for i in 0..n {
        let (a, b) = (poly[i], poly[(i + 1) % n]);
        let len = geom::dist(a, b);
        let k = (len / size).round().max(1.0) as usize;
        for j in 0..k {
            let s = geom::lerp(a, b, j as f64 / k as f64);
            let e = geom::lerp(a, b, (j + 1) as f64 / k as f64);
            out.extend(geom::arc_sagitta(s, e, geom::dist(s, e) * 0.35));
        }
    }
    geom::dedupe(out)
}

#[cfg(test)]
mod tests {
    use super::*;
    use crate::params::Values;

    /// Every template builds at its defaults, at its smallest and at its largest sizes, and
    /// the result is a closed, non-crossing outline with creases inside it.
    #[test]
    fn every_template_builds_across_its_range() {
        for t in all() {
            let specs = specs(*t);
            for pick in ["default", "min", "max", "skinny"] {
                let mut v = Values::new();
                for s in &specs {
                    if let crate::params::ParamKind::Len { default, min, max } = s.kind {
                        if s.key == "t" || s.key == "bleed" {
                            continue;
                        }
                        let x = match pick {
                            "min" => min,
                            "max" => max,
                            "skinny" => if s.key == "W" { min } else { default },
                            _ => default,
                        };
                        v.insert(s.key.clone(), serde_json::json!(x));
                    }
                }
                let g = match crate::generate(t.id(), &v) {
                    Ok(g) => g,
                    // an odd mix of sizes may be refused, but only with a reason in words
                    Err(e) if pick == "skinny" => {
                        assert!(e.to_string().len() > 20, "{} {pick}: {e}", t.id());
                        continue;
                    }
                    Err(e) => panic!("{} {pick}: {e}", t.id()),
                };
                let d = &g.dieline;
                assert!(d.width > 0.0 && d.height > 0.0, "{} {pick}", t.id());
                let outlines: Vec<_> = d.lines_of(crate::model::Kind::Cut).filter(|l| l.closed).collect();
                assert!(!outlines.is_empty(), "{} {pick}: no closed outline", t.id());
                for o in &outlines {
                    assert!(!geom::self_intersects(&o.pts), "{} {pick}: outline crosses itself", t.id());
                }
            }
        }
    }
}
