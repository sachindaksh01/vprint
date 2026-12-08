# Feature Backlog

> The owner adds features one at a time. For each one we fill the **Feature Card** below *before* any code, so the design is agreed first.

## How we add a feature
1. Owner describes the feature (plain words are fine).
2. We write a Feature Card (copy the template).
3. We check it against existing tools: can it reuse the page-list / layout / writer parts?
4. Open questions answered → status `Ready`.
5. Build: tool module + tests + docs → status `Done`.

## Status values
`Idea` → `Specified` → `Ready` → `In progress` → `Done`

## Global settings (seen in the owner's reference screen)
| Setting | Notes |
|---|---|
| Units | mm / inch / pt, applies to every tool |
| Size Tolerance | allowed difference in points when comparing page sizes (default 0) |

## Backlog
> Source: the owner's list of tools (screenshot, 2026-12-08). Names only; **behaviour of each tool is still to be specified by the owner and written in its Feature Card.** One-line notes are my guesses and must be confirmed.

| ID | Feature | Group | Status | Notes (to confirm) | Card |
|---|---|---|---|---|---|
| F-001 | PDF View | Core | Idea | Open and preview a PDF (viewer used by all tools) | — |
| F-002 | Multiple Copies | Layout | Idea | Place several copies of a page/file on a sheet | — |
| F-003 | Centre Pin | Layout | Idea | Centre-pin (saddle) arrangement of pages | — |
| F-004 | Single Copy | Layout | Idea | Single copy layout | — |
| F-005 | Gang | Layout | Idea | Gang several jobs/files on one sheet | — |
| F-006 | Signature | Layout | Idea | Signature (folded sections) imposition | — |
| F-007 | Tile | Layout | Idea | Tile a page across several sheets or fill a sheet with tiles | — |
| F-008 | Manual | Layout | Idea | Manual placement of pages on a sheet | — |
| F-009 | Add Text | Edit | Idea | Add text to pages | — |
| F-010 | Blanks | Pages | Idea | Insert / manage blank pages | — |
| F-011 | Combine | Pages | Idea | Combine files or pages | — |
| F-012 | Scale | Transform | Idea | Scale page content | — |
| F-013 | Resize | Transform | Idea | Change page size | — |
| F-014 | Split | Pages | Idea | Split a PDF into several files / split pages | — |
| F-015 | Join | Pages | Idea | Join PDFs | — |
| F-016 | Rotate / Flip | Transform | Idea | Rotate or mirror pages | — |
| F-017 | Pages | Pages | Idea | Extract, reorder, delete pages | — |
| F-018 | Duplicate | Pages | Idea | Duplicate pages | — |
| F-019 | SS - Perfect | Layout | Idea | Saddle-stitch and perfect-bound booklet | — |
| F-020 | Shapes | Edit | Idea | Draw shapes on pages | — |
| F-021 | Blank PDF | Create | Idea | Create a blank PDF of a chosen size | — |
| F-022 | Opacity | Transform | Idea | Change opacity of page content | — |
| F-023 | Image to PDF | Convert | Idea | Convert images to PDF | — |
| F-024 | PDF to JPEG | Convert | Idea | Render PDF pages to JPEG | — |
| F-025 | Optimize PDF | Optimise | Idea | Reduce file size / optimise | — |
| F-026 | Labels | Layout | Idea | Label sheets | — |

Start order: **not decided yet** (owner will say which tool comes first).

## Feature Card template
```
ID:            F-00X
Name:
Who needs it:  print shop / office / both
Problem:       what the user wants to achieve
Input:         files, page ranges, settings
Output:        file(s), preview, report
Steps (user):  1. … 2. … 3. …
Rules / maths: exact behaviour, formulas, defaults
Edge cases:    encrypted, mixed sizes, rotated, huge files, errors
Performance:   target time / memory
UI:            screen, controls, preview needed?
Depends on:    other features or libraries
Tests:         fixtures and expected results
Open questions:
Status:
```

## Tool module contract (so every feature fits the same shape)
- Has an `id`, a name and a settings schema (validated).
- `plan(settings, inputs) -> Plan` — pure, fast, no file writing, used for the preview.
- `run(plan, progress, cancel) -> Outputs` — does the real work.
- Declares which PDF backend functions it needs (read, copy pages, write).
- Ships with unit tests, golden tests and a docs page.
