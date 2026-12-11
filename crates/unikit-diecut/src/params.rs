//! Template parameters: what a template asks for, its default, its limits, and validation.
//! Lengths are always millimetres here; the UI converts inches for display.

use std::collections::BTreeMap;

use serde::Serialize;

pub const IN: f64 = 25.4;

#[derive(Debug, Clone, Serialize)]
#[serde(tag = "type", rename_all = "camelCase")]
pub enum ParamKind {
    /// a length in mm
    #[serde(rename_all = "camelCase")]
    Len { default: f64, min: f64, max: f64 },
    #[serde(rename_all = "camelCase")]
    Count { default: f64, min: f64, max: f64 },
    #[serde(rename_all = "camelCase")]
    Choice { default: String, options: Vec<(String, String)> },
    #[serde(rename_all = "camelCase")]
    Flag { default: bool },
}

#[derive(Debug, Clone, Serialize)]
#[serde(rename_all = "camelCase")]
pub struct ParamSpec {
    pub key: String,
    pub label: String,
    /// "Dimensions" | "Flaps" | "Features" | "Material" — the editor groups by this
    pub group: String,
    pub help: String,
    #[serde(flatten)]
    pub kind: ParamKind,
}

pub fn len(key: &str, label: &str, group: &str, default_in: f64, min_in: f64, max_in: f64, help: &str) -> ParamSpec {
    ParamSpec { key: key.into(), label: label.into(), group: group.into(), help: help.into(), kind: ParamKind::Len { default: default_in * IN, min: min_in * IN, max: max_in * IN } }
}
pub fn len_mm(key: &str, label: &str, group: &str, default: f64, min: f64, max: f64, help: &str) -> ParamSpec {
    ParamSpec { key: key.into(), label: label.into(), group: group.into(), help: help.into(), kind: ParamKind::Len { default, min, max } }
}
pub fn count(key: &str, label: &str, group: &str, default: f64, min: f64, max: f64, help: &str) -> ParamSpec {
    ParamSpec { key: key.into(), label: label.into(), group: group.into(), help: help.into(), kind: ParamKind::Count { default, min, max } }
}
pub fn choice(key: &str, label: &str, group: &str, default: &str, options: &[(&str, &str)], help: &str) -> ParamSpec {
    ParamSpec {
        key: key.into(),
        label: label.into(),
        group: group.into(),
        help: help.into(),
        kind: ParamKind::Choice { default: default.into(), options: options.iter().map(|(a, b)| (a.to_string(), b.to_string())).collect() },
    }
}
pub fn flag(key: &str, label: &str, group: &str, default: bool, help: &str) -> ParamSpec {
    ParamSpec { key: key.into(), label: label.into(), group: group.into(), help: help.into(), kind: ParamKind::Flag { default } }
}

/// Material and bleed — every template has these.
pub fn common() -> Vec<ParamSpec> {
    vec![
        len_mm("t", "Material thickness", "Material", 0.457, 0.1, 8.0, "Card or board caliper. 0.457 mm = 18 pt card; E-flute ≈ 1.6 mm."),
        len_mm("bleed", "Bleed", "Material", 3.175, 0.0, 10.0, "Print area past the cut line. 0 = no bleed outline."),
    ]
}

/// Values as the user sent them: numbers (mm or counts), strings (choices) or booleans.
pub type Values = BTreeMap<String, serde_json::Value>;

#[derive(Debug, Clone)]
pub struct Params {
    v: BTreeMap<String, serde_json::Value>,
}

impl Params {
    /// Defaults first, then the user's values, each checked against its spec.
    /// Returns the params and the problems found (a value out of range is clamped and reported).
    pub fn resolve(specs: &[ParamSpec], given: &Values) -> (Params, Vec<String>) {
        let mut v = BTreeMap::new();
        let mut problems = Vec::new();
        for s in specs {
            let g = given.get(&s.key);
            let val = match &s.kind {
                ParamKind::Len { default, min, max } | ParamKind::Count { default, min, max } => {
                    let mut x = g.and_then(|x| x.as_f64()).unwrap_or(*default);
                    if !x.is_finite() {
                        problems.push(format!("{}: not a number — using the default.", s.label));
                        x = *default;
                    }
                    let is_len = matches!(s.kind, ParamKind::Len { .. });
                    let show = |mm: f64| if is_len { format!("{mm:.2} mm") } else { format!("{mm}") };
                    if x < *min - 1e-9 {
                        problems.push(format!("{} is below the smallest that works ({}) — set to {}.", s.label, show(*min), show(*min)));
                        x = *min;
                    } else if x > *max + 1e-9 {
                        problems.push(format!("{} is above the largest allowed ({}) — set to {}.", s.label, show(*max), show(*max)));
                        x = *max;
                    }
                    if matches!(s.kind, ParamKind::Count { .. }) {
                        x = x.round();
                    }
                    serde_json::json!(x)
                }
                ParamKind::Choice { default, options } => {
                    let x = g.and_then(|x| x.as_str()).unwrap_or(default);
                    if options.iter().any(|(k, _)| k == x) {
                        serde_json::json!(x)
                    } else {
                        problems.push(format!("{}: unknown choice “{x}” — using the default.", s.label));
                        serde_json::json!(default)
                    }
                }
                ParamKind::Flag { default } => serde_json::json!(g.and_then(|x| x.as_bool()).unwrap_or(*default)),
            };
            v.insert(s.key.clone(), val);
        }
        (Params { v }, problems)
    }

    pub fn n(&self, k: &str) -> f64 {
        self.v.get(k).and_then(|x| x.as_f64()).unwrap_or(0.0)
    }
    pub fn s(&self, k: &str) -> &str {
        self.v.get(k).and_then(|x| x.as_str()).unwrap_or("")
    }
    pub fn b(&self, k: &str) -> bool {
        self.v.get(k).and_then(|x| x.as_bool()).unwrap_or(false)
    }
    pub fn values(&self) -> &BTreeMap<String, serde_json::Value> {
        &self.v
    }
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn out_of_range_is_clamped_and_reported() {
        let specs = vec![len("L", "Length", "Dimensions", 3.0, 1.0, 10.0, ""), choice("c", "Shape", "Features", "a", &[("a", "A"), ("b", "B")], "")];
        let mut g = Values::new();
        g.insert("L".into(), serde_json::json!(1000.0));
        g.insert("c".into(), serde_json::json!("zzz"));
        let (p, probs) = Params::resolve(&specs, &g);
        assert!((p.n("L") - 254.0).abs() < 1e-9);
        assert_eq!(p.s("c"), "a");
        assert_eq!(probs.len(), 2);
        let (p, probs) = Params::resolve(&specs, &Values::new());
        assert!((p.n("L") - 76.2).abs() < 1e-9 && probs.is_empty());
    }
}
