using System.Text.Json.Serialization;

namespace Sanet.MakaMek.Assets.Models.Terrains;

public class BiomePreviewColors
{
    [JsonPropertyName("clear")]
    [JsonConverter(typeof(HexColorJsonConverter))]
    public string? Clear { get; set; }

    [JsonPropertyName("lightWoods")]
    [JsonConverter(typeof(HexColorJsonConverter))]
    public string? LightWoods { get; set; }

    [JsonPropertyName("heavyWoods")]
    [JsonConverter(typeof(HexColorJsonConverter))]
    public string? HeavyWoods { get; set; }

    [JsonPropertyName("rough")]
    [JsonConverter(typeof(HexColorJsonConverter))]
    public string? Rough { get; set; }

    [JsonPropertyName("water")]
    [JsonConverter(typeof(HexColorJsonConverter))]
    public string? Water { get; set; }

    [JsonPropertyName("road")]
    [JsonConverter(typeof(HexColorJsonConverter))]
    public string? Road { get; set; }

    [JsonPropertyName("rubble")]
    [JsonConverter(typeof(HexColorJsonConverter))]
    public string? Rubble { get; set; }

    [JsonPropertyName("background")]
    [JsonConverter(typeof(HexColorJsonConverter))]
    public string? Background { get; set; }

    [JsonPropertyName("elevationAbove")]
    [JsonConverter(typeof(HexColorJsonConverter))]
    public string? ElevationAbove { get; set; }

    [JsonPropertyName("elevationBelow")]
    [JsonConverter(typeof(HexColorJsonConverter))]
    public string? ElevationBelow { get; set; }
}
