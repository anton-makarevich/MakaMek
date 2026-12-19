# Map preview renderer benchmark: circles vs hexes (#2032)

`tests/MakaMek.Avalonia.Benchmarks/MapPreviewRendererBenchmarks.cs` compares the production
hex-cell preview renderer with a frozen copy of the pre-#2032 circle renderer
(`FrozenCircleMapPreviewRenderer.cs`) through the same headless Skia application harness.

## Command

```bash
mise run benchmarks -- --preview
```

(`dotnet run -c Release --project tests/MakaMek.Avalonia.Benchmarks -- --preview`.)

## Workload

Both benchmark cases render the same deterministic `BattleMap` per board size through
`IMapPreviewRenderer.GeneratePreview` at 300 px preview width. Each operation includes Skia
drawing, PNG encoding and `Bitmap` creation, and disposes its result.

- Board size: 16×16 and 32×32.
- Terrain mix: mixed levels `(q + r) % 3`, light woods `(q + r) % 7 == 0`, heavy woods
  `(q * r) % 13 == 0`, rough `(q * r) % 11 == 0`, water `(q + 2r) % 9 == 0`, road on row 4 and
  `(q + r) % 17 == 0`, rubble `(q + r) % 5 == 0`.
- Services: same `TerrainBitmaskService`, default biome palette; headless Avalonia app booted
  once per assembly via `HeadlessUnitTestSession.GetOrStartForAssembly`.
- BenchmarkDotNet: `[InProcess]`, 3 warmups, 10 iterations, `[MemoryDiagnoser]`.

## Output dimensions

The corrected full-grid bounds change preview height; width remains the requested 300 px.

| Board | Circle baseline | Hex production |
|---|---|---|
| 16×16 | 300×357 | 300×350 |
| 32×32 | 300×351 | 300×349 |

## Results

Host: AMD Ryzen 7 7800X3D, Windows 11, .NET SDK 11.0.101, .NET 11.0.1, X64 RyuJIT.

| Method | BoardSize | Mean | Ratio | Allocated | Alloc Ratio |
|---|---:|---:|---:|---:|---:|
| `Render_CircleBaseline` | 16 | 15.03 ms | 1.00 | 2.12 MB | 1.00 |
| `Render_HexProduction` | 16 | 13.18 ms | 0.88 | 2.12 MB | 1.00 |
| `Render_CircleBaseline` | 32 | 20.68 ms | 1.00 | 2.23 MB | 1.00 |
| `Render_HexProduction` | 32 | 17.91 ms | 0.87 | 2.23 MB | 1.00 |

The hex renderer is slightly faster at the same allocation total: it reuses two `SKPath`
resources per preview and draws each cell as a transformed polygon, while the circle baseline
issues one `DrawCircle` fill plus PVS/rubble work. The cost is dominated by Skia rasterization
and PNG encoding, not path construction.
