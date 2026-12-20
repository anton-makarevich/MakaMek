using Sanet.MakaMek.Map.Data;
using Sanet.MakaMek.Map.Generators;
using Sanet.MakaMek.Map.Models;
using Sanet.MakaMek.Map.Models.Terrains;

namespace Sanet.MakaMek.Map.Factories;

/// <summary>
/// Factory for creating battle maps with different strategies
/// </summary>
public class BattleMapFactory : IBattleMapFactory
{
    /// <summary>
    /// Generate a rectangular map with the specified terrain generator
    /// </summary>
    public IBattleMap GenerateMap(int width, int height, ITerrainGenerator generator)
    {
        var map = new BattleMap(width, height);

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
        if (mapData.HexData.Count == 0)
        {
            return new BattleMap(0, 0, mapData.Biome);
        }

        var map = new BattleMap(
            mapData.HexData.Max(h => h.Coordinates.Q),
            mapData.HexData.Max(h => h.Coordinates.R),
            mapData.Biome);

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

        var map = new BattleMap(source.Width, source.Height, biome);
        foreach (var hex in source.GetHexes())
        {
            map.AddHex(CreateHex(hex.ToData()));
        }

        return map;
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
