using System.Text;
using System.Text.Json;
using Sanet.MakaMek.Assets.Models.Terrains;
using Shouldly;

namespace Sanet.MakaMek.Assets.Tests.Models.Terrains;

public class LabelsColorJsonConverterTests
{
    private readonly JsonSerializerOptions _options = new()
    {
        Converters = { new LabelsColorJsonConverter() }
    };

    [Fact]
    public void Write_WhenValueIsNull_ShouldWriteJsonNull()
    {
        string? value = null;

        var json = JsonSerializer.Serialize(value, _options);

        json.ShouldBe("null");
    }

    [Fact]
    public void Write_WhenValueIsString_ShouldWriteJsonString()
    {
        const string value = "#123ABC";

        var json = JsonSerializer.Serialize(value, _options);

        json.ShouldBe("\"#123ABC\"");
    }

    [Fact]
    public void Write_WhenValueIsNullViaUtf8JsonWriter_ShouldWriteNullToken()
    {
        var converter = new LabelsColorJsonConverter();
        using var stream = new MemoryStream();
        using var writer = new Utf8JsonWriter(stream);

        converter.Write(writer, null, _options);
        writer.Flush();

        var json = Encoding.UTF8.GetString(stream.ToArray());

        json.ShouldBe("null");
    }
}
