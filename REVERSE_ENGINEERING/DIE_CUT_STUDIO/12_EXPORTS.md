# 12 · Exports (all exact 1:1, millimetres)

- **SVG**: `width/height` in mm, `viewBox` in mm, one Inkscape layer `<g>` per kind, optional dimensions layer.
- **PDF**:
  - written with lopdf, version 1.6;
  - page = design (or sheet) + margin, with TrimBox;
  - y is flipped to PDF space;
  - one OCG per kind;
  - spot colours as in 09;
  - multi-page for gang sheets.
- **DXF**: AutoCAD R12 ASCII, `$INSUNITS = 4` (mm); LTYPE and LAYER tables; LINE for two-point lines, POLYLINE / VERTEX / SEQEND for the rest; y up.
- SVG and DXF hold one sheet per file: gang sheets after the first become `name-2.svg`, `name-3.svg` and so on.
- Tests check the SVG size and viewBox, the PDF MediaBox in mm, the CutContour colour space, the OCProperties, one page per gang sheet, the DXF layers, and that every coordinate falls inside the sheet.
- Browser check (2026-12-11): the tuck-end SVG was 211.93 mm wide, which is 201.93 mm (7.95 in) plus 2 × 5 mm margin. The PDF MediaBox was 600.75 pt, the same width.
