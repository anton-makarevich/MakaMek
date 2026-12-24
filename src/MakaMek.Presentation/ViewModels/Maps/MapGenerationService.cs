using Sanet.MakaMek.Assets.Services;
using Sanet.MakaMek.Core.Services;
using Sanet.MakaMek.Map.Factories;
using Sanet.MakaMek.Map.Generators;
using Sanet.MakaMek.Map.Models;
using Sanet.MakaMek.Map.Models.Terrains;

namespace Sanet.MakaMek.Presentation.ViewModels.Maps;

/// <summary>
/// The map-generation parameters captured from the map config screen in one value, so the generator
/// service does not need eleven positional arguments.
/// </summary>
public readonly record struct MapGenerationSettings(
    int Width,
    int Height,
    int ForestCoverage,
    int LightWoodsPercentage,
    int RoughCoverage,
    int HillCoverage,
    int MaxElevation,
    int LakeCoverage,
    int LakeMaxDepth,
    int RiverCount,
    int RoadCount);

/// <summary>
/// Builds procedurally generated maps and renders their previews. Kept out of
/// <see cref="MapConfigViewModel"/> so the view model does not depend on the generator builder or the
/// terrain types.
/// </summary>
public sealed class MapGenerationService
{
    private readonly IBattleMapFactory _mapFactory;
    private readonly IMapPreviewRenderer _previewRenderer;
    private readonly ITerrainAssetService? _terrainAssetService;
    private readonly IBiomeTerrainCompatibilityPolicy _compatibilityPolicy;

    public MapGenerationService(IBattleMapFactory mapFactory, IMapPreviewRenderer previewRenderer,
        ITerrainAssetService? terrainAssetService = null,
        IBiomeTerrainCompatibilityPolicy? compatibilityPolicy = null)
    {
        _mapFactory = mapFactory;
        _previewRenderer = previewRenderer;
        _terrainAssetService = terrainAssetService;
        _compatibilityPolicy = compatibilityPolicy ?? new BiomeTerrainCompatibilityPolicy(terrainAssetService);
    }

    /// <summary>
    /// Generates a map for the supplied parameters, applying every terrain layer that is enabled
    /// (coverage above zero).
    /// </summary>
    public IBattleMap? Generate(
        int width,
        int height,
        int forestCoverage,
        int lightWoodsPercentage,
        int roughCoverage,
        int hillCoverage,
        int maxElevation,
        int lakeCoverage,
        int lakeMaxDepth,
        int riverCount,
        int roadCount) =>
        Generate(new MapGenerationSettings(
            width,
            height,
            forestCoverage,
            lightWoodsPercentage,
            roughCoverage,
            hillCoverage,
            maxElevation,
            lakeCoverage,
            lakeMaxDepth,
            riverCount,
            roadCount));

    public IBattleMap? Generate(MapGenerationSettings settings)
    {
        var builder = new MapGeneratorBuilder(settings.Width, settings.Height)
            .WithBaseTerrain(new ClearTerrain());

        if (settings.ForestCoverage > 0)
            builder = builder.WithForestPatches(settings.ForestCoverage / 100.0, settings.LightWoodsPercentage / 100.0);

        if (settings.RoughCoverage > 0)
            builder = builder.WithTerrain<RoughTerrain>(settings.RoughCoverage / 100.0);

        if (settings.HillCoverage > 0)
            builder = builder.WithHills(settings.HillCoverage / 100.0, settings.MaxElevation);

        if (settings.LakeCoverage > 0)
            builder = builder.WithLakes(settings.LakeCoverage / 100.0, settings.LakeMaxDepth);

        if (settings.RiverCount > 0)
            builder = builder.WithRivers(settings.RiverCount);

        if (settings.RoadCount > 0)
            builder = builder.WithRoads(settings.RoadCount);

        return _mapFactory.GenerateMap(settings.Width, settings.Height, builder.Build());
    }

    /// <summary>
    /// Renders a preview of <paramref name="map"/> on the current thread; cancellation is the caller's
    /// concern.
    /// </summary>
    public Task<object?> RenderPreviewAsync(IBattleMap map, CancellationToken cancellationToken = default) =>
        _previewRenderer.GeneratePreview(map, cancellationToken: cancellationToken);

    /// <summary>
    /// Creates a separate map copy with <paramref name="biome"/> while preserving the source
    /// dimensions, coordinates, levels and terrain.
    /// </summary>
    public IBattleMap CreateWithBiome(IBattleMap source, string biome) =>
        _mapFactory.CreateWithBiome(source, biome);

    /// <summary>
    /// Loads the available biome IDs and display names from the terrain asset service.
    /// </summary>
    /// <param name="terrainAssetService">
    /// Optional service override; falls back to the service injected into this instance.
    /// </param>
    public async Task<IReadOnlyList<BiomeOption>> LoadBiomesAsync(
        ITerrainAssetService? terrainAssetService = null)
    {
        var service = terrainAssetService ?? _terrainAssetService;
        if (service == null) return [];

        var ids = await service.GetLoadedBiomes();
        if (ids == null) return [];

        var options = new List<BiomeOption>();
        foreach (var id in ids.Distinct(StringComparer.Ordinal))
        {
            if (string.IsNullOrWhiteSpace(id)) continue;

            var manifest = await service.GetBiomeManifest(id);
            var name = string.IsNullOrWhiteSpace(manifest?.Name) ? id : manifest.Name;
            var supportedTerrains = manifest?.SupportedTerrains ?? _compatibilityPolicy.GetSupportedTerrains(id);
            options.Add(new BiomeOption(id, name, supportedTerrains: supportedTerrains));
        }

        return options;
    }
}
