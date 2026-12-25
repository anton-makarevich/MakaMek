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
uv run --script tools/terrain-generator/generate.py --config tools/terrain-generator/configs/snow.json
  -> config.load_config + sprite library check
  -> base.generate_base_variants        (base.png + base-N.png)
  -> overlays.generate_overlay_variants (lightwoods/heavywoods/rough/rubble*.png)
  -> bitmasks.generate_water_tiles      (terrains/water/{6-bit mask}.png, 14 canonical)
  -> bitmasks.generate_road_tiles       (terrains/road/{6-bit mask}.png, 14 canonical)
  -> edges.generate_edge_tiles          (edges/top-0..5.png, bottom-0..5.png)
  -> packaging.write_unpacked_tree + write_mmtx_package
  -> preview.build_contact_sheet + build_preview_map (engine-faithful) + preview map JSON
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
  `description`, `author`, optional `labelsColor` (opaque `#RRGGBB` label/outline color; both
  shipped configs emit `#000000`), optional `previewColors` (map-preview palette with `clear`,
  `lightWoods`, `heavyWoods`, `rough`, `water`, `road`, `rubble`, `background`,
  `elevationAbove` and `elevationBelow` as opaque `#RRGGBB` values; the snow config supplies its
  winter palette), optional `supportedTerrains` (non-empty array of unique canonical lowercase
  terrain identifiers from `clear`, `lightwoods`, `heavywoods`, `rough`, `water`, `road`,
  `pavement`, `bridge`, `rubble`; it must include `clear`) and `provenance`. The writer emits
  these as `manifest.json`.
  When `supportedTerrains` is absent the config keeps the legacy behaviour and emits every
  terrain family (`Snow` and the palette-swap proof rely on this). When present, the pipeline
  emits only base/edges plus overlays declared in the list and only the water/road bitmask
  families their declarations require; the preview image and `preview-map.json` use the same
  filtered layout, replacing omitted sample terrains with `clear`. `clear` is the default
  terrain every declaration must include. `makamek.biomes.grasslands` is reserved for the
  universal fallback and may not declare a restricted list.
- `seeds`: deterministic integer seeds per tile family (`base`, overlay categories, `water`,
  `road`, `edges`).
- `palette`:
  - `base` (`snow`, `snowLight`, `snowShade`, `snowDeep`, `sparkle`)
  - `water` (`deep`, `mid`, `shallow`, `seam`, optional `bank` wet-edge colour, derived from
    `deep` when absent) for liquid water
  - `road` (`packed`, `packedLight`, `rut`, `rutDark`, `edge`)
  - `cliff` (`rockDark`, `rockMid`, `rockLight`, `snowCap`, `snowShade`, `shadow`)
  - `spriteSets.<set>.ramp`: ordered dark→light colours used to recolour grayscale sprite
    luminance values.
- `tiles`:
  - `bleed`: pixels that base, water and road tiles paint past the hex edge (see Seam Rules).
  - `base`: variant count, wind angle and streak stretch shared by all variants, coarse/fine noise
    wavelengths, per-pixel jitter, tone thresholds (`deepBelow`, `shadeBelow`, `lightAbove`) and
    sparkle count range.
  - `overlays.<category>`: variant count, weighted sprite descriptors (`set`, `file`, `weight`) and
    a `layout`. Categories are the canonical terrain names (`lightwoods`, `heavywoods`, `rough`,
    `rubble`).
    - `scatter` (default): count range, spread around the centre, optional ellipse shadow.
    - `import`: copies `variants` tiles byte-for-byte from another package (`source`, a
      repo-relative `.mmtx`; `sourceName` defaults to the category). Used for rough and rubble,
      which reuse the grasslands boulders and rubble in every biome. Imported bytes are never
      decoded, resampled or re-encoded, so MegaMek-derived art (CC BY-NC-SA 4.0) stays "as-is"
      per AGENTS.md; it keeps its native 84×72 size and the engine scales it into the hex rect.
      Optional `scale` (0–1, default 1) shrinks the feature without touching its pixels: the
      source is centred on a transparent canvas `1/scale` larger with the same aspect ratio (e.g.
      84×72 → 112×96 at 0.75), so the engine's stretch into the hex rect draws it smaller. The
      snow biome uses `scale: 0.75` for rubble. A biome that imports such art must say so in its
      manifest `provenance`.
    - `forest`: coverage-driven woods. Trees are added where they overlap existing canopy least
      until `coverage` (share of the hex under canopy) is reached, rejecting placements above
      `maxOverlap` and pulling spots towards the hex centre by `centreBias` (pure overlap
      minimisation pushes trees to the rim and leaves an empty middle), keeping canopies `edgeMargin` px inside the hex (negative values let them be
      cut by the hex edge) and capping at `maxTrees`; the smallest sprite fills gaps when larger
      ones no longer fit. Sprites are varied by lossless 90° rotations/flips, shadows follow each
      silhouette offset by `shadowOffset` with `shadowAlpha`, and `floorAlpha` tints the ground under
      the canopy.
  - `water`: shoreline inset/amplitude/taper, corner bump, minimum shore inset, corner softness,
    connection channel half-width/length, river half-width plus meander width variation, lateral
    wobble and fade-in length (`riverHalfWidth`, `riverMeander`, `riverWobble`, `riverEndFade`),
    seam strip width and `bankProfile`: colour stops `[distance, colour, alpha?]` along the signed
    shore distance (negative = land). A colour is `group.name` from the palette (`base.snowLight`,
    `water.bank`, …) or a `#hex`; alpha defaults to 255 and stops are smoothstep-interpolated. The
    first stop is where the land-side bank starts (alpha 0 fades it into the base), the last is
    where open water (`mid` with grain) begins. `minimumShore` must leave room for the land-side
    part (≥ |first stop|), and `channelLength` must reach well into the lake body; otherwise the
    channel's rounded end draws a phantom shore band across the water.
  - `road`: half width (12.5, i.e. a 25 px track comparable to the reference grassland roads),
    snow-berm shoulder width, rut bands (`ruts`: pairs of inner/outer centreline offsets) with a
    dark centre line (`rutDarkHalf`), packed centre stripe (`centreLight`), interior clearance for
    snow chips and isolated turnpad radius.
  - `edges`: top/bottom band depth at the vertices plus along-edge amplitude
    (`topVertexDepth`, `topAmplitude`, `bottomVertexDepth`, `bottomAmplitude`), soft inner rim width
    (`lipWidth`), shadow share and opacity of the bottom band (`shadowFraction`, `shadowAlpha`),
    length of the vertex fade (`endFade`), overdraw across the band's own edge (`overdraw`) and
    across the other edges (`sideOverdraw`), striation wavelength (`stripeScale`) and the
    anti-aliasing supersample factor (`supersample`).

### Seam Rules Used by the Generators

- **Bleed:** the engine draws every tile unclipped into the hex rect at fractional positions, so a
  tile clipped exactly to the hex leaves an anti-aliased hairline at every seam through which the
  layer below shows. Water and road tiles paint `bleed` pixels past their connected edges, where the
  neighbour paints the same profile. Base tiles bleed across every edge: the renderer draws terrain
  layer by layer (`Ground`, `WaterSurface`, `ElevationEdges`, `Overlays`, `RoadSurface`,
  `BridgeDeck`, `OutlineAndHighlights`, `Labels`, `BoundaryOutlines`), so all bases finish before
  water, cliff bands, overlays or roads and any bleed is covered by later layers. The 100×87 canvas
  has no room past the top and bottom edges (and therefore past the two edges that become slanted
  when the engine rotates a canonical bitmask tile), so the renderer also scales rotated water and
  road tiles by `1 + 2 / HexWidth` around the hex centre (~1 px overdraw); the preview compositor
  mirrors the same overscan.
- **Base:** a statistically stationary texture of fine, low-contrast, wind-streaked grain (coarse
  plus fine value noise stretched along a wind direction shared by all variants, plus per-pixel
  jitter, posterised into the snow tones) runs unchanged up to the hex edge. There are no large
  features and no fade to a flat border colour, either of which would make each hex readable as a
  cell, so neighbouring variants meet without a visible seam, as in the reference grassland.
- **Water (14 canonical masks):** each tile is a signed-distance union of a rounded lake body and
  per-edge connection channels. Like the reference grassland water, the surface is flat liquid blue
  with only a very subtle fine grain, so rotation cannot expose mismatched textures. Inactive edges
  are carved by a smooth multi-frequency shoreline into organic lobes; near edge endpoints the inset
  grows by a corner bump, the wave fades out and adjacent margins are combined with a soft-min
  corner, so a coast meets a connected edge at a position independent of the mask. Each active edge
  gets a straight channel centred on its midpoint and perpendicular to it. Its width depends only on
  whether the two hexes at the edge's ends are water, which both neighbours see (mirrored):
  - both ends land (both adjacent edges inactive): a narrow **river** channel (`riverHalfWidth`);
    the lake body treats such an edge as shore, so the channel is a narrow inlet;
  - otherwise: the wide channel (`channelHalfWidth`) merging into the body, which stays open towards
    the edge.
  Masks with exactly two connections on non-adjacent edges (`000101` bend, `001001` straight) are
  **river/canal** segments and have no lake body: a channel of the river width runs between the two
  edge midpoints (straight, or a quadratic Bezier around the centre), meeting both edges
  perpendicularly with the nominal width, with gentle meander and width variation fading in only
  away from the edges. Banks give the shore depth without any light direction (tiles are rotated
  by the engine, so a directional shadow would point a different way in every hex): the colour is
  a function of the signed shore distance only (`bankProfile`): a light snow lip fading into the
  base, a shaded slope, a dark wet edge at the waterline, a dark band under the bank, bright
  shallows and a smooth blend into open water. Because the shore field near an active edge
  depends only on the edge's adjacency key, the bands continue across seams. The land-side lip
  fades out within ~2 px of inactive edges so it never reaches a land neighbour. Open water along
  active seams uses the single seam colour (equal to `mid`) with the grain faded out, so any
  canonical tile rotated by the engine (`-rotationSteps * 60°`) still matches an adjacent active
  edge.
- **Road (14 canonical masks):** each active bit draws a symmetric packed-snow road to that edge
  midpoint, 25 px wide with snow-berm shoulders, two pairs of wheel ruts and a packed centre
  stripe. Single arms have rounded dead-end caps, two-arm turns follow a quadratic Bezier around the
  hex centre, and intersections join through a rounded central disk. The colour depends only on
  the distance from the centreline, making the road rotation-invariant and seamless across
  connected edges; profile boundaries are anti-aliased so ruts stay smooth when the engine rotates a
  tile. Tracks extend past each edge into the bleed; inactive edges stay transparent. Mask `000000`
  is an isolated turn pad.
- **Overlay sprites:** trees are drawn as top-down canopies (radial bough silhouettes with snow on
  branch tips) matching the game's top-down board view; rocks, drifts and debris share the same
  grayscale-plus-palette-ramp sprite pipeline.
- **Edges (12 files):** the engine draws `top-D` on the high hex and `bottom-(D+3)` on its low
  neighbour (`BattleMap.GetHexEdges` uses `Level - neighbour.Level`), so those two tiles meet across
  one shared edge. Both come from a single cross-section profile `C(s, n)`: `s` is the tangent
  offset measured in a canonical direction per edge axis (`min(D, D+3)`), so a map point has the same
  `s` in both tiles, and `n` is the signed distance from the edge line (positive on the high side).
  The top tile paints `n ∈ [-overdraw, topDepth(s)]`, the bottom tile `n ∈ [-bottomDepth(s),
  overdraw]`; the overlap is painted identically, so the seam does not depend on draw order. Bands
  are capsules around the edge segment: past each vertex the band continues as a round cap whose
  colour depends only on the radial distance from the vertex, and depth noise, striations and the
  rim-to-face gradient fade out before the vertices, where every edge uses the same depth. Bands
  from different edges and different hexes therefore join cleanly at shared vertices: outer corners
  are filled by the caps, and inner corners overlap with matching colours. The top band's inner rim
  fades out in alpha rather than ending in an opaque lip, so a band drawn over a neighbouring band in
  an inner corner does not leave a light notch. The bottom band ends in a semi-transparent shadow.
  Tiles are rendered with supersampling for anti-aliased contours.

## Preview Map

`preview-map.png` is composited the way `HexRenderControl` renders the board: layer by layer across
the whole board in canonical order (`Ground`, `WaterSurface`, `ElevationEdges`, `Overlays`,
`RoadSurface`), with hexes visited in back-to-front order within each layer. Each PNG is scaled into
the logical 100×86.6 rect at fractional map positions, bitmask tiles are rotated by `-steps * 60°`
around the hex centre with the same `1 + 2 / HexWidth` overscan on water/road tiles, bilinear
sampling is used and nothing is clipped to hex boundaries. Seams, anti-aliasing hairlines and
rotation artefacts therefore look as they do in the app (rendered at 2× for inspection). The
synthetic map covers a lake feeding a river (straight and bent river segments, two road crossings)
that ends in a pond under a cliff, an isolated pond, road junctions, plateaus with convex and
concave cliff corners, a two-level step and woods clusters; `preview-map.json` is the same map
loadable in the app.

## Validation

Run the standalone validator or rely on `generate.py`:

```bash
uv run --script tools/terrain-generator/validate.py \
  --package artifacts/hexes/biomes/snow.mmtx [--json]
```

It accepts either a `.mmtx` archive or an unpacked directory and fails on any error. Covered checks:

- **Archive/format:** ZIP opens, entries have canonical names, PNG IHDR is 8-bit RGBA colour type 6,
  Pillow verifies/decodes every image, dimensions are exactly 100×87. Imported overlays are the
  exception: they are at least the native MegaMek 84×72 with that aspect ratio (padded when
  scaled down), may be palette PNGs (colour type 3), are listed under `checks.importedOverlays`
  and may touch the hex outline by 1 px.
- **Manifest:** required id/name/version(required MakaMek version/description/author/provenance),
  valid semver and id characters; optional `labelsColor` and `previewColors` must use opaque
  `#RRGGBB` strings; optional `supportedTerrains` must be a non-empty array of unique canonical
  lowercase terrain names including `clear` and may not restrict the reserved Grasslands biome.
  Manifest field names are matched case-insensitively, and conflicting case variants of the
  same field are rejected.
- **Completeness:** `base.png` + at least one `base-N.png`; all 12 `edges/{top,bottom}-0..5.png`.
  Legacy packages (no `supportedTerrains`) require `lightwoods`, `heavywoods`, `rough`, `rubble`
  each with at least 3 variants and all 14 canonical water and road masks. Packages declaring
  `supportedTerrains` require only the declared overlay families (with the same >=3 variants) and
  the canonical water/road masks for their declared families, and must not emit undeclared
  overlay or bitmask families; non-canonical masks are always rejected.
- **Silhouette/alpha:** no non-transparent pixels outside the shared hex mask, except the bleed of
  base/water/road tiles (up to 2 px in any direction) and the overdraw of edge tiles (up to 3 px);
  bases fully opaque inside; overlays have a transparent background and visible feature pixels.
- **Bitmasks:** active mask bits reach the shared boundary, inactive bits do not; every active
  water edge is opaque at its midpoint in one identical seam colour; the water coverage profile
  along an active edge is the same for every edge with the same adjacent-edge pattern and mirrors
  across the shared edge (so lake, river and inlet seams match from both sides); the colours just
  inside each active edge (shore bands included, bilinear premultiplied) match within the same key
  and mirrored (max channel diff ≤ 48, mean ≤ 6; report `waterShoreColorWorst`); road cross-sections
  sampled along every active edge match within tolerance and nothing spills outside the track.
- **Cliffs:** every band hugs its hex edge; `top-D` and `bottom-(D+3)` are sampled at the same map
  points along the shared edge (bilinear, premultiplied) and must match; bands sampled along the
  adjacent edges around each vertex must agree across all top tiles and across all bottom tiles.
- **Determinism (manual check, not run by the validator):** regenerating with the same config/sprite
  library should produce a byte-identical `.mmtx`; compare the package hashes of two runs.

## Shipped biomes

- **Snow** (`configs/snow.json`, `data/hexes/biomes/snow.mmtx`): legacy universal declaration
  (omits `supportedTerrains`) covering all terrain families.
- **Desert** (`configs/desert.json`, `data/hexes/biomes/desert.mmtx`): declares
  `["clear", "rough"]`; warm sand/sandstone base and cliff palette, original scatter rough sprites
  under `sprites/desert/rough/`, no water/road/woods art.
- **Moon** (`configs/moon.json`, `data/hexes/biomes/moon.mmtx`): declares `["clear", "rough"]`;
  cool gray regolith/basalt palette, original fracture/crater/rubble sprites under
  `sprites/moon/rough/`, no water/road/woods art.
- **Grasslands** (`data/hexes/biomes/grasslands.mmtx`): shipped legacy package, universal fallback.

## Adding a New Biome

1. Add a config under `tools/terrain-generator/configs/<biome>.json` by copying `snow.json` (or
   `desert.json` for a restricted terrain set) and changing `name`, `packageFile`, manifest
   metadata, seeds, palette, and optionally the overlay sprite lists/recipes. Declare
   `manifest.supportedTerrains` when the biome only supports some terrains. A palette-only change
   (see `palette-swap-proof.json`) needs no new sprites and no code changes.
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
