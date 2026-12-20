using Sanet.MakaMek.Map.Factories;
using Sanet.MakaMek.Map.Models;
using Sanet.MakaMek.Map.Models.Terrains;
using Shouldly;

namespace Sanet.MakaMek.Map.Tests.Pathfinding;

/// <summary>
/// Characterization coverage for the jump rules shared by jump pathfinding and jump reachability.
/// The expectations are recorded against the public <see cref="BattleMap"/> API before the jump
/// collaborator extraction and must remain unchanged.
/// </summary>
public class JumpPathfindingContractTests
{
    [Fact]
    public void FindPath_Jump_ReturnsDeterministicRouteAndVerticalProfile()
    {
        var map = BuildFlatMap(4, 1, (q, _) => q switch
        {
            2 => 2,
            3 => 4,
            _ => 0
        });
        var start = new HexPosition(new HexCoordinates(1, 1), HexDirection.Top);
        var target = new HexPosition(new HexCoordinates(4, 1), HexDirection.Top);

        var path = map.FindPath(start, target, MovementType.Jump, 4, 1);

        path.ShouldNotBeNull();
        path.MovementType.ShouldBe(MovementType.Jump);
        path.TotalCost.ShouldBe(3);
        path.HexesTraveled.ShouldBe(3);
        path.Start.AirborneLevel.ShouldBeNull();
        path.Destination.AirborneLevel.ShouldBeNull();
        path.Segments.Select(segment => segment.To.Coordinates).ShouldBe(
        [
            new HexCoordinates(2, 1),
            new HexCoordinates(3, 1),
            new HexCoordinates(4, 1)
        ]);
        path.Segments.Select(segment => segment.To.Facing).ShouldBe(
        [
            HexDirection.BottomRight,
            HexDirection.TopRight,
            HexDirection.Top
        ]);
        path.Segments.Select(segment => segment.To.AirborneLevel).ShouldBe([2, 4, null]);
        path.Segments.Select(segment => segment.Cost).ShouldBe([1, 1, 1]);
        path.Segments.Select(segment => segment.ElevationChange).ShouldBe([2, 2, -4]);
    }

    [Fact]
    public void FindPath_Jump_ChoosesTheFirstLegalShortestRoute()
    {
        var map = BuildFlatMap(5, 3, (_, _) => 0);
        var start = new HexPosition(new HexCoordinates(2, 2), HexDirection.Top);
        var target = new HexPosition(new HexCoordinates(4, 2), HexDirection.Top);

        var path = map.FindPath(start, target, MovementType.Jump, 2, 1);

        path.ShouldNotBeNull();
        path.Hexes.ShouldBe(
        [
            new HexCoordinates(2, 2),
            new HexCoordinates(3, 2),
            new HexCoordinates(4, 2)
        ]);
    }

    [Theory]
    [InlineData(1, 1, 2, HexSurface.Ground)]
    [InlineData(1, 1, 4, HexSurface.Ground)]
    [InlineData(2, 2, 3, HexSurface.Ground)]
    [InlineData(5, 2, 1, HexSurface.Bridge)]
    [InlineData(5, 2, 1, HexSurface.Ground)]
    public void JumpPathfindingAndReachabilityShareTheSameCeilingAndLegality(
        int startQ,
        int startR,
        int movementPoints,
        HexSurface startSurface)
    {
        var map = BuildContractMap();
        var startCoordinates = new HexCoordinates(startQ, startR);
        var start = new HexPosition(startCoordinates, HexDirection.Top, startSurface);

        var reachable = map.GetJumpReachableHexes(startCoordinates, movementPoints, null, startSurface)
            .Select(entry => entry.Coordinates)
            .ToHashSet();

        reachable.ShouldContain(startCoordinates);

        foreach (var destination in map.GetHexes().Select(hex => hex.Coordinates))
        {
            var path = map.FindPath(
                start,
                new HexPosition(destination, HexDirection.Top),
                MovementType.Jump,
                movementPoints,
                1);

            if (destination == startCoordinates)
            {
                path.ShouldNotBeNull("a same-hex jump needs no crossed hexes");
                continue;
            }

            reachable.Contains(destination).ShouldBe(
                path is not null,
                $"pathfinding and reachability disagree for {destination}");
        }
    }

    private static BattleMap BuildContractMap()
    {
        var map = TraversalTestMap.BuildFlatMap(5, 3);
        map.GetHex(new HexCoordinates(3, 2))!.Level = 2;
        map.GetHex(new HexCoordinates(4, 2))!.Level = 3;
        map.GetHex(new HexCoordinates(2, 2))!.AddTerrain(new WaterTerrain(-2));
        map.GetHex(new HexCoordinates(5, 2))!.AddTerrain(new BridgeTerrain(2, 2));
        return map;
    }

    private static BattleMap BuildFlatMap(int width, int height, Func<int, int, int> levelAt)
    {
        var map = (BattleMap)new BattleMapFactory().CreateEmpty(width, height);
        for (var q = 1; q <= width; q++)
        {
            for (var r = 1; r <= height; r++)
            {
                map.AddHex(new Hex(new HexCoordinates(q, r), levelAt(q, r))
                    .WithTerrain(new ClearTerrain()));
            }
        }

        return map;
    }
}
