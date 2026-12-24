using Sanet.MakaMek.Map.Factories;
using Sanet.MakaMek.Map.Models;
using Sanet.MakaMek.Map.Models.Terrains;
using Shouldly;

namespace Sanet.MakaMek.Map.Tests.Models;

public class BattleMapTerrainCompatibilityExtensionsTests
{
    [Fact]
    public void SupportsTerrains_WhenSupportedTerrainsIsNull_ShouldReturnTrue()
    {
        var map = (BattleMap)new BattleMapFactory().CreateEmpty(2, 2);
        var hex = new Hex(new HexCoordinates(1, 1));
        hex.AddTerrain(new WaterTerrain(1));
        map.AddHex(hex);

        map.SupportsTerrains(null).ShouldBeTrue();
    }

    [Fact]
    public void SupportsTerrains_WhenAllHexTerrainsAreSupported_ShouldReturnTrue()
    {
        var map = (BattleMap)new BattleMapFactory().CreateEmpty(2, 2);
        var hex = new Hex(new HexCoordinates(1, 1));
        hex.AddTerrain(new ClearTerrain());
        hex.AddTerrain(new RoughTerrain());
        map.AddHex(hex);

        var supported = new HashSet<MakaMekTerrains>
        {
            MakaMekTerrains.Clear,
            MakaMekTerrains.Rough,
            MakaMekTerrains.Water
        };

        map.SupportsTerrains(supported).ShouldBeTrue();
    }

    [Fact]
    public void SupportsTerrains_WhenAnyTerrainIsNotSupported_ShouldReturnFalse()
    {
        var map = (BattleMap)new BattleMapFactory().CreateEmpty(2, 2);
        var clearHex = new Hex(new HexCoordinates(1, 1));
        clearHex.AddTerrain(new ClearTerrain());
        map.AddHex(clearHex);

        var waterHex = new Hex(new HexCoordinates(2, 1));
        waterHex.AddTerrain(new WaterTerrain(0));
        map.AddHex(waterHex);

        var supported = new HashSet<MakaMekTerrains>
        {
            MakaMekTerrains.Clear,
            MakaMekTerrains.Rough
        };

        map.SupportsTerrains(supported).ShouldBeFalse();
    }

    [Fact]
    public void SupportsTerrains_WhenMapHasNoHexes_ShouldReturnTrue()
    {
        var map = new BattleMapFactory().CreateEmpty(2, 2);
        var supported = new HashSet<MakaMekTerrains> { MakaMekTerrains.Clear };

        map.SupportsTerrains(supported).ShouldBeTrue();
    }
}
