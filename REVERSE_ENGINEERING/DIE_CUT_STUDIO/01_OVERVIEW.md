# 01 · Die Cut Studio — overview

Vprint's Die Cut Studio is a parametric dieline generator. The user picks a template, types the box or card size, and Vprint draws the flat dieline (cut, crease, perforation, glue and bleed). It shows the dieline in 2D and folds it up in 3D, then exports it 1:1 as PDF, SVG or DXF, alone or packed on a gang sheet.

The behaviour reference is diecutstudio.com, studied on 2026-12-11 (see 02). **No code or artwork was copied.** Every formula in `crates/unikit-diecut` is Vprint's own, and each one is checked against sizes the reference displays (see 08).

| Part | Where |
|---|---|
| Engine (geometry, templates, exports, gang sheet, projects) | `crates/unikit-diecut` |
| Tauri commands | `apps/desktop/src-tauri/src/lib.rs` (`diecut_*`) |
| UI | `apps/desktop/src/diecut/` (`DieCutView`, `DielineCanvas`, `Fold3DView`, `fold3d.ts`, `types.ts`) |
| Dock entry | "Die Cut" (`die` → `Args.diecut`) in `tools/NUpTool.tsx` |

Status: 15 library entries (14 template models) are built. The other 94 are listed in the library as *Planned* (see 03 and 18).
