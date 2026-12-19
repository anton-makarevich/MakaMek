using System.Text.Json;
using System.Text.Json.Serialization;

namespace Sanet.MakaMek.Assets.Models.Terrains;

internal sealed class BiomePreviewColorsJsonConverter : JsonConverter<BiomePreviewColors?>
{
    public override BiomePreviewColors? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType == JsonTokenType.Null)
        {
            return null;
        }

        if (reader.TokenType != JsonTokenType.StartObject)
        {
            reader.Skip();
            return null;
        }

        using var doc = JsonDocument.ParseValue(ref reader);
        try
        {
            return doc.RootElement.Deserialize<BiomePreviewColors>(CreateOptions(options));
        }
        catch (JsonException)
        {
            return null;
        }
    }

    public override void Write(Utf8JsonWriter writer, BiomePreviewColors? value, JsonSerializerOptions options)
    {
        if (value == null)
        {
            writer.WriteNullValue();
            return;
        }

        JsonSerializer.Serialize(writer, value, CreateOptions(options));
    }

    private static JsonSerializerOptions CreateOptions(JsonSerializerOptions options)
    {
        var copy = new JsonSerializerOptions(options);
        for (var i = copy.Converters.Count - 1; i >= 0; i--)
        {
            if (copy.Converters[i] is BiomePreviewColorsJsonConverter)
            {
                copy.Converters.RemoveAt(i);
            }
        }
        return copy;
    }
}
