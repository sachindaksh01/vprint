# 05 · Editor controls in Vprint

Every control in the editor does something; none of them is a placeholder.

| Control | What it does |
|---|---|
| Templates / editor / Gang sheet tabs | switch view; the editor tab is named after the open design |
| in / mm | display unit; values are kept in mm; remembered (`unikit.diecut.unit`) |
| Parameter cards (one per group: Dimensions, Flaps, Thumb notch, Features, Material…) | generated from the template's `ParamSpec`s: lengths, counts, choices (segmented or drop-down) and flags |
| Reset / Defaults | back to the library entry's starting sizes / to the engine defaults |
| Layers | show/hide each line type present, plus dimensions; hidden layers are also left out of exports |
| Paper fit | sheet + gutter → "N up" (¼ in margin, every copy the same way round) |
| Export Single / Full sheet + PDF · SVG · DXF | 1:1 files; Full sheet packs N copies through the gang engine |
| + Add to gang sheet | puts the current design and values on the gang list |
| Save project… / Open project… | `.vdie` project file |
| Save to My templates | named preset in localStorage (`unikit.diecut.mine`) |
| 2D dieline / 3D fold | switch the canvas |
| 2D canvas | wheel zoom about the cursor, drag to pan, double-click or Fit, 1:1 true size, panel name on hover |
| 3D canvas | drag to orbit, wheel zoom, Closed↔Open slider, card colour swatches, Reset view, Download PNG |

Not built (listed in 17): the reference's "print the card colour" fill, Print & Cut artwork upload, and the size run (also unfinished on the reference).
