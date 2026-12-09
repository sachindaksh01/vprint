# Recovered: `SunderImpose.ImpositionEngine` + `ImpositionSettings`

Source: static metadata inspection of `SunderImpose.dll` v9.5.6.0 (.NET 10, WPF).
This is OUR OWN lost Printji code (Apache-2.0), being recovered from our own compiled
binary. REA only reads PE/CLI metadata (type/field/method **signatures**) — it does not
decompile CIL to readable C#. Method bodies/logic are NOT included below; only the shape.

## Why this matters
`ImpositionEngine` + `ImpositionSettings` is **one shared engine** behind at least
4 of the original 17 tools: **N-up, Cut & Stack, Gang Up, Booklet** (and probably
Side Bind). A single `LayoutMode` enum + one big settings object drives all of them.
This is the core data model to replicate in the Rust rewrite.

## `ImpositionSettings` — fields (≈60, confirms the UI's parameter surface)

| Field | Type | Likely UI control |
|---|---|---|
| SheetWidthMm, SheetHeightMm | double | Sheet size |
| LayoutMode | enum `LayoutMode` | N-up / Cut&Stack / Gang / Booklet / SideBind switch |
| Rows, Columns | int | N-up grid |
| GapMm, GapYMm, GapList | double / string | Gap X/Y, per-row/col gap list |
| MarginMm, MarginTopMm/BottomMm/LeftMm/RightMm, SideMargins | double/bool | Margins |
| Landscape | bool | Orientation |
| ScaleMode | enum `ScaleMode` | Fit/Fill/Stretch/None |
| CropMarksOuter, CropMarksInner, RegistrationMarks, ColorBar, DieCutMarks, CollatingMarks | bool | Marks panel checkboxes |
| CreepMm, CreepMode, CreepTotalMm | double/enum | Booklet creep compensation |
| Duplex, GangBackRotate, TumbleBack | bool | Duplex handling |
| Copies, LayoutCopiesX, LayoutCopiesY | int | Repeat counts |
| PressOffsetXMm, PressOffsetYMm, PressRotateDeg, PressTarget | double/int | Press registration offset |
| ResizeEnabled, ResizeWidthMm, ResizeHeightMm | bool/double | Pre-resize source page |
| FileName | string | Source file |
| Marks: List\<TextMark\>, MarkList: List\<SheetMark\>, SpotInks: List\<SpotInk\> | | Custom text marks / spot colour chips |
| Placement, BlockTurn | int (enum-like) | Page placement/rotation rule |
| TrimBox | bool | Use TrimBox vs MediaBox |
| CutFlow, CutRightToLeft, CutBottomToTop | string/bool | Cut & Stack reading order |
| FlipRule, ShuffleRule | string | Tokenised rules (parsed by `ParseFlip`/`ParseShuffle`) |
| SheetOrder | int | Sheet sequencing |
| BookletUp, PerfectBound, SheetsPerSignature, EvenSignatures, BookletPrintAs | int/bool | Booklet-specific |
| RightToLeft, BlanksInMiddle | bool | Booklet reading direction |

## `ImpositionEngine` — method surface (algorithm shape, no bodies yet)

Core pipeline:
- `Impose(XPdfForm, pageIndex, outPath, settings[, CancellationToken])` → int — **main entry point**, writes imposed PDF, returns sheet count.
- `CountSheets` / `CountSheetsCore` / `PerSheet` — how many output sheets a job needs.
- `SheetGeometry(form, settings)` → `Geometry` (private nested struct) — the core grid math.
- `Layout(...)` → `(width, height, List<PlacedPage>)` — the actual page-placement solver.
- `ForEachSlot` / `BookletSlots` — iterate grid slots, calling back with `(row, col, x, y, w, h, rotation)`.
- `RenderSheet`, `DrawSheet`, `DrawPageImage`, `DrawWorktable`, `DrawGuillotineLines`, `DrawCollating` — PdfSharp drawing.
- `ComputePreview` / `RenderPreview` / `RenderDuplexPreview` → `PreviewInfo` — preview pipeline (separate from final render, for the UI).

Gang Up specific:
- `GangArrange`, `GangFit` — bin-packing (`NestRegion` → `List<GangSlot>`). **This is a 2D nesting/bin-packing algorithm** — not a simple grid.

Booklet specific:
- `BookletFit`, `BookletFitWarning`, `BookletSummary`, `CreepShiftPt`, `FoldLines`.

Die-cut / Dieline tie-in:
- `BestDieGrid`, `DieConflicts`, `DieValid` — grid search that avoids die-line conflicts (shared with Dieline tool).

Press registration:
- `PressShift`, `MarginsPt`.

Rule parsers (string → structured):
- `Tokens`, `ParseGapList`, `ParseFlip`, `ParseShuffle`, `NormaliseFlow` — a small DSL for per-row flip/shuffle/gap rules, e.g. `FlipRule`/`ShuffleRule`/`GapList` are tokenised strings, not simple numbers.

## Open question for the Rust rewrite
Whether to keep **one shared impose engine** (as Printji did) or split per-tool —
recommend keeping it shared (`unikit-pdf::impose` module) since Gang Up's bin-packing
and Booklet's creep math both reuse the same `Geometry`/`PlacedPage` primitives as N-up.

## Limitation
REA (static PE/CLI metadata reader) exposes signatures only, not decompiled C# bodies.
Full logic recovery (e.g. exact `NestRegion` bin-packing algorithm, exact creep formula)
needs an actual IL→C# decompiler (ilspycmd/dnSpy), which needs the .NET SDK installed —
not yet done in this environment. Recommend as next step if byte-exact logic is wanted;
otherwise we design our own algorithm against this confirmed shape + the open-source
Python engines already recovered (`press_cli.py`, `aifix_engine.py`).
