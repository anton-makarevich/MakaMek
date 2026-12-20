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
        /// Converts the battle map to a data object including biome and hex data.
        /// </summary>
        public BattleMapData ToData()
        {
            return new BattleMapData
            {
                Biome = map.Biome,
                HexData = [.. map.GetHexes().Select(hex => hex.ToData())]
            };
        }
    }
}
