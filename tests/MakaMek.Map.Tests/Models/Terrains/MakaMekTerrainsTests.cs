using Sanet.MakaMek.Map.Models.Terrains;
using Shouldly;

namespace Sanet.MakaMek.Map.Tests.Models.Terrains;

public class MakaMekTerrainsTests
{
    [Fact]
    public void Road_HasDistinctIntValue()
    {
        var value = (int)MakaMekTerrains.Road;

        value.ShouldBe(5);
    }

    [Fact]
    public void Pavement_HasDistinctIntValue()
    {
        var value = (int)MakaMekTerrains.Pavement;

        value.ShouldBe(6);
    }

    [Fact]
    public void Bridge_HasDistinctIntValue()
    {
        var value = (int)MakaMekTerrains.Bridge;

        value.ShouldBe(7);
    }

    [Theory]
    [InlineData(MakaMekTerrains.Clear, "clear")]
    [InlineData(MakaMekTerrains.LightWoods, "lightwoods")]
    [InlineData(MakaMekTerrains.HeavyWoods, "heavywoods")]
    [InlineData(MakaMekTerrains.Rough, "rough")]
    [InlineData(MakaMekTerrains.Water, "water")]
    [InlineData(MakaMekTerrains.Road, "road")]
    [InlineData(MakaMekTerrains.Pavement, "pavement")]
    [InlineData(MakaMekTerrains.Bridge, "bridge")]
    [InlineData(MakaMekTerrains.Rubble, "rubble")]
    public void ToTerrainId_ReturnsCanonicalIdentifier(MakaMekTerrains terrain, string expected)
    {
        terrain.ToTerrainId().ShouldBe(expected);
    }

    [Theory]
    [InlineData("clear", MakaMekTerrains.Clear)]
    [InlineData("lightwoods", MakaMekTerrains.LightWoods)]
    [InlineData("heavywoods", MakaMekTerrains.HeavyWoods)]
    [InlineData("rough", MakaMekTerrains.Rough)]
    [InlineData("water", MakaMekTerrains.Water)]
    [InlineData("road", MakaMekTerrains.Road)]
    [InlineData("pavement", MakaMekTerrains.Pavement)]
    [InlineData("bridge", MakaMekTerrains.Bridge)]
    [InlineData("rubble", MakaMekTerrains.Rubble)]
    public void TryParseTerrainId_WhenCanonicalId_ShouldReturnTerrain(string id, MakaMekTerrains expected)
    {
        var result = MakaMekTerrainsExtensions.TryParseTerrainId(id, out var terrain);

        result.ShouldBeTrue();
        terrain.ShouldBe(expected);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("unknown")]
    [InlineData("Clear")]
    [InlineData("light_woods")]
    public void TryParseTerrainId_WhenInvalidId_ShouldReturnFalse(string? id)
    {
        var result = MakaMekTerrainsExtensions.TryParseTerrainId(id, out var terrain);

        result.ShouldBeFalse();
        terrain.ShouldBe(default);
    }

    [Fact]
    public void AllTerrains_ContainsEveryDefinedTerrain()
    {
        MakaMekTerrainsExtensions.AllTerrains.ShouldBe(Enum.GetValues<MakaMekTerrains>(), ignoreOrder: true);
    }
}
