# 08 · Template formulas (Vprint's own)

L, W and H are outside sizes; inside sizes first add 2t. Tolerances in tests are ≤ 0.01 in.

**Straight / reverse tuck end, glue-end carton (`carton.rs`)**
- Panel row: glue | back L | side W | front L | side W. Glue flap 0.5 in (verified against the reference flat width 2L + 2W + 0.5).
- Tuck lids are W deep. A rounded tongue is added: `tongue`, where 0 means auto = min(0.55 in, 0.4 H). It is refused if > 0.45 H.
- Flat height = H + 2(W + tongue) (verified: 5 + 2(0.6 + 0.55) = 7.30).
- Dust flaps are min(0.45 L, max(W, 8 mm), W + tongue) deep, tapered.
- Thumb notch radius is min(0.2 L, 9.5 mm, 1.2 W), at least 3 mm. Straight: front top and bottom. Reverse: front top and back bottom.
- Glue-end (sealed) carton: an outer flap W − t on one panel and an inner flap 0.6 W on the other. **UNVERIFIED** against the reference.
- Options: window cut (front), Euro hanger slot (back).

**Pillow box (`pillow.rs`)**
- Glue 5/8 in | face W | face W, height L.
- Each end is a lens between a crease arc and a cut arc, both with sagitta H/2.
- Flat = (glue + 2W) × (L + H) (verified 7.625 × 6.70).
- H must be < 0.8 W.

**Open tray, Tray + Lid, Hinged-lid tray (`tray.rs`)**
- Base L × W; four walls H high.
- Glue flaps on the ends of the L walls: depth min(H − clearance, 0.45 W), tapered.
- Flat = (L + 2H) × (W + 2H) (verified 12 × 10).
- Lid grows by 2(t + clearance) each way. Hinged lid is W + t deep, off the back wall, with a front tuck of min(0.75 H, 1 in) and side flaps. **UNVERIFIED** proportions.

**Open sleeve (`sleeve.rs`)**: glue | W | H | W | H, L long; optional half-round thumb cuts. **UNVERIFIED**.

**RSC (`rsc.rs`)**
- Joint 1.25 in | L | W | L | W, height H.
- Flaps W/2 top and bottom; slot width 6.35 mm.
- Flat = (joint + 2L + 2W) × (H + W). This is the FEFCO 0201 convention, not read from the reference.

**Cards (`cards.rs`)**
- Gift-card holder: 2L × W book fold; four corner slits for an 85.6 × 53.98 mm card.
- Place card: L × 2W, one crease.
- Belly band: L + glue overlap, or a tuck tab and slit.
- Gift tag: luggage / ticket / scallop / rounded, hole, separate reinforcing ring.
- Bookmark: rounded / pointed / scallop, tassel hole.
- Proportions (chamfers, scallop pitch, hole positions) are Vprint's own. **UNVERIFIED**.
