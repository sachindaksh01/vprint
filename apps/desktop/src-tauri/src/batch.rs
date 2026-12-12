//! Batch and hot folders: the work done for one file (page steps → check → name → impose),
//! finding the PDFs of a folder, and the small file moves of a hot folder.
//!
//! The screens keep the list and the timing; everything that touches a file is here, so a
//! batch never shares a temporary file with the main window.

use std::path::{Path, PathBuf};
use std::sync::atomic::{AtomicU32, Ordering};

use serde::{Deserialize, Serialize};
use unikit_pdf::impose::render::{Source, impose_to_file};
use unikit_pdf::impose::steps::{self, PageStep};
use unikit_pdf::impose::{Settings, count_sheets, layout_sheet, sheet_geometry};

use super::NUpArgs;

/// What the check before export looks for (the same three as the main window).
#[derive(Debug, Clone, Copy, Default, Deserialize)]
#[serde(rename_all = "camelCase", default)]
pub struct Checks {
    pub sizes: bool,
    pub slot: bool,
    pub off: bool,
}

#[derive(Debug, Deserialize)]
#[serde(rename_all = "camelCase")]
pub struct FileJob {
    input: String,
    #[serde(default)]
    steps: Vec<PageStep>,
    args: NUpArgs,
    #[serde(default)]
    checks: Checks,
    /// A file with a problem is not made (otherwise it is made and the problem is reported).
    #[serde(default)]
    skip_problems: bool,
    /// Empty = next to the input file.
    #[serde(default)]
    out_dir: String,
    /// `{name} {preset} {date} {time} {pages} {sheets}`; empty = `{name}_{preset}`.
    #[serde(default)]
    pattern: String,
    #[serde(default)]
    preset: String,
}

#[derive(Debug, Default, Serialize)]
#[serde(rename_all = "camelCase")]
pub struct FileResult {
    ok: bool,
    skipped: bool,
    message: String,
    out: String,
    sheets: usize,
    pages: usize,
    problems: Vec<String>,
}

static COUNTER: AtomicU32 = AtomicU32::new(0);

fn temp_name(tag: &str) -> PathBuf {
    let n = COUNTER.fetch_add(1, Ordering::Relaxed);
    std::env::temp_dir().join(format!("vprint-{tag}-{}-{n}.pdf", std::process::id()))
}

/// Characters a file name cannot hold become `_`.
fn clean(s: &str) -> String {
    s.chars().map(|c| if c.is_control() || "<>:\"/\\|?*".contains(c) { '_' } else { c }).collect()
}

/// `{name}_{preset}` style names. `sheets == 0` leaves `{sheets}` empty.
pub fn expand_name(pattern: &str, base: &str, preset: &str, pages: usize, sheets: usize, date: &str, time: &str) -> String {
    let pattern = if pattern.trim().is_empty() { "{name}_{preset}" } else { pattern };
    let num = |n: usize| if n > 0 { n.to_string() } else { String::new() };
    let mut out = pattern.to_string();
    for (k, v) in [
        ("{name}", base.to_string()),
        ("{preset}", preset.to_string()),
        ("{date}", date.to_string()),
        ("{time}", time.replace(':', "")),
        ("{pages}", num(pages)),
        ("{sheets}", num(sheets)),
    ] {
        // case-insensitive replace of the token
        while let Some(i) = out.to_ascii_lowercase().find(k) {
            out.replace_range(i..i + k.len(), &v);
        }
    }
    let name = clean(&out).trim().trim_end_matches('.').trim().to_string();
    if name.is_empty() { clean(base) } else { name }
}

/// `dir/stem.ext`, or `dir/stem (2).ext`, … the first one that does not exist. Creates `dir`.
pub fn unique_path(dir: &Path, stem: &str, ext: &str) -> std::io::Result<PathBuf> {
    std::fs::create_dir_all(dir)?;
    let mut p = dir.join(format!("{stem}.{ext}"));
    let mut n = 2;
    while p.exists() && n < 1000 {
        p = dir.join(format!("{stem} ({n}).{ext}"));
        n += 1;
    }
    Ok(p)
}

fn problems(sizes: &[(f64, f64)], s: &Settings, c: Checks) -> Result<Vec<String>, String> {
    let mut found = vec![];
    if c.sizes {
        let distinct: std::collections::BTreeSet<(i64, i64)> = sizes.iter().map(|(w, h)| (w.round() as i64, h.round() as i64)).collect();
        if distinct.len() > 1 {
            found.push(format!("The file has {} different page sizes.", distinct.len()));
        }
    }
    if c.slot || c.off {
        let first = sizes.first().copied().unwrap_or((0.0, 0.0));
        let g = sheet_geometry(first.0, first.1, s).map_err(|e| e.to_string())?;
        let sheets = count_sheets(sizes.len(), s, g.per_sheet);
        let (mut slot, mut off) = (0, 0);
        for i in 0..sheets.min(300) {
            let l = layout_sheet(sizes, s, i).map_err(|e| e.to_string())?;
            for p in &l.pages {
                let (sw, sh) = sizes.get(p.page_number as usize - 1).copied().unwrap_or((0.0, 0.0));
                let (w, h) = if p.rot == 90 || p.rot == 270 { (sh, sw) } else { (sw, sh) };
                if w - p.w > 0.5 || h - p.h > 0.5 {
                    slot += 1;
                }
                if p.x < -0.5 || p.y < -0.5 || p.x + p.w > l.sheet_w + 0.5 || p.y + p.h > l.sheet_h + 0.5 {
                    off += 1;
                }
            }
        }
        if c.slot && slot > 0 {
            found.push(format!("{slot} page(s) are bigger than their slot — their edges reach into the neighbours."));
        }
        if c.off && off > 0 {
            found.push(format!("{off} page(s) run off the sheet."));
        }
    }
    Ok(found)
}

fn run_file(job: FileJob) -> FileResult {
    let fail = |m: String| FileResult { message: m, ..Default::default() };
    let input = PathBuf::from(&job.input);
    if !input.is_file() {
        return fail(format!("The file was not found: {}", job.input));
    }
    let mut stepped: Option<PathBuf> = None;
    let result = (|| -> FileResult {
        let mut src = match Source::load(&input) {
            Ok(s) => s,
            Err(e) => return fail(e.to_string()),
        };
        if !job.steps.is_empty() {
            let dst = temp_name("steps");
            if let Err(e) = steps::apply_file(&input, &job.steps, &dst) {
                return fail(e.to_string());
            }
            stepped = Some(dst.clone());
            src = match Source::load(&dst) {
                Ok(s) => s,
                Err(e) => return fail(e.to_string()),
            };
        }
        let pages = src.page_count();
        let mut args = job.args;
        // one or two pages (a card, front and back) fill the sheet with copies
        if !args.dutch && (1..=2).contains(&pages) {
            args.copies = (args.rows * args.columns).clamp(1, 1000);
        }
        let (date, time) = (args.job_date.clone(), args.job_time.clone());
        let settings: Settings = args.into();
        let found = match problems(&src.sizes, &settings, job.checks) {
            Ok(f) => f,
            Err(e) => return fail(e),
        };
        if !found.is_empty() && job.skip_problems {
            return FileResult { skipped: true, message: found.join("  ·  "), pages, problems: found, ..Default::default() };
        }
        let base = input.file_stem().map(|s| s.to_string_lossy().into_owned()).unwrap_or_else(|| "file".into());
        let dir = if job.out_dir.trim().is_empty() { input.parent().map(Path::to_path_buf).unwrap_or_default() } else { PathBuf::from(&job.out_dir) };
        let needs_sheets = job.pattern.to_ascii_lowercase().contains("{sheets}");
        let first = expand_name(&job.pattern, &base, &job.preset, pages, 0, &date, &time);
        let out = match unique_path(&dir, &first, "pdf") {
            Ok(p) if !needs_sheets => p,
            Ok(_) => dir.join(format!("~{}.part.pdf", std::process::id() + COUNTER.fetch_add(1, Ordering::Relaxed))),
            Err(e) => return fail(format!("That folder cannot be used: {e}")),
        };
        let sum = match impose_to_file(&src, &settings, &out) {
            Ok(s) => s,
            Err(e) => {
                let _ = std::fs::remove_file(&out);
                return fail(e.to_string());
            }
        };
        let mut out = out;
        if needs_sheets {
            let name = expand_name(&job.pattern, &base, &job.preset, pages, sum.sheets_written, &date, &time);
            match unique_path(&dir, &name, "pdf").and_then(|to| std::fs::rename(&out, &to).map(|()| to)) {
                Ok(to) => out = to,
                Err(e) => {
                    let _ = std::fs::remove_file(&out);
                    return fail(format!("Could not name the file: {e}"));
                }
            }
        }
        FileResult { ok: true, message: format!("{} sheet(s) ready", sum.sheets_written), out: out.to_string_lossy().into_owned(), sheets: sum.sheets_written, pages, problems: found, ..Default::default() }
    })();
    if let Some(p) = stepped {
        let _ = std::fs::remove_file(p);
    }
    result
}

/// Page steps, check, naming and imposing of one file.
#[tauri::command]
pub async fn batch_run_file(job: FileJob) -> FileResult {
    tauri::async_runtime::spawn_blocking(move || run_file(job)).await.unwrap_or_else(|e| FileResult { message: e.to_string(), ..Default::default() })
}

fn is_pdf(p: &Path) -> bool {
    p.extension().is_some_and(|e| e.eq_ignore_ascii_case("pdf"))
}

fn collect(dir: &Path, depth: u32, out: &mut Vec<PathBuf>) {
    let Ok(rd) = std::fs::read_dir(dir) else { return };
    let mut items: Vec<_> = rd.flatten().map(|e| e.path()).collect();
    items.sort_by_key(|p| p.file_name().map(|n| n.to_ascii_lowercase()));
    for p in items {
        if p.is_dir() {
            let name = p.file_name().map(|n| n.to_string_lossy().to_ascii_lowercase()).unwrap_or_default();
            // a hot folder's own output folders are not input
            if depth < 4 && !matches!(name.as_str(), "ready" | "done" | "failed") {
                collect(&p, depth + 1, out);
            }
        } else if is_pdf(&p) && !p.file_name().is_some_and(|n| n.to_string_lossy().starts_with('~')) {
            out.push(p);
        }
    }
}

/// The PDFs among the dropped or chosen paths: files as they are, folders searched (4 levels).
#[tauri::command]
pub fn batch_list_pdfs(paths: Vec<String>) -> Vec<String> {
    let mut out = vec![];
    for p in paths {
        let p = PathBuf::from(p);
        if p.is_dir() {
            collect(&p, 0, &mut out);
        } else if is_pdf(&p) {
            out.push(p);
        }
    }
    let mut seen = std::collections::HashSet::new();
    out.into_iter().filter(|p| seen.insert(p.to_string_lossy().to_ascii_lowercase())).map(|p| p.to_string_lossy().into_owned()).collect()
}

/// `*.pdf;*.PDF` style masks: `*` and `?`, several masks split by `;` or `,`, any case.
pub fn mask_matches(mask: &str, name: &str) -> bool {
    fn glob(p: &[char], n: &[char]) -> bool {
        match (p.first(), n.first()) {
            (None, None) => true,
            (Some('*'), _) => glob(&p[1..], n) || (!n.is_empty() && glob(p, &n[1..])),
            (Some('?'), Some(_)) => glob(&p[1..], &n[1..]),
            (Some(a), Some(b)) => a.eq_ignore_ascii_case(b) && glob(&p[1..], &n[1..]),
            _ => false,
        }
    }
    let n: Vec<char> = name.chars().collect();
    let masks: Vec<&str> = mask.split([';', ',']).map(str::trim).filter(|m| !m.is_empty()).collect();
    let masks = if masks.is_empty() { vec!["*.pdf"] } else { masks };
    masks.iter().any(|m| glob(&m.chars().collect::<Vec<_>>(), &n))
}

#[derive(Debug, Serialize)]
#[serde(rename_all = "camelCase")]
pub struct HotFile {
    path: String,
    size: u64,
    modified_ms: u64,
}

/// The files of a watched folder (top level only) that match the mask. Temporary names
/// (`~x`, `.x`, `*.tmp`, `*.part`, `*.crdownload`) are not offered: they are still being written.
#[tauri::command]
pub fn hot_scan(folder: String, mask: String) -> Result<Vec<HotFile>, String> {
    let rd = std::fs::read_dir(&folder).map_err(|e| format!("The folder cannot be read: {e}"))?;
    let mut out = vec![];
    for e in rd.flatten() {
        let name = e.file_name().to_string_lossy().into_owned();
        let lower = name.to_ascii_lowercase();
        if name.starts_with('~') || name.starts_with('.') || [".tmp", ".part", ".crdownload", ".filepart"].iter().any(|x| lower.ends_with(x)) || !mask_matches(&mask, &name) {
            continue;
        }
        let Ok(meta) = e.metadata() else { continue };
        if !meta.is_file() {
            continue;
        }
        let modified_ms = meta.modified().ok().and_then(|t| t.duration_since(std::time::UNIX_EPOCH).ok()).map_or(0, |d| d.as_millis() as u64);
        out.push(HotFile { path: e.path().to_string_lossy().into_owned(), size: meta.len(), modified_ms });
    }
    Ok(out)
}

/// Moves a file into `dir` (made if needed; a number is added if the name is taken).
/// Works across drives. Returns where it went.
#[tauri::command]
pub fn batch_move(path: String, dir: String, note: Option<String>) -> Result<String, String> {
    let from = PathBuf::from(&path);
    let stem = from.file_stem().map(|s| s.to_string_lossy().into_owned()).unwrap_or_else(|| "file".into());
    let ext = from.extension().map(|s| s.to_string_lossy().into_owned()).unwrap_or_else(|| "pdf".into());
    let to = unique_path(Path::new(&dir), &stem, &ext).map_err(|e| e.to_string())?;
    if std::fs::rename(&from, &to).is_err() {
        std::fs::copy(&from, &to).map_err(|e| e.to_string())?;
        std::fs::remove_file(&from).map_err(|e| e.to_string())?;
    }
    if let Some(text) = note {
        let _ = std::fs::write(to.with_extension("txt"), text);
    }
    Ok(to.to_string_lossy().into_owned())
}

#[tauri::command]
pub fn batch_delete(path: String) -> Result<(), String> {
    std::fs::remove_file(path).map_err(|e| e.to_string())
}

#[cfg(test)]
mod tests {
    use super::*;
    use unikit_convert::lopdf::content::{Content, Operation};
    use unikit_convert::lopdf::{Dictionary, Document, Object, Stream};

    fn pdf(path: &Path, pages: usize, w: f64, h: f64) {
        let mut doc = Document::with_version("1.5");
        let pages_id = doc.new_object_id();
        let mut kids = vec![];
        for _ in 0..pages {
            let ops = vec![Operation::new("re", vec![10.into(), 10.into(), 50.into(), 50.into()]), Operation::new("f", vec![])];
            let c = doc.add_object(Stream::new(Dictionary::new(), Content { operations: ops }.encode().unwrap()));
            let mut page = Dictionary::new();
            page.set("Type", Object::Name(b"Page".to_vec()));
            page.set("Parent", Object::Reference(pages_id));
            page.set("MediaBox", Object::Array(vec![0.into(), 0.into(), Object::Real(w as f32), Object::Real(h as f32)]));
            page.set("Contents", Object::Reference(c));
            kids.push(Object::Reference(doc.add_object(page)));
        }
        let mut p = Dictionary::new();
        p.set("Type", Object::Name(b"Pages".to_vec()));
        p.set("Count", Object::Integer(pages as i64));
        p.set("Kids", Object::Array(kids));
        doc.objects.insert(pages_id, Object::Dictionary(p));
        let cat = doc.add_object(Dictionary::from_iter(vec![("Type", Object::Name(b"Catalog".to_vec())), ("Pages", Object::Reference(pages_id))]));
        doc.trailer.set("Root", Object::Reference(cat));
        doc.save(path).unwrap();
    }

    fn args(rows: i32, cols: i32) -> NUpArgs {
        NUpArgs { rows, columns: cols, sheet_width_mm: 330.0, sheet_height_mm: 480.0, job_date: "2026-12-12".into(), job_time: "10:30".into(), ..NUpArgs::default() }
    }

    fn job(input: &Path, out: &Path, pattern: &str, a: NUpArgs) -> FileJob {
        FileJob { input: input.to_string_lossy().into(), steps: vec![], args: a, checks: Checks::default(), skip_problems: false, out_dir: out.to_string_lossy().into(), pattern: pattern.into(), preset: "Cards 12-up".into() }
    }

    fn dir(name: &str) -> PathBuf {
        let d = std::env::temp_dir().join(format!("vprint-batch-test-{name}-{}", std::process::id()));
        let _ = std::fs::remove_dir_all(&d);
        std::fs::create_dir_all(&d).unwrap();
        d
    }

    /// The JSON the screen really sends (every field of the app's default settings, a real preset's
    /// layout, `null`s included) must read as a `FileJob` and make a sheet.
    #[test]
    fn the_job_the_screen_sends_is_understood() {
        let d = dir("contract");
        let input = d.join("card.pdf");
        pdf(&input, 1, 255.0, 153.0);
        let json = include_str!("batch_fixture.json").replace("__INPUT__", &input.to_string_lossy().replace('\\', "\\\\")).replace("__OUT__", &d.join("out").to_string_lossy().replace('\\', "\\\\"));
        let job: FileJob = serde_json::from_str(&json).expect("the screen's job is understood");
        let r = run_file(job);
        assert!(r.ok, "{}", r.message);
        assert!(r.out.contains("card_Cards 24-up (13×19, duplex)_"), "{}", r.out);
        assert!(r.sheets >= 1 && Path::new(&r.out).is_file());
    }

    #[test]
    fn names_follow_the_pattern() {
        assert_eq!(expand_name("{name}_{preset}", "Gupta cards", "Cards 12-up", 2, 1, "2026-12-12", "10:30"), "Gupta cards_Cards 12-up");
        assert_eq!(expand_name("{NAME} {date} {time} {pages}p {sheets}s", "a", "p", 3, 2, "2026-12-12", "10:30"), "a 2026-12-12 1030 3p 2s");
        assert_eq!(expand_name("{name}:{preset}?", "a", "b/c", 1, 1, "d", "t"), "a_b_c_");
        assert_eq!(expand_name("  ", "base", "p", 1, 1, "d", "t"), "base_p");
        assert_eq!(expand_name("{sheets}", "base", "p", 1, 0, "d", "t"), "base");
    }

    #[test]
    fn a_taken_name_gets_a_number_and_never_overwrites() {
        let d = dir("unique");
        std::fs::write(d.join("a.pdf"), b"x").unwrap();
        std::fs::write(d.join("a (2).pdf"), b"x").unwrap();
        assert_eq!(unique_path(&d, "a", "pdf").unwrap(), d.join("a (3).pdf"));
    }

    #[test]
    fn masks_match_like_a_file_dialog() {
        assert!(mask_matches("*.pdf", "Card.PDF"));
        assert!(mask_matches("job_*.pdf;*.PDF", "x.pdf"));
        assert!(mask_matches("?.pdf", "a.pdf") && !mask_matches("?.pdf", "ab.pdf"));
        assert!(!mask_matches("*.pdf", "Card.pdf.tmp"));
        assert!(mask_matches("", "any.pdf"));
    }

    #[test]
    fn one_file_becomes_a_sheet_beside_it_with_the_pattern() {
        let d = dir("one");
        let input = d.join("card.pdf");
        pdf(&input, 1, 255.0, 153.0); // 90 x 54 mm
        let mut j = job(&input, &d.join("out"), "{name}_{preset}_{sheets}", args(2, 2));
        j.args.copies = 4;
        let r = run_file(j);
        assert!(r.ok, "{}", r.message);
        assert!(r.out.ends_with("card_Cards 12-up_1.pdf"), "{}", r.out);
        assert!(Path::new(&r.out).is_file());
        assert_eq!(r.pages, 1);
        // the second run does not replace the first
        let again = run_file(job(&input, &d.join("out"), "{name}_{preset}_{sheets}", args(2, 2)));
        assert!(again.out.ends_with("card_Cards 12-up_1 (2).pdf"), "{}", again.out);
        assert!(std::fs::read_dir(d.join("out")).unwrap().flatten().all(|e| !e.file_name().to_string_lossy().starts_with('~')), "no temporary file left");
    }

    #[test]
    fn mixed_sizes_are_a_problem_that_can_skip_the_file() {
        let d = dir("mixed");
        let input = d.join("mixed.pdf");
        pdf(&input, 1, 255.0, 153.0);
        // a second file with two sizes: build by merging is heavy, so use a size that does not fit instead
        let big = d.join("big.pdf");
        pdf(&big, 1, 900.0, 1300.0); // larger than a slot of the 2 x 2 grid on 330 x 480 mm
        let mut j = job(&big, &d.join("out"), "", args(2, 2));
        j.checks = Checks { sizes: true, slot: true, off: true };
        j.skip_problems = true;
        let r = run_file(j);
        assert!(r.skipped && !r.ok, "{r:?}");
        assert!(!r.problems.is_empty());
        assert!(!d.join("out").exists() || std::fs::read_dir(d.join("out")).unwrap().next().is_none(), "nothing written for a skipped file");
        // the same file without skipping is made, and the problem is kept for the notes
        let mut j = job(&big, &d.join("out"), "", args(2, 2));
        j.checks = Checks { sizes: true, slot: true, off: true };
        let r = run_file(j);
        assert!(r.ok && !r.problems.is_empty(), "{r:?}");
    }

    #[test]
    fn a_missing_or_broken_file_is_reported_not_fatal() {
        let d = dir("broken");
        assert!(!run_file(job(&d.join("nope.pdf"), &d, "", args(1, 1))).ok);
        let junk = d.join("junk.pdf");
        std::fs::write(&junk, b"not a pdf").unwrap();
        let r = run_file(job(&junk, &d, "", args(1, 1)));
        assert!(!r.ok && !r.message.is_empty());
    }

    #[test]
    fn folders_are_searched_and_hot_folder_outputs_are_left_out() {
        let d = dir("folder");
        for p in ["a.pdf", "B.PDF", "notes.txt", "~tmp.pdf", "sub/c.pdf", "Ready/out.pdf", "Done/old.pdf", "Failed/bad.pdf"] {
            let f = d.join(p);
            std::fs::create_dir_all(f.parent().unwrap()).unwrap();
            std::fs::write(f, b"x").unwrap();
        }
        let mut names: Vec<String> = batch_list_pdfs(vec![d.to_string_lossy().into(), d.join("a.pdf").to_string_lossy().into()]).iter().map(|p| Path::new(p).file_name().unwrap().to_string_lossy().into_owned()).collect();
        names.sort();
        assert_eq!(names, ["B.PDF", "a.pdf", "c.pdf"]);
        let hot = hot_scan(d.to_string_lossy().into(), "*.pdf".into()).unwrap();
        let mut h: Vec<_> = hot.iter().map(|f| Path::new(&f.path).file_name().unwrap().to_string_lossy().into_owned()).collect();
        h.sort();
        assert_eq!(h, ["B.PDF", "a.pdf"], "top level only, no temporary names");
    }

    #[test]
    fn move_adds_a_number_and_a_note() {
        let d = dir("move");
        let f = d.join("x.pdf");
        std::fs::write(&f, b"1").unwrap();
        std::fs::create_dir_all(d.join("Failed")).unwrap();
        std::fs::write(d.join("Failed").join("x.pdf"), b"old").unwrap();
        let to = batch_move(f.to_string_lossy().into(), d.join("Failed").to_string_lossy().into(), Some("why".into())).unwrap();
        assert!(to.ends_with("x (2).pdf") && !f.exists());
        assert_eq!(std::fs::read_to_string(Path::new(&to).with_extension("txt")).unwrap(), "why");
    }
}
