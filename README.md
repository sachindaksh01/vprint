# Vprint

**Prepress and imposition for print shops.** Vprint takes a customer's PDF to a print-ready sheet: it lays pages out for cutting and binding, checks them the way a RIP does, adds variable data, draws die lines and turns fonts into curves — fast, on your own computer, with nothing uploaded anywhere.

Free and open source under the Apache License 2.0. No serial number, no activation, no watermark.

![Platform](https://img.shields.io/badge/platform-Windows%2010%20%2F%2011-blue) ![Licence](https://img.shields.io/badge/licence-Apache--2.0-green)

## Install

**One line** — open *Windows PowerShell* and run:

```powershell
irm https://raw.githubusercontent.com/sachindaksh01/vprint/main/install.ps1 | iex
```

It downloads the newest setup from [Releases](https://github.com/sachindaksh01/vprint/releases/latest), checks its SHA-256 against the checksum published beside it, and installs Vprint for the current user (no administrator rights needed).

**Or by hand:** download `Vprint_<version>_x64-setup.exe` from [Releases](https://github.com/sachindaksh01/vprint/releases/latest) and double-click it. The setup is not code-signed yet, so Windows may show *"Windows protected your PC"* — choose **More info → Run anyway**.

**Updates:** *About → Check for Updates* inside Vprint downloads, verifies and installs the newest version. It can also check once a day when Vprint starts (on by default, can be switched off). The check asks GitHub for the newest release number and nothing else.

**Requirements:** 64-bit Windows 10 or 11 (WebView2 is part of Windows 11 and installed by the setup on Windows 10 if missing). CorelDRAW is needed only to *save* `.cdr` files, and Ghostscript only for EPS, print-ready PDF and PDF/X output; everything else works without them.

## What is in it

| Tool | What it does |
|---|---|
| **N-up** | Repeats a design across the sheet — cards, labels, flyers |
| **Cut stack** | Prints so that every pile is already in page order after one cut |
| **Booklet** | Stitched or glued booklets, 4–64 pages a sheet |
| **Side Binding** | A binding strip on every page, in the page's own colours |
| **Dutch cut** | Packs one design for the most pieces per sheet, with straight cuts |
| **Gang up** | Different designs on one sheet, each with its own quantity |
| **Plate** | Offset imposition for CTP: work & turn, work & tumble, gripper, side lay |
| **VDP** | Variable data: numbering, names, QR codes, barcodes and photos from Excel or CSV |
| **Press Check** | Reads a file like a RIP — colour, black, pictures, fonts, bleed, ink weight — and repairs what it safely can |
| **Die Cut Studio** | 109 parametric boxes, tags, cards and wrappers: 2D dieline, 3D fold, 1:1 PDF / SVG / DXF, gang sheets |
| **Curves** | Fonts to curves and Corel-safe files; CDR, PDF, EPS and PNG export, each compared with the original |
| **PDF Tools** | Merge, common backs, repeats, odd / even, reorder, delete, blanks, rotate, split |
| **Editor** | Change text, add text and pictures, links, header, footer, watermark |

**Batch** runs many PDFs through one preset (File › Batch…), and **Hot folders** impose every PDF copied into a watched folder by themselves (File › Hot folders…).

**Marks** on every sheet tool: crop marks, gap crop marks, trim line, perforation, folding, registration targets, angle mark, colour bar, job text, QR code / barcode, and your own logo (picture or PDF).

Help is built in: press **F1** for the guide, **Shift+F1** for the step-by-step guide of the tool you are in, **Ctrl+/** for the shortcut keys. Every shortcut can be changed under *Edit → Customize*.

## Privacy

Your files never leave your computer. There are no accounts and no telemetry. The only network use is the optional update check described above.

## Build from source

Requirements: Rust (stable), Node.js 22+, the MSVC C++ build tools and WebView2 (Windows).

```powershell
git clone https://github.com/sachindaksh01/vprint.git
cd vprint
cargo test --workspace                # Rust tests
cd apps\desktop
npm install
npm run tauri dev                     # run the app
```

Make the Windows setup (written to `Builds\v<version>\`, which git ignores):

```powershell
powershell -ExecutionPolicy Bypass -File scripts\build-release.ps1
```

Publishing a release: add the version's notes to `changelog.json` (the in-app *Updates* window and the GitHub release notes both come from it), set the new version in `apps/desktop/src-tauri/tauri.conf.json` (and `apps/desktop/package.json`), push, then push a tag `v<version>`. The *Release* workflow builds the setup and publishes it with its `.sha256`, which is what the installer and the in-app updater read.

The Editor uses the PdfCraft engine as a helper program; `scripts\build-pdfcraft.ps1` builds it from its pinned commit. Page rendering uses PDFium (`pdfium.dll`, shipped in `apps/desktop/src-tauri/binaries`).

## Repository layout

| Path | Content |
|---|---|
| `apps/desktop` | The Tauri + React application |
| `crates/unikit-core` | Shared foundation: units, errors |
| `crates/unikit-pdf` | Imposition engine, marks, VDP, PDF Tools, Press Check |
| `crates/unikit-diecut` | Die Cut Studio: dielines, folding, exports |
| `crates/unikit-convert` | Curves: PDFium engine, fonts to curves, flatten, export, comparison |
| `scripts/` | Release and helper build scripts |
| `docs/` | Design notes and the progress log (`docs/PROGRESS.md`) |
| `install.ps1` | The one-line installer |

The Rust crates keep their internal `unikit-*` names from the project's earlier working title.

## Reporting a problem

Open an [issue](https://github.com/sachindaksh01/vprint/issues/new) (or use *Help → Report a problem* in the app). Say what you did, what you expected, and attach the PDF if you can. *About → Copy system information* gives the details we need.

## Licence

Apache License 2.0 — see [LICENSE](LICENSE) and [NOTICE](NOTICE). Vprint is built on PDFium, PdfCraft, PDF.js, Tauri, React and Rust libraries; their licences are in [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md) and under *About → License Information* in the app.

Vprint is a re-creation of Printji, which was released under the Apache License 2.0. Product names and logos belong to their owners.
