using Sanet.MakaMek.Map.Factories;
using System.Reactive.Concurrency;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Threading;
using BenchmarkDotNet.Attributes;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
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
/// Drives a real <see cref="HexMap"/> inside the real headless application, with the repository's
/// terrain pack. This is the benchmark to run on both the current branch and a pre-refactor
/// worktree: <c>Legacy_ClearAndRebuild</c> uses only APIs that existed before #1875, so the same
/// source measures the old clear-and-recreate path there and the new reuse path here.
/// </summary>
[MemoryDiagnoser]
// BenchmarkDotNet does not recognise .NET 11 as a hosted runtime yet. In-process keeps the
// benchmarks runnable on the repository's SDK without a generated host project.
[InProcess]
[WarmupCount(3)]
[IterationCount(10)]
public class AppHexMapRefreshBenchmarks
{
    private const int BoardSize = 24;

    private HeadlessUnitTestSession _session = null!;
    private Window _window = null!;
    private HexMap _canvas = null!;
    private ITerrainAssetService _terrainAssetService = null!;
    private List<HexRenderData> _data = null!;

    [GlobalSetup]
    public void Setup()
    {
        _session = HeadlessUnitTestSession.GetOrStartForAssembly(
            typeof(AppHexMapRefreshBenchmarks).Assembly);

        _session.Dispatch(() =>
        {
            var services = ((App)Application.Current!).ServiceProvider!;
            _terrainAssetService = services.GetRequiredService<ITerrainAssetService>();

            var map = CreateMap();
            var bitmaskService = new TerrainBitmaskService();
            _data = map.GetHexes()
                .Select(hex => bitmaskService.CreateHexRenderData(map, hex.Coordinates))
                .ToList();

            _canvas = new HexMap();
            _window = new Window { Width = 1600, Height = 1000, Content = _canvas };
            _window.Show();
            return true;
        }, CancellationToken.None).GetAwaiter().GetResult();
    }

    [GlobalCleanup]
    public void Cleanup() => _session.Dispatch(() =>
    {
        _window.Close();
        return true;
    }, CancellationToken.None).GetAwaiter().GetResult();

    /// <summary>The current reuse path: refresh the data on the existing renderer and cache.</summary>
    [Benchmark]
    public void Refresh_Current() => OnUiThread(() =>
        _canvas.SetHexData(_data, HexRenderConfiguration.Default, NullLogger.Instance,
            _terrainAssetService, null, Scheduler.Immediate));

    /// <summary>
    /// The pre-#1875 path: clear the canvas so the old renderer is detached (and, in the old code,
    /// disposes its decoded bitmap cache), then let <c>SetHexData</c> build a new renderer.
    /// </summary>
    [Benchmark]
    public void Legacy_ClearAndRebuild() => OnUiThread(() =>
    {
        _canvas.Children.Clear();
        _canvas.SetHexData(_data, HexRenderConfiguration.Default, NullLogger.Instance,
            _terrainAssetService, null, Scheduler.Immediate);
    });

    private void OnUiThread(Action action) =>
        _session.Dispatch(() =>
        {
            action();
            RenderAndDrainDecodes();
            return true;
        }, CancellationToken.None).GetAwaiter().GetResult();

    /// <summary>
    /// Forces a render pass and pumps the UI until every scheduled bitmap decode has completed.
    /// The old path cleared the decoded cache with the renderer, so this is where its re-decode
    /// cost lands; the new path reuses the cache and finishes immediately.
    /// </summary>
    private void RenderAndDrainDecodes()
    {
        var renderer = _canvas.Children.OfType<HexRenderControl>().SingleOrDefault();
        if (renderer == null) return;

        for (var i = 0; i < 1000; i++)
        {
            Dispatcher.UIThread.RunJobs();
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
            Dispatcher.UIThread.RunJobs();
            if (renderer.BitmapCache.WhenAllDecoded().IsCompleted) break;
            Thread.Sleep(1);
        }

        AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        Dispatcher.UIThread.RunJobs();

        if (!renderer.BitmapCache.WhenAllDecoded().IsCompleted)
            throw new TimeoutException("Bitmap decoding did not complete within the render drain window.");
    }

    private static BattleMap CreateMap()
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
}
