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
| Plate (offset/CTP) | PlateDesign, PlateLayout, PlateMarks, PlatePiece, PlatePress, PlateRender, PlateScheme, PlateTurn, PlateInk | – |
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
