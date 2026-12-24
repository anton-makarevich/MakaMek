using Sanet.MakaMek.Map.Data;
using Sanet.MakaMek.Map.Generators;
using Sanet.MakaMek.Map.Models;

namespace Sanet.MakaMek.Map.Factories;

/// <summary>
/// Interface for creating battle maps with different strategies
/// </summary>
public interface IBattleMapFactory
{
    /// <summary>
    /// Creates an empty battle map with the requested dimensions and biome. Intended for basic use,
    /// benchmarks and tests that populate hexes explicitly.
    /// </summary>
    IBattleMap CreateEmpty(int width, int height, string biome = BattleMapFactory.DefaultBiome);

    /// <summary>
    /// Generate a rectangular map with the specified terrain generator
    /// </summary>
    IBattleMap GenerateMap(int width, int height, ITerrainGenerator generator);

    /// <summary>
    /// Create a battle map from existing map data (including biome)
    /// </summary>
    IBattleMap CreateFromData(BattleMapData mapData);

    /// <summary>
    /// Creates a separate copy of <paramref name="source"/> using <paramref name="biome"/> for the
    /// map and its hexes while preserving dimensions, coordinates, levels and terrain.
    /// Throws when the target biome is unknown or cannot represent the map's terrain.
    /// </summary>
    IBattleMap CreateWithBiome(IBattleMap source, string biome);

    /// <summary>
    /// Applies the map compatibility policy to an assembled map, returning the same instance when
    /// its biome is already effective or a normalized copy (Grasslands fallback) otherwise.
    /// </summary>
    IBattleMap NormalizeBiome(IBattleMap map);
}
