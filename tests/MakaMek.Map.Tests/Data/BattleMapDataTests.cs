using System.Text.Json;
using Sanet.MakaMek.Map.Data;
using Sanet.MakaMek.Map.Models.Terrains;
using Shouldly;

namespace Sanet.MakaMek.Map.Tests.Data;

public class BattleMapDataTests
{
    private static List<HexData> SingleHex => [
        new HexData
        {
            Coordinates = new HexCoordinateData(1, 1),
            Terrains = [new TerrainData { Type = MakaMekTerrains.Clear }]
        }
    ];

    [Fact]
    public void Source_DefaultsToCustom()
    {
        var sut = new BattleMapData { HexData = SingleHex };

        sut.Source.ShouldBe("custom");
        sut.JoinColumn.ShouldBeNull();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Source_NormalizesBlankToCustom(string? source)
    {
        var sut = new BattleMapData { Source = source!, HexData = SingleHex };

        sut.Source.ShouldBe("custom");
    }

    [Fact]
    public void Source_TrimsValue()
    {
        var sut = new BattleMapData { Source = "  Map Set 2  ", HexData = SingleHex };

        sut.Source.ShouldBe("Map Set 2");
    }

    [Fact]
    public void Deserialize_WithoutSourceAndJoinColumn_UsesDefaults()
    {
        const string json = """
                            {
                              "Biome": "makamek.biomes.grasslands",
                              "HexData": [
                                {
                                  "Coordinates": { "Q": 1, "R": 1 },
                                  "Terrains": [{ "Type": 0 }],
                                  "Level": 0
                                }
                              ]
                            }
                            """;

        var data = JsonSerializer.Deserialize<BattleMapData>(json);

        data.ShouldNotBeNull();
        data.Source.ShouldBe("custom");
        data.JoinColumn.ShouldBeNull();
    }

    [Theory]
    [InlineData("\"\"")]
    [InlineData("\"   \"")]
    [InlineData("null")]
    public void Deserialize_WithBlankSource_NormalizesToCustom(string rawSource)
    {
        var json = $$"""
                     {
                       "Source": {{rawSource}},
                       "HexData": [
                         {
                           "Coordinates": { "Q": 1, "R": 1 },
                           "Terrains": [{ "Type": 0 }],
                           "Level": 0
                         }
                       ]
                     }
                     """;

        var data = JsonSerializer.Deserialize<BattleMapData>(json);

        data.ShouldNotBeNull();
        data.Source.ShouldBe("custom");
    }

    [Fact]
    public void Serialize_RoundTripsSourceAndJoinColumn()
    {
        var sut = new BattleMapData
        {
            Source = "Map Set 2",
            HexData = SingleHex,
            JoinColumn =
            [
                new HexData
                {
                    Coordinates = new HexCoordinateData(16, 1),
                    Terrains = [new TerrainData { Type = MakaMekTerrains.Water, Height = -1 }]
                }
            ]
        };

        var json = JsonSerializer.Serialize(sut);
        var restored = JsonSerializer.Deserialize<BattleMapData>(json);

        restored.ShouldNotBeNull();
        restored.Source.ShouldBe("Map Set 2");
        restored.JoinColumn.ShouldNotBeNull();
        restored.JoinColumn.ShouldHaveSingleItem().Coordinates.ShouldBe(new HexCoordinateData(16, 1));
        restored.JoinColumn[0].Terrains.ShouldHaveSingleItem().Type.ShouldBe(MakaMekTerrains.Water);
        restored.JoinColumn[0].Terrains[0].Height.ShouldBe(-1);
    }

    [Fact]
    public void Serialize_WhenJoinColumnIsNull_OmitsProperty()
    {
        var sut = new BattleMapData { HexData = SingleHex };

        var json = JsonSerializer.Serialize(sut);

        json.ShouldNotContain("JoinColumn");
    }
}
