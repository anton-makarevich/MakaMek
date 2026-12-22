# Directional indicator refactor benchmark (#2085)

**Date:** 2026-12-21
**Issue:** #2085 (follow-up to #2080)

## Workload and command

`tests/MakaMek.Avalonia.Benchmarks/DirectionalIndicatorBenchmarks.cs` runs the real headless
desktop app with the bundled terrain pack on a 24×24 board in a 1280×800 window. Each benchmark
invocation advances a manual Presto frame source for 60 frames and forces one headless render tick
per frame, reporting the 60-frame batch mean and allocation. Parameters cover 0, 8 and 24
indicators, animated (`ReducedMotion=false`) and reduced-motion (`ReducedMotion=true`), for weapon
attack indicators and movement path segments.

```bash
dotnet run -c Release --project tests/MakaMek.Avalonia.Benchmarks -- --indicators
```

Both columns were measured from the same benchmark source with `--warmupCount 1 --iterationCount 3`
on Windows 11, AMD Ryzen 7 7800X3D, .NET SDK 11.0.101, using a detached checkout of
`cfb3bc0c3` for the pre-refactor baseline.

## Results

Batch mean for 60 frames (per-frame in parentheses; allocated per batch / per frame):

| Scenario | Count | Before (unbounded) | After (bounded) |
|---|---:|---:|---:|
| Idle / reduced motion | 0, 8, 24 | 1.8 µs batch (0.03 µs/frame), 720 B | 1.9 µs batch (0.03 µs/frame), 720 B |
| Movement, animated | 8 | 3.64 ms (60.7 µs/frame), 1.35 MB (22.5 KB/frame) | 3.58 ms (59.7 µs/frame), 1.35 MB (22.5 KB/frame) |
| Weapon, animated | 8 | 5.69 ms (94.9 µs/frame), 1.34 MB (22.3 KB/frame) | 5.70 ms (95.0 µs/frame), 1.37 MB (22.8 KB/frame) |
| Movement, animated | 24 | 11.05 ms (184.2 µs/frame), 4.75 MB (79.2 KB/frame) | 10.81 ms (180.1 µs/frame), 4.75 MB (79.2 KB/frame) |
| Weapon, animated | 24 | 223.80 ms (3.73 ms/frame), 4.29 MB (71.6 KB/frame) | 224.63 ms (3.74 ms/frame), 4.05 MB (67.5 KB/frame) |

## Structural outcomes

- The 24 weapon indicator control bounds shrink from a board-sized origin box (each control
  measured 796×561 at `(0,0)`, 13.9 M px² total) to explicit local bounds placed at each line's
  board origin minus overscan (1.12 M px² total, ~12.5× smaller). The bounds and placement are
  covered by `WeaponAttackIndicatorControlTests` and the AppTests visual test.
- Line and dots share one local `LineGeometry`; the arrowhead `StreamGeometry` is built once per
  control instead of per render.
- `BattleMapView` reconciles weapon indicators by `WeaponAttackIndicatorKey` and `Shows(...)`;
  adding or resolving one declaration keeps the remaining control instances alive. This is
  verified by `DirectionalIndicatorRenderingTests.DeclaringAndResolvingOneAttack_ReusesUnchangedIndicatorControls`.

## Finding

The per-frame headless benchmark does **not** show a frame-time improvement for long diagonal
weapon lines: 24 animated weapon indicators remain ~3.7 ms/frame versus ~0.18 ms/frame for 24
movement segments. The work that dominates a frame for long diagonal lines is the animated dots
path: invalidating its axis-aligned geometry bounds repaints a large rectangle, and local
placement does not shrink that rectangle (it is the same diagonal extent as before once
translated). The refactor succeeds at the structural goals — bounded/local layout, shared
geometry, cached arrowhead, inert controls and reconciliation without restarts — and reduces
weapon-indicator allocations slightly at 24 instances, but reducing the #2080 WASM frame cost
further requires a follow-up that changes the dots invalidation model (for example smaller
animated chunks or compositor-driven motion) rather than root control placement alone.

## Active-only movement dots investigation (#2092)

The `MovementStatic` workload uses the same geometry, counts, styling, board and viewport as
`Movement`, but constructs `PathSegmentControl` with `isAnimated: false`: the line and arrows stay
visible while the dots remain hidden and no Presto travel/pulse animations are created. Measured on
2026-12-22 from this checkout on Windows 11, AMD Ryzen 7 7800X3D, .NET SDK 11.0.101 with:

```bash
mise run benchmarks -- --indicators --filter "*DirectionalIndicatorBenchmarks*"
```

Batch mean for 60 forced headless frames (per-frame in parentheses; allocation per batch / per
frame):

| Scenario | Count | Mean | Allocated |
|---|---:|---:|---:|
| Idle / reduced motion / static movement reference | 0, 8, 24 | ~1.9 µs batch (~0.03 µs/frame) | 720 B batch (12 B/frame) |
| Movement, animated | 8 | 3.68 ms (61.3 µs/frame) | 1.35 MB (22.0 KB/frame) |
| Movement, animated | 24 | 11.32 ms (188.6 µs/frame) | 4.75 MB (77.4 KB/frame) |
| Movement, static (`MovementStatic`) | 8 | 1.90 µs (0.03 µs/frame) | 720 B (12 B/frame) |
| Movement, static (`MovementStatic`) | 24 | 1.92 µs (0.03 µs/frame) | 720 B (12 B/frame) |

These are fresh measurements for the new workload, not a re-labelling of the historical Windows
baseline from #2085. The benchmark forces one headless render tick per frame and advances the
manual frame source in both workloads, so its ~1.9 µs static number is the cost of forced
headless frame calls with no dirty indicator controls, not a claim that a real desktop frame costs
microseconds. What the static number and the tests establish separately is the absence of Presto
frame requests: in the isolated static movement scenario the `ManualFrameSource.IsRunning` check
stays false after layout settles (and after dispose the pump reaches idle), while the animated
movement case is the positive control that starts the pump. In a real host the frame pump can
therefore stop once the last movement preview is hidden or becomes inactive, instead of repainting
a path bounding box every frame for committed paths.
