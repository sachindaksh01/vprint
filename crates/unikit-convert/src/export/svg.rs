//! SVG: MuPDF writes one SVG per page with every glyph as a real `<path>` (`text=path`),
//! vectors, clips, transparency and blend modes kept; MuPDF draws gradients and soft-masked
//! regions as pictures, which the notes say. The result is rendered back with resvg and
//! compared with the original.

use std::path::PathBuf;

use serde::{Deserialize, Serialize};

use super::{Ctx, Format, FormatResult, Spec, file, page_list};
use crate::{Error, Result};

#[derive(Debug, Clone, Serialize, Deserialize)]
#[serde(rename_all = "camelCase", default)]
pub struct SvgOpts {
    /// Pack the page files into one ZIP as well.
    pub package: bool,
    /// Size unit written on the root: "mm" (default), "pt" or "px" (1 px = 1 pt, as MuPDF writes).
    pub units: String,
}

/// Puts the page size in real units on the `<svg>` root, so CorelDRAW, Illustrator and Inkscape
/// import it at 100 %. The viewBox (PDF points) stays.
pub fn set_size(svg: &str, w_pt: f64, h_pt: f64, unit: &str) -> String {
    let Some(end) = svg
        .find("<svg")
        .and_then(|s| svg[s..].find('>').map(|e| s + e))
    else {
        return svg.to_string();
    };
    let (head, rest) = svg.split_at(end);
    let (w, h) = match unit {
        "pt" => (format!("{w_pt:.3}pt"), format!("{h_pt:.3}pt")),
        "px" => return svg.to_string(),
        _ => (
            format!("{:.3}mm", w_pt / 72.0 * 25.4),
            format!("{:.3}mm", h_pt / 72.0 * 25.4),
        ),
    };
    let mut out = String::with_capacity(svg.len() + 16);
    let mut h2 = head.to_string();
    for (k, v) in [(" width=\"", w), (" height=\"", h)] {
        if let Some(a) = h2.find(k) {
            let st = a + k.len();
            if let Some(e) = h2[st..].find('"') {
                h2.replace_range(st..st + e, &v);
            }
        }
    }
    out.push_str(&h2);
    out.push_str(rest);
    out
}

pub fn export(ctx: &Ctx, spec: &Spec) -> Result<FormatResult> {
    let mu = ctx.mutool.ok_or_else(|| Error::Msg("SVG needs MuPDF (mutool), which was not found. Install MuPDF or set its path in Curves settings.".into()))?;
    let mut res = FormatResult::default();
    let pages = page_list(&spec.pages, ctx.analysis.page_count);
    let src = ctx.processed.path.clone();
    let tmp = ctx.work.join("svg");
    std::fs::create_dir_all(&tmp)?;
    let list = pages
        .iter()
        .map(|p| p.to_string())
        .collect::<Vec<_>>()
        .join(",");
    mu.svg(&src, &tmp.join("page-%d.svg"), &list)?;
    let mut made: Vec<PathBuf> = Vec::new();
    for n in &pages {
        let from = tmp.join(format!("page-{n}.svg"));
        if !from.exists() {
            res.problems
                .push(format!("MuPDF wrote no SVG for page {n}"));
            continue;
        }
        let to = ctx.out(&format!("_p{n:02}.svg"));
        let mut text = std::fs::read_to_string(&from)?;
        if let Some(p) = ctx.analysis.pages.get(n - 1) {
            let (w, h) = if p.rotate.rem_euclid(180) == 90 {
                (p.height_pt, p.width_pt)
            } else {
                (p.width_pt, p.height_pt)
            };
            text = set_size(&text, w, h, &spec.svg.units);
        }
        std::fs::write(&to, &text)?;
        let images = text.matches("<image").count();
        let texts = text.matches("<text").count();
        if texts > 0 {
            res.problems.push(format!(
                "Page {n}: {texts} <text> element(s) remain (not converted to paths)"
            ));
        }
        if images > 0 {
            res.notes.push(format!("Page {n}: {images} picture(s) in the SVG (photos, gradients or effects MuPDF draws as pictures)"));
        }
        made.push(to.clone());
        res.files
            .push(file(Format::Svg, to, format!("SVG page {n}")));
    }
    if spec.svg.package && !made.is_empty() {
        let zip = ctx.out("_svg.zip");
        let entries: Vec<(String, &std::path::Path)> = made
            .iter()
            .map(|p| {
                (
                    p.file_name()
                        .map(|f| f.to_string_lossy().to_string())
                        .unwrap_or_default(),
                    p.as_path(),
                )
            })
            .collect();
        crate::zip::write(&zip, &entries)?;
        res.files
            .push(file(Format::Svg, zip, "All SVG pages (ZIP)"));
    }
    if spec.compare && spec.pages.trim().is_empty() && !made.is_empty() {
        let dir = ctx.out_dir.join("compare");
        match crate::compare::compare(
            ctx.gs,
            ctx.original,
            crate::compare::Other::Svg(&made),
            ctx.work,
            &dir,
            &format!("{}_svg", ctx.stem),
            spec.compare_dpi,
            spec.compare_pages,
            ctx.cancel,
        ) {
            Ok(c) => res.comparisons.push(c),
            Err(e) => res.problems.push(format!("Comparison failed: {e}")),
        }
    }
    Ok(res)
}

impl Default for SvgOpts {
    fn default() -> Self {
        SvgOpts {
            package: false,
            units: "mm".into(),
        }
    }
}

#[cfg(test)]
mod tests {
    #[test]
    fn root_size_in_mm() {
        let s = super::set_size(
            "<svg x=\"1\" width=\"595\" height=\"842\" viewBox=\"0 0 595 842\">\n<g/>",
            595.0,
            842.0,
            "mm",
        );
        assert!(s.contains("width=\"209.903mm\""), "{s}");
        assert!(s.contains("viewBox=\"0 0 595 842\""));
    }
}
