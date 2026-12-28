# Blender sprite driver

Headless Blender renders top-down board sprites from a 3D mech model. The driver builds the whole
scene from a preset on every run; there is no `.blend` input and nothing is hand-edited between runs.

Design and contract: [../../docs/architecture/blender-render-driver.md](../../docs/architecture/blender-render-driver.md).
The look lives in [board-topdown.json](board-topdown.json).

> **Spike layout.** Everything for this experiment lives in `tools/blender/` - driver, preset and this
> README - so it can be removed in one go if the verdict is negative. The design docs describe the
> eventual layout (`presets/board-topdown.json` at the repository root); the preset simply sits next to
> the driver for now. `artifacts/` stays at the root and is gitignored.

```
tools/blender/
  render.py    entry point: arguments -> scene build -> render -> verify outputs -> JSON report
  scene.py     camera / lights / materials / Freestyle / output settings / animation helpers
  preset.py    preset loading and strict validation (unknown keys are errors)
  sheet.py     atlas, contact sheet, clips.csv/json, GIF previews (Pillow; not used by the render path)
  preview.py   front-preview assembly: downsample, luminance, alpha bbox, unit-preview.json (Pillow)
```

## Requirements

Blender **5.2 LTS** (pinned; the driver refuses another major version). Cycles CPU — no display
server, no GPU, no EGL.

Blender is installed on the dev machines and CI, but it may not be on `PATH`. A missing bare `blender`
command is a PATH issue, not a missing install: resolve the executable locally (for example via a local
`$env:BLENDER` variable or the OS install record) and pass it explicitly. Never commit a machine-specific
tool path.

```bash
# Any machine/CI: use your installed executable (this example assumes it is on PATH)
blender -b --factory-startup --version
```

## Usage

```bash
blender -b --factory-startup -noaudio \
        --python-exit-code 1 \
        -P tools/blender/render.py -- \
        --model  artifacts/models/AS7/model.glb \
        --preset tools/blender/board-topdown.json \
        --scale  5.460 \
        --fit \
        --supersample 4 \
        --out    artifacts/sprites/AS7 \
        --clips  Walk \
        --static-pose Idle \
        --report artifacts/sprites/AS7/render-report.json
```

Output layout:

```
<out>/frames/<clip>/<frame:03>.png     # RGBA clip frames, already at output.cellWidth x cellHeight
<out>/frames-static/001.png            # one static pose (unit.png source), with --static-pose
<out>/frames-preview/001.png           # one front preview (unit-preview.png source), with --preview
<out>/frames-parts/<clip>/<frame:03>.png  # flat part-id masks, only with --part-masks
<out>/frames-parts-static/001.png      # static part-id mask, with --static-pose --part-masks
<out>/frames-parts-preview/001.png     # preview part-id mask, with --preview --part-masks
<out>/render-report.json               # only with --report
```

The last line printed to stdout is a JSON report including `appliedScale`, the Blender version,
engine/samples, the frame list and the model's measured metrics. Blender can exit `0` with partial
output, so the driver verifies every expected frame exists before exiting.

| Flag | Meaning |
|---|---|
| `--model` | glTF/GLB to render (required) |
| `--preset` | preset JSON (required) |
| `--scale` | **required**, pixel space: after it, 1 model unit = 1 px, so `ortho_scale` is simply the larger cell dimension and frames the sprite directly |
| `--out` | output directory (required) |
| `--clips` | comma-separated clip names from the preset (default `Walk`). On an animated model each name resolves to the glTF animation of the same name; a missing clip fails the run instead of rendering a static pose |
| `--view NAME` | render the run from a named `views` entry (for example `prone`). One invocation uses one camera; the prone token is a separate still render |
| `--report` | write the JSON report to this path as well |
| `--frame N` | render a single output frame per clip (static sprite / smoke test) |
| `--samples N` | override the preset sample count |
| `--resolution N` | render an N×N cell instead of the preset's or the fitted one — local inspection only |
| `--fit` | size the cell to this model's plan-view projection (+2 px margin at 1×, rounded up to a multiple of the supersample factor) instead of a fixed cell. Measured over **every rendered frame**, so an animated pose cannot be clipped. Each unit ships its own canvas and is drawn 1:1, centred in the hex |
| `--supersample N` | render N× the cell size (with `--fit`, 83×42 → 332×168 at 4×). `--scale` stays in 1× pixel space; the light rig and the Freestyle thickness scale with N so the look is preserved. The pipeline downsamples back to the cell size |
| `--engine cycles\|eevee` | `cycles` is the reproducible path; `eevee` needs a display and is local-only |
| `--lighting lights\|ambient\|flat` | override `lighting.mode`: `lights` = camera-parented area rig, `ambient` = uniform world light (no cast shadows, soft occlusion only), `flat` = emissive material, no lighting at all (silhouette + outline only). Validated with the override applied, so `lights` still requires a non-empty rig |
| `--device cpu\|gpu` | Cycles device; `cpu` for anything reproducible |
| `--no-outline` | disable the Freestyle outline |
| `--save-blend PATH` | keep the generated scene for inspection |
| `--part-masks` | also render the flat destroyed-part ID pass into `frames-parts/<clip>/<frame>.png` (or `frames-parts-static` / `frames-parts-preview` for a still): same camera, `--fit` cell, frame schedule and view as the beauty frames |
| `--part-palette PATH` | bone→part table for the ID pass (default `part-palette.json` next to the driver) |
| `--static-pose CLIP` | render one still from that clip's first pose into `frames-static/001.png` (and `frames-parts-static/001.png` with `--part-masks`); it becomes `unit.png` and is never an atlas row |
| `--preview` | render one non-board UI preview from the preset's `preview` block into `frames-preview/001.png`: front view, fixed canvas, no clips/atlas. `--fit`/`--resolution` are rejected; the idle pose is used automatically on animated models |
| `--model-yaw DEG` | yaw for models exported in a different facing. Canonical static models need `0`; animated MW5 models are exported in source space (facing +X). Board sprites face +Y on screen and need **90** (`modelYawDegrees` from the assembly report); canonical preview and prone views expect the model to face −Y and need **−90** |

Exit codes: `0` ok, `2` bad arguments, `3` missing input, `4` invalid preset or failed verification.

## Animated clips and sheets

An assembled animated model carries one glTF animation per clip, named with the canonical vocabulary
(`Walk`, `Run`, …). `--clips Walk` resolves the action of that name; the preset's `frames`/`fps` decide the
shipped sampling, not the source rate.

```bash
blender -b --factory-startup -noaudio --python-exit-code 1 \
        -P tools/blender/render.py -- \
        --model  artifacts/mw5/assemble/AS7-D/AS7-D.animated.glb \
        --preset tools/blender/board-topdown.json \
        --scale  5.098 --model-yaw 90 --fit --supersample 4 \
        --clips  Walk,Run \
        --static-pose Idle \
        --out    artifacts/spike/anim/AS7-D \
        --report artifacts/spike/anim/AS7-D/report.json

python tools/blender/sheet.py \
        --frames artifacts/spike/anim/AS7-D/frames \
        --report artifacts/spike/anim/AS7-D/report.json \
        --assembly artifacts/mw5/assemble/AS7-D/AS7-D.animated.assembly.json \
        --preset tools/blender/board-topdown.json \
        --out artifacts/spike/anim/AS7-D \
        --frames-out artifacts/spike/anim/AS7-D/frames-1x \
        --name AS7-D
```

What the driver does with a clip:

- Pins the scene to 30 fps **before** the glTF import, so a glTF time of `t` seconds becomes source frame
  `t × 30` on every machine.
- Samples the action's key range for the preset's output frame count, using subframes: `Walk` is 60 source
  poses but ships 10 frames at 12 fps. Loop clips (`loop: true`) sample the full period **excluding** the
  endpoint (stage 1 removed the duplicate closing key), so the wrap interval matches the others; non-loop
  clips keep the inclusive endpoint.
- Resets every pose bone and detaches NLA tracks before each clip, so a second clip cannot inherit bones the
  first one did not animate.
- Measures `--fit` from the evaluated (deformed) mesh per clip, with that clip's action active.
- Fails with exit `4` when the model has animations but the requested clip is not among them.

`sheet.py` (Pillow, `pip install pillow`) box-downsamples the 4× frames to 1× and writes:

```
unit-sprites.png / .json      # one row per animated clip, 2 px gutters, power-of-two, cell size + clip metadata
unit-parts.png / .json        # destroyed-part id atlas (same cells + a static cell), with --frames-parts
unit-mask-palette.json        # shared destroyed-part palette for every mask view, with --frames-parts
unit.png                      # static pose, from frames-static/001.png
unit-prone.png                # optional prone still; rendered with --view prone and saved separately (not by sheet.py)
contact-sheet.png             # static pose + every clip/frame labelled, neutral and hex backgrounds
clips.csv / clips.json        # source asset, source fps/frames, shipped fps/frames, root motion, loop closure
preview-<clip>.gif            # 4× motion sanity check
frames-1x/<clip>/<frame:03>.png  # the downsampled 1× frames, when --frames-out is given
```

`unit-sprites.json` (schema `version: 2`) carries, per clip, a `distancePerCycle` in
`distanceUnits: "spritePixels"`: the sampled foot-contact stride from the assembly report's
`footGait.correctedStrideMeters` (falling back to the root endpoint, then `rootMotionMeters`) multiplied
by the report's `appliedScale`. The `footGait` block records the shipped-frame contacts and their slip
and is read from the `source_clips` entries of the `--assembly` JSON, which the assembler fills in with its
default probe count (`10`). `clips --probe --shipped-frames N` prints the same diagnostics for inspection, but
`sheet.py` never reads that standalone report. The sheet also records the render provenance
(`preset`, `appliedScale`, `supersample`, `modelYawDegrees`). A repeated
`--distance-per-cycle Walk=43.9` overrides one clip after visual calibration; without an override the
value is computed.

### Destroyed-part masks

`--part-masks` adds a second, unlit pass in the **same invocation**: same camera, `--fit` cell, frame
schedule and view, so mask pixels line up with the sprite pixels by construction. A flat emission material
per part is assigned to each face by its **dominant vertex group**, using the canonical table in
[part-palette.json](part-palette.json) (bone patterns are globs); rigged attachments inherit their mount
bone. The pass has one
sample, a 0.01 px box filter, no denoise and no Freestyle, and renders `(partId, 0, 0)` per pixel.
The same flag works with `--preview` and with the prone still (`--view prone --static-pose Idle`); render
still masks from the animated assembly (which carries the skeleton vertex groups), not the unskinned
static GLB. `parts.py` assembles a still mask into `unit-<view>-parts.png` + `.json` and build-only palette evidence
`unit-<view>-mask-palette.json`:

```bash
python tools/blender/parts.py --kind prone \
        --mask-frame artifacts/.../prone/frames-parts-static/001.png \
        --report artifacts/.../prone/report.json \
        --image artifacts/.../sheet/unit-prone.png \
        --out artifacts/.../sheet --name AS7-D --mask-dilation 2 --shared-palette
```

The pair uses the geometry schema of `unit-parts.json` (`cellWidth/Height`, `rects`, `animations: {}`,
`static`; **no** `palette`), with the mask image at the shipped still's dimensions and `rects` measured in
that still's cell coordinates. The render report still records the palette used to encode the pixels; the
build-only `unit-preview-mask-palette.json` / `unit-prone-mask-palette.json` keeps that evidence next to the
still so the batch can verify all views share one mapping before staging. `--shared-palette` also promotes
the mapping to the package's `unit-mask-palette.json` for a standalone still render; if that file already
exists, its mapping must match or the run fails instead of overwriting it.

`sheet.py --frames-parts …` turns those frames into `unit-parts.png` (same cell grid as the sprite
sheet plus one static row, both padded to a common power-of-two size), `unit-parts.json` (geometry only:
per-part **rects** in static-cell coordinates, rows, static cell) and the one shipped
`unit-mask-palette.json` (`{ "palette": { ... } }`) for the whole package. It mode-downsamples 4× blocks
(never averages ids) and dilates each limb by `--mask-dilation` pixels (default 1) into the background and
the adjacent torso seam, because the Freestyle stroke and AA fringe live outside the flat id.

Arms are restricted to the **outside** of the torso: `Clavicle_*` (the shoulder) maps to the side torso,
and shoulder faces that project inside the torso silhouette are reclassified as that torso (the footprint
is rasterised from the torso faces in the same bind pose). Erasing an arm therefore leaves the shoulder on
the body, and the arm rect does not overlap the torso. The driver reports `partMasks.faceCounts` and
`unmappedBones`; a required limb with zero faces skips the mask pass instead of rendering a wrong cut.

`--static-pose Idle --clips Walk,Run` renders one still into `frames-static/001.png` (and its mask) for
`unit.png`. Idle is never packed: its frames are identical, so it is a still, not an animation row.

Worked example (local MW5-derived test packs; the output stays in `artifacts/`):

```bash
# AS7-D (reference chassis scale), Locust is 20 t -> larger effective scale
blender … -P tools/blender/render.py -- --model <AS7-D.animated.glb> --scale 5.098 \
        --model-yaw 90 --fit --supersample 4 --clips Walk,Run --static-pose Idle --part-masks \
        --out artifacts/parts/AS7-D --report artifacts/parts/AS7-D/report.json
python tools/blender/sheet.py --frames artifacts/parts/AS7-D/frames \
        --frames-parts artifacts/parts/AS7-D/frames-parts --report artifacts/parts/AS7-D/report.json \
        --assembly <AS7-D.animated.assembly.json> --preset tools/blender/board-topdown.json \
        --out artifacts/parts/AS7-D/sheet --name AS7-D --model-yaw 90 --mask-dilation 2
```

## Prone still (`unit-prone.png`)

An optional standalone token, drawn like `unit.png` while the mech is prone. It is a still, not an
atlas row:

```bash
blender -b --factory-startup -noaudio --python-exit-code 1 \
        -P tools/blender/render.py -- \
        --model  <VARIANT>.animated.glb \
        --preset tools/blender/board-topdown.json \
        --scale  <boardScale> --view prone --model-pitch 85 --model-yaw -90 \
        --fit --supersample 4 --clips "" --static-pose Idle --part-masks \
        --out    <out> --report <out>/report.json
```

`--model-pitch 85` tips the static pose face-down about its side axis **after** the model yaw (source-space
MW5 models need `--model-yaw -90` for canonical views); `prone` is the preset's 45°/180° view. `--clips ""` renders only the
static frame, so `<out>/frames-static/001.png` is the 4× still and `<out>/frames-parts-static/001.png` its
mask. Box-downsample the still by `--supersample` to 1× for `unit-prone.png`, then run `parts.py` for
`unit-prone-parts.{png,json}`. The view-camera fit centres the projected silhouette in the cell, so the
fallen body reads centred in the hex even though a pitched view no longer keeps the footprint origin on the
canvas centre line.

## Unit preview (unit cards and squad tiles)

A second, non-board product: one front elevation per chassis at **128 × 128**, luminance-only, so the
UI tint still applies. The look lives in [unit-preview.json](unit-preview.json) (front `10°/0°`, fixed
canvas, world-space three-point rig, neutral outline). Front is **-Y**; `views.preview` is the accepted
view and the camera is framed from the model, not just rotated around the origin.

```bash
blender -b --factory-startup -noaudio --python-exit-code 1 \
        -P tools/blender/render.py -- \
        --model  artifacts/mw5/assemble/AS7-D/AS7-D.animated.glb \
        --preset tools/blender/unit-preview.json \
        --scale  5.2 --model-yaw -90 --static-pose Idle --supersample 4 --preview --part-masks \
        --out    artifacts/mw5/preview/AS7-D \
        --report artifacts/mw5/preview/AS7-D/render-report.json

python tools/blender/preview.py \
        --frame  artifacts/mw5/preview/AS7-D/frames-preview/001.png \
        --report artifacts/mw5/preview/AS7-D/render-report.json \
        --preset tools/blender/unit-preview.json \
        --out    artifacts/mw5/preview/AS7-D \
        --name   AS7-D --correction-scale 1.0

python tools/blender/parts.py --kind preview \
        --mask-frame artifacts/mw5/preview/AS7-D/frames-parts-preview/001.png \
        --report artifacts/mw5/preview/AS7-D/render-report.json \
        --image artifacts/mw5/preview/AS7-D/unit-preview.png \
        --out artifacts/mw5/preview/AS7-D --name AS7-D --mask-dilation 2 --shared-palette
```

Outputs: `frames-preview/001.png` (supersampled driver frame), `frames-parts-preview/001.png` (part-id
mask), and `unit-preview.png` + `unit-preview.json` plus `unit-preview-parts.png` + `.json`. The mask pair
is optional and independent; `MmuxPackager` packages both pairs when present and requires the shared
`unit-mask-palette.json`, which `--shared-palette` writes (or verifies against the existing mapping).

Rules the tools enforce:

- the canvas is fixed (128 × 128 today), so relative size is the only thing that varies between units;
- the preview uses the **same** `correctionScale` as the board sprite (Atlas = 1.0) and only its own
  `pxPerMetre`; the driver never measures volume;
- the lowest silhouette pixel sits `preview.marginPx` above the canvas bottom; any silhouette touching
  the canvas edge fails the run with the offending margins (rendered alpha, not bbox corners);
- `unitRect` is measured from the alpha channel **after** downsampling and must be inside the canvas;
- `preview.py` converts to `L = 0.2126R + 0.7152G + 0.0722B` and writes `R = G = B`, so the UI keeps
  applying the owner tint at 0.7 opacity; a frame with more than 1 % of its silhouette pixels above a
  `1/255` pre-conversion R/G/B spread fails the run (edge anti-aliasing and the denoiser leave a
  sub-percent fringe with a 3…7/255 spread; a coloured render means the material override or view
  transform was skipped and shows up as a strong hue on most pixels).

Calibration for the pilot pair (Atlas reference; the tonnage-volume correction is measured at import
in the full pipeline and is still manual in this interim path):

```
pxPerMetre_preview = usablePx / projectedFrontHeight[reference]
                   = (128 - 2 x 8) / (108 / 5.2)     # Atlas measured at 5.2 px/m
                   = 5.39
AS7-D                         --scale 5.39  --correction-scale 1.0
LCT-1E (voxel ratio 0.070)     --scale 8.41  --correction-scale 1.56
```

The accepted first-pass artifacts were rendered at 5.2 px/m (Atlas 108 px tall) and the Locust at
8.1 px/m; both preserve the same Atlas:Locust ratio. Changing `--scale` moves every chassis equally.

## Scale is not the driver's business

The driver never reads manifests, tonnage, `scale-overrides.json` or coverage thresholds. The C#
pipeline computes `pxPerMetre x correctionScale x override x floorClamp` and passes one number.
`docs/architecture/asset-pipeline.md` §4.3 owns that formula.

For a hand-calibrated run, the reference-chassis algebra collapses to:

```
effectiveScale = (referenceCoverage x hexWidthPx) / planView.maxExtentMeters[reference]
               = (0.78 x 100) / 14.286               # AS7 Atlas, measured from Atlas_SKM.glb
               = 5.460
```

`correctionScale` is **1.0 for the reference chassis**: the Atlas is never rescaled, so its hand-calibrated size is the baseline. Its own correction needs no volume input, but its measured volume `V_ref` is the denominator for every other chassis. The hand-calibrated `--scale` itself is a **single global multiplier** for every chassis; layering a different value changes overall size only, never the Atlas:Locust ratio.

`correctionScale` is **product-independent**: measured once at import, normalized to the Atlas (100 t = 100 %), and stored in `model.json`, it is reused by the board sprite and the unit preview. Only `pxPerMetre` differs per product — plan-view extent for the board, front-silhouette height for the preview — so a preview never re-measures volume. Measured on the assembled AS7-D / LCT-1E pair the Locust's volume is ~0.05–0.07 of the Atlas's, not the tonnage ratio 0.20, so the Locust is scaled up ~1.4–1.6× relative to the Atlas; details in
[../../docs/analysis/unit-preview-render-spike.md](../../docs/analysis/unit-preview-render-spike.md).

**There is no fixed sprite frame.** At a 90° camera the plan-view max extent maps to the sprite's
horizontal axis, and the sprite is drawn 1:1, centred in the hex (`Stretch=None`), so every unit can
ship exactly the canvas its own projection needs:

- `--fit` sizes the cell to the model's projection plus 2 px of margin at 1x (rounded up to a multiple
  of the supersample factor), covering every frame the run renders on both sides of the unit's origin
  so an animated pose is not clipped. Measured: Atlas **83 x 42** (mech 78 x 38), Annihilator
  **70 x 55** (mech 65 x 51). At `--supersample 4` that is 332 x 168 and 280 x 220.
- Portrait canvases (height > width) work too: `ortho_scale` is the larger cell dimension, so 1 unit
  stays 1 px in both axes and nothing is clipped.
- `referenceCoverage = 0.78` is the fraction of the 100 px hex width the reference chassis fills; it
  reproduces the hand-tuned "x1.2 over the old 84 px draw box" look (78 px against 80 px) while
  removing the 84x72 frame entirely.
- The old fixed-cell behaviour is still available by passing `--resolution N` (square) or by leaving
  `--fit` off, in which case `output.cellWidth/cellHeight` from the preset is used.
- Wide chassis can still poke a few pixels past the hexagon's slanted edges. A per-chassis
  `scale-overrides` entry is the escape hatch; that mechanism already exists in the design.

## Preset keys the driver reads

| Key | Effect |
|---|---|
| `camera.pitchDegrees` / `yawDegrees` | camera rotation (`90` = straight down, the board look) |
| `output.cellWidth` / `cellHeight` | render resolution **and** `ortho_scale` (the larger of the two, so 1 unit = 1 px for portrait cells too); ignored under `--fit`, which derives both from the model |
| `output.background` | `transparent` -> `film_transparent` |
| `output.viewTransform` | colour management (`Standard`; AgX/Filmic would compress the grey ramp) |
| `output.channels` | must be `luminance` — enforced, converted by the pipeline, not by Blender |
| `engine.*` | Cycles CPU, samples, denoiser |
| `lighting.mode` | `lights` (camera-parented area rig), `ambient` (uniform world, no cast shadows), `flat` (emissive — no shading at all) |
| `lighting.color` / `strength` | world colour and strength, used by `ambient` only |
| `lights[]` | area/point/sun lamps, **neutral white**, positions and sizes in pixel space, parented to the camera and aimed at the footprint origin (`lights` mode only) |
| `styling.materialOverride` | replaces every imported material with the flat `board-look` shader |
| `styling.outline` | Freestyle silhouette + border (+ optional `crease`), thickness in pixels |
| `styling.posterize` | reserved (not implemented yet) |
| `shading.groundShadow` | reserved (not implemented yet) |
| `views` | named camera views (`pitchDegrees`, `yawDegrees`). `--view NAME` renders the run from that view; `preview.view` selects the preview camera |
| `preview` | optional non-board product: `view`, `file` (fixed to `unit-preview.png`, the name the packager and reader ship), `marginPx`, `ambient` and a world-space `lights[]` rig expressed as fractions of the rendered model height. Required by `--preview`, validated otherwise |
| `clips` | `frames`, `fps`, `row` and `loop` per clip; the atlas layout stays in the pipeline |
| `scale.*`, `atlas.*` | **not read** — they belong to the pipeline. `scale.minimumHeightCoverage` is the preview's readability floor (65 %), applied by the pipeline |

`light` positions/sizes are in pixel space because after `--scale` 1 unit = 1 px. That keeps one rig
valid for every chassis regardless of how large the model is in metres.

### Prone token (`unit-prone.png`)

The prone visual is a **standalone still**, not an atlas row:

```jsonc
"views": {
  "board": { "pitchDegrees": 90, "yawDegrees": 0 },
  "prone": { "pitchDegrees": 45, "yawDegrees": 180 }
}
```

Render the posed model with `--view prone` (for example `--clips ProneIdle --frame 1`) and save the
accepted result as the root-level `unit-prone.png`. The render is already in the same board orientation
as `unit.png`, so save it as-is; the runtime draws it with the same `facing × 60` rotation and no view
metadata in `unit-sprites.json`. The image is optional and only used for 'Mechs;
packages without it keep `unit.png` and the downed marker.

Key result: **keep the rear axis (yaw 180°)** and use **R (45°) as the single prone pitch** — more compact
and reads more like a fallen mech. A yaw-135° rear-quarter shows the body length better in isolation, but
its non-axis-aligned draw rotation makes the hex facing ambiguous. The prone token has its own fitted
cell (Atlas R is 91 × 104 px vs a 91 × 51 standing Idle); details,
render recipe and review sheets:
[../../docs/analysis/prone-rear-view-render-spike.md](../../docs/analysis/prone-rear-view-render-spike.md).

The preset is validated strictly: an unknown key, a missing required section, a non-ortho camera or a
non-luminance output channel is an error, never a silent default. A `--lighting` override is applied
before that validation, so `--lighting lights` against an empty `lights` list fails with exit `4`
instead of rendering an unlit sprite.

## Determinism

`--factory-startup`, fixed seed (`0`), adaptive sampling off, fixed samples and denoiser, fixed thread
count (`4`), `Standard` view transform, no motion blur, no persistent data.

- Same machine, same build: static frames are byte-identical across runs; animated frames are
  **pixel-identical** (max channel delta **0** on all 10 `Walk` frames) while the PNG container bytes differ.
  Compare pixels, not hashes.
- Across machines/builds: expect small differences. Compare perceptually (per-channel delta), not by hash.
- Measured (5.2.3, CPU, AS7, Freestyle on), marginal cost per frame:

  | cell | samples | s/frame | 76 chassis × 60 frames |
  |---|---|---|---|
  | fitted (83×42 for the Atlas) | 64 | 1.10 | ~1.4 h |
  | fitted at 4× (332×168) | 64 | 2.32 | ~2.9 h |

  The sample count barely matters — Freestyle and per-frame scene sync dominate, not pixel fill; 16 vs
  64 samples differed by ~4 % at 84×72. Use 64: it is effectively free and notably less noisy than 16.
  Supersampling costs ~2×, and 4× is where the detail stops being mush: 16× is visually
  indistinguishable from 4× after downscaling.

## Gotchas

- **Preview orientation.** The board hex is **flat-top**, 100 × 86.6 (`HexCoordinatesPixelExtensions`),
  so a mech facing "up" faces a flat *edge*, not a vertex. The biome base texture
  (`data/hexes/biomes/*.mmtx` -> `base.png`, authored at 84×72) is stretched over the whole hex and
  `UnitControl` draws the unit at `0.84 × hex` = 84 × 72 centred. A pointy-top hex, or compositing the
  sprite onto the 84×72 base texture without stretching the hex, makes the mech look larger than it is
  in game.
- **Sprites are per-unit sized, but the app still draws at 0.84.** Until `UnitControl` changes from
  `Stretch.Fill` into `Width * 0.84` to `Stretch.None` centred (1:1), a fitted sprite is squeezed into
  84 × 72.7 in game. On-terrain previews drawn 1:1 show the target state, not today's build.
- **Previews must upscale with NEAREST, not a resampling filter.** The first 100×87 comparison sheet
  looked blurred at 4×/8× because the already-downsampled sprite was resized with LANCZOS; nearest
  shows the real pixels.
- Blender's glTF importer parks helper objects (an `Icosphere` bone shape, gizmos) in a
  `glTF_not_exported` collection. They are not part of the model; the driver deletes them before
  measuring, shading and rendering. Anything that measures a glTF by hand must exclude them too, or
  the reported bounds are wrong by the helper's size.
- **The importer drops an armature-level transform on skinned meshes.** A canonical basis baked into the
  armature rotates the attachments but leaves the body in source space (and vice versa). Animated models
  therefore ship in source space and the driver applies `--model-yaw 90` for board sprites (or `-90`
  for canonical preview/prone views); `--fit` then recentres the
  footprint and grounds the feet. Do not try to bake the basis into the skeleton root: the importer
  normalises that too.
- **Bone-parented mesh nodes are unreliable across the importer.** Attachments must be skinned vertices
  bound 100 % to their mount joint (what `MW5Extractor assemble --clips` does), not child nodes of a bone.
- **`--fit` must measure evaluated vertices.** `Object.bound_box` is the undeformed mesh, so an animated
  pose is invisible to it; the driver's `world_bounds` walks the evaluated mesh instead.
- **Pixel-identical ≠ byte-identical.** Repeated animated renders on the same build produced frames with a
  max channel delta of 0, but different PNG container bytes (metadata), so compare pixels, not file hashes.
- FModel exports UE cm as glTF metres, keeps the mech **facing +X** (not the canonical +Z) and gives
  weapons their own `Weapon_SKL` skeleton. Until stage 1 normalises the model, pass `--model-yaw 90`
  for board views (or `-90` for canonical preview/prone views) and do not expect weapons to land on their hardpoints.
- Freestyle line thickness above ~1.2 px at 100×87 covers a large share of the silhouette; the sprite
  turns into a black blob rather than gaining detail.

## Licensing

The driver and preset are ours. **Anything it renders from MW5 is not** — PGI/Microsoft IP, must stay
out of the repository and out of published asset packs. Render into `artifacts/` (gitignored) or outside
the repo. See `docs/analysis/mw5-model-extraction.md` §5.
