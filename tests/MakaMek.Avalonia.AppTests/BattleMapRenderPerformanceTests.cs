using System.Diagnostics;
using System.Reactive.Concurrency;
using Avalonia;
using Avalonia.Controls;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Sanet.MakaMek.Assets.Models.Terrains;
using Sanet.MakaMek.Assets.ResourceProviders;
using Sanet.MakaMek.Assets.Services;
using Sanet.MakaMek.Avalonia;
using Sanet.MakaMek.Avalonia.Controls;
using Sanet.MakaMek.Map.Factories;
using Sanet.MakaMek.Map.Models;
using Sanet.MakaMek.Map.Services;
using Sanet.MakaMek.Presentation;
using Shouldly;

namespace MakaMek.Avalonia.AppTests;

/// <summary>
/// Guards the board-refresh contract with the real Skia surface and the repository's own terrain
/// pack: refreshing an unchanged board must not create another renderer, drop decoded bitmaps, or
/// decode the same terrain again. The elapsed-time check is a loose regression budget, not a
/// benchmark - it catches a return to a full rebuild, not small fluctuations.
/// </summary>
public class BattleMapRenderPerformanceTests
{
    private const int BoardSize = 24;
    private const int Refreshes = 50;
    private static readonly TimeSpan RefreshBudget = TimeSpan.FromSeconds(2);

    [Fact]
    public Task RepeatedRefreshes_ReuseRendererAndDecodedBitmaps() => HarnessSession.Run(async () =>
    {
        var services = ((App)Application.Current!).ServiceProvider!;
        var terrainAssetService = new CountingTerrainAssetService(
            LocalGameFixture.CreateLocalTerrainService(
                services.GetRequiredService<ILoggerFactory>()));

        var map = (BattleMap)new BattleMapFactory().CreateEmpty(BoardSize, BoardSize);
        for (var q = 1; q <= BoardSize; q++)
        {
            for (var r = 1; r <= BoardSize; r++)
            {
                map.AddHex(new Hex(new HexCoordinates(q, r)));
            }
        }

        var bitmaskService = new TerrainBitmaskService();
        var data = map.GetHexes()
            .Select(hex => bitmaskService.CreateHexRenderData(map, hex.Coordinates))
            .ToList();

        var canvas = new HexMap();
        var window = new Window { Width = 1600, Height = 1000, Content = canvas };
        window.Show();
        try
        {
            void Refresh() => canvas.SetHexData(
                data,
                HexRenderConfiguration.Default,
                NullLogger.Instance,
                terrainAssetService,
                null,
                Scheduler.CurrentThread);

            Refresh();
            await canvas.PrefetchAllBitmapsAsync();

            var renderer = canvas.Children.OfType<HexRenderControl>().Single();
            var bitmapCache = renderer.BitmapCache;
            var loadsAfterFirstRefresh = terrainAssetService.LoadCount;
            loadsAfterFirstRefresh.ShouldBeGreaterThan(0, "the board must decode its terrain assets");

            var stopwatch = Stopwatch.StartNew();
            for (var i = 0; i < Refreshes; i++) Refresh();
            stopwatch.Stop();

            canvas.Children.OfType<HexRenderControl>().Count().ShouldBe(1);
            canvas.Children.OfType<HexRenderControl>().Single().ShouldBeSameAs(renderer);
            renderer.BitmapCache.ShouldBeSameAs(bitmapCache);
            terrainAssetService.LoadCount.ShouldBe(loadsAfterFirstRefresh,
                "an unchanged board refresh must not re-read terrain assets");
            stopwatch.Elapsed.ShouldBeLessThan(RefreshBudget,
                $"{Refreshes} unchanged refreshes took {stopwatch.Elapsed}");
        }
        finally
        {
            window.Close();
        }
    });

    /// <summary>
    /// Counts the asset reads a board performs, so a refresh that reloads terrain can fail the
    /// test instead of only looking slower.
    /// </summary>
    private sealed class CountingTerrainAssetService(ITerrainAssetService inner) : ITerrainAssetService
    {
        public int LoadCount { get; private set; }

        public event EventHandler<ResourceLoadProgressEventArgs>? LoadProgress
        {
            add => inner.LoadProgress += value;
            remove => inner.LoadProgress -= value;
        }

        public Task<BiomeManifest?> GetBiomeManifest(string biomeId) =>
            inner.GetBiomeManifest(biomeId);

        public bool TryGetSupportedTerrains(string biomeId, out IReadOnlySet<Sanet.MakaMek.Map.Models.Terrains.MakaMekTerrains>? supportedTerrains) =>
            inner.TryGetSupportedTerrains(biomeId, out supportedTerrains);

        public Task<IEnumerable<string>> GetLoadedBiomes() => inner.GetLoadedBiomes();

        public Task<int> GetCachedCount(string providerId) => inner.GetCachedCount(providerId);

        public Task<byte[]?> GetBaseBiomeImage(string biomeId, int? variant = null)
        {
            LoadCount++;
            return inner.GetBaseBiomeImage(biomeId, variant);
        }

        public Task<byte[]?> GetTerrainOverlayImage(string biomeId, string terrainType, int? variant = null)
        {
            LoadCount++;
            return inner.GetTerrainOverlayImage(biomeId, terrainType, variant);
        }

        public Task<byte[]?> GetEdgeImage(string biomeId, HexDirection direction,
            TerrainAssetType edgeType, HexCoordinates coordinates)
        {
            LoadCount++;
            return inner.GetEdgeImage(biomeId, direction, edgeType, coordinates);
        }

        public Task<IReadOnlyList<int>> GetAvailableVariants(string biomeId, TerrainAssetType assetType,
            string assetName) => inner.GetAvailableVariants(biomeId, assetType, assetName);

        public Task<byte[]?> GetWaterTextureImage(string biomeId, CanonicalBitmaskResult canonicalBitmask)
        {
            LoadCount++;
            return inner.GetWaterTextureImage(biomeId, canonicalBitmask);
        }

        public Task<byte[]?> GetRoadTextureImage(string biomeId, CanonicalBitmaskResult canonicalBitmask)
        {
            LoadCount++;
            return inner.GetRoadTextureImage(biomeId, canonicalBitmask);
        }

        public Task<BiomeManifest?> LoadTerrainFromMmtxStream(Stream mmtxStream) =>
            inner.LoadTerrainFromMmtxStream(mmtxStream);

        public Task ClearCache() => inner.ClearCache();

        public Task SetProviders(IEnumerable<IResourceStreamProvider> providers) =>
            inner.SetProviders(providers);

        public Task ReloadProviders() => inner.ReloadProviders();
    }
}
