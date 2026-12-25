# Terrain generator

Style-driven, deterministic generator for MMTX terrain biome packages. The shipped style is the
complete **snow** biome: seamless snowfield bases, top-down snow-dusted woods, grasslands rough/rubble overlays,
all 14 canonical liquid-water masks (with narrow rivers/canals), all 14 wide snowy road masks with
rounded turns and 12 seamless rock
cliff edges at 100×87 RGBA.

The committed inputs are this tool, the per-biome style configs under `configs/` and the original
grayscale sprite library under `sprites/<library>/`. Every output is written under the gitignored
`artifacts/` folder. `configs/desert.json` and `configs/moon.json` declare
`manifest.supportedTerrains: ["clear", "rough"]`; the generator emits only those overlays (no
water, road, woods or rubble) and filters the synthetic preview map to the same supported layout.

## Requirements

- `uv` (already pinned in `mise.toml`). The entry point declares its only dependency (`pillow`)
  inline, so no virtualenv or manual `pip install` is needed.

## Generate snow (single command)

```bash
uv run --script tools/terrain-generator/generate.py \
  --config tools/terrain-generator/configs/snow.json
```

Outputs:

```text
artifacts/
├── hexes/biomes/snow.mmtx                      # package for the Filesystem asset provider
└── terrain-generator/snow/
    ├── unpacked/                               # manifest.json + PNG tree
    │   ├── manifest.json
    │   ├── base.png, base-1.png, base-2.png, base-3.png
    │   ├── terrains/{lightwoods,heavywoods,rough,rubble}*.png
    │   ├── terrains/water/000000.png … 111111.png
    │   ├── terrains/road/000000.png … 111111.png
    │   └── edges/{top,bottom}-0..5.png
    └── preview/
        ├── contact-sheet.png
        ├── preview-map.png                     # engine-faithful composite map for visual QA
        ├── preview-map.json                    # same map loadable in the app
        └── validation-report.json
```

The package path defaults to `artifacts/hexes/biomes/snow.mmtx`; copy the generated archive to
`data/hexes/biomes/snow.mmtx` when updating the bundled package. Regenerating with the same config
and sprites produces a byte-identical `.mmtx` (fixed ZIP timestamps and sorted entries).

## Validate

```bash
uv run --script tools/terrain-generator/validate.py \
  --package artifacts/hexes/biomes/snow.mmtx
```

`generate.py` runs the same validator automatically and exits non-zero on any finding. Add `--json`
to `validate.py` for the full machine-readable report. The validator checks:

- manifest fields (id, name, semver version, description, author, provenance), plus optional
  opaque `#RRGGBB` `labelsColor`/`previewColors` and optional unique lowercase
  `supportedTerrains` (must include `clear`; a restricted list is rejected for the reserved
  Grasslands biome); field names are case-insensitive, and conflicting case variants of one
  field are rejected
- PNG validity, 8-bit RGBA colour type, 100×87 dimensions
- canonical filenames and no unexpected entries
- base variants, at least 3 variants of each declared woods/rough/rubble overlay (legacy
  packages without `supportedTerrains` keep requiring all four); no undeclared overlay families
- all 14 canonical water and road masks for declared families (legacy packages require both);
  no undeclared bitmask families; all 12 cliff edges
- transparent pixels outside the shared hex mask; transparent overlay backgrounds
- active/inactive bitmask edge behaviour; water seam profiles and shore-bank colours that match and
  mirror across shared edges (lakes, rivers, inlets); road cross-sections that match across every connected edge
- cliff seams: `top-D` (high hex) and `bottom-(D+3)` (low neighbour) paint identical colours across
  the shared edge, and every band agrees with the others around shared vertices; bands hug their edge

## Use the package in the app

The package lives in the gitignored `artifacts/` folder and is loaded through the existing custom
**Filesystem** resource provider:

1. `Settings` → asset providers → add a **Filesystem** provider for **Hexes** with path
   `<repo>/artifacts` (the factory appends `hexes/biomes`, so point at `artifacts`, not at
   `artifacts/hexes/biomes`).
2. Keep the provider active (order it after the shipped providers if you want `snow` to override a
   biome).
3. Load `artifacts/terrain-generator/snow/preview/preview-map.json` via **Map Config → Load Map from
   File** to check the generated map in the app: the plateaus show continuous cliff edges, the lake
   shows joined water masks, the road shows joined road masks, and the woods,
   rough and rubble clusters show distinct deterministic variants.

## Config-only palette-swap proof

`configs/palette-swap-proof.json` reuses the same snow recipes and committed sprite library with a
warm sand/oasis palette. It requires no generator code changes:

```bash
uv run --script tools/terrain-generator/generate.py \
  --config tools/terrain-generator/configs/palette-swap-proof.json \
  --package-dir artifacts/terrain-generator/palette-swap-proof/package \
  --assets-dir artifacts/terrain-generator/palette-swap-proof/unpacked \
  --preview-dir artifacts/terrain-generator/palette-swap-proof/preview
```

## Layout

```text
tools/terrain-generator/
├── generate.py                 # CLI: config -> unpacked tree + .mmtx + previews + validation
├── validate.py                 # CLI: validate a .mmtx or unpacked directory
├── configs/                    # per-biome style configs (snow + palette-swap proof)
├── sprites/<library>/          # committed original grayscale+alpha source sprites
└── terrain_generator/
    ├── geometry.py             # shared 100×87 hex mask, edge frames, canonical bitmasks
    ├── palette.py, sprites.py  # palette ramps and sprite recolouring
    ├── base.py                 # seamless snowfield variants
    ├── overlays.py             # sprite-composited woods, imported rough/rubble variants
    ├── bitmasks.py             # 14 water + 14 road mask tiles
    ├── edges.py                # 6 top + 6 bottom cliff edges from one shared cross-section profile
    ├── packaging.py            # deterministic unpacked tree and ZIP writer
    ├── validation.py           # automated package validator
    ├── preview.py              # contact sheet + engine-faithful preview map (PNG + JSON)
    └── pipeline.py             # end-to-end generation orchestration
```

See [../../docs/architecture/Terrain-Generator.md](../../docs/architecture/Terrain-Generator.md)
for the style-config format, determinism and seam rules, validation contract and the "add a new
biome" guide.

## Provenance

All sprites under `sprites/snow/` are original MakaMek pixel art authored for this tool and stored as
grayscale luminance+alpha so a biome can recolour them through its palette ramps. All other tiles
are procedural, palette-driven output of the generator, with one exception: the rough and rubble
overlays are copied byte-for-byte from `data/hexes/biomes/grasslands.mmtx` (MegaMek Data Repository
art, CC BY-NC-SA 4.0) through the `import` overlay layout, never modified. The generated manifests
record this provenance.
