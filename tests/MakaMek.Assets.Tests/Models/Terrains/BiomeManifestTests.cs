using System.Text.Json;
using Sanet.MakaMek.Assets.Models.Terrains;
using Sanet.MakaMek.Map.Models.Terrains;
using Shouldly;

namespace Sanet.MakaMek.Assets.Tests.Models.Terrains;

public class BiomeManifestTests
{
    [Fact]
    public void Deserialize_WhenPreviewColorsAndLabelsColorProvided_ShouldPopulateProperties()
    {
        const string json = """
                             {
                               "id": "makamek.biomes.test",
                               "name": "Test",
                               "version": "1.0.0",
                               "labelsColor": "#A1B2C3",
                               "previewColors": {
                                 "clear": "#010101",
                                 "lightWoods": "#020202",
                                 "heavyWoods": "#030303",
                                 "rough": "#040404",
                                 "water": "#050505",
                                 "road": "#060606",
                                 "rubble": "#070707",
                                 "background": "#080808",
                                 "elevationAbove": "#090909",
                                 "elevationBelow": "#0A0B0C"
                               }
                             }
                             """;

        var manifest = JsonSerializer.Deserialize<BiomeManifest>(json);

        manifest.ShouldNotBeNull();
        manifest.LabelsColor.ShouldBe("#A1B2C3");
        manifest.PreviewColors.ShouldNotBeNull();
        manifest.PreviewColors.Clear.ShouldBe("#010101");
        manifest.PreviewColors.LightWoods.ShouldBe("#020202");
        manifest.PreviewColors.HeavyWoods.ShouldBe("#030303");
        manifest.PreviewColors.Rough.ShouldBe("#040404");
        manifest.PreviewColors.Water.ShouldBe("#050505");
        manifest.PreviewColors.Road.ShouldBe("#060606");
        manifest.PreviewColors.Rubble.ShouldBe("#070707");
        manifest.PreviewColors.Background.ShouldBe("#080808");
        manifest.PreviewColors.ElevationAbove.ShouldBe("#090909");
        manifest.PreviewColors.ElevationBelow.ShouldBe("#0A0B0C");
    }

    [Fact]
    public void Deserialize_WhenPreviewColorsMalformed_ShouldFallbackPreviewColorsToNull()
    {
        const string json = """
                             {
                               "id": "makamek.biomes.test",
                               "name": "Test",
                               "version": "1.0.0",
                               "previewColors": "not-an-object"
                             }
                             """;

        var manifest = JsonSerializer.Deserialize<BiomeManifest>(json);

        manifest.ShouldNotBeNull();
        manifest.PreviewColors.ShouldBeNull();
    }

    [Fact]
    public void Deserialize_WhenSupportedTerrainsProvided_ShouldPopulateTypedSet()
    {
        const string json = """
                             {
                               "id": "makamek.biomes.test",
                               "name": "Test",
                               "version": "1.0.0",
                               "supportedTerrains": ["clear", "rough"]
                             }
                             """;

        var manifest = JsonSerializer.Deserialize<BiomeManifest>(json);

        manifest.ShouldNotBeNull();
        manifest.SupportedTerrains.ShouldNotBeNull();
        manifest.SupportedTerrains.ShouldBe(
            [MakaMekTerrains.Clear, MakaMekTerrains.Rough],
            ignoreOrder: true);
    }

    [Fact]
    public void Deserialize_WhenSupportedTerrainsOmitted_ShouldStayNull()
    {
        const string json = """
                             {
                               "id": "makamek.biomes.test",
                               "name": "Test",
                               "version": "1.0.0"
                             }
                             """;

        var manifest = JsonSerializer.Deserialize<BiomeManifest>(json);

        manifest.ShouldNotBeNull();
        manifest.SupportedTerrains.ShouldBeNull();
    }

    [Theory]
    [InlineData("null")]
    [InlineData("[]")]
    [InlineData("\"clear\"")]
    [InlineData("[1]")]
    [InlineData("[null]")]
    [InlineData("[\"clear\", \"clear\"]")]
    [InlineData("[\"unknown\"]")]
    [InlineData("[\"Clear\"]")]
    [InlineData("[\"rough\", 3]")]
    public void Deserialize_WhenSupportedTerrainsMalformed_ShouldThrow(string value)
    {
        var json = $$"""
                      {
                        "id": "makamek.biomes.test",
                        "name": "Test",
                        "version": "1.0.0",
                        "supportedTerrains": {{value}}
                      }
                      """;

        Should.Throw<JsonException>(() => JsonSerializer.Deserialize<BiomeManifest>(json));
    }

    [Fact]
    public void Deserialize_WhenSupportedTerrainsArrayIsNotTerminated_ShouldThrow()
    {
        const string json = """
                             {
                               "id": "makamek.biomes.test",
                               "name": "Test",
                               "version": "1.0.0",
                               "supportedTerrains": ["clear"
                             """;

        Should.Throw<JsonException>(() => JsonSerializer.Deserialize<BiomeManifest>(json));
    }

    [Fact]
    public void Serialize_WhenSupportedTerrainsIsNull_ShouldOmitProperty()
    {
        var manifest = new BiomeManifest
        {
            Id = "makamek.biomes.test",
            Name = "Test",
            Version = "1.0.0",
            SupportedTerrains = null
        };

        var json = JsonSerializer.Serialize(manifest);

        using var document = JsonDocument.Parse(json);
        document.RootElement.TryGetProperty("supportedTerrains", out _).ShouldBeFalse();
        JsonSerializer.Deserialize<BiomeManifest>(json).ShouldNotBeNull()
            .SupportedTerrains.ShouldBeNull();
    }

    [Fact]
    public void Serialize_WhenSupportedTerrainsProvided_ShouldWriteCanonicalSortedIdentifiers()
    {
        var manifest = new BiomeManifest
        {
            Id = "makamek.biomes.test",
            Name = "Test",
            Version = "1.0.0",
            SupportedTerrains = new HashSet<MakaMekTerrains>
            {
                MakaMekTerrains.Rough,
                MakaMekTerrains.Clear,
                MakaMekTerrains.Water
            }
        };

        var json = JsonSerializer.Serialize(manifest);

        using var document = JsonDocument.Parse(json);
        var supportedTerrains = document.RootElement.GetProperty("supportedTerrains");
        supportedTerrains.ValueKind.ShouldBe(JsonValueKind.Array);
        supportedTerrains.EnumerateArray().Select(e => e.GetString()).ToArray()
            .ShouldBe(["clear", "rough", "water"]);
    }
}
