//! Vprint Die Cut Studio engine.
//!
//! * `geom` — primitives (lines, arcs, Béziers, rounded rects, transforms, offset, intersection)
//! * `model` — panels + fold tree → cut / crease / glue / bleed lines (`Draft::finish`)
//! * `params` — parameter specs, defaults, limits, validation
//! * `templates` — one module per template family; each template only lays out its panels
//! * `export` — SVG, PDF (layers + CutContour spot colour) and DXF, all 1:1 in millimetres
//! * `sheet` — gang sheet packing
//! * `project` — the versioned project file

#![cfg_attr(test, allow(clippy::unwrap_used, clippy::expect_used))]
#![allow(clippy::too_many_arguments, clippy::type_complexity)]

pub mod export;
pub mod geom;
pub mod model;
pub mod params;
pub mod project;
pub mod sheet;
pub mod templates;

use serde::Serialize;

pub use model::{Dieline, Kind};
pub use params::Values;

#[derive(Debug, thiserror::Error)]
pub enum Error {
    #[error("Unknown template “{0}”.")]
    Unknown(String),
    #[error("{0}")]
    Geometry(String),
    #[error("{0}")]
    Export(String),
    #[error(transparent)]
    Io(#[from] std::io::Error),
}

/// The library: every template the reference has, with Vprint's build status.
pub fn catalog_json() -> &'static str {
    include_str!("../catalog.json")
}

#[derive(Debug, Serialize)]
#[serde(rename_all = "camelCase")]
pub struct TemplateInfo {
    pub id: &'static str,
    pub name: &'static str,
    pub summary: &'static str,
    pub params: Vec<params::ParamSpec>,
}

pub fn template_info(id: &str) -> Result<TemplateInfo, Error> {
    let t = templates::find(id).ok_or_else(|| Error::Unknown(id.into()))?;
    Ok(TemplateInfo { id: t.id(), name: t.name(), summary: t.summary(), params: templates::specs(t) })
}

pub fn built_ids() -> Vec<&'static str> {
    templates::all().iter().map(|t| t.id()).collect()
}

#[derive(Debug, Serialize)]
#[serde(rename_all = "camelCase")]
pub struct Generated {
    pub dieline: Dieline,
    /// values actually used (defaults filled in, out-of-range values clamped)
    pub values: Values,
    /// what was wrong with the input, in words
    pub problems: Vec<String>,
}

/// Builds a template at the given values (millimetres).
pub fn generate(id: &str, given: &Values) -> Result<Generated, Error> {
    let t = templates::find(id).ok_or_else(|| Error::Unknown(id.into()))?;
    let specs = templates::specs(t);
    let (p, mut problems) = params::Params::resolve(&specs, given);
    let mut d = model::Draft::new();
    t.build(&p, &mut d).map_err(Error::Geometry)?;
    let dieline = d.finish(p.n("bleed"));
    problems.extend(dieline.warnings.iter().cloned());
    Ok(Generated { dieline, values: p.values().clone(), problems })
}
