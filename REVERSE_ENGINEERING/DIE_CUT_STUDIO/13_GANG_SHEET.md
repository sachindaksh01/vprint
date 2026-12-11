# 13 · Gang sheet (`sheet.rs`, Gang sheet tab)

- Items are a template, its values and a number of copies.
- Pieces are packed largest first into rows. Each piece is turned 90° when that adds less row height, if turning is allowed.
- A new row starts when the current one is full, and a new sheet when the rows run out.
- The gap is kept between pieces and the margin to the edge.
- Pieces bigger than the usable sheet are reported, not dropped silently.
- `compose()` turns one sheet into a single `Dieline` (all layers kept, plus crop marks as guides), so the normal exporters handle it.
- UI:
  - sheet list (Print Then Cut, mats, Letter, Legal, Tabloid, 12×18, 13×19, A4–A2, SRA3, SRA2, custom);
  - gap, margin, turning, crop marks;
  - copies per design; sheet pager;
  - PDF / SVG / DXF export.
- The list is remembered (`unikit.diecut.gang`).
- Tests check that no two pieces overlap (including the gap), that every piece stays inside the margin, and that oversize pieces are reported.
- Limitation: shelf packing, not true nesting (see 17).
