using System.Text.Json;
using System.Text.Json.Serialization;

namespace Sanet.MakaMek.Assets.Models.Terrains;

internal sealed class HexColorJsonConverter : JsonConverter<string?>
{
    public override string? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType != JsonTokenType.String)
        {
            reader.Skip();
            return null;
        }

        var value = reader.GetString();
        return IsHexColor(value) ? value : null;
    }

    public override void Write(Utf8JsonWriter writer, string? value, JsonSerializerOptions options)
    {
        if (IsHexColor(value))
        {
            writer.WriteStringValue(value);
            return;
        }

        writer.WriteNullValue();
    }

    private static bool IsHexColor(string? value)
    {
        if (value is not { Length: 7 } || value[0] != '#') return false;
        for (var i = 1; i < value.Length; i++)
        {
            var c = value[i];
            var isHex = c is >= '0' and <= '9' or >= 'a' and <= 'f' or >= 'A' and <= 'F';
            if (!isHex) return false;
        }
        return true;
    }
}
