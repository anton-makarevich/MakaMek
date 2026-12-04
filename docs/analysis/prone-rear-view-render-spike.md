# Prone Rear-View Render — Requirements Analysis & Spike Findings

Pre-implementation analysis for [#1832](https://github.com/anton-makarevich/MakaMek/issues/1832): render the
prone rows from a rear view so `ProneIdle` / `ProneEnter` / `StandUp` read as "on the ground, face down" at
board size instead of looking like a standing mech seen from above.

Date: 2026-11-28 · Status: spike verdict — **accepted: R (pitch 45°, yaw 180°) as the single prone view.
R is more compact and reads more like a fallen mech while keeping the rear axis; A (65°/180°) was tested and
not selected, and azimuth-turned candidates (yaw 135°) are rejected because they add a non-axis-aligned draw
rotation and make the hex facing ambiguous** · Related:
[#1831](https://github.com/anton-makarevich/MakaMek/issues/1831) (preview image, shared `views` schema),
[asset-pipeline.md](../architecture/asset-pipeline.md) §2.3/§4.2/§4.4/§10,
[blender-render-driver.md](../architecture/blender-render-driver.md) §3/§4,
[mw5-model-extraction.md](mw5-model-extraction.md) §4.3/§4.4,
[animated-mech-integration.md](animated-mech-integration.md) §2/§4,
[unit-preview-render-spike.md](unit-preview-render-spike.md) §3.2.
Results posted to the issue:
[#1832 comment](https://github.com/anton-makarevich/MakaMek/issues/1832#issuecomment-7245836984).

**Implementation status (#1845).** The final package shape uses this view for a **standalone still**,
not an atlas row: the ATLAS/LCT verification packages carry an optional root-level `unit-prone.png`,
rendered from `views.prone` and saved as-is in the same board orientation as `unit.png`, so it is drawn
with the normal facing rotation while a 'Mech is prone. The driver selects one named view per invocation
(`--view prone`); `unit-sprites.json` still contains only Walk/Run and no view metadata. Authored prone
animation is still out of scope.

---

## 1. Clarified requirements (supersede the issue where they differ)

| Item | Issue #1832 | Clarified requirement |
|---|---|---|
| Camera | rear view, `views.prone` pitch ~65°, yaw 180° | **Accepted: `pitch 45° / yaw 180°` (R) as the only prone view.** R is more compact and reads more like a fallen mech. A `65° / 180°` was tested and not selected; it is not a fallback option. The 180° azimuth keeps the mech's forward/back axis aligned with the board, so the runtime draw rotation stays a pure 180° flip and hex facing remains easy to read. **Yaw-azimuth candidates (Q/S/T at 135°) are rejected** even though they show the body length better: they add a 225° draw offset and make facing ambiguous |
| Scale | not restated; board rows are scaled by plan-view extent | **Same tonnage-volume correction as the accepted preview, and the board row's own `pxPerMetre`**: Atlas 100 t = 100 % (`correctionScale = 1.0`, **5.098 px/m** — the standing board render in [animated-mech-integration.md](animated-mech-integration.md) §1.3), Locust ×1.56. The `5.39 px/m` in the measurement tables is the **preview product's** calibration and is kept as a reference only. The prone row must not re-measure volume, own a second correction, or borrow the preview's scale |
| Cell / image size | one cell per atlas; `--fit` union over clips *and* views | **Do not force the top-down cell.** Each view gets its own fitted cell (`--fit` per view, not union). The prone Atlas R is 91 × 104 px vs a standing 91 × 51 px; a shared cell would inflate every standing row by ~2× in atlas area for no visual gain |
| Pose | authored prone clips are out of scope | The spike uses the **same static assembled mesh, pitched 85° face-down** for every view. This isolates the view variable; it is also the hard case. The accepted render is the view proof, and authored splayed limbs will strengthen the prone read in every view |
| Facing | `viewYawDegrees` per clip | **A/R keep `viewYawDegrees = 180°`** (a multiple of 180°, so the sprite's up axis still maps to a hex edge). Candidates with yaw 135 would need 225° and are rejected |
| Pilot set | AS7-D, COM-2D, LCT-1V | **Atlas + Locust** (the local assembled Locust is `LCT-1E`; variants share the chassis mesh). AS7-D and LCT-1E are the same pair used by the preview spike |
| Metadata | `view` + `viewYawDegrees` per clip | Accepted; **also carry per-clip `cellWidth`/`cellHeight`**, because the cell is no longer sheet-wide. Older sheets without either field keep loading |

The rest of the issue stands: per-clip views in the preset/driver, prone rows rendered as part of the
pilot set, the runtime yaw offset, the fallback marker for packages without a prone view, and no authored
prone animation in this work item.

---

## 2. Why the accepted view stays on the rear axis

Facing is a board property, not a render property. The runtime rotates one sprite by `facing × 60`; if the
render camera also turns azimuthally, every frame carries an extra rotation that the player has to undo
mentally to answer "which hex edge is this mech facing?".

| View | Camera | Draw offset | Verdict |
|---|---|---|---|
| **`R`** | pitch **45°**, **yaw 180°** | **180°** — a pure flip, still aligned with the hex axes | **Accepted, the single prone view**: more compact, reads like a fallen mech |
| `A` | pitch 65°, **yaw 180°** | **180°** | Tested, not selected: more top-down and taller cell, no fallback role |
| `B` | pitch 90°, yaw 180° | 180° | Rejected: rotated plan view, no prone read |
| `C` | pitch 90°, yaw 0° | 0° | Rejected: status quo, looks like a standing mech from above |
| `Q`/`S`/`T` | pitch 65/45/30°, **yaw 135°** | **225°** — a quarter-turn offset on top of the flip | **Rejected**: the body reads better in isolation, but the non-axis-aligned facing is the wrong trade for a board token |

The deciding constraint is the board, not the isolated silhouette. A rear view keeps the model's
forward/back axis where the player expects it; a rear-*quarter* azimuth does not. The 225° offset is the
concrete symptom: every prone frame would need a rotation that no other row uses, and the sprite's "up"
would no longer correspond to a hex edge.

This is also why R can still read close to "a standing mech seen from behind" in the rigid-pose proxy: the
camera is deliberately on the rear axis, and the pose proxy has no splayed limbs. R's lower pitch (45°) is
what makes the fallen posture read more convincingly without turning the azimuth. A (65°) was tested and not
selected: it keeps more of the board look but produces a taller cell and reads flatter as a prone pose.
Authored prone clips (`mw5-model-extraction.md` §4.3) are the lever that makes the pose itself read further,
not a camera azimuth.

---

## 3. Spike method

Rendered on Blender **5.2.3 LTS**, Cycles CPU, 48 samples + OIDN, 4× supersampling then a Pillow box
downsample to 1×. Look reused from `tools/blender/scene.py` (`board-look` material, Freestyle silhouette,
`Standard` view transform, transparent film, **ambient world light** — the board preset's `lighting.mode`,
so the gate judges the look the board rows actually ship rather than the preview's directional rig). Only
the camera, the per-view fit and the prone pose are spike-local, because the shipped driver still only has
the top-down camera path — the same finding as [#1831](unit-preview-render-spike.md) §4.

Models (static assembled GLBs, no armature):

| Chassis | File | Extent (m) | Scale |
|---|---|---|---|
| Atlas (AS7-D) | `artifacts/mw5/assemble/AS7-D/AS7-D.glb` | 15.3 × 7.8 × 20.1 | 5.39 px/m, `correctionScale = 1.0` |
| Locust (LCT-1E) | `artifacts/mw5/assemble/Locust/A2M2_Zombie_LCT-1E.glb` | 5.1 × 4.7 × 9.6 | 8.41 px/m (×1.56), `correctionScale = 1.56` |

The scales above are the **preview product's** calibration, which the spike reused so the cells are
comparable with [#1831](unit-preview-render-spike.md). The shipped board rows (and therefore the prone row,
which reuses them) use the board `pxPerMetre` — **5.098 px/m** for the Atlas at the standing render's
coverage — so the measured cell sizes below are ≈5.7 % larger than the shipped board cell.

**Camera convention.** Pitch is measured from horizontal (`90` = straight down, `0` = level); yaw `0` is
the front camera at Blender `−Y`, yaw `180` is the rear at `+Y`. This was verified with idle FRONT/REAR
probes (yaw 0 shows the Atlas cockpit; yaw 180 shows the back), and it is the same convention the preview
spike settled ([#1831](unit-preview-render-spike.md) §1).

**Prone pose.** Rotate the imported mesh 85° about its side axis before normalisation, so the chest faces
down and the body is re-grounded at `z = 0`; then normalise (scale, footprint centre, ground) exactly as the
board path does. The same pose is used for every view. This is the synthesizer's `root-pitch-85` rule
(`asset-pipeline.md` §2.4) applied as a static pose; it is not an authored prone animation.

**Per-view fit.** For each view, project every evaluated vertex onto the camera's right/up axes and size the
canvas to the projected bbox plus a 4 px 1× margin. The camera is placed from a target (not just rotated at
`(0, 0, 3 × cell)`, which misses the model as soon as pitch < 90°) and shifted so the projected bbox centre
is the image centre. The result is one cell per **view**, not one cell per atlas.

**Views rendered.** `A` 65/180, `B` 90/180, `C` 90/0, `R` 45/180, `Q` 65/135, `S` 45/135, `T` 30/135 and a
`SIDE` 0/90 control that proves the pose is lying down. Both poses (`Idle`, `Prone`) were rendered at every
view so the review can compare like with like.

Output is in `artifacts/spike/prone/` and **is not committed** (MW5-derived). The scripts that produced it
(`render_prone.py`, `compose.py`, `compose_candidates.py`, `compose_accepted.py`, `check_yaw.py`,
`measure.py`) live there too, next to the frames, the same way the #1831 spike kept its scripts. The review
images are:

- `sheet-accepted-AS7-D.png`, `sheet-accepted-LCT-1E.png` — **the accepted artefact**: `Idle` C and
  `Prone` R at 1× on a 100 × 86.6 hex.
- `sheet-prone-AS7-D.png`, `sheet-prone-LCT-1E.png` — the issue's A/B/C options at 1× on hex.
- `sheet-candidates-AS7-D.png`, `sheet-candidates-LCT-1E.png` — A and the rejected yaw-135° candidates plus
  the side control, Idle vs Prone at 1×.
- `check-yaw-AS7-D.png`, `check-yaw-LCT-1E.png` — the accepted A/R sprites rotated by the proposed 180° next
  to the standing token, to verify the forward direction.
- `1x/<pose>/<view>.png` — each render at 1×, plus `render-report.json` with the per-view camera and cell.

---

## 4. Results

### 4.1 The A/B/C review gate

The gate: at 1× on a hex background, `ProneIdle` must be distinguishable from `Idle` for both chassis
without reading the status panel. All cell sizes in §4 are measured at the spike's preview scale (Atlas
5.39 px/m); at the board scale they shrink by ≈5.7 %.

| Chassis | Pose | A 65/180 | B 90/180 | C 90/0 |
|---|---|---|---|---|
| Atlas | Idle | 91 × 70 | 91 × 51 | 91 × 51 |
| Atlas | Prone | 91 × 116 | 91 × 117 | 91 × 117 |
| Locust | Idle | 51 × 58 | 51 × 48 | 51 × 48 |
| Locust | Prone | 51 × 93 | 51 × 88 | 51 × 88 |

**Verdict: A is the best of the A/B/C set; B and C are rejected.** A keeps the rear axis, shows the back, and
gives the prone row a clearly different fitted cell from the standing row. B and C are plan views: they keep
the standing silhouette and only change its size/orientation. Product review then selected **R (45/180)** as
the single prone view — it is more compact and reads more like a fallen mech. A was
tested and not selected. The accepted images are `AS7-D/prone/R.png` and `LCT-1E/prone/R.png`
(`sheet-accepted-*.png`).

The rigid-pose caveat is explicit: the proxy has no splayed limbs, so the rear-axis views still read close to
a standing back view in isolation. R's lower pitch is the lever that makes the fallen posture read without
turning the azimuth; authored prone clips are expected to strengthen the pose further, not to change the
camera decision.

### 4.2 The accepted view: R 45/180

| Chassis | Pose | R 45/180 |
|---|---|---|
| Atlas | Idle | 91 × 93 |
| Atlas | Prone | **91 × 104** |
| Locust | Idle | 51 × 69 |
| Locust | Prone | **51 × 87** |

R is the **single shipped prone view**: the prone cell is compact (Atlas `91 × 104`) and the lower camera
makes the body read more like a fallen mech. It keeps `viewYawDegrees = 180°`, so the facing cost is a pure
flip. A (65/180) was tested and not selected; it remains in the candidate sheet as history, not as a preset
option. `sheet-accepted-*.png` shows `Idle` C and `Prone` R at 1×.

### 4.3 Rejected: rear-quarter azimuth (Q/S/T)

| Chassis | Pose | Q 65/135 | S 45/135 | T 30/135 | Side 0/90 |
|---|---|---|---|---|---|
| Atlas | Idle | 83 × 95 | 83 × 108 | 83 × 115 | 51 × 116 |
| Atlas | Prone | 117 × 119 | 117 × 110 | 117 × 95 | 117 × 53 |
| Locust | Idle | 54 × 69 | 54 × 79 | 54 × 83 | 48 × 89 |
| Locust | Prone | 84 × 86 | 84 × 80 | 84 × 71 | 88 × 51 |

These read the lying body better in isolation, but they are the wrong board tokens: yaw 135 embeds a 45°
azimuth, so the runtime offset becomes **225°** and the sprite's up axis is no longer a hex edge. The side
control confirms the pose is flat and proves the rejection is about facing, not about the pose being wrong.

### 4.4 What "not a fixed image size" costs

At the spike's preview scale (5.39 px/m) the prone Atlas R measures **91 × 104 px**; the same spike's
standing Idle row measures `91 × 51`. At the board `pxPerMetre` (5.098) both shrink by ≈5.7 %, so the shipped
prone cell is ≈`86 × 98` versus a `84 × 44` board Idle frame. Drawn 1:1 centred in a `100 × 86.6` hex, the
board-scale prone row still overhangs ≈`11 px` vertically (the Locust row fits at either scale). The
accepted direction:

- **Per-view cells** keep the standing rows at their current size and cost only the prone rows' extra
  atlas area. This is the accepted direction. A shared cell would make every standing row `91 × 104` and
  grow the Atlas row's area ~2×.
- **Fit-to-hex** (scale the prone image down until it fits) would break the "same scaling" requirement: the
  prone Atlas would shrink relative to the standing Atlas, and the volume correction would no longer be
  comparable across poses.
- A fallen mech overhanging its hex vertically is accepted and readable; the compact R cell keeps that cost
  small.

---

## 5. Accepted decisions

> **Final package shape (#1845):** the prone visual ships as the standalone still `unit-prone.png`, not as
> an atlas row. Items 4–5 below describe the spike's original per-clip-cell proposal; the accepted camera,
> pose and scale are unchanged, but there is no per-clip metadata or runtime offset. The render is saved
> as-is in board orientation (no 180° flip), so the prone token faces the same way as `unit.png`.
> The batch driver's view-camera fit now centres the projected silhouette like this spike did; the
> earlier footprint-origin framing pushed the body forward in the hex ([#1889](https://github.com/anton-makarevich/MakaMek/issues/1889)).

1. **Camera.** `views.prone = { pitchDegrees: 45, yawDegrees: 180 }` — R is the **single** prone view:
   more compact and reads more like a fallen mech. There is no alternate prone pitch in the preset. Do **not**
   turn the azimuth (yaw 135/225): the body reads better in isolation, but the 225° draw offset makes hex
   facing ambiguous.
2. **Scale.** Reuse the accepted tonnage-volume chain: Atlas is the fixed 100 t / 100 % reference
   (`correctionScale = 1.0`), other chassis use their stored volume correction, and the prone row uses the
   **board product's** `pxPerMetre`, the same as the standing board row (`5.098` px/m for the Atlas, see
   [animated-mech-integration.md](animated-mech-integration.md) §1.3). The preview's `5.39` px/m calibrated
   the spike measurement only. No second correction, no re-measurement.
3. **Cell.** One fitted cell **per view**, not per atlas. Standing rows keep their current cell and the
   prone R row gets its own — measured `91 × 104` (Atlas) at the preview scale, ≈`86 × 98` at the board
   scale. `--fit` measures per view across every clip that uses it, so an animated prone clip cannot be
   clipped by its own view.
4. **Metadata.** Per clip: `view`, `viewYawDegrees`, `cellWidth`, `cellHeight`. A sheet-level maximum is
   **not** enough for older readers: the v2 crop strides every row by the sheet cell
   (`padding + row × (cellHeight + padding)`), so a 51 px standing row followed by a 104 px prone row is
   read at the wrong offsets. Keep the v2 atlas on a fixed grid (pad every row to the sheet cell, which is
   then a true maximum) **or** ship per-clip cells under a versioned layout (a new sheet `version`) so the
   reader can reject it instead of mis-cropping it. The second option needs a reader change: the current
   `UnitSpriteSheet` model ignores the sheet `version`, so until that check lands a versioned sheet would
   be mis-cropped by older clients; the fallback is the mandatory `unit.png`. See §6.3/§6.5.
5. **Runtime offset.** `viewYawDegrees = (360 − cameraYaw) % 360` relative to the standing top-down row.
   A and R are yaw 180 → **180°**; C is yaw 0 → 0°. The accepted value is a multiple of 180°, so the
   facing rotation stays axis-aligned with the hex. The offset was applied offline to the R sprite
   (`check-yaw-AS7-D.png`, `check-yaw-LCT-1E.png`): the rotated prone forward matches the standing `Idle`
   token's forward for both chassis.
6. **Fallback marker.** A package without a prone row keeps today's static `unit.png` + downed marker. The
   marker is no longer the primary mechanism; it is the degradation path. The rear-view row is
   authoritative when present.
7. **Pose.** Authoring the splayed/breathing prone animation remains out of scope (#1832). The rigid pose
   is the view-proving proxy; authored poses will read better, not worse.
8. **Which clips use the view.** Start with `ProneIdle` only. `ProneEnter` / `StandUp` begin or end in the
   standing view, so putting the whole clip on the prone view changes projection mid-clip. The spike did not
   evaluate that transition; enable it only if the in-game fall/stand-up does not read as a jarring pop
   (the issue's own mitigation).

---

## 6. What the requirements imply for the renderer

This is the work that remains after the spike. The spike-local script is deliberately not the shipped
driver; the shipped driver is still top-down-only, exactly as [#1831](unit-preview-render-spike.md) found.

### 6.1 Preset schema (one mechanism for #1831 and #1832)

```jsonc
{
  "views": {
    "board":    { "pitchDegrees": 90, "yawDegrees": 0 },      // default; standing rows
    "preview":  { "pitchDegrees": 10, "yawDegrees": 0 },      // #1831 product view
    "prone":    { "pitchDegrees": 45, "yawDegrees": 180 }     // accepted prone view (R)
  },
  "clips": {
    "ProneEnter": { "frames": 6, "fps": 12, "row": 4, "loop": false, "view": "prone" },
    "ProneIdle":  { "frames": 4, "fps": 4,  "row": 5, "loop": true,  "view": "prone" },
    "StandUp":    { "frames": 7, "fps": 12, "row": 6, "loop": false, "view": "prone" }
  }
}
```

Rules:

- `clips.<clip>.view` is optional; absent means the default view (`camera`, or `views.board`).
- A clip naming an undefined view is an error. The strict loader keeps rejecting unknown keys.
- `views` is optional; a preset without it behaves exactly as today (every clip uses `camera`).
- Standing rows keep `pitch 90 / yaw 0`; re-rendering them must be pixel-identical.

### 6.2 Driver

- Camera is resolved **per clip** from `clips.<clip>.view`; a mixed-view run writes one `frames/` tree with
  a per-view cell, not one cell for the whole tree.
- `--fit` measures the union over the clips that use **that** view, per view. It must not union the standing
  and prone views; that is the "inflates every cell" cost the issue flags as a risk.
- A pitched camera must be **placed from a target**, not only rotated at `(0, 0, 3 × cell)`. The current
  `add_camera` misses the model by `distance × tan(pitch)` as soon as pitch < 90°.
- The camera's up/right axes, not the world AABB, define the fit. An object's `bound_box` is undeformed and
  a world AABB is not a silhouette; use evaluated vertices projected onto the camera basis.
- The report records, per clip: `view`, `pitchDegrees`, `yawDegrees`, `viewYawDegrees`, `cellWidth`,
  `cellHeight`, and the source frames. `sheet.py` copies them into `unit-sprites.json`.

### 6.3 Sheet metadata

```jsonc
{
  "version": 3,                     // per-clip-cell layout; v2 is a fixed grid
  "cellWidth": 91,                  // sheet-level fallback (and the v2 fixed-grid pitch)
  "cellHeight": 104,
  "animations": {
    "ProneIdle": {
      "row": 5,
      "cellWidth": 91,              // per-clip cell; optional, defaults to the sheet values
      "cellHeight": 104,
      "view": "prone",              // optional, defaults to "board"
      "viewYawDegrees": 180,        // draw offset for this clip (a pure flip)
      "...": "frames, fps, loop, hold, distancePerCycle unchanged"
    }
  }
}
```

- A v2 sheet stays a **fixed grid**: every row is padded to the sheet cell, so the v2 reader's
  `padding + row × (cellHeight + padding)` is correct. A sheet-level maximum does **not** make
  variable-height rows readable by it — a 51 px standing row followed by a 104 px prone row would be read
  at the wrong offsets.
- Per-clip cells (and the variable-height rows they depend on) therefore need a versioned layout — a new
  sheet `version`, with the fixed-grid sheet as the compatibility path. A v2 client must reject the new
  layout and keep the mandatory `unit.png`; that check does not exist yet (the C# model ignores the sheet
  `version`), so until it lands a versioned sheet would be mis-cropped by older clients.
- Older sheets without `cellWidth`/`cellHeight`/`view`/`viewYawDegrees` still load: default to the
  sheet-level cell and `viewYawDegrees = 0`.
- `viewYawDegrees` is a **presentation** value, not a render value: the renderer already produced the pixels
  from that camera; the runtime only needs the draw rotation.

### 6.4 Runtime

- The clip resolver exposes `viewYawDegrees` (0 for every existing clip).
- `UnitControl` uses `facing × 60 + viewYawDegrees` for the draw rotation. The offset is pure presentation
  logic and belongs in `MakaMek.Presentation`, unit-tested; the control only applies the result. The offset
  is relative to the standing row, so the model's `--model-yaw` cancels as long as the prone and standing
  rows use the same one.
- Unit test: for `viewYawDegrees = 180`, facing 0 draws the prone sprite's forward in the same board
  direction as the standing sprite's forward at facing 0; all six facings preserve the relative angle.
- Per-clip cell: `UnitSpriteService` must crop each clip with its own `cellWidth`/`cellHeight` (the atlas
  layout can no longer assume one cell for every row), falling back to the sheet-level cell.
- A package without a prone row is valid and keeps today's static image + marker; a missing/corrupt view
  field is never an error.

### 6.5 Sheet packing

The atlas can keep one row per clip; rows may have different cell sizes **only in a versioned layout** —
a v2 reader strides every row by the sheet cell, so it would crop a variable-height atlas at the wrong
offsets. The row's frames are centred in a row-height equal to the clip cell height, and the metadata
records each clip's cell. Legacy clients stay on a fixed-grid v2 sheet or fall back to `unit.png`. This is
the minimal change to `sheet.py`; the alternative — separate atlases per view — is more files for no
benefit.

---

## 7. Updated acceptance criteria

- [ ] The preset accepts `views` and per-clip `view`, rejects an undefined view, and still rejects unknown
      keys.
- [ ] One driver invocation renders standing rows at 90/0 and prone rows at **45/180** into a single
      `frames/` tree with a per-view fitted cell; the report records the view and cell per clip.
- [ ] `--fit` measures per view, not the union across views. An animated prone row's every frame fits its
      view's cell (no frame touches the edge).
- [ ] `unit-sprites.json` records `view`, `viewYawDegrees` (**180** for the prone row), `cellWidth` and
      `cellHeight` per clip; older sheets without them still load.
- [ ] The runtime applies `viewYawDegrees` in the draw rotation, covered by a `MakaMek.Presentation` unit
      test (no UI test), and the rotated sprite keeps the hex facing readable.
- [ ] At 1× on a hex background, the accepted `ProneIdle` row (R 45/180) is the shipped artefact for Atlas
      and Locust. There is no alternate prone pitch. Yaw-135° candidates are recorded as rejected for facing
      ambiguity, not for silhouette quality.
- [ ] Standing rows are unchanged: re-rendering `Idle`/`Walk`/`Run` after the change is pixel-identical to
      the current output.
- [ ] A package without a prone view degrades to the static image + marker and never fails to load.
- [ ] The prone Atlas R (91 × 104 at preview scale) overhanging the 100 × 86.6 hex by 17 px vertically is a
      recorded, reviewed decision, not an accident.
- [ ] No MW5-derived file is committed.

---

## 8. Risks and open questions

| Risk | Mitigation |
|---|---|
| R's lower pitch is a larger projection change when falling | Accepted because R reads more like a fallen mech and is more compact; measure one fall in-game |
| R's rigid-pose read is still too close to a standing back view | Authored prone clips (splayed limbs, dropped pelvis) are the remaining lever; re-run the review on the authored clip |
| The yaw-135 idea recurs because it reads better in isolation | Record the facing cost: 225° offset, non-axis-aligned up, ambiguous hex facing. The board artifact must keep the rear axis |
| Wrong by 180° — prone mech faces backwards | `viewYawDegrees = 180°`; assert the facing convention in the Presentation unit test and eyeball one fall in-game |
| Non-square prone cell rotates off-centre | `UnitControl` rotates the whole cell about `(0, 0)`; a 91 × 104 prone cell must keep its pivot at the cell centre (or the control's existing offset must be re-derived). Review one fall in-game, not only the pure angle test |
| Per-view cells complicate the sheet/runtime | The sheet-level cell stays as a fallback; each clip carries its own cell. The crop contract becomes "clip cell ?? sheet cell" and is unit-tested |
| Prone Atlas overhangs the hex vertically | Accepted for a fallen unit; the compact R cell overhangs only 17 px. Record it and review at 1×; fit-to-hex is the alternative, at the cost of relative size |
| `views` and `preview` schemas diverge from #1831 | One `views` block, one `clips.<clip>.view`; #1831's preview is one named view, not a second mechanism |
| Licensed output leaks into the repo | Same rule as every other row: tooling ships, renders do not; `not-redistributable` refuses the pack; nothing under `artifacts/` is committed |

---

## 9. Licensing

Unchanged. The prone renders are MW5 derivatives like every other row: local packs only, never `data/` or a
published release ([asset-pipeline.md](../architecture/asset-pipeline.md) §8). The generator and the preset
schema ship; the pixels do not.
