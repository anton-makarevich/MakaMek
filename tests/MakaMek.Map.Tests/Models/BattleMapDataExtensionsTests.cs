using Sanet.MakaMek.Map.Data;
using Sanet.MakaMek.Map.Factories;
using Sanet.MakaMek.Map.Models;
using Sanet.MakaMek.Map.Models.Terrains;
using Shouldly;

namespace Sanet.MakaMek.Map.Tests.Models;

public class BattleMapDataExtensionsTests
{
    [Fact]
    public void ToData_ReturnsCorrectHexDataList()
    {
        // Arrange
        var sut = (BattleMap)new BattleMapFactory().CreateEmpty(3, 3);

        var hex1 = new Hex(new HexCoordinates(1, 1));
        hex1.AddTerrain(new ClearTerrain());
        sut.AddHex(hex1);

        var hex2 = new Hex(new HexCoordinates(2, 2), 1);
        hex2.AddTerrain(new LightWoodsTerrain());
        sut.AddHex(hex2);

        var hex3 = new Hex(new HexCoordinates(3, 3), 2);
        hex3.AddTerrain(new HeavyWoodsTerrain());
        sut.AddHex(hex3);

        var hex4 = new Hex(new HexCoordinates(3, 1), 2);
        hex4.AddTerrain(new ClearTerrain());
        hex4.AddTerrain(new LightWoodsTerrain());
        hex4.AddTerrain(new HeavyWoodsTerrain());
        sut.AddHex(hex4);

        // Act
        var mapData = ((IBattleMap)sut).ToData();

        // Assert
        mapData.Biome.ShouldBe(sut.Biome);
        mapData.Source.ShouldBe("custom");
        mapData.JoinColumn.ShouldBeNull();
        mapData.HexData.Count.ShouldBe(4);

        var hexData1 = mapData.HexData.First(h => h.Coordinates is { Q: 1, R: 1 });
        hexData1.Level.ShouldBe(0);
        hexData1.Terrains.Select(t => t.Type).ShouldContain(MakaMekTerrains.Clear);

        var hexData2 = mapData.HexData.First(h => h.Coordinates is { Q: 2, R: 2 });
        hexData2.Level.ShouldBe(1);
        hexData2.Terrains.Select(t => t.Type).ShouldContain(MakaMekTerrains.LightWoods);

        var hexData3 = mapData.HexData.First(h => h.Coordinates is { Q: 3, R: 3 });
        hexData3.Level.ShouldBe(2);
        hexData3.Terrains.Select(t => t.Type).ShouldContain(MakaMekTerrains.HeavyWoods);

        var hexData4 = mapData.HexData.First(h => h.Coordinates is { Q: 3, R: 1 });
        hexData4.Level.ShouldBe(2);
        hexData4.Terrains.Select(t => t.Type).ShouldContain(MakaMekTerrains.Clear);
        hexData4.Terrains.Select(t => t.Type).ShouldContain(MakaMekTerrains.LightWoods);
        hexData4.Terrains.Select(t => t.Type).ShouldContain(MakaMekTerrains.HeavyWoods);
    }

    [Fact]
    public void ToData_WithCatalogueMetadata_IncludesSourceAndJoinColumn()
    {
        IBattleMap sut = new BattleMapFactory().CreateEmpty(2, 2);
        List<HexData> joinColumn =
        [
            new HexData
            {
                Coordinates = new HexCoordinateData(3, 1),
                Terrains = [new TerrainData { Type = MakaMekTerrains.Clear }]
            }
        ];

        var mapData = sut.ToData("  Map Set 2  ", joinColumn);

        mapData.Source.ShouldBe("Map Set 2");
        mapData.JoinColumn.ShouldBe(joinColumn);
    }

    [Fact]
    public void ToData_WithBlankSourceAndEmptyJoinColumn_UsesDefaults()
    {
        IBattleMap sut = new BattleMapFactory().CreateEmpty(2, 2);

        var mapData = sut.ToData("   ", []);

        mapData.Source.ShouldBe("custom");
        mapData.JoinColumn.ShouldBeNull();
    }

    [Fact]
    public void ToData_WhenMapIsEmpty_ReturnsBiomeAndNoHexData()
    {
        // Arrange
        IBattleMap sut = new BattleMapFactory().CreateEmpty(0, 0, "makamek.biomes.snow");

        // Act
        var mapData = sut.ToData();

        // Assert
        mapData.Biome.ShouldBe("makamek.biomes.snow");
        mapData.HexData.ShouldBeEmpty();
    }
}
