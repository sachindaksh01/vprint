//! The four processing modes. Each reads a copy of the customer's file and writes
//! `processed.pdf` in the work folder, with a log of every change.
//!
//! * **Preserve** — the copy as it is; only the analysis warnings.
//! * **Outline** — every glyph becomes a vector path (Ghostscript `-dNoOutputFonts`); all else kept.
//! * **Corel** — Outline, then flatten only what CorelDRAW imports badly: blend modes, soft
//!   masks, mesh shadings, tiling patterns (and constant transparency when asked).
//! * **Visual** — Outline, then flatten every transparent or complex object at high resolution;
//!   a whole-page picture only when the user asks for it explicitly.

use std::ffi::OsString;
use std::path::{Path, PathBuf};
use std::sync::atomic::{AtomicBool, Ordering};

use serde::{Deserialize, Serialize};

use crate::analysis::Report;
use crate::flatten::{self, FlattenReport, RasterColor, What};
use crate::gs::{Ghostscript, RunLog, os, out_arg};
use crate::{Error, Result};

#[derive(Debug, Clone, Copy, Serialize, Deserialize, PartialEq, Default)]
#[serde(rename_all = "lowercase")]
pub enum Mode {
    #[default]
    Preserve,
    Outline,
    Corel,
    Visual,
}

#[derive(Debug, Clone, Serialize, Deserialize)]
#[serde(rename_all = "camelCase", default)]
pub struct Options {
    pub mode: Mode,
    /// Let Ghostscript substitute fonts that are not embedded (always reported). Off by default.
    pub allow_substitution: bool,
    /// Resolution of flattened regions.
    pub dpi: f64,
    pub raster_color: RasterColor,
    /// Corel mode: also flatten plain (constant) transparency.
    pub corel_flatten_alpha: bool,
    /// Visual mode: every page as one picture. Only on the user's explicit choice.
    pub full_page_raster: bool,
}

impl Default for Options {
    fn default() -> Self {
        Options {
            mode: Mode::Outline,
            allow_substitution: false,
            dpi: 300.0,
            raster_color: RasterColor::Auto,
            corel_flatten_alpha: false,
            full_page_raster: false,
        }
    }
}

#[derive(Debug, Clone, Serialize, Default)]
#[serde(rename_all = "camelCase")]
pub struct ProcessLog {
    pub mode: Mode,
    pub steps: Vec<String>,
    pub substituted_fonts: Vec<String>,
    pub gs_warnings: Vec<String>,
    /// Glyphs still drawn as text after outlining (should be 0), with their fonts.
    pub text_left: usize,
    pub fonts_left: Vec<String>,
    pub invisible_glyphs_dropped: usize,
    pub flatten: FlattenReport,
    pub full_page_raster: bool,
}

#[derive(Debug, Clone, Serialize)]
#[serde(rename_all = "camelCase")]
pub struct Processed {
    pub input_copy: PathBuf,
    pub outlined: Option<PathBuf>,
    pub path: PathBuf,
    pub log: ProcessLog,
}

/// Ghostscript `pdfwrite` arguments that keep everything as it is: colours, overprint, pictures
/// (JPEG passed through, the rest lossless), page boxes and orientation.
pub fn pdfwrite_keep() -> Vec<OsString> {
    [
        "-sDEVICE=pdfwrite",
        "-dCompatibilityLevel=1.7",
        "-dAutoRotatePages=/None",
        "-sColorConversionStrategy=LeaveColorUnchanged",
        "-dPreserveOverprintSettings=true",
        "-dPreserveHalftoneInfo=true",
        "-dPreserveSeparation=true",
        "-dPreserveDeviceN=true",
        "-dDownsampleColorImages=false",
        "-dDownsampleGrayImages=false",
        "-dDownsampleMonoImages=false",
        "-dAutoFilterColorImages=false",
        "-dAutoFilterGrayImages=false",
        "-dColorImageFilter=/FlateEncode",
        "-dGrayImageFilter=/FlateEncode",
        "-dPassThroughJPEGImages=true",
        "-dPassThroughJPXImages=true",
        "-dDetectDuplicateImages=true",
    ]
    .iter()
    .map(|s| os(*s))
    .collect()
}

/// Text that would be lost or substituted: fonts not embedded that draw visible glyphs.
pub fn missing_visible_fonts(r: &Report) -> Vec<String> {
    r.fonts
        .iter()
        .filter(|f| !f.info.embedded && f.glyphs > f.invisible_glyphs)
        .map(|f| {
            format!(
                "{} ({} glyph(s) on page {})",
                f.info.name,
                f.glyphs - f.invisible_glyphs,
                f.pages
                    .iter()
                    .map(|p| p.to_string())
                    .collect::<Vec<_>>()
                    .join(", ")
            )
        })
        .collect()
}

pub fn outline(
    gs: &Ghostscript,
    src: &Path,
    out: &Path,
    cancel: &AtomicBool,
    on_page: &mut dyn FnMut(usize),
) -> Result<RunLog> {
    let mut args = pdfwrite_keep();
    args.push(os("-dNoOutputFonts"));
    args.push(out_arg(out));
    args.push(src.as_os_str().to_owned());
    let dir = src.parent().unwrap_or(Path::new("."));
    gs.run(&args, &[dir], cancel, on_page)
}

pub fn run(
    gs: &Ghostscript,
    src: &Path,
    work: &Path,
    analysis: &Report,
    opts: &Options,
    cancel: &AtomicBool,
    progress: &mut dyn FnMut(&str, f64),
) -> Result<Processed> {
    std::fs::create_dir_all(work)?;
    let input = work.join("input.pdf");
    if src.canonicalize().ok() == input.canonicalize().ok() && input.exists() {
        return Err(Error::Msg(
            "The work folder may not hold the original file".into(),
        ));
    }
    std::fs::copy(src, &input)?;
    let mut log = ProcessLog {
        mode: opts.mode,
        ..Default::default()
    };
    log.steps.push(format!(
        "Copied the original to the work folder ({} bytes); the original is not opened for writing",
        std::fs::metadata(&input).map(|m| m.len()).unwrap_or(0)
    ));
    if opts.mode == Mode::Preserve {
        log.steps.push("Preserve mode: no changes".into());
        return Ok(Processed {
            input_copy: input.clone(),
            outlined: None,
            path: input,
            log,
        });
    }
    if !analysis.permissions.conversion_allowed {
        return Err(Error::Denied("The PDF's permissions do not allow changing it (modify is denied). Ask the customer for an unrestricted file.".into()));
    }
    let missing = missing_visible_fonts(analysis);
    if !missing.is_empty() && !opts.allow_substitution {
        return Err(Error::Denied(format!(
            "These fonts are not embedded, so converting them to curves would draw a substitute font: {}. Ask for a PDF with fonts embedded, or tick \"Allow substitute fonts\" to go on (each substitution is reported).",
            missing.join("; ")
        )));
    }
    // 1 — fonts to curves
    progress("Converting text to curves", 0.05);
    let outlined = work.join("outlined.pdf");
    let pages = analysis.page_count.max(1) as f64;
    let rl = outline(gs, &input, &outlined, cancel, &mut |p| {
        progress("Converting text to curves", 0.05 + 0.45 * p as f64 / pages)
    })?;
    log.substituted_fonts = rl.substituted.clone();
    log.gs_warnings = rl.warnings.clone();
    log.invisible_glyphs_dropped = analysis.text.render_modes[3] + analysis.text.render_modes[7];
    log.steps.push(format!(
        "Ghostscript {} converted every glyph to vector paths",
        gs.version
    ));
    if log.invisible_glyphs_dropped > 0 {
        log.steps.push(format!("{} invisible glyph(s) (render mode 3, usually an OCR layer) draw nothing and are not in the output", log.invisible_glyphs_dropped));
    }
    for s in &rl.substituted {
        log.steps
            .push(format!("Font substitution by Ghostscript: {s}"));
    }
    // check: no text left
    if let Ok(after) = crate::analysis::analyse(&outlined) {
        log.text_left = after.text.glyphs;
        log.fonts_left = after
            .fonts
            .iter()
            .filter(|f| f.glyphs > 0)
            .map(|f| f.info.name.clone())
            .collect();
        if after.text.glyphs > 0 {
            log.steps.push(format!(
                "{} glyph(s) are still text after outlining ({}): reported, not converted",
                after.text.glyphs,
                log.fonts_left.join(", ")
            ));
        } else {
            log.steps.push("Checked: no text objects remain".into());
        }
        let (a, b) = (&analysis.pages, &after.pages);
        if a.iter().zip(b.iter()).any(|(x, y)| {
            (x.width_pt - y.width_pt).abs() > 0.05 || (x.height_pt - y.height_pt).abs() > 0.05
        }) || a.len() != b.len()
        {
            log.steps
                .push("WARNING: page sizes changed while outlining".into());
        } else {
            log.steps
                .push("Checked: page count and sizes unchanged".into());
        }
    }
    if cancel.load(Ordering::Relaxed) {
        return Err(Error::Cancelled);
    }
    let mut path = outlined.clone();
    match opts.mode {
        Mode::Corel | Mode::Visual if !(opts.mode == Mode::Visual && opts.full_page_raster) => {
            let what = if opts.mode == Mode::Corel {
                What {
                    alpha: opts.corel_flatten_alpha,
                    blend: true,
                    soft_mask: true,
                    image_alpha: false,
                    mesh: true,
                    tiling: true,
                }
            } else {
                What::all()
            };
            let flat = work.join("flattened.pdf");
            progress("Flattening only the objects that need it", 0.55);
            let rep = flatten::flatten(
                gs,
                &outlined,
                &flat,
                work,
                what,
                opts.dpi,
                opts.raster_color,
                cancel,
                &mut |p, t| {
                    progress(
                        "Flattening only the objects that need it",
                        0.55 + 0.4 * p as f64 / t.max(1) as f64,
                    )
                },
            )?;
            if rep.objects.is_empty() {
                log.steps.push("No object needed flattening".into());
            } else {
                log.steps.push(format!("{} object(s) on {} page(s) replaced by pictures of their own area at {} dpi; everything else is still vector", rep.objects.len(), rep.pages_changed.len(), opts.dpi));
                path = flat;
            }
            log.flatten = rep;
        }
        Mode::Visual => {
            progress("Rendering whole pages (fully flattened, as chosen)", 0.55);
            let full = work.join("full-raster.pdf");
            let mut args = vec![
                os(if opts.raster_color == RasterColor::Rgb {
                    "-sDEVICE=pdfimage24"
                } else {
                    "-sDEVICE=pdfimage32"
                }),
                os(format!("-r{}", opts.dpi)),
                os("-dQUIET"),
            ];
            args.push(out_arg(&full));
            args.push(outlined.as_os_str().to_owned());
            gs.run(&args, &[work], cancel, &mut |_| {})?;
            log.full_page_raster = true;
            log.steps.push(format!("Every page is now one picture at {} dpi (fully flattened output was chosen): nothing is editable as vectors", opts.dpi));
            path = full;
        }
        _ => {}
    }
    progress("Processing done", 1.0);
    Ok(Processed {
        input_copy: input,
        outlined: Some(outlined),
        path,
        log,
    })
}
