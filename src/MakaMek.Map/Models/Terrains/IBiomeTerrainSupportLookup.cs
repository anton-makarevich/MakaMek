namespace Sanet.MakaMek.Map.Models.Terrains;

/// <summary>
/// Synchronous lookup for terrain support declared by already loaded biomes.
/// Implementations read the currently published snapshot without starting asset loading,
/// so synchronous command handlers and map factories can consult it safely.
/// </summary>
public interface IBiomeTerrainSupportLookup
{
    /// <summary>
    /// Looks up the terrain support declared by an already loaded biome.
    /// </summary>
    /// <param name="biomeId">The biome identifier to look up.</param>
    /// <param name="supportedTerrains">
    /// The declared terrain set, or <c>null</c> when the loaded manifest omitted the declaration
    /// (legacy packages support every known terrain).
    /// </param>
    /// <returns><c>true</c> when the biome is loaded; otherwise <c>false</c>.</returns>
    bool TryGetSupportedTerrains(string biomeId, out IReadOnlySet<MakaMekTerrains>? supportedTerrains);
}
