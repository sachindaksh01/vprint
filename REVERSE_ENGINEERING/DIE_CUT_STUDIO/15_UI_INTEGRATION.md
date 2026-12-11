# 15 · Integration into Vprint

- New crate `crates/unikit-diecut`, added to the workspace members and as a dependency of `apps/desktop/src-tauri`.
- Tauri commands:
  - `diecut_catalog`, `diecut_template`, `diecut_generate`;
  - `diecut_export`, `diecut_gang`, `diecut_gang_export` (async, `spawn_blocking`);
  - `diecut_project_save`, `diecut_project_open`;
  - `diecut_save_png`.
- Dock: the existing "Dieline" entry (`die`) is now **Die Cut**. It maps to `Args.diecut` and renders `<DieCutView>` the same way Press Check does. The N-up view is hidden while it is open.
- No existing module, file format or setting was changed or removed.
