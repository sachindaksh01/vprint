//! PDF export profiles: Original, Outlined, Corel-compatible, Print-ready, PDF/X-1a, PDF/X-4.
//! PDF/X files are written by Ghostscript's PDF/X mode and then checked structurally; the
//! report says "passed Vprint's checks", never "certified".

use std::ffi::OsString;
use std::path::{Path, PathBuf};

use lopdf::{Document, Object};
use serde::{Deserialize, Serialize};

use super::{Check, Ctx, Format, FormatResult, Spec, file};
use crate::flatten::{self, What};
use crate::gs::{os, out_arg};
use crate::pdf::{dict, get, get_name};
use crate::process::{Mode, pdfwrite_keep};
use crate::{Error, Result};

#[derive(Debug, Clone, Copy, Serialize, Deserialize, PartialEq, Eq, PartialOrd, Ord)]
#[serde(rename_all = "lowercase")]
pub enum Profile {
    Original,
    Outlined,
    Corel,
    Printready,
    Pdfx1a,
    Pdfx4,
}

#[derive(Debug, Clone, Serialize, Deserialize)]
#[serde(rename_all = "camelCase", default)]
pub struct PdfOpts {
    pub profiles: Vec<Profile>,
    /// Print-ready / PDF/X: convert RGB and other colours to CMYK.
    pub to_cmyk: bool,
    /// Print-ready: fonts not converted to curves are embedded (where the font allows it).
    pub embed_fonts: bool,
    /// Keep spot colours as spots (off = converted to CMYK in Print-ready).
    pub keep_spots: bool,
    /// ICC profile for the CMYK output intent; empty = Ghostscript's default CMYK.
    pub icc: String,
    pub output_condition: String,
    /// Picture handling: "keep" (lossless, JPEG passed through) | "jpeg" (JPEG at quality)
    pub images: String,
    pub jpeg_quality: u32,
    /// Downsample pictures above this resolution (0 = never).
    pub max_dpi: f64,
    pub flatten_dpi: f64,
}

impl Default for PdfOpts {
    fn default() -> Self {
        PdfOpts {
            profiles: vec![Profile::Outlined],
            to_cmyk: false,
            embed_fonts: true,
            keep_spots: true,
            icc: String::new(),
            output_condition: "Custom CMYK".into(),
            images: "keep".into(),
            jpeg_quality: 90,
            max_dpi: 0.0,
            flatten_dpi: 300.0,
        }
    }
}

fn image_args(o: &PdfOpts) -> Vec<OsString> {
    let mut a = Vec::new();
    if o.images == "jpeg" {
        a.push(os("-dAutoFilterColorImages=false"));
        a.push(os("-dColorImageFilter=/DCTEncode"));
        a.push(os("-dAutoFilterGrayImages=false"));
        a.push(os("-dGrayImageFilter=/DCTEncode"));
        a.push(os(format!("-dJPEGQ={}", o.jpeg_quality.clamp(10, 100))));
    }
    if o.max_dpi > 0.0 {
        for k in ["Color", "Gray"] {
            a.push(os(format!("-dDownsample{k}Images=true")));
            a.push(os(format!("-d{k}ImageResolution={}", o.max_dpi)));
            a.push(os(format!("-d{k}ImageDownsampleThreshold=1.1")));
            a.push(os(format!("-d{k}ImageDownsampleType=/Bicubic")));
        }
    }
    a
}

fn gs_write(
    ctx: &Ctx,
    src: &Path,
    out: &Path,
    extra: Vec<OsString>,
    pre: Option<&Path>,
    read: &[&Path],
) -> Result<crate::gs::RunLog> {
    let mut args = pdfwrite_keep();
    args.extend(extra);
    args.push(out_arg(out));
    // a PostScript prologue (PDF/X definition) is read after the output is set, before the PDF
    if let Some(p) = pre {
        args.push(p.as_os_str().to_owned());
    }
    args.push(src.as_os_str().to_owned());
    let mut dirs = vec![src.parent().unwrap_or(Path::new(".")), ctx.work];
    dirs.extend_from_slice(read);
    ctx.gs.run(&args, &dirs, ctx.cancel, &mut |_| {})
}

/// Gives every page a TrimBox (CropBox, else MediaBox) when it has neither TrimBox nor ArtBox.
fn ensure_trim(src: &Path, out: &Path) -> Result<usize> {
    let mut doc = Document::load(src)?;
    let mut added = 0;
    let pages: Vec<_> = doc.get_pages().values().copied().collect();
    for pid in pages {
        let has = crate::pdf::page_box(&doc, pid, b"TrimBox").is_some()
            || crate::pdf::page_box(&doc, pid, b"ArtBox").is_some();
        if !has {
            let b = crate::pdf::crop_box(&doc, pid);
            if let Ok(d) = doc.get_dictionary_mut(pid) {
                d.set(
                    "TrimBox",
                    Object::Array(b.iter().map(|v| Object::Real(*v as f32)).collect()),
                );
                added += 1;
            }
        }
    }
    doc.save(out)?;
    Ok(added)
}

fn pdfx_def(ctx: &Ctx, version: u8, o: &PdfOpts) -> Result<(PathBuf, PathBuf)> {
    let icc = if o.icc.trim().is_empty() {
        ctx.gs
            .icc_dir
            .as_ref()
            .map(|d| d.join("default_cmyk.icc"))
            .filter(|p| p.exists())
            .ok_or_else(|| Error::Msg("No CMYK ICC profile: choose one in PDF settings".into()))?
    } else {
        PathBuf::from(o.icc.trim())
    };
    let ps_str = |s: &str| s.replace('\\', "/").replace('(', "\\(").replace(')', "\\)");
    let gts = if version == 1 {
        "PDF/X-1a:2001"
    } else {
        "PDF/X-4"
    };
    let def = format!(
        "%!\n[ /GTS_PDFXVersion ({gts}) /Title ({title}) /Trapped /False /DOCINFO pdfmark\n\
/ICCProfile ({icc}) def\n\
[/_objdef {{icc_PDFX}} /type /stream /OBJ pdfmark\n\
[{{icc_PDFX}} << /N 4 >> /PUT pdfmark\n\
[{{icc_PDFX}} ICCProfile (r) file /PUT pdfmark\n\
[/_objdef {{OutputIntent_PDFX}} /type /dict /OBJ pdfmark\n\
[{{OutputIntent_PDFX}} << /Type /OutputIntent /S /GTS_PDFX /OutputCondition ({cond}) /Info ({cond}) /OutputConditionIdentifier ({cond}) /RegistryName (http://www.color.org) /DestOutputProfile {{icc_PDFX}} >> /PUT pdfmark\n\
[{{Catalog}} << /OutputIntents [ {{OutputIntent_PDFX}} ] >> /PUT pdfmark\n",
        title = ps_str(ctx.stem),
        icc = ps_str(&icc.to_string_lossy()),
        cond = ps_str(&o.output_condition),
    );
    let p = ctx.work.join(format!("pdfx{version}_def.ps"));
    std::fs::write(&p, def)?;
    Ok((p, icc))
}

/// Structural PDF/X checks (Vprint's own; not a certified preflight).
pub fn pdfx_check(path: &Path, version: u8) -> Vec<Check> {
    let mut v = Vec::new();
    let mut c = |name: &str, pass: bool, detail: String| {
        v.push(Check {
            name: name.into(),
            pass,
            detail,
        })
    };
    let Ok(doc) = Document::load(path) else {
        c("File readable", false, "could not be read back".into());
        return v;
    };
    let info = doc.trailer.get(b"Info").ok().and_then(|o| dict(&doc, o));
    let gts = info
        .and_then(|i| get(&doc, i, b"GTS_PDFXVersion"))
        .map(crate::pdf::text)
        .unwrap_or_default();
    let want = if version == 1 { "PDF/X-1" } else { "PDF/X-4" };
    c(
        "GTS_PDFXVersion",
        gts.starts_with(want),
        if gts.is_empty() {
            "missing".into()
        } else {
            gts.clone()
        },
    );
    c(
        "Trapped key",
        info.is_some_and(|i| i.has(b"Trapped")),
        "Info /Trapped must be True or False".into(),
    );
    let ois = doc
        .catalog()
        .ok()
        .and_then(|cat| get(&doc, cat, b"OutputIntents"))
        .and_then(|o| o.as_array().ok())
        .cloned()
        .unwrap_or_default();
    let ok_oi = ois.iter().filter_map(|o| dict(&doc, o)).any(|d| {
        get_name(&doc, d, b"S").as_deref() == Some("GTS_PDFX") && d.has(b"DestOutputProfile")
    });
    c(
        "Output intent with ICC profile",
        ok_oi,
        format!("{} output intent(s)", ois.len()),
    );
    let max_ver = if version == 1 { "1.4" } else { "1.6" };
    c(
        "PDF version",
        doc.version.as_str() <= max_ver,
        format!("{} (at most {max_ver})", doc.version),
    );
    c(
        "Not encrypted",
        doc.trailer.get(b"Encrypt").is_err(),
        String::new(),
    );
    let pages = doc.get_pages();
    let no_trim = pages
        .values()
        .filter(|&&p| {
            crate::pdf::page_box(&doc, p, b"TrimBox").is_none()
                && crate::pdf::page_box(&doc, p, b"ArtBox").is_none()
        })
        .count();
    c(
        "TrimBox or ArtBox on every page",
        no_trim == 0,
        format!("{no_trim} page(s) without"),
    );
    match crate::analysis::analyse_doc(&doc, path, 0) {
        Ok(r) => {
            let missing: Vec<String> = r
                .fonts
                .iter()
                .filter(|f| !f.info.embedded && f.glyphs > 0)
                .map(|f| f.info.name.clone())
                .collect();
            c("All fonts embedded", missing.is_empty(), missing.join(", "));
            if version == 1 {
                let rgb = r.colors.rgb_ops
                    + r.colors.lab_ops
                    + r.images
                        .iter()
                        .filter(|i| matches!(i.model.as_str(), "rgb" | "lab"))
                        .count();
                c(
                    "Only CMYK, gray and spot colour",
                    rgb == 0,
                    format!("{rgb} RGB/Lab use(s)"),
                );
                let t = r.effects.alpha_ops
                    + r.effects.soft_masks
                    + r.effects.image_soft_masks
                    + r.effects.blend_modes.len()
                    + r.effects.groups;
                c(
                    "No transparency",
                    t == 0,
                    format!("{t} transparency use(s)"),
                );
            }
        }
        Err(e) => c("Content readable", false, e.to_string()),
    }
    v
}

pub fn export(ctx: &Ctx, spec: &Spec) -> Result<FormatResult> {
    let o = &spec.pdf;
    let mut res = FormatResult::default();
    let mut profiles = o.profiles.clone();
    profiles.sort();
    profiles.dedup();
    for p in profiles {
        match p {
            Profile::Original => {
                let out = ctx.out("_original.pdf");
                std::fs::copy(ctx.original, &out)?;
                res.files
                    .push(file(Format::Pdf, out, "Original PDF (unchanged copy)"));
            }
            Profile::Outlined => {
                let src = ctx.outlined()?;
                let out = ctx.out("_curves.pdf");
                std::fs::copy(&src, &out)?;
                res.files.push(file(
                    Format::Pdf,
                    out,
                    "Outlined PDF: text as curves, everything else kept",
                ));
            }
            Profile::Corel => {
                let out = ctx.out("_corel.pdf");
                if ctx.processed.log.mode == Mode::Corel {
                    std::fs::copy(&ctx.processed.path, &out)?;
                } else {
                    let src = ctx.outlined()?;
                    let rep = flatten::flatten(
                        ctx.gs,
                        &src,
                        &out,
                        ctx.work,
                        What {
                            alpha: false,
                            blend: true,
                            soft_mask: true,
                            image_alpha: false,
                            mesh: true,
                            tiling: true,
                        },
                        o.flatten_dpi,
                        Default::default(),
                        ctx.cancel,
                        &mut |_, _| {},
                    )?;
                    if !rep.objects.is_empty() {
                        res.notes.push(format!(
                            "Corel PDF: {} object(s) flattened (blend, soft mask, mesh, tiling)",
                            rep.objects.len()
                        ));
                    }
                }
                res.files
                    .push(file(Format::Pdf, out, "Corel-compatible PDF"));
            }
            Profile::Printready => {
                let out = ctx.out("_print.pdf");
                let mut extra = image_args(o);
                if o.to_cmyk {
                    extra.push(os("-sColorConversionStrategy=CMYK"));
                    extra.push(os("-sProcessColorModel=DeviceCMYK"));
                    if !o.keep_spots {
                        extra.push(os("-dPreserveSeparation=false"));
                        extra.push(os("-dPreserveDeviceN=false"));
                    }
                }
                if o.embed_fonts {
                    extra.push(os("-dEmbedAllFonts=true"));
                    extra.push(os("-dSubsetFonts=true"));
                }
                let log = gs_write(ctx, &ctx.processed.path, &out, extra, None, &[])?;
                for s in log.substituted {
                    res.problems.push(format!(
                        "Print-ready PDF: Ghostscript substituted a font: {s}"
                    ));
                }
                res.files.push(file(
                    Format::Pdf,
                    out,
                    if o.to_cmyk {
                        "Print-ready PDF (CMYK)"
                    } else {
                        "Print-ready PDF (colours kept)"
                    },
                ));
            }
            Profile::Pdfx1a | Profile::Pdfx4 => {
                let v: u8 = if p == Profile::Pdfx1a { 1 } else { 4 };
                // X-1a: curves + no transparency; X-4: the processed file
                let base = if v == 1 {
                    let src = ctx.outlined()?;
                    let flat = ctx.work.join("x1a-flat.pdf");
                    let rep = flatten::flatten(
                        ctx.gs,
                        &src,
                        &flat,
                        ctx.work,
                        What::all(),
                        o.flatten_dpi,
                        crate::flatten::RasterColor::Cmyk,
                        ctx.cancel,
                        &mut |_, _| {},
                    )?;
                    if !rep.objects.is_empty() {
                        res.notes.push(format!("PDF/X-1a: {} transparent object(s) flattened to CMYK pictures at {} dpi", rep.objects.len(), o.flatten_dpi));
                    }
                    flat
                } else {
                    ctx.processed.path.clone()
                };
                let trimmed = ctx.work.join(format!("x{v}-trim.pdf"));
                let added = ensure_trim(&base, &trimmed)?;
                if added > 0 {
                    res.notes.push(format!(
                        "PDF/X: {added} page(s) had no TrimBox; it was set to the visible page area"
                    ));
                }
                let (def, icc) = pdfx_def(ctx, v, o)?;
                let out = ctx.out(if v == 1 {
                    "_PDFX-1a.pdf"
                } else {
                    "_PDFX-4.pdf"
                });
                let mut extra = image_args(o);
                extra.push(os(format!("-dPDFX={v}")));
                extra.push(os(if v == 1 {
                    "-dCompatibilityLevel=1.3"
                } else {
                    "-dCompatibilityLevel=1.6"
                }));
                extra.push(os("-sColorConversionStrategy=CMYK"));
                extra.push(os("-sProcessColorModel=DeviceCMYK"));
                extra.push(os("-dEmbedAllFonts=true"));
                let icc_dir = icc.parent().map(|p| p.to_path_buf()).unwrap_or_default();
                gs_write(ctx, &trimmed, &out, extra, Some(&def), &[&icc_dir])?;
                let checks = pdfx_check(&out, v);
                let failed = checks.iter().filter(|c| !c.pass).count();
                let name = if v == 1 { "PDF/X-1a" } else { "PDF/X-4" };
                res.files.push(file(
                    Format::Pdf,
                    out,
                    if failed == 0 {
                        format!(
                            "{name}: passed Vprint's structural checks (not a certified preflight)"
                        )
                    } else {
                        format!("{name} attempted: {failed} check(s) failed — not PDF/X compliant")
                    },
                ));
                if failed > 0 {
                    res.problems
                        .push(format!("{name}: {failed} check(s) failed; see Checks"));
                }
                res.checks.extend(checks.into_iter().map(|c| Check {
                    name: format!("{name} · {}", c.name),
                    ..c
                }));
            }
        }
    }
    if spec.compare {
        let dir = ctx.out_dir.join("compare");
        for (i, f) in res
            .files
            .iter()
            .filter(|f| !f.label.starts_with("Original"))
            .enumerate()
        {
            match crate::compare::compare(
                ctx.gs,
                ctx.original,
                crate::compare::Other::Pdf(&f.path),
                ctx.work,
                &dir,
                &format!("{}_pdf{}", ctx.stem, i + 1),
                spec.compare_dpi,
                spec.compare_pages,
                ctx.cancel,
            ) {
                Ok(mut c) => {
                    c.kind = format!("PDF → {}", f.label.split(':').next().unwrap_or("PDF"));
                    if f.label.contains("PDF/X") || f.label.contains("(CMYK)") {
                        c.note = "Colours were converted to CMYK for print: RGB colours outside the CMYK range look duller. That is expected, not damage.".into();
                    }
                    res.comparisons.push(c);
                }
                Err(e) => res.problems.push(format!("Comparison failed: {e}")),
            }
        }
    }
    Ok(res)
}
