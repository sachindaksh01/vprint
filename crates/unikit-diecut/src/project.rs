//! The project file (`*.vdie`): JSON with a format tag and a version, so old files keep opening.
//! Only the template id and its parameter values are stored — the geometry is rebuilt from them,
//! so a reopened project is exactly what was saved.

use std::path::Path;

use serde::{Deserialize, Serialize};

use crate::{Error, Values};

pub const FORMAT: &str = "vprint-diecut";
pub const VERSION: u32 = 1;

#[derive(Debug, Clone, Serialize, Deserialize)]
#[serde(rename_all = "camelCase")]
pub struct Project {
    pub format: String,
    pub version: u32,
    pub name: String,
    pub template: String,
    /// parameter values in millimetres (lengths), counts, choices and flags
    pub values: Values,
    /// display unit the user worked in: "in" | "mm"
    #[serde(default = "default_unit")]
    pub unit: String,
}

fn default_unit() -> String {
    "in".into()
}

pub fn save(path: &Path, p: &Project) -> Result<(), Error> {
    let mut p = p.clone();
    p.format = FORMAT.into();
    p.version = VERSION;
    let s = serde_json::to_string_pretty(&p).map_err(|e| Error::Export(e.to_string()))?;
    std::fs::write(path, s)?;
    Ok(())
}

pub fn load(path: &Path) -> Result<Project, Error> {
    let s = std::fs::read_to_string(path)?;
    let p: Project = serde_json::from_str(&s).map_err(|e| Error::Geometry(format!("Not a Vprint die-cut project: {e}")))?;
    if p.format != FORMAT {
        return Err(Error::Geometry("Not a Vprint die-cut project.".into()));
    }
    if p.version > VERSION {
        return Err(Error::Geometry(format!("This project was saved by a newer Vprint (format {}).", p.version)));
    }
    crate::templates::find(&p.template).ok_or_else(|| Error::Unknown(p.template.clone()))?;
    Ok(p)
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn round_trip_rebuilds_the_same_geometry() {
        let mut v = Values::new();
        v.insert("L".into(), serde_json::json!(80.0));
        v.insert("windowCut".into(), serde_json::json!(true));
        let path = std::env::temp_dir().join(format!("vprint_project_{}.vdie", std::process::id()));
        save(&path, &Project { format: String::new(), version: 0, name: "Test".into(), template: "tuck-end".into(), values: v.clone(), unit: "mm".into() }).unwrap();
        let p = load(&path).unwrap();
        assert_eq!(p.version, VERSION);
        let a = crate::generate("tuck-end", &v).unwrap().dieline;
        let b = crate::generate(&p.template, &p.values).unwrap().dieline;
        assert_eq!(a.lines.len(), b.lines.len());
        assert!((a.width - b.width).abs() < 1e-9);
        let _ = std::fs::remove_file(path);
    }
}
