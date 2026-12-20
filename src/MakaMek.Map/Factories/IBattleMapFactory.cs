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
    /// </summary>
    IBattleMap CreateWithBiome(IBattleMap source, string biome);
}
