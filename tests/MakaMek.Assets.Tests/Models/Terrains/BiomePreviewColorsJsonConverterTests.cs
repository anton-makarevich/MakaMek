using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Sanet.MakaMek.Assets.Models.Terrains;
using Shouldly;

namespace Sanet.MakaMek.Assets.Tests.Models.Terrains;

public class BiomePreviewColorsJsonConverterTests
{
    private readonly JsonSerializerOptions _options = new()
    {
        Converters = { new BiomePreviewColorsJsonConverter() }
    };

    [Fact]
    public void Read_WhenTokenIsNull_ShouldReturnNull()
    {
        const string json = "null";

        var result = JsonSerializer.Deserialize<BiomePreviewColors?>(json, _options);

        result.ShouldBeNull();
    }

    [Fact]
    public void Read_WhenTokenIsNull_UsingDirectConverter_ShouldReturnNull()
    {
        const string json = "null";
        var reader = new Utf8JsonReader(Encoding.UTF8.GetBytes(json));
        reader.Read().ShouldBeTrue();

        var converter = new BiomePreviewColorsJsonConverter();
        var result = converter.Read(ref reader, typeof(BiomePreviewColors), new JsonSerializerOptions());

        result.ShouldBeNull();
    }

    [Fact]
    public void Read_WhenTokenIsNotObject_ShouldSkipValueAndReturnNull()
    {
        const string json = "[1,2]";
        var reader = new Utf8JsonReader(Encoding.UTF8.GetBytes(json));
        reader.Read().ShouldBeTrue(); // StartArray

        var converter = new BiomePreviewColorsJsonConverter();
        var result = converter.Read(ref reader, typeof(BiomePreviewColors), new JsonSerializerOptions());

        result.ShouldBeNull();
        reader.TokenType.ShouldBe(JsonTokenType.EndArray);
    }

    [Fact]
    public void Read_WhenObjectContainsInvalidColor_ShouldIgnoreInvalidValueAndKeepValidOnes()
    {
        const string json = """
                             {
                               "clear": "#AABBCC",
                               "lightWoods": "bad",
                               "water": 123,
                               "road": "#112233"
                             }
                             """;

        var result = JsonSerializer.Deserialize<BiomePreviewColors?>(json, _options);

        result.ShouldNotBeNull();
        result.Clear.ShouldBe("#AABBCC");
        result.LightWoods.ShouldBeNull();
        result.Water.ShouldBeNull();
        result.Road.ShouldBe("#112233");
    }

    [Fact]
    public void Read_WhenObjectHasUnknownProperties_ShouldDeserializeKnownProperties()
    {
        const string json = """
                             {
                               "clear": "#010203",
                               "unknown": "value",
                               "elevationBelow": "#445566"
                             }
                             """;

        var result = JsonSerializer.Deserialize<BiomePreviewColors?>(json, _options);

        result.ShouldNotBeNull();
        result.Clear.ShouldBe("#010203");
        result.ElevationBelow.ShouldBe("#445566");
    }

    [Fact]
    public void Read_WhenObjectContainsDisallowedUnknownProperty_ShouldReturnNull()
    {
        var options = new JsonSerializerOptions
        {
            UnmappedMemberHandling = System.Text.Json.Serialization.JsonUnmappedMemberHandling.Disallow,
            Converters = { new BiomePreviewColorsJsonConverter() }
        };
        const string json = """
                             {
                               "clear": "#AABBCC",
                               "unknown": "value"
                             }
                             """;

        var result = JsonSerializer.Deserialize<BiomePreviewColors?>(json, options);

        result.ShouldBeNull();
    }

    [Fact]
    public void Write_WhenValueIsNull_ShouldWriteNull()
    {
        var converter = new BiomePreviewColorsJsonConverter();
        using var stream = new MemoryStream();
        using var writer = new Utf8JsonWriter(stream);

        converter.Write(writer, null, new JsonSerializerOptions());
        writer.Flush();

        Encoding.UTF8.GetString(stream.ToArray()).ShouldBe("null");
    }

    [Fact]
    public void Write_WhenValueHasColors_ShouldWriteObjectWithNormalizedInvalidValuesAsNull()
    {
        var value = new BiomePreviewColors
        {
            Clear = "#AABBCC",
            LightWoods = "bad",
            Road = "#112233"
        };

        var json = JsonSerializer.Serialize(value, _options);

        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        root.GetProperty("clear").GetString().ShouldBe("#AABBCC");
        root.GetProperty("lightWoods").ValueKind.ShouldBe(JsonValueKind.Null);
        root.GetProperty("road").GetString().ShouldBe("#112233");
        root.GetProperty("water").ValueKind.ShouldBe(JsonValueKind.Null);
    }

    [Fact]
    public void Read_WhenOptionsContainOtherConverters_DeserializesWithoutRecursing()
    {
        var options = new JsonSerializerOptions
        {
            Converters = { new BiomePreviewColorsJsonConverter(), new JsonStringEnumConverter() }
        };
        const string json = """
                             {
                               "clear": "#AABBCC",
                               "road": "#112233"
                             }
                             """;

        var result = JsonSerializer.Deserialize<BiomePreviewColors?>(json, options);

        result.ShouldNotBeNull();
        result.Clear.ShouldBe("#AABBCC");
        result.Road.ShouldBe("#112233");
    }
}
