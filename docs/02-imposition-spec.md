# Imposition Specification

> Status: DRAFT. Defines *what* each layout does. Numbers are examples; final rules are fixed during the engine spike.

## 1. Core model
```
Source pages ──► [Normalise] ──► [Layout engine] ──► Sheets ──► [PDF writer] ──► Output PDF
                    │                  │
              size, rotation,     pure maths:
              trim/media box      page → (sheet, side, x, y, rotation, scale)
```

### 1.1 Normalisation (one place only)
For every source page compute an **effective rectangle**:
1. Take the box chosen by the user: TrimBox → CropBox → MediaBox (fallback order).
2. Apply the page `/Rotate` value.
3. Output: width, height, origin offset. All later steps use only this.

### 1.2 Blank pages
Layouts often need extra blanks (e.g. page count not a multiple of 4). The engine inserts **virtual blank pages**; the writer creates real empty pages. User chooses where blanks go (end by default; or "back cover stays last").

### 1.3 Units
Internal unit: **PDF points** (1/72 inch), `f64`. UI shows mm / inch / pt.

## 2. Layouts

### 2.1 Booklet — saddle-stitch (MVP)
- Input page count `N`. Pad to `P = ceil(N/4)*4` with blanks.
- Sheets `S = P/4`. Each sheet has a front and back, 2 pages on each side.
- Page order for sheet `i` (0-based), 1-based page numbers:
  - Front: left = `P - 2i`, right = `1 + 2i`
  - Back: left = `2 + 2i`, right = `P - 1 - 2i`
- Example, 8 pages: Sheet 1 front `8 | 1`, back `2 | 7`; Sheet 2 front `6 | 3`, back `4 | 5`.
- Binding edge: left (LTR books) or right (RTL: Arabic, Hebrew, Urdu, Japanese vertical). Switching swaps left/right in every pair.
- Sheet size: 2 × page width by 1 × page height (landscape), or user-defined with centring.
- **Creep compensation**: for sheet `i` of `S` total, shift the pages toward the spine by `creep = i × paperThickness` (outer sheet shifts 0). User enters paper thickness; optional.

### 2.2 Booklet — signatures / perfect-bound (v1)
- Split the document into signatures of `k` sheets-sides (4, 8, 16, 32 pages).
- Each signature is imposed like 2.1 internally. Last signature may be shorter (padded).
- Output sheet order = signature order so the bindery gets them stacked correctly.

### 2.3 N-up (MVP)
- Grid `cols × rows` on a sheet (2-up, 4-up, 6-up, 9-up…).
- Fill order: left→right, top→bottom (or column-first).
- Scale: fit-to-cell (keep aspect) or 100%; margin and gutter in mm.
- Optional: rotate pages to better fit; draw cell borders.

### 2.4 Step & repeat (v1)
- Same page repeated `cols × rows` times (business cards, labels).
- Gutter between copies; crop marks per copy.
- Duplex: front page repeated on front, back page repeated on back, with **mirrored columns** on the back so front/back align after flipping.

### 2.5 Cut & stack (v1)
- Pages arranged so that after printing, cutting the sheet pile into `n` stacks and putting stack 2 on stack 1, etc., gives the right page order.
- Inputs: pages per sheet, total sheets. Pad blanks to fill the last sheet.
- Formula: for `m` slots per sheet and `T` sheets, slot `s` on sheet `t` gets page `s × T + t + 1`.

### 2.6 Duplex / turn options
| Mode | Meaning |
|---|---|
| Single sided | Only fronts |
| Duplex long-edge flip | Back sides ready for flip on the long edge (normal books) |
| Duplex short-edge flip | Flip on the short edge (calendars, tumble) |
| Work & turn / tumble | Same plate; back mirrored horizontally / vertically |

The writer applies a **back-side transform** per mode; the layout maths stays the same.

### 2.7 Page tools (v2)
Extract range, reverse, odd/even, reorder, delete, insert, split into N files, interleave. Same page-list engine; no geometry.

## 3. Marks and extras
| Item | Detail |
|---|---|
| Crop marks | Corner lines outside trim, offset from trim by `bleed`, configurable length and weight |
| Fold marks | Short lines at fold positions |
| Registration marks | Optional, simple crosshair |
| Colour bar / slug text | Job name, date, sheet number, page numbers (text drawn with a standard font) |
| Bleed | Use BleedBox if present; else user value; clip pages to bleed |
| Sheet border | Thin line for proofing |

## 4. Output rules
- Output page size = sheet size. Page boxes set explicitly (MediaBox, TrimBox, BleedBox).
- Source pages are included once as Form XObjects; reused if placed many times (step & repeat does **not** duplicate data).
- Metadata: title, creator = app name + version. Option to keep source metadata.
- PDF version: at least the highest of the sources; transparency/overprint preserved.
- Encrypted source: if open with a password and assembly permitted → output unencrypted (or user sets new password). If assembly is forbidden → refuse.

## 5. Edge cases to test
- Mixed page sizes in one file; rotated pages (`/Rotate` 90/180/270).
- CropBox smaller than MediaBox; TrimBox missing.
- 1 page, 2 pages, 3 pages, 4 pages, N = 4k±1.
- Pages with transparency, spot colours, overprint, OCG layers, annotations, form fields.
- Very large pages (A0) and very small pages.
- Documents with 5000+ pages; PDFs with broken xref.
- Right-to-left binding with odd page counts.
