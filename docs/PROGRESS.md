# UniKit — Progress Log

One line per change. Newest on top. This file is the running record of what
is done and what is pending — update it every session, don't just rely on
chat history.

## Overall goal
Rebuild Printji (our own, lost, Apache-2.0) as **UniKit**: open-source,
offline, multi-category desktop suite (Rust core + Tauri/React UI). PDF/print
tools first. Same tool set as Printji, but **fixing its flaws this time**,
not copying its code — only its *behaviour* is studied from the recovered
binary/source for reference (`docs/recovered-printji/`).

## Printji's 17 tools — status in UniKit

| # | Tool | Status |
|---|---|---|
| 1 | N-up | ✅ done + UI-tested live in the real app window |
| 2 | Cut & Stack | ⬜ not started (shares engine with N-up — same `LayoutMode`) |
| 3 | Booklet (saddle-stitch) | ⬜ not started |
| 4 | Side Bind | ⬜ not started |
| 5 | Dutch Cut | ⬜ not started |
| 6 | Gang Up | ⬜ not started (bin-packing — harder, own module) |
| 7 | Plate | ⬜ not started |
| 8 | Press Check | ⬜ not started (Python reference recovered: `press_cli.py`) |
| 9 | VDP | ⬜ not started |
| 10 | Dieline | ⬜ not started |
| 11 | AI Fix | ⬜ not started (Python reference recovered: `aifix_engine.py`) |
| 12 | Border Fit | ⬜ not started |
| 13 | Estimate | ⬜ not started (billing/ledger module, recovered as C#) |
| 14 | PDF Tools | ⬜ not started |
| 15 | Shrink | ⬜ not started |
| 16 | Editor | ⬜ not started (WebView2 + Three.js 3D viewer in Printji) |
| 17 | Chat | ⬜ not started (LAN chat between shop PCs, no server) |

Legend: ⬜ not started · 🟡 in progress · ✅ done (Rust, tested, wired to UI)

## Infrastructure

| Item | Status |
|---|---|
| Cargo workspace (unikit-core, unikit-pdf, Tauri app) | ✅ done |
| CI (GitHub Actions: windows/ubuntu/macos, fmt+clippy+test) | ✅ done (macOS runner flaked once on capacity, re-ran OK) |
| PDF read/write engine choice | ✅ `lopdf` (pure Rust, no system deps) — works for imposition |
| PDFium preview (page raster for UI) | ⬜ not started |
| Printji recon (recovered own lost source, for reference) | ✅ done — `docs/recovered-printji/` (Python engines, decompiled C#, presets, license) |

## Session log (newest first)

- **2026-12-09**: Actually ran the UniKit app (`npm run tauri dev`) and drove
  the N-up tool end to end with computer-use (file picker → form → Impose →
  save dialog) — not just code review. Result banner showed
  "3 source page(s) → 3 sheet(s), cell 93.5 × 137.0 mm." and the real saved
  PDF was rendered to PNG with Ghostscript to confirm it visually. N-up is
  now confirmed working in the actual shipped app, not just in tests.
- **2026-12-09**: N-up wired to the UI end to end. Tauri command `impose_nup`
  (`apps/desktop/src-tauri/src/lib.rs`) calls the new
  `unikit_pdf::impose::render::impose_file()` (loads a PDF path, auto-detects
  source page size from its own MediaBox, imposes, saves) — kept inside
  `unikit-pdf` so the desktop crate never touches `lopdf` directly. React
  side: `src/tools/NUpTool.tsx` — file picker (native dialog via
  `@tauri-apps/plugin-dialog`), sheet-size presets (A4/Letter/A3), rows,
  columns, gap, margin, landscape, scale-to-fit, save-as dialog, result/error
  display. Added a disk round-trip test (`impose_file_round_trips_through_disk`)
  that exercises the exact code path the UI command uses. 17 unit tests,
  fmt/clippy/build clean across the whole workspace (Rust + frontend).
  **Not yet run inside the actual Tauri window in this session** — that
  needs a real display; run `npm run tauri dev` from `apps/desktop` to see
  it live.
- **2026-12-09**: N-up now produces a **real PDF**, not just layout numbers:
  `unikit-pdf::impose::render` (lopdf-based) turns each source page into a
  reusable Form XObject and places it on sheet pages per `impose::layout()`.
  Found and fixed a real bug along the way (the `cm` matrix was using the
  cell size in points as the scale factor directly, instead of the ratio
  cell-size⁄source-page-size — would have put every placed page miles off
  the sheet). Verified by generating a sample PDF
  (`examples/nup_demo.rs`) and rendering it to PNG with Ghostscript —
  grid position, count and orientation all correct by eye, not just by
  assertion. 16 tests total, clippy/fmt/workspace build all clean.
  Committed.
- **2026-12-09**: Decided: before building UI, prove N-up actually produces a
  PDF. Adding `lopdf` to `unikit-pdf`, writing a real N-up renderer (source
  pages → Form XObjects → placed on sheets). This file created.
- **2026-12-09**: Built `unikit-pdf::impose` — N-up grid layout math only
  (no PDF yet). 13 tests, clippy/fmt clean. Committed `dcb5caf`.
- **2026-12-09**: Recovered our own lost Printji source from the only install
  we had left (`Sunder Impose`, a commercial rebrand/fork of our Apache-2.0
  Printji): readable Python engines, presets, decompiled full C# (via
  ilspycmd — installed .NET SDK + ILSpy locally for this). Copied into
  `docs/recovered-printji/`.
- **2026-12-08**: UniKit workspace skeleton built and pushed (private repo
  `sachindaksh01/unikit`): Rust core, PDF category stub, Tauri+React shell,
  docs, CI.

## Known flaws in Printji to fix this time
(Add to this list whenever recovered code/behaviour shows a problem worth
not repeating.)

- *(none logged yet — add as we find them while reading the recovered code)*
