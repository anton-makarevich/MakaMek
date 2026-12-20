using Sanet.MakaMek.Map.Data;
using Sanet.MakaMek.Map.Models;
using Sanet.MakaMek.Map.Models.Terrains;
using Sanet.MakaMek.Map.Pathfinding;
using Shouldly;

namespace Sanet.MakaMek.Map.Tests.Pathfinding;

public class HexReachabilityCalculatorTests
{
    [Fact]
    public void GetReachable_ClearTerrain_ReportsStartAndBudgetCosts()
    {
        var sut = new HexReachabilityCalculator(TraversalTestMap.BuildClearGrid(5, 5), new HexMovementRules(), new HexJumpRules());

        var reachable = sut.GetReachable(
            new HexPosition(new HexCoordinates(3, 3), HexDirection.Top),
            maxMovementPoints: 2,
            unitHeight: 1,
            prohibitedHexes: null,
            maxLevelChange: null).ToList();

        reachable.Count.ShouldBe(5);
        reachable.ShouldContain(new HexReachabilityData(new HexCoordinates(3, 3), HexSurface.Ground, 0));
        reachable.Count(r => r.Cost == 1).ShouldBe(1);
        reachable.Count(r => r.Cost == 2).ShouldBe(3);
        reachable.ShouldAllBe(r => r.Cost <= 2);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void GetReachable_NonPositiveMovementPoints_ReturnsEmpty(int movementPoints)
    {
        var sut = new HexReachabilityCalculator(TraversalTestMap.BuildClearGrid(3, 1), new HexMovementRules(), new HexJumpRules());

        sut.GetReachable(
            new HexPosition(new HexCoordinates(1, 1), HexDirection.Top),
            movementPoints,
            unitHeight: 1,
            prohibitedHexes: null,
            maxLevelChange: null).ShouldBeEmpty();
    }

    [Fact]
    public void GetReachable_StartOffMap_ReturnsEmpty()
    {
        var sut = new HexReachabilityCalculator(TraversalTestMap.BuildClearGrid(3, 1), new HexMovementRules(), new HexJumpRules());

        sut.GetReachable(
            new HexPosition(new HexCoordinates(9, 9), HexDirection.Top),
            maxMovementPoints: 3,
            unitHeight: 1,
            prohibitedHexes: null,
            maxLevelChange: null).ShouldBeEmpty();
    }

    [Fact]
    public void GetReachable_StartInProhibitedHexes_StillReportsStart()
    {
        var sut = new HexReachabilityCalculator(TraversalTestMap.BuildClearGrid(3, 1), new HexMovementRules(), new HexJumpRules());
        var prohibited = new HashSet<HexCoordinates> { new(1, 1) };

        var reachable = sut.GetReachable(
            new HexPosition(new HexCoordinates(1, 1), HexDirection.Top),
            maxMovementPoints: 2,
            unitHeight: 1,
            prohibited,
            maxLevelChange: null).ToList();

        reachable.ShouldContain(new HexReachabilityData(new HexCoordinates(1, 1), HexSurface.Ground, 0));
    }

    [Fact]
    public void GetReachable_ProhibitedHex_IsExcluded()
    {
        var sut = new HexReachabilityCalculator(TraversalTestMap.BuildClearGrid(5, 5), new HexMovementRules(), new HexJumpRules());
        var prohibited = new HashSet<HexCoordinates>
        {
            new(2, 1), new(3, 1), new(4, 1), new(1, 2), new(1, 4)
        };

        var reachable = sut.GetReachable(
            new HexPosition(new HexCoordinates(1, 1), HexDirection.Top),
            maxMovementPoints: 10,
            unitHeight: 1,
            prohibitedHexes: prohibited,
            maxLevelChange: null).ToList();

        reachable.ShouldNotBeEmpty();
        reachable.ShouldAllBe(r => !prohibited.Contains(r.Coordinates));
    }

    [Fact]
    public void GetReachable_LevelChangeLimit_ExcludesSteepHexes()
    {
        var grid = TraversalTestMap.BuildClearGrid(2, 2);
        grid.AddHex(TraversalTestMap.CreateHex(2, 1, 1, new ClearTerrain()));
        var sut = new HexReachabilityCalculator(grid, new HexMovementRules(), new HexJumpRules());

        var reachable = sut.GetReachable(
            new HexPosition(new HexCoordinates(1, 1), HexDirection.Top),
            maxMovementPoints: 4,
            unitHeight: 1,
            prohibitedHexes: null,
            maxLevelChange: 0).ToList();

        reachable.ShouldContain(r => r.Coordinates == new HexCoordinates(1, 1));
        reachable.ShouldNotContain(r => r.Coordinates == new HexCoordinates(2, 1));
    }

    [Fact]
    public void GetReachable_UsesInjectedMovementRules()
    {
        var sut = new HexReachabilityCalculator(TraversalTestMap.BuildClearGrid(3, 1), new FixedCostMovementRules(7), new HexJumpRules());
        var start = new HexPosition(new HexCoordinates(1, 1), HexDirection.BottomRight);

        var withBudget = sut.GetReachable(start, 7, 1, null, null).ToList();
        var withoutBudget = sut.GetReachable(start, 6, 1, null, null).ToList();

        withBudget.ShouldContain(new HexReachabilityData(new HexCoordinates(2, 1), HexSurface.Ground, 7));
        withoutBudget.ShouldNotContain(r => r.Coordinates == new HexCoordinates(2, 1));
    }

    [Fact]
    public void GetReachable_HighCostTransition_DoesNotWrapBelowBudget()
    {
        var grid = TraversalTestMap.BuildClearGrid(2, 1);
        var sut = new HexReachabilityCalculator(grid, new FixedCostMovementRules(int.MaxValue), new HexJumpRules());
        // One turn plus a step priced at int.MaxValue: the int sum would wrap below the budget.
        var start = new HexPosition(new HexCoordinates(1, 1), HexDirection.TopRight);

        var reachable = sut.GetReachable(start, 1, 1, null, null).ToList();

        reachable.ShouldContain(new HexReachabilityData(new HexCoordinates(1, 1), HexSurface.Ground, 0));
        reachable.ShouldNotContain(r => r.Coordinates == new HexCoordinates(2, 1));
    }

    [Fact]
    public void GetJumpReachable_FlatMap_ReportsStartAndGeometricDistances()
    {
        var sut = new HexReachabilityCalculator(TraversalTestMap.BuildClearGrid(3, 1), new HexMovementRules(), new HexJumpRules());

        var reachable = sut.GetJumpReachable(new HexCoordinates(1, 1), 2, null, HexSurface.Ground).ToList();

        reachable.Count.ShouldBe(3);
        reachable.ShouldContain(new HexReachabilityData(new HexCoordinates(1, 1), HexSurface.Ground, 0));
        reachable.ShouldContain(new HexReachabilityData(new HexCoordinates(2, 1), HexSurface.Ground, 1));
        reachable.ShouldContain(new HexReachabilityData(new HexCoordinates(3, 1), HexSurface.Ground, 2));
    }

    [Fact]
    public void GetJumpReachable_ReportsStartSurfaceAtZeroCost()
    {
        var grid = TraversalTestMap.BuildClearGrid(2, 1);
        grid.AddHex(TraversalTestMap.CreateHex(1, 1, 0, new ClearTerrain(), new BridgeTerrain(2, 0)));
        var sut = new HexReachabilityCalculator(grid, new HexMovementRules(), new HexJumpRules());

        var fromDeck = sut.GetJumpReachable(new HexCoordinates(1, 1), 2, null, HexSurface.Bridge).ToList();
        var fromGround = sut.GetJumpReachable(new HexCoordinates(1, 1), 2, null, HexSurface.Ground).ToList();

        fromDeck.ShouldContain(new HexReachabilityData(new HexCoordinates(1, 1), HexSurface.Bridge, 0));
        fromGround.ShouldContain(new HexReachabilityData(new HexCoordinates(1, 1), HexSurface.Ground, 0));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void GetJumpReachable_NonPositiveMovementPoints_ReturnsEmpty(int movementPoints)
    {
        var sut = new HexReachabilityCalculator(TraversalTestMap.BuildClearGrid(3, 1), new HexMovementRules(), new HexJumpRules());

        sut.GetJumpReachable(new HexCoordinates(1, 1), movementPoints, null, HexSurface.Ground).ShouldBeEmpty();
    }

    [Fact]
    public void GetJumpReachable_StartOffMap_ReturnsEmpty()
    {
        var sut = new HexReachabilityCalculator(TraversalTestMap.BuildClearGrid(3, 1), new HexMovementRules(), new HexJumpRules());

        sut.GetJumpReachable(new HexCoordinates(9, 9), 3, null, HexSurface.Ground).ShouldBeEmpty();
    }

    [Fact]
    public void GetJumpReachable_HexAboveCeiling_IsNotReachable()
    {
        var grid = TraversalTestMap.BuildClearGrid(3, 1);
        grid.AddHex(TraversalTestMap.CreateHex(2, 1, 2, new ClearTerrain()));
        var sut = new HexReachabilityCalculator(grid, new HexMovementRules(), new HexJumpRules());

        var reachable = sut.GetJumpReachable(new HexCoordinates(1, 1), 1, null, HexSurface.Ground).ToList();

        reachable.Count.ShouldBe(1);
        reachable.ShouldContain(new HexReachabilityData(new HexCoordinates(1, 1), HexSurface.Ground, 0));

        var withHigherCeiling = sut.GetJumpReachable(new HexCoordinates(1, 1), 2, null, HexSurface.Ground).ToList();
        withHigherCeiling.ShouldContain(r => r.Coordinates == new HexCoordinates(2, 1));
        withHigherCeiling.ShouldContain(r => r.Coordinates == new HexCoordinates(3, 1));
    }

    [Fact]
    public void GetJumpReachable_ProhibitedHex_OnlyBlocksTheDestination()
    {
        var sut = new HexReachabilityCalculator(TraversalTestMap.BuildClearGrid(3, 1), new HexMovementRules(), new HexJumpRules());
        var prohibited = new HashSet<HexCoordinates> { new(2, 1) };

        var reachable = sut.GetJumpReachable(new HexCoordinates(1, 1), 2, prohibited, HexSurface.Ground).ToList();

        reachable.ShouldContain(new HexReachabilityData(new HexCoordinates(1, 1), HexSurface.Ground, 0));
        reachable.ShouldNotContain(r => r.Coordinates == new HexCoordinates(2, 1));
        reachable.ShouldContain(new HexReachabilityData(new HexCoordinates(3, 1), HexSurface.Ground, 2));
    }

    [Fact]
    public void GetJumpReachable_BridgeDestination_ReportsHighestSurface()
    {
        var grid = TraversalTestMap.BuildClearGrid(2, 1);
        grid.AddHex(TraversalTestMap.CreateHex(2, 1, 0, new ClearTerrain(), new BridgeTerrain(2, 40)));
        var sut = new HexReachabilityCalculator(grid, new HexMovementRules(), new HexJumpRules());

        var reachable = sut.GetJumpReachable(new HexCoordinates(1, 1), 2, null, HexSurface.Ground).ToList();

        reachable.ShouldContain(new HexReachabilityData(new HexCoordinates(2, 1), HexSurface.Bridge, 1));
    }

    [Fact]
    public void GetJumpReachable_UsesInjectedJumpRules()
    {
        var grid = TraversalTestMap.BuildClearGrid(3, 1);
        var rules = new StubJumpRules
        {
            Ceiling = 0,
            CanCrossPredicate = (hex, _) => hex.Coordinates != new HexCoordinates(3, 1)
        };
        var sut = new HexReachabilityCalculator(grid, new HexMovementRules(), rules);

        var reachable = sut.GetJumpReachable(
            new HexCoordinates(1, 1), 2, null, HexSurface.Bridge).ToList();

        reachable.Count.ShouldBe(2);
        reachable[0].Coordinates.ShouldBe(new HexCoordinates(1, 1));
        reachable[0].Cost.ShouldBe(0);
        reachable[1].Coordinates.ShouldBe(new HexCoordinates(2, 1));
        reachable[1].Cost.ShouldBe(1);
        rules.CeilingCalls.ShouldBe(1);
        rules.LastCeilingSurface.ShouldBe(HexSurface.Bridge);
        rules.LastCeilingMovementPoints.ShouldBe(2);
        rules.CanCrossCalls.ShouldBeGreaterThan(0);
    }
}
