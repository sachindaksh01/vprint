# Third-party notices

Filled in as dependencies are added. Rule: every dependency must be compatible with Apache-2.0
(MIT, BSD, Apache-2.0, MPL-2.0 as a separate library, public domain). No GPL/AGPL code.
Checked in CI with `cargo deny` (planned).


## PdfCraft — the Editor's PDF engine
The Editor module runs on **PdfCraft** (https://github.com/storytold/pdfcraft), © 2026 ArtCraft Team and the PdfCraft contributors, licensed MIT OR Apache-2.0. Vprint builds it unmodified (`scripts/build-pdfcraft.ps1`, pinned commit `deb20c3`) and drives it as the `pdfcraft-cli` helper process. Its full third-party list is in its repository (`NOTICE`, `ATTRIBUTION.md`). The ArtCraft name and logos are trademarks of the ArtCraft Team and are not used here.


## PDFium — page rendering
Vprint renders pages, previews and comparisons with **PDFium** (https://pdfium.googlesource.com/pdfium/), © 2014 The PDFium Authors, BSD-3-Clause. The `pdfium.dll` shipped with Vprint is the unmodified build from **pdfium-binaries** (https://github.com/bblanchon/pdfium-binaries, © Benoit Blanchon, MIT). PDFium includes FreeType, HarfBuzz, ICU, Little CMS, libjpeg-turbo, OpenJPEG, libpng, zlib, Abseil, AGG and others; their full licences are in `PDFIUM-LICENSE.txt` next to the program and under License information › PDFium licences.
Vprint calls it through **pdfium-render** (https://github.com/ajrcarey/pdfium-render), MIT OR Apache-2.0.

## PDF.js — previews
Page previews inside the app use **PDF.js** (https://github.com/mozilla/pdf.js), © Mozilla, Apache-2.0, including its standard fonts and character maps.

## Rust libraries
lopdf (MIT); ttf-parser, rustybuzz, image, flate2, sha2, ureq, serde, qrcode, calamine, csv, chrono and Tauri (MIT OR Apache-2.0). Their licences come with their source on crates.io.
