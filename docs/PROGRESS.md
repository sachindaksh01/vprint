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
| 1 | N-up | 🟡 layout math + real PDF output done (Rust), **visually verified** — not wired to UI yet |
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
