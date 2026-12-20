using Sanet.MakaMek.Map.Factories;
using System.Reactive.Concurrency;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Media.Imaging;
using BenchmarkDotNet.Attributes;
using Microsoft.Extensions.DependencyInjection;
using Sanet.MakaMek.Assets.Services;
using Sanet.MakaMek.Avalonia;
using Sanet.MakaMek.Avalonia.Controls;
using Sanet.MakaMek.Map.Data;
using Sanet.MakaMek.Map.Models;
using Sanet.MakaMek.Presentation;
using Sanet.MakaMek.Map.Models.Terrains;
using Sanet.MakaMek.Map.Services;

namespace MakaMek.Avalonia.Benchmarks;

/// <summary>
/// Measures one full <see cref="HexRenderControl.Render"/> pass on the real headless Skia surface
/// with a viewport that clips most board drawing, so the result exposes the control's per-layer
/// iteration and cache-lookup overhead. The sparse board isolates empty layers; the layered board
/// covers all terrain layers. <c>mise run benchmarks -- --render</c> runs this benchmark.
/// </summary>
[MemoryDiagnoser]
[InProcess]
[WarmupCount(3)]
[IterationCount(10)]
public class HexRenderControlRenderBenchmarks
{
    private const int BoardSize = 24;
    private const int ViewportSize = 100;

    [Params(false, true)]
    public bool ShowLabels { get; set; }

    private HeadlessUnitTestSession _session = null!;
    private Window _window = null!;
    private HexRenderControl _sparseRenderer = null!;
    private HexRenderControl _layeredRenderer = null!;
    private HexRenderControl _emptyRenderer = null!;
    private RenderTargetBitmap _sparseBitmap = null!;
    private RenderTargetBitmap _layeredBitmap = null!;

    [GlobalSetup]
    public void Setup()
    {
        _session = HeadlessUnitTestSession.StartNew(
            typeof(BenchmarkAvaloniaApp), AvaloniaTestIsolationLevel.PerAssembly);

        _session.Dispatch(async () =>
        {
            var services = ((App)Application.Current!).ServiceProvider!;
            var terrainAssetService = services.GetRequiredService<ITerrainAssetService>();
            var bitmaskService = new TerrainBitmaskService();

            _window = new Window { Width = 100, Height = 100 };
            _window.Show();

            var configuration = new HexRenderConfiguration(ShowLabels, true, false);
            _sparseRenderer = new HexRenderControl(terrainAssetService, null, Scheduler.Immediate, null);
            _sparseRenderer.SetHexData(CreateData(bitmaskService, CreateSparseMap()),
                configuration);
            await _sparseRenderer.PrefetchAllBitmapsAsync();

            _layeredRenderer = new HexRenderControl(terrainAssetService, null, Scheduler.Immediate, null);
            _layeredRenderer.SetHexData(CreateData(bitmaskService, CreateLayeredMap()),
                configuration);
            await _layeredRenderer.PrefetchAllBitmapsAsync();

            _emptyRenderer = new HexRenderControl(terrainAssetService, null, Scheduler.Immediate, null);
            _emptyRenderer.SetHexData([], configuration);
            await _emptyRenderer.PrefetchAllBitmapsAsync();

            _sparseBitmap = new RenderTargetBitmap(new PixelSize(ViewportSize, ViewportSize));
            _layeredBitmap = new RenderTargetBitmap(new PixelSize(ViewportSize, ViewportSize));
            return true;
        }, CancellationToken.None).GetAwaiter().GetResult();
    }

    [GlobalCleanup]
    public void Cleanup()
    {
        _session.Dispatch(() =>
        {
            _window.Close();
            _sparseBitmap.Dispose();
            _layeredBitmap.Dispose();
            return true;
        }, CancellationToken.None).GetAwaiter().GetResult();
        _session.Dispose();
    }

    [Benchmark]
    public void Render_EmptyBoard() => RenderInto(_emptyRenderer, _sparseBitmap);

    [Benchmark]
    public void Render_SparseBoard() => RenderInto(_sparseRenderer, _sparseBitmap);

    [Benchmark]
    public void Render_LayeredBoard() => RenderInto(_layeredRenderer, _layeredBitmap);

    private void RenderInto(HexRenderControl renderer, RenderTargetBitmap bitmap) =>
        _session.Dispatch(() =>
        {
            using var context = bitmap.CreateDrawingContext(false);
            renderer.Render(context);
            return true;
        }, CancellationToken.None).GetAwaiter().GetResult();

    private static BattleMap CreateSparseMap()
    {
        var map = (BattleMap)new BattleMapFactory().CreateEmpty(BoardSize, BoardSize);
        for (var q = 1; q <= BoardSize; q++)
        {
            for (var r = 1; r <= BoardSize; r++)
            {
                map.AddHex(new Hex(new HexCoordinates(q, r)));
            }
        }

        return map;
    }

    private static BattleMap CreateLayeredMap()
    {
        var map = (BattleMap)new BattleMapFactory().CreateEmpty(BoardSize, BoardSize);
        for (var q = 1; q <= BoardSize; q++)
        {
            for (var r = 1; r <= BoardSize; r++)
            {
                var hex = new Hex(new HexCoordinates(q, r), (q + r) % 3);
                if ((q + r) % 7 == 0) hex.AddTerrain(new LightWoodsTerrain());
                if ((q * r) % 11 == 0) hex.AddTerrain(new RoughTerrain());
                if (q == 4) hex.AddTerrain(new RoadTerrain());
                if (r == 6) hex.AddTerrain(new WaterTerrain(1));
                map.AddHex(hex);
            }
        }

        return map;
    }

    private static List<HexRenderData> CreateData(TerrainBitmaskService bitmaskService, BattleMap map) =>
        map.GetHexes()
            .Select(hex => bitmaskService.CreateHexRenderData(map, hex.Coordinates))
            .ToList();
}
