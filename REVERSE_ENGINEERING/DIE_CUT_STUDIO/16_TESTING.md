# 16 · Testing

`cargo test -p unikit-diecut`: **38 tests pass**. Clippy is clean.
- geometry: arcs true to radius, sagitta direction, offset, rounded-rect area, transforms;
- model: hinge → crease, outline → cut, T-junction split, slits;
- params: clamping and problems;
- every template builds across its range;
- reference flat sizes (tuck, pillow, tray);
- tuck crease length; reverse-tuck lid placement; tongue refusal;
- tray lid clearance and hinged lid parent; RSC flat size;
- cards: slits, fold, refusal, tag ring, every shape, belly-band glue and tuck;
- every built catalog entry generates at its library size and options with no problems and no overlapping panels;
- character head on the front panel only; desk calendar cuts twelve cards; advent 24 perforated doors;
- dodecahedron: 12 faces, 19 edge pairs, 19 glue tabs; gable handle strips meet when folded;
- exports (SVG / PDF / multi-page PDF / DXF); gang packing; project round trip.

UI: `tsc -b` is clean. Browser run on 2026-12-11 against the real engine, through a temporary HTTP bridge since removed:
- library 109 cards, 15 built with real thumbnails;
- tuck end readout 7.70 × 7.30 / 7.95 × 7.55 in;
- L change, clamping, mm, tongue error, window cut;
- SVG / PDF / DXF single and full-sheet exports written and checked;
- gang sheet 21 pieces on 4 sheets; 4-page PDF and per-sheet SVG / DXF;
- project save and reopen; My templates save and open;
- PNG mockup; 3D fold of tuck box and hinged-lid tray;
- no console errors.

Second pass (2026-12-11): library 109 built cards with thumbnails; sizes follow the global unit (checked in cm); the Die Cut in/mm toggle is gone; gable box 2D and 3D checked.

Not yet run inside the real Tauri window.
