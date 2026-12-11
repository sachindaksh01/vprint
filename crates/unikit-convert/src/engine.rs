//! In-process rendering through PDFium (Google Chrome's PDF engine, BSD licence).
//!
//! `pdfium.dll` is loaded once, from (first found): `VPRINT_PDFIUM` (a file or a folder), the
//! folder of the running program (or its `binaries`), the copy in the desktop app's
//! `src-tauri/binaries` (development), then the system search path.
//! Pages are rendered straight into memory: no files, no external process.

use std::path::{Path, PathBuf};
use std::sync::OnceLock;
use std::sync::atomic::{AtomicBool, Ordering};

use pdfium_render::prelude::*;

use crate::render::Raster;
use crate::{Error, Result};

static PDFIUM: OnceLock<std::result::Result<Pdfium, String>> = OnceLock::new();

fn candidates() -> Vec<PathBuf> {
    let mut v = Vec::new();
    if let Ok(p) = std::env::var("VPRINT_PDFIUM") {
        let p = PathBuf::from(p);
        v.push(if p.is_dir() { Pdfium::pdfium_platform_library_name_at_path(&p) } else { p });
    }
    if let Some(dir) = std::env::current_exe().ok().and_then(|e| e.parent().map(Path::to_path_buf)) {
        v.push(Pdfium::pdfium_platform_library_name_at_path(&dir));
        v.push(Pdfium::pdfium_platform_library_name_at_path(&dir.join("binaries")));
    }
    // development: the copy kept with the desktop app's sources
    v.push(Path::new(env!("CARGO_MANIFEST_DIR")).join("../../apps/desktop/src-tauri/binaries/pdfium.dll"));
    v
}

/// The PDFium engine, loaded on first use.
pub fn pdfium() -> Result<&'static Pdfium> {
    let r = PDFIUM.get_or_init(|| {
        let mut tried = Vec::new();
        for p in candidates() {
            if !p.exists() {
                continue;
            }
            match Pdfium::bind_to_library(&p) {
                Ok(b) => return Ok(Pdfium::new(b)),
                Err(e) => tried.push(format!("{}: {e}", p.display())),
            }
        }
        match Pdfium::bind_to_system_library() {
            Ok(b) => Ok(Pdfium::new(b)),
            Err(e) => {
                tried.push(format!("system: {e}"));
                Err(tried.join("; "))
            }
        }
    });
    r.as_ref().map_err(|e| Error::Msg(format!("PDFium (pdfium.dll) was not found or could not load: {e}")))
}

/// Where PDFium was found, for the tools panel.
pub fn version() -> Result<String> {
    pdfium().map(|_| "PDFium (in-process)".to_string())
}

fn err(e: PdfiumError) -> Error {
    match e {
        PdfiumError::PdfiumLibraryInternalError(PdfiumInternalError::PasswordError) => Error::Password,
        e => Error::Msg(format!("PDFium: {e}")),
    }
}

fn to_raster(bm: &PdfBitmap) -> Raster {
    let (w, h) = (bm.width() as u32, bm.height() as u32);
    let rgba = bm.as_rgba_bytes();
    let mut data = Vec::with_capacity((w * h * 3) as usize);
    for px in rgba.chunks_exact(4) {
        data.extend_from_slice(&px[..3]);
    }
    Raster { w, h, n: 3, data }
}

fn render_page(page: &PdfPage, dpi: f64) -> Result<Raster> {
    let s = dpi / 72.0;
    let w = (page.width().value as f64 * s).round().max(1.0) as i32;
    let h = (page.height().value as f64 * s).round().max(1.0) as i32;
    if (w as f64) * (h as f64) > 400e6 {
        return Err(Error::Msg(format!("page too large to render at {dpi:.0} dpi ({w}×{h} px)")));
    }
    let cfg = PdfRenderConfig::new()
        .set_target_size(w, h)
        .set_clear_color(PdfColor::WHITE)
        .render_form_data(true)
        .use_print_quality(true);
    let bm = page.render_with_config(&cfg).map_err(err)?;
    Ok(to_raster(&bm))
}

fn render_doc(doc: &PdfDocument, pages: Option<(usize, usize)>, dpi: f64, cancel: &AtomicBool) -> Result<Vec<Raster>> {
    let count = doc.pages().len() as usize;
    let (a, b) = pages.unwrap_or((1, count));
    let mut out = Vec::new();
    for i in a.max(1)..=b.min(count) {
        if cancel.load(Ordering::Relaxed) {
            return Err(Error::Cancelled);
        }
        let page = doc.pages().get((i - 1) as i32).map_err(err)?;
        out.push(render_page(&page, dpi)?);
    }
    if out.is_empty() {
        return Err(Error::Msg("no pages rendered".into()));
    }
    Ok(out)
}

/// Renders pages `first..=last` (1-based; all when `None`) of a PDF file at `dpi`, RGB on white.
/// The page is shown as a viewer shows it: CropBox, /Rotate applied.
pub fn render(src: &Path, pages: Option<(usize, usize)>, dpi: f64, cancel: &AtomicBool) -> Result<Vec<Raster>> {
    let p = pdfium()?;
    let doc = p.load_pdf_from_file(src, None).map_err(err)?;
    render_doc(&doc, pages, dpi, cancel)
}

/// Renders the first page of a PDF held in memory.
pub fn render_bytes(bytes: Vec<u8>, dpi: f64) -> Result<Raster> {
    let p = pdfium()?;
    let doc = p.load_pdf_from_byte_vec(bytes, None).map_err(err)?;
    let page = doc.pages().get(0).map_err(err)?;
    render_page(&page, dpi)
}

/// Writes the given pages (1-based) of a PDF as PNG files at `dpi`, on white or transparent.
pub fn png_pages(src: &Path, pages: &[usize], dpi: f64, transparent: bool, out: &dyn Fn(usize) -> PathBuf, cancel: &AtomicBool) -> Result<Vec<(usize, PathBuf)>> {
    let p = pdfium()?;
    let doc = p.load_pdf_from_file(src, None).map_err(err)?;
    let count = doc.pages().len() as usize;
    let s = dpi / 72.0;
    let mut made = Vec::new();
    for &n in pages {
        if cancel.load(Ordering::Relaxed) {
            return Err(Error::Cancelled);
        }
        if n == 0 || n > count {
            continue;
        }
        let page = doc.pages().get((n - 1) as i32).map_err(err)?;
        let w = (page.width().value as f64 * s).round().max(1.0) as i32;
        let h = (page.height().value as f64 * s).round().max(1.0) as i32;
        let cfg = PdfRenderConfig::new()
            .set_target_size(w, h)
            .set_clear_color(if transparent { PdfColor::new(255, 255, 255, 0) } else { PdfColor::WHITE })
            .render_form_data(true)
            .use_print_quality(true);
        let bm = page.render_with_config(&cfg).map_err(err)?;
        let img = image::RgbaImage::from_raw(w as u32, h as u32, bm.as_rgba_bytes()).ok_or_else(|| Error::Msg("bad bitmap".into()))?;
        let path = out(n);
        if transparent {
            img.save(&path).map_err(|e| Error::Msg(e.to_string()))?;
        } else {
            image::DynamicImage::ImageRgba8(img).to_rgb8().save(&path).map_err(|e| Error::Msg(e.to_string()))?;
        }
        made.push((n, path));
    }
    Ok(made)
}
