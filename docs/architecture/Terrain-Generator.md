# Terrain Generator

Reusable, style/config-driven terrain asset pipeline for MMTX biome packages, implemented in
`tools/terrain-generator`. The first complete biome it ships is **snow** (`makamek.biomes.snow`),
generated into the gitignored `artifacts/hexes/biomes/snow.mmtx` for use with the app's custom
**Filesystem** resource provider. The existing `data/hexes/biomes/grasslands.mmtx` is untouched.

## Design Goals

- **Config-driven biomes:** a biome is a palette, seeds, recipes and a sprite set; adding desert,
  urban, etc. does not require generator code changes.
- **Shared geometry:** every tile type uses the same `geometry.py` canonical hex mask and edge
  frames matching the engine's `HexagonGeometry` (100×87 PNG canvas, flat-topped hex with edges
  0..5 clockwise from Top).
- **Deterministic output:** fixed seeds and deterministic ZIP metadata/ordering make repeated runs
  byte-identical.
- **Original art only:** committed sprites under `tools/terrain-generator/sprites/snow/` are
  grayscale luminance+alpha pixel art authored for MakaMek; style configs supply palette ramps.
- **Automated validation and visual QA:** the validator gates generation, and every run emits a
  contact sheet plus a synthetic composite map (PNG + app-loadable JSON).

## Generator Layout and Flow

```text
uv run --script tools/terrain-generator/generate.py --config configs/snow.json
  -> config.load_config + sprite library check
  -> base.generate_base_variants        (base.png + base-N.png)
  -> overlays.generate_overlay_variants (lightwoods/heavywoods/rough/rubble*.png)
  -> bitmasks.generate_water_tiles      (terrains/water/{6-bit mask}.png, 14 canonical)
  -> bitmasks.generate_road_tiles       (terrains/road/{6-bit mask}.png, 14 canonical)
  -> edges.generate_edge_tiles          (edges/top-0..5.png, bottom-0..5.png)
  -> packaging.write_unpacked_tree + write_mmtx_package
  -> preview.build_contact_sheet + build_preview_map + preview map JSON
  -> validation.validate_package + validation-report.json
```

Default output locations:

| Output | Default path (gitignored) |
|---|---|
| MMTX package | `artifacts/hexes/biomes/<packageFile>` (snow: `snow.mmtx`) |
| Unpacked tree | `artifacts/terrain-generator/<name>/unpacked/` |
| Previews | `artifacts/terrain-generator/<name>/preview/` (`contact-sheet.png`, `preview-map.png`, `preview-map.json`, `validation-report.json`) |

The package folder is deliberately `artifacts/hexes/biomes/`: the app's Filesystem provider for
`Hexes` resolves `<configured path>/hexes/biomes/*.mmtx`, so adding a Filesystem provider pointing
to the repository's `artifacts` directory picks up the generated package without manual copying.

## Style Config Format

Each config lives in `tools/terrain-generator/configs/<name>.json` and contains:

- `name`: workspace folder name and default config identifier.
- `packageFile`: archive file name written under the package directory.
- `spriteLibrary`: folder name under `tools/terrain-generator/sprites/` to load sprites from.
- `manifest`: `id`, `name`, `version` (semver, snow is `1.0.0`), `requiredMakaMekVersion`,
  `description`, `author`, `provenance`. The writer emits these as `manifest.json`.
- `seeds`: deterministic integer seeds per tile family (`base`, overlay categories, `water`,
  `road`, `edges`).
- `palette`:
  - `base` (`snow`, `snowLight`, `snowShade`, `snowDeep`, `sparkle`)
  - `water` (`deep`, `mid`, `shallow`, `seam`) for liquid water
  - `road` (`packed`, `packedLight`, `rut`, `rutDark`, `edge`)
  - `cliff` (`rockDark`, `rockMid`, `rockLight`, `snowCap`, `snowShade`, `shadow`)
  - `spriteSets.<set>.ramp`: ordered dark→light colours used to recolour grayscale sprite
    luminance values.
- `tiles`:
  - `base`: variant count, dune band count, drift strength, sparkle count range, border clearance.
    Dunes gently fade into the main snow colour near edges so adjacent tiles blend without a
    contrasting hex border.
  - `overlays.<category>`: variant count, weighted sprite descriptors (`set`, `file`, `weight`),
    count range, spread, optional shadow. Categories are the canonical terrain names
    (`lightwoods`, `heavywoods`, `rough`, `rubble`).
  - `water`: shoreline inset/amplitude/taper, corner bump, minimum shore inset, corner softness,
    connection channel half-width/length, seam strip width, shore-rim width, snowy bank width.
  - `road`: half width, rut band positions, shoulder width, interior clearance, isolated turnpad
    radius.
  - `edges`: cliff band depth range, end margin, snow-cap depth and overdraw margin (small overdraw
    covers joins/vertices between neighbouring tiles).

### Seam Rules Used by the Generators

- **Base:** the main snow colour is dominant and the dune field gently fades to it before the hex
  silhouette, so neighbouring snowfield variants meet without any contrasting rim or hex outline.
- **Water (14 canonical masks):** each mask's active bits connect to the corresponding hex edges.
  Like the reference grassland water, the surface is flat liquid blue with only a very subtle
  fine grain (no directional pattern), so rotation cannot expose mismatched textures. Inactive
  edges are carved by a smooth multi-frequency shoreline into organic rounded lobes. Each active
  edge additionally gets a straight connection channel centred on the edge midpoint and extending
  perpendicular to it into the tile, merging into the rounded body deeper inside; coastlines along
  the channel are parallel to its normal, so connected tiles join in a straight line with
  perpendicular coast direction rather than curved shoulders or tabs on adjacent edges. Near edge
  endpoints the inset increases by a corner bump and adjacent edge margins are combined with a
  soft-min corner for clean joins. A snowy bank is drawn on the land side and a shallow rim inside
  the water. Pixels along active seams use a single uniform seam colour so any canonical tile
  rotated by the engine (`-rotationSteps * 60°`) still matches an adjacent active edge exactly.
- **Road (14 canonical masks):** each active bit draws a symmetric snowy track to that edge
  midpoint. Single arms have rounded dead-end caps, two-arm turns follow a quadratic Bezier around
  the hex centre with rounded outer/inner edges, and intersections join through a rounded central
  disk. Tracks extend slightly past each edge for a flat clipped cross-section that depends only on
  perpendicular offset from the centreline, making them rotation-invariant and seamless across
  connected edges; inactive edges stay transparent. Mask `000000` is a small isolated turn pad.
- **Overlay sprites:** trees are drawn as top-down canopies (radial bough silhouettes with snow on
  branch tips) matching the game's top-down board view; rocks, drifts and debris share the same
  grayscale-plus-palette-ramp sprite pipeline.
- **Edges (12 files):** for each direction 0..5, `top-D` and `bottom-D` share one deterministic
  cliff band mask. The band depth varies strongly along the edge (tapering near vertices) so cliffs
  read as irregular rock slopes rather than rectangular strips. Rock striations run perpendicular
  to the edge (constant down the slope, varying continuously along the edge), are symmetric in
  tangent offset and share one seed per opposite-edge pair, so a high hex's top band and the low
  neighbour's bottom band meet with matching columns and no visible border. Snow caps sit on the
  inner high/low lips. Bands extend to the vertices and use a small overdraw margin to cover any
  seams between neighbouring tiles; the paired files therefore have identical geometry.

## Validation

Run the standalone validator or rely on `generate.py`:

```bash
uv run --script tools/terrain-generator/validate.py \
  --package artifacts/hexes/biomes/snow.mmtx [--json]
```

It accepts either a `.mmtx` archive or an unpacked directory and fails on any error. Covered checks:

- **Archive/format:** ZIP opens, entries have canonical names, PNG IHDR is 8-bit RGBA colour type 6,
  Pillow verifies/decodes every image, dimensions are exactly 100×87.
- **Manifest:** required id/name/version(required MakaMek version/description/author/provenance),
  valid semver and id characters.
- **Completeness:** `base.png` + at least one `base-N.png`; `lightwoods`, `heavywoods`, `rough`,
  `rubble` each with at least 3 variants; all 14 canonical water and road masks and no
  non-canonical masks; all 12 `edges/{top,bottom}-0..5.png`.
- **Silhouette/alpha:** no non-transparent pixels outside the shared hex mask (edge tiles may
  overdraw by up to 3 px to cover joins); bases fully opaque inside; overlays have a transparent
  background and visible feature pixels.
- **Bitmasks:** active mask bits reach the shared boundary, inactive bits do not; water seam
  samples across every active edge use one identical seam colour; road seam cross-section
  histograms across all active edges match within tolerance and spill check passes outside the
  track.
- **Cliffs:** top/bottom support masks are identical per direction and hug the expected hex edge.
- **Determinism:** regeneration with the same config/sprite library is verified by byte-identical
  `.mmtx` package hashes.

## Adding a New Biome

1. Add a config under `tools/terrain-generator/configs/<biome>.json` by copying `snow.json` and
   changing `name`, `packageFile`, manifest metadata, seeds, palette, and optionally the overlay
   sprite lists/recipes. A palette-only change (see `palette-swap-proof.json`) needs no new sprites
   and no code changes.
2. If new sprites are needed, add original grayscale (luminance+alpha) PNGs under
   `tools/terrain-generator/sprites/<library>/` and reference them as `set` + relative `file` in
   overlay recipes. Add the matching ramp(s) under `palette.spriteSets`. Keep the source library
   committed and document provenance in the config manifest.
3. Optionally add seeds/recipes for more variants or different densities/insets; all values are
   read by the generic generators.
4. Run:
   ```bash
   uv run --script tools/terrain-generator/generate.py \
     --config tools/terrain-generator/configs/<biome>.json
   ```
   This writes `<packageFile>` into `artifacts/hexes/biomes/`, plus the unpacked tree, contact
   sheet, synthetic preview map and validation report under
   `artifacts/terrain-generator/<name>/`. The validator must pass.
5. Review `contact-sheet.png` and `preview-map.png`. To check in the app, add a **Filesystem**
   provider for Hexes pointing at `<repo>/artifacts` and load the generated
   `preview-map.json` (or a copy of any map with `"Biome"` set to the new manifest id) from Map
   Config → Load Map from File.

## In-App Verification Checklist

1. Regenerate the snow package with the single command above; confirm validation is ok.
2. Add a Filesystem provider for Hexes with path `<repo>/artifacts` and load
   `artifacts/terrain-generator/snow/preview/preview-map.json`.
3. Confirm repeated lightwoods/heavywoods/rough/rubble hexes show distinct deterministic variants
   (same hex always same variant), water and road networks join without seams under rotation, and
   the elevated plateau cliffs show top/bottom edges without gaps or artefacts.
4. Confirm the snow manifest in the package reports id `makamek.biomes.snow`, version `1.0.0`, and
   original-generated-assets provenance.
