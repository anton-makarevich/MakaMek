using System.Text.Json;
using System.Text.Json.Serialization;

namespace Sanet.MakaMek.Assets.Models.Terrains;

/// <summary>
/// Reads an optional manifest string field without failing deserialization when a package supplies
/// a non-string value; such values fall back to null so the renderer can use its default styling.
/// </summary>
internal sealed class LabelsColorJsonConverter : JsonConverter<string?>
{
    public override string? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType == JsonTokenType.String)
        {
            return reader.GetString();
        }

        reader.Skip();
        return null;
    }

    public override void Write(Utf8JsonWriter writer, string? value, JsonSerializerOptions options)
    {
        if (value is null)
        {
            writer.WriteNullValue();
            return;
        }

        writer.WriteStringValue(value);
    }
}
