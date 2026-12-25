using System.Text.Json;
using Sanet.MakaMek.Assets.Models.Terrains;
using Sanet.MakaMek.Map.Models.Terrains;
using Shouldly;

namespace Sanet.MakaMek.Assets.Tests.Models.Terrains;

public class SupportedTerrainsJsonConverterTests
{
    [Fact]
    public void Read_WhenArrayIsNotTerminated_ShouldThrow()
    {
        // Arrange: a JSON buffer that ends mid-array with isFinalBlock=false so Utf8JsonReader.Read()
        // returns false (needs more data) rather than throwing on incomplete JSON.
        var json = "{\"supportedTerrains\":[\"clear\""u8.ToArray();
        var reader = new Utf8JsonReader(json, isFinalBlock: false, state: default);
        while (reader.TokenType != JsonTokenType.StartArray)
        {
            reader.Read();
        }

        var converter = new SupportedTerrainsJsonConverter();
        var options = new JsonSerializerOptions();

        // Act
        JsonException? exception = null;
        try
        {
            converter.Read(ref reader, typeof(IReadOnlySet<MakaMekTerrains>), options);
        }
        catch (JsonException ex)
        {
            exception = ex;
        }

        // Assert
        exception.ShouldNotBeNull();
        exception.Message.ShouldBe("supportedTerrains array is not terminated");
    }

    [Fact]
    public void Write_WhenValueIsNull_ShouldWriteNull()
    {
        var options = new JsonSerializerOptions();
        options.Converters.Add(new SupportedTerrainsJsonConverter());

        var json = JsonSerializer.Serialize<IReadOnlySet<MakaMekTerrains>?>(null, options);

        json.ShouldBe("null");
    }
}
