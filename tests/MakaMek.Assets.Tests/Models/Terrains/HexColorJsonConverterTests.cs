using System.Text;
using System.Text.Json;
using Sanet.MakaMek.Assets.Models.Terrains;
using Shouldly;

namespace Sanet.MakaMek.Assets.Tests.Models.Terrains;

public class HexColorJsonConverterTests
{
    private readonly JsonSerializerOptions _options = new();

    [Fact]
    public void Read_WhenTokenIsValidHexColor_ShouldReturnValue()
    {
        const string json = "\"#1aB2c3\"";

        var result = JsonSerializer.Deserialize<string?>(json, CreateOptions());

        result.ShouldBe("#1aB2c3");
    }

    [Theory]
    [InlineData("\"not-a-color\"")]
    [InlineData("\"#12345\"")]
    [InlineData("\"#1234567\"")]
    [InlineData("\"1234567\"")]
    [InlineData("\"#GGGGGG\"")]
    public void Read_WhenTokenIsInvalidHexColorString_ShouldReturnNull(string json)
    {
        var result = JsonSerializer.Deserialize<string?>(json, CreateOptions());

        result.ShouldBeNull();
    }

    [Fact]
    public void Read_WhenTokenIsNotString_ShouldSkipValueAndReturnNull()
    {
        const string json = "{\"color\":123,\"next\":\"ok\"}";
        var reader = new Utf8JsonReader(Encoding.UTF8.GetBytes(json));

        reader.Read().ShouldBeTrue(); // StartObject
        reader.Read().ShouldBeTrue(); // PropertyName "color"
        reader.Read().ShouldBeTrue(); // Number 123

        var converter = new HexColorJsonConverter();
        var result = converter.Read(ref reader, typeof(string), _options);

        result.ShouldBeNull();
        reader.TokenType.ShouldBe(JsonTokenType.Number);
        reader.Read().ShouldBeTrue(); // PropertyName "next"
        reader.GetString().ShouldBe("next");
    }

    [Fact]
    public void Write_WhenValueIsValidHexColor_ShouldWriteString()
    {
        var converter = new HexColorJsonConverter();
        using var stream = new MemoryStream();
        using var writer = new Utf8JsonWriter(stream);

        converter.Write(writer, "#ABCDEF", _options);
        writer.Flush();

        Encoding.UTF8.GetString(stream.ToArray()).ShouldBe("\"#ABCDEF\"");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("invalid")]
    [InlineData("#12")]
    public void Write_WhenValueIsInvalid_ShouldWriteNull(string? value)
    {
        var converter = new HexColorJsonConverter();
        using var stream = new MemoryStream();
        using var writer = new Utf8JsonWriter(stream);

        converter.Write(writer, value, _options);
        writer.Flush();

        Encoding.UTF8.GetString(stream.ToArray()).ShouldBe("null");
    }

    private static JsonSerializerOptions CreateOptions() => new()
    {
        Converters = { new HexColorJsonConverter() }
    };
}
