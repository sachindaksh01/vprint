use unikit_core::{Category, Registry};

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

#[cfg_attr(mobile, tauri::mobile_entry_point)]
pub fn run() {
    tauri::Builder::default()
        .invoke_handler(tauri::generate_handler![list_categories])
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
