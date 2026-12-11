# 07 · Geometry engine (`crates/unikit-diecut`)

Units are mm. Flat coordinates are y-down, the same as SVG.

1. **`geom.rs`**: points, affine matrices, arcs (degrees, y-down), sagitta arcs, cubic Béziers, rounded rectangles, area / centroid / bbox, point-in-polygon, segment intersection, self-intersection test, polygon offset (mitre with bevel), length.
2. **`model.rs`**: a template does not draw lines. It lays down **panels**: a polygon, a parent, a hinge and a fold angle. `Draft::finish(bleed)` then:
   - splits every edge at T-junctions;
   - makes an edge a **crease** where it lies on a hinge, straight or curved (`hinge_path`);
   - makes an edge **cut outline** where only one panel owns it;
   - makes a shared edge that is not a hinge an inner **slit**;
   - chains the outline into loops;
   - offsets the outer loops by the bleed, and adds the glue areas and extra cuts, perforations and guides.

   It returns a `Dieline`: lines by kind, panels, dimensions, pieces, the size with bleed, the cut size, warnings and a `fold3d` flag.
3. Because creases come from the same hinges the 3D view folds about, the 2D and 3D views always agree.
4. **`params.rs`**: specs (Len / Count / Choice / Flag), clamping and problems.
5. **`templates/`**: one module per family. Each implements `Template { id, name, summary, params, build }`.
6. **`export.rs`**, **`sheet.rs`**, **`project.rs`**: see 12–14.
7. **`lib.rs`**: `catalog_json`, `template_info`, `generate(id, values)`.

Adding a template means writing one `build` function that lays out panels. Cut and crease classification, bleed, exports, gang sheet and 3D all follow from the panels.
