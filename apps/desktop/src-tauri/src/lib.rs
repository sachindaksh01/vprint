use serde::{Deserialize, Serialize};
use unikit_core::{Category, Registry};
use unikit_pdf::impose::render::{
    ImposeSummary, RenderError, SourceInfo, impose_file, inspect_file,
};
use unikit_pdf::impose::{
    ContentMode, NUpSettings, Placement, ScaleMode, best_fit, layout, plan_sheets,
};

/// Build the registry of every category and tool known to the app.
fn build_registry() -> Registry {
    let mut registry = Registry::new();
    unikit_pdf::register(&mut registry);
    registry
}

/// Called by the UI to build its category list.
#[tauri::command]
fn list_categories() -> Vec<Category> {
    build_registry().categories().to_vec()
}

/// What the N-up form in the UI sends. Deliberately separate from
/// [`NUpSettings`]: this is the UI's contract, kept small and renameable
/// without touching the engine's own types.
#[derive(Debug, Clone, Deserialize)]
#[serde(rename_all = "camelCase")]
struct NUpArgs {
    sheet_width_mm: f64,
    sheet_height_mm: f64,
    landscape: bool,
    rows: u32,
    columns: u32,
    space_across_mm: f64,
    space_down_mm: f64,
    edge_margin_mm: f64,
    #[serde(default)]
    scale_to_fit: bool,
    #[serde(default = "default_copies")]
    copies: u32,
    /// "sequential" (default, standard N-up) or "repeatEachPage" (business
    /// cards / labels: one design repeated to fill every cell).
    #[serde(default)]
    content_mode: String,
}

fn default_copies() -> u32 {
    1
}

impl From<NUpArgs> for NUpSettings {
    fn from(a: NUpArgs) -> Self {
        NUpSettings {
            sheet_width_mm: a.sheet_width_mm,
            sheet_height_mm: a.sheet_height_mm,
            landscape: a.landscape,
            rows: a.rows,
            columns: a.columns,
            gap_mm: a.space_across_mm,
            row_gap_mm: a.space_down_mm,
            margin_top_mm: a.edge_margin_mm,
            margin_bottom_mm: a.edge_margin_mm,
            margin_left_mm: a.edge_margin_mm,
            margin_right_mm: a.edge_margin_mm,
            scale_mode: if a.scale_to_fit {
                ScaleMode::FitToCell
            } else {
                ScaleMode::Native
            },
            placement: Placement::Center,
            content_mode: if a.content_mode == "repeatEachPage" {
                ContentMode::RepeatEachPage
            } else {
                ContentMode::Sequential
            },
            copies: a.copies.max(1),
            ..Default::default()
        }
    }
}

/// What the UI gets back: either the run's summary, or a message to show
/// the user. Kept as a plain `Result<_, String>` so Tauri's JS side gets a
/// rejected promise with readable text, not an opaque error object.
#[derive(Debug, Serialize)]
#[serde(rename_all = "camelCase")]
struct NUpResult {
    source_pages: u32,
    sheets_written: u32,
    cell_width_mm: f64,
    cell_height_mm: f64,
}

impl From<ImposeSummary> for NUpResult {
    fn from(s: ImposeSummary) -> Self {
        NUpResult {
            source_pages: s.source_pages,
            sheets_written: s.sheets_written,
            cell_width_mm: s.cell_width_mm,
            cell_height_mm: s.cell_height_mm,
        }
    }
}

#[tauri::command]
fn impose_nup(input_path: String, output_path: String, args: NUpArgs) -> Result<NUpResult, String> {
    let settings: NUpSettings = args.into();
    impose_file(
        std::path::Path::new(&input_path),
        std::path::Path::new(&output_path),
        settings,
    )
    .map(NUpResult::from)
    .map_err(|e: RenderError| e.to_string())
}

#[derive(Debug, Serialize)]
#[serde(rename_all = "camelCase")]
struct SourceInfoDto {
    page_count: u32,
    page_width_mm: f64,
    page_height_mm: f64,
}

impl From<SourceInfo> for SourceInfoDto {
    fn from(i: SourceInfo) -> Self {
        SourceInfoDto {
            page_count: i.page_count,
            page_width_mm: i.page_width_mm,
            page_height_mm: i.page_height_mm,
        }
    }
}

/// Called the moment a source PDF is chosen, so the UI can fill in its page
/// size and know how many pages it has before anything is imposed.
#[tauri::command]
fn inspect_pdf(path: String) -> Result<SourceInfoDto, String> {
    inspect_file(std::path::Path::new(&path))
        .map(SourceInfoDto::from)
        .map_err(|e: RenderError| e.to_string())
}

#[derive(Debug, Serialize)]
#[serde(rename_all = "camelCase")]
struct BestFitDto {
    rows: u32,
    columns: u32,
    rotated: bool,
}

/// "Fill sheet — best fit": works out rows x columns for the given page
/// size without touching a PDF.
#[tauri::command]
fn nup_best_fit(
    args: NUpArgs,
    allow_rotate: bool,
    page_width_mm: f64,
    page_height_mm: f64,
) -> Option<BestFitDto> {
    let mut settings: NUpSettings = args.into();
    settings.page_width_mm = page_width_mm;
    settings.page_height_mm = page_height_mm;
    best_fit(&settings, allow_rotate).map(|(rows, columns, rotated)| BestFitDto {
        rows,
        columns,
        rotated,
    })
}

#[derive(Debug, Serialize)]
#[serde(rename_all = "camelCase")]
struct NUpPreview {
    sheet_width_mm: f64,
    sheet_height_mm: f64,
    cell_width_mm: f64,
    cell_height_mm: f64,
    /// One entry per sheet; each is one page number (1-based) per cell, in
    /// the grid's reading order, or `null` for an empty cell.
    sheets: Vec<Vec<Option<u32>>>,
}

/// Lays out the sheets without writing any PDF — what the UI's live
/// preview panel calls on every settings change.
#[tauri::command]
fn nup_preview(input_path: String, args: NUpArgs) -> Result<NUpPreview, String> {
    let info = inspect_file(std::path::Path::new(&input_path)).map_err(|e| e.to_string())?;
    let mut settings: NUpSettings = args.into();
    settings.page_width_mm = info.page_width_mm;
    settings.page_height_mm = info.page_height_mm;

    let sheet_layout = layout(&settings).map_err(|e| e.to_string())?;
    let cells_per_sheet = sheet_layout.placements.len() as u32;
    let sheets = plan_sheets(
        info.page_count,
        cells_per_sheet,
        settings.content_mode,
        settings.copies,
    );

    Ok(NUpPreview {
        sheet_width_mm: sheet_layout.sheet_width_mm,
        sheet_height_mm: sheet_layout.sheet_height_mm,
        cell_width_mm: sheet_layout.cell_width_mm,
        cell_height_mm: sheet_layout.cell_height_mm,
        sheets,
    })
}

#[cfg_attr(mobile, tauri::mobile_entry_point)]
pub fn run() {
    tauri::Builder::default()
        .plugin(tauri_plugin_dialog::init())
        .invoke_handler(tauri::generate_handler![
            list_categories,
            impose_nup,
            inspect_pdf,
            nup_best_fit,
            nup_preview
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
        .unwrap_or_else(|e| panic!("error while running UniKit: {e}"));
}
