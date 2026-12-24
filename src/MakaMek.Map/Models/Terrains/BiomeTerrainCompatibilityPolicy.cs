using Sanet.MakaMek.Map.Data;
using Sanet.MakaMek.Map.Factories;

namespace Sanet.MakaMek.Map.Models.Terrains;

/// <summary>
/// Map-owned terrain coverage policy backed exclusively by already loaded biome manifests.
/// No biome is assumed to be available or restricted by default.
/// </summary>
public sealed class BiomeTerrainCompatibilityPolicy : IBiomeTerrainCompatibilityPolicy
{
    private readonly IBiomeTerrainSupportLookup? _lookup;

    /// <summary>
    /// Creates the compatibility policy with an optional lookup into already loaded biome manifests.
    /// </summary>
    public BiomeTerrainCompatibilityPolicy(IBiomeTerrainSupportLookup? lookup = null)
    {
        _lookup = lookup;
    }

    /// <inheritdoc />
    public bool IsKnownBiome(string biomeId) =>
        !string.IsNullOrWhiteSpace(biomeId)
        && _lookup is not null
        && _lookup.TryGetSupportedTerrains(biomeId, out _);

    /// <inheritdoc />
    public IReadOnlySet<MakaMekTerrains>? GetSupportedTerrains(string biomeId)
    {
        if (string.IsNullOrWhiteSpace(biomeId)) return null;
        if (_lookup is not null && _lookup.TryGetSupportedTerrains(biomeId, out var supported))
            return supported;

        return null;
    }

    /// <inheritdoc />
    public bool IsCompatible(string biomeId, IBattleMap map)
    {
        ArgumentNullException.ThrowIfNull(map);
        var supported = GetSupportedTerrains(biomeId);
        if (supported is null) return true;

        foreach (var hex in map.GetHexes())
        {
            foreach (var terrain in hex.GetTerrains())
            {
                if (!supported.Contains(terrain.Id)) return false;
            }
        }

        return true;
    }

    /// <inheritdoc />
    public bool IsCompatible(string biomeId, IReadOnlyList<HexData> hexData)
    {
        ArgumentNullException.ThrowIfNull(hexData);
        var supported = GetSupportedTerrains(biomeId);
        if (supported is null) return true;

        foreach (var hex in hexData)
        {
            foreach (var terrain in hex.Terrains)
            {
                if (!supported.Contains(terrain.Type)) return false;
            }
        }

        return true;
    }

    /// <inheritdoc />
    public string ResolveEffectiveBiome(string declaredBiome, IReadOnlyList<HexData> hexData)
    {
        if (string.IsNullOrWhiteSpace(declaredBiome)) return declaredBiome;
        if (!IsKnownBiome(declaredBiome) || IsCompatible(declaredBiome, hexData))
            return declaredBiome;

        return IsKnownBiome(BattleMapFactory.DefaultBiome)
            ? BattleMapFactory.DefaultBiome
            : declaredBiome;
    }

    /// <inheritdoc />
    public string ResolveEffectiveBiome(IBattleMap map)
    {
        ArgumentNullException.ThrowIfNull(map);
        if (!IsKnownBiome(map.Biome) || IsCompatible(map.Biome, map))
            return map.Biome;

        return IsKnownBiome(BattleMapFactory.DefaultBiome)
            ? BattleMapFactory.DefaultBiome
            : map.Biome;
    }

    /// <inheritdoc />
    public void EnsureCompatibleTarget(IBattleMap source, string biomeId)
    {
        ArgumentNullException.ThrowIfNull(source);
        if (!IsKnownBiome(biomeId))
            throw new ArgumentException($"Unknown biome '{biomeId}'.", nameof(biomeId));
        if (!IsCompatible(biomeId, source))
            throw new InvalidOperationException($"Biome '{biomeId}' does not support every terrain on the map.");
    }
}
