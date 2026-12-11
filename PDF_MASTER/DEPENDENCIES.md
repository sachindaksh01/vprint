# Curves — dependencies and licences

| Component | Used for | Licence | How it is used |
|---|---|---|---|
| lopdf 0.42 | Reading and writing PDF objects | MIT | Linked crate |
| ttf-parser 0.25 | Font facts | MIT / Apache-2.0 | Linked crate |
| image 0.25 (png, jpeg) | Decoding and encoding pictures, comparison images | MIT / Apache-2.0 | Linked crate |
| resvg 0.45 (raster-images) | Rendering SVG output for the comparison | Apache-2.0 / MIT | Linked crate |
| serde, serde_json, thiserror | Data, errors | MIT / Apache-2.0 | Linked crates |
| **Ghostscript ≥ 9** (tested 10.05.1) | Text to curves, rendering, flattening sources, PDF/X, EPS, PNG | **AGPL-3.0** (commercial licence from Artifex) | **Not bundled.** It is found on the PC (`VPRINT_GS`, `Program Files\gs\*`, PATH) and run as a separate program. |
| **MuPDF `mutool`** or **PyMuPDF** | SVG with text as paths | **AGPL-3.0** (commercial licence from Artifex) | **Not bundled.** It is found on the PC (`VPRINT_MUTOOL`, `Program Files\MuPDF*`, PATH, or Python with `pymupdf`) and run as a separate program. |
| **CorelDRAW** (COM `CorelDRAW.Application.N`) | Writing and checking CDR | Proprietary (the user's own licence) | Automated through PowerShell, only when CDR is chosen |
| PowerShell (Windows) | CorelDRAW automation script | Part of Windows | Run as a separate program |

## Notes

* Vprint is Apache-2.0. Ghostscript and MuPDF are AGPL. Calling them as separate programs that
  the user installed keeps them separate works. **Do not ship their executables or libraries
  inside the Vprint installer** without a commercial licence from Artifex, or an AGPL review of
  the whole product.
* CorelDRAW is never shipped or required: the CDR option shows as unavailable when it is not
  installed.
* The test-library generator (`PDF_MASTER/TESTS/make_library.py`) uses PyMuPDF and Windows system
  fonts. It runs on developer machines only. The PDFs it makes contain parts of those fonts, so
  they are not committed.
* Font licensing: Curves reads each font's OS/2 `fsType` and shows the embedding rights
  (Installable, Editable, Preview & Print, Restricted). Converting to curves draws the glyph
  shapes that are already in the customer's PDF; no font program is copied. *Print-ready*
  embeds fonts only where the PDF already allows it (Ghostscript honours `fsType`).
