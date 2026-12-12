mod batch;
mod curves;
mod estimate;
mod editor;
mod update;

use serde::{Deserialize, Serialize};
use unikit_core::{Category, Registry};
use unikit_pdf::impose::render::{Source, impose_to_file};
use unikit_pdf::impose::steps::{self, PageStep};
use unikit_pdf::impose::{
    LayoutMode, Placement, ScaleMode, Settings, count_sheets, fill_sheet, layout_sheet,
    percent_used, sheet_geometry,
};

/// Build the registry of every category and tool known to the app.
fn build_registry() -> Registry {
    let mut registry = Registry::new();
    unikit_pdf::register(&mut registry);
    registry
}

/// Called by the UI to build its category list.
/// Press Check: reads a PDF the way a RIP would and says what is not press-ready.
#[tauri::command]
async fn press_check(path: String, tac: f64) -> Result<unikit_pdf::impose::press::Report, String> {
    tauri::async_runtime::spawn_blocking(move || unikit_pdf::impose::press::analyse(std::path::Path::new(&path), tac).map_err(|e| e.to_string()))
        .await
        .map_err(|e| e.to_string())?
}

/// Press Check repairs (black text on K, mirrored bleed) — written to a new file, never over the original.
#[tauri::command]
async fn press_fix(path: String, output_path: String, opts: unikit_pdf::impose::press::FixOpts) -> Result<unikit_pdf::impose::press::FixOutcome, String> {
    if path == output_path {
        return Err("Save the repaired file under a new name — the original is never overwritten.".into());
    }
    tauri::async_runtime::spawn_blocking(move || unikit_pdf::impose::press::fix(std::path::Path::new(&path), std::path::Path::new(&output_path), &opts).map_err(|e| e.to_string()))
        .await
        .map_err(|e| e.to_string())?
}

/* ───────── Die Cut Studio ───────── */

/// The template library: every template with its categories and whether Vprint builds it yet.
#[tauri::command]
fn diecut_catalog() -> Result<serde_json::Value, String> {
    serde_json::from_str(unikit_diecut::catalog_json()).map_err(|e| e.to_string())
}

/// One template's parameters (lengths in mm), defaults and limits.
#[tauri::command]
fn diecut_template(id: String) -> Result<unikit_diecut::TemplateInfo, String> {
    unikit_diecut::template_info(&id).map_err(|e| e.to_string())
}

/// Builds the dieline for the given values.
#[tauri::command]
fn diecut_generate(id: String, values: unikit_diecut::Values) -> Result<unikit_diecut::Generated, String> {
    unikit_diecut::generate(&id, &values).map_err(|e| e.to_string())
}

/// Exports one dieline at 1:1 (`format` = svg | pdf | dxf).
#[tauri::command]
async fn diecut_export(id: String, values: unikit_diecut::Values, format: String, path: String, opts: unikit_diecut::export::ExportOpts) -> Result<Vec<String>, String> {
    tauri::async_runtime::spawn_blocking(move || {
        let d = unikit_diecut::generate(&id, &values).map_err(|e| e.to_string())?.dieline;
        unikit_diecut::export::write(&[d], &format, std::path::Path::new(&path), &opts).map_err(|e| e.to_string())
    })
    .await
    .map_err(|e| e.to_string())?
}

#[derive(Serialize)]
struct GangOut {
    plan: unikit_diecut::sheet::Plan,
    sheets: Vec<unikit_diecut::Dieline>,
}

/// Packs the gang sheet and returns every sheet composed, for the preview.
#[tauri::command]
async fn diecut_gang(items: Vec<unikit_diecut::sheet::SheetItem>, opts: unikit_diecut::sheet::SheetOpts) -> Result<GangOut, String> {
    tauri::async_runtime::spawn_blocking(move || {
        let (plan, dls) = unikit_diecut::sheet::build(&items, &opts).map_err(|e| e.to_string())?;
        let sheets = plan.sheets.iter().map(|s| unikit_diecut::sheet::compose(s, &dls, &opts)).collect();
        Ok(GangOut { plan, sheets })
    })
    .await
    .map_err(|e| e.to_string())?
}

/// Exports every sheet of the gang (PDF: one page per sheet).
#[tauri::command]
async fn diecut_gang_export(items: Vec<unikit_diecut::sheet::SheetItem>, opts: unikit_diecut::sheet::SheetOpts, format: String, path: String) -> Result<Vec<String>, String> {
    tauri::async_runtime::spawn_blocking(move || {
        let (plan, dls) = unikit_diecut::sheet::build(&items, &opts).map_err(|e| e.to_string())?;
        let sheets: Vec<_> = plan.sheets.iter().map(|s| unikit_diecut::sheet::compose(s, &dls, &opts)).collect();
        // crop marks are guide lines, which a normal export leaves out
        let layers = if opts.crop_marks { unikit_diecut::Kind::ALL.to_vec() } else { vec![] };
        let eo = unikit_diecut::export::ExportOpts { layers, margin: 0.0, dims: false };
        unikit_diecut::export::write(&sheets, &format, std::path::Path::new(&path), &eo).map_err(|e| e.to_string())
    })
    .await
    .map_err(|e| e.to_string())?
}

/// Saves the 3D mockup picture (PNG bytes from the preview canvas).
#[tauri::command]
fn diecut_save_png(path: String, data: Vec<u8>) -> Result<(), String> {
    if !path.to_lowercase().ends_with(".png") || !data.starts_with(b"\x89PNG") {
        return Err("Only a PNG picture can be saved here.".into());
    }
    std::fs::write(&path, data).map_err(|e| e.to_string())
}

#[tauri::command]
fn diecut_project_save(path: String, project: unikit_diecut::project::Project) -> Result<(), String> {
    unikit_diecut::project::save(std::path::Path::new(&path), &project).map_err(|e| e.to_string())
}

#[tauri::command]
fn diecut_project_open(path: String) -> Result<unikit_diecut::project::Project, String> {
    unikit_diecut::project::load(std::path::Path::new(&path)).map_err(|e| e.to_string())
}

/// Opens a GitHub page in the user's browser (used by About › Check for Updates and Help › Report a problem).
#[tauri::command]
fn open_url(url: String) -> Result<(), String> {
    // only the project's own pages and the homes of the parts it is built on
    if !["https://github.com/", "https://pdfium.googlesource.com/"].iter().any(|p| url.starts_with(p)) {
        return Err("That link cannot be opened from here.".into());
    }
    #[cfg(windows)]
    let r = std::process::Command::new("rundll32").args(["url.dll,FileProtocolHandler", &url]).spawn();
    #[cfg(target_os = "macos")]
    let r = std::process::Command::new("open").arg(&url).spawn();
    #[cfg(all(unix, not(target_os = "macos")))]
    let r = std::process::Command::new("xdg-open").arg(&url).spawn();
    r.map(|_| ()).map_err(|e| format!("Could not open the browser: {e}"))
}

#[tauri::command]
fn list_categories() -> Vec<Category> {
    build_registry().categories().to_vec()
}

/// The settings the UI sends (all lengths in mm; the UI converts from the
/// unit the user picked, like the original's `Units.ToMm`).
#[derive(Debug, Clone, Deserialize)]
#[serde(rename_all = "camelCase", default)]
struct NUpArgs {
    cut_stack: bool,
    dutch: bool,
    gang_back_rotate: bool,
    gang: bool,
    gang_qty: Vec<i32>,
    gang_auto: bool,
    booklet: bool,
    booklet_up: i32,
    perfect_bound: bool,
    sheets_per_signature: i32,
    even_signatures: bool,
    collating_marks: bool,
    booklet_print_as: u8,
    right_to_left: bool,
    blanks_in_middle: bool,
    creep_mode: u8,
    creep_mm: f64,
    creep_total_mm: f64,
    book_page_mode: u8,
    book_page_w_mm: f64,
    book_page_h_mm: f64,
    book_keep_ratio: bool,
    cut_flow: String,
    cut_right_to_left: bool,
    cut_bottom_to_top: bool,
    sheet_width_mm: f64,
    sheet_height_mm: f64,
    landscape: bool,
    rows: i32,
    columns: i32,
    gap_mm: f64,
    gap_y_mm: Option<f64>,
    margin_mm: f64,
    side_margins: bool,
    margin_top_mm: f64,
    margin_bottom_mm: f64,
    margin_left_mm: f64,
    margin_right_mm: f64,
    rotate_pages: bool,
    copies: i32,
    duplex: bool,
    tumble_back: bool,
    sheet_order: u8,
    /// 0 centred, 1 top left, 2 trim to pages
    placement: u8,
    block_turn: i32,
    gap_list: String,
    flip_rule: String,
    shuffle_rule: String,
    layout_copies_x: i32,
    layout_copies_y: i32,
    press_x_mm: f64,
    press_y_mm: f64,
    press_rot_deg: f64,
    press_target: u8,
    marks: Vec<unikit_pdf::impose::marks::MarkSpec>,
    job_name: String,
    job_date: String,
    job_time: String,
    resize_mm: Option<(f64, f64)>,
    die_marks: bool,
}

impl Default for NUpArgs {
    fn default() -> Self {
        let d = Settings::default();
        NUpArgs {
            cut_stack: false,
            dutch: false,
            gang_back_rotate: false,
            gang: false,
            gang_qty: Vec::new(),
            gang_auto: false,
            booklet: false,
            booklet_up: 2,
            perfect_bound: false,
            sheets_per_signature: 1,
            even_signatures: true,
            collating_marks: true,
            booklet_print_as: 0,
            right_to_left: false,
            blanks_in_middle: false,
            creep_mode: 0,
            creep_mm: 0.0,
            creep_total_mm: 0.0,
            book_page_mode: 0,
            book_page_w_mm: 0.0,
            book_page_h_mm: 0.0,
            book_keep_ratio: true,
            cut_flow: "DRW".into(),
            cut_right_to_left: false,
            cut_bottom_to_top: false,
            sheet_width_mm: d.sheet_width_mm,
            sheet_height_mm: d.sheet_height_mm,
            landscape: false,
            rows: 1,
            columns: 1,
            gap_mm: 0.0,
            gap_y_mm: None,
            margin_mm: 0.0,
            side_margins: false,
            margin_top_mm: 0.0,
            margin_bottom_mm: 0.0,
            margin_left_mm: 0.0,
            margin_right_mm: 0.0,
            rotate_pages: false,
            copies: 1,
            duplex: false,
            tumble_back: false,
            sheet_order: 0,
            placement: 0,
            block_turn: 0,
            gap_list: String::new(),
            flip_rule: String::new(),
            shuffle_rule: String::new(),
            layout_copies_x: 1,
            layout_copies_y: 1,
            press_x_mm: 0.0,
            press_y_mm: 0.0,
            press_rot_deg: 0.0,
            press_target: 0,
            marks: Vec::new(),
            job_name: String::new(),
            job_date: String::new(),
            job_time: String::new(),
            resize_mm: None,
            die_marks: false,
        }
    }
}

impl From<NUpArgs> for Settings {
    fn from(a: NUpArgs) -> Self {
        Settings {
            gang_qty: a.gang_qty,
            gang_auto: a.gang_auto,
            gang_back_rotate: a.gang_back_rotate,
            layout_mode: if a.dutch {
                LayoutMode::Dutch
            } else if a.gang {
                LayoutMode::GangUp
            } else if a.booklet {
                LayoutMode::SaddleStitch
            } else if a.cut_stack {
                LayoutMode::CutStack
            } else {
                LayoutMode::NUp
            },
            booklet_up: a.booklet_up,
            perfect_bound: a.perfect_bound,
            sheets_per_signature: a.sheets_per_signature,
            even_signatures: a.even_signatures,
            collating_marks: a.collating_marks,
            booklet_print_as: a.booklet_print_as,
            right_to_left: a.right_to_left,
            blanks_in_middle: a.blanks_in_middle,
            creep_mode: a.creep_mode,
            creep_mm: a.creep_mm,
            creep_total_mm: a.creep_total_mm,
            book_page_mode: a.book_page_mode,
            book_page_mm: (a.book_page_mode == 2 && a.book_page_w_mm > 0.0 && a.book_page_h_mm > 0.0).then_some((a.book_page_w_mm, a.book_page_h_mm)),
            book_keep_ratio: a.book_keep_ratio,
            cut_flow: a.cut_flow,
            cut_right_to_left: a.cut_right_to_left,
            cut_bottom_to_top: a.cut_bottom_to_top,
            sheet_width_mm: a.sheet_width_mm,
            sheet_height_mm: a.sheet_height_mm,
            landscape: a.landscape,
            rows: a.rows,
            columns: a.columns,
            gap_mm: a.gap_mm,
            gap_y_mm: a.gap_y_mm,
            margin_mm: a.margin_mm,
            side_margins: a.side_margins,
            margin_top_mm: a.margin_top_mm,
            margin_bottom_mm: a.margin_bottom_mm,
            margin_left_mm: a.margin_left_mm,
            margin_right_mm: a.margin_right_mm,
            scale_mode: ScaleMode::ActualSize,
            rotate_pages: a.rotate_pages,
            copies: a.copies,
            duplex: a.duplex,
            tumble_back: a.tumble_back,
            sheet_order: a.sheet_order,
            placement: match a.placement {
                1 => Placement::TopLeft,
                2 => Placement::TrimToPages,
                _ => Placement::Centred,
            },
            block_turn: a.block_turn,
            gap_list: a.gap_list,
            flip_rule: a.flip_rule,
            shuffle_rule: a.shuffle_rule,
            layout_copies_x: a.layout_copies_x,
            layout_copies_y: a.layout_copies_y,
            press_x_mm: a.press_x_mm,
            press_y_mm: a.press_y_mm,
            press_rot_deg: a.press_rot_deg,
            press_target: a.press_target,
            marks: a.marks,
            job_name: a.job_name,
            job_date: a.job_date,
            job_time: a.job_time,
            resize_mm: a.resize_mm,
            die_marks: a.die_marks,
            ..Settings::default()
        }
    }
}

#[derive(Debug, Serialize)]
#[serde(rename_all = "camelCase")]
struct SourceInfoDto {
    page_count: usize,
    /// Each page's (width, height) in points, /Rotate applied.
    sizes_pt: Vec<(f64, f64)>,
}

/// Called the moment a source PDF is chosen.
#[tauri::command]
fn inspect_pdf(path: String) -> Result<SourceInfoDto, String> {
    let src = Source::load(std::path::Path::new(&path)).map_err(|e| e.to_string())?;
    Ok(SourceInfoDto { page_count: src.page_count(), sizes_pt: src.sizes })
}

#[derive(Debug, Serialize)]
#[serde(rename_all = "camelCase")]
struct VdpCols {
    columns: Vec<String>,
    rows: usize,
    sheets: Vec<String>,
}

/// Columns, row count and (Excel) sheet names of a data file.
#[tauri::command]
fn vdp_columns(path: String, sheet: Option<String>) -> Result<VdpCols, String> {
    let (columns, rows, sheets) = unikit_pdf::impose::vdp::data_columns(&path, sheet.as_deref().unwrap_or("")).map_err(|e| e.to_string())?;
    Ok(VdpCols { columns, rows, sheets })
}

/// Installed font families for the VDP font list.
#[tauri::command]
async fn vdp_fonts() -> Vec<String> {
    tauri::async_runtime::spawn_blocking(unikit_pdf::impose::vdp::font_families).await.unwrap_or_default()
}

/// How many pictures a photo folder holds.
#[tauri::command]
fn vdp_photos(dir: String) -> usize {
    unikit_pdf::impose::vdp::photo_count(&dir)
}

/// Saves a VDP job file (.svdp — JSON) the next lot opens from.
#[tauri::command]
fn vdp_save_job(path: String, json: String) -> Result<(), String> {
    std::fs::write(&path, json).map_err(|e| e.to_string())
}

#[tauri::command]
fn vdp_open_job(path: String) -> Result<String, String> {
    std::fs::read_to_string(&path).map_err(|e| e.to_string())
}

#[tauri::command]
fn vdp_count(job: unikit_pdf::impose::vdp::Job) -> Result<usize, String> {
    unikit_pdf::impose::vdp::record_count(&job).map_err(|e| e.to_string())
}

/// One record (front, and back if duplex; the whole sheet on a sheet job) as a working PDF for the live preview.
#[tauri::command]
async fn vdp_preview(job: unikit_pdf::impose::vdp::Job, index: usize) -> Result<GangDoc, String> {
    tauri::async_runtime::spawn_blocking(move || {
        let (mut doc, _, _) = unikit_pdf::impose::vdp::build(&job, Some(index)).map_err(|e| e.to_string())?;
        let stamp = std::time::SystemTime::now().duration_since(std::time::UNIX_EPOCH).map(|d| d.as_millis()).unwrap_or(0);
        let out = std::env::temp_dir().join(format!("vprint_vdp_{stamp}.pdf"));
        doc.save(&out).map_err(|e| e.to_string())?;
        let src = Source::load(&out).map_err(|e| e.to_string())?;
        Ok(GangDoc { path: out.to_string_lossy().into_owned(), page_count: src.page_count(), sizes_pt: src.sizes })
    })
    .await
    .map_err(|e| e.to_string())?
}

#[derive(Debug, Serialize)]
#[serde(rename_all = "camelCase")]
struct PlateDoc {
    path: String,
    page_count: usize,
    sizes_pt: Vec<(f64, f64)>,
    waste: f64,
    pieces: usize,
    result: unikit_pdf::impose::plate::PlateResult,
}

#[derive(Debug, Serialize)]
#[serde(rename_all = "camelCase")]
struct PlateCatalog {
    presses: Vec<(String, f64, f64, f64)>,
    papers: Vec<(String, f64, f64)>,
}

/// Presses and paper sizes for the Plate panel.
#[tauri::command]
fn plate_catalog() -> PlateCatalog {
    use unikit_pdf::impose::plate::{PAPERS, PRESSES};
    PlateCatalog {
        presses: PRESSES.iter().map(|&(n, w, h, g)| (n.to_string(), w, h, g)).collect(),
        papers: PAPERS.iter().map(|&(n, w, h)| (n.to_string(), w, h)).collect(),
    }
}

/// The plate as it will print (front plate, or back plate), for the live preview.
#[tauri::command]
fn plate_preview(job: unikit_pdf::impose::plate::Job) -> Result<PlateDoc, String> {
    use unikit_pdf::impose::plate;
    let result = plate::compute(&job);
    let stamp = std::time::SystemTime::now().duration_since(std::time::UNIX_EPOCH).map(|d| d.as_millis()).unwrap_or(0);
    let out = std::env::temp_dir().join(format!("vprint_plate_{stamp}.pdf"));
    let built = plate::build(&job, &result, &out, true).map_err(|e| e.to_string())?;
    Ok(PlateDoc { path: out.to_string_lossy().into_owned(), page_count: built.pages, sizes_pt: vec![(built.canvas_w, built.canvas_h)], waste: result.waste_fraction(), pieces: result.pieces(), result })
}

/// Writes the plate PDF (one page, or front + back for sheetwise); returns the page count.
#[tauri::command]
fn plate_export(job: unikit_pdf::impose::plate::Job, output_path: String) -> Result<usize, String> {
    use unikit_pdf::impose::plate;
    let result = plate::compute(&job);
    if result.pieces() == 0 {
        return Err("Nothing fits on the plate - a bigger sheet, fewer copies, or let the jobs turn.".into());
    }
    plate::build(&job, &result, std::path::Path::new(&output_path), false).map(|b| b.pages).map_err(|e| e.to_string())
}

#[derive(Debug, Serialize)]
#[serde(rename_all = "camelCase")]
struct VdpOut {
    records: usize,
    pages: usize,
    report: unikit_pdf::impose::vdp::Report,
}

/// Writes the finished PDF.
#[tauri::command]
async fn vdp_export(job: unikit_pdf::impose::vdp::Job, output_path: String) -> Result<VdpOut, String> {
    tauri::async_runtime::spawn_blocking(move || {
        let (mut doc, records, report) = unikit_pdf::impose::vdp::build(&job, None).map_err(|e| e.to_string())?;
        let pages = doc.get_pages().len();
        doc.save(&output_path).map_err(|e| e.to_string())?;
        Ok(VdpOut { records, pages, report })
    })
    .await
    .map_err(|e| e.to_string())?
}

/// Pre-flight over every record, no PDF written.
#[tauri::command]
async fn vdp_check(job: unikit_pdf::impose::vdp::Job) -> Result<VdpOut, String> {
    tauri::async_runtime::spawn_blocking(move || {
        let (records, report) = unikit_pdf::impose::vdp::check(&job).map_err(|e| e.to_string())?;
        Ok(VdpOut { records, pages: 0, report })
    })
    .await
    .map_err(|e| e.to_string())?
}

/// Is the PDF engine of the Editor installed?
#[tauri::command]
fn editor_status() -> serde_json::Value {
    let p = editor::find_exe();
    serde_json::json!({ "available": p.is_some(), "path": p.map(|p| p.to_string_lossy().into_owned()) })
}

/// Runs one PdfCraft tool (see `pdfcraft-cli tools`). Off the UI thread: some take a while.
#[tauri::command]
async fn editor_call(tool: String, args: serde_json::Value) -> Result<serde_json::Value, String> {
    tauri::async_runtime::spawn_blocking(move || editor::call(&tool, args)).await.map_err(|e| e.to_string())?
}

/// Page count of a PDF (PDF Tools file list).
#[tauri::command]
fn pdftools_count(path: String) -> Result<usize, String> {
    unikit_pdf::impose::pdftools::count_pages(&path).map_err(|e| e.to_string())
}

#[derive(Debug, Serialize)]
#[serde(rename_all = "camelCase")]
struct PdfToolsPlan {
    pages: usize,
    parts: usize,
    /// first 600 output pages: [file, page, extra turn, blank]
    picks: Vec<(usize, usize, i32, bool)>,
}

/// How many pages (and parts) a PDF Tools job will write, or why it cannot.
#[tauri::command]
fn pdftools_plan(job: unikit_pdf::impose::pdftools::Job) -> Result<PdfToolsPlan, String> {
    let (pages, parts, plan) = unikit_pdf::impose::pdftools::preview(&job).map_err(|e| e.to_string())?;
    let picks = plan.iter().take(600).map(|p| (p.file, p.page, p.rotate, p.blank)).collect();
    Ok(PdfToolsPlan { pages, parts, picks })
}

#[tauri::command]
async fn pdftools_run(job: unikit_pdf::impose::pdftools::Job, output_path: String) -> Result<unikit_pdf::impose::pdftools::Outcome, String> {
    tauri::async_runtime::spawn_blocking(move || unikit_pdf::impose::pdftools::run(&job, std::path::Path::new(&output_path)).map_err(|e| e.to_string()))
        .await
        .map_err(|e| e.to_string())?
}

/// Side Binding: bind every page of `path` (strip on the binding side) into a working file.
#[tauri::command]
fn sidebind_make(path: String, settings: unikit_pdf::impose::sidebind::SideBindSettings) -> Result<GangDoc, String> {
    let src = Source::load(std::path::Path::new(&path)).map_err(|e| e.to_string())?;
    let stamp = std::time::SystemTime::now().duration_since(std::time::UNIX_EPOCH).map(|d| d.as_millis()).unwrap_or(0);
    let out = std::env::temp_dir().join(format!("unikit_sidebind_{stamp}.pdf"));
    unikit_pdf::impose::sidebind::bind_to_file(&src, &settings, &out).map_err(|e| e.to_string())?;
    let bound = Source::load(&out).map_err(|e| e.to_string())?;
    Ok(GangDoc { path: out.to_string_lossy().into_owned(), page_count: bound.page_count(), sizes_pt: bound.sizes })
}

#[tauri::command]
fn save_copy(from: String, to: String) -> Result<(), String> {
    std::fs::copy(from, to).map(|_| ()).map_err(|e| e.to_string())
}

#[derive(Debug, Serialize)]
#[serde(rename_all = "camelCase")]
struct GangDoc {
    path: String,
    page_count: usize,
    sizes_pt: Vec<(f64, f64)>,
}

/// Joins the first page of each design PDF into one working file (page n =
/// design n); the sheet is then built from that file like any other job.
#[tauri::command]
fn gang_merge(paths: Vec<String>) -> Result<GangDoc, String> {
    let list: Vec<std::path::PathBuf> = paths.iter().map(std::path::PathBuf::from).collect();
    let stamp = std::time::SystemTime::now().duration_since(std::time::UNIX_EPOCH).map(|d| d.as_millis()).unwrap_or(0);
    let out = std::env::temp_dir().join(format!("unikit_gang_{stamp}.pdf"));
    unikit_pdf::impose::gang::merge_first_pages(&list, &out).map_err(|e| e.to_string())?;
    let src = Source::load(&out).map_err(|e| e.to_string())?;
    Ok(GangDoc { path: out.to_string_lossy().into_owned(), page_count: src.page_count(), sizes_pt: src.sizes })
}

#[derive(Debug, Serialize)]
#[serde(rename_all = "camelCase")]
struct SummaryDto {
    sheet_count: usize,
    per_sheet: usize,
    percent_used: Option<i32>,
    sheet_width_pt: f64,
    sheet_height_pt: f64,
    error: Option<String>,
    booklet: Option<unikit_pdf::impose::booklet::Summary>,
    booklet_warning: Option<String>,
    /// Fill-the-sheet page size (mm) upright / with the sheet turned.
    book_fit_mm: Option<(f64, f64)>,
    book_fit_turned_mm: Option<(f64, f64)>,
    gang: Option<unikit_pdf::impose::gang::Summary>,
    dutch_capacity: Option<usize>,
}

/// Everything the status bar and sheet navigator need; never fails (an
/// impossible layout is reported in `error`).
#[tauri::command]
fn nup_summary(sizes_pt: Vec<(f64, f64)>, args: NUpArgs) -> SummaryDto {
    let s: Settings = args.into();
    let first = sizes_pt.first().copied().unwrap_or((0.0, 0.0));
    match sheet_geometry(first.0, first.1, &s) {
        Ok(g) => SummaryDto {
            sheet_count: count_sheets(sizes_pt.len(), &s, g.per_sheet),
            per_sheet: g.per_sheet,
            percent_used: percent_used(first.0, first.1, &s, g.per_sheet),
            sheet_width_pt: g.sheet_w,
            sheet_height_pt: g.sheet_h,
            error: None,
            booklet: (s.layout_mode == LayoutMode::SaddleStitch).then(|| unikit_pdf::impose::booklet::summary(sizes_pt.len(), &s)),
            booklet_warning: unikit_pdf::impose::booklet_fit_warning(first.0, first.1, &s),
            book_fit_mm: (s.layout_mode == LayoutMode::SaddleStitch).then(|| unikit_pdf::impose::fit_book_page(first.0, first.1, &s, false)),
            book_fit_turned_mm: (s.layout_mode == LayoutMode::SaddleStitch).then(|| unikit_pdf::impose::fit_book_page(first.0, first.1, &s, true)),
            dutch_capacity: (s.layout_mode == LayoutMode::Dutch).then(|| unikit_pdf::impose::dutch::arrange(first.0, first.1, &s).0.len()),
            gang: (s.layout_mode == LayoutMode::GangUp).then(|| unikit_pdf::impose::gang::summary(&sizes_pt, &s)),
        },
        Err(e) => SummaryDto {
            sheet_count: 0,
            per_sheet: 0,
            percent_used: None,
            sheet_width_pt: 0.0,
            sheet_height_pt: 0.0,
            error: Some(e.to_string()),
            booklet: None,
            booklet_warning: None,
            book_fit_mm: None,
            book_fit_turned_mm: None,
            gang: None,
            dutch_capacity: None,
        },
    }
}

#[derive(Debug, Serialize)]
#[serde(rename_all = "camelCase")]
struct PlacedDto {
    page: u32,
    x: f64,
    y: f64,
    w: f64,
    h: f64,
    rot: i32,
    fine: f64,
}

#[derive(Debug, Serialize)]
#[serde(rename_all = "camelCase")]
struct SheetDto {
    sheet_width_pt: f64,
    sheet_height_pt: f64,
    pages: Vec<PlacedDto>,
    marks: Vec<unikit_pdf::impose::marks::MarkOp>,
    shift: (f64, f64, f64),
}

/// One sheet's placed pages, for the live preview.
#[tauri::command]
fn nup_sheet(sizes_pt: Vec<(f64, f64)>, args: NUpArgs, sheet_index: usize) -> Result<SheetDto, String> {
    let s: Settings = args.into();
    let l = layout_sheet(&sizes_pt, &s, sheet_index).map_err(|e| e.to_string())?;
    Ok(SheetDto {
        sheet_width_pt: l.sheet_w,
        sheet_height_pt: l.sheet_h,
        pages: l
            .pages
            .iter()
            .map(|p| PlacedDto { page: p.page_number, x: p.x, y: p.y, w: p.w, h: p.h, rot: p.rot, fine: p.fine })
            .collect(),
        marks: l.marks.clone(),
        shift: l.shift,
    })
}

#[derive(Debug, Serialize)]
#[serde(rename_all = "camelCase")]
struct FillDto {
    rows: i32,
    columns: i32,
    rotated: bool,
    count: i32,
}

/// "Fill sheet — best fit".
#[tauri::command]
fn nup_fill(sizes_pt: Vec<(f64, f64)>, args: NUpArgs) -> Option<FillDto> {
    let s: Settings = args.into();
    let first = sizes_pt.first().copied()?;
    fill_sheet(first.0, first.1, &s).map(|r| FillDto {
        rows: r.rows,
        columns: r.columns,
        rotated: r.rotated,
        count: r.count,
    })
}

#[derive(Debug, Serialize)]
#[serde(rename_all = "camelCase")]
struct NUpResult {
    source_pages: usize,
    sheets_written: usize,
    per_sheet: usize,
}

#[tauri::command]
fn impose_nup(input_path: String, output_path: String, args: NUpArgs) -> Result<NUpResult, String> {
    let src = Source::load(std::path::Path::new(&input_path)).map_err(|e| e.to_string())?;
    let s: Settings = args.into();
    impose_to_file(&src, &s, std::path::Path::new(&output_path))
        .map(|r| NUpResult {
            source_pages: r.source_pages,
            sheets_written: r.sheets_written,
            per_sheet: r.per_sheet,
        })
        .map_err(|e| e.to_string())
}

#[derive(Debug, Serialize)]
#[serde(rename_all = "camelCase")]
struct SteppedDto {
    path: String,
    page_count: usize,
    sizes_pt: Vec<(f64, f64)>,
}

/// Runs the page steps on a copy of the file and returns the copy's path.
#[tauri::command]
fn apply_steps(path: String, steps: Vec<PageStep>) -> Result<SteppedDto, String> {
    let dst = std::env::temp_dir().join(format!("unikit-steps-{}.pdf", std::process::id()));
    steps::apply_file(std::path::Path::new(&path), &steps, &dst).map_err(|e| e.to_string())?;
    let src = Source::load(&dst).map_err(|e| e.to_string())?;
    Ok(SteppedDto { path: dst.to_string_lossy().into_owned(), page_count: src.page_count(), sizes_pt: src.sizes })
}

/// Saves/loads small text files (presets export/import).
#[tauri::command]
fn write_text_file(path: String, text: String) -> Result<(), String> {
    std::fs::write(path, text).map_err(|e| e.to_string())
}

#[tauri::command]
fn read_text_file(path: String) -> Result<String, String> {
    std::fs::read_to_string(path).map_err(|e| e.to_string())
}

/// Raw bytes of a PDF, for the in-app page thumbnails (pdf.js).
/// Height / width of the picture or PDF chosen for a "pic" mark.
#[tauri::command]
fn mark_pic_info(path: String) -> Result<serde_json::Value, String> {
    let aspect = unikit_pdf::impose::render::mark_pic_aspect(std::path::Path::new(&path)).ok_or("That picture or PDF could not be read.")?;
    Ok(serde_json::json!({ "aspect": aspect }))
}

#[tauri::command]
fn read_pdf_bytes(path: String) -> Result<tauri::ipc::Response, String> {
    std::fs::read(&path).map(tauri::ipc::Response::new).map_err(|e| e.to_string())
}

#[cfg_attr(mobile, tauri::mobile_entry_point)]
pub fn run() {
    tauri::Builder::default()
        .plugin(tauri_plugin_dialog::init())
        .invoke_handler(tauri::generate_handler![
            list_categories,
            press_check,
            press_fix,
            curves::curves_tools,
            curves::curves_analyse,
            curves::curves_run,
            curves::curves_cancel,
            curves::curves_compare,
            curves::curves_reveal,
            diecut_catalog,
            diecut_template,
            diecut_generate,
            diecut_export,
            diecut_gang,
            diecut_gang_export,
            diecut_project_save,
            diecut_project_open,
            diecut_save_png,
            open_url,
            mark_pic_info,
            update::update_latest,
            estimate::estimate_calc,
            estimate::estimate_layout,
            batch::batch_run_file,
            batch::batch_list_pdfs,
            batch::hot_scan,
            batch::batch_move,
            batch::batch_delete,
            update::update_download,
            update::update_install,
            impose_nup,
            inspect_pdf,
            gang_merge,
            vdp_columns,
            vdp_fonts,
            vdp_photos,
            vdp_count,
            vdp_preview,
            vdp_save_job,
            vdp_open_job,
            vdp_export,
            vdp_check,
            editor_status,
            editor_call,
            pdftools_count,
            pdftools_plan,
            pdftools_run,
            plate_catalog,
            plate_preview,
            plate_export,
            sidebind_make,
            save_copy,
            nup_summary,
            nup_sheet,
            nup_fill,
            apply_steps,
            write_text_file,
            read_text_file,
            read_pdf_bytes
        ])
        .setup(|app| {
            if cfg!(debug_assertions) {
                app.handle().plugin(
                    tauri_plugin_log::Builder::default()
                        .level(log::LevelFilter::Info)
                        .build(),
                )?;
            }
            Ok(())
        })
        .run(tauri::generate_context!())
        .unwrap_or_else(|e| panic!("error while running Vprint: {e}"));
}
