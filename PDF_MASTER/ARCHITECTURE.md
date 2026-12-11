# Curves (PDF Master) — architecture

Curves is the Vprint tool that analyses a customer PDF, converts every font to curves, and
exports CorelDRAW-safe CDR, PDF, EPS, SVG and PNG. Each output is compared with the original.
It is part of the Vprint desktop app (dock button **Curves**). It does not replace any other
module.

## Where the code lives

| Part | Path |
|---|---|
| Engine (Rust crate) | `crates/unikit-convert` |
| Tauri commands | `apps/desktop/src-tauri/src/curves.rs` (`curves_tools`, `curves_analyse`, `curves_run`, `curves_cancel`, `curves_compare`, `curves_reveal`) |
| UI | `apps/desktop/src/curves/` (`CurvesView.tsx`, `types.ts`, `curves.css`) |
| Test library generator | `PDF_MASTER/TESTS/make_library.py` (needs PyMuPDF; the generated PDFs are not committed) |
| Library tests | `crates/unikit-convert/tests/library.rs` (they run only when `VPRINT_PDF_LIBRARY` is set) |

## Engine modules (`unikit-convert`)

| Module | Job |
|---|---|
| `content` | Its own content-stream lexer. It keeps the byte span of every operator, including inline images. lopdf's parser drops some inline images and cannot write them back. |
| `pdf` | Matrices, object helpers, page boxes, functions (types 0/2/3/4), colour spaces → RGB |
| `fonts` | Font facts: program, embedding, subset, encoding, ToUnicode, fsType rights. Also code splitting, widths and Unicode. |
| `interp` | Graphics-state interpreter (paths, text with advances, images, forms, shadings, ExtGState). It feeds a `Sink`. |
| `analysis` | The deep report, sections A–G, with each item marked Detected / Not detected / Unsupported / Unknown / Warning. It also lists Corel risks. |
| `gs` | Finds Ghostscript ≥ 9 and runs it as a child process (no window, `-dSAFER`, cancel by kill, page progress). It collects font substitutions and warnings. |
| `mupdf` | Finds `mutool`. If `mutool` is missing it uses Python with PyMuPDF instead (the same MuPDF engine). It is used for SVG. |
| `render` | Renders pages through Ghostscript (PPM/PAM). It also maps user space to pixels for all `/Rotate` values. |
| `images` | Decodes PDF pictures to RGBA (filters, bit depths, Decode, stencil, SMask, colour key). |
| `flatten` | **Selective flattening**. It finds the top-level objects that need it and cuts each object's own area from a Ghostscript render. The paint operator is replaced by `q /VpNorm gs <cm> /VpFlatN Do Q`. Everything else keeps its original bytes. Every replaced object is reported (page, reason, mm box, % of page, dpi, colour). |
| `process` | The four modes (below). It works only on a copy in the job folder. |
| `export/*` | `pdf` (6 profiles), `eps`, `svg`, `png`, `cdr` (through CorelDRAW) |
| `compare` | Visual comparison (below) |
| `zip` | Writes uncompressed ("stored") ZIP files with CRC-32 |

## Processing modes

* **Preserve original**: the file is copied and analysed. Nothing is changed.
* **Outline all text**: Ghostscript `pdfwrite -dNoOutputFonts`. Every glyph becomes a path at its exact position: rotation, scaling, spacing and Devanagari shaping all come from the PDF's own glyph placement. Colours, overprint, spots, pictures (JPEG passed through, everything else lossless) and page boxes are kept. Afterwards Curves analyses the output again: no text may remain, and the page count and sizes must be unchanged.
* **Corel compatibility**: Outline, then flatten only blend modes, soft masks, mesh shadings and tiling patterns. Plain transparency is flattened only when the user asks for it.
* **Visual master**: Outline, then flatten every transparent or complex object at high dpi. A whole page becomes one picture only if the user ticks that option.

Gates (no silent substitution):

* A font that is not embedded but draws visible text blocks the outline modes, unless the user ticks *Allow substitute fonts*. Each substitution is then reported, using Ghostscript's own `Loading font … substitute` lines.
* If the PDF's permissions deny modification, processing is refused.
* If the PDF needs an open password, the user gets a clear error.

## Exports

| Format | How | Checks |
|---|---|---|
| PDF Original | Byte copy | none |
| PDF Outlined | Mode result | Comparison |
| PDF Corel | Corel flattening | Comparison |
| PDF Print-ready | `pdfwrite`, optional CMYK conversion, fonts embedded, JPEG and downsampling options | Comparison, substitution report |
| PDF/X-1a, PDF/X-4 | Gets its own PDFX definition file (OutputIntent with ICC, GTS_PDFXVersion, Trapped) and a TrimBox. X-1a: flattened to CMYK first. Written with `-dPDFX=1/4`, CMYK conversion. | Vprint's structural checks: version, output intent, TrimBox, fonts embedded, no encryption, no RGB, no transparency (X-1a). The UI and summary say these are *not a certified preflight*. |
| EPS | Selective flattening first, then `eps2write -dNoOutputFonts`, one file per page. The BoundingBox is rewritten to the page (or left on the artwork). | Comparison: Ghostscript reads the EPS back |
| SVG | MuPDF `text=path`, one file per page. The root size is set in mm/pt so it imports at 100 %. Pictures are counted and reported. | Comparison: resvg renders the SVG |
| PNG | Ghostscript `png16m` / `pngalpha`, at 150/300/600/custom dpi, chosen pages | Comparison |
| CDR | CorelDRAW COM automation (PowerShell): `OpenDocument` on the processed PDF (or EPS) → `SaveAs .cdr` (optionally an older version) → reopen the CDR → count pages, objects, leftover text and pictures → export each page to PNG | Comparison of CorelDRAW's own PNGs with the original |

CDR rules:

* No renamed files and no guessed CDR writer.
* A CorelDRAW that is already running is shared. Only the documents Curves opened are closed.
* CorelDRAW is quit only if Curves started it.
* Timeout or cancel stops the script, never CorelDRAW.

## Comparison

* Both sides are rendered by the same renderer wherever possible: Ghostscript for PDF→PDF, EPS and the original. resvg renders SVG and CorelDRAW renders CDR, and the report names the renderer.
* Metrics:
  * strict pixel % (any channel > 32/255);
  * shift-tolerant % (no match within ±1 px, which ignores anti-aliasing and hinting);
  * SSIM on 8×8 blocks of luminance;
  * changed regions in mm.
* Cross-renderer comparisons blur both sides by 3×3 first.
* Images produced: original, result, difference (red = real change, orange = edge only), side by side.
* PDF/X and CMYK outputs carry a note that colour shifts from RGB→CMYK are expected.
* No result is ever called 100 % accurate.

## Jobs, safety, cleanup

* Every job runs in `%TEMP%\vprint-curves\<job>`: `input.pdf` is a copy, then `outlined.pdf`, `flattened.pdf` and the export temp files. Results are copied to the chosen folder; the default is `<pdf folder>\<name>_Curves`.
* An output path equal to the original is refused.
* Job folders older than a day are removed when Curves opens.
* Cancel kills the running Ghostscript process. Batches run one file after another with the same settings.
* `<name>_Curves-summary.txt` is written with every run: steps, flattened objects, files, checks and comparisons. An optional ZIP packs all the outputs.

## Measured on the test library (Ghostscript 10.05.1, PyMuPDF 1.29)

* Outlining keeps glyph positions. Original vs outlined at 100 dpi: a few pixels differ along glyph edges only, with 0 % real change. Hindi works.
* `04_missing_fonts`: outlining is blocked by default. With substitution allowed, Helvetica → NimbusSans and BrandSerif → DroidSansFallback, both reported.
* `07_transparency`, Corel mode: 2 objects flattened (Multiply; Multiply + soft mask) and the rest left vector. In Visual mode 3 objects are flattened.
* `06_gradients`: only the mesh is flattened; axial and radial gradients are kept.
* Differences found that are not damage:
  * PDF/X: RGB → CMYK gamut.
  * SVG: hairlines below 0.5 px are drawn lighter by resvg than by Ghostscript.
