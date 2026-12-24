using Sanet.MakaMek.Map.Data;

namespace Sanet.MakaMek.Map.Models.Terrains;

/// <summary>
/// Map-owned terrain coverage policy with built-in support for the shipped Desert and Moon biomes
/// and optional lookup into already loaded custom manifests.
/// </summary>
public sealed class BiomeTerrainCompatibilityPolicy : IBiomeTerrainCompatibilityPolicy
{
    private static readonly HashSet<string> BuiltInBiomeIds =
    [
        BiomeIds.Grasslands,
        BiomeIds.Snow,
        BiomeIds.Desert,
        BiomeIds.Moon
    ];

    private static readonly IReadOnlySet<MakaMekTerrains> DesertAndMoonTerrains =
        new HashSet<MakaMekTerrains> { MakaMekTerrains.Clear, MakaMekTerrains.Rough };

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
        && (BuiltInBiomeIds.Contains(biomeId)
            || (_lookup is not null && _lookup.TryGetSupportedTerrains(biomeId, out _)));

    /// <inheritdoc />
    public IReadOnlySet<MakaMekTerrains>? GetSupportedTerrains(string biomeId)
    {
        if (string.IsNullOrWhiteSpace(biomeId)) return null;
        if (biomeId == BiomeIds.Grasslands) return null;
        if (_lookup is not null && _lookup.TryGetSupportedTerrains(biomeId, out var supported))
            return supported;
        if (biomeId is BiomeIds.Desert or BiomeIds.Moon) return DesertAndMoonTerrains;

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
        if (IsKnownBiome(declaredBiome) && !IsCompatible(declaredBiome, hexData))
            return BiomeIds.Grasslands;

        return string.IsNullOrWhiteSpace(declaredBiome) ? BiomeIds.Grasslands : declaredBiome;
    }

    /// <inheritdoc />
    public string ResolveEffectiveBiome(IBattleMap map)
    {
        ArgumentNullException.ThrowIfNull(map);
        return IsKnownBiome(map.Biome) && !IsCompatible(map.Biome, map)
            ? BiomeIds.Grasslands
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
