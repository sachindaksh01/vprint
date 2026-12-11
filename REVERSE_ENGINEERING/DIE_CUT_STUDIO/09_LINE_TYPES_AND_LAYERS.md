# 09 · Line types and layers

| Kind | Screen | PDF | SVG layer | DXF layer (ACI colour, linetype) |
|---|---|---|---|---|
| Cut | blue solid | Separation **CutContour** (100 % M alternate), 0.25 mm | `cut` | CUT (5, CONTINUOUS) |
| Crease | red dashed 3/1.5 mm | Separation **Crease** | `crease` | CREASE (1, DASHED) |
| Perforation | purple dotted | Separation **Perforation** | `perf` | PERF (6, DOTTED) |
| Glue | grey, filled 25 % | 45 % K stroke, 12 % K fill | `glue` | GLUE (8) |
| Bleed | green | CMYK green | `bleed` | BLEED (3) |
| Guide | cyan dotted | CMYK cyan | `guide` | GUIDE (4, DOTTED) |

In the PDF every kind is on its own optional-content group (layer). Guides are left out of exports unless asked for. The gang sheet includes them when crop marks are on.
