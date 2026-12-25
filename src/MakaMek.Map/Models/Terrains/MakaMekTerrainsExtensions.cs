namespace Sanet.MakaMek.Map.Models.Terrains;

/// <summary>
/// Canonical manifest identifiers and terrain-set helpers for <see cref="MakaMekTerrains"/>.
/// </summary>
public static class MakaMekTerrainsExtensions
{
    private static readonly IReadOnlyDictionary<MakaMekTerrains, string> TerrainIds =
        new Dictionary<MakaMekTerrains, string>
        {
            [MakaMekTerrains.Clear] = "clear",
            [MakaMekTerrains.LightWoods] = "lightwoods",
            [MakaMekTerrains.HeavyWoods] = "heavywoods",
            [MakaMekTerrains.Rough] = "rough",
            [MakaMekTerrains.Water] = "water",
            [MakaMekTerrains.Road] = "road",
            [MakaMekTerrains.Pavement] = "pavement",
            [MakaMekTerrains.Bridge] = "bridge",
            [MakaMekTerrains.Rubble] = "rubble"
        };

    private static readonly Dictionary<string, MakaMekTerrains> TerrainsById =
        TerrainIds.ToDictionary(pair => pair.Value, pair => pair.Key, StringComparer.Ordinal);

    /// <summary>
    /// All terrain types a biome manifest can declare support for.
    /// </summary>
    public static IReadOnlySet<MakaMekTerrains> AllTerrains { get; } =
        TerrainIds.Keys.ToHashSet();

    extension(MakaMekTerrains terrain)
    {
        /// <summary>
        /// The canonical lowercase identifier used in biome manifests and asset names.
        /// </summary>
        public string ToTerrainId() => TerrainIds[terrain];
    }

    /// <summary>
    /// Parses a canonical lowercase terrain identifier.
    /// </summary>
    public static bool TryParseTerrainId(string? terrainId, out MakaMekTerrains terrain)
    {
        if (terrainId is null)
        {
            terrain = default;
            return false;
        }

        return TerrainsById.TryGetValue(terrainId, out terrain);
    }
}
