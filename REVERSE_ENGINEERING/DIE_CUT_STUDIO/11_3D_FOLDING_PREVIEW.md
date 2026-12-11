# 11 · 3D folding preview (`fold3d.ts`, `Fold3DView.tsx`)

- Built only from the panel tree. Each panel's world transform is its parent's transform followed by a rotation about its hinge (Rodrigues), through the angle × fold amount.
- Hinges are oriented with the panel on their left in y-down coordinates. Turning by −angle carries every panel away from the viewer, so the printed side ends up outside. Checked in the browser: with black card, a closed tuck box shows only black outside.
- Rendering uses a 2D canvas: orbit camera (yaw / pitch), perspective, painter's order by depth, Lambert shading, and the printed or inside colour depending on which side faces the camera.
- Controls:
  - Closed↔Open slider;
  - 6 card colours;
  - drag to orbit, wheel to zoom;
  - Reset view;
  - Download PNG (saved through the `diecut_save_png` command, which accepts only PNG bytes and a `.png` path).
- Curved folds (pillow) and flat pieces set `fold3d = false`. These are shown flat, with a note.
