# Vprint

A fast, offline, open-source desktop suite of everyday tools for **Windows, macOS and Linux**.
Tools are grouped into **categories**. The **PDF** category comes first (with a focus on print workflows);
other categories follow later.

> Status: in development. The final product name is **Vprint** (the Rust crates keep the internal `unikit-*` names).

## Stack
Rust core · Tauri v2 desktop shell · React + TypeScript + Tailwind CSS UI ·
QPDF + PDFium for PDF (planned) · SQLite for settings and history (planned).

## Repository layout
| Path | Content |
|---|---|
| `crates/unikit-core` | Shared foundation: units, tool/category registry |
| `crates/unikit-pdf` | PDF category |
| `apps/desktop` | Tauri + React application |
| `docs/` | Design documents (start with `docs/00-overview.md`) |

## Develop
Requirements: Rust (stable), Node.js 22+, a C++ toolchain (MSVC Build Tools on Windows), WebView2 (Windows).

```powershell
cargo test --workspace            # Rust tests
cd apps/desktop
npm install
npm run tauri dev                 # run the desktop app
```

## Licence
Apache-2.0. See `LICENSE` and `NOTICE`.
