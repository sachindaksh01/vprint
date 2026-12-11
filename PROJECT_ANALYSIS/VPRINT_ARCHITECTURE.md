# Vprint architecture (as found, 2026-12-11)

Vprint (repo `unikit`) is a Tauri 2 desktop app with a Rust core.

```
Cargo workspace (edition 2024, unsafe forbidden, clippy unwrap/expect warn)
├── crates/unikit-core     registry of categories and tools
├── crates/unikit-pdf      PDF engine (lopdf 0.42): impose/ (n-up, booklet, cut stack, gang, plate, VDP, press check …)
├── crates/unikit-diecut   NEW: Die Cut Studio engine (geometry, templates, exports, gang sheet, projects)
└── apps/desktop
    ├── src-tauri          #[tauri::command]s in src/lib.rs; heavy work in async fn + spawn_blocking
    └── src                React + Vite (port 1420), pdf.js for previews
        ├── tools/NUpTool.tsx   app shell: menus, dock (DOCK + FLAG → Args booleans), module views
        ├── ui.tsx              Num, Check, Seg, Card, Expander, Switch
        ├── PressCheckView.tsx  example of a self-contained module view
        └── diecut/             NEW: DieCutView, DielineCanvas, Fold3DView, fold3d.ts, types.ts, diecut.css
```

Conventions followed by the new module:
- Engines are pure Rust crates with tests. Tauri commands are thin wrappers.
- File dialogs come from `@tauri-apps/plugin-dialog`; the user picks every output file, and an original is never overwritten.
- Settings and user presets live in localStorage under `unikit.*`.
- A module is a dock entry plus a boolean in `Args`. Its view renders instead of the N-up `main` area.
- Plain English labels; every visible control is wired.
