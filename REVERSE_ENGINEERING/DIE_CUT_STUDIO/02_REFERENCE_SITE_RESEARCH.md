# 02 · Reference site research (diecutstudio.com, 2026-12-11)

Method: the public pages were read in the built-in browser (gallery, editor, docs, gang sheet). Only behaviour, labels, option sets and the flat sizes the site displays were recorded. No source code, images or assets were downloaded or reused.

## Gallery
- 107 cards in 9 sidebar categories: All 107, Boxes 45, Animals 38, Calendars 19, Envelopes & Cards 4, Tags & Wraps 9, Display Cards 4, Party 22, Decor 4. One card can sit in more than one category.
- The docs page says "104 parametric templates across 8 categories". It also names Roll-End Mailer and Flip-Top Mailer, which have no gallery card. Vprint's catalog has 109 entries: the 107 cards plus those 2.
- Editor URL pattern: `/editor?model=<id>&L=&W=&H=` plus option parameters. Option presets make the variants; for example the Mini Bottle Box is `tuck-end` with the window cut turned on.

## Editor controls (observed)
Units in/mm; Outer/Inner measure; L, W, H; material thickness (default 0.018 in); bleed (0.125 in); card colour swatches with "print the card colour"; flaps Auto/Custom; tuck tongue ("Auto is 0.55 in. Allowed 0.55 to 2.5 in"); thumb notch top/bottom; window cut (front panel); Euro hanger slot (back panel); layer toggles Bleed / Glue area / Crease-Fold / Cut-Trim / Dimensions; Print & Cut artwork upload; paper fit ("how many up") on Mat 12×12, Mat 12×24, Letter, Legal, Tabloid, 12×18, 13×19, A4, A3, A2, SRA3, SRA2 with a gutter; export (exact 1:1) as Single or Full sheet in PDF / SVG / DXF; "+ Add to gang sheet"; size run (marked coming soon); 3D preview with a Closed↔Open slider and a PNG mockup.

Line colours: bleed green, glue grey, crease red dashed, cut blue.

## Gang sheet page (observed)
Sheets: Print Then Cut Letter/A4, Mat 12×12 / 12×24, Letter, A4, A3, 12×18, Tabloid, 13×19. Units in/mm, gap 0.15 in, margin 0.25 in, allow turning, crop marks; exports PDF/SVG/DXF. Help text: pieces are packed largest first and turned when that fits more.

## Flat sizes read from the reference (used as test oracles)
| Template | Input (in) | Reference flat | Vprint |
|---|---|---|---|
| Straight tuck end | 3 × 0.6 × 5 | 7.70 × 7.30 (7.95 × 7.55 with bleed) | same (test `straight_tuck_flat_size_matches_the_reference`) |
| Pillow box | 5.5 × 3.5 × 1.2 | 7.63 × 6.70 (7.88 × 6.95 with bleed) | same (test `pillow_flat_size_matches_the_reference`) |
| Open tray | 8 × 6 × 2 | 12 × 10 (12.25 × 10.25 with bleed) | same (test `open_tray_matches_the_reference`) |
