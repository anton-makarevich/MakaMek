using Sanet.MakaMek.Map.Models.Terrains;

namespace Sanet.MakaMek.Map.Models;

/// <summary>
/// Terrain coverage queries for an assembled battle map.
/// </summary>
public static class BattleMapTerrainCompatibilityExtensions
{
    extension(IBattleMap map)
    {
        /// <summary>
        /// Whether every terrain entry on every hex is included in <paramref name="supportedTerrains"/>.
        /// A null set means the biome is unrestricted and therefore supports the map.
        /// </summary>
        public bool SupportsTerrains(IReadOnlySet<MakaMekTerrains>? supportedTerrains)
        {
            if (supportedTerrains is null) return true;
            foreach (var hex in map.GetHexes())
            {
                foreach (var terrain in hex.GetTerrains())
                {
                    if (!supportedTerrains.Contains(terrain.Id)) return false;
                }
            }

            return true;
        }
    }
}
