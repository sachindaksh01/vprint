# Vprint (working name then: UniKit) — Overview

> Status: **early design draft** (December 2026), kept for the reasoning behind the decisions. The product is now called **Vprint** and is built — see the [README](../README.md) and [PROGRESS.md](PROGRESS.md) for what exists today.

## 1. What we are building
A fast, offline, **open-source** desktop **multi-tool suite** for **Windows, macOS and Linux**. It is organised as **categories** (PDF first; later image, text/data, audio/video, files and others), and each category contains independent **tools** (one tool = one feature). PDF is only the first category, not the whole product.

Direction: the **PDF category comes first**, with **printing-related work first inside it** (imposition, print-ready preparation), then more general PDF tools. The owner will add features **one by one** — see `06-feature-backlog.md`. The architecture therefore treats every feature as a plug-in-style *tool module* (see `03-architecture.md`).

Decisions taken so far (2026-12-08): working name **UniKit**; all 3 OS from the start; open source under **Apache-2.0**; users are print shops **and** general office users; multi-category suite starting with PDF tools.

## 2. Who uses it
| User | Typical need |
|---|---|
| Small print shop / press operator | Booklets, n-up sheets, cards, labels, step & repeat |
| Designer | Check a print layout before sending to press |
| Office / school user | Make a folded booklet from a normal PDF on a desktop printer |

## 3. Goals
1. **Fast** — a 500-page PDF must impose in seconds, not minutes.
2. **Lossless** — pages are *rearranged*, never re-rendered. Text stays text, vectors stay vectors, fonts and colour spaces untouched.
3. **Offline & private** — no upload, no account. Files never leave the computer.
4. **Predictable** — same input and settings always give byte-for-byte equivalent layout.
5. **Cross-platform** — Windows first; macOS and Linux supported by the same code base.

## 4. Non-goals (first release)
- Not a PDF editor (no text editing, no annotation).
- No cloud, no user accounts, no multi-user server.
- No colour management / RIP / trapping.
- No image formats other than PDF as input.
- No direct printer driver control (we produce PDFs; the user prints them).

## 5. Scope by phase
> MVP content is not fixed yet: the owner is supplying features one at a time. The table below is the earlier draft and will be replaced by the backlog.

| Phase | Content |
|---|---|
| **MVP** | Open PDF, preview, booklet imposition (saddle-stitch), simple n-up, page size/orientation, crop marks, export, job history |
| **v1** | Perfect-bound / signatures, creep compensation, bleed & slug, step & repeat, cut & stack, duplex / flip options, presets |
| **v2** | Batch/queue (hot folder), page range tools (extract, reorder, split), custom marks, CLI |

## 6. Glossary (print terms)
- **Imposition** — arranging pages on a larger sheet so that after printing, folding and cutting they come out in the right order.
- **Signature** — one folded group of sheets (e.g. 4, 8, 16 pages).
- **Saddle-stitch** — booklet stapled through the fold; page count is a multiple of 4.
- **Creep** — inner pages of a thick folded booklet shift outward; creep compensation moves them back.
- **Bleed** — extra artwork beyond the trim line.
- **Trim box / Media box** — PDF page boxes that mark the final cut size and the full page.
- **N-up** — several pages on one sheet.
- **Cut & stack** — layout so that, after cutting the sheet pile, stacks are already in page order.
- **Work & turn / work & tumble** — printing both sides of one sheet from one plate; flipped on the side or on the head.
- **Duplex** — printing on both sides of the sheet.

## 7. Document map
| File | Content |
|---|---|
| `01-tech-stack.md` | Technology choices, reasons, risks, alternatives |
| `02-imposition-spec.md` | Exact behaviour and maths of each layout |
| `03-architecture.md` | Modules, data flow, folders, interfaces |
| `04-roadmap.md` | Milestones, testing, performance targets |
| `05-open-questions.md` | **Decisions we must take before coding** |
| `06-feature-backlog.md` | Feature list and the template for adding each new feature |
