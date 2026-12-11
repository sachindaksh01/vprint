//! EPS: one file per page. EPS (PostScript) has no transparency, so transparent objects are
//! flattened first — selectively — and Ghostscript's eps2write writes the rest as vectors.

use serde::{Deserialize, Serialize};

use super::{Ctx, Format, FormatResult, Spec, file, page_list};
use crate::Result;
use crate::flatten::{self, What};
use crate::gs::{os, out_arg};

#[derive(Debug, Clone, Serialize, Deserialize)]
#[serde(rename_all = "camelCase", default)]
pub struct EpsOpts {
    pub text_to_curves: bool,
    pub cmyk: bool,
    /// "page" (whole page, keeps position) | "artwork" (tight box around the marks)
    pub bounding_box: String,
    pub flatten_dpi: f64,
}

impl Default for EpsOpts {
    fn default() -> Self {
        EpsOpts {
            text_to_curves: true,
            cmyk: false,
            bounding_box: "page".into(),
            flatten_dpi: 300.0,
        }
    }
}

fn set_bbox(path: &std::path::Path, w: f64, h: f64) -> std::io::Result<()> {
    let b = std::fs::read(path)?;
    let head_end = b
        .windows(13)
        .position(|x| x == b"%%EndComments")
        .unwrap_or(b.len().min(4000));
    let head = String::from_utf8_lossy(&b[..head_end]).to_string();
    let mut out = String::new();
    for l in head.split_inclusive('\n') {
        if l.starts_with("%%BoundingBox:") {
            out.push_str(&format!(
                "%%BoundingBox: 0 0 {} {}\n",
                w.ceil() as i64,
                h.ceil() as i64
            ));
        } else if l.starts_with("%%HiResBoundingBox:") {
            out.push_str(&format!("%%HiResBoundingBox: 0 0 {w:.2} {h:.2}\n"));
        } else {
            out.push_str(l);
        }
    }
    let mut nb = out.into_bytes();
    nb.extend_from_slice(&b[head_end..]);
    std::fs::write(path, nb)
}

pub fn export(ctx: &Ctx, spec: &Spec) -> Result<FormatResult> {
    let o = &spec.eps;
    let mut res = FormatResult::default();
    let base = if o.text_to_curves {
        ctx.outlined()?
    } else {
        ctx.processed.path.clone()
    };
    let flat = ctx.work.join("eps-flat.pdf");
    let rep = flatten::flatten(
        ctx.gs,
        &base,
        &flat,
        ctx.work,
        What::all(),
        o.flatten_dpi,
        crate::flatten::RasterColor::Auto,
        ctx.cancel,
        &mut |_, _| {},
    )?;
    if !rep.objects.is_empty() {
        res.notes.push(format!("EPS cannot hold transparency: {} object(s) flattened to pictures of their own area at {} dpi (listed in the report)", rep.objects.len(), o.flatten_dpi));
    }
    let pages = page_list(&spec.pages, ctx.analysis.page_count);
    for n in pages {
        let out = ctx.out(&format!("_p{n:02}.eps"));
        let mut args = vec![
            os("-sDEVICE=eps2write"),
            os(format!("-dFirstPage={n}")),
            os(format!("-dLastPage={n}")),
            os("-dQUIET"),
        ];
        if o.text_to_curves {
            args.push(os("-dNoOutputFonts"));
        }
        if o.cmyk {
            args.push(os("-sColorConversionStrategy=CMYK"));
            args.push(os("-sProcessColorModel=DeviceCMYK"));
        } else {
            args.push(os("-sColorConversionStrategy=LeaveColorUnchanged"));
        }
        args.push(out_arg(&out));
        args.push(flat.as_os_str().to_owned());
        ctx.gs.run(&args, &[ctx.work], ctx.cancel, &mut |_| {})?;
        if o.bounding_box == "page" {
            if let Some(p) = ctx.analysis.pages.get(n - 1) {
                set_bbox(&out, p.width_pt, p.height_pt)?;
            }
        }
        res.files
            .push(file(Format::Eps, out, format!("EPS page {n}")));
    }
    if spec.compare && !res.files.is_empty() {
        let list: Vec<std::path::PathBuf> = res.files.iter().map(|f| f.path.clone()).collect();
        let dir = ctx.out_dir.join("compare");
        if spec.pages.trim().is_empty() {
            match crate::compare::compare(
                ctx.gs,
                ctx.original,
                crate::compare::Other::Eps(&list),
                ctx.work,
                &dir,
                &format!("{}_eps", ctx.stem),
                spec.compare_dpi,
                spec.compare_pages,
                ctx.cancel,
            ) {
                Ok(c) => res.comparisons.push(c),
                Err(e) => res.problems.push(format!("Comparison failed: {e}")),
            }
        }
    }
    Ok(res)
}
