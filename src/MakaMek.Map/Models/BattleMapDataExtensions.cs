using Sanet.MakaMek.Map.Data;

namespace Sanet.MakaMek.Map.Models;

/// <summary>
/// Map-owned serialization seam converting a map's biome and hexes into <see cref="BattleMapData"/>.
/// Kept outside <see cref="IBattleMap"/> so the map interface stays focused on gameplay and traversal.
/// </summary>
public static class BattleMapDataExtensions
{
    extension(IBattleMap map)
    {
        /// <summary>
        /// Converts the battle map to a data object including biome, hex data and optional catalogue metadata.
        /// </summary>
        public BattleMapData ToData(string? source = null, List<HexData>? joinColumn = null)
        {
            return new BattleMapData
            {
                Biome = map.Biome,
                Source = BattleMapData.NormalizeSource(source),
                HexData = [.. map.GetHexes().Select(hex => hex.ToData())],
                JoinColumn = joinColumn is { Count: > 0 } ? joinColumn : null
            };
        }
    }
}
