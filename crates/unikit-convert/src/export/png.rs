//! PNG: Ghostscript renders the processed pages at the chosen resolution, on white or
//! transparent background, all pages or a selection. Size = page size × dpi (no scaling).

use serde::{Deserialize, Serialize};

use super::{Ctx, Format, FormatResult, Spec, file, page_list};
use crate::Result;
use crate::gs::{os, out_arg};

#[derive(Debug, Clone, Serialize, Deserialize)]
#[serde(rename_all = "camelCase", default)]
pub struct PngOpts {
    pub dpi: f64,
    pub transparent: bool,
}

impl Default for PngOpts {
    fn default() -> Self {
        PngOpts {
            dpi: 300.0,
            transparent: false,
        }
    }
}

pub fn export(ctx: &Ctx, spec: &Spec) -> Result<FormatResult> {
    let o = &spec.png;
    let mut res = FormatResult::default();
    let dpi = o.dpi.clamp(36.0, 2400.0);
    for n in page_list(&spec.pages, ctx.analysis.page_count) {
        if let Some(p) = ctx.analysis.pages.get(n - 1) {
            let px = p.width_pt / 72.0 * dpi * p.height_pt / 72.0 * dpi;
            if px > 400e6 {
                res.problems.push(format!("Page {n}: {:.0} megapixels at {dpi} dpi is too large; choose a lower resolution", px / 1e6));
                continue;
            }
        }
        let out = ctx.out(&format!("_p{n:02}.png"));
        let args = vec![
            os(if o.transparent {
                "-sDEVICE=pngalpha"
            } else {
                "-sDEVICE=png16m"
            }),
            os(format!("-r{dpi}")),
            os("-dTextAlphaBits=4"),
            os("-dGraphicsAlphaBits=4"),
            os(format!("-dFirstPage={n}")),
            os(format!("-dLastPage={n}")),
            os("-dQUIET"),
            out_arg(&out),
            ctx.processed.path.as_os_str().to_owned(),
        ];
        ctx.gs.run(&args, &[ctx.work], ctx.cancel, &mut |_| {})?;
        res.files.push(file(
            Format::Png,
            out,
            format!(
                "PNG page {n}, {dpi:.0} dpi{}",
                if o.transparent { ", transparent" } else { "" }
            ),
        ));
    }
    if spec.compare && spec.pages.trim().is_empty() && !res.files.is_empty() {
        let list: Vec<std::path::PathBuf> = res.files.iter().map(|f| f.path.clone()).collect();
        let dir = ctx.out_dir.join("compare");
        // compare at the PNG's own resolution only when small enough; else at compare dpi via resize
        match crate::compare::compare(
            ctx.gs,
            ctx.original,
            crate::compare::Other::Png(&list),
            ctx.work,
            &dir,
            &format!("{}_png", ctx.stem),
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
