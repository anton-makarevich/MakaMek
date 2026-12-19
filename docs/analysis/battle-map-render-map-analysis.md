# Battle map rebuild: when `RenderMap` runs, why it clears the canvas, and what to refactor

**Date:** 2026-12-02
**Issues:** #1873 (research: must render clear the whole board?), #1849 (weapon attack animation foundation), #1848 (ambient damage smoke/fire)

> **Implementation note (#1875):** the cleanup described in §6 A/B/D is implemented.
> `HexTerrainScene` now owns the hex data, subscriptions and per-coordinate diff; `HexMap`
> reuses one `HexRenderControl` and one `DecodedBitmapCache` for the life of the map;
> `BattleMapView.RenderMap` reconciles unit controls by id instead of clearing the canvas.
> `RenderMap` is still called once per view today, but it is now safe and cheap to re-enter.
> **#1849** adds the layer host described in §5 (`HexMap.AmbientBelowLayer`, `UnitsLayer`,
> `AmbientAboveLayer`, `ParticleLayer`, `UiLayer`); the level-based ordering in §8 remains
> open (#1876).

Sources: `BattleMapView.axaml.cs`, `BattleMapView.axaml`, `HexMap.cs`, `HexRenderControl.cs`, `DecodedBitmapCache.cs`, `UnitControl.cs`, `BattleMapViewModel.cs`, `JoinSetupController.cs`, `HostingMapBroadcaster.cs`, and the `Sanet.MVVM.*` packages the app ships with.

---

## 1. Verdict

- **`MapCanvas.Children.Clear()` is not a blocker for animations.** It is not on any per-frame, per-phase, or per-command path. It runs once per `BattleMapView` instance, when the framework assigns the view model at the start of a game.
- **A view instance is never shown again once it is left.** Gameplay navigation only moves forward to `EndGameView` and then `NavigateToRootAsync()`; the battle map view is never restored from the back stack. Animations restarting because a *new* view was built on rejoin/reconnect is therefore acceptable behaviour today.
- The clear is still a **design wart worth cleaning up**: it forces a full board, texture-cache and unit-control rebuild, and it blocks cheap incremental board updates. Cleanup should happen as its own refactor, not as part of an animation feature.
- The real animation need is not "survive a board rebuild", it is **stable layers**: ambient effects need a map-anchored plane under the units (jump jets, terrain effects) and another one above them (damage smoke, weapon attacks). A one-time `RenderMap` does not prevent that; the flat `Canvas` child list does.

---

## 2. When `RenderMap` actually runs

Call chain:

```
BattleMapView.ViewModel = vm        (BaseView<T>.ViewModel setter, Sanet.MVVM.Views.Avalonia)
  └─ OnViewModelSet()               BattleMapView.axaml.cs:185
       └─ RenderMap(game)           BattleMapView.axaml.cs:197
```

`RenderMap` has exactly one call site. It is **not** invoked on:

- phase changes or any other game command (`ChangePhaseCommand`, `BridgeCollapsedCommand`, …),
- unit death or deployment (destroyed units are simply excluded from `ViewModel.Units`, which is `AliveUnits` only — `BattleMapViewModel.cs:1865`, `Player.cs:20`),
- hex configuration changes (handled in place by `HexMap.UpdateHexConfiguration`, `HexMap.cs:127-133`),
- terrain changes (handled per hex by the `TerrainsChanged` subscription in `HexRenderControl.SubscribeToHex`, `:302-321`).

Producers of the navigation that creates the view:

| Path | Where | Frequency |
|---|---|---|
| Host starts a game | `HostingMapBroadcaster.StartGameAsync` (`:100-108`) | once per hosted game |
| Player joins a game | `JoinSetupController.NavigateToBattleMapAsync` (`:194-211`), triggered by the first non-Start `ChangePhaseCommand` (`JoinCommandExtensions.cs:64-69`) | once; the command handler is unsubscribed afterwards |
| Rejoin / reconnect | `JoinRoom` re-subscribes; the next phase command calls `GetViewModel<BattleMapViewModel>()` (same view model) and navigates again | **new view instance ⇒ full rebuild** |

Framework behaviour that matters (`Sanet.MVVM.Navigation.Avalonia.BaseNavigationService`):

- `GetViewModel<T>()` returns the cached view model, but `NavigateToViewModelAsync` always calls `CreateView()`, which does `Activator.CreateInstance(viewType)`. A new `BattleMapView` is built and `OnViewModelSet` runs again.
- `NavigateBackAsync` restores the old view instance with its canvas intact, but gameplay never uses it: `BattleMapViewModel` and `EndGameViewModel` call `NavigateToRootAsync()`.
- `BaseView.OnDetachedFromVisualTree` calls `VM.DetachHandlers()`; `BattleMapViewModel.DetachHandlers` calls `ResetPresentation()`, which publishes `UnitPlaybackInterruption.ResetAll` and cancels playback independently of `RenderMap`.

Historical note: commit `11794c01e` ("rerender map instead of destroying") shows `RenderMap` used to be called from the `HexConfiguration` property change. That path now updates the renderer in place, which is why the rebuild is not a gameplay-frequency operation any more.

---

## 3. What is on the canvas, and why `Children.Clear()` is required today

`HexMap : Canvas` holds everything in one flat child list:

1. `HexRenderControl` — inserted at index 0 by `HexMap.SetHexData` (`HexMap.cs:178`).
2. One `UnitControl` per unit (`BattleMapView.axaml.cs:113-116`).
3. `DirectionSelector` and `SurfaceSelector`, declared as XAML children of `HexMap` (`BattleMapView.axaml:42-54`). This is why `RenderMap` captures the selector before the clear (`:55`) and re-adds both afterwards (`:120-121`).
4. `PathSegmentControl`s for the movement path.
5. `WeaponAttackIndicatorControl`s.
6. `PhysicalAttackIndicatorControl`s.
7. Siblings added by `UnitControl` itself: `_actionButtons`, `_healthBars`, `_heatBar`, `_eventsPanel` are appended to `Parent as Canvas` (`UnitControl.cs:462-495`). Any layer split must keep a unit's parent a `Canvas`.

`Clear()` is required because of the ownership model:

- `HexMap.SetHexData` **always creates a new** `HexRenderControl` and never removes the previous one. Its XML doc says *"Must be called after Children.Clear() to ensure the renderer is at the bottom layer"* (`HexMap.cs:151-180`). Without the clear, every render would stack a second full-board renderer with its own subscriptions.
- Unit controls are recreated wholesale from `ViewModel.Units`, so the previous set has to be dropped.
- Path/attack/physical-attack overlays are re-added at the end (`:127-130`), which only makes sense after a clear.

---

## 4. What one rebuild costs

| What happens | Where | Effect |
|---|---|---|
| New `HexRenderControl` per render | `HexMap.cs:173` | new pens/geometry and a **new `DecodedBitmapCache`** |
| Old renderer detached | `HexRenderControl.cs:338-347` | disposes all hex subscriptions, `_bitmapCache.Clear()` (every decoded terrain bitmap disposed), cancels pending render TCS used by `ToPng` |
| `ViewModel.UnitSpriteService.ClearCache()` | `BattleMapView.axaml.cs:106`, `UnitSpriteService.cs:106-125` | **every unit sprite atlas re-decoded** on the next update |
| All `UnitControl`s recreated | `BattleMapView.axaml.cs:99-117` | new 32 ms poll observable per unit, new Presto `ControlScope`, new async image loads, playback queue reset (`UnitControl.cs:310-377`) |
| `CreateHexRenderData` per hex | `TerrainBitmaskService.cs:102-121` | recomputes edges and water/road canonical bitmasks (neighbour walks) for the whole board |
| `MapCanvas.Width/Height` assigned | `BattleMapView.axaml.cs:123-125` | extra measure/arrange pass |
| Overlays restored | `:127-130` | path segments, weapon badges and physical-attack badges rebuilt; physical badges restart their entrance/pulse (`:268-272`) |

Secondary findings:

- `HexRenderControl` has **no `OnAttachedToVisualTree`** counterpart to its detach handler (`:338`). A view restored from the back stack would keep its pixels but stop reacting to `HighlightsChanged`/`TerrainsChanged`. Not reachable today (gameplay uses `NavigateToRootAsync`), but it would become reachable if the view were ever reused.
- The unused seams for an incremental design already exist and have **no callers**: `HexRenderControl.UpdateHexEntries` (`:129`), `HexMap.UpdateHexEntries` (`:186`), `DecodedBitmapCache.InvalidateKey` (`:125`), `HexRenderControl.PrefetchAllBitmapsAsync` (`:189`).

---

## 5. Target layout for ambient animation

The animation work needs stable parents, not rebuild survivability. A layered host inside `HexMap` gives that:

> The flat layer list below is the minimum needed to stop board refreshes from touching effects. It is **not sufficient** for the real geometry: a unit under a bridge vs on the bridge, smoke under a jumping unit but above standing units, and a submerged unit all require ordering by game level first and sublayer second. That model is tracked in #1876; §8 explains why the current single-pass `HexRenderControl` has to be split before it can be implemented.

```
HexMap (Canvas, owns the pan/zoom RenderTransform)
├─ HexRenderControl            background: terrain tiles
├─ ambient-below Canvas        jump jets, dust, terrain effects (under units)
├─ units Canvas                UnitControl per unit + its sibling panels
├─ ambient-above Canvas        damage smoke/fire, weapon beams, explosions
└─ UI Canvas                   DirectionSelector, SurfaceSelector, path/attack indicators
```

Rules that follow from the current code:

- All layers must live **inside** `HexMap`, so the single `RenderTransform` matrix (`HexMap.cs:137-139`) pans and zooms them together. A sibling overlay outside `HexMap` would need its transform mirrored.
- The `units` and both ambient layers must be `Canvas` panels because `UnitControl` appends its action buttons, health bars, heat bar and event labels to `Parent as Canvas` (`UnitControl.cs:462-495`).
- Layer order replaces the current "append and hope" z-order: `HexRenderControl` at index 0, units above ambient-below, ambient-above above units, UI selectors/indicators on top. Effects should be added to their layer by hex/level anchor, never to `MapCanvas.Children`.
- A board refresh should then only touch the `HexRenderControl` layer; no ambient child is cleared and no unit control is recreated.

---

## 6. Cleanup refactoring options (cheapest first)

**A. Stop clearing: reconcile children in place**

- Remove only what the rebuild owns (`Remove(...)` per child) instead of `Clear()`; leave the XAML overlays untouched.
- Replace `List<UnitControl> _unitControls` with `Dictionary<Guid, UnitControl>`: add controls for new units, remove and dispose controls for units that disappeared, and leave the rest alone. Their 32 ms poll already tracks position, facing, health, selection and damage.
- Low risk, confined to `BattleMapView`; needs the unit id exposed from `UnitControl` (or key from `ViewModel.Units`).

**B. Reuse the hex renderer and diff hex data**

- Make `HexMap.SetHexData` reuse `_hexRenderControl` and keep it at index 0; create a new renderer only when the map identity changes.
- Add a diffing `ReplaceHexData` to `HexRenderControl` (today `SetHexData` disposes and recreates every subscription and label cache; `UpdateHexEntries` is the per-coordinate version) plus `RemoveHexEntries` for vanished coordinates.
- Use the existing `UpdateHexEntries` path for bridge collapse/terrain changes instead of a full rebuild (the per-hex `TerrainsChanged` subscription already covers the common case).

**C. Split the layers** — the layout in §5. This is the structural fix that makes an incremental board refresh irrelevant to ambient effects. The final ordering model (level first, then sublayer) is #1876; this refactor only needs to provide the containers.

**D. Keep asset caches across rebuilds**

- Hoist `DecodedBitmapCache` above `HexRenderControl` (owned by `HexMap`, the view, or DI) so detaching a renderer no longer disposes decoded terrain bitmaps.
- Drop `ViewModel.UnitSpriteService.ClearCache()` from `RenderMap`; it is only needed when sprite providers change (`UnitSpriteService.cs:106-109`). Call it from the provider-change path instead.
- Use `InvalidateKey` for changed hexes and `PrefetchAllBitmapsAsync` on map load rather than relying on render-time `GetOrSchedule`.

**E. Small follow-ups**

- Add `OnAttachedToVisualTree` re-subscription to `HexRenderControl` (or make subscriptions idempotent) if the view is ever reused.
- Only assign `MapCanvas.Width/Height` when the extent changes.
- If a rebuild ever has to happen mid-phase, coordinate with `BattleMapViewModel.IsPhaseAnimationActive` / `NotifyPhaseAnimationStarted` (`:407`, `:806`); with C in place it should not need to.

---

## 7. Validation before implementing

1. Log or count `RenderMap` calls and reproduce: hosted start, joined start, rejoin, end game → start again. Confirms "once per view, again on re-navigation".
2. Measure one rebuild: `CreateHexRenderData` time, time to first frame (bitmap re-decode), number of `Bitmap` allocations. Baseline for B/D.
3. Decide with the animation roadmap which effects need which layer (§5). If only overlay-anchored effects are planned, C is the target; if the goal is just a cheaper rejoin, A + B is enough.

---

## 8. `HexRenderControl` renders terrain layer by layer — the hard part of level ordering

`HexRenderControl` overrides `Control.Render(DrawingContext)` and draws the terrain layer by layer across all hexes. The canonical order is declared by `HexTerrainLayer`: `Ground` (base biome), `WaterSurface` (rotated water), `ElevationEdges` (cliff top/bottom, over water), `Overlays` (terrain overlays), `RoadSurface` (road/bridge combined asset), `BridgeDeck` (reserved), `OutlineAndHighlights` (per-hex outline and highlight fills/strokes), `Labels` (coordinate, terrain info and highlight labels), then `BoundaryOutlines` as the last pass. `Render()` dispatches each layer in `HexTerrainLayer` declaration order. Within each layer hexes are visited in (V, H) order. `HexTerrainScene` maintains draw-ordered indexes for all entries plus the water, edge, overlay and road layers, updated incrementally as entries change, so a layer pass only visits hexes that have content in that layer instead of rescanning the whole board. Image, label and boundary passes draw at absolute coordinates instead of pushing a per-hex transform; only outline/highlight geometry and rotated water/road tiles push a transform.

Consequences for level-based ordering:

- **One control has exactly one z position in its parent `Canvas`.** Nothing from another source (a unit, an effect) can be drawn between "water" and "road", or between a bridge deck and the ground of the hex under it. Adding overlay controls can only place them above or below the *whole* terrain pass.
- **Bridge and road are the same asset and bitmask.** `TerrainBitmaskService.CreateHexRenderData` computes one `ComputeRoadConnectivityMask` that ORs road and bridge connectivity (`TerrainBitmaskService.cs:124-131`), and the renderer draws one `Road` texture per hex (`HexRenderControl.cs:415-425`). A bridge deck over a ground road cannot be separated without splitting the mask or the asset.
- **Water is a whole-hex bitmap drawn with the terrain**, so a submerged unit is always drawn above it today.
- **Woods/overlays are in the same pass**, so a unit is always drawn above the canopy; a canopy that should occlude a tall unit needs its own visual.
- Invalidation is whole-control: any hex change invalidates the entire board pass; there is no per-layer or per-level dirty region.

### Options

**1. Scene + render passes (general baseline).**
Extract data, caches and subscriptions into a `HexTerrainScene`; make `HexRenderControl` a pass that draws a *subset* of the scene (`HexLayerMask` / `HexPass`) using the canonical `HexTerrainLayer` names: `Ground`, `WaterSurface`, `ElevationEdges`, `Overlays`, `RoadSurface`, `BridgeDeck`, `OutlineAndHighlights`, `Labels`, `BoundaryOutlines`. The board host creates one pass per non-empty (level, layer) and orders passes, units and effects with the same key.
Pros: keeps the current drawing code and asset pipeline; no per-hex controls; grows to arbitrary features.
Cons: N passes over the board (needs per-level filtering/indexing to stay cheap); labels/highlights need an owner and an explicit level; invalidation fans out to passes.

**2. Overhead-feature visuals only (smallest useful change).**
Keep one monolithic ground pass for base/edges/ground overlays/ground road/outlines, and extract only the layers that can occlude a dynamic object into per-hex visuals: bridge deck, water surface, tree canopy, future building roofs. These are sparse (a handful of hexes), so per-hex controls are cheap. Levels come from `GetStandingLevel(HexSurface)` / `GetReferenceLevel()`.
Pros: minimal rewrite; fixes the exact cases; retains single-pass performance for the bulk.
Cons: does not generalise to arbitrary terrain features; still needs a road-vs-bridge asset split for mixed hexes.

**3. Retained per-hex tiles.**
One control per hex per layer, sorted by the same key.
Pros: uniform with units/effects; incremental per-hex invalidation; no custom render loop.
Cons: hundreds to thousands of controls; `Canvas` lays out every child (see `canvas-optimisations-analysis.md`); heavier on mobile/browser; more work to virtualise.

**4. Baked level composites.**
Render each (level, layer) into a `RenderTargetBitmap` / drawing surface and stack the images, re-baking on terrain change.
Pros: very fast pan/zoom; one image per level.
Cons: invalidation and memory complexity (full-board bitmaps per level), text scaling, and effects still need live controls.

**Recommendation:** start with **2**, structured so it can grow into **1** when more terrain layers need to interleave. "One pass per layer" is not a goal in itself — only layers that can occlude a dynamic object need to leave the ground pass.

### Asset/model gaps this exposes

- **Bridge vs road split** — separate connectivity masks/textures, or an explicit `HexSurface` in the render data.
- **Water surface** must be a separate visual at `Hex.Level`, and its art must work over a unit (translucent) or the submerged case is impossible.
- **Canopy height** is not modelled (trees count for LOS, but `GetReferenceLevel` ignores them); define it with the level model.
- **`HexRenderData` has no layer/level information** — only the hex, edges, water and road bitmasks (`HexRenderData.cs:5-9`).

---

## 9. Decision

- **#1873:** the canvas clear is not a blocker for animations and needs no urgent change. Keep the analysis for the cleanup refactor.
- **#1849 / #1848:** animation work should target the layered `HexMap` host (§5): ambient-below for jump jets and terrain effects, ambient-above for damage smoke and weapon attacks, units and UI layers untouched by board refreshes. Do not build effects on `MapCanvas.Children` or on surviving `RenderMap`.
- **Follow-ups:** #1875 — cleanup refactor (unit reconciliation, renderer reuse, hex diffing, cache ownership). #1876 — level-based Z-ordering (level → sublayer → painter's order), which supersedes the flat layer stack in §5 once designed; it is the model the bridge, jumping-unit and submerged-unit cases require. §8 contains the renderer decomposition options (scene + passes vs overhead-feature visuals) that #1876 must decide.

---

## 10. Benchmarks for the #1875 cleanup

`tests/MakaMek.Avalonia.Benchmarks` uses BenchmarkDotNet with the real headless Avalonia app
(real desktop service graph, real terrain pack, headless Skia). `mise run benchmarks` runs the
real-app board refresh; `mise run benchmarks -- --scene` runs the UI-free `HexTerrainScene`
benchmarks; `mise run benchmarks -- --render` runs the `HexRenderControl.Render` per-layer
benchmarks (`Render_EmptyBoard`, `Render_SparseBoard`, `Render_LayeredBoard`, with and without
labels).

The before/after baseline was produced by running the same legacy-compatible benchmark in a
detached worktree at `origin/main` (`221d1404`, before #1875):

- Host: AMD Ryzen 7 7800X3D, Windows 11, .NET SDK 11.0.100, .NET 11.0.0.
- Workload: 24×24 board (576 hexes) with mixed levels, woods, rough, road and water; real
  bundled terrain package; one `HexMap` refresh + headless render + drained bitmap decodes.
- BenchmarkDotNet `[InProcess]`, 3 warmups, 10 iterations, `[MemoryDiagnoser]`.

| Path | Mean | Allocated |
|---|---:|---:|
| `origin/main` — `Legacy_ClearAndRebuild` (old clear + new renderer + new cache) | 4.87 ms | 3.79 MB |
| #1875 — `Legacy_ClearAndRebuild` (same source, renderer/cache reused) | 4.76 ms | 3.45 MB |
| #1875 — `Refresh_Current` (normal refresh, no canvas clear) | 4.26 ms | 2.11 MB |

Interpretation:

- The real-app benchmark includes the full headless render pass, so the time difference is
  smaller than the data-layer difference; the allocation difference is the clearer signal.
- These numbers cover the renderer and decoded-bitmap-cache churn. Unit-control reconciliation
  and the removed sprite-cache clear are covered by the AppTests invariants instead.
- For the UI-free seam (32×32 in the scene benchmark), a full scene rebuild was ~1.04 ms / 3.5 MB
  versus ~0.315 ms / 731 KB for a refresh from the live map and ~2.6 KB for one terrain change.

### Render layer benchmark (24×24 board, 100×100 viewport, labels on/off)

Run with the same benchmark sources on `main` (single-pass renderer) and this branch (per-layer
indexes + absolute-coordinate drawing), on the same host:

| Method | ShowLabels | `main` | This branch | Allocated (`main`) | Allocated (branch) |
|---|---:|---:|---:|---:|---:|
| `Render_SparseBoard` | false | 519 µs | 391 µs | 455 KB | 266 KB |
| `Render_LayeredBoard` | false | 1,298 µs | 1,214 µs | 1,104 KB | 1,097 KB |
| `Render_SparseBoard` | true | 3.41 ms | 3.29 ms | 1.83 MB | 1.64 MB |
| `Render_LayeredBoard` | true | 6.53 ms | 6.38 ms | 3.44 MB | 3.42 MB |

The sparse no-label case isolates the per-layer loop and lookup overhead: it is clearly faster than
the single-pass `main` renderer and allocates less. Dense/labelled boards are dominated by Skia
drawing and text shaping; the branch is at parity or slightly ahead there within benchmark
variance. Relative to the first layer-by-layer split without indexes, the sparse no-label case was
754 µs → 391 µs. `EmptyBoard` is ~1.5 µs and is the harness floor.
