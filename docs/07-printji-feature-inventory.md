# Printji feature inventory (from the REA decompile in `docs/recovered-printji/decompiled-csharp/SunderImpose`)

Dock tiles / modules in `MainWindow.xaml`, with the source files that implement each, and UniKit status.

| Module | Source files | UniKit |
|---|---|---|
| N-up | ImpositionEngine, ImpositionSettings, PageSteps, SheetMarks | **done** |
| Cut stack | ImpositionEngine (`CutUnit`, flows DRW…WRD, RTL, BTU) | **done** (engine + flow UI) |
| Booklet (saddle / perfect, creep, signatures) | BookletPlan, Folding, FoldRig(s), RigPanel | **done** (2–32 up, perfect bound, turn/tumble, creep, RTL, blanks, collating marks); FoldRig/RigPanel not ported |
| Side Bind | SideBind, SideBindSettings | **done** (vector: edge-stretch / mirror / white / colour strip, pins; no smoothness blur) |
| Dutch cut (GangUp mode) | ImpositionEngine (`FillSheet` rotated packing) | **done** (nested grid + turned pieces, copies cap, duplex mirror, back turn; no die-corner avoidance) |
| Gang up (different designs, quantities) | GangDesign, GangInput, GangPlacement, GangRender, GangRun | **done** (manual + auto quantities, rotate, margin/gap; no pictures, no die corners) |
| Plate (offset/CTP) | PlateDesign, PlateLayout, PlateMarks, PlatePiece, PlatePress, PlateRender, PlateScheme, PlateTurn, PlateInk | **done** (`plate.rs`): 12 presses + paper sizes, gripper long/short edge, single / sheetwise / work & turn / work & tumble, back rotated, per-job trim/bleed/qty/turn, file-has-bleed or mirrored bleed, optional back file, manual + auto run length, marks (registration, colour bar, centre, cut ticks, side lay, slug), front/back plate preview, export 1-2 plate PDFs. Not yet: JPG/PNG/TIFF jobs, press-colour RGB→CMYK conversion, CIP3 PPF ink file (needs a rasteriser) |
| Press Check (preflight) | PressCheck, PressEngine, Preflight, MarkReport | – |
| VDP (variable data) | VdpEngine, VdpData, VdpField, VdpJob, VdpDupes | **done (native Rust)**: numbering / CSV, text, QR, Code 128, template PDF, front+back, reprint range, check report. Not yet: images, Excel, drag-on-canvas, save/open job, Hindi fonts |
| Dieline Studio | DielineEngine, DielineBox, DieMarks, Box3DScene/Window | die dots only |
| AI Design Fix | AiFixEngine, AiFixPaletteEntry | – |
| Border Fit | BorderFit, BorderFitSettings, BorderFillSettings | – (presets kept) |
| Estimate (pricing) | JobMeter, Cn* billing types, LedgerMath, DayBook | – |
| PDF Tools (merge, backs, repeats, split) | PdfToolkit, PdFile, PdJob | – |
| Shrink PDF | ImageResize, PdfRaster | – |
| PDF Editor | PdfEditEngine, PdfEditObj, Watermark | – |
| Chat (LAN) | ChatHub, LanChat, ChatPeer, ChatWindow | – |

Cross-cutting: Marks (MarkKinds/MarkSet/SheetMark: crop, gap, trim, perf, fold, target, angle, bar, text, code, pic — UniKit has crop, trim, target, angle, bar, text), Presets (PresetStore/Runner, factory presets — done), Global settings (GlobalPanel — done except RGB/dpi/forms checks), Page steps (9 kinds — done), Batch + Hot folders (BatchWindow, HotFolders), Export checks (ExportCheck), Preferences, Help, Update/licence/telemetry (not needed), Context-menu "Run preset" (ContextMenuService, CtxOps).

## Sync with Printji 9.5.8 (checked 2026-12-10)

Source of truth was the installed 9.5.8 `SunderImpose.dll` decompiled and diffed against the recovered 9.5.6 sources (all 123 differing files, string literals and numeric constants compared; the rest was decompiler noise). Engine scripts and `factory_presets.json` are unchanged.

| 9.5.8 change | Vprint |
|---|---|
| Dutch cut: exact guillotine packer `GuillotineBest` (more pieces, e.g. 3.5 x 2 in cards on 13 x 19 = 33) | done (`dutch.rs`, picks the better of it and `NestRegion`) |
| Booklet: Book page size - as in file / Fill the sheet / Custom (+ keep proportions), sheet auto-turn, hint, "Fill the sheet" tip | done (`fit_book_page`, `book_page_mode`, UI in Booklet panel) |
| Default export suffix `_SunderImposed` -> `_PrintJi` | done as `_Vprint` |
| Preset runner stops with a clear message when a preset's pages run > 3 mm off the sheet | with Batch / Hot folders (not built) |
| PDF Editor: replace printed text (old words removed from the PDF, needs the Python/fitz engine) | with Editor tile (not built) |
| 3D box / cup preview with board thickness list (Box3DWindow) | with Dieline (not built) |
| Die check "1:1 with a 3 mm bleed", die-corner avoidance in Dutch cut | with Dieline (not built) |
| Help window, Engine packs window, Organize window | not built |

## VDP rebuilt against Printji's real engine (`vdp_engine.py` v37)

The installed Printji ships its VDP engine as `%LOCALAPPDATA%\Sunder Impose\engine\vdp_engine.py`; Vprint's native Rust VDP now follows its rules.
Done: CSV with BOM / `;` `\t` `|` / Windows-1252 / UTF-16, Excel (.xlsx/.xls/.ods, sheet pick), numbering (`{n}` padded, `{num}`, `{seq}`, `{number}`, `{copy}`, `{total}`, last number, negative step), loose `{Column}` matching, `{date}`, `{book:N}`/`{leaf:N}`, `|upper|lower|title|trim|money|inr|fallback`, K-only black + CMYK colours, text rules (keep size, shrink only when too wide, wrap, middle = capital band, 90° reads upward), Hindi/₹/accents (HarfBuzz shaping, TrueType embedded, system font list or font file), photos per record (photo folder, EXIF, cover/contain/stretch, round/circle, dpi), QR + 10 barcode types, duplicate-code check, pre-flight report with samples, reprint range, save/open `.svdp` job, drag/resize/snap/arrow-key fields on the design.
New beyond Printji: random unique coupon codes (seeded), many records per sheet (labels/cards, crop marks, mirrored back), record pick list (`1-50, 75`), "next lot" numbering, Indian `₹ 12,34,567` format.
Not done: PDF-page-as-photo, per-field Excel-style conditions, progress/cancel for huge jobs.

## PDF Tools (done)
Merge, common back (front/back order, cycling backs), repeat each page / whole file × N, reverse, odd / even, custom order, rotate (all/odd/even), split into parts — with per-file page ranges (`5,1-3,9-end`, `10-1`). Pages are copied, not re-drawn. Source: `PdfToolkit.cs`; Rust: `impose/pdftools.rs`; UI: `PdfToolsView.tsx`.
