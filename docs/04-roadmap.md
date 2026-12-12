# Roadmap, Testing, Performance Targets

> Status: early plan (December 2026) — see [PROGRESS.md](PROGRESS.md) for what has actually been built. Durations are rough and depend on team size (assumed: 1–2 developers).

## 1. Milestones
| # | Milestone | Content | Done when |
|---|---|---|---|
| M0 | **Spikes** (1 week) | (a) Rust + QPDF: open PDF, place 2 pages on one sheet, save. (b) Tauri + PDFium: render a page in the WebView. (c) Windows build of both. | Both spikes work on Windows; decision logged on QPDF vs pure Rust |
| M1 | Skeleton (1–2 w) | Workspace, Tauri shell, React shell, open file, page list, thumbnails | App opens a PDF and shows pages |
| M2 | Layout engine (2 w) | Normalisation, booklet, n-up, blanks, binding side, unit tests + golden tests | All layout tests pass without any PDF I/O |
| M3 | Writer + preview (2 w) | Form XObject placement, crop marks, sheet preview, export, progress, cancel | Output PDF matches the preview |
| M4 | **MVP release** (1 w) | Presets, job history (SQLite), error handling, Windows installer | Usable by a real print shop |
| M5 | v1 features (4–6 w) | Signatures, creep, bleed, step & repeat, cut & stack, duplex modes | Spec 2.2–2.6 complete |
| M6 | Cross-platform (2 w) | macOS + Linux builds, signing, CI | Installers for 3 OS |
| M7 | v2 (later) | Batch / hot folder, page tools, CLI | |

## 2. Testing strategy
| Level | What | Tool |
|---|---|---|
| Unit | Layout maths for every N (1…64) and every mode | `cargo test`, property tests (`proptest`) |
| Golden | Plan JSON equals saved expected plan | snapshot tests (`insta`) |
| Visual | Render output page → PNG → compare to reference with tolerance | PDFium + image diff |
| Content | Output page content equals source (text extraction, object count) | QPDF `--check`, text compare |
| Robustness | Corrupt, encrypted, huge, weird PDFs | fixtures + fuzzing (`cargo-fuzz`) |
| UI | Main flow: open → layout → preview → export | Playwright / WebDriver |
| Print | Test print on a real printer and cutter; check fold & alignment | manual checklist |

Fixture set to collect early: 1-page, 3-page, 8-page, 100-page, mixed sizes, rotated, with bleed, with transparency, encrypted (known password), broken xref, 1 GB file.

## 3. Performance targets (to verify in M0/M3)
| Task | Target |
|---|---|
| App cold start | < 1.5 s |
| Open 500-page PDF (page list) | < 1 s |
| Compute layout plan for 5000 pages | < 50 ms |
| Export booklet, 500 pages, mostly text | < 5 s |
| Export booklet, 500 pages, image-heavy (300 MB) | limited by disk, < 20 s |
| Thumbnail first screen | < 300 ms |
| Memory, 500-page job | < 500 MB |
Measure on a mid-range laptop. Report cold and warm runs separately.

## 4. Quality rules
- `cargo clippy -D warnings`, `cargo fmt`, ESLint + Prettier in CI.
- No `unwrap()` / `expect()` on external data.
- Every layout has: spec section → unit tests → golden test → fixture.
- Every bug in layout gets a regression test first.

## 5. Licence and legal checklist
- Keep a `THIRD_PARTY_NOTICES` file (QPDF Apache-2.0, PDFium BSD-3, Tauri MIT/Apache, React MIT, Tailwind MIT, SQLite public domain).
- Avoid AGPL/GPL libraries (e.g. MuPDF) unless we decide to open-source.
- Code-signing certificates: Windows (EV or OV), Apple Developer ID.
- Build the layout rules from public print-industry knowledge; do not copy code, UI text or assets from other commercial tools.
