using System.Reactive.Concurrency;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Media.Imaging;
using BenchmarkDotNet.Attributes;
using Microsoft.Extensions.DependencyInjection;
using Sanet.Localization;
using Sanet.MakaMek.Assets.Services;
using Sanet.MakaMek.Avalonia;
using Sanet.MakaMek.Avalonia.Controls;
using Sanet.MakaMek.Map.Factories;
using Sanet.MakaMek.Map.Models;
using Sanet.MakaMek.Map.Services;
using Sanet.MakaMek.Presentation;
using Sanet.MakaMek.Presentation.Models.Highlights;

namespace MakaMek.Avalonia.Benchmarks;

/// <summary>
/// Measures one full <see cref="HexRenderControl.Render"/> pass on a 24×24 board with the real
/// terrain pack and a viewport large enough for most of the board, isolating the cost added by
/// weapon-range highlights and their boundary outlines.
/// </summary>
[MemoryDiagnoser]
[InProcess]
[WarmupCount(2)]
[IterationCount(5)]
public class HighlightRenderBenchmarks
{
    private const int BoardSize = 24;
    private const int ViewportWidth = 1280;
    private const int ViewportHeight = 800;

    [Params(false, true)]
    public bool ShowLabels { get; set; }

    [Params(false, true)]
    public bool ShowHighlightLabels { get; set; }

    private HeadlessUnitTestSession _session = null!;
    private Window _window = null!;
    private RenderTargetBitmap _bitmap = null!;
    private ILocalizationService _localizationService = null!;
    private readonly List<HexHighlightStore> _stores = [];
    private HexRenderControl _noHighlights = null!;
    private HexRenderControl _hundredHighlights = null!;
    private HexRenderControl _twoHundredFiftyHighlights = null!;
    private HexRenderControl _twoHundredFiftyWithBoundaries = null!;
    private HexRenderControl _fourHundredSixteenHighlights = null!;
    private HexRenderControl _fourHundredSixteenWithBoundaries = null!;

    [GlobalSetup]
    public void Setup()
    {
        _session = HeadlessUnitTestSession.StartNew(
            typeof(BenchmarkAvaloniaApp), AvaloniaTestIsolationLevel.PerAssembly);

        _session.Dispatch(async () =>
        {
            var services = ((App)Application.Current!).ServiceProvider!;
            var terrainAssetService = services.GetRequiredService<ITerrainAssetService>();
            _localizationService = services.GetRequiredService<ILocalizationService>();
            var bitmaskService = new TerrainBitmaskService();

            _window = new Window { Width = 100, Height = 100 };
            _window.Show();

            var map = (BattleMap)new BattleMapFactory().CreateEmpty(BoardSize, BoardSize);
            for (var q = 1; q <= BoardSize; q++)
            {
                for (var r = 1; r <= BoardSize; r++)
                {
                    map.AddHex(new Hex(new HexCoordinates(q, r)));
                }
            }

            var data = map.GetHexes()
                .Select(hex => bitmaskService.CreateHexRenderData(map, hex.Coordinates))
                .ToList();
            var configuration = new HexRenderConfiguration(ShowLabels, true, ShowHighlightLabels);

            _noHighlights = await CreateRendererAsync(
                terrainAssetService, data, configuration, map, 0, false);
            _hundredHighlights = await CreateRendererAsync(
                terrainAssetService, data, configuration, map, 100, false);
            _twoHundredFiftyHighlights = await CreateRendererAsync(
                terrainAssetService, data, configuration, map, 250, false);
            _twoHundredFiftyWithBoundaries = await CreateRendererAsync(
                terrainAssetService, data, configuration, map, 250, true);
            _fourHundredSixteenHighlights = await CreateRendererAsync(
                terrainAssetService, data, configuration, map, 416, false);
            _fourHundredSixteenWithBoundaries = await CreateRendererAsync(
                terrainAssetService, data, configuration, map, 416, true);

            _bitmap = new RenderTargetBitmap(new PixelSize(ViewportWidth, ViewportHeight));
            return true;
        }, CancellationToken.None).GetAwaiter().GetResult();
    }

    private async Task<HexRenderControl> CreateRendererAsync(
        ITerrainAssetService terrainAssetService,
        List<HexRenderData> data,
        HexRenderConfiguration configuration,
        BattleMap map,
        int highlightCount,
        bool withBoundaries)
    {
        var renderer = new HexRenderControl(terrainAssetService, _localizationService, Scheduler.Immediate, null);
        if (highlightCount > 0)
        {
            var store = new HexHighlightStore();
            _stores.Add(store);
            var coordinates = map.GetHexes()
                .Select(hex => hex.Coordinates)
                .Take(highlightCount)
                .ToHashSet();
            store.Add(coordinates, new AttackReachableHighlight(["Medium Laser"]));
            renderer.SetHighlightStore(store);

            if (withBoundaries)
            {
                var bitmaskService = new TerrainBitmaskService();
                var outlines = coordinates
                    .Select(coordinatesKey => new
                    {
                        Coordinates = coordinatesKey,
                        Mask = bitmaskService.ComputeBoundaryMask(coordinatesKey, coordinates)
                    })
                    .Where(item => item.Mask != 0)
                    .ToDictionary(
                        item => item.Coordinates,
                        item => new HighlightBoundaryOutline(
                            item.Mask,
                            new AttackReachableHighlight(["Medium Laser"]),
                            2));
                renderer.SetBoundaryOutlines(outlines);
            }
        }

        renderer.SetHexData(data, configuration);
        await renderer.PrefetchAllBitmapsAsync();
        return renderer;
    }

    [GlobalCleanup]
    public void Cleanup()
    {
        _session.Dispatch(() =>
        {
            foreach (var store in _stores)
                store.Dispose();
            _window.Close();
            _bitmap.Dispose();
            return true;
        }, CancellationToken.None).GetAwaiter().GetResult();
        _session.Dispose();
    }

    [Benchmark(Baseline = true)]
    public void Render_NoHighlights() => RenderInto(_noHighlights);

    [Benchmark]
    public void Render_100Highlights() => RenderInto(_hundredHighlights);

    [Benchmark]
    public void Render_250Highlights() => RenderInto(_twoHundredFiftyHighlights);

    [Benchmark]
    public void Render_250HighlightsWithBoundaries() => RenderInto(_twoHundredFiftyWithBoundaries);

    [Benchmark]
    public void Render_416Highlights() => RenderInto(_fourHundredSixteenHighlights);

    [Benchmark]
    public void Render_416HighlightsWithBoundaries() => RenderInto(_fourHundredSixteenWithBoundaries);

    private void RenderInto(HexRenderControl renderer) =>
        _session.Dispatch(() =>
        {
            using var context = _bitmap.CreateDrawingContext(false);
            renderer.Render(context);
            return true;
        }, CancellationToken.None).GetAwaiter().GetResult();
}
