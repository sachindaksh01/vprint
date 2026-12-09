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

- **2026-12-09**: Rebuilt the N-up tool after the user showed Printji's real
  UI (screenshot) and said ours was "sb option galat" (every field wrong).
  Found two real correctness bugs in the process, not just a UI mismatch:
  (1) our N-up only ever repeated *one* source page per sheet — real N-up
  (Printji's, and what the term means) places *consecutive* source pages
  across consecutive cells, sheet after sheet. Added
  `ContentMode::{Sequential, RepeatEachPage}` (Sequential is now default;
  RepeatEachPage kept for business-card/label jobs). (2) `layout()` put row 0
  at the sheet's *bottom*, not top — invisible before because every cell held
  identical content; a fresh Ghostscript render with genuinely different
  per-page content showed page 1 at the bottom, backwards. Fixed the
  row_y/origin math for all three `Placement` modes. Added `best_fit()`
  (packs the most cells for a page/sheet/margin/gap, optional 90° rotation
  tried) and a shared pure function `plan_sheets()` (page-number-per-cell
  planning used by both the real renderer and a new cheap preview path).
  New Tauri commands `inspect_pdf`, `nup_best_fit`, `nup_preview` — the UI
  can show a live sheet-by-sheet preview (numbered cells) without writing
  any PDF, recomputed on every settings change. Redesigned
  `NUpTool.tsx` to match Printji's actual field structure: segmented
  Portrait/Landscape, steppers with −/+ for rows/columns/space-across/
  space-down/edge-margin/copies, a "Fill sheet — best fit" button, a
  "What goes in each cell" toggle (Next page each time / Repeat one page),
  a Printing sides segmented toggle, and a live numbered-grid preview panel
  with sheet navigation and a status bar. "Turn pieces 90°" shown but
  disabled ("soon") — rotating placed content needs its own `cm`-matrix
  work, deliberately deferred rather than shipped unverified.
  Verified end-to-end live in the running `npm run tauri dev` window with a
  real 9-page test PDF: best-fit chose 5×2, preview showed pages 1-9 in the
  correct reading order, Impose exported a real PDF, and Ghostscript-
  rendering that exported PDF confirmed the colours land in the right
  cells in the right order. 29 unit tests, fmt/clippy/build clean.
  Blocked on one thing this session: computer-use's `request_access`
  could not resolve Printji's actual window process (`sunderimpose.exe`)
  to let Claude drive it live — only its launcher (`SunderImposeLauncher.exe`)
  was grantable, and its window never surfaced. Per the user's own choice,
  proceeded from their screenshot instead.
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

- N-up content model: a careless port would repeat one page per sheet
  instead of true sequential multi-page imposition. Fixed before shipping
  (see 2026-12-09 session log above) — worth remembering for Cut & Stack
  and Booklet too, since they likely share the same grid-layout engine.
- PDF coordinate space (y grows up from the bottom) is an easy source of
  "row 0 at the bottom" bugs in any layout code that assigns grid rows by
  index — caught once already in N-up; check for it again in Booklet/
  Cut & Stack when they're built.
