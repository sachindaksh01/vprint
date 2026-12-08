# Architecture

> Status: DRAFT.

## 1. Layers
```
┌──────────────────────────────────────────────┐
│ React + TypeScript + Tailwind  (UI)          │
├──────────────────────────────────────────────┤
│ Tauri commands + events  (thin adapter)      │
├──────────────────────────────────────────────┤
│ Rust workspace                               │
│  ├─ core-layout   (pure maths, no I/O)       │
│  ├─ core-pdf      (backend trait + QPDF)     │
│  ├─ core-render   (PDFium, render thread)    │
│  ├─ core-jobs     (queue, progress, cancel)  │
│  └─ core-store    (SQLite)                   │
└──────────────────────────────────────────────┘
```
Rule: dependencies point **downward only**. `core-layout` knows nothing about PDF, Tauri or SQLite.

## 1b. Tools as modules
Every feature is a **tool module** with the same contract (`plan` → `run`), defined in `06-feature-backlog.md`. The UI lists tools from a registry, so adding feature F-00X means adding one module plus one UI panel — no change to the core.

## 2. Folder layout (as created in the repository)
```
unikit/
├─ docs/
├─ crates/
│  ├─ unikit-core/      shared: units, errors, category + tool registry   (exists)
│  ├─ unikit-pdf/       PDF category: tools + layout engine               (exists, no tools yet)
│  ├─ unikit-image/     (future category)
│  └─ ...               (one crate per category: text, media, files, ...)
├─ apps/
│  └─ desktop/          Tauri v2 + React + TypeScript + Tailwind          (exists)
│     └─ src-tauri/     Rust side of the app, depends on the crates
├─ vendor/              (pdfium binaries, qpdf build — added at the PDF-engine step)
└─ tests/               (fixtures, golden files — added with the first tool)
```
Adding a category = adding a crate that exposes `register(&mut Registry)` and one line in the desktop app. Adding a tool = a module inside its category crate.

## 3. Data flow for one job
1. UI: user opens a file → `open_pdf(path)` → returns document id, page count, page sizes, thumbnails lazily.
2. UI: user sets layout → `preview_layout(doc_id, settings)` → engine returns a `SheetPlan` (JSON, small).
3. UI draws the preview by asking the render thread for tiles of the plan.
4. UI: export → `run_job(doc_id, settings, out_path)` → worker thread writes the PDF, sends `progress` events, can be cancelled.
5. Job saved to SQLite history.

## 4. Key types (sketch)
```rust
struct Placement { src_page: PageRef, x: f64, y: f64, rot: Rot, scale: f64, clip: Rect }
struct Side      { placements: Vec<Placement>, marks: Vec<Mark> }
struct Sheet     { size: Size, front: Side, back: Option<Side> }
struct SheetPlan { sheets: Vec<Sheet>, warnings: Vec<Warning> }

enum PageRef { Source { doc: DocId, index: u32 }, Blank }

trait PdfBackend {
    fn open(&self, path: &Path, pw: Option<&str>) -> Result<DocHandle, PdfError>;
    fn page_info(&self, doc: &DocHandle, i: u32) -> PageInfo;
    fn write(&self, plan: &SheetPlan, sources: &[DocHandle], out: &Path,
             progress: &dyn Fn(f32)) -> Result<(), PdfError>;
}
```

## 5. Concurrency
- UI thread (WebView) never blocks.
- **Render thread**: single owner of PDFium; receives requests over a channel.
- **Job pool**: N workers for export jobs; each job is cancellable (atomic flag checked between sheets).
- Plan computation is fast (microseconds–milliseconds) so it runs inline on every setting change.

## 6. Errors and logging
- One error enum per crate (`thiserror`); mapped to user-friendly messages in the Tauri layer.
- No `unwrap()` on user data. A bad PDF produces an error card, never a crash.
- Logging with `tracing`; rotating log file in the app-data folder; "Copy diagnostics" button.

## 7. Storage (SQLite)
| Table | Columns (draft) |
|---|---|
| `presets` | id, name, kind, settings_json, created_at |
| `jobs` | id, input_path, output_path, settings_json, status, pages, duration_ms, created_at |
| `recent_files` | path, last_opened |
| `settings` | key, value |
Migrations are numbered SQL files applied at start-up.

## 8. Security and privacy
- Tauri allow-list: file dialog and read/write only for paths the user picked.
- No network calls in v1 (updater is optional and off by default until decided).
- No telemetry unless the user explicitly opts in.

## 9. Packaging
- Windows: MSI/NSIS installer; code-signed; bundles `pdfium.dll` and QPDF.
- macOS: signed + notarised `.dmg` (needs Apple developer account).
- Linux: AppImage / `.deb`.
- CI builds all three on every release tag.
