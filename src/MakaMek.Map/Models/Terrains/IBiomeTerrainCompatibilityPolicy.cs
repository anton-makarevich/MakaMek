using Sanet.MakaMek.Map.Data;

namespace Sanet.MakaMek.Map.Models.Terrains;

/// <summary>
/// Single compatibility rule for biome terrain coverage, used by map creation, hosting and UI filtering.
/// </summary>
public interface IBiomeTerrainCompatibilityPolicy
{
    /// <summary>
    /// Whether the biome identifier is known to the policy (built-in or loaded).
    /// </summary>
    bool IsKnownBiome(string biomeId);

    /// <summary>
    /// The terrains the biome supports, or <c>null</c> when the biome is unrestricted/universal.
    /// </summary>
    IReadOnlySet<MakaMekTerrains>? GetSupportedTerrains(string biomeId);

    /// <summary>
    /// Whether every terrain on every hex of <paramref name="map"/> is supported by <paramref name="biomeId"/>.
    /// </summary>
    bool IsCompatible(string biomeId, IBattleMap map);

    /// <summary>
    /// Whether every terrain entry in <paramref name="hexData"/> is supported by <paramref name="biomeId"/>.
    /// </summary>
    bool IsCompatible(string biomeId, IReadOnlyList<HexData> hexData);

    /// <summary>
    /// Normalizes an incompatible declared biome on a map to the universal Grasslands fallback.
    /// Unknown declared biomes are preserved.
    /// </summary>
    string ResolveEffectiveBiome(string declaredBiome, IReadOnlyList<HexData> hexData);

    /// <summary>
    /// Resolves the effective biome for an assembled map.
    /// </summary>
    string ResolveEffectiveBiome(IBattleMap map);

    /// <summary>
    /// Validates an explicit target biome for a map and throws before any copy is made.
    /// </summary>
    void EnsureCompatibleTarget(IBattleMap source, string biomeId);
}
