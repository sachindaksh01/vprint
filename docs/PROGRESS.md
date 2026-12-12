# Vprint — Progress Log

One line per change. Newest on top. This file is the running record of what
is done and what is pending — update it every session, don't just rely on
chat history.

## Overall goal
Rebuild Printji (our own, lost, Apache-2.0) as **Vprint**: an offline desktop
suite for print shops (Rust core + Tauri/React UI). Same tool set as Printji,
but **fixing its flaws this time**, not copying its code — only its
*behaviour* is studied from the recovered binary/source for reference
(`docs/recovered-printji/`). The repository is `sachindaksh01/vprint`; the Rust
crates keep their internal `unikit-*` names.

## Tools — status in Vprint (2026-12-12, version 0.2.x)

| Tool | Status |
|---|---|
| N-up | ✅ done |
| Cut stack | ✅ done (same engine as N-up) |
| Booklet | ✅ done (saddle-stitch and perfect-bound, 4–64 pages a sheet) |
| Side Binding | ✅ done |
| Dutch cut | ✅ done |
| Gang up | ✅ done (bin packing, quantity per design) |
| Plate | ✅ done (CTP imposition, work & turn / tumble) |
| Press Check | ✅ done — colour, black, pictures, fonts, bleed, ink weight; repairs: black text → K, mirrored bleed |
| VDP | ✅ done — Excel/CSV, text, QR and barcodes, photos, front and back |
| Die Cut Studio | ✅ `crates/unikit-diecut`: all 109 library templates, 2D + 3D fold, 1:1 PDF/SVG/DXF, gang sheet, projects |
| Curves | ✅ `crates/unikit-convert`: PDFium rendering, own Rust fonts-to-curves (TrueType, OpenType/CFF, Type 1, Type 3), selective flatten, CDR/PDF/EPS/PNG export, visual comparison |
| PDF Tools | ✅ merge, common back, repeat, odd/even, reorder, delete, blanks, rotate, split |
| Editor | ✅ on the PdfCraft engine (MIT/Apache-2.0) |
| Marks (every sheet tool) | ✅ crop, gap crop, trim line, perforation, folding, registration targets, angle mark, colour bar, text, QR/barcode, picture/PDF |
| Estimate | ✅ job costing: sheet layout, digital vs offset, finishing, packaging, pricing, quotations (WhatsApp / PDF); Lalshah paper list |

Dropped from the product: AI Fix, Border Fit, Chat, Shrink.

Legend: ⬜ not started · 🟡 in progress · ✅ done (Rust, tested, wired to UI)

## How Printji's N-up actually works (read from decompiled `ImpositionEngine.cs` / `MainWindow.xaml`)

Source of truth: `docs/recovered-printji/decompiled-csharp/SunderImpose/`
(`ImpositionEngine.cs` `SheetGeometry` / `ForEachSlot` / `CountSheetsCore`,
`MainWindow.xaml` ~L250-560, `MainWindow.xaml.cs` `FillSheet`, `Recompute`,
`BuildSettings`). N-up, Cut&Stack, Booklet, Dutch cut share ONE left panel;
mode only shows/hides fields.

- **Page → slot assignment (simplex)**: slot ordinal `n = sheet*perSheet + k`
  in reading order; skip if `n >= pages*copies`; page = `n / copies + 1`.
  So **Copies repeats each page `copies` times in a row** (1,1,1,2,2,2…),
  it does NOT repeat the whole document.
- **Duplex**: physical sheet = `sheetIndex/2`. Front sheet (even index) holds
  odd pages `2u+1`, back sheet (odd index) holds even pages `2u+2`, where
  `u = n / copies`. Back side is **mirrored left-right** (`x = FullW - x - w`)
  so it lines up behind the front; with "Flip back side 180° (manual duplex)"
  it is mirrored top-bottom + turned 180° instead. Sheet count =
  `ceil(ceil(pages/2)*copies/perSheet)*2`. "Sheet order in the PDF": front/back
  interleaved, reversed, all fronts then backs, etc.
- **No "repeat one page" mode exists.** A 1-2 page design is handled by
  `Recompute`: when pages ≤ 2 (N-up/Cut&Stack) **Copies is auto-set to
  rows×cols** every recompute, so page 1 fills sheet 1, page 2 fills the back.
- **Scaling**: the N-up tab always builds `ScaleMode.ActualSize` — pages go in
  at their real size (or the "resize source" size), **centred in the slot**;
  no "scale to fill cell" checkbox exists. (FitToCell exists in the engine but
  scales uniformly + centres; it isn't what N-up uses.)
- **Fill sheet — best fit**: `cols = floor((usableW+gap)/(w+gap))`,
  `rows = floor((usableH+gap)/(h+gap))`, tried for the page upright and turned
  90°; takes the larger count, **ticks "Turn pieces 90°" itself**, sets
  Rows/Columns, and (pages ≤ 2) Copies. Uses one `gap` and one `margin` for
  both axes. Status bar says "Fill sheet: R × C = N-up".
- **Turn pieces 90°**: swaps the page's w/h before fitting and adds rotation
  `+90` (front) / `+270` (back) per placement.
- **Gap**: "Space down" defaults to "Space across" until edited
  (`GapYOf`). Per-column gap list ("4 4 8 4 4", cycles) lives in More layout.
- **Placement** (Where the pages sit): Centred (default) / Top left / Trim to
  pages (sheet shrinks to the block + margins). Plus "A different margin on
  each side", "Turn the whole block 0/90/180°", "Write a trim box".
- **More layout** (collapsed): gap list, per-slot 180° flip rule ("0 1"
  repeats along row), page-order shuffle rule ("4* 3* 1 2": `*` turns, `X`
  blank), copies of the whole layout across × down (`LayoutCopiesX/Y`).
- **Coordinates**: PdfSharp is y-down, so row 0 is naturally the top.
  Ours is y-up — keep the row-0-is-top fix.
- **Other cards on the same panel**: Page steps before imposing (pipeline run
  on a copy), Marks, Press alignment, unit toggle mm/cm/inch/pt, Global
  settings.

### Where our N-up still differs (as of this note)
1. `plan_sheets` repeats the whole sequence for copies; Printji repeats each
   page `copies` times. WRONG.
2. We invented a "Next page / Repeat one page" toggle and a "Scale each page"
   checkbox; Printji has neither. Replace with: auto-copies when pages ≤ 2,
   ActualSize centred in slot.
3. No duplex pairing yet ("Printing sides" is a dead toggle): need front/back
   sheets, mirrored back, sheet counts, sheet order.
4. Best-fit should also set Copies (≤2 pages) and tick Turn 90° when rotated.
5. Turn 90° (and back-side 270°) not implemented.
6. Missing: More layout, Where the pages sit (we hard-code Centre), per-side
   margins, unit toggle, page steps, marks.

## Infrastructure

| Item | Status |
|---|---|
| Cargo workspace (unikit-core, unikit-pdf, Tauri app) | ✅ done |
| CI (GitHub Actions: windows/ubuntu/macos, fmt+clippy+test) | ✅ done (macOS runner flaked once on capacity, re-ran OK) |
| PDF read/write engine choice | ✅ `lopdf` (pure Rust, no system deps) — works for imposition |
| PDFium preview (page raster for UI) | ⬜ not started |
| Printji recon (recovered own lost source, for reference) | ✅ done — `docs/recovered-printji/` (Python engines, decompiled C#, presets, license) |

## Session log (newest first)

- **2026-12-12**: v0.2.0 / v0.2.1 released on GitHub. New marks (gap crop,
  perforation, folding, QR/barcode, picture/PDF). Repository renamed to
  `sachindaksh01/vprint` and made public. In-app updater reads the public
  release pages (the REST API's anonymous limit broke it). `install.ps1`
  one-line installer. Docs and READMEs rewritten.
- **2026-12-11**: Curves engine rebuilt on PDFium + a Rust outliner; Ghostscript
  and Python MuPDF removed from everything except EPS, PDF/X and print-ready
  PDF. Help center, per-tool shortcuts, About / License / Update pages.
  Release build script `scripts/build-release.ps1` (output in `Builds/`).
- **2026-12-11**: New tool **Curves** (the PDF Master spec, docs in `PDF_MASTER/`). New crate `unikit-convert`:
  - deep analysis A–G with statuses;
  - fonts to curves through Ghostscript; missing fonts are blocked unless the user allows substitutes, and every substitution is reported;
  - four modes, with selective flattening that cuts only each flagged object's own area from a render;
  - PDF profiles (original, outlined, Corel, print-ready, PDF/X-1a and X-4 with Vprint's own structural checks);
  - EPS, SVG through MuPDF/PyMuPDF, PNG;
  - CDR through CorelDRAW COM: save, reopen, check, export PNG;
  - comparison engine: strict, shift-tolerant, SSIM, regions, diff and side-by-side images;
  - ZIP and summary files.

  Tauri commands are in `curves.rs`; the UI is in `src/curves/` (files/queue, pages, 4 views, 8 tabs, progress and messages). The pipeline test ran over the 12-file library and all exports work. Not yet run: CDR (it needs CorelDRAW, which was open with unsaved work) and clicking through the UI's right panel.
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
