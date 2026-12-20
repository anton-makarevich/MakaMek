using Sanet.MakaMek.Map.Factories;
using Avalonia.Headless;
using Avalonia.Media.Imaging;
using BenchmarkDotNet.Attributes;
using Sanet.MakaMek.Avalonia.Controls.Services;
using Sanet.MakaMek.Core.Services;
using Sanet.MakaMek.Map.Models;
using Sanet.MakaMek.Map.Models.Terrains;
using Sanet.MakaMek.Map.Services;

namespace MakaMek.Avalonia.Benchmarks;

/// <summary>
/// Compares the production hex preview renderer with the frozen pre-#2032 circle renderer on
/// identical deterministic maps. Each case covers rendering, PNG encoding and bitmap creation at
/// 300 px output width. Run with <c>mise run benchmarks -- --preview</c> (Release); the workload
/// is a 16×16 and 32×32 map with terrain, elevation, roads and rubble, one result disposed per
/// invocation.
/// </summary>
[MemoryDiagnoser]
[InProcess]
[WarmupCount(3)]
[IterationCount(10)]
[MarkdownExporter]
public class MapPreviewRendererBenchmarks
{
    private const int PreviewWidth = 300;

    private HeadlessUnitTestSession _session = null!;
    private BattleMap _map = null!;
    private SkiaMapPreviewRenderer _hexRenderer = null!;
    private FrozenCircleMapPreviewRenderer _circleRenderer = null!;

    [Params(16, 32)]
    public int BoardSize { get; set; }

    [GlobalSetup]
    public void Setup()
    {
        _session = HeadlessUnitTestSession.GetOrStartForAssembly(
            typeof(MapPreviewRendererBenchmarks).Assembly);

        _session.Dispatch(() =>
        {
            var bitmaskService = new TerrainBitmaskService();
            _map = CreateMap(BoardSize);
            _hexRenderer = new SkiaMapPreviewRenderer(bitmaskService);
            _circleRenderer = new FrozenCircleMapPreviewRenderer(bitmaskService);
            return true;
        }, CancellationToken.None).GetAwaiter().GetResult();
    }

    [Benchmark(Baseline = true)]
    public void Render_CircleBaseline() => RenderPreview(_circleRenderer);

    [Benchmark]
    public void Render_HexProduction() => RenderPreview(_hexRenderer);

    private void RenderPreview(IMapPreviewRenderer renderer) =>
        _session.Dispatch(async () =>
        {
            var result = await renderer.GeneratePreview(_map, PreviewWidth, CancellationToken.None);
            using var bitmap = result as Bitmap
                ?? throw new InvalidOperationException("Map preview renderer returned no bitmap.");
            return true;
        }, CancellationToken.None).GetAwaiter().GetResult();

    private static BattleMap CreateMap(int size)
    {
        var map = (BattleMap)new BattleMapFactory().CreateEmpty(size, size);
        for (var q = 1; q <= size; q++)
        {
            for (var r = 1; r <= size; r++)
            {
                var hex = new Hex(new HexCoordinates(q, r), (q + r) % 3);
                if ((q + r) % 7 == 0) hex.AddTerrain(new LightWoodsTerrain());
                if ((q * r) % 13 == 0) hex.AddTerrain(new HeavyWoodsTerrain());
                if ((q * r) % 11 == 0) hex.AddTerrain(new RoughTerrain());
                if ((q + 2 * r) % 9 == 0) hex.AddTerrain(new WaterTerrain(-1));
                if (r == 4 || (q + r) % 17 == 0) hex.AddTerrain(new RoadTerrain());
                if ((q + r) % 5 == 0) hex.AddTerrain(new RubbleTerrain());
                map.AddHex(hex);
            }
        }

        return map;
    }
}
