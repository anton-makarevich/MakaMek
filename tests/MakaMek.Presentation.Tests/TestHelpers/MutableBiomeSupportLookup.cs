using Sanet.MakaMek.Map.Models.Terrains;

namespace Sanet.MakaMek.Presentation.Tests.TestHelpers;

/// <summary>
/// Test lookup mirroring the terrain cache snapshot: tests explicitly add the biomes they load.
/// </summary>
public sealed class MutableBiomeSupportLookup : IBiomeTerrainSupportLookup
{
    private readonly Dictionary<string, IReadOnlySet<MakaMekTerrains>?> _entries = new(StringComparer.Ordinal);

    public void Clear() => _entries.Clear();

    public void Set(string biomeId, IReadOnlySet<MakaMekTerrains>? supportedTerrains) =>
        _entries[biomeId] = supportedTerrains;

    public bool TryGetSupportedTerrains(
        string biomeId,
        out IReadOnlySet<MakaMekTerrains>? supportedTerrains) =>
        _entries.TryGetValue(biomeId, out supportedTerrains);
}
