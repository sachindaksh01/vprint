# 14 · Projects and My templates

- **Project `.vdie`**: JSON `{ format: "vprint-diecut", version: 1, name, template, values (mm, resolved), unit }`.
  - Only the template id and values are stored; the geometry is rebuilt on open, so a reopened project is exactly the saved design.
  - Opening refuses: a different format, a newer version, or an unknown template.
  - Test: `round_trip_rebuilds_the_same_geometry`.
- **My templates**: named presets in localStorage (`unikit.diecut.mine`). They appear as a library category, open in the editor, and can be removed.
