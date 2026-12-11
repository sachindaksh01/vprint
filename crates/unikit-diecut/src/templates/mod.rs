//! The template registry. Each template lives in its own module and only describes its panels;
//! lines, outline, bleed and the 3D fold tree are worked out by `model::Draft`.

use crate::geom::{self, P};
use crate::model::Draft;
use crate::params::{ParamSpec, Params};

mod boxes;
mod calendar;
mod cards;
mod carton;
mod charbox;
mod flat;
mod heads;
pub(crate) mod kit;
mod party;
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

/// A template written as two plain functions, for the many small templates.
pub struct Fx {
    pub id: &'static str,
    pub name: &'static str,
    pub summary: &'static str,
    pub params: fn() -> Vec<ParamSpec>,
    pub build: fn(&Params, &mut Draft) -> Result<(), String>,
}

impl Template for Fx {
    fn id(&self) -> &'static str {
        self.id
    }
    fn name(&self) -> &'static str {
        self.name
    }
    fn summary(&self) -> &'static str {
        self.summary
    }
    fn params(&self) -> Vec<ParamSpec> {
        (self.params)()
    }
    fn build(&self, p: &Params, d: &mut Draft) -> Result<(), String> {
        (self.build)(p, d)
    }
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
    &charbox::BUNNY,
    &charbox::MOUSE,
    &charbox::BEAR,
    &charbox::PANDA,
    &charbox::LION,
    &charbox::OWL,
    &charbox::UNICORN,
    &charbox::PIG,
    &charbox::CAT,
    &charbox::FOX,
    &charbox::SHEEP,
    &charbox::BAT,
    &charbox::REINDEER,
    &charbox::DOG,
    &charbox::CHICK,
    &charbox::FROG,
    &charbox::PENGUIN,
    &charbox::PENGUIN_WHOLE,
    &charbox::PENGUIN_HAT,
    &charbox::POLAR_BEAR,
    &charbox::POLAR_BEAR_HAT,
    &charbox::POLAR_BEAR_PEEK,
    &charbox::SANTA,
    &charbox::SANTA_FACE,
    &charbox::SANTA_SUIT,
    &charbox::SNOWMAN,
    &charbox::SNOWMAN_TIPPED,
    &charbox::SNOWMAN_WHOLE,
    &charbox::ELF,
    &charbox::ELF_WHOLE,
    &charbox::ELF_EARS,
    &charbox::CAL_CAT,
    &charbox::CAL_DOG,
    &charbox::CAL_BUNNY,
    &charbox::CAL_BEAR,
    &charbox::CAL_PANDA,
    &charbox::CAL_FOX,
    &charbox::CAL_PIG,
    &charbox::CAL_MOUSE,
    &charbox::CAL_LION,
    &charbox::CAL_SHEEP,
    &charbox::CAL_FROG,
    &charbox::CAL_OWL,
    &charbox::CAL_CHICK,
    &charbox::CAL_UNICORN,
    &charbox::CAL_TWELVE,
    &charbox::CAL_TABS,
    &boxes::TUCK_TOP_AUTO_BOTTOM,
    &boxes::AUTO_BOTTOM,
    &boxes::SNAP_LOCK_BOTTOM,
    &boxes::GABLE_BOX,
    &boxes::GABLE_CARTON,
    &boxes::DRAWER_BOX,
    &boxes::HEART_BOX,
    &boxes::HEX_BOX,
    &boxes::HEX_TRAY_LID,
    &boxes::SHOULDER_BOX,
    &boxes::EXPLODING_BOX,
    &boxes::ROLL_END_MAILER,
    &boxes::FLIP_TOP_MAILER,
    &boxes::TRIANGLE_BOX,
    &boxes::HANDBAG_BOX,
    &boxes::FAVOR_POUCH,
    &boxes::GINGERBREAD_HOUSE,
    &boxes::GINGERBREAD_ROOF_HOUSE,
    &calendar::ADVENT,
    &calendar::BLANK_ADVENT,
    &calendar::DODECAHEDRON,
    &flat::ENVELOPE,
    &flat::PRESENTATION_FOLDER,
    &flat::WINDOW_CARD,
    &flat::EARRING_CARD,
    &flat::NECKLACE_CARD,
    &flat::HAIR_BOW_CARD,
    &flat::FLOSS_BOBBIN,
    &flat::JAR_LABEL,
    &flat::BOTTLE_NECK_TAG,
    &flat::NAPKIN_RING,
    &flat::CUP_SLEEVE,
    &flat::CUPCAKE_WRAPPER,
    &flat::CANDY_BAR_WRAPPER,
    &party::PARTY_HAT,
    &party::BUNTING,
    &party::CAKE_TOPPER,
    &party::PAPER_FLOWER,
    &party::PAPER_ROSETTE,
    &party::FOLDED_STAR,
    &party::SLOT_TREE,
    &party::PAPER_LANTERN,
    &party::SNOWFLAKE,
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

    /// No panel may lie on top of another in the flat: a corner of one strictly inside another
    /// (away from its edges) means two pieces of card in the same place.
    fn assert_no_overlap(d: &crate::model::Dieline, what: &str) {
        let ps = &d.panels;
        let boxes: Vec<[f64; 4]> = ps.iter().map(|p| geom::bbox(p.poly.iter().copied()).unwrap_or([0.0; 4])).collect();
        for i in 0..ps.len() {
            for j in 0..ps.len() {
                if i == j {
                    continue;
                }
                let (a, b) = (boxes[i], boxes[j]);
                if a[2] < b[0] || b[2] < a[0] || a[3] < b[1] || b[3] < a[1] {
                    continue;
                }
                let poly = &ps[j].poly;
                let n = poly.len();
                for &q in ps[i].poly.iter().chain(std::iter::once(&geom::centroid(&ps[i].poly))) {
                    let near_edge = (0..n).any(|k| geom::seg_dist(q, poly[k], poly[(k + 1) % n]).0 < 0.05);
                    assert!(near_edge || !geom::point_in_poly(q, poly), "{what}: {} overlaps {}", ps[i].name, ps[j].name);
                }
            }
        }
    }

    /// Every library entry the app marks as built opens with its own sizes and options, with no complaint.
    #[test]
    fn every_built_catalog_entry_generates_cleanly() {
        let cat: Vec<serde_json::Value> = serde_json::from_str(crate::catalog_json()).unwrap();
        for e in cat.iter().filter(|e| e["status"] == "built") {
            let model = e["model"].as_str().unwrap();
            let t = find(model).unwrap_or_else(|| panic!("{model} is marked built but has no template"));
            let specs = specs(t);
            let mut v = Values::new();
            for (k, x) in e["defaultsIn"].as_object().unwrap() {
                if specs.iter().any(|s| &s.key == k) && x.as_f64().unwrap_or(0.0) > 0.0 {
                    v.insert(k.clone(), serde_json::json!(x.as_f64().unwrap() * crate::params::IN));
                }
            }
            for (k, x) in e["options"].as_object().unwrap() {
                let s = specs.iter().find(|s| &s.key == k).unwrap_or_else(|| panic!("{}: option {k} is not a parameter", e["id"]));
                let val = match s.kind {
                    crate::params::ParamKind::Flag { .. } => serde_json::json!(x == "on" || x == "true"),
                    _ => x.clone(),
                };
                v.insert(k.clone(), val);
            }
            let g = crate::generate(model, &v).unwrap_or_else(|err| panic!("{}: {err}", e["id"]));
            assert!(g.problems.is_empty(), "{}: {:?}", e["id"], g.problems);
            assert_no_overlap(&g.dieline, e["id"].as_str().unwrap());
        }
    }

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
                assert_no_overlap(d, &format!("{} {pick}", t.id()));
            }
        }
    }
}
