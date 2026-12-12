# Vprint desktop app

The Vprint application: a [Tauri 2](https://tauri.app) shell (Rust) around a React + TypeScript + Vite interface. The product overview and install instructions are in the [repository README](../../README.md).

## Run

```powershell
npm install
npm run tauri dev       # the app, with hot reload
npm run build           # type-check and build the web part only
npx oxlint src          # lint
```

`predev` / `prebuild` copy PDF.js's standard fonts and character maps from `node_modules` into `public/pdfjs` (git-ignored) so previews draw non-embedded fonts correctly.

## Where things are

| Path | Content |
|---|---|
| `src/tools/NUpTool.tsx` | The main window: menus, tool bar, the layout tools (N-up … Plate) |
| `src/PdfToolsView.tsx`, `PressCheckView.tsx`, `EditorView.tsx` | PDF Tools, Press Check, Editor |
| `src/diecut/` | Die Cut Studio (2D canvas, 3D fold) |
| `src/curves/` | Curves (analysis, processing, export, comparison) |
| `src/VdpPanel.tsx`, `PlatePanel.tsx`, `marks.tsx` | VDP, Plate and the Marks dialog |
| `src/keys.tsx` | Shortcut keys: the command list, per-tool scopes, the Customize dialog |
| `src/help.tsx`, `src/about.tsx` | Help center and step-by-step guides; About, License, Update dialogs |
| `src/legal/` | Licence and notices shown in the app |
| `src-tauri/src/` | Tauri commands: `lib.rs`, `curves.rs`, `editor.rs`, `update.rs` |
| `src-tauri/binaries/` | `pdfium.dll` and `pdfcraft-cli.exe` with their licences; bundled by the installer |

## Release build

From the repository root: `powershell -ExecutionPolicy Bypass -File scripts\build-release.ps1` writes the setup, its checksum and a portable copy to `Builds\v<version>\`. Pushing a `v<version>` tag makes the *Release* workflow publish the same setup on GitHub.
