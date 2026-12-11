//! Curves — fonts to curves and Corel-safe CDR / PDF / EPS / SVG / PNG (unikit-convert).
//!
//! Every job works on a copy in its own temp folder; results are copied to the folder the user
//! chose. The original file is only ever read.

use std::collections::HashMap;
use std::path::{Path, PathBuf};
use std::sync::atomic::{AtomicBool, Ordering};
use std::sync::{Arc, Mutex, OnceLock};

use serde::Serialize;
use tauri::Emitter;
use unikit_convert::analysis::Report;
use unikit_convert::export::{self, Ctx, FormatResult, Spec};
use unikit_convert::process::{self, Options, ProcessLog};

fn jobs() -> &'static Mutex<HashMap<String, Arc<AtomicBool>>> {
    static J: OnceLock<Mutex<HashMap<String, Arc<AtomicBool>>>> = OnceLock::new();
    J.get_or_init(|| Mutex::new(HashMap::new()))
}

fn root() -> PathBuf {
    std::env::temp_dir().join("vprint-curves")
}

/// Removes job folders older than a day (left by a crash or an earlier session).
fn tidy() {
    if let Ok(rd) = std::fs::read_dir(root()) {
        for e in rd.flatten() {
            let old = e.metadata().and_then(|m| m.modified()).ok().and_then(|t| t.elapsed().ok()).is_some_and(|d| d.as_secs() > 86_400);
            if old {
                let _ = std::fs::remove_dir_all(e.path());
            }
        }
    }
}

#[derive(Serialize)]
#[serde(rename_all = "camelCase")]
pub struct Tools {
    ghostscript: Option<String>,
    ghostscript_path: Option<String>,
    mupdf: Option<String>,
    corel: Option<String>,
    corel_running: bool,
    problems: Vec<String>,
}

/// Which engines are installed (Ghostscript, MuPDF, CorelDRAW).
#[tauri::command]
pub async fn curves_tools() -> Result<Tools, String> {
    tauri::async_runtime::spawn_blocking(|| {
        tidy();
        let mut problems = Vec::new();
        let gs = unikit_convert::gs::find(None).map_err(|e| problems.push(e.to_string())).ok();
        let mu = unikit_convert::mupdf::find(None).map_err(|e| problems.push(e.to_string())).ok();
        let corel = unikit_convert::export::cdr::find();
        Tools {
            ghostscript: gs.as_ref().map(|g| g.version.clone()),
            ghostscript_path: gs.map(|g| g.exe.to_string_lossy().to_string()),
            mupdf: mu.map(|m| m.version),
            corel: corel.as_ref().map(|c| format!("CorelDRAW (version {})", c.version)),
            corel_running: corel.is_some_and(|c| c.running),
            problems,
        }
    })
    .await
    .map_err(|e| e.to_string())
}

/// Deep analysis of one PDF.
#[tauri::command]
pub async fn curves_analyse(path: String) -> Result<Report, String> {
    tauri::async_runtime::spawn_blocking(move || unikit_convert::analysis::analyse(Path::new(&path)).map_err(|e| e.to_string())).await.map_err(|e| e.to_string())?
}

#[derive(Serialize, Clone)]
#[serde(rename_all = "camelCase")]
struct Progress {
    job: String,
    stage: String,
    frac: f64,
}

#[derive(Serialize)]
#[serde(rename_all = "camelCase")]
pub struct ExportOut {
    format: export::Format,
    ok: bool,
    error: String,
    result: Option<FormatResult>,
}

#[derive(Serialize)]
#[serde(rename_all = "camelCase")]
pub struct RunOut {
    job: String,
    work: String,
    processed: String,
    log: ProcessLog,
    exports: Vec<ExportOut>,
    out_dir: String,
    files: Vec<String>,
    zip: Option<String>,
    summary: String,
    seconds: f64,
}

fn summary_text(file: &str, rep: &Report, log: &ProcessLog, exports: &[ExportOut], files: &[String]) -> String {
    let mut s = String::new();
    s.push_str(&format!("Vprint Curves — export summary\nFile: {file}\nPages: {}\nMode: {:?}\n\n", rep.page_count, log.mode));
    s.push_str("Processing\n");
    for l in &log.steps {
        s.push_str(&format!("  - {l}\n"));
    }
    if !log.flatten.objects.is_empty() {
        s.push_str("\nObjects turned into pictures (everything else stays vector)\n");
        for o in &log.flatten.objects {
            s.push_str(&format!("  - page {}: {} — at {:.1}, {:.1} mm, {:.1} × {:.1} mm, {} dpi {}\n", o.page, o.kinds.join(", "), o.mm[0], o.mm[1], o.mm[2], o.mm[3], o.dpi, o.color));
        }
    }
    s.push_str("\nOutputs\n");
    for e in exports {
        if !e.ok {
            s.push_str(&format!("  ✗ {:?}: {}\n", e.format, e.error));
            continue;
        }
        if let Some(r) = &e.result {
            for f in &r.files {
                s.push_str(&format!("  ✓ {} — {}\n", f.path.file_name().map(|x| x.to_string_lossy().to_string()).unwrap_or_default(), f.label));
            }
            for n in &r.notes {
                s.push_str(&format!("      · {n}\n"));
            }
            for n in &r.problems {
                s.push_str(&format!("      ! {n}\n"));
            }
            for c in &r.checks {
                s.push_str(&format!("      {} {} {}\n", if c.pass { "✓" } else { "✗" }, c.name, c.detail));
            }
            for c in &r.comparisons {
                for p in &c.pages {
                    s.push_str(&format!("      compare {} page {}: {} (pixels changed {:.3}%, real changes {:.4}%, SSIM {:.4}) — {}\n", c.kind, p.page, p.verdict, p.strict_pct, p.tolerant_pct, p.ssim, c.renderer));
                }
                if !c.note.is_empty() {
                    s.push_str(&format!("      · {}\n", c.note));
                }
            }
        }
    }
    s.push_str(&format!("\nFiles written: {}\n", files.len()));
    s.push_str("\nThe comparison measures what was rendered at the comparison resolution; it is a check, not a guarantee of print results. PDF/X files passed Vprint's own structural checks only, not a certified preflight.\n");
    s
}

/// Processes one PDF with the chosen mode and writes every chosen format into `out_dir`.
#[tauri::command]
pub async fn curves_run(app: tauri::AppHandle, job: String, path: String, options: Options, spec: Spec, out_dir: String) -> Result<RunOut, String> {
    let cancel = Arc::new(AtomicBool::new(false));
    if let Ok(mut j) = jobs().lock() {
        j.insert(job.clone(), cancel.clone());
    }
    let job2 = job.clone();
    let r = tauri::async_runtime::spawn_blocking(move || -> Result<RunOut, String> {
        let t = std::time::Instant::now();
        let src = PathBuf::from(&path);
        let out_dir = PathBuf::from(&out_dir);
        std::fs::create_dir_all(&out_dir).map_err(|e| format!("Output folder: {e}"))?;
        let emit = |stage: &str, frac: f64| {
            let _ = app.emit("curves-progress", Progress { job: job2.clone(), stage: stage.into(), frac });
        };
        emit("Reading the PDF", 0.01);
        let rep = unikit_convert::analysis::analyse(&src).map_err(|e| e.to_string())?;
        let gs = unikit_convert::gs::find(None).map_err(|e| e.to_string())?;
        let mu = unikit_convert::mupdf::find(None).ok();
        let safe: String = job2.chars().filter(|c| c.is_ascii_alphanumeric() || *c == '-').collect();
        let work = root().join(&safe);
        let _ = std::fs::remove_dir_all(&work);
        std::fs::create_dir_all(&work).map_err(|e| e.to_string())?;
        let pr = process::run(&gs, &src, &work.join("proc"), &rep, &options, &cancel, &mut |s, f| emit(s, f * 0.4)).map_err(|e| e.to_string())?;
        let stem = src.file_stem().map(|s| s.to_string_lossy().to_string()).unwrap_or_else(|| "file".into());
        let tmp_out = work.join("out");
        std::fs::create_dir_all(&tmp_out).map_err(|e| e.to_string())?;
        let ctx = Ctx { gs: &gs, mutool: mu.as_ref(), original: &pr.input_copy, analysis: &rep, processed: &pr, work: &work, out_dir: &tmp_out, stem: &stem, cancel: &cancel };
        let results = export::run(&ctx, &spec, &mut |s, f| emit(s, 0.4 + f * 0.55));
        if cancel.load(Ordering::Relaxed) {
            return Err("Cancelled".into());
        }
        emit("Copying results", 0.96);
        // results go to the chosen folder; comparison pictures stay in the job folder for the view
        let mut files = Vec::new();
        let mut exports = Vec::new();
        for (format, r) in results {
            match r {
                Ok(mut fr) => {
                    for f in fr.files.iter_mut() {
                        let name = f.path.file_name().map(|n| n.to_os_string()).unwrap_or_default();
                        let dst = out_dir.join(&name);
                        if dst == src {
                            return Err("An output would overwrite the original; choose another folder".into());
                        }
                        std::fs::copy(&f.path, &dst).map_err(|e| format!("{}: {e}", dst.display()))?;
                        f.path = dst.clone();
                        files.push(dst.to_string_lossy().to_string());
                    }
                    exports.push(ExportOut { format, ok: true, error: String::new(), result: Some(fr) });
                }
                Err(e) => exports.push(ExportOut { format, ok: false, error: e, result: None }),
            }
        }
        let summary_path = out_dir.join(format!("{stem}_Curves-summary.txt"));
        let text = summary_text(&src.to_string_lossy(), &rep, &pr.log, &exports, &files);
        std::fs::write(&summary_path, &text).map_err(|e| e.to_string())?;
        files.push(summary_path.to_string_lossy().to_string());
        let mut zip = None;
        if spec.zip && !files.is_empty() {
            let z = out_dir.join(format!("{stem}_Curves.zip"));
            let entries: Vec<(String, &Path)> = files.iter().map(|f| (Path::new(f).file_name().map(|n| n.to_string_lossy().to_string()).unwrap_or_default(), Path::new(f.as_str()))).collect();
            unikit_convert::zip::write(&z, &entries).map_err(|e| e.to_string())?;
            zip = Some(z.to_string_lossy().to_string());
        }
        emit("Done", 1.0);
        Ok(RunOut {
            job: job2.clone(),
            work: work.to_string_lossy().to_string(),
            processed: pr.path.to_string_lossy().to_string(),
            log: pr.log,
            exports,
            out_dir: out_dir.to_string_lossy().to_string(),
            files,
            zip,
            summary: text,
            seconds: t.elapsed().as_secs_f64(),
        })
    })
    .await
    .map_err(|e| e.to_string())?;
    if let Ok(mut j) = jobs().lock() {
        j.remove(&job);
    }
    r
}

/// Stops a running job (Ghostscript is stopped; CorelDRAW itself is left open).
#[tauri::command]
pub fn curves_cancel(job: String) -> bool {
    jobs().lock().ok().and_then(|j| j.get(&job).map(|c| c.store(true, Ordering::Relaxed))).is_some()
}

#[derive(Serialize)]
#[serde(rename_all = "camelCase")]
pub struct DiffOut {
    comparison: unikit_convert::compare::Comparison,
}

/// Renders original and processed page `page` with the same renderer and compares them.
#[tauri::command]
pub async fn curves_compare(original: String, processed: String, page: usize, dpi: f64) -> Result<DiffOut, String> {
    tauri::async_runtime::spawn_blocking(move || {
        let gs = unikit_convert::gs::find(None).map_err(|e| e.to_string())?;
        let work = root().join(format!("view-{}", std::process::id()));
        std::fs::create_dir_all(&work).map_err(|e| e.to_string())?;
        // ASCII copies for Ghostscript
        let a = work.join("a.pdf");
        std::fs::copy(&original, &a).map_err(|e| e.to_string())?;
        let one = |src: &Path, name: &str| -> Result<PathBuf, String> {
            let mut doc = lopdf_page(src, page)?;
            let p = work.join(name);
            doc.save(&p).map_err(|e| e.to_string())?;
            Ok(p)
        };
        let a1 = one(&a, "a1.pdf")?;
        let b1 = one(Path::new(&processed), "b1.pdf")?;
        let cancel = AtomicBool::new(false);
        let mut c = unikit_convert::compare::compare(&gs, &a1, unikit_convert::compare::Other::Pdf(&b1), &work, &work, &format!("p{page}-{}", dpi as u32), dpi, 1, &cancel).map_err(|e| e.to_string())?;
        for p in c.pages.iter_mut() {
            p.page = page;
        }
        Ok(DiffOut { comparison: c })
    })
    .await
    .map_err(|e| e.to_string())?
}

/// A one-page copy of a PDF (page numbers from 1).
fn lopdf_page(src: &Path, page: usize) -> Result<lopdf_doc::Document, String> {
    let mut doc = lopdf_doc::Document::load(src).map_err(|e| e.to_string())?;
    let n = doc.get_pages().len();
    if page == 0 || page > n {
        return Err(format!("page {page} of {n}"));
    }
    let drop: Vec<u32> = (1..=n as u32).filter(|p| *p != page as u32).collect();
    doc.delete_pages(&drop);
    Ok(doc)
}

use unikit_convert::lopdf as lopdf_doc;

/// Shows a result file in Explorer (selected), or a folder.
#[tauri::command]
pub fn curves_reveal(path: String) -> Result<(), String> {
    let p = PathBuf::from(&path);
    if !p.exists() {
        return Err(format!("{path} no longer exists"));
    }
    #[cfg(windows)]
    {
        let arg = if p.is_dir() { p.as_os_str().to_owned() } else { let mut a = std::ffi::OsString::from("/select,"); a.push(p.as_os_str()); a };
        std::process::Command::new("explorer").arg(arg).spawn().map(|_| ()).map_err(|e| e.to_string())
    }
    #[cfg(not(windows))]
    {
        let dir = if p.is_dir() { p } else { p.parent().map(Path::to_path_buf).unwrap_or(p) };
        std::process::Command::new(if cfg!(target_os = "macos") { "open" } else { "xdg-open" }).arg(dir).spawn().map(|_| ()).map_err(|e| e.to_string())
    }
}
