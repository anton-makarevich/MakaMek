# MW5 batch tooling

Scripts for issue [#1830](https://github.com/anton-makarevich/MakaMek/issues/1830): render every
MW5-available variant through the tested sprite pipeline, locale only.

Everything here **reads** `data/` and **writes** `artifacts/` (gitignored). MW5-derived pixels never
leave `artifacts/`; the only tracked outputs are the scripts and the generated
`data/mw5/chassis-map.json`.

## Files

| Script | Responsibility |
|---|---|
| `catalog.py` | Build `data/mw5/chassis-map.json` (MW5 folder → chassis code, tonnage, canonical variant) from the shipped `.mmux` packages plus the local `MW5Extractor discovery-report`; optionally write the batch manifest. |
| `run-variant.py` | One variant, start to finish: assemble (static + animated) → render → sheet (sprite atlas + parts + shared palette) → prone (beauty + part mask + palette evidence) → preview (beauty + part mask + palette evidence) → stage (palette-map check) → pack → verify. Idempotent, per-step timeout, writes `status.json`. |
| `run-batch.py` | Iterate an assigned batch, isolate failures, write `<batch>-results.json`. |
| `verify-package.py` | Independent package verification (one variant, `--all`, or `--self-test`). Owns the package contract. |
| `aggregate.py` | Batch results → `ledger.json` + `summary.json` + `report.md`. |

`tools/blender/measure.py` (volume, tonnage-volume scale) and `MmuxPackager --verify` (reader
contract) are the two other pieces the batch uses.

## Catalog and manifest

```powershell
python tools/mw5-batch/catalog.py                       # data/mw5/chassis-map.json
python tools/mw5-batch/catalog.py --check               # fail when the committed map is stale
python tools/mw5-batch/catalog.py --manifest artifacts/mw5/batch/manifest.json `
    --scales artifacts/mw5/batch/scales.json
```

`catalog.py` matches shipped variants to MW5 variants by **exact variant id** and only counts a
variant as available when MW5 ships its `<VARIANT>_Loadout` asset. The chassis code is the variant
prefix before the first dash (`AS7-D` → `AS7`, `BL-7-KNT` → `BL`).

The manifest is a batch input under `artifacts/`, not a tracked file: one row per available variant
with its chassis, tonnage, resolved scale and clips.

## Batch file

```json
{
  "batch": "00",
  "variants": [
    { "variant": "AS7-D", "scale": 5.098 },
    { "variant": "LCT-1E", "scale": 7.2194 }
  ]
}
```

Batches live in `artifacts/mw5/batch/batches/` and are written only by the coordinator. `run-batch.py`
rejects duplicate variants and non-positive scales.

## Run one variant

```powershell
python tools/mw5-batch/run-variant.py --variant AS7-D --scale 5.098 `
    --blender <blender executable> --pak-path <MW5 paks directory>
```

Environment (required for a real run):

- `--blender` or `$env:BLENDER` — Blender 5.x executable (never a repo path);
- `--pak-path` or `$env:MW5_PAKS_PATH` — the folder containing `MW5Mercs-*.pak`;
- built `MW5Extractor.Cli` and `MmuxPackager` in `Release`.

Steps and their outputs (`artifacts/mw5/batch/<variant>/`):

```
assemble-static    assemble/<variant>.glb + .assembly.json
assemble-animated  assemble/<variant>.animated.glb + .animated.assembly.json
render             render/{frames,frames-parts,frames-static,frames-parts-static} + report.json
sheet              sheet/unit.png, unit-sprites.*, unit-parts.*
prone              prone/frames-static/001.png + frames-parts-static/001.png (4x)
                   -> sheet/unit-prone.png + unit-prone-parts.{png,json} (1x)
preview-render     preview/frames-preview/001.png + frames-parts-preview/001.png + render-report.json
preview            preview/unit-preview.png/json
preview-parts      preview/unit-preview-parts.png/json
stage              stage/{data/<variant>.json, images/<variant>.png, sprites/<variant>/*}
pack               artifacts/mw5/packages/v2-root/units/mechs/<variant>.mmux
verify             verify-package.py on the produced package
```

`status.json` records the variant outcome, per-step duration, failure code and log path. A failure is
recorded as facts only — the script never retries or repairs an artefact. Use `--force` to discard a
variant's work tree and redo it.

A resumed run reuses a cached artefact only while its inputs are unchanged: a different `--scale`
discards render, sheet, prone, preview, stage and the package, and a step that actually re-runs
discards everything downstream of it *before* it starts, so a failure mid-step cannot leave a stale
stage or package (a fresh render rebuilds the sheet, a fresh sheet rebuilds the stage, and so on).
Render, prone and preview also record the content hash of the assembly that produced them, so a
regenerated assembly invalidates them even when the run was interrupted before the next step ran.
Prone and preview also fingerprint their view yaw (and prone pitch), so a facing-convention fix
invalidates those cached outputs even when the assembly hash is unchanged.
The prone and preview beauty+mask renders come from the animated assembly using the canonical view yaw
(`--model-yaw -90` for source-space models, rest pose) because the part-mask pass classifies faces by
the skeleton's vertex groups; the board render keeps the board-facing `--model-yaw 90` from the assembly
report. The static assembly still supplies the preview scale bounds.
Source changes to the tools themselves are not fingerprinted, so pass `--force` after editing the
renderer, sheet builder or presets.

### Preview canvas ceiling

The preview product has a fixed 128 × 128 canvas with an 8 px margin (112 px usable) and the preset's
`minimumHeightCoverage` is only a *floor*. A short-but-heavy chassis (the volume correction scales it up)
can push its front silhouette through the top edge, so `run-variant.py` applies a matching canvas
**ceiling**: when the nominal `previewScale` would push the model's front projection through the top
edge, it is reduced to fit the usable height. The projection is estimated from the static assembly's
bounding box as `height × cos 10° + ½ × depth × sin 10°` — the silhouette is dominated by height, and
this estimate keeps the Atlas at its reference 5.39 px/m (20.36 m estimated vs 19.86 m measured
projection). The board sprite is unaffected — it uses `--fit` and has no fixed canvas. `status.json`
records `previewScaleNominal`, `previewScale` (applied) and `previewCeilingApplied`; the preview metadata
records the applied px/m.

## Run a batch

```powershell
python tools/mw5-batch/run-batch.py --batch artifacts/mw5/batch/batches/b00.json `
    --blender <blender executable> --pak-path <MW5 paks directory> [--blender-threads 3]
```

A variant failure is data: the batch continues and records it. An environment failure (missing
Blender, paks or tools) stops the batch and exits `3`. `--blender-threads 3` caps each Blender process
so five concurrent agents fit one 16-thread host.

## Verify

```powershell
python tools/mw5-batch/verify-package.py --package <path>.mmux
python tools/mw5-batch/verify-package.py --root artifacts/mw5/packages/v2-root --all --json
python tools/mw5-batch/verify-package.py --self-test --references artifacts/prone-verify/packages
```

`--self-test` verifies the two in-game-verified reference packages and then mutations of a copy (missing
part masks, missing/duplicate/malformed shared mask palette, corrupt sprite PNG, truncated sprite JSON,
wrong `unitId`, out-of-canvas preview rect); every mutation must be rejected. If the references are absent
the self-test reports that it cannot run instead of passing silently.

The verifier reads and validates the single root `unit-mask-palette.json` once and requires the four limbs
with unique 1..255 ids. `--self-test` and `--compare-to` accept legacy in-game-verified references whose
palette is still embedded in the per-view metadata, as long as every present view carries a valid, matching
palette; candidate packages must use the shared root entry. `run-variant.py` compares the top-down, preview
and prone palette artifacts (full name-to-ID maps, order-insensitive) before staging and ships only
`unit-mask-palette.json` plus the geometry/image pairs; a mismatched view fails with the differing view and
mapping instead of overwriting another view's evidence. A `--compare-to` run fails when either the candidate
fails, the reference fails, or the reported parity differs.

The verifier is the source of truth: a package that passes `run-variant.py` but fails the independent
sweep is reported as a failure.

## Aggregate

```powershell
python tools/mw5-batch/aggregate.py --manifest artifacts/mw5/batch/manifest.json `
    --batches artifacts/mw5/batch/batches
```

Writes `ledger.json`, `summary.json`, `report.md` (and `progress.md` with `--progress`).
