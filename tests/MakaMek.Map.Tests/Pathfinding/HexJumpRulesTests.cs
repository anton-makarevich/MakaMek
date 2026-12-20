using Sanet.MakaMek.Map.Models;
using Sanet.MakaMek.Map.Models.Terrains;
using Sanet.MakaMek.Map.Pathfinding;
using Shouldly;

namespace Sanet.MakaMek.Map.Tests.Pathfinding;

public class HexJumpRulesTests
{
    private readonly HexJumpRules _sut = new();

    [Fact]
    public void GetStartLevel_UsesTheSurfaceStandingLevel()
    {
        var bridgeHex = TraversalTestMap.CreateHex(1, 1, 0, new BridgeTerrain(3, 40));
        var waterHex = TraversalTestMap.CreateHex(1, 1, 0, new WaterTerrain(-2));

        _sut.GetStartLevel(bridgeHex, HexSurface.Bridge).ShouldBe(3);
        _sut.GetStartLevel(bridgeHex, HexSurface.Ground).ShouldBe(0);
        _sut.GetStartLevel(waterHex, HexSurface.Ground).ShouldBe(-2);
    }

    [Fact]
    public void GetCeiling_AddsMovementPointsToTheStartLevel()
    {
        var bridgeHex = TraversalTestMap.CreateHex(1, 1, 0, new BridgeTerrain(3, 40));
        var waterHex = TraversalTestMap.CreateHex(1, 1, 0, new WaterTerrain(-2));

        _sut.GetCeiling(bridgeHex, HexSurface.Bridge, 2).ShouldBe(5);
        _sut.GetCeiling(bridgeHex, HexSurface.Ground, 2).ShouldBe(2);
        _sut.GetCeiling(waterHex, HexSurface.Ground, 3).ShouldBe(1);
    }

    [Fact]
    public void GetReferenceLevel_UsesBridgeDeckOrHexLevelIgnoringTreesAndWaterDepth()
    {
        var hillHex = TraversalTestMap.CreateHex(1, 1, 2, new LightWoodsTerrain());
        var bridgeHex = TraversalTestMap.CreateHex(1, 1, 0, new BridgeTerrain(2, 40));
        var waterHex = TraversalTestMap.CreateHex(1, 1, 1, new WaterTerrain(-3));

        _sut.GetReferenceLevel(hillHex).ShouldBe(2);
        _sut.GetReferenceLevel(bridgeHex).ShouldBe(2);
        _sut.GetReferenceLevel(waterHex).ShouldBe(1);
    }

    [Fact]
    public void CanCross_ComparesTheReferenceLevelWithTheCeiling()
    {
        var hex = TraversalTestMap.CreateHex(1, 1, 2, new ClearTerrain());

        _sut.CanCross(hex, 2).ShouldBeTrue();
        _sut.CanCross(hex, 1).ShouldBeFalse();
    }

    [Fact]
    public void GetSurface_UsesBridgeDeckWhenBridgeIsPresent()
    {
        var bridgeHex = TraversalTestMap.CreateHex(1, 1, 0, new BridgeTerrain(2, 40));
        var clearHex = TraversalTestMap.CreateHex(2, 1, 0, new ClearTerrain());

        _sut.GetSurface(bridgeHex).ShouldBe(HexSurface.Bridge);
        _sut.GetSurface(clearHex).ShouldBe(HexSurface.Ground);
    }

    [Fact]
    public void GetGroundElevationChange_UsesBottomLevelsIncludingWaterDepth()
    {
        var waterHex = TraversalTestMap.CreateHex(1, 1, 0, new WaterTerrain(-2));
        var clearHex = TraversalTestMap.CreateHex(2, 1, 1, new ClearTerrain());

        _sut.GetGroundElevationChange(waterHex, clearHex).ShouldBe(3);
    }
}
