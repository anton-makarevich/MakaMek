# WASM weapon-attack highlight and label performance investigation

**Date:** 2026-12-21  
**Issues:** #2080 (WASM performance), #2085 (directional indicator refactor)

## Verdict

The #2085 indicator refactor addressed control placement, geometry sharing and reconciliation,
but it did not change the dominant frame cost reported for WASM weapon attack selection: the
board's full render pass. The render pass scales badly with the two things visible in that
phase: hundreds of hex highlights and labels. On the single-threaded interpreted WASM baseline
these measurements used, that cost is both CPU time and managed allocations that trigger GC.
Release publishes now default to hybrid Mono WASM AOT; see
[wasm-aot-evaluation.md](wasm-aot-evaluation.md).

Headless Skia measurements on a 24×24 board with 416 range highlights (the same workload
shape reported in #2080) show:

| Configuration | Render mean | Allocated / render | Relative |
|---|---:|---:|---:|
| 416 highlights, no labels | 4.7–4.9 ms | 298 KB | baseline |
| 416 highlights, `ShowLabels=true` only | 7.3–7.5 ms | 1.72 MB | +~54%, +1.4 MB |
| 416 highlights, `ShowHighlightLabels=true` only | 9.2–9.3 ms | 2.62 MB | +~91%, +2.3 MB |
| 416 highlights, both label options on | 12.0–12.2 ms | 4.03 MB | +~150%, +3.7 MB |

Highlight labels alone add ~4.5 ms and ~2.3 MB per render, more than all coordinate labels.
The both-labels case triggers Gen0/Gen1/Gen2 collections during the benchmark (roughly one
Gen2 every ~20–30 renders on this desktop measurement). The interpreter baseline has no JIT
tier and runs the C# render loop on a single thread, so the same allocations and loop work are
expected to cost substantially more there; AOT reduces the CPU component but not managed
allocations or GC pressure.

This pass did not run a browser/WASM trace yet; see the WASM validation plan at the end.
The numbers below come from the real headless Skia app and CPU probes on the same checkout.

## Evidence

### Render benchmark

`tests/MakaMek.Avalonia.Benchmarks/HighlightRenderBenchmarks.cs` was extended to cover
`ShowHighlightLabels`, the real localization service, and the 416-highlight shape. Command:

```bash
dotnet run -c Release --project tests/MakaMek.Avalonia.Benchmarks -- \
  --highlights --filter "*Render_416*" --warmupCount 1 --iterationCount 2
```

Environment: Windows 11, AMD Ryzen 7 7800X3D, .NET 11.0.1, headless Skia (`UseSkia()`,
`UseHeadlessDrawing = false`), 1280×800 render target.

Key observations from the code and benchmark:

1. **`ShowLabels` (default on) draws 576 coordinate labels every render.** They are cached as
   `FormattedText` objects, but the pass still issues hundreds of `DrawText` calls and allocates
   ~1.4 MB per render in supporting work. That alone is comparable to the entire terrain pass.
2. **`ShowHighlightLabels` is not cached at all.** In `HexRenderControl.RenderLabels`
   (`src/MakaMek.Avalonia/MakaMek.Avalonia.Controls/HexRenderControl.cs`) every highlighted
   hex creates a new `FormattedText` on every render, and calls `highest.Render(...)` first:

   - `AttackReachableHighlight.Render` does `string.Join(", ", WeaponNames)` per highlighted hex.
   - `LosBlockingHighlight.Render` resolves a localized string and `string.Format`s it per hex.
   - The `FormattedText` with trimming, max width and max height is rebuilt from scratch.

   For 416 highlighted hexes this is ~416 new text layouts and strings per frame. That matches
   the measured +4.5 ms and +2.3 MB.

3. **Highlight drawing is per-hex call heavy.** `RenderOutlineAndHighlights` pushes a translation
   transform and calls `DrawGeometry` once per highlight per hex (plus the 576 hex outlines when
   `ShowOutline` is on). `RenderBoundaryOutlines` draws each boundary edge individually with a
   dictionary lookup per hex. Skia/WebGL has per-draw CPU overhead; batching the geometry once
   per highlight change would replace hundreds of transforms/draws with a few draws.

4. **Terrain pass allocates and looks up by interpolated string keys every render.**
   `RenderGround`, `RenderWaterSurface`, `RenderElevationEdges`, `RenderOverlays` and
   `RenderRoadSurface` rebuild `$"variants:..."`, `$"base:..."`, `$"selection:..."`,
   `$"water:..."`, `$"road:..."`, `$"overlay:..."` keys and look them up in dictionaries/ConcurrentDictionaries
   for every hex/terrain/edge on every render. `RenderOverlays` also calls
   `terrain.Id.ToString().ToLowerInvariant()` per terrain per render. This is the bulk of the
   ~298 KB allocated per no-label render and pure overhead on WASM.

5. **One board-sized control means one invalidated board pass.** `HexRenderControl` draws every
   layer from a single `Render` override and has no viewport clipping or layer caching. Any
   invalidation of the board (highlight change, label/config change, or a frame dirty rect that
   intersects the board) replays the whole terrain/highlight/label command set. The #2085
   indicator refactor shrank indicator dirty rectangles but did not reduce the board pass's
   command count or allocations.

### CPU probe for entering weapon attack

A separate probe on the same map shape (24×24 mixed terrain, 416 highlighted hexes, warm LOS
path cache) measured the non-render CPU work when an attacker is selected:

| Work | Native JIT (warm) | Allocated |
|---|---:|---:|
| `BattleMap.GetLineOfSight` ×416 (warm path cache) | 1.20 ms | 344 KB |
| Firing arc scan (4 weapons, range 15) | 0.62 ms | 226 KB |
| `GetHexes().Select(...).ToHashSet()` (done in `BattleMapViewModel.HighlightRegions`) | 0.03 ms | 34 KB |
| `HighlightBoundaryOutlineTracker.BuildForRegions` (416) | 0.39 ms | 225 KB |
| `HexHighlightStore.Add` (416) + clear | 0.09 ms | 140 KB |

That is ~1 MB of managed allocations and several milliseconds before rendering even starts,
on native JIT. Contributing code paths:

- `BattleMapViewModel.HighlightRegions` / `HighlightCoordinates` materialize the entire board's
  coordinate set with `battleMap.GetHexes().Select(h => h.Coordinates).ToHashSet()` and then
  build a filtered dictionary copy on every highlight change. `battleMap.IsOnMap` is already an
  O(1) bounds check.
- `HighlightBoundaryOutlineTracker.BuildForRegions` uses LINQ `Select`/`Where`/`ToDictionary`
  and allocates anonymous objects plus a new dictionary for the whole region.
- `WeaponRangeHighlighter.CreateWeaponCandidate` calls `GetCoordinatesInRange`/`GetFiringArc`
  (`Math.Acos`/`Math.Sqrt`) per candidate per weapon arc; repeated per attacker/torso rotation.
- `LineOfSightCalculator.Calculate` allocates a path list per call through
  `LineOfSightCache.TryGetPath` (`[.. directPath]` plus `Skip(...).ToList()`), and a
  `LineOfSightHexInfo` record per intervening hex. `LineTo` itself allocates lists/candidates
  and uses LINQ per step.
- When a target is selected, `WeaponSelectionPresenter.Update` evaluates
  `WeaponRangeHighlighter.IsWeaponInRange(weapon, target, ...)` (a fresh `GetLineOfSight` per
  weapon) and then `ToHitCalculator.GetModifierBreakdown` calls `GetLineOfSight` again per
  weapon, plus a reversed partial-cover LOS.

These are one-off click/turn costs rather than per-frame costs, but on WASM they can make the
attacker/target click feel stalled before the first highlight frame appears.

### Indicator animation still has large dirty rectangles

`DirectionalDotsControl` animates `Shape.StrokeDashOffset` on one `Path` covering the full
indicator line (`src/MakaMek.Avalonia/MakaMek.Avalonia/Controls/DirectionalDotsControl.cs`,
`DirectionalDotsMotion.cs`). The dirty rectangle is the bounding box of the entire line, so
every frame re-rasterizes the whole diagonal line; the #2085 benchmark still measured
~3.7 ms/frame for 24 animated weapon indicators versus ~0.18 ms/frame for 24 movement
segments. This is secondary to the label/highlight board cost but remains a per-frame cost
while declarations or selections animate.

## Optimization opportunities

Ranked by expected impact for weapon-attack WASM frames vs risk.

### 1. Cache highlight labels and remove per-render text creation (highest, low risk)

In `HexRenderControl`:

- Add a per-coordinate highlight-label `FormattedText?` cache (similar to `_coordLabelCache` /
  `_terrainLabelCache`), invalidated in `OnHexHighlightsChanged`, `OnHexUpdated`,
  `OnHexRemoved`, `SetHighlightStore`, `ApplyBiomeLabelColor`, `ClearCaches`, and on
  configuration/language changes.
- Resolve `highest.Render(_localizationService)` once per highlight change rather than per
  render, or cache the rendered string alongside the `FormattedText`.
- Keep the max-width/trimming configuration in the cached object.

Expected: removes the measured +4.5 ms / +2.3 MB per 416-highlight render on desktop and the
corresponding text-layout CPU/GC on WASM.

### 2. Draw highlights, outlines and boundaries as batched cached geometry (high, low-medium risk)

Build geometry only when the highlight store or board scene changes:

- One `StreamGeometry`/`GeometryGroup` per highlight style containing all highlighted hex
  polygons translated into board coordinates; draw once per style with its cached pen/fill.
- One cached geometry for the board's hex outlines (`ShowOutline`) instead of 576
  `PushTransform` + `DrawGeometry` calls per render.
- One cached geometry per boundary pen style for boundary outlines instead of one
  `DrawLine` per edge plus dictionary lookup per render.
- Remove the per-hex `PushTransform` from outline/highlight rendering.

Expected: removes ~416+576 transforms and draw calls per render, most of the ~0.9 ms
highlight cost on desktop and far more Skia/WebGL call overhead on WASM; makes highlight
changes rebuild once instead of on every frame.

### 3. Precompute per-hex render descriptors; stop rebuilding string keys on every render

Resolve each hex's base/water/edge/overlay/road bitmap and key once when the scene/bitmap cache
changes, and let `RenderGround`/etc. draw from those cached fields. At minimum:

- Cache `GetAssetVariantsKey`, `BaseKey`/`OverlayKey`/etc. per hex/entry instead of
  interpolating and looking up per render.
- Cache the lowercase terrain-type string per terrain id (or precompute it once on the scene
  entry).
- Avoid `ConcurrentDictionary` lookups on the render path after prefetch has completed;
  use a plain per-renderer cache populated on `DecodedBitmapCache` invalidation.

Expected: eliminates most of the ~298 KB no-label per-render allocation and the dictionary/
string CPU work that is especially expensive on interpreted WASM.

### 4. Remove full-board allocation work in highlight application

- In `BattleMapViewModel.HighlightRegions`/`HighlightCoordinates`, replace the
  `GetHexes().Select(...).ToHashSet()` with `battleMap.IsOnMap(pair.Key)` when filtering.
  Even better, have callers pass already-validated maps or filter in one pass without a copy.
- Rewrite `HighlightBoundaryOutlineTracker.BuildForRegions`/`BuildFor` with plain loops and
  reusable arrays/sets; avoid LINQ anonymous objects and intermediate dictionaries.
- Batch `HexHighlightStore` mutation/notification without rebuilding the whole dictionary.
- In `WeaponRangeAnalyzer`/`WeaponRangeHighlighter`, cache firing-arc coordinate sets keyed by
  `(origin, facing, arc, range)` and reuse per mount level; avoid redundant set/dictionary
  copies.
- In `LineOfSightCache.TryGetPath`/`Calculate`, return an immutable/read-only view or avoid the
  two list copies per query; avoid `LineOfSightHexInfo` allocations in heightless range queries
  if only `HasLineOfSight`/`BlockReason` is needed (or make the info small structs).
- Cache the target's LOS per mount level in `WeaponSelectionPresenter.Update` so each weapon
  does not recompute LOS twice per click.

Expected: cuts the one-off ~1 MB click/turn allocation and native ~2–3 ms work; on WASM this
should remove a noticeable part of attacker/target selection latency.

### 5. Bake static layers / split board layers (highest architectural win for WASM frames)

Because `HexRenderControl` is one board-sized custom render control, any frame that intersects
the board can replay hundreds/thousands of draw commands. Consider rendering immutable layers
into `RenderTargetBitmap` caches:

- static terrain composite (base/water/edges/overlays/roads), rebuilt only on scene/asset
  change;
- labels composite, rebuilt on label config/terrain/biome change;
- highlight/boundary composite, rebuilt on highlight change.

Draw each cached bitmap as a single image in the live `Render` (and invalidate only the
affected composite). Memory is full-board RGBA per layer; evaluate the board extent at the
supported zoom range and consider rendering only the terrain layer as a bitmap first. This
mirrors option 4 in `docs/analysis/battle-map-render-map-analysis.md` §8. Even a single baked
static terrain image makes the per-frame replay independent of hex count; baking labels and
highlights makes the weapon-attack frame a handful of image draws instead of text shaping and
hundreds of geometries.

If bitmaps are too memory-heavy for mobile/WASM, split the renderer into separate layer
controls and invalidate only the changed layer; this at least prevents label/terrain changes
from invalidating highlights and allows Avalonia dirty-rect culling to skip unaffected layers.

### 6. Add viewport culling

`Render` currently visits every scene entry on every pass regardless of pan/zoom. Expose the
visible map rectangle (inverse of `HexMap`'s `_mapTransform` applied to the viewport) and
skip ground/overlay/highlight/label/boundary entries outside it. This is most valuable when
zoomed in on mobile and helps WASM even at default zoom if the viewport shows only part of a
large board.

### 7. Make directional dots cheaper to animate

Replace the dashed full-line `Path` animated via `StrokeDashOffset` with a few small dot
visuals whose translation/opacity is animated, or draw them on a Presto compositor/render
thread surface. Small dot bounds reduce per-frame rasterization from the whole line to a few
small rectangles. Keep the same visual timing and reduced-motion behavior. This addresses the
remaining ~3.7 ms/frame cost measured for 24 animated weapon indicators in #2085, independent
of the highlight/label work.

### 8. Reduce background per-unit polling work

`UnitControl` polls every 32 ms per unit and constructs a `UnitState` whose equality check
enumerates `viewModel.AvailableActions` twice (`AvailableActions` is a deferred LINQ iterator
that calls `GetAvailableActions()` again). On WASM this runs on the single UI thread for every
unit during weapon attack. Cache/stream state changes or at least avoid enumerating the action
query twice per poll. This is lower priority than the board render path but cheap to audit
while measuring WASM idle frame time.

### 9. Evaluate WASM runtime levers

- Release publishes of the Browser head enable hybrid Mono WASM AOT by default
  (`RunAOTCompilation=true`; opt out with `-p:RunAOTCompilation=false`). The prior
  interpreter baseline links `libmono-ee-interp.a` with WebGL2/SIMD native Skia and
  HarfBuzz libraries; interpreted C# loops, LINQ and string interpolation amplify every
  CPU hotspot above and GC pauses. AOT increases download size, but is worth benchmarking
  on the same trace. Results of the AOT experiment, payload tradeoffs and follow-ups are
  recorded in [wasm-aot-evaluation.md](wasm-aot-evaluation.md).
- `WasmEnableThreads` could move compositor/render work to a worker and reduce main-thread
  stalls, but requires COOP/COEP headers on the host and is not a substitute for the render
  work above. Treat it as a later option after measuring.
- Check whether the published app's HTTP caching/asset loading contributes to first-frame
  stutter; not a per-frame fix.

## Recommended next step: actual WASM measurement

Before committing to the largest refactor, build the measurement fixture described in #2080
and run it in Chromium against a Release publish of the Browser head:

1. Mount the real `BattleMapView`/`HexMap` fixture (24×24 real board, attacker and two enemies,
   416 range highlights) behind a temporary query-arg boot path; keep the normal app default
   unchanged.
2. Provide switches for `ShowLabels`, `ShowHighlightLabels`, reduced motion, and 0/8/24
   declarations. Put the fixture in a disposable checkout/patch and record the exact recipe.
3. Publish with the repository SDK and serve `wwwroot`; freeze Chrome version, viewport, DPR,
   GPU flags and refresh rate.
4. Capture separate traces for:
   - idle/averaged frame intervals with no highlights and no animations;
   - attacker selected (highlights visible) with labels off/on and highlight labels off/on;
   - target selection click-to-paint latency;
   - 8/24 animated weapon indicators;
   - one declaration added/resolved to measure rebuild.
5. Add temporary counters around `HexRenderControl.Render` per layer (terrain, highlight,
   labels, boundaries) plus highlight label creation count, mapped to timing so the report can
   distinguish board render replay from `WeaponRangeAnalyzer` CPU. Validate with the existing
   `WeaponSelectionPanelTests`, indicator tests and AppTests, and keep timing observations out
   of xUnit thresholds.

If the WASM trace reproduces the headless ranking (highlight labels > coordinate labels >
geometry draws), implement items 1–3 first as a small low-risk change, then re-run the same
trace before considering bitmap layer baking (item 5).
