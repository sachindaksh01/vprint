# 06 · Dimension rules and validation

- Every parameter has a default, a minimum and a maximum (`params.rs`). The UI clamps as you type (`Num`). The engine clamps again and says what it changed (`Params::resolve` → `problems`, shown in the yellow bar).
- **Outer / Inner**: `measure = inner` adds two card thicknesses to L, W and H (`templates::outer`). The RSC uses the board thickness (`tCorr`) instead of card.
- Geometry that cannot be built is refused with a reason, never drawn wrong. Examples:
  - tuck tongue longer than 0.45 H;
  - pillow H > 0.8 W;
  - gift card bigger than the panel;
  - gang sheet margins leaving no room.
- An odd mix of sizes may be refused, but only with a sentence that explains why. `templates::tests::every_template_builds_across_its_range` builds every template at its minimum, maximum, default and a skinny mix.
- Common parameters: card thickness `t`, default 0.457 mm (0.018 in), range 0.1–8 mm; bleed, default 3.175 mm (0.125 in), range 0–10 mm.
