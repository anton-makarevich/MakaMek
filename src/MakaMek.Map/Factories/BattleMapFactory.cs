using Sanet.MakaMek.Map.Data;
using Sanet.MakaMek.Map.Generators;
using Sanet.MakaMek.Map.Models;
using Sanet.MakaMek.Map.Models.Terrains;
using Sanet.MakaMek.Map.Pathfinding;

namespace Sanet.MakaMek.Map.Factories;

/// <summary>
/// Factory for creating battle maps with different strategies
/// </summary>
public class BattleMapFactory : IBattleMapFactory
{
    public const string DefaultBiome = "makamek.biomes.grasslands";

    private readonly IHexMovementRules _movementRules;
    private readonly IHexJumpRules _jumpRules;
    private readonly BattleMapCollaboratorFactories _collaboratorFactories;
    private readonly IBiomeTerrainCompatibilityPolicy _compatibilityPolicy;

    public BattleMapFactory(
        IHexMovementRules? movementRules = null,
        IHexJumpRules? jumpRules = null,
        BattleMapCollaboratorFactories? collaboratorFactories = null,
        IBiomeTerrainCompatibilityPolicy? compatibilityPolicy = null)
    {
        _movementRules = movementRules ?? new HexMovementRules();
        _jumpRules = jumpRules ?? new HexJumpRules();
        _collaboratorFactories = collaboratorFactories ?? new BattleMapCollaboratorFactories();
        _compatibilityPolicy = compatibilityPolicy ?? new BiomeTerrainCompatibilityPolicy();
    }

    /// <summary>
    /// Creates an empty battle map with the requested dimensions and biome.
    /// </summary>
    public IBattleMap CreateEmpty(int width, int height, string biome = DefaultBiome)
    {
        return CreateMapCore(width, height, biome);
    }

    /// <summary>
    /// Generate a rectangular map with the specified terrain generator
    /// </summary>
    public IBattleMap GenerateMap(int width, int height, ITerrainGenerator generator)
    {
        var map = CreateMapCore(width, height, DefaultBiome);

        for (var q = 1; q < width+1; q++)
        {
            for (var r = 1; r < height+1; r++)
            {
                var coordinates = new HexCoordinates(q, r);
                var hex = generator.Generate(coordinates);
                map.AddHex(hex);
            }
        }

        return map;
    }

    /// <summary>
    /// Create a battle map from existing map data (including biome)
    /// </summary>
    public IBattleMap CreateFromData(BattleMapData mapData)
    {
        ArgumentNullException.ThrowIfNull(mapData);
        var biome = _compatibilityPolicy.ResolveEffectiveBiome(mapData.Biome, mapData.HexData);
        if (mapData.HexData.Count == 0)
        {
            return CreateMapCore(0, 0, biome);
        }

        var map = CreateMapCore(
            mapData.HexData.Max(h => h.Coordinates.Q),
            mapData.HexData.Max(h => h.Coordinates.R),
            biome);

        foreach (var hex in mapData.HexData)
        {
            map.AddHex(CreateHex(hex));
        }

        return map;
    }

    /// <summary>
    /// Creates a separate copy of <paramref name="source"/> with the specified biome, preserving
    /// the source dimensions even when the map has sparse coordinates.
    /// </summary>
    public IBattleMap CreateWithBiome(IBattleMap source, string biome)
    {
        ArgumentNullException.ThrowIfNull(source);
        _compatibilityPolicy.EnsureCompatibleTarget(source, biome);
        return CopyWithBiome(source, biome);
    }

    /// <summary>
    /// Normalizes an assembled map through the shared compatibility policy.
    /// </summary>
    public IBattleMap NormalizeBiome(IBattleMap map)
    {
        ArgumentNullException.ThrowIfNull(map);
        var effectiveBiome = _compatibilityPolicy.ResolveEffectiveBiome(map);
        return effectiveBiome == map.Biome ? map : CopyWithBiome(map, effectiveBiome);
    }

    private BattleMap CopyWithBiome(IBattleMap source, string biome)
    {
        var map = CreateMapCore(source.Width, source.Height, biome);
        foreach (var hex in source.GetHexes())
        {
            map.AddHex(CreateHex(hex.ToData()));
        }

        return map;
    }

    private BattleMap CreateMapCore(int width, int height, string biome)
    {
        var grid = new HexGrid(width, height, biome);
        var movementPathCache = _collaboratorFactories.CreateMovementPathCache();
        var losCache = _collaboratorFactories.CreateLineOfSightCache();
        var terrainChanges = new HexTerrainChangeTracker(movementPathCache, losCache);
        var pathfinder = _collaboratorFactories.CreatePathfinder(grid, _movementRules);
        var jumpPathfinder = _collaboratorFactories.CreateJumpPathfinder(grid, _jumpRules);
        var reachability = _collaboratorFactories.CreateReachability(grid, _movementRules, _jumpRules);
        var lineOfSight = _collaboratorFactories.CreateLineOfSight(grid, losCache);

        return new BattleMap(
            grid,
            movementPathCache,
            losCache,
            terrainChanges,
            pathfinder,
            jumpPathfinder,
            reachability,
            lineOfSight);
    }

    private static Hex CreateHex(HexData hexData)
    {
        var hex = new Hex(new HexCoordinates(hexData.Coordinates), hexData.Level);
        foreach (var terrainData in hexData.Terrains)
        {
            // Reconstruct terrain from data (preserves properties like water depth)
            hex.AddTerrain(Terrain.FromData(terrainData));
        }

        return hex;
    }
}
