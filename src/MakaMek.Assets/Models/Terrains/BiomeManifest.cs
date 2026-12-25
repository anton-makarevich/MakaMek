using System.Text.Json.Serialization;
using Sanet.MakaMek.Map.Models.Terrains;

namespace Sanet.MakaMek.Assets.Models.Terrains;

/// <summary>
/// Represents the manifest.json file inside an MMTX terrain package
/// </summary>
public class BiomeManifest
{
    /// <summary>
    /// Unique identifier for this terrain theme
    /// </summary>
    [JsonPropertyName("id")]
    public string Id { get; set; } = string.Empty;
    
    /// <summary>
    /// Human-readable name of the theme
    /// </summary>
    [JsonPropertyName("name")]
    public string Name { get; set; } = string.Empty;
    
    /// <summary>
    /// Version of the theme package (semver format)
    /// </summary>
    [JsonPropertyName("version")]
    public string Version { get; set; } = string.Empty;
    
    /// <summary>
    /// Minimum required MakaMek version to use this theme
    /// </summary>
    [JsonPropertyName("requiredMakaMekVersion")]
    public string? RequiredMakaMekVersion { get; set; }
    
    /// <summary>
    /// Description of the theme
    /// </summary>
    [JsonPropertyName("description")]
    public string? Description { get; set; }
    
    /// <summary>
    /// Author/creator of the theme
    /// </summary>
    [JsonPropertyName("author")]
    public string? Author { get; set; }

    /// <summary>
    /// Optional opaque #RRGGBB color for map labels and ordinary hex outlines.
    /// Absent, null or malformed values fall back to the themed white default.
    /// </summary>
    [JsonPropertyName("labelsColor")]
    [JsonConverter(typeof(LabelsColorJsonConverter))]
    public string? LabelsColor { get; set; }

    /// <summary>
    /// Optional preview palette used by map preview renderers. Missing or invalid entries fall back to defaults.
    /// </summary>
    [JsonPropertyName("previewColors")]
    [JsonConverter(typeof(BiomePreviewColorsJsonConverter))]
    public BiomePreviewColors? PreviewColors { get; set; }

    /// <summary>
    /// Optional set of terrain types this biome can represent. Null means the manifest omitted the
    /// declaration (legacy package, supporting every known terrain). A present declaration must
    /// include <see cref="MakaMekTerrains.Clear"/>, the default ground terrain every biome supports.
    /// </summary>
    [JsonPropertyName("supportedTerrains")]
    [JsonConverter(typeof(SupportedTerrainsJsonConverter))]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlySet<MakaMekTerrains>? SupportedTerrains { get; set; }
}
