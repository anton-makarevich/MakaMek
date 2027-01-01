# Asset Pipeline — Model Import & Sprite Rendering

Design for a two-stage, fully automated, CLI/MCP-driven asset pipeline:

1. **Import** — any 3D source (MechWarrior 5, other games, a model from the internet) → one **canonical model** containing normalised geometry, skeleton, materials and the animation clips the board needs.
2. **Render** — canonical model → sprites and spritesheets consumed by MakaMek.

The canonical model from stage 1 is also the asset format for the planned **native 3D client**, so stage 1 is not disposable tooling — it is the long-term asset contract. Stage 2 renders with **headless Blender automation** (§4.1, [blender-render-driver.md](blender-render-driver.md)); the engine question for an *interactive* 3D client stays open, which is why the model format is engine-neutral. See [../analysis/avalonia-3d-renderer-evaluation.md](../analysis/avalonia-3d-renderer-evaluation.md) for the comparison behind both statements.

No UI-only tools are part of the pipeline. Every step is a headless process that can be scripted, batched, and exposed to an agent.

Date: 2026-10-25 · Status: design proposal · Related: [../analysis/mw5-model-extraction.md](../analysis/mw5-model-extraction.md)

---

## 1. Why two stages

The temptation is a single "MW5 → PNG" script. It fails for four reasons:

| Problem with a fused pipeline | Consequence of splitting |
|---|---|
| Every new source (MW5, Unity game, Sketchfab FBX) would need its own render code | Sources only implement one interface: "produce a canonical model" |
| Onboarding a source is coupled to the render look | The look is one preset file, applied to every source |
| The native 3D version would need a *third* asset format | Stage 1 output *is* the runtime 3D format |
| A bad source silently produces bad sprites | Stage 1 validates and records warnings; stage 2 renders whatever it is given, deterministically |

The contract between the stages is the whole design. Everything else is an adapter or a preset.

---

## 2. The canonical model (stage 1 output)

### 2.1 Files

```
<asset-id>/
  model.glb            # geometry + skin + skeleton + animations + materials + embedded textures
  model.json           # manifest: provenance, conventions, clip table, metrics, warnings
  textures/            # only when --external-textures is used
```

`.glb` + JSON, nothing bespoke. Reasons:

- glTF 2.0 carries skinning, skeletal animation, PBR materials and embedded textures in one file — no format invention.
- It is readable by **Blender** (the adopted renderer) with the best-supported 3D importer available, and by three.js/anything else, so a human escape hatch exists without adding a dependency to the pipeline.
- If a **MonoGame** client is chosen later, `SharpGLTF` is the most-used C# reader, but the MonoGame *runtime* integration is community-maintained (temporary package names, runtime rather than content-pipeline loading, documented animation/PBR limitations). Treat it as something to qualify in a spike, not as an established path — the canonical format does not depend on it.

### 2.2 Canonical conventions

These are non-negotiable and enforced by the normalizer (`validate` fails otherwise):

| Convention | Value |
|---|---|
| Units | metres, `1 glTF unit = 1 m` |
| Axes | glTF standard: right-handed, **Y-up** |
| Facing | mech faces **+Z**, "up" is +Y (no per-source exceptions; adapter rotates) |
| Origin / pivot | on the ground plane, at the **footprint centre** (not the bounding-box centre — that drifts between poses) |
| Mesh | triangulated, welded, normals + tangents + UV0, ≤ 4 bone influences per vertex |
| Rest pose | bind pose = the source's rest pose; T-pose is *not* required (mechs have no arms-out pose) |
| Materials | PBR kept as authored, but exactly one material property, `extras.boardLook`, names the sprite material profile |
| Sprite colour | **luminance only**: the board sprite carries shape and shading, never hue. Near-white base, darker creases/outline, alpha for the silhouette. Owner tint is applied at runtime (see §4.4) |
| Animation fps | source keys kept at their native rate (MW5 authors at **30 fps**); stage 2 resamples to the preset's shipped rate (e.g. `Walk` 10 frames @ 12 fps) |
| Scene | exactly one scene, no lights/cameras/empties exported (stage 2 owns those) |

Animated MW5 models are the one deliberate exception to "facing +Z": the skeleton has to stay in its exported
space (Y-up, facing +X) because Blender's glTF importer cancels an armature-level transform on skinned meshes,
which would split the body and its attachments into different spaces. `assemble` records
`modelSpace = "mw5-source"` and `modelYawDegrees = 90`; the driver applies the yaw. Static models remain fully
canonical.

### 2.3 Canonical clips

The game only needs a fixed vocabulary — so the pipeline defines it and every source is mapped onto it:

| Clip | Loop | Required | Used by | MW5 source (verified, `AS7` 2026-10-27) |
|---|---|---|---|---|
| `Idle` | ✔ | yes | default board state | `AS7_Stand_ANI` (31 keys, 1 s) |
| `Walk` | ✔ | yes | `MovementType.Walk` | `AS7_WalkForward_Straight_ANI` (61 keys, 2 s) |
| `Run` | ✔ | yes | `MovementType.Run` | `AS7_RunForward_Straight_ANI` (31 keys, 1 s) |
| `Jump` | ✔ | no | `MovementType.Jump` | none on the Atlas — jump-capable chassis only |
| `ProneEnter` | ✘ | yes | falling / knocked down | **absent** (MW5 has no knockdown) |
| `ProneIdle` | ✔ | yes | `UnitStatus.Prone` | **absent** |
| `StandUp` | ✘ | yes | standing up | **absent** |
| `Shutdown` | ✘ | no | `UnitStatus.Shutdown` | none on the Atlas (chassis-dependent) |
| `Destroyed` | ✘ | no | `IsOutOfCommission` | `AS7_Falling_ANI` (91 keys, 3 s) |

`Idle` stays in the canonical model (the 3D client and clip synthesis use it), but the board sprite does
not ship it as an atlas row: its frames are indistinguishable, so the renderer emits one static pose into
`unit.png` (`--static-pose Idle`) and only Walk/Run become animated rows.

MW5 also ships first-person (`_FP_`), injury (`_Limp`), turn (`_Turn_`/`_Turning_`), reverse (`_Backward`),
aim/melee and BlendSpace (`_BLS`) variants. They are *not* aliases of the canonical clips: the inventory
excludes them by pattern and reports them as `ignored`, never as a silent substitute.

`model.json` records, per clip, **how it was satisfied** — this is the key to "regardless of source":

```jsonc
{
  "name": "ProneEnter",
  "source": "synthesized",          // extracted | aliased | synthesized | absent
  "origin": "Idle",                  // clip the synthesizer started from
  "rule": "root-pitch-85@6f",        // named rule from clips.rules.json
  "frames": 6, "fps": 30, "loop": false, "hold": "last"
}
```

### 2.4 Clip resolution order

For every canonical clip, in order:

1. **Extracted** — the adapter found an animation matching the canonical name (or a declared alias).
2. **Aliased** — adapter-specific pattern matched (UE `AS7_WalkForward_Straight_ANI` → `Walk`). Aliases are
   **data**: `src/MakaMek.Tools/MW5Extractor/clip-map.json` holds an ordered pattern list per canonical clip
   plus an exclusion list, so a new chassis or a better alias is a JSON edit, not a code change.
3. **Synthesized** — a declarative rule in `clips.rules.json` derives the clip from another clip by transform: e.g. `ProneEnter = Idle + root pitch 85° over 6 frames + sink 0.4 m`, `StandUp = ProneEnter reversed`. This is how MW5 gets prone/stand-up at all — it has no knockdown animations.
4. **Absent** — nothing could satisfy it; the manifest records `absent` and stage 2 renders the static frame as the fallback. Never fails the build.

MW5-specific rules implemented by `MW5Extractor`:

- Ranked aliases: `_WalkForward_Straight_ANI` beats `_WalkForward_Left_ANI`/`_Right_ANI`, which still appear as
  candidates in the inventory (they are legitimate variants, just not the canonical pick).
- Third-person only: `_FP_` is excluded, because the first-person rig is a different skeleton/layering.
- Root motion is stripped at import: the horizontal travel of the skeleton root is removed and reported
  (`Walk`: 8.6 m over 2 s). Sprites are board-anchored; the runtime moves the unit, not the animation.
- The duplicate closing key of a looping clip is dropped, so `Walk` ships 60 sampled poses from 61 keys.
- `clips <chassis> --probe` records frame count, derived fps, duration, animated bones, root travel and loop
  closure per clip, so "which clips exist" is measured, not assumed.

Because step 3 is data, adding a new "cheat" animation for a whole family of sources is a JSON edit, not a code change.

### 2.5 Manifest (`model.json`)

```jsonc
{
  "schema": 1,
  "id": "AS7",                       // chassis code, not the variant
  "source": {
    "adapter": "unreal", "kind": "pak",
    "uri": "MW5Mercs-WindowsNoEditor.pak#/Game/Objects/Mechs/Atlas/...",
    "gameVersion": "4.26", "sha256": "…",
    "licenseStatus": "not-redistributable",   // redistributable | not-redistributable | unknown
    "licenseNote": "PGI/Microsoft — game content, not redistributable"
  },
  "metrics": {
    "heightMeters": 15.2, "footprintDiameterMeters": 11.4,
    "boundsMin": [-5.7, 0, -4.1], "boundsMax": [5.7, 15.2, 4.1],
    "triangles": 41200, "bones": 63, "materials": 3
  },
  "tonnage": 100,
  "volume": {
    "method": "voxel", "grid": 64, "fillPolicy": "holes",  // pinned: open shells undercount unless closed
    "modelCubicMeters": 318.9,           // measured on the canonical AS7 mesh
    "correctionReference": "AS7",         // 100 t = 100 %; the reference is never rescaled
    "referenceCubicMeters": 318.9,        // V_ref this correction was computed against; mismatch = stale (§4.3)
    "correctionScale": 1.0,               // relative to AS7; (tonnage/tonnage_ref × V_ref/V)^(1/3)
    "densityTonsPerCubicMeter": 0.15,    // provenance for the 3D client only; cancels from the correction (§4.3)
    "includesAttachments": true,
    "canonicalLoadout": ["arm_ra_std", "ac20"]
  },
  "planView": {
    "maxExtentMeters": 12.8,              // footprint span the sprite fills at 90° (§4.3)
    "silhouetteAreaSquareMeters": 96.3,
    "coverageAtReferenceScale": 0.94      // silhouette area / hex area, before overrides
  },
  "conventions": { "units": "m", "up": "+Y", "forward": "+Z", "pivot": "footprint-centre" },
  "animations": [ /* clip table above */ ],
  "attachments": [ { "socket": "hardpoint_ra", "mesh": "…" } ],  // optional arms/weapons
  "warnings": [ "no Jump clip", "materials flattened to boardLook=simple" ],
  "pipeline": { "version": "0.1.0", "generatedAt": "…", "deterministic": true }
}
```

`id` is the **chassis** code; variants (`AS7-D`, `AS7-K`) share one canonical model. A `chassis-map.json` in the pipeline config maps source identifiers (`Atlas`) to game codes (`AS7`).

---

## 3. Stage 1 — `import`

### 3.1 Source adapters

One interface, many implementations. All headless, all C#:

```csharp
public interface IModelSource
{
    string Name { get; }                                  // "unreal", "gltf", "assimp"
    Task<SourceProbeResult> ProbeAsync(string uri, CancellationToken ct);
    Task<RawModel> ReadAsync(SourceRequest request, CancellationToken ct);
}
```

| Adapter | Library | Covers | Notes |
|---|---|---|---|
| `gltf` | SharpGLTF | `.gltf`, `.glb` | Baseline; also the canonical writer. Any internet source that ships glTF goes here directly |
| `assimp` | AssimpNet (Assimp 5) | FBX, OBJ, DAE, STL, 3DS, LWO, MD5… | The catch-all for asset stores and hobbyist exports. FBX is what most shops ship |
| `unreal` | CUE4Parse | MW5, other UE4/UE5 games | `.pak`/`.utoc`, skeletal meshes, skeleton, AnimSequences, materials. AES key from config, never hard-coded. Bootstrapped by [`MW5Extractor`](../../src/MakaMek.Tools/MW5Extractor/README.md) (#1652), which already mounts MW5 paks, classifies all 104 chassis, reads meshes/skeletons/sockets and exports glTF/PSK/JSON headlessly |
| `unity` | AssetsTools.NET | Unity games / asset bundles | Same C# ecosystem, large coverage gain for a small adapter |
| `cryengine` | — | MWO (`MWO.pak`, `.cgf/.chr/.caf`) | **Deferred**: no mature C# reader. Accept an FBX produced elsewhere via the `assimp` adapter instead |

Explicitly **not** in the pipeline: FModel, umodel/UE Viewer, the MW5 Mod Editor, Blender's GUI. They may be used once, manually, to produce an `.fbx`/`.glb` that the `assimp`/`gltf` adapter then reads — but nothing automated depends on them. (If a source ever needs a scripted pre-conversion, `blender -b --python` is the only acceptable form, and it must be optional.)

### 3.2 Normalizer

A pure, unit-testable chain applied to `RawModel`:

1. **Unit scale** — source units → metres (explicit per adapter, plus a `--scale` override).
2. **Orientation** — re-axis to Y-up/+Z-forward, bake the transform into vertices (not a node rotation).
3. **Pivot** — translate so the footprint centre is at the origin on the ground plane.
4. **Geometry** — triangulate, weld by position+UV+normal, drop degenerate faces, recompute tangents, clamp influences to 4.
5. **Skeleton** — map bones onto the canonical name table (case/prefix-insensitive, fuzzy with a review list); preserve unmapped bones as `extras`.
6. **Materials** — resolve textures into roles (`baseColor`, `normal`, `emissive`, `mask`), convert to PNG, cap at 2k, pick one `boardLook`.
7. **Animations** — match/alias/synthesize/absent per §2.4, resample to 30 fps, strip root motion into a metadata track (sprites are board-anchored).
8. **Metrics & validation** — bounds, footprint, tri/bone counts, convention assertions.
9. **Volume measurement** — voxelise the bounds at a fixed grid and count occupied cells (§4.3); record `volume.modelCubicMeters`, `planView.maxExtentMeters` (the footprint span a 90° camera sees) and `planView.silhouetteAreaSquareMeters`. Tonnage comes from the catalog (built from `data/units/mechs/*.mmux`), never guessed from the model.

Every step is deterministic and idempotent: importing an already-canonical `.glb` must be a no-op apart from the manifest timestamp.

### 3.3 CLI

```bash
makamek-pipeline import \
  --source unreal \
  --uri "D:/Games/MW5/MW5Mercs/Content/Paks/MW5Mercs-WindowsNoEditor.pak" \
  --asset "/Game/Objects/Mechs/Atlas/SK_Atlas" \
  --id AS7 \
  --out artifacts/models/AS7 \
  --json
```

Exit codes follow the existing tool convention (`MtfConverter`/`MmuxPackager`): `0` ok, `2` bad arguments, `3` input missing, `4` validation failed.

---

## 4. Stage 2 — `render`

### 4.1 Renderer

**Blender, driven headlessly — nothing to build.** Full contract in [blender-render-driver.md](blender-render-driver.md); the short version:

- `blender -b --factory-startup -P tools/blender/render.py -- --model … --preset … --out …` builds the entire scene from the preset, imports the canonical `.glb`, renders the clip frames, and verifies every expected file exists before exiting.
- Blender already provides skinning, path-traced or rasterised shading, denoising, AO, soft shadows, **Freestyle outlines**, a compositor and colour management. That is the whole renderer, maintained by someone else.
- The `.blend` is not an input and not checked in: the scene is text (preset + driver), so it is diffable and reproducible. `--save-blend` exists only to inspect or art-direct a scene by hand.
- **Cycles CPU is the CI engine.** EEVEE needs a display/EGL context and fails in bare containers; it is a local-iteration option only.
- Determinism means "visually identical on the pinned Blender build": `--factory-startup`, fixed seed/samples/denoiser/threads/colour management, and perceptual (not byte-exact) regression comparison.
- Blender is a **build-time tool**: GPL, but nothing links against it and no Blender code ships. Its only output is our PNGs.

Rejected alternatives, for the record: a framework-free C# rasteriser (≈500 LOC plus shading, AA and outline work — and a quality ceiling), Avalonia-hosted OpenGL (batch capture needs a live surface; no WASM), HelixToolkit Avalonia (Direct3D 11, Windows-only), MonoGame (a second graphics stack and a Windows/Xvfb-shaped CI). Evidence in [../analysis/avalonia-3d-renderer-evaluation.md](../analysis/avalonia-3d-renderer-evaluation.md).

Blender **MCP** does not replace this driver: MCP drives a *running* Blender interactively (official Blender Lab server, Blender 5.1+, plus community servers) and is for authoring the preset or diagnosing a model. Shipped frames come from the CLI path only.

### 4.2 Presets

The look lives in `presets/*.json`, not in code:

```jsonc
{
  "name": "board-topdown",
  "camera": { "projection": "ortho", "pitchDegrees": 90, "yawDegrees": 0 },
  "views": {
    "board": { "pitchDegrees": 90, "yawDegrees": 0 },
    "prone": { "pitchDegrees": 45, "yawDegrees": 180 }
  },
  "scale": {
    "mode": "tonnage-volume",       // tonnage-volume | uniform | none
    "referenceChassis": "AS7",      // 100 t = 100 %; calibrates pixelsPerMetre and is never rescaled (§4.3)
    "referenceCoverage": 0.78,      // of the 100 px hex width = the current 78 px Atlas extent (§4.3)
    "minimumCoverage": 0.55,        // readability floor: silhouette area ÷ hex area
    "hexWidthPx": 100,              // the 100 px game hex; the calibration reference frame (§4.3)
    "hexAreaPx": 8660               // 100 × 86.6, used only by the coverage floor
  },
  "output": {
    "cellWidth": 84, "cellHeight": 72,      // 1×: the size every existing asset already uses
    "channels": "luminance",               // R=G=B, alpha = silhouette; tint applied at runtime
    "background": "transparent",
    "viewTransform": "Standard"            // no AgX: a controlled grey ramp, not filmic tone mapping
  },
  "engine": { "name": "cycles", "device": "cpu", "samples": 48, "denoise": "openimagedenoise" },
  "lights": [
    { "type": "area", "position": [-6, -8, 12], "size": 8, "color": "#FFFFFF", "intensity": 420 },
    { "type": "area", "position": [7, -3, 9], "size": 10, "color": "#FFFFFF", "intensity": 140 }
  ],
  "styling": {
    "materialOverride": "board-look",      // near-white base, dark creases; imported albedo is discarded
    "outline": { "enabled": true, "width": 2.0, "color": "#101418" },
    "posterize": 0
  },
  "shading": {
    "groundShadow": { "enabled": true, "opacity": 0.25, "blurPx": 6 }
  },
  "clips": {
    "Walk":       { "frames": 10, "fps": 12, "row": 0 },
    "Run":        { "frames": 10, "fps": 16, "row": 1 },
    "ProneEnter": { "frames": 6,  "fps": 12, "row": 3, "view": "prone" },
    "ProneIdle":  { "frames": 4,  "fps": 4,  "row": 4 },
    "StandUp":    { "frames": 7,  "fps": 12, "row": 5, "view": "prone" }
  },
  // Idle is not a row: it ships as the single static unit.png (one --static-pose frame).
  "atlas": { "layout": "rows", "padding": 2, "powerOfTwo": true }
}
```

**One shipped board preset: `board-topdown`, pitch locked at 90° for the standing rows** — the same projection as the current MegaMek line art, so replacing a sprite never changes the reading of the board. The non-board preview is a **separate product preset**, `unit-preview` (front 10°/0°, 128 × 128, luminance-only), not a tilted board variant: it has its own canvas, camera framing and lighting rig, and it ships `unit-preview.png`/`unit-preview.json` instead of a sprite atlas. The prone token is the second still product: `views.prone` (pitch 45°, **yaw 180°**) renders a face-down mech from the back, and `--view prone` selects that camera for a driver invocation. The accepted rear-view pixels are saved as-is into `unit-prone.png`; they are already in the same board orientation as `unit.png`, so the runtime draws it with no per-row offset or atlas metadata. The preview consumes `views.preview`; a preset without `views` behaves exactly as before. R is the single prone pitch: it is more compact and reads more like a fallen mech; A was tested and not selected. The #1845 verification packages ship the spike's rigid 85° pitched pose as that standalone still until authored prone clips land; it is a view/contract proof, not the final prone animation.

Two consequences worth designing around:

- **Facing is the only depth cue in the standing rows.** Frames differ only in plan-view silhouette, so walk/run legs must splay rather than step "forward", and the light rig should be constant in world space (a per-mech rotating key light would make identical poses look different at different facings).
- **Prone stays on the rear axis.** A yaw-135° rear-quarter camera shows the lying body length better in isolation, but its non-axis-aligned draw rotation makes the hex facing ambiguous — the wrong trade for a board token. Keep yaw 180° and save the render as-is into `unit-prone.png` (same board up axis as `unit.png`); let the authored pose carry the prone read and give the token its own fitted cell centred on the projected silhouette. The downed marker stays only as the fallback for packages without the image. **Review gate (Atlas + Locust, 1× on hex): C 90/0 and B 90/180 are rejected; R 45/180 is the accepted single view; A 65/180 was tested and not selected; yaw-135° candidates are rejected for facing ambiguity.** Measured cells and full tables: [../analysis/prone-rear-view-render-spike.md](../analysis/prone-rear-view-render-spike.md).

### 4.3 Scale: tonnage-volume normalisation

Sprite size must express **tonnage**, not the artist's opinion of bulk. MW5 is the motivating case: its assault mechs are visually inflated relative to lighter chassis, so a raw bounding-box fit makes an Atlas swallow the hex while a Locust rattles around in it.

The model is three independent factors:

```text
V_model      = voxelised displacement volume of the canonical mesh (m³)
reference    = referenceChassis (AS7: 100 t = 100 %)   // never rescaled
s_volume_ref = 1.0
s_volume_i   = ((tonnage_i / tonnage_ref) × (V_ref / V_model_i))^(1/3)
s_override   = scale-overrides.json[chassis] ?? 1.0     // human review, persisted

// calibration: the reference chassis's plan-view extent fills referenceCoverage
// of the hex width. s_volume_ref is 1.0 by definition, so the reference is never rescaled.
pxPerMetre   = (referenceCoverage × hexWidthPx)
               / planView.maxExtentMeters[referenceChassis]

spriteScale_i = pxPerMetre × s_volume_i × s_override
```

`spriteScale` is the **`--scale` value the driver receives** (pixel space: after it, 1 model unit = 1 px, §3.2 of [blender-render-driver.md](blender-render-driver.md)). Density cancels out of the relative correction and is provenance for the 3D client only.

Why this shape:

- **Volume correction is a measurement, not a geometry edit.** `correctionScale` is computed once at import and stored in the manifest (`model.json`), relative to the reference chassis (AS7 = 1.0), so the `.glb` stays a faithful copy of the source and rendering applies one number. The reference chassis is never rescaled: both its correction (1.0) and the preset calibration stay anchored to its current output, so introducing the correction must not move the Atlas.
- **The pixel factor is global and derived**, not configured. `referenceChassis`, `referenceCoverage` and `hexWidthPx` fully determine it from that chassis's manifest, so there is exactly **one** place each value lives: corrections in manifests, calibration in the preset, deviations in `scale-overrides.json`. Nothing is duplicated and nothing goes stale. A hand-calibrated `--scale` is exactly this global factor: it multiplies every chassis equally, so it can be layered on top but cannot change relative sizes.
- **At 90° the frame is filled by the footprint, not the standing height.** A mech's height is invisible from directly above; what fills the hex cell is the plan-view extent (nose-to-tail / widest horizontal span). Calibration therefore uses `planView.maxExtentMeters` and the floor uses silhouette *area*; `metrics.heightMeters` is recorded for the future 3D client, never used for sprite scale. Calibrating against the **hex width** with `referenceCoverage < 1` leaves the reference chassis margin on every side, so it cannot be clipped by construction.
- **Density is provenance, not a render input.** The correction is relative: `(tonnage_i/tonnage_ref × V_ref/V_i)^(1/3)`, so density cancels exactly. It is recorded in the manifest for the 3D client's physical units and never affects sprite size.
- **The size gradient comes from the calibration, not from a per-chassis rule.** Once the reference chassis fills `referenceCoverage`, the rendered **volume** falls out as `∝ tonnage`. Linear size is only `∝ tonnage^(1/3)` when two chassis have the same proportions: the measured MW5 Atlas/Locust pair gives a corrected **height** ratio of ~0.72–0.78, not `0.585`, because the Locust is much narrower. Volume is the invariant, not screen height.
- **Volume is measured on a declared loadout**, not on whatever the variant happens to carry (`volume.includesAttachments` + `canonicalLoadout` per chassis), so `AS7-D` and `AS7-K` produce identical sprites.
- **Voxel, not tetrahedron.** Game meshes are open (missing arms, unwelded shells) so signed-tetrahedron volume is garbage. Voxelising the bounds at a fixed grid (default 64³) and counting occupied cells × cell volume is robust, deterministic, and cheap. `--volume-method hull` is available when a watertight mesh is expected. Open shells still undercount a solid voxelisation: close the mesh (or record the fill policy) before measuring, and pin the method so a re-import cannot silently change the correction.
- **A reference re-import is an explicit, detected event.** Every non-reference `correctionScale` depends on the reference volume `V_ref`, so each manifest records `volume.referenceCubicMeters` — the reference volume its correction was computed against (for the reference chassis itself the value equals `modelCubicMeters`). Re-importing the reference chassis is the only thing that changes `V_ref`: the pipeline compares each chassis's recorded value with the reference manifest's current `modelCubicMeters` and **fails validation (exit `4`)** for a stale chassis, naming both volumes and the chassis to re-import. A stored correction is never recomputed at render time; re-importing that chassis recomputes `correctionScale` against the current reference and refreshes the recorded value. Dependent corrections therefore cannot change silently, and the catalog converges one explicit re-import at a time.

**One correction, every render product.** `correctionScale` is a property of the model, not of a preset: it is computed once at import, stored in `model.json`, and applied unchanged by every render product. Each product owns only its `pxPerMetre` calibration — the board uses the plan-view extent (§4.3) and the non-board preview uses the front-silhouette extent at its own pitch:

```text
pxPerMetre_preview = usablePx / projectedFrontHeight[referenceChassis]   // s_volume_ref = 1.0
effectiveScale_i   = pxPerMetre_preview × correctionScale_i × override_i × floorClamp_i
```

A preview therefore never re-measures volume. Re-importing a model updates the board sprite and the preview together; switching a preview camera changes only the calibration, never the correction.

Tuning knobs, in order: `referenceCoverage` (all sprites), `scale-overrides.json[chassis]` (one chassis), `minimumCoverage` (the readability floor). Density is not a knob — it cancels.

At 90° pitch the *visible* quantity is plan-view area, not 3D volume, so the render report also records `planView.silhouetteArea`, and the readability floor (`minimumCoverage`) is applied against projected coverage, not height:

```text
coverage = projectedSilhouetteArea(mech) / hexArea
if coverage < minimumCoverage → warn, and clamp sprite scale up to the floor
```

The clamp is a warning, not a silent fix — a light mech hitting the floor is a deliberate design decision to be recorded in the override file.

The coverage floor is calibrated on the **standing board rows at 90°**. The standalone prone token reuses the same scale but is allowed to overhang the hex vertically (measured 91 × 104 px vs 100 × 86.6 for the Atlas R at preview scale), so it must not feed the coverage clamp; its legibility is the §4.2 view gate, not the area floor.

#### Per-chassis overrides (persisted, reviewed, re-runnable)

`scale-overrides.json` lives in the repo next to the preset, one entry per chassis, and is **applied to every run** until changed:

```jsonc
{
  "AS7": { "scaleMultiplier": 1.05, "note": "reads small next to KGC", "reviewed": "2026-10-25" },
  "LCT": { "scaleMultiplier": 1.18, "note": "below the readability floor", "reviewed": "2026-10-25" },
  "COM": { "scaleMultiplier": 1.00, "note": "", "reviewed": "2026-10-25" }
}
```

Rules that make the loop safe:

- **Precedence:** preset → chassis override → optional variant override (`AS7-D`) → floor clamp. Every applied entry is listed in `render-report.json` with its `note`, so a re-run is reproducible and auditable.
- **Drift warnings:** an override for a chassis missing from the catalog, an entry unreviewed for > 180 days, or an effective coverage outside `[minimumCoverage, 0.98]` produces a warning rather than silently shipping.
- **Iteration loop:** render the **lineup sheet** (all chassis at effective scale on a hex grid, one image), fix the JSON, then `--only AS7,LCT` to re-render just the offenders. No re-import, no re-extraction.
- **Escape hatches:** `--ignore-overrides` (raw output for comparison) and `--mode uniform` (equal sprites, for A/B judging whether tonnage scaling is actually readable).
- **Suggestion pass:** `render --suggest-overrides` writes a `scale-proposals.json` diff (chassis whose coverage lands outside a target band) for a human to accept — the tool proposes, the checked-in file decides.

### 4.4 Output

```
artifacts/sprites/AS7/
  frames/<clip>/<frame:03>.png   # raw Blender clip frames (the only thing Blender produces)
  frames-static/001.png          # one static pose (unit.png source), not an atlas row
  frames-parts/<clip>/<frame:03>.png  # flat part-id pass, only with --part-masks
  frames-parts-static/001.png    # static part-id frame for the unit.png mask cell
  unit-sprites.png               # atlas, one row per animated clip (packed by the pipeline)
  unit-sprites.json              # frame rects, fps, loop, hold and pivot
  unit-mask-palette.json         # ONE package-level part-id palette shared by every mask view
  unit-parts.png                 # part-id atlas, same cells/rows as unit-sprites.png + a static cell
  unit-parts.json                # part rects, rows and the static cell (geometry only, no palette)
  unit-preview-parts.png         # front-preview part-id still (mask for unit-preview.png)
  unit-preview-parts.json        # rects and static full-cell for the preview still (no palette)
  unit-preview-mask-palette.json # build-only: palette evidence from the preview render report
  unit-prone-parts.png           # prone still part-id mask (mask for unit-prone.png)
  unit-prone-parts.json          # rects and static full-cell for the prone still (no palette)
  unit-prone-mask-palette.json   # build-only: palette evidence from the prone render report
  unit.png                       # static pose, drawn 1:1 (no Idle animation row)
  unit-prone.png                 # optional static prone token, drawn like unit.png (mechs only)
  unit-preview.png               # non-board front preview (128×128, luminance-only)
  unit-preview.json              # canvas, unitRect, pivot, view and scale for the tint overlay
  contact-sheet.png              # the static pose + every clip/frame in one image, for human review
  lineup.png                     # (batch only) all chassis at effective scale on a hex grid
  scene.blend                    # optional, --save-blend only: the generated scene, for inspection
  render-report.json             # per-clip frames, Blender version, samples, effectiveScale breakdown, warnings
```

`Idle` is deliberately **not** an atlas row. The shipped idle visual is `unit.png`; the driver renders
one static pose (`--static-pose Idle`, first frame of that action) with the same `--fit` cell as the clips.
Walk/Run remain the only animated rows.

Division of labour: Blender writes PNG frames and nothing else. All assembly — luminance conversion, atlas
packing, `unit.png`, contact sheet, previews and reports — is the pipeline's job, which is why the atlas layout
can change without touching Python's render path.

The interim path (before `MakaMek.Pipeline.Render` lands) implements the preview product with two scripts:

```bash
blender … -P tools/blender/render.py -- --model <model.glb> --preset tools/blender/unit-preview.json \
        --scale 5.39 --supersample 4 --preview --out <dir> --report <dir>/render-report.json
python tools/blender/preview.py --frame <dir>/frames-preview/001.png --report <dir>/render-report.json \
        --preset tools/blender/unit-preview.json --out <dir> --name AS7-D --correction-scale 1.0
```

`render.py --preview` frames the model from `views.preview`, applies the world-space preview rig and fails
when the rendered silhouette touches the canvas. `preview.py` downsamples, converts to luminance, measures
`unitRect` and writes `unit-preview.json` (and the matching `preview` block in the report). Usage, including
the reference calibration, is in [tools/blender/README.md](../../tools/blender/README.md).

Animated models use the same entry point with clip selection:

```bash
blender … -P tools/blender/render.py -- \
  --model artifacts/mw5/assemble/AS7-D/AS7-D.animated.glb \
  --scale 5.098 --model-yaw 90 --fit --supersample 4 \
  --clips Walk,Run --static-pose Idle --out artifacts/spike/anim/AS7-D --report artifacts/spike/anim/AS7-D/report.json

python tools/blender/sheet.py \
  --frames artifacts/spike/anim/AS7-D/frames --report artifacts/spike/anim/AS7-D/report.json \
  --assembly artifacts/mw5/assemble/AS7-D/AS7-D.animated.assembly.json \
  --preset tools/blender/board-topdown.json \
  --out artifacts/spike/anim/AS7-D --frames-out artifacts/spike/anim/AS7-D/frames-1x \
  --name AS7-D
```

`sheet.py` box-downsamples 4× frames to 1×, packs one row per clip into a power-of-two atlas, writes
`unit-sprites.json`/`clips.csv`/`clips.json`, draws a labelled contact sheet on neutral and hex backgrounds,
and emits a 4× GIF per clip for a motion sanity check. It needs Pillow; the render path does not.

Frames are rendered at the **fitted per-model cell** (`--fit`): the plan-view projection (the projected
silhouette for a named view) plus a 2 px margin, drawn 1:1 centred in the 100 × 86.6 hex. 4× supersampling is the default quality path for the shipped sheet;
`sheet.py` does the box downsample. A fixed 84×72 cell is the legacy layout, not the contract. The atlas
stays a simple one-row-per-clip fixed grid: `unit-sprites.json` holds only animated rows (Walk/Run) and no
view metadata. The prone token is a **separate still image**, `unit-prone.png`, fitted from `views.prone`
with its projected silhouette centred in the cell and saved in the same board orientation as `unit.png`;
the runtime shows it for a living prone 'Mech (hiding the downed marker) and for a destroyed one (which
lies on the board the same way, under the whole-unit cross). A package without it keeps `unit.png`: a
living prone 'Mech keeps the downed marker, a destroyed one keeps the whole-unit cross.

The atlas exists so the MakaMek runtime change is mechanical: `.mmux` v2 adds `unit-sprites.png` + `unit-sprites.json` next to the unchanged `unit.png`, and `UnitControl` swaps its `Image` for a Presto `SpriteSheet`.

#### Sprite colour contract (luminance, tint at runtime)

Sprites carry **no hue**. They are a white-to-dark-grey ramp plus alpha, because the owner colour is applied by the UI:

- `UnitControl` composites a `Border` with `Background = owner tint` and `OpacityMask = ImageBrush(sprite)` at 0.7 opacity, added *above* the unit image. The sprite's **alpha** carries the silhouette; its **luminance** carries the detail that survives the 70% wash.
- Consequence: a near-white base with darker creases/outline reads as a clean tinted mech, and any hue baked into the sprite would multiply with the owner colour and drift.
- This is also what the current art does: the shipped `unit.png` files are ~98% neutral (R≈G≈B) with a full 4…255 luminance range, so the existing tint path needs no change.
- Enforcement in the pipeline: after rendering, convert each frame to luminance (`L = 0.2126R + 0.7152G + 0.0722B`), write `R = G = B = L`, and **fail the frame when more than 1 % of its silhouette pixels exceed a 1/255 channel delta** before conversion — a coloured render means the material override or the view transform slipped, while the edge fringe left by anti-aliasing and denoising is sub-percent by measurement (0.13–0.40 %, worst 4/255 on the verified Atlas/Locust renders).
- The preset pins `output.channels = "luminance"` and `viewTransform = "Standard"`: AgX/Filmic deliberately desaturates and tone-maps, which flattens the grey ramp we are trying to control.
- **Lights are neutral white by contract.** A coloured light would fail the pre-conversion channel check, and converting it away anyway would turn per-channel energy into arbitrary greys. Modelling comes from light intensity and direction, not hue.

#### Destroyed-part masks (limb blackening)

A destroyed arm or leg must darken to completely black in the sprite. Rects alone cannot do it — from a
90° camera the limb is partly *under* the torso silhouette — so the optional mask pair carries one
**part id per pixel of the visible surface**:

```bash
blender … -P tools/blender/render.py -- --model … --clips Walk,Run --static-pose Idle --part-masks \
        --out artifacts/sprites/AS7 …
python tools/blender/sheet.py … --frames-parts artifacts/sprites/AS7/frames-parts --static-frame …/frames-static/001.png
```

- The ID pass runs in the **same driver invocation** as the beauty frames, so camera, `--fit` cell, frame
  schedule and selected view are identical by construction. It is flat emission (one sample, no filter,
  no denoise, no Freestyle) with the `Standard` view transform, so each pixel is exactly `(partId, 0, 0)`.
- Faces are classified by **dominant vertex group** using the canonical bone→part table in
  [`tools/blender/part-palette.json`](../../tools/blender/part-palette.json) (`parts[].bones`, glob patterns
  such as `Hand_Left*`), mirroring `PartLocation`. Rigged attachments are 100 % weighted to their mount
  joint, so a forearm weapon disappears with the arm and a torso hardpoint does not.
- **Arms are restricted to the outside of the torso.** The `Clavicle_*` (shoulder) bone is mapped to the
  side torso in the palette; on top of that, an arm face whose projected vertices are mostly inside the
  torso footprint is reclassified as that torso id (the footprint is rasterised from the torso faces in the
  same bind pose). Blackening an arm therefore leaves the shoulder with the body, and the arm rect stays
  outside the torso.
- The palette is **one package-level source of truth**, not per view. Palette names mirror
  `PartLocation`; ids are data. `LeftArm`, `RightArm`, `LeftLeg`, `RightLeg` are required; torsos are
  optional tint ids and are never blackened as limbs. `0` means no part. All three mask views (top-down,
  preview, prone) use the same name-to-id mapping so runtime blackened ids need no translation.
- `unit-parts.png` uses the **same cell grid and coordinates** as `unit-sprites.png`, plus one extra row
  for the static `unit.png` cell; both atlases are padded to one power-of-two size so a mask coordinate is
  a sprite coordinate. A static-only package gets the feature before it animates.
- Each limb id is dilated into its neighbours by 2 px: the Freestyle stroke and the anti-aliased fringe
  sit outside the flat id, and cutting exactly on the id leaves a ghost outline. The runtime repeats a
  1 px dilation as a safety net.

```jsonc
// unit-mask-palette.json (one root-level entry per package, shared by every mask view)
{
  "palette": { "LeftArm": 102, "RightArm": 119, "LeftLeg": 153, "RightLeg": 170,
               "LeftTorso": 17, "CenterTorso": 34, "RightTorso": 51 }
}

// unit-parts.json (geometry only; the palette lives in unit-mask-palette.json)
{
  "version": 1,
  "cellWidth": 91, "cellHeight": 94, "padding": 2,
  // bounding boxes in cell coordinates of the static pose (same space as unit.png / sprite frames),
  // so gameplay can place weapon-fire origins and effects without walking mask pixels. Rects are
  // axis-aligned, so concave parts can overlap; the mask pixels themselves do not cross the torso.
  "rects": {
    "LeftArm": { "x": 6, "y": 38, "width": 17, "height": 30 },
    "RightLeg": { "x": 56, "y": 30, "width": 17, "height": 20 }
  },
  "animations": { "Walk": { "row": 0, "frames": 10 }, "Run": { "row": 1, "frames": 10 } },
  "static": { "x": 2, "y": 194, "width": 91, "height": 94 }
}
```

**Front-preview and prone masks.** The two still products have the same part-id mask/rect data as
`unit.png`, as independent optional v2 pairs: `unit-preview-parts.png` + `.json` (for
`unit-preview.png`) and `unit-prone-parts.png` + `.json` (for `unit-prone.png`). Each uses the same
`unit-parts.json` geometry schema (`rects`, `animations: {}`, `static` full cell) with the
mask image at the still's own dimensions and `padding: 0`; `rects` are in that still's pixel coordinates
and are usable as hitboxes/effect origins for the front or prone view. Both still renders run their
`--part-masks` pass in the same invocation as the beauty still, from the animated assembly (which carries
the skeleton vertex groups), and `tools/blender/parts.py` mode-downsamples, dilates and measures the pair.
Each generator writes its own explicit palette evidence from the render report it used:
`sheet.py` writes the shipped `unit-mask-palette.json`, while `parts.py` writes build-only
`unit-preview-mask-palette.json` / `unit-prone-mask-palette.json` (and with `--shared-palette` promotes
the mapping to `unit-mask-palette.json` for a standalone still render, rejecting a differing existing
mapping). `run-variant.py` requires those
artifacts for reuse and compares the full name-to-ID maps (order-insensitive) before staging; a mismatch
fails the variant instead of choosing a winner. Only `unit-mask-palette.json` and the geometry/image pairs
are staged. A mismatched render must be regenerated with the same authoring palette. The runtime uses
`unit-prone-parts` to compose the prone still's damage overlay too, so a destroyed arm/leg does not
reappear intact when a 'Mech goes prone; it stays visible as a black silhouette. `UnitControl.GetAttackGeometry`
switches to the prone rects while the prone still is shown.

```jsonc
// unit-preview-parts.json / unit-prone-parts.json (same geometry schema as unit-parts.json, one still cell)
{
  "version": 1,
  "cellWidth": 128, "cellHeight": 128, "padding": 0,
  "rects": { "LeftArm": { "x": 21, "y": 34, "width": 18, "height": 22 } },
  "animations": {},
  "static": { "x": 0, "y": 0, "width": 128, "height": 128 }
}
```

At runtime `DestroyedPartMaskResolver` (`MakaMek.Presentation`) maps `IUnit.Parts` to both blackened
limb ids and per-location darkening intensities for one view. Side-torso loss already makes the arm
report destroyed via `DamageTransferPart`, so no rules code is added. `UnitSpriteService` builds **one
damage overlay per exact value-type damage key for the atlas and static art** (cached across controls of
the same model); the overlays include destroyed limbs and progressive surviving-location damage. The
pristine art, playback speed and owner tint are unchanged because the overlay is drawn above the tint.
`UnitControl` resolves the front view once per unit-state snapshot boundary, skips recomposition when the
front key is unchanged (rear-only torso armor changes do not affect the top-down sprite), and swaps the
matching cached static or `Walk`/`Run` overlay frame; no per-frame or per-tick composition happens. A
package without the pair, a broken pair, or a mask/sprite size mismatch keeps today's art and the
whole-unit cross.

`DestroyedPartMaskResolver.ResolveDamage` reads the live `IUnit` parts and maps them onto the shared
palette for a view to drive the board top-down static and animated sprites, the prone rear still, and the
front previews (squad tiles and end-game cards): surviving locations darken progressively with lost
visible-side armor and structure (up to a 65% black overlay after the owner tint), destroyed arms and
legs turn completely black, and destroyed heads and torsos stay visible at maximum darkening. All views
share `UnitPartMaskComposer.ComposeOverlay`, so lost limbs and progressive damage render identically on
the board top-down (static and animated frames), the prone still and the front previews. Front previews
load and validate their `unit-preview-parts` mask against the preview image geometry; a missing or
mismatched mask keeps the pristine preview. `UnitControl` composes the damaged prone overlay from
`unit-prone-parts`; squad tiles resolve damage on their existing command/state refresh, and end-game
cards receive the unit whose final state they show directly. No separate damage snapshot or squad
timer is needed.

**Review gate (AS7-D, static pose + Walk/Run, left arm + right leg blackened, 1× on a hex background):**
the blackened limbs read as lost without a status panel; the shoulder stays with the torso (arm restricted
to the outside), 2 px dilation removes the outline remnant, and a stump/char decal is not needed.
Artifacts: `artifacts/parts/AS7-D/review/blacken-preview.png` (local, not committed).

### 4.5 CLI

```bash
makamek-pipeline render --model artifacts/models/AS7 --preset presets/board-topdown.json --out artifacts/sprites/AS7 --json
makamek-pipeline render --catalog chassis-map.json --preset presets/board-topdown.json --out artifacts/sprites --json
makamek-pipeline render --catalog chassis-map.json --preset presets/board-topdown.json --only AS7,LCT --json
makamek-pipeline render --catalog chassis-map.json --preset presets/board-topdown.json --suggest-overrides --json

# Blender-facing controls (thin pass-through to the driver, validated against the preset)
makamek-pipeline render … --blender-path "<path to the installed blender executable>"
makamek-pipeline render … --smoke-test          # 1 frame at 84×72, perceptual check — CI canary
```

`render` shells out to the driver and fails on a non-zero exit **or** a missing expected frame. `--catalog` renders every mapped chassis with per-item failure isolation, partial success allowed, one `summary.json` plus one `lineup.png` at the end. This is the unattended 76-chassis path — and the lineup sheet is the artifact a human reviews for scale (§4.3).

---

## 5. Packaging: `pack`

`.mmux` v2 assembly reuses the zip writer already in `src/MakaMek.Tools/MmuxPackager` — extract it into `MakaMek.Pipeline.Pack` and have the existing tool call the shared code (no duplicated writer).

```bash
makamek-pipeline pack --model artifacts/models/AS7 --unit data/units/mechs/AS7-D.mmux \
                      --sprites artifacts/sprites/AS7 --out artifacts/pack/AS7-D.mmux --json
```

`pack` takes the **manifest** as well as the artefacts: `model.json` is the only place `source.licenseStatus` and `volume.correctionScale` live, so without it the tool cannot enforce the §8 refusal or record what it packed. `render-report.json` copies `licenseStatus` + the source URI forward, so a sprite directory is self-describing even when the model directory is gone.

For previews, `pack` copies `unit-preview.png` **only together with** `unit-preview.json`: the JSON carries the canvas, the actual `unitRect` and the pivot, which the UI needs to anchor the tint/pattern overlay. Both are optional; a package without them is valid and keeps its manifest version. A missing, corrupt or canvas-mismatched JSON must fall back to the PNG with a full-canvas rect, never drop the unit.

Implemented today in `MmuxPackager`: `--sprites-source <root>` also looks for `<root>/<Model>/unit-preview.png` +
`unit-preview.json`, copies the pair as root-level siblings, and warns (without failing) when only one half is
present. `MmuxUnitPackageReader` reads the pair for **every** supported manifest version; a non-PNG payload or a
corrupt entry returns no preview, while broken metadata keeps the PNG with a full-canvas rect and a diagnostic.
`CachedImageService.GetUnitPreview` returns the image plus canvas/`unitRect`/pivot; `UnitItemControl` and
`SquadUnitTile` use it when present, skip their board-token rotation and crop the 0.7 owner tint to the unit
rect (through the mask brush's source/destination rects), otherwise they render `unit.png` exactly as before.
The lobby card draws the preview across the whole card and overlays the action buttons and names on top of it.

Destroyed-part masks for the top-down still/animations are an optional root-level pair,
`unit-parts.png` + `unit-parts.json`; the front-preview and prone stills add independent pairs
`unit-preview-parts.png/.json` and `unit-prone-parts.png/.json` (same geometry schema, one still cell
each), all addressed by the single root-level `unit-mask-palette.json` (format `{ "palette": { ... } }`,
validated once: 1..255 unique ids, case-insensitively unique names, four required limbs, 0 reserved for
background). `MmuxPackager` writes manifest `2.0` when **any** mask pair or the sprite pair exists (never
`3.0`: a major bump makes older readers reject the whole package), writes the shared palette entry once
for any valid mask subset, and rejects incomplete pairs and missing/orphan/malformed shared palettes.
`MmuxUnitPackageReader` reports a warning and disables all supplied masks for missing/invalid shared data
(or only the affected view for broken geometry), without dropping base art, sprites or preview.
`--sprites-source` carries all pairs plus
`unit-mask-palette.json` in the per-model folder; the build-only `unit-*-mask-palette.json` evidence files
are never packaged.

The **prone token** is a fourth optional payload: a root-level `unit-prone.png`. Like `unit.png` it is
a still image, so it never changes the manifest version and is read for every supported version.
`MmuxPackager --sprites-source` looks for `<Model>/unit-prone.png` and copies it as a root-level sibling;
`unit`/`unit-prone` are independent (static-only packages can ship it). The runtime draws it with the same
`facing × 60` rotation as `unit.png` for a living prone 'Mech and for a destroyed one. A package without it
keeps `unit.png`: a living prone 'Mech keeps the `PR` marker, while a destroyed 'Mech hides that marker and
keeps the whole-unit cross. Its optional part-mask pair `unit-prone-parts.png/.json` follows the same
independent-root-pair rule and carries the prone still's `rects` (using the shared package palette); a
package with only the top-down masks keeps the old unmasked prone fallback. The image must already be in board orientation — the accepted
rear-view render is saved as-is, so the runtime has no view offset and the prone token faces the same way as
`unit.png`.

To test a local pack in the game:

1. Build `.mmux` files into a folder (they stay out of `data/` for MW5-derived art, §8).
2. Settings → asset providers → add a **Filesystem** provider for units pointing at that folder, ordered
   after the shipped providers so it overrides the same model.
3. **Settings → Game → Unit animations** is enabled by default.
   Turn it off to compare against instant movement. The animation length slider there controls how
   long a move takes (1–5 s, default 3). Framing, masks and the prone image need no setting: static
   rendering follows the resolved package.

Then destroy one of the unit's arms or a side torso: the limb disappears while the rest of the art,
health bars and the cross-on-destruction behaviour stay unchanged. Knock the unit down: a package with
`unit-prone.png` draws that still image and hides the `PR` marker; a package without it keeps `unit.png`
+ the marker. Destroy the whole unit: the same prone still replaces the standing art under the cross, so
a package without it keeps `unit.png` + the cross.

Previews need no feature flag: once the package carries `unit-preview.png` + `unit-preview.json`, the
lobby unit card and the battle-map squad tile render the front image with the owner tint and without the
board rotation; packages without the pair keep showing `unit.png`. To check the fallback, remove only the
PNG (the unit falls back to `unit.png`) and then corrupt/remove only the JSON (the PNG stays, with a
full-canvas tint rect and a logged diagnostic).

Rule: the pipeline **writes to `artifacts/`**, never to `data/`. Promoting a pack into `data/` is a deliberate, reviewable copy — and for MW5-derived assets, never (see §8).

---

## 6. Agentic surface

### 6.1 One service, three faces

```
IPipelineService  ←  CLI verbs  ←  MCP tools
```

All logic lives in `IPipelineService`; the CLI and the MCP server are thin wrappers. No behaviour may exist only in the CLI.

### 6.2 CLI

Single binary `makamek-pipeline`:

| Command | Purpose |
|---|---|
| `import` | source → canonical model |
| `render` | canonical model → sprites/atlas |
| `pack` | sprites + unit data → `.mmux` |
| `run` | `import → render → pack` in one call |
| `inspect` | print metrics/clips/materials of a canonical model (no GPU) |
| `validate` | assert conventions + manifest schema (no GPU, CI-friendly) |
| `sources` | list adapters and their capabilities |
| `catalog` | build/refresh `chassis-map.json` (tonnage, weight class, canonical loadout) from `data/units/mechs` |

Global flags: `--json` (machine-readable envelope: `{ ok, data, warnings, errors }`), `--quiet`, `--log-level`. Human output is a rendering of the same envelope — never the only output.

### 6.3 MCP server

`ModelContextProtocol` (already referenced by `BotAgent`/`BotContainer` in this repo), stdio transport.

| Tool | Input | Output |
|---|---|---|
| `pipeline_sources` | — | adapters + capabilities |
| `pipeline_inspect` | `modelPath` | manifest summary, clip table, warnings |
| `pipeline_validate` | `modelPath` | violations with JSON-pointer paths |
| `pipeline_import` | `source`, `uri`, `asset`, `id`, `out`, `options` | canonical model path + manifest + warnings |
| `pipeline_render` | `modelPath`, `preset`, `out`, `clips[]`, `ignoreOverrides`, `only[]` | sprite paths + effective scale + `licenseStatus` + coverage warnings |
| `pipeline_scale` | `catalog`, `preset` | current overrides + suggested changes + lineup path |
| `pipeline_pack` | `modelPath`, `unitPath`, `spritesPath`, `out` | `.mmux` path + entry list + license disposition |
| `pipeline_run` | full chain spec | all of the above |
| `pipeline_batch` | `catalog`, `preset`, `out` | per-item status + summary |

Resources: `pipeline://presets` and `pipeline://schema/model` (so an agent can read the preset list and manifest schema instead of guessing). Every tool returns structured content, not prose — agents should not have to parse log text.

Blender's own MCP server is a **separate, complementary** surface, not part of this contract: the official Blender Lab server (Blender 5.1+, add-on + external server, executes LLM-generated Python with no guards) and community servers drive a *running* Blender for interactive authoring and diagnosis. The pipeline's MCP wraps the deterministic CLI; Blender MCP is how a human or agent tunes the scene that the CLI will later render. Never make CI depend on it.

Non-goals for the MCP surface: no GUI automation, no "click here" instructions, no tools that require a human in the loop.

---

## 7. Project layout & testing

Mirrors existing `src/MakaMek.Tools` conventions (`net11.0`, `System.CommandLine 2.0.13`, one console app per concern, `README.md` per tool). Blender is the only Python, isolated under `tools/blender/` as a build tool:

```
src/MakaMek.Tools/
  MakaMek.Pipeline.Abstractions/   IModelSource, IRenderBackend, DTOs, CanonicalClip, validator
  MakaMek.Pipeline.Import/         adapters (gltf, assimp, unreal, unity) + Normalizer + glb writer
  MakaMek.Pipeline.Render/         driver invocation, frame/atlas packing, contact sheet, lineup, report
  MakaMek.Pipeline.Pack/           .mmux v2 writer (shared with MmuxPackager)
  MakaMek.Pipeline.Cli/            makamek-pipeline
  MakaMek.Pipeline.Mcp/            MCP server
  MW5Extractor/                    #1652 spike: MW5 pak mounting, chassis discovery, inspect, glTF/PSK/JSON export
    MW5Extractor/                  library (the future `unreal` adapter)
    MW5Extractor.Cli/              mount, ls, find, inspect, extract, discovery-report
tools/blender/
  render.py                        scene build → render → verify outputs (see blender-render-driver.md)
  scene.py, preset.py, README.md
presets/
  board-topdown.json
  scale-overrides.json
tests/MakaMek.Pipeline.Tests/      normalizer, clip resolution, synthesis rules, atlas math, manifest, scale chain
```

Testing split matches the repo's coverage policy (UI and external tools excluded, logic covered):

- **Covered by unit tests:** scale/axis/pivot maths, bone mapping, clip alias + synthesis resolution, fps resampling, preset parsing (including strict unknown-key rejection), atlas layout, prone-token selection in `MakaMek.Presentation`, `unit.png` selection (frame 0, no resampling), manifest serialisation and validation, **volume voxelisation and the tonnage→sprite scale chain** (override precedence, coverage floor), and the Blender **command-line construction** (pure string/args mapping — the thing that silently breaks).
- **Not covered:** Blender itself and the Python driver. They get a CI canary instead: `render --smoke-test` renders one 84×72 frame of a committed fixture and compares it perceptually against a reference. Skips with a clear message when Blender is not installed; never blocks a PR on the renderer.

Determinism requirements (so a diff report means something): pinned Blender version, `--factory-startup`, fixed seed/samples/denoiser/threads/colour management from the preset, fixed culture, pinned package versions, sorted iteration everywhere, and content hashes of model + preset + Blender build recorded in `render-report.json`.

---

## 8. Licensing

Every manifest declares a **closed** license status — no free-form string, no "probably fine":

| `licenseStatus` | Meaning | `pack` behaviour |
|---|---|---|
| `redistributable` | we can publish the artefacts | allowed |
| `not-redistributable` | source IP forbids redistribution (e.g. MW5) | refused unless `--allow-nonredistributable`; output is forced outside `artifacts/` |
| `unknown` | missing, unparsed or unrecognised | **refused by default** (same as `not-redistributable`) |

Default-deny is the point: a new adapter that forgets to classify a source produces `unknown`, and the pipeline stops rather than quietly publishing derivative art. The status is written into `render-report.json` so a sprite directory stays self-describing.

With `--allow-nonredistributable`, MW5-derived sprites become a local, user-generated pack (loaded through the existing `LocalFolderResourceStreamProvider`) — which is exactly the existing pattern for assets that are not published to GitHub.

**Not legal advice.** These rules are a pipeline safety rail, not an interpretation of any EULA; see [../analysis/mw5-model-extraction.md](../analysis/mw5-model-extraction.md) §5 for the source constraints and their uncertainties.

Everything else — adapters, normalizer, renderer, presets, format — ships. The output of MW5 does not.

---

## 9. Phasing

| Phase | Deliverable | Proof |
|---|---|---|
| **P1** | `Abstractions` + `gltf` adapter + normalizer + `inspect`/`validate` + tests | any `.glb` in → canonical `.glb` + manifest out, no GPU needed |
| **P2a** | `tools/blender` driver + preset + `render --smoke-test`; one chassis, one clip | a canonical model renders top-down at 84×72, and the same command reproduces it |
| **P2b** | atlas + `render` CLI + `contact-sheet` + `lineup` + tonnage-volume scale chain | 3 chassis rendered; side-by-side against current 84×72 art *and* the first `lineup.png` — is a Locust visibly smaller than an Atlas, and is the Locust still readable? |
| **P3** | `unreal` adapter (CUE4Parse) + `--catalog` batch + override review pass | 76 chassis static sprites, unattended, scale reviewed once via the lineup sheet |
| **P4** | animation extraction + clip resolution/synthesis + `.mmux` v2 + `pack` | `Idle`/`Walk`/`Run`/`ProneEnter`/`ProneIdle`/`StandUp` shipped for one chassis |
| **P5** | MCP server, diff reports, `run`/`batch` orchestration, optional asset previewer | an agent can go from pak → `.mmux` with no human steps |

P2a/P2b is the go/no-go gate: it must answer two questions at board size, not one. (1) Does a 90° render read better than the current line art? (2) Is the tonnage-driven size range — measured for the MW5 Atlas/Locust pair as a ~0.20 volume ratio and a ~0.72–0.78× corrected height ratio, not a flat 0.58× height — readable for lights without an override? If either fails, stop before P3. P2a is deliberately small: the driver, one preset and one model, because that is the whole renderer.

---

## 10. Risks

| Risk | Mitigation |
|---|---|
| **Python in the repo** | Confined to `tools/blender/`, treated as a build tool with no runtime counterpart; everything else stays C# |
| **Blender version churn breaks the scene** | Pin the version, check it at startup and refuse on a major mismatch, ship the CI smoke canary |
| **EEVEE won't run in CI** | Cycles CPU is the CI engine; EEVEE is local-only (it needs a display/EGL context) |
| **Render time at scale** | 1–3 s/frame CPU; levers in order: samples down (denoise), 256² cells, fewer clips per pass, parallel chassis — not "write a renderer" |
| **Determinism expectations** | Cycles is stable but not bit-identical across builds; regressions are caught with perceptual comparison and tolerance, and the report records the Blender build |
| **Hue leaks into sprites** | A coloured render multiplies with the owner tint and drifts; the pipeline converts to luminance and **fails the frame** when more than 1 % of the silhouette pixels differ by more than 1/255 across channels, and the preset pins `Standard` view transform rather than AgX |
| **Density mistaken for a scale knob** | It cancels out; the only scale inputs are `correctionScale` (per model, computed at import) and `referenceCoverage` + `referenceChassis` (preset), documented in §4.3 and in the manifest comments |
| Blender exits 0 with partial output | The driver verifies every expected frame exists; the CLI fails on a missing frame, not just on the exit code |
| Blender MCP treated as a build dependency | It is interaction-only; CI never calls it, and the pipeline's own MCP wraps the CLI |
| Assimp FBX quality varies by exporter | Accept `.glb` as the preferred hand-off (Blender's glTF importer is the best-supported path anyway); treat FBX as best-effort with `validate` warnings |
| UE adapter churn (CUE4Parse follows engine releases) | Pin the package; the canonical format insulates stage 2 from it |
| Animation synthesis looks bad for prone | Keep `ProneEnter`/`ProneIdle`/`StandUp` overridable by authored clips dropped into the model folder |
| **Prone unreadable at 90°** | Plan-view silhouettes barely change when a mech lies down. Render a standalone `unit-prone.png` from the accepted **rear view** (`views.prone`: pitch 45°, yaw 180°), saved as-is in board orientation, instead of adding a marker. R is compact and reads more like a fallen mech; A 65/180 was tested and not selected. A yaw-135° azimuth is rejected because it adds a 225° draw offset and makes hex facing ambiguous. A package without the image keeps the static image + downed chevron as the fallback. The review is recorded in [../analysis/prone-rear-view-render-spike.md](../analysis/prone-rear-view-render-spike.md) |
| **Volume measurement noise** | Open/multi-shell meshes make volume unstable; voxel method at a fixed grid + a per-chassis `volumeCubicMeters` override for outliers, and report the value every run so drift is visible |
| **Scale-override drift** | Overrides are checked-in data that silently outlive their reason; require `note` + `reviewed`, warn after 180 days, list every applied override in the render report, and keep `lineup.png` as the standing review artifact |
| Preset sprawl | One preset per look, reviewed like code; per-chassis deviation belongs in `scale-overrides.json`, not in new presets |
| Repository size | `artifacts/` gitignored; only the `.mmux` promoted deliberately |
| Two-state truth (glb vs `.mmux`) | `.mmux` is generated; canonical model + preset are the source of truth |
