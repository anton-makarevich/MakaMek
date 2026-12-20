using Sanet.MakaMek.Map.Generators.Levels;
using Sanet.MakaMek.Map.Models;
using Sanet.MakaMek.Map.Models.Terrains;

namespace Sanet.MakaMek.Map.Generators;

/// <summary>
/// Fluent builder that composes terrain overlays and level generation into a single
/// <see cref="ITerrainGenerator"/>.  Call <see cref="Build"/> after configuring
/// the desired options.
/// </summary>
public class MapGeneratorBuilder
{
    private readonly int _width;
    private readonly int _height;
    private Terrain _baseTerrain = new ClearTerrain();
    private LevelConfiguration? _levelConfig;
    private int? _seed;

    private readonly List<Func<Random, OverlayBuildContext, BuiltOverlay>> _overlays = [];

    public MapGeneratorBuilder(int width, int height)
    {
        MapDimensionValidator.Validate(width, height);
        _width = width;
        _height = height;
    }

    /// <summary>Sets the default terrain for every hex (default: <see cref="ClearTerrain"/>).</summary>
    public MapGeneratorBuilder WithBaseTerrain(Terrain terrain)
    {
        _baseTerrain = terrain;
        return this;
    }

    /// <summary>
    /// Assigns one of two terrains to every hex based on row parity: even R rows get
    /// <paramref name="evenTerrain"/> and odd R rows get <paramref name="oddTerrain"/>.
    /// </summary>
    public MapGeneratorBuilder WithAlternatingRows(Terrain evenTerrain, Terrain oddTerrain)
    {
        _overlays.Add((_, context) =>
        {
            var patches = CreateFullCoveragePatch();
            context.ClearWater(patches.Keys);
            Terrain TerrainFor(HexCoordinates coords) => coords.R % 2 == 0 ? evenTerrain : oddTerrain;
            context.AddWater(patches.Keys.Where(coords => TerrainFor(coords) is WaterTerrain));
            return new BuiltOverlay(
                patches,
                (coords, _, _) => TerrainFor(coords),
                false);
        });
        return this;
    }

    /// <summary>Adds a terrain overlay patch covering the given fraction of the map.</summary>
    public MapGeneratorBuilder WithTerrain<TTerrain>(double coverage) where TTerrain : Terrain, new()
    {
        if (coverage is < 0 or > 1)
            throw new ArgumentOutOfRangeException(nameof(coverage), "Coverage must be between 0.0 and 1.0.");

        _overlays.Add((rng, context) =>
        {
            var patches = new PatchGenerator(_width, _height, rng).GeneratePatches(coverage);
            if (typeof(WaterTerrain).IsAssignableFrom(typeof(TTerrain)))
                context.AddWater(patches.Keys);
            else
                context.ClearWater(patches.Keys);
            return new BuiltOverlay(
                patches,
                (_, _, _) => new TTerrain(),
                false);
        });
        return this;
    }

    /// <summary>
    /// Convenience method for forest generation.
    /// Produces organic forest patches mixing light and heavy woods. Coverage of 1.0 covers
    /// every hex with woods.
    /// </summary>
    /// <param name="coverage">Fraction of map hexes to cover (0.0–1.0).</param>
    /// <param name="lightWoodsProbability">Probability that a forest hex is light woods (0.0–1.0).</param>
    /// <param name="minPatchSize">Minimum patch size; defaults to a map-dimension-based value.</param>
    /// <param name="maxPatchSize">Maximum patch size; defaults to a map-dimension-based value.</param>
    public MapGeneratorBuilder WithForestPatches(
        double coverage,
        double lightWoodsProbability,
        int? minPatchSize = null,
        int? maxPatchSize = null)
    {
        if (coverage is < 0 or > 1)
            throw new ArgumentOutOfRangeException(nameof(coverage), "Coverage must be between 0.0 and 1.0.");
        if (lightWoodsProbability is < 0 or > 1)
            throw new ArgumentOutOfRangeException(nameof(lightWoodsProbability),
                "Light woods probability must be between 0.0 and 1.0.");

        var lp = lightWoodsProbability;
        _overlays.Add((rng, context) =>
        {
            var patches = coverage >= 1.0
                ? CreateFullCoveragePatch()
                : new PatchGenerator(_width, _height, rng).GeneratePatches(coverage, minPatchSize, maxPatchSize);
            context.ClearWater(patches.Keys);
            return new BuiltOverlay(
                patches,
                (_, _, rng) => rng.NextDouble() < lp ? new LightWoodsTerrain() : new HeavyWoodsTerrain(),
                false);
        });
        return this;
    }

    /// <summary>
    /// Convenience method for lake generation.
    /// Produces organic lake patches with depth increasing toward the center.
    /// </summary>
    /// <param name="coverage">Fraction of map hexes to cover (0.0–1.0).</param>
    /// <param name="maxDepth">Maximum depth at patch centers (1–3). Deeper water costs more MP.</param>
    public MapGeneratorBuilder WithLakes(double coverage, int maxDepth)
    {
        if (coverage is < 0 or > 1)
            throw new ArgumentOutOfRangeException(nameof(coverage), "Coverage must be between 0.0 and 1.0.");
        if (maxDepth < 1)
            throw new ArgumentOutOfRangeException(nameof(maxDepth), "MaxDepth must be at least 1.");

        _overlays.Add((rng, context) =>
        {
            var patches = new PatchGenerator(_width, _height, rng).GeneratePatches(coverage);
            context.AddLake(patches.Keys);
            return new BuiltOverlay(
                patches,
                (_, distance, _) =>
                {
                    // Depth tapers from maxDepth at center (dist=0) toward 1 at patch edges.
                    var depth = -Math.Max(1, maxDepth - distance);
                    return new WaterTerrain(depth);
                },
                false);
        });
        return this;
    }

    /// <summary>
    /// Adds river generation. Rivers flow from the map edge inward with a
    /// directional probability of 50% straight / 25% clockwise / 25% counter-clockwise.
    /// Rivers terminate at the map edge, at a lake hex, at another river,
    /// or when an elevation change would reverse the locked flow direction.
    /// Must be called after <see cref="WithLakes"/> if both are used.
    /// </summary>
    /// <param name="riverCount">Number of rivers to generate.</param>
    public MapGeneratorBuilder WithRivers(int riverCount)
    {
        _overlays.Add((rng, context) =>
        {
            var generator = new RiverPathGenerator(
                _width, _height, rng,
                context.WaterHexes,
                context.LevelProvider.GetLevel);
            var rivers = generator.GenerateRivers(riverCount);
            context.AddRiver(rivers.Keys);
            return new BuiltOverlay(
                rivers,
                (_, _, _) => new WaterTerrain(-1),
                false);
        });
        return this;
    }

    /// <summary>
    /// Adds road generation. Roads grow as branching networks inward from a random
    /// map edge. Where a road hex coincides with water that survives earlier non-additive
    /// overlays (a lake or river hex produced by an earlier overlay) a <see cref="BridgeTerrain"/>
    /// is placed instead of a plain <see cref="RoadTerrain"/>, modelling a bridge spanning the water.
    /// When <see cref="WithHills"/> is enabled, roads also avoid crossing elevation
    /// changes greater than one level. Must be called after <see cref="WithLakes"/>
    /// and <see cref="WithRivers"/> if bridges over those water bodies are desired,
    /// so the last-overlay-wins pattern lets roads/bridges override the underlying water.
    /// </summary>
    /// <param name="roadCount">Number of roads to generate.</param>
    public MapGeneratorBuilder WithRoads(int roadCount)
    {
        if (roadCount < 0)
            throw new ArgumentOutOfRangeException(nameof(roadCount), "Road count must be non-negative.");

        _overlays.Add((rng, context) =>
        {
            var waterHexes = context.WaterHexes;
            var generator = new RoadPathGenerator(_width, _height, rng, waterHexes,
                context.LevelProvider.GetLevel);
            var roads = generator.GenerateRoads(roadCount);
            return new BuiltOverlay(
                roads,
                (coords, _, _) => waterHexes.Contains(coords)
                    ? new BridgeTerrain(0, 40)
                    : new RoadTerrain(),
                true);
        });
        return this;
    }

    /// <summary>Configures the hill level provider.</summary>
    public MapGeneratorBuilder WithHills(double coverage, int maxElevation)
    {
        _levelConfig = new LevelConfiguration(coverage, maxElevation, null);
        return this;
    }

    /// <summary>Sets a random seed for reproducible map generation.</summary>
    public MapGeneratorBuilder WithSeed(int seed)
    {
        _seed = seed;
        return this;
    }

    private Dictionary<HexCoordinates, int> CreateFullCoveragePatch()
    {
        var patch = new Dictionary<HexCoordinates, int>(_width * _height);
        for (var q = 1; q <= _width; q++)
        for (var r = 1; r <= _height; r++)
            patch[new HexCoordinates(q, r)] = 0;
        return patch;
    }

    /// <summary>Builds and returns the configured <see cref="ITerrainGenerator"/>.</summary>
    public ITerrainGenerator Build()
    {
        var rngOffset = 0;
        Random CreateRng() => _seed.HasValue ? new Random(_seed.Value + rngOffset++) : new Random();

        // Build the level provider first so overlay factories can consult elevation data
        ILevelProvider levelProvider = _levelConfig is not null
            ? new HillLevelProvider(_width, _height, _levelConfig.HillCoverage, _levelConfig.MaxElevation,
                _levelConfig.Seed.HasValue ? new Random(_levelConfig.Seed.Value) : CreateRng())
            : new FlatLevelProvider();
        var context = new OverlayBuildContext(levelProvider);

        // Materialize overlays: each gets its own Random so they don't interfere
        var builtOverlays = _overlays
            .Select(overlay =>
            {
                var built = overlay(CreateRng(), context);
                return (new Dictionary<HexCoordinates, int>(built.Patches), built.TerrainSelector, built.Additive);
            })
            .ToList();

        return new CompositeGenerator(_width, _height, _baseTerrain, levelProvider, builtOverlays, CreateRng());
    }
}

