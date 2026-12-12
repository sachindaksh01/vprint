# Tech Stack — Choices, Reasons, Risks

> Status: early draft (December 2026) — kept for the reasoning; see [PROGRESS.md](PROGRESS.md) for what exists today. "Proposed" = your table; "Notes / Risks" = points to discuss before we lock it.

## 1. Summary
| Component | Proposed | Verdict | Notes |
|---|---|---|---|
| Core language | Rust | Good | Fast, memory safe, one binary |
| Desktop shell | Tauri (v2) | Good | Small installer, uses OS WebView |
| Frontend | React + TypeScript | Good | |
| Styling | Tailwind CSS | Good | |
| PDF structure | QPDF (C++) | **Discuss** | Needs C++ build and FFI from Rust |
| PDF rendering | PDFium | Good | Preview only |
| Imposition engine | Custom Rust | Good | The core of the product |
| Database | SQLite / PostgreSQL | **Use SQLite only** | PostgreSQL is a server; not needed for a desktop app |

## 2. Decisions in detail

### 2.1 Rust core
- All heavy work (read PDF, compute layout, write PDF) lives in a Rust library crate with **no UI code**. Tauri and a future CLI both call it.
- Long jobs run on a worker thread / thread pool; progress is sent to the UI as events.

### 2.2 Tauri
- Installer is a few MB (Electron would be 80+ MB).
- Uses WebView2 on Windows. WebView2 ships with Windows 11 and is installed automatically on Windows 10 by the installer.
- UI talks to Rust through typed commands (`invoke`) and events. File access goes through Tauri's permission system (explicit allow-list).

### 2.3 PDF processing — QPDF vs alternatives
Imposition does **not** need rendering. It needs: read page objects, wrap each source page as a **Form XObject**, place it with a transformation matrix on a new page, write a new PDF. QPDF is excellent at this (it can copy pages between files, keep resources, preserve encryption rules, repair damaged files).

| Option | Pros | Cons |
|---|---|---|
| **QPDF (C++)** | Very robust with broken PDFs; mature; Apache-2.0 license (v11+) | Must be compiled for 3 OS; Rust bridge needed (`qpdf` crate or own FFI); C++ toolchain in CI |
| **lopdf (pure Rust)** | No C++; easy build | Less tolerant of damaged PDFs; fewer features; we write more ourselves |
| **pdf-writer + hayro/pdf-rs** | Pure Rust, very fast writer | We must build the form-XObject logic ourselves |
| **MuPDF** | Fast, great | AGPL — only usable if we choose AGPL/GPL for our project (open source alone is not enough) |

**Recommendation:** start with QPDF through a thin Rust wrapper module (`pdf_backend`) hidden behind a trait, so we can swap the backend later without touching the layout code. Spike test in week 1 (see roadmap).

### 2.4 PDFium (rendering)
- Used only for thumbnails and the preview canvas (`pdfium-render` crate).
- Needs the PDFium binary (`pdfium.dll` / `.so` / `.dylib`) shipped with the app, one per OS/arch. Licence: BSD/Apache — fine for commercial use.
- Preview renders **the output sheet**, so the user sees exactly what will be printed. Cache thumbnails per page, render lazily, at screen resolution only.
- PDFium is **not thread-safe**: all calls go through one dedicated render thread (or a mutex). This must be designed in from the start.

### 2.5 Imposition engine (custom Rust)
- Pure function: `(source page list, layout settings) -> list of sheets, each with placements`.
- No PDF I/O inside; it returns data (page index, x, y, rotation, scale). A separate step writes the PDF. This makes it easy to unit-test with no files.
- Details in `02-imposition-spec.md`.

### 2.6 Database
- **SQLite** through `rusqlite` or `sqlx`. One file in the OS app-data folder.
- Stores: user presets, job history, recent files, app settings.
- PDF content is **never** stored in the database.
- PostgreSQL is only worth it if we later build a shared server/web edition. Not for v1.

### 2.7 Open-source licence — DECIDED: Apache-2.0
- **Apache-2.0 / MIT:** most adoption; companies and print shops can use it freely; works with QPDF, PDFium, Tauri.
- **GPL/AGPL:** forks must stay open; allows MuPDF; some companies avoid it.
- **Rule:** every dependency must be Apache-2.0-compatible (MIT, BSD, Apache-2.0, MPL-2.0 as separate library, public domain). **No GPL/AGPL/LGPL-static code** (so MuPDF, Ghostscript and poppler are excluded). Check with `cargo deny` in CI.
- Repo needs: `LICENSE` (Apache-2.0 text), `NOTICE`, and `THIRD_PARTY_NOTICES`.

## 3. Risks and how to handle them
| Risk | Impact | Mitigation |
|---|---|---|
| QPDF build/FFI complexity on 3 OS | Delays | Spike early; abstract behind a trait; keep pure-Rust fallback |
| Encrypted / password PDFs | Cannot read | Ask for password; refuse files that forbid assembly and tell the user |
| Broken or non-standard PDFs | Crash or wrong output | QPDF repair mode; never crash; clear error messages; fuzz test |
| Huge files (1 GB+, 5000 pages) | Memory | Stream where possible; do not load every page into RAM; progress + cancel |
| Mixed page sizes / rotated pages / CropBox ≠ MediaBox | Wrong placement | Normalise each page: effective box + `/Rotate` handled in one place |
| Fonts, transparency, overprint, OCG layers | Changed look | Do not touch page content; wrap as Form XObject; compare before/after in tests |
| PDFium thread-safety | Random crashes | Single render thread |
| WebView differences between OS | UI bugs | Test on all 3 OS in CI; avoid bleeding-edge CSS |
| Code signing, auto-update | Install warnings | Plan certificate + Tauri updater in roadmap |

## 4. Dev environment (checked on this machine, 2026-12-08)
| Tool | Status |
|---|---|
| Node.js | v26.14.0 — OK |
| npm | 11.2.0 — OK |
| git | 2.56.1 — OK |
| **Rust (rustc/cargo)** | **Not installed** — install via rustup |
| MSVC Build Tools (C++) | Needs check (required by Rust on Windows and for QPDF) |
| WebView2 | Needs check (normally present on Windows 11) |
| CMake | Needs check (to build QPDF) |
