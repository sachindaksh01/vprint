//! Export engine: one processed document, many outputs. Each format adapts the pipeline to
//! what it can carry (EPS flattens transparency first and always gets curves, PDF/X
//! converts colour and is checked afterwards) and each output is compared with the original.

pub mod cdr;
pub mod eps;
pub mod pdf;
pub mod png;

use std::path::{Path, PathBuf};
use std::sync::atomic::AtomicBool;

use serde::{Deserialize, Serialize};

use crate::analysis::Report;
use crate::compare::Comparison;
use crate::gs::Ghostscript;
use crate::process::Processed;
use crate::{Error, Result};

#[derive(Debug, Clone, Copy, Serialize, Deserialize, PartialEq, Eq, PartialOrd, Ord)]
#[serde(rename_all = "lowercase")]
pub enum Format {
    Cdr,
    Pdf,
    Eps,
    Png,
}

#[derive(Debug, Clone, Serialize, Deserialize)]
#[serde(rename_all = "camelCase", default)]
pub struct Spec {
    pub formats: Vec<Format>,
    pub pdf: pdf::PdfOpts,
    pub eps: eps::EpsOpts,
    pub png: png::PngOpts,
    pub cdr: cdr::CdrOpts,
    /// "" = every page, else "1,3-5".
    pub pages: String,
    pub compare: bool,
    pub compare_dpi: f64,
    pub compare_pages: usize,
    pub zip: bool,
}

impl Default for Spec {
    fn default() -> Self {
        Spec {
            formats: vec![Format::Pdf],
            pdf: Default::default(),
            eps: Default::default(),
            png: Default::default(),
            cdr: Default::default(),
            pages: String::new(),
            compare: true,
            compare_dpi: 100.0,
            compare_pages: 5,
            zip: false,
        }
    }
}

#[derive(Debug, Clone, Serialize)]
#[serde(rename_all = "camelCase")]
pub struct OutFile {
    pub format: Format,
    pub path: PathBuf,
    pub label: String,
    pub bytes: u64,
}

#[derive(Debug, Clone, Serialize, Default)]
#[serde(rename_all = "camelCase")]
pub struct FormatResult {
    pub files: Vec<OutFile>,
    pub notes: Vec<String>,
    pub problems: Vec<String>,
    pub comparisons: Vec<Comparison>,
    /// Checks run on the output (PDF/X structure, CorelDRAW reopen, …).
    pub checks: Vec<Check>,
}

#[derive(Debug, Clone, Serialize)]
#[serde(rename_all = "camelCase")]
pub struct Check {
    pub name: String,
    pub pass: bool,
    pub detail: String,
}

pub struct Ctx<'a> {
    /// Only EPS, PDF/X and print-ready PDF use Ghostscript, when it is installed.
    pub gs: Option<&'a Ghostscript>,
    pub original: &'a Path,
    pub analysis: &'a Report,
    pub processed: &'a Processed,
    pub work: &'a Path,
    pub out_dir: &'a Path,
    pub stem: &'a str,
    pub cancel: &'a AtomicBool,
}

impl Ctx<'_> {
    pub fn gs(&self) -> Result<&Ghostscript> {
        self.gs.ok_or_else(|| Error::NoGhostscript("this output (EPS, PDF/X or print-ready PDF) is written by Ghostscript".into()))
    }
    pub fn out(&self, suffix: &str) -> PathBuf {
        self.out_dir.join(format!("{}{suffix}", self.stem))
    }
    /// A curves-only copy (outlined text), made on first use.
    pub fn outlined(&self) -> Result<PathBuf> {
        if let Some(p) = &self.processed.outlined {
            return Ok(p.clone());
        }
        let p = self.work.join("outlined.pdf");
        if !p.exists() {
            let missing = crate::process::missing_visible_fonts(self.analysis);
            if !missing.is_empty() {
                return Err(Error::Denied(format!(
                    "Fonts not embedded ({}): curves would use substitutes. Choose a processing mode with \"Allow substitute fonts\" ticked to go on.",
                    missing.join("; ")
                )));
            }
            crate::outline::outline(&self.processed.input_copy, &p, false, self.cancel, &mut |_, _| {})?;
        }
        Ok(p)
    }
}

pub fn file(format: Format, path: PathBuf, label: impl Into<String>) -> OutFile {
    let bytes = std::fs::metadata(&path).map(|m| m.len()).unwrap_or(0);
    OutFile {
        format,
        path,
        label: label.into(),
        bytes,
    }
}

/// Turns "1,3-5" into a sorted page list within 1..=count ("" = all).
pub fn page_list(s: &str, count: usize) -> Vec<usize> {
    let mut v = Vec::new();
    if s.trim().is_empty() {
        return (1..=count).collect();
    }
    for part in s.split(',') {
        let p = part.trim();
        if let Some((a, b)) = p.split_once('-') {
            let a = a.trim().parse::<usize>().unwrap_or(1).max(1);
            let b = b.trim().parse::<usize>().unwrap_or(count).min(count);
            v.extend(a..=b);
        } else if let Ok(n) = p.parse::<usize>() {
            if (1..=count).contains(&n) {
                v.push(n);
            }
        }
    }
    v.sort();
    v.dedup();
    v
}

pub fn run(
    ctx: &Ctx,
    spec: &Spec,
    progress: &mut dyn FnMut(&str, f64),
) -> Vec<(Format, std::result::Result<FormatResult, String>)> {
    let mut out = Vec::new();
    let mut formats = spec.formats.clone();
    formats.sort();
    formats.dedup();
    let n = formats.len().max(1) as f64;
    for (i, f) in formats.iter().enumerate() {
        let label = match f {
            Format::Cdr => "Saving CDR through CorelDRAW",
            Format::Pdf => "Writing PDF",
            Format::Eps => "Writing EPS",
            Format::Png => "Writing PNG",
        };
        progress(label, i as f64 / n);
        let r = match f {
            Format::Cdr => cdr::export(ctx, spec),
            Format::Pdf => pdf::export(ctx, spec),
            Format::Eps => eps::export(ctx, spec),
            Format::Png => png::export(ctx, spec),
        };
        out.push((*f, r.map_err(|e| e.to_string())));
    }
    progress("Exports done", 1.0);
    out
}

#[cfg(test)]
mod tests {
    #[test]
    fn page_lists() {
        assert_eq!(super::page_list("", 3), vec![1, 2, 3]);
        assert_eq!(super::page_list("3, 1-2, 9", 4), vec![1, 2, 3]);
    }
}
