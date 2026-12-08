# Open Questions — Decide Before Coding

> Fill the **Decision** column during our discussion. Items marked ★ block the start of development.

| # | Question | Why it matters | Recommended default | Decision |
|---|---|---|---|---|
| 1 ★ | Product name and who will use it (print shops, offices, both)? | Sets UI language and default presets | Print shops first | **Both: print shops and general office users** (name still open) |
| 2 ★ | First platform: Windows only, or all 3 at once? | Build effort, QPDF/PDFium packaging | Windows first, others at M6 | **All 3 OS (Windows, macOS, Linux) from the start** |
| 3 ★ | PDF backend: QPDF (C++) or pure Rust (lopdf)? | Biggest technical risk | Spike both in M0, keep trait | |
| 4 ★ | Database: SQLite only? | PostgreSQL adds a server for no benefit | SQLite only | |
| 5 ★ | Closed-source or open-source? | Licence choice (MuPDF/GPL excluded if closed) | Closed, permissive libs only | **Open source, Apache-2.0** (see Q16) |
| 6 | Free, paid, or licence-key? | Licence system needs design | Decide after MVP | |
| 7 | UI language: English only, or Hindi/English? | i18n from day 1 is cheap, later is costly | English + i18n structure | |
| 8 | Which layouts are in the MVP? | Scope | Booklet + n-up + crop marks | **Skipped for now.** Features will be added one by one by the owner (see `06-feature-backlog.md`) |
| 9 | Typical page counts and file sizes of your users? | Memory/speed design | Up to 1000 pages / 500 MB | |
| 10 | Do we need a command line / batch mode early? | Affects crate design (already planned) | v2 | |
| 11 | Auto-update and online features allowed? | Privacy promise "fully offline" | Off in v1 | |
| 12 | Printer integration (send to printer directly) or PDF output only? | Large extra work | PDF output only | |
| 13 | Accessibility and dark mode? | UI work | Dark mode yes, a11y basic | |
| 14 | Team size and deadline? | Roadmap realism | — | |
| 15 | Which test printer/cutter do we have for real print checks? | Test plan | — | |
| 16 ★ | Which open-source licence? | Decides which libraries we may use and what others may do with our code | **Apache-2.0 or MIT** (permissive; keeps QPDF/PDFium; companies can use it). GPL/AGPL only if we want forks to stay open — that would also allow MuPDF | **Apache-2.0** (decided 2026-12-08) |
| 17 | Product is now a general **PDF toolkit**, imposition is one module. Keep the name/branding neutral? | Naming, UI structure | Yes: tool-based UI (one tool per feature) | |
| 18 | Contribution rules, code of conduct, issue templates? | Needed for a public repo | Add CONTRIBUTING.md + templates at M1 | |

## Next step
1. Go through ★ items together.
2. Update these docs with the decisions.
3. Run milestone **M0 (spikes)** before writing real code.

## Decisions log
- 2026-12-08: working name **UniKit**; product is a **multi-category suite**, PDF is the first category.
- 2026-12-08: repository created, private for now (public later when ready).
- 2026-12-08: toolchain on E: drive — Rust 1.100.1, CMake 4.5.1, GitHub CLI 2.106.1, Node 26, JDK/Ghidra (analysis only).
