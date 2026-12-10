# Third-party notices

Filled in as dependencies are added. Rule: every dependency must be compatible with Apache-2.0
(MIT, BSD, Apache-2.0, MPL-2.0 as a separate library, public domain). No GPL/AGPL code.
Checked in CI with `cargo deny` (planned).


## PdfCraft — the Editor's PDF engine
The Editor module runs on **PdfCraft** (https://github.com/storytold/pdfcraft), © 2026 ArtCraft Team and the PdfCraft contributors, licensed MIT OR Apache-2.0. Vprint builds it unmodified (`scripts/build-pdfcraft.ps1`, pinned commit `deb20c3`) and drives it as the `pdfcraft-cli` helper process. Its full third-party list is in its repository (`NOTICE`, `ATTRIBUTION.md`). The ArtCraft name and logos are trademarks of the ArtCraft Team and are not used here.
