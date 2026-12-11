# 10 · 2D renderer (`DielineCanvas.tsx`)

- SVG drawn at true scale in mm, inside a transform `translate · scale` where scale is px per mm.
- Line widths and dash lengths are divided by the scale, so they stay the same on screen at every zoom.
- Wheel zooms about the cursor (×1.15 a step, 5 %–200× limits). Drag pans. Double-click or **Fit** fits the design. **1:1** shows true size (96 px = 1 in). The zoom % is relative to true size.
- It refits only when the template or the canvas size changes, so typing a size does not jump the view.
- Panels are drawn as faint fills under the lines; hovering one names it.
- Dimensions are drawn with ticks and labels in the current unit.
- The gang-sheet mode draws the sheet and its margin.
