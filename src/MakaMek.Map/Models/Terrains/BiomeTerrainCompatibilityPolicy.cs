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
        TryGetSupportedTerrains(biomeId, out _);

    /// <inheritdoc />
    public IReadOnlySet<MakaMekTerrains>? GetSupportedTerrains(string biomeId) =>
        TryGetSupportedTerrains(biomeId, out var supported) ? supported : null;

    /// <inheritdoc />
    public bool IsCompatible(string biomeId, IBattleMap map)
    {
        ArgumentNullException.ThrowIfNull(map);
        return !TryGetSupportedTerrains(biomeId, out var supported)
               || supported is null
               || IsCompatible(supported, map);
    }

    /// <inheritdoc />
    public bool IsCompatible(string biomeId, IReadOnlyList<HexData> hexData)
    {
        ArgumentNullException.ThrowIfNull(hexData);
        return !TryGetSupportedTerrains(biomeId, out var supported)
               || supported is null
               || IsCompatible(supported, hexData);
    }

    /// <inheritdoc />
    public string ResolveEffectiveBiome(string declaredBiome, IReadOnlyList<HexData> hexData)
    {
        if (string.IsNullOrWhiteSpace(declaredBiome)) return declaredBiome;
        if (!TryGetSupportedTerrains(declaredBiome, out var supported) ||
            supported is null ||
            IsCompatible(supported, hexData))
            return declaredBiome;

        return TryGetSupportedTerrains(BattleMapFactory.DefaultBiome, out var fallback) &&
               (fallback is null || IsCompatible(fallback, hexData))
            ? BattleMapFactory.DefaultBiome
            : declaredBiome;
    }

    /// <inheritdoc />
    public string ResolveEffectiveBiome(IBattleMap map)
    {
        ArgumentNullException.ThrowIfNull(map);
        if (!TryGetSupportedTerrains(map.Biome, out var supported) ||
            supported is null ||
            IsCompatible(supported, map))
            return map.Biome;

        return TryGetSupportedTerrains(BattleMapFactory.DefaultBiome, out var fallback) &&
               (fallback is null || IsCompatible(fallback, map))
            ? BattleMapFactory.DefaultBiome
            : map.Biome;
    }

    /// <inheritdoc />
    public void EnsureCompatibleTarget(IBattleMap source, string biomeId)
    {
        ArgumentNullException.ThrowIfNull(source);
        if (string.IsNullOrWhiteSpace(biomeId))
            throw new ArgumentException("Biome identifier must not be empty.", nameof(biomeId));

        var isKnown = TryGetSupportedTerrains(biomeId, out var supported);
        if (_lookup is not null && !isKnown)
            throw new ArgumentException($"Unknown biome '{biomeId}'.", nameof(biomeId));
        if (supported is not null && !IsCompatible(supported, source))
            throw new InvalidOperationException($"Biome '{biomeId}' does not support every terrain on the map.");
    }

    private bool TryGetSupportedTerrains(string biomeId, out IReadOnlySet<MakaMekTerrains>? supportedTerrains)
    {
        supportedTerrains = null;
        if (string.IsNullOrWhiteSpace(biomeId) || _lookup is null) return false;
        return _lookup.TryGetSupportedTerrains(biomeId, out supportedTerrains);
    }

    private static bool IsCompatible(IReadOnlySet<MakaMekTerrains> supported, IBattleMap map)
    {
        foreach (var hex in map.GetHexes())
        {
            foreach (var terrain in hex.GetTerrains())
            {
                if (!supported.Contains(terrain.Id)) return false;
            }
        }

        return true;
    }

    private static bool IsCompatible(IReadOnlySet<MakaMekTerrains> supported, IReadOnlyList<HexData> hexData)
    {
        foreach (var hex in hexData)
        {
            foreach (var terrain in hex.Terrains)
            {
                if (!supported.Contains(terrain.Type)) return false;
            }
        }

        return true;
    }
}
