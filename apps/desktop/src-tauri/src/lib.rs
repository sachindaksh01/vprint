use serde::{Deserialize, Serialize};
use unikit_core::{Category, Registry};
use unikit_pdf::impose::render::{ImposeSummary, RenderError, impose_file};
use unikit_pdf::impose::{NUpSettings, Placement, ScaleMode};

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
#[derive(Debug, Deserialize)]
#[serde(rename_all = "camelCase")]
struct NUpArgs {
    sheet_width_mm: f64,
    sheet_height_mm: f64,
    landscape: bool,
    rows: u32,
    columns: u32,
    gap_mm: f64,
    margin_mm: f64,
    #[serde(default)]
    scale_to_fit: bool,
}

impl From<NUpArgs> for NUpSettings {
    fn from(a: NUpArgs) -> Self {
        NUpSettings {
            sheet_width_mm: a.sheet_width_mm,
            sheet_height_mm: a.sheet_height_mm,
            landscape: a.landscape,
            rows: a.rows,
            columns: a.columns,
            gap_mm: a.gap_mm,
            row_gap_mm: a.gap_mm,
            margin_top_mm: a.margin_mm,
            margin_bottom_mm: a.margin_mm,
            margin_left_mm: a.margin_mm,
            margin_right_mm: a.margin_mm,
            scale_mode: if a.scale_to_fit {
                ScaleMode::FitToCell
            } else {
                ScaleMode::Native
            },
            placement: Placement::Center,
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

#[cfg_attr(mobile, tauri::mobile_entry_point)]
pub fn run() {
    tauri::Builder::default()
        .plugin(tauri_plugin_dialog::init())
        .invoke_handler(tauri::generate_handler![list_categories, impose_nup])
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
