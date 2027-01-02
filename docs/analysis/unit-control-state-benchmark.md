# Unit control state polling benchmark (#2167)

**Date:** 2026-12-30
**Issue:** #2167

## Workload and command

`tests/MakaMek.Avalonia.Benchmarks/UnitControlStateBenchmarks.cs` boots the real headless
application with the bundled unit pack, creates 0, 16 or 24 deployed units in a real
`BattleMapViewModel`, and constructs one `UnitControl` per unit on a canvas. Each benchmark
invocation warms up for 150 ms, then leaves the board completely idle for one second while
measuring process-wide bytes allocated and process CPU time consumed during that window. The
custom columns capture work done on background threads, which is where the old 32 ms
`Observable.Interval` polling ran.

```bash
dotnet run -c Release --project tests/MakaMek.Avalonia.Benchmarks -- --unitstates
```

Both runs used the same benchmark source on Windows 11, AMD Ryzen 7 7800X3D, .NET SDK 11.0.101,
with a detached checkout of `e672c9d04` for the pre-refactor baseline.

## Results

| Scenario | Count | Before allocated | After allocated | Reduction | Before CPU | After CPU |
|---|---:|---:|---:|---:|---:|---:|
| Idle board baseline | 0 | 622 B | 622 B | — | 89.29 ms | 91.52 ms |
| Idle with unit controls | 16 | 956,958 B | 626 B | 99.93% | 120.54 ms | 44.64 ms |
| Idle with unit controls | 24 | 1,471,542 B | 616 B | 99.96% | 113.84 ms | 91.52 ms |

The process-wide allocation column is deterministic: with 24 idle units the old polling path
allocated about 1.47 MB inside the observation window (roughly 2,000 allocations per unit per
second across `UnitState`, `Notifications.ToArray()` and LINQ sums), while the event-driven
controls add nothing measurable above the 0-unit baseline. The incremental allocation above that
baseline drops from ~1.47 MB to ~0 B per idle second.

This window blocks the UI thread, so queued dispatcher callbacks run after both counters stop and
are not included in the figures. The results therefore measure reduced background polling
allocation, not the complete idle-control cost including dispatcher execution.

The process CPU column includes a noisy ~90 ms/s host background floor (the 0-unit baseline);
the measured deltas above that floor are +31 ms (16 units) and +25 ms (24 units) before versus
within noise after. CPU improvement is therefore directionally consistent with removing the
timer but is not claimed as a precise measurement from this in-process benchmark.
