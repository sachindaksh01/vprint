//! Runs against the PDF test library built by `PDF_MASTER/TESTS/make_library.py`.
//! Skipped unless `VPRINT_PDF_LIBRARY` points at that folder (the library is generated on the
//! developer's PC because its fonts may not be redistributed).
#![allow(clippy::unwrap_used, clippy::expect_used)]

use std::path::PathBuf;

fn lib() -> Option<PathBuf> {
    std::env::var("VPRINT_PDF_LIBRARY")
        .ok()
        .map(PathBuf::from)
        .filter(|p| p.is_dir())
}

#[test]
fn analysis_dump() {
    let Some(dir) = lib() else { return };
    for e in std::fs::read_dir(&dir).unwrap() {
        let p = e.unwrap().path();
        if p.extension().and_then(|x| x.to_str()) != Some("pdf") {
            continue;
        }
        let r = unikit_convert::analysis::analyse(&p).unwrap();
        eprintln!("== {}", p.file_name().unwrap().to_string_lossy());
        for f in &r.fonts {
            eprintln!(
                "  font {} [{} / {}] emb={} subset={} enc={} uni={} rights={} glyphs={} scripts={:?} sample={:?}",
                f.info.name,
                f.info.subtype,
                f.info.program,
                f.info.embedded,
                f.info.subset,
                f.info.encoding,
                f.info.to_unicode,
                f.info.embedding_rights,
                f.glyphs,
                f.scripts,
                f.sample.chars().take(40).collect::<String>()
            );
        }
        for i in &r.items {
            if !matches!(i.status, unikit_convert::analysis::Status::NotDetected) {
                eprintln!("  [{:?}] {}: {}", i.status, i.label, i.detail);
            }
        }
    }
}

/// Runs every mode and every format except CDR over the library and prints the logs.
/// `VPRINT_PDF_LIBRARY=<dir>` and Ghostscript are needed; output goes to `<dir>/../pipeline`.
#[test]
fn pipeline() {
    use std::sync::atomic::AtomicBool;
    use unikit_convert::export::{self, Ctx, Format, Spec, pdf::Profile};
    use unikit_convert::process::{self, Mode, Options};
    let Ok(dir) = std::env::var("VPRINT_PDF_LIBRARY") else {
        return;
    };
    let only = std::env::var("VPRINT_ONLY").unwrap_or_default();
    let gs = unikit_convert::gs::find(None).ok();
    println!("gs {:?} · {:?}", gs.as_ref().map(|g| g.version.clone()), unikit_convert::engine::version().ok());
    let out_root = std::path::Path::new(&dir)
        .parent()
        .unwrap()
        .join("pipeline");
    let cancel = AtomicBool::new(false);
    let mut files: Vec<_> = std::fs::read_dir(&dir)
        .unwrap()
        .flatten()
        .map(|e| e.path())
        .filter(|p| p.extension().is_some_and(|x| x == "pdf"))
        .collect();
    files.sort();
    for f in files {
        let stem = f.file_stem().unwrap().to_string_lossy().to_string();
        if !only.is_empty() && !stem.starts_with(&only) {
            continue;
        }
        let rep = unikit_convert::analysis::analyse(&f).unwrap();
        for mode in [Mode::Outline, Mode::Corel, Mode::Visual] {
            let work = out_root.join(format!("{stem}-{mode:?}-work"));
            let out = out_root.join(format!("{stem}-{mode:?}"));
            let _ = std::fs::remove_dir_all(&work);
            std::fs::create_dir_all(&out).unwrap();
            let opts = Options {
                mode,
                allow_substitution: true,
                ..Default::default()
            };
            let t = std::time::Instant::now();
            let pr = match process::run(&f, &work, &rep, &opts, &cancel, &mut |_, _| {}) {
                Ok(p) => p,
                Err(e) => {
                    println!("{stem} {mode:?}: PROCESS ERROR {e}");
                    continue;
                }
            };
            println!(
                "== {stem} {mode:?} ({:.1}s) text_left={} subst={:?} flattened={}",
                t.elapsed().as_secs_f64(),
                pr.log.text_left,
                pr.log.substituted_fonts,
                pr.log.flatten.objects.len()
            );
            for o in &pr.log.flatten.objects {
                println!(
                    "   flat p{} {:?} {:?} {}%",
                    o.page, o.kinds, o.mm, o.area_pct
                );
            }
            for n in &pr.log.flatten.notes {
                println!("   note {n}");
            }
            for st in &pr.log.steps {
                println!("   step {st}");
            }
            if let Ok(c) = unikit_convert::compare::compare(&f, unikit_convert::compare::Other::Pdf(&pr.path), &out.join("cmp"), &stem, 72.0, 3, &cancel) {
                for p in &c.pages {
                    println!("   cmp p{} tolerant {:.3}% ssim {:.4}", p.page, p.tolerant_pct, p.ssim);
                }
            }
            if mode != Mode::Corel || std::env::var("VPRINT_NOEXPORT").is_ok() {
                continue;
            }
            let mut spec = Spec {
                formats: vec![Format::Pdf, Format::Eps, Format::Png],
                compare_pages: 2,
                ..Default::default()
            };
            spec.pdf.profiles = vec![
                Profile::Outlined,
                Profile::Corel,
                Profile::Printready,
                Profile::Pdfx1a,
                Profile::Pdfx4,
            ];
            spec.png.dpi = 150.0;
            let ctx = Ctx {
                gs: gs.as_ref(),
                original: &f,
                analysis: &rep,
                processed: &pr,
                work: &work,
                out_dir: &out,
                stem: &stem,
                cancel: &cancel,
            };
            let t = std::time::Instant::now();
            for (fmt, r) in export::run(&ctx, &spec, &mut |_, _| {}) {
                match r {
                    Err(e) => println!("   {fmt:?}: ERROR {e}"),
                    Ok(r) => {
                        for f in &r.files {
                            println!("   {fmt:?}: {} ({} KB)", f.label, f.bytes / 1024);
                        }
                        for n in r.notes.iter().chain(r.problems.iter()) {
                            println!("     · {n}");
                        }
                        for c in r.checks.iter().filter(|c| !c.pass) {
                            println!("     ✗ {} — {}", c.name, c.detail);
                        }
                        for c in r.comparisons {
                            for p in c.pages {
                                println!(
                                    "     cmp {} p{} strict {:.3}% tolerant {:.4}% ssim {:.4} regions {} — {}",
                                    c.kind,
                                    p.page,
                                    p.strict_pct,
                                    p.tolerant_pct,
                                    p.ssim,
                                    p.regions.len(),
                                    p.verdict
                                );
                            }
                        }
                    }
                }
            }
            println!("   exports {:.1}s", t.elapsed().as_secs_f64());
        }
    }
}
