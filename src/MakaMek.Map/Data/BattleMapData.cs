using System.Text.Json.Serialization;

namespace Sanet.MakaMek.Map.Data;

/// <summary>
/// Data transfer object for serializing/deserializing a battle map,
/// including map-level properties like biome and the collection of hex data.
/// </summary>
public sealed class BattleMapData
{
    public const string DefaultSource = "custom";

    /// <summary>
    /// The biome identifier for the entire map (e.g., "makamek.biomes.grasslands")
    /// </summary>
    public string Biome { get; init; } = "makamek.biomes.grasslands";

    public string Source
    {
        get;
        init => field = NormalizeSource(value);
    } = DefaultSource;

    /// <summary>
    /// The hex data for all hexes on the map
    /// </summary>
    public required List<HexData> HexData { get; init; }

    /// <summary>
    /// Optional MegaMek-style right-edge join column (board column 16) used for map tiling.
    /// Not part of the active map.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public List<HexData>? JoinColumn { get; init; }

    public static string NormalizeSource(string? source) =>
        string.IsNullOrWhiteSpace(source) ? DefaultSource : source.Trim();
}

