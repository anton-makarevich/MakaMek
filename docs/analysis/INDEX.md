# Analysis Documentation Index

Technical analyses, integration studies, design evaluations, and race condition investigations for the MakaMek codebase.

## Bot Analyses

| Document | Summary |
|----------|---------|
| [bot-torso-rotation-evaluation.md](bot-torso-rotation-evaluation.md) | Evaluation of torso rotation decision logic for the AI bot combat system |
| [bot-turnstate-cache.md](bot-turnstate-cache.md) | Analysis of turn-state caching strategy to reduce redundant computation in the bot |
| [movement-decision-guidelines.md](movement-decision-guidelines.md) | Guidelines and heuristics for bot movement decision-making |

## Rules Provider Analyses

| Document | Summary |
|----------|---------|
| [Rules-Provider-Analysis.md](Rules-Provider-Analysis.md) | Software architecture analysis of rules provider design options and trade-offs |
| [Rules-Provider-Analysis-Updated.md](Rules-Provider-Analysis-Updated.md) | Updated rules provider analysis incorporating revised requirements and findings |
| [Rule-Related-PRs.md](Rule-Related-PRs.md) | Consolidated report on the four open rules-provider PRs (#1443, #1450, #1445, #1451) — overlaps, conflicts, and disposition |

## Asset Pipeline Analyses

| Document | Summary |
|----------|---------|
| [mw5-model-extraction.md](mw5-model-extraction.md) | Extracting 3D mech models from MechWarrior 5 (FModel / umodel / Mod Editor), the 2D sprite re-render pipeline, spritesheet animation plan, and the licensing constraints |
| [mw5-variant-coverage.md](mw5-variant-coverage.md) | Which of the 199 shipped unit variants exist as MW5 variant assets (137 available, 15 chassis-only, 47 absent) and the derived MW5-folder → chassis-code map |
| [animated-mech-integration.md](animated-mech-integration.md) | mmux v2 sprite atlas, AS7-D Walk/Run calibration (`distancePerCycle`), and the distance-driven movement playback with a user-configured 1–5 s duration |
| [avalonia-3d-renderer-evaluation.md](avalonia-3d-renderer-evaluation.md) | Avalonia-hosted 3D vs MonoGame vs Blender automation for the sprite renderer: API survey with package evidence, comparison, and why Blender automation won (superseded verdict, kept for interactive-3D planning) |
| [unit-preview-render-spike.md](unit-preview-render-spike.md) | Requirements analysis and render spike for the non-board `unit-preview.png` (#1831): 128×128 luminance-only front previews, measured mesh volumes (Atlas vs Locust), the accepted shared tonnage-volume scale with the Atlas as fixed reference, and the renderer/packaging/UI changes they imply |
| [prone-rear-view-render-spike.md](prone-rear-view-render-spike.md) | Requirements analysis and render spike for the prone rear view (#1832): accepted R (pitch 45°/yaw 180°) as the single prone view — more compact, reads more like a fallen mech; A (65°/180°) tested and not selected; rejected yaw-135° candidates because the azimuth turn makes hex facing ambiguous. Final #1845 shape: a standalone `unit-prone.png` still rendered from `--view prone`, pre-rotated into board orientation |

## Reachability Analyses

| Document | Summary |
|----------|---------|
| [reachability-api.md](reachability-api.md) | Analysis of the three-layer reachability API with implementation status of each identified issue |

## UI/UX Analyses

| Document | Summary |
|----------|---------|
| [inputs-patterns.md](inputs-patterns.md) | Analysis of user input patterns in the UI state machine — overlays, action menus, and identified inconsistencies |
| [canvas-optimisations-analysis.md](canvas-optimisations-analysis.md) | Analysis of Avalonia Canvas viewport culling, virtualization, and rendering optimization strategies |
| [battle-map-render-map-analysis.md](battle-map-render-map-analysis.md) | When `BattleMapView.RenderMap` runs, why it clears the whole canvas, what a rebuild costs, why the clear is not an animation blocker, and the layered `HexMap` host plus cleanup refactor options (#1873, #1849) |
| [map-preview-renderer-benchmark.md](map-preview-renderer-benchmark.md) | Circle-vs-hex map preview benchmark command, workload, output dimensions and results (#2032) |
| [directional-indicator-benchmark.md](directional-indicator-benchmark.md) | Directional movement and weapon indicator frame benchmark, before/after results and structural findings (#2085) |
| [wasm-highlight-labels-performance.md](wasm-highlight-labels-performance.md) | Weapon-attack WASM performance investigation: highlight/label render cost, allocation hotspots and ranked optimization opportunities (#2080/#2085) |
| [wasm-aot-evaluation.md](wasm-aot-evaluation.md) | .NET 11 Mono WASM AOT experiment: payload size and host-encoding tradeoffs, local runtime observation, and .NET 11 compile-time options (#2088) |
| [presto-animation-capabilities.md](presto-animation-capabilities.md) | Evaluation of the MonacoLabs.Presto animation framework, a capability inventory mapped to MakaMek UI use cases, and the animated unit selection ring pilot design |
| [unit-control-state-benchmark.md](unit-control-state-benchmark.md) | UnitControl idle polling benchmark before/after replacing the 32 ms timer with presentation-layer state snapshots (#2167) |
