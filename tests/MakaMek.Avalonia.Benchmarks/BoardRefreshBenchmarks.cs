using Sanet.MakaMek.Map.Factories;
using System.Reactive.Concurrency;
using BenchmarkDotNet.Attributes;
using Sanet.MakaMek.Avalonia.Controls.Services;
using Sanet.MakaMek.Map.Data;
using Sanet.MakaMek.Map.Models;
using Sanet.MakaMek.Map.Models.Terrains;
using Sanet.MakaMek.Map.Services;

namespace MakaMek.Avalonia.Benchmarks;

/// <summary>
/// Compares a full scene replacement (what a canvas clear plus a fresh renderer used to force)
/// with the incremental path a board refresh now takes. The scene is the UI-free seam that owns
/// the hex data, its subscriptions and the per-coordinate diff, so these numbers isolate the
/// work the refactor removed without needing a headless Skia surface.
/// </summary>
[MemoryDiagnoser]
// BenchmarkDotNet does not recognise .NET 11 as a hosted runtime yet. In-process keeps the
// benchmarks runnable on the repository's SDK without a generated host project.
[InProcess]
[WarmupCount(3)]
[IterationCount(10)]
[MarkdownExporter]
public class BoardRefreshBenchmarks
{
    private static readonly RoughTerrain Rough = new();

    private BattleMap _map = null!;
    private TerrainBitmaskService _bitmaskService = null!;
    private List<HexRenderData> _data = null!;
    private Func<HexCoordinates, HexRenderData?> _recreate = null!;
    private HexTerrainScene _scene = null!;
    private Hex _changedHex = null!;

    [Params(16, 32)]
    public int BoardSize { get; set; }

    [GlobalSetup]
    public void Setup()
    {
        _map = (BattleMap)new BattleMapFactory().CreateEmpty(BoardSize, BoardSize);
        for (var q = 1; q <= BoardSize; q++)
        {
            for (var r = 1; r <= BoardSize; r++)
            {
                _map.AddHex(new Hex(new HexCoordinates(q, r)));
            }
        }

        _bitmaskService = new TerrainBitmaskService();
        _data = BuildData();
        _recreate = coordinates =>
            _map.GetHex(coordinates) is null
                ? null
                : _bitmaskService.CreateHexRenderData(_map, coordinates);

        _scene = new HexTerrainScene(Scheduler.Immediate, () => { });
        _scene.SetHexData(_data, _recreate);
        _changedHex = _data[0].Hex;
    }

    private List<HexRenderData> BuildData() => _map.GetHexes()
        .Select(hex => _bitmaskService.CreateHexRenderData(_map, hex.Coordinates))
        .ToList();

    [GlobalCleanup]
    public void Cleanup() => _scene.Dispose();

    /// <summary>Baseline: build a scene and its per-hex subscriptions from scratch.</summary>
    [Benchmark(Baseline = true)]
    public void FullRebuild()
    {
        using var scene = new HexTerrainScene(Scheduler.Immediate, () => { });
        scene.SetHexData(BuildData(), _recreate);
    }

    /// <summary>
    /// The real refresh path: the host rebuilds the render data from the live map, and the
    /// scene keeps the entries whose hex did not change.
    /// </summary>
    [Benchmark]
    public void Refresh_FromLiveMap() => _scene.SetHexData(BuildData(), _recreate);

    /// <summary>A refresh with the same data instances: the cheapest possible no-op.</summary>
    [Benchmark]
    public void Refresh_Unchanged() => _scene.SetHexData(_data, _recreate);

    /// <summary>A terrain change on one hex: only it and its neighbours are rebuilt.</summary>
    [Benchmark]
    public void Refresh_OneTerrainChange() => _changedHex.AddTerrain(Rough);

    /// <summary>A targeted forced update of one entry.</summary>
    [Benchmark]
    public void Update_OneEntry() => _scene.UpdateHexEntries([_data[0]]);
}
