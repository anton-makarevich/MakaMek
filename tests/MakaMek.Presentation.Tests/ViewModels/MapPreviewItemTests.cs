using Sanet.MakaMek.Map.Data;
using Sanet.MakaMek.Map.Factories;
using Sanet.MakaMek.Map.Models;
using Sanet.MakaMek.Map.Models.Terrains;
using Sanet.MakaMek.Presentation.ViewModels;
using Shouldly;

namespace Sanet.MakaMek.Presentation.Tests.ViewModels;

public class MapPreviewItemTests
{
    [Fact]
    public void DefaultBiome_ReturnsMapBiome()
    {
        const string biome = "makamek.biomes.snow";
        var sut = new MapPreviewItem
        {
            Name = "Snow Map",
            Map = (BattleMap)new BattleMapFactory().CreateEmpty(2, 2, biome)
        };

        sut.DefaultBiome.ShouldBe(biome);
        sut.DefaultBiomeName.ShouldBe(biome);
    }

    [Fact]
    public void Source_DefaultsToCustom_AndJoinColumnIsNull()
    {
        var sut = new MapPreviewItem
        {
            Name = "Map",
            Map = new BattleMapFactory().CreateEmpty(2, 2)
        };

        sut.Source.ShouldBe("custom");
        sut.JoinColumn.ShouldBeNull();
    }

    [Fact]
    public void Source_IsTrimmed_AndJoinColumnRoundTrips()
    {
        List<HexData> joinColumn =
        [
            new HexData
            {
                Coordinates = new HexCoordinateData(3, 1),
                Terrains = [new TerrainData { Type = MakaMekTerrains.Clear }]
            }
        ];
        var sut = new MapPreviewItem
        {
            Name = "Map",
            Map = new BattleMapFactory().CreateEmpty(2, 2),
            Source = "  Map Set 2  ",
            JoinColumn = joinColumn
        };

        sut.Source.ShouldBe("Map Set 2");
        sut.JoinColumn.ShouldBe(joinColumn);
    }
}
