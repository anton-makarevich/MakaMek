using System.Text.Json;
using System.Text.Json.Serialization;
using Sanet.MakaMek.Map.Models.Terrains;

namespace Sanet.MakaMek.Assets.Models.Terrains;

/// <summary>
/// Parses the optional <c>supportedTerrains</c> manifest field as a read-only set of terrain types.
/// An omitted field stays null; a present field must be a non-empty array of unique canonical
/// lowercase identifiers.
/// </summary>
internal sealed class SupportedTerrainsJsonConverter : JsonConverter<IReadOnlySet<MakaMekTerrains>?>
{
    public override bool HandleNull => true;

    public override IReadOnlySet<MakaMekTerrains>? Read(
        ref Utf8JsonReader reader,
        Type typeToConvert,
        JsonSerializerOptions options)
    {
        if (reader.TokenType == JsonTokenType.Null)
            throw new JsonException("supportedTerrains must not be null");

        if (reader.TokenType != JsonTokenType.StartArray)
            throw new JsonException("supportedTerrains must be an array of canonical terrain identifiers");

        var terrains = new HashSet<MakaMekTerrains>();
        while (reader.Read())
        {
            if (reader.TokenType == JsonTokenType.EndArray)
            {
                if (terrains.Count == 0)
                    throw new JsonException("supportedTerrains must not be empty");
                return terrains;
            }

            if (reader.TokenType != JsonTokenType.String)
                throw new JsonException("supportedTerrains entries must be strings");

            var identifier = reader.GetString();
            if (!MakaMekTerrainsExtensions.TryParseTerrainId(identifier, out var terrain))
                throw new JsonException($"supportedTerrains contains unknown terrain identifier '{identifier}'");

            if (!terrains.Add(terrain))
                throw new JsonException($"supportedTerrains contains duplicate terrain identifier '{identifier}'");
        }

        throw new JsonException("supportedTerrains array is not terminated");
    }

    public override void Write(
        Utf8JsonWriter writer,
        IReadOnlySet<MakaMekTerrains>? value,
        JsonSerializerOptions options)
    {
        if (value is null)
        {
            writer.WriteNullValue();
            return;
        }

        writer.WriteStartArray();
        foreach (var terrain in value.OrderBy(terrain => terrain))
        {
            writer.WriteStringValue(terrain.ToTerrainId());
        }
        writer.WriteEndArray();
    }
}
