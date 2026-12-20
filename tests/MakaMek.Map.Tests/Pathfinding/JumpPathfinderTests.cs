using Sanet.MakaMek.Map.Models;
using Sanet.MakaMek.Map.Pathfinding;
using Shouldly;

namespace Sanet.MakaMek.Map.Tests.Pathfinding;

public class JumpPathfinderTests
{
    [Fact]
    public void Find_UsesTheInjectedJumpRulesForCrossingLegality()
    {
        var grid = TraversalTestMap.BuildClearGrid(3, 1);
        var rules = new StubJumpRules
        {
            Ceiling = 0,
            CanCrossPredicate = (hex, _) => hex.Coordinates != new HexCoordinates(2, 1)
        };
        var sut = new JumpPathfinder(grid, rules);
        var cache = new MovementPathCache();
        var start = new HexPosition(new HexCoordinates(1, 1), HexDirection.Top);
        var target = new HexPosition(new HexCoordinates(3, 1), HexDirection.Top);

        var blockedPath = sut.Find(start, target, 2, 0, cache);

        blockedPath.ShouldBeNull();
        rules.CanCrossCalls.ShouldBeGreaterThan(0);

        rules.CanCrossPredicate = (_, _) => true;

        var allowedPath = sut.Find(start, target, 2, 0, cache);

        allowedPath.ShouldNotBeNull();
        allowedPath.Hexes.ShouldBe(
        [
            new HexCoordinates(1, 1),
            new HexCoordinates(2, 1),
            new HexCoordinates(3, 1)
        ]);
    }

    [Fact]
    public void Find_UsesTheInjectedReferenceLevelsForTheVerticalProfile()
    {
        var grid = TraversalTestMap.BuildClearGrid(4, 1);
        var rules = new StubJumpRules
        {
            StartLevel = 0,
            Ceiling = 10,
            ReferenceLevel = 7
        };
        var sut = new JumpPathfinder(grid, rules);
        var start = new HexPosition(new HexCoordinates(1, 1), HexDirection.Top);
        var target = new HexPosition(new HexCoordinates(4, 1), HexDirection.Top);

        var path = sut.Find(start, target, 3, 0, new MovementPathCache());

        path.ShouldNotBeNull();
        path.Segments.Select(segment => segment.To.AirborneLevel).ShouldBe([7, 7, null]);
        rules.ReferenceLevelCalls.ShouldBeGreaterThan(0);
    }

    [Fact]
    public void Find_UsesTheInjectedSurfaceAndGroundElevationChangeForPathSegments()
    {
        var grid = TraversalTestMap.BuildClearGrid(3, 1);
        var rules = new StubJumpRules
        {
            StartLevel = 0,
            Ceiling = 10,
            ReferenceLevel = 0,
            Surface = HexSurface.Bridge,
            GroundElevationChange = 4
        };
        var sut = new JumpPathfinder(grid, rules);
        var start = new HexPosition(new HexCoordinates(1, 1), HexDirection.Top);
        var target = new HexPosition(new HexCoordinates(3, 1), HexDirection.Top);

        var path = sut.Find(start, target, 2, 0, new MovementPathCache());

        path.ShouldNotBeNull();
        path.Segments.Select(segment => segment.To.Surface).ShouldBe([HexSurface.Bridge, HexSurface.Bridge]);
        path.Segments.Select(segment => segment.ElevationChange).ShouldBe([4, 4]);
        rules.SurfaceCalls.ShouldBe(2);
        rules.GroundElevationChangeCalls.ShouldBe(2);
    }
}
