using NSubstitute;
using Sanet.Localization;
using Sanet.MakaMek.Core.Models.Game.Rules;
using Sanet.MakaMek.Core.Models.Map;
using Sanet.MakaMek.Core.Models.Units;
using Sanet.MakaMek.Core.Models.Units.Mechs;
using Sanet.MakaMek.Core.Tests.Utils;
using Sanet.MakaMek.Core.Utils;
using Sanet.MakaMek.Map.Factories;
using Sanet.MakaMek.Map.Generators;
using Sanet.MakaMek.Map.Models;
using Sanet.MakaMek.Map.Models.MovementCosts;
using Sanet.MakaMek.Map.Models.Terrains;
using Shouldly;

namespace Sanet.MakaMek.Core.Tests.Models.Map;

public class BattleMapExtensionsTests
{
    private static readonly IRulesProvider RulesProvider = new TotalWarfareRulesProvider();
    [Theory]
    [InlineData(3, 3, 8)]   // 3x3 map has 8 edge hexes (perimeter)
    [InlineData(5, 5, 16)]  // 5x5 map has 16 edge hexes
    [InlineData(10, 10, 36)] // 10x10 map has 36 edge hexes
    [InlineData(1, 1, 1)]   // 1x1 map has 1 edge hex
    [InlineData(2, 2, 4)]   // 2x2 map has 4 edge hexes
    public void GetEdgeHexCoordinates_ShouldReturnCorrectNumberOfEdgeHexes(int width, int height, int expectedCount)
    {
        // Arrange
        var map = (BattleMap)new BattleMapFactory().CreateEmpty(width, height);
        
        // Act
        var edgeHexes = map.GetEdgeHexCoordinates();
        
        // Assert
        edgeHexes.Count.ShouldBe(expectedCount);
    }

    [Theory]
    [InlineData(1, 1, true)]   // Top-left corner
    [InlineData(5, 1, true)]   // Top-right corner
    [InlineData(1, 5, true)]   // Bottom-left corner
    [InlineData(5, 5, true)]   // Bottom-right corner
    [InlineData(3, 1, true)]   // Top edge
    [InlineData(3, 5, true)]   // Bottom edge
    [InlineData(1, 3, true)]   // Left edge
    [InlineData(5, 3, true)]   // Right edge
    [InlineData(3, 3, false)]  // Center (not edge)
    [InlineData(2, 2, false)]  // Interior (not edge)
    [InlineData(4, 4, false)]  // Interior (not edge)
    [InlineData(6, 3, false)]  // Out of bounds (not edge)
    public void GetEdgeHexCoordinates_ShouldIncludeOnlyEdgeHexes(int q, int r, bool shouldBeIncluded)
    {
        // Arrange
        var map = (BattleMap)new BattleMapFactory().CreateEmpty(5, 5);
        
        // Act
        var edgeHexes = map.GetEdgeHexCoordinates();
        
        // Assert
        var hex = new HexCoordinates(q, r);
        edgeHexes.Contains(hex).ShouldBe(shouldBeIncluded);
    }

    [Fact]
    public void GetEdgeHexCoordinates_AllReturnedCoordinatesShouldBeOnMapBorder()
    {
        // Arrange
        var map = (BattleMap)new BattleMapFactory().CreateEmpty(10, 10);
        
        // Act
        var edgeHexes = map.GetEdgeHexCoordinates();
        
        // Assert
        foreach (var hex in edgeHexes)
        {
            var isOnBorder = hex.Q == 1 || hex.Q == 10 || hex.R == 1 || hex.R == 10;
            isOnBorder.ShouldBeTrue($"Hex {hex} should be on the border");
        }
    }

    [Fact]
    public void GetEdgeHexCoordinates_ShouldNotContainDuplicates()
    {
        // Arrange
        var map = (BattleMap)new BattleMapFactory().CreateEmpty(5, 5);
        
        // Act
        var edgeHexes = map.GetEdgeHexCoordinates();
        
        // Assert
        var uniqueHexes = edgeHexes.Distinct().ToList();
        uniqueHexes.Count.ShouldBe(edgeHexes.Count, "Edge hexes should not contain duplicates");
    }

    [Theory]
    [InlineData(5, 5, 3, 3)]   // Odd-sized map
    [InlineData(4, 4, 2, 2)]   // Even-sized map (rounds down)
    [InlineData(10, 10, 5, 5)] // Larger even-sized map (rounds down)
    [InlineData(9, 9, 5, 5)]   // Larger odd-sized map
    [InlineData(1, 1, 1, 1)]   // Smallest map
    [InlineData(6, 8, 3, 4)]   // Rectangular map (rounds down)
    [InlineData(3, 3, 2, 2)]   // 3x3 map
    public void GetCenterHexCoordinate_ShouldReturnCorrectCenter(int width, int height, int expectedQ, int expectedR)
    {
        // Arrange
        var map = (BattleMap)new BattleMapFactory().CreateEmpty(width, height);
        
        // Act
        var center = map.GetCenterHexCoordinate();
        
        // Assert
        center.Q.ShouldBe(expectedQ);
        center.R.ShouldBe(expectedR);
    }

    [Fact]
    public void GetCenterHexCoordinate_ShouldUseIntegerDivision()
    {
        // Arrange - 5x5 map should have center at (3, 3) using (5+1)/2 = 3
        var map = (BattleMap)new BattleMapFactory().CreateEmpty(5, 5);
        
        // Act
        var center = map.GetCenterHexCoordinate();
        
        // Assert
        center.ShouldBe(new HexCoordinates(3, 3));
    }

    [Theory]
    [InlineData(5, 5)]
    [InlineData(10, 10)]
    [InlineData(7, 7)]
    public void GetCenterHexCoordinate_ShouldNotBeOnEdge_ForLargerMaps(int width, int height)
    {
        // Arrange
        var map = (BattleMap)new BattleMapFactory().CreateEmpty(width, height);
        
        // Act
        var center = map.GetCenterHexCoordinate();
        var edgeHexes = map.GetEdgeHexCoordinates();
        
        // Assert
        edgeHexes.ShouldNotContain(center, "Center should not be on the edge for larger maps");
    }
    
    [Fact]
    public void GetReachableHexesForUnit_ShouldReturnCorrectData_ForJumpingUnit()
    {
        // Arrange
        var map = new BattleMapFactory()
            .GenerateMap(10, 10, new SingleTerrainGenerator(10, 10, new ClearTerrain()));
        var unit = Substitute.For<IUnit>();
        unit.Position.Returns(new HexPosition(new HexCoordinates(5, 5), HexDirection.Top));
        unit.GetMovementPoints(MovementType.Jump).Returns(3);
        
        // Act
        var reachabilityData = map.GetReachableHexesForUnit(
            unit,
            MovementType.Jump, 
            new HashSet<HexCoordinates>(),
            new HashSet<HexCoordinates>());
        
        // Assert
        reachabilityData.ForwardReachableHexes.ShouldNotBeEmpty();
        reachabilityData.BackwardReachableHexes.ShouldBeEmpty();
        reachabilityData.AllReachableHexes.Count.ShouldBe(37);
    }
    
    [Fact]
    public void GetReachableHexesForUnit_ShouldNotIncludeFriendlyUnits()
    {
        // Arrange
        var map = new BattleMapFactory()
            .GenerateMap(10,
                10,
                new SingleTerrainGenerator(10,
                    10,
                    new ClearTerrain()));
        var unit = Substitute.For<IUnit>();
        unit.Position.Returns(new HexPosition(new HexCoordinates(5,
                5),
            HexDirection.Top));
        unit.GetMovementPoints(MovementType.Jump).Returns(3);
        HashSet<HexCoordinates> friendlyUnitsCoordinates = [new(5,
            6), new(6,
            6)];
        
        // Act
        var reachabilityData = map.GetReachableHexesForUnit(unit,
            MovementType.Jump,
            new HashSet<HexCoordinates>(),
            friendlyUnitsCoordinates);
        
        // Assert
        foreach (var hex in friendlyUnitsCoordinates)
        {
            reachabilityData.AllReachableHexes.Select(x => x.Coordinates).ShouldNotContain(hex);
        }
    }
    
    [Fact]
    public void GetReachableHexesForUnit_ShouldNotIncludeProhibitedHexes()
    {
        // Arrange
        var map = new BattleMapFactory()
            .GenerateMap(10, 10, new SingleTerrainGenerator(10, 10, new ClearTerrain()));
        var unit = Substitute.For<IUnit>(); 
        unit.Position.Returns(new HexPosition(new HexCoordinates(5, 5), HexDirection.Top));
        unit.GetMovementPoints(MovementType.Jump).Returns(3);
        HashSet<HexCoordinates> prohibitedHexes = [new(5, 6), new(6, 6)];
        
        // Act
        var reachabilityData = map.GetReachableHexesForUnit(unit, MovementType.Jump, prohibitedHexes,
            new HashSet<HexCoordinates>());
        
        // Assert
        foreach (var hex in prohibitedHexes)
        {
            reachabilityData.AllReachableHexes.Select(x => x.Coordinates).ShouldNotContain(hex);
        }
    }
    
    [Fact]
    public void GetReachableHexesForUnit_ShouldIncludeStartHex_ForJump()
    {
        // Arrange
        var map = new BattleMapFactory()
            .GenerateMap(10, 10, new SingleTerrainGenerator(10, 10, new ClearTerrain()));
        var unit = Substitute.For<IUnit>();
        unit.Position.Returns(new HexPosition(new HexCoordinates(5, 5), HexDirection.Top));
        unit.GetMovementPoints(MovementType.Jump).Returns(3);       
        
        // Act
        var reachabilityData = map.GetReachableHexesForUnit(unit, MovementType.Jump,
            new HashSet<HexCoordinates>(),
            new HashSet<HexCoordinates>());
        
        // Assert
        reachabilityData.AllReachableHexes.ShouldContain(h =>
            h.Coordinates == new HexCoordinates(5, 5)
            && h.Surface == HexSurface.Ground
            && h.Cost == 0);
    }
    
    [Fact]
    public void GetReachableHexesForUnit_ShouldNotIncludeBackwardHexes_WhenUnitCannotMoveBackward()
    {
        // Arrange
        var map = new BattleMapFactory()
            .GenerateMap(10, 10, new SingleTerrainGenerator(10, 10, new ClearTerrain()));
        var unit = Substitute.For<IUnit>();
        unit.Position.Returns(new HexPosition(new HexCoordinates(5, 5), HexDirection.Top));
        unit.GetMovementPoints(MovementType.Run).Returns(3);
        unit.CanMoveBackward(MovementType.Run).Returns(false);
        unit.MaxLevelChangeForward.Returns(2);
        
        // Act
        var reachabilityData = map.GetReachableHexesForUnit(unit, MovementType.Run, 
            new HashSet<HexCoordinates>(),
            new HashSet<HexCoordinates>());
        
        // Assert
        reachabilityData.BackwardReachableHexes.ShouldBeEmpty();
    }
    
    [Fact]
    public void GetReachableHexesForUnit_ShouldIncludeBackwardHexes_WhenUnitCanMoveBackward()
    {
        // Arrange
        var map = new BattleMapFactory()
            .GenerateMap(10, 10, new SingleTerrainGenerator(10, 10, new ClearTerrain()));
        var unit = Substitute.For<IUnit>();
        unit.Position.Returns(new HexPosition(new HexCoordinates(5, 5), HexDirection.Top));
        unit.GetMovementPoints(MovementType.Walk).Returns(3);
        unit.CanMoveBackward(MovementType.Walk).Returns(true);
        unit.MaxLevelChangeForward.Returns(2);
        unit.MaxLevelChangeBackward.Returns(0);
        
        // Act
        var reachabilityData = map.GetReachableHexesForUnit(unit, MovementType.Walk, 
            new HashSet<HexCoordinates>(),
            new HashSet<HexCoordinates>());
        
        // Assert
        reachabilityData.BackwardReachableHexes.ShouldNotBeEmpty();
    }
    
    [Fact]
    public void GetReachableHexesForUnit_ShouldReturnEmptyData_WhenUnitHasNoMovementPoints()
    {
        // Arrange
        var map = new BattleMapFactory()
            .GenerateMap(10, 10, new SingleTerrainGenerator(10, 10, new ClearTerrain()));
        var unit = Substitute.For<IUnit>();
        unit.Position.Returns(new HexPosition(new HexCoordinates(5, 5), HexDirection.Top));
        unit.GetMovementPoints(MovementType.Walk).Returns(0);
        
        // Act
        var reachabilityData = map.GetReachableHexesForUnit(unit, MovementType.Walk, 
            new HashSet<HexCoordinates>(),
            new HashSet<HexCoordinates>());
        
        // Assert
        reachabilityData.AllReachableHexes.ShouldBeEmpty();
    }
    
    [Fact]
    public void GetReachableHexesForUnit_ShouldReturnEmptyData_WhenUnitHasNoPosition()
    {
        // Arrange
        var map = new BattleMapFactory()
            .GenerateMap(10, 10, new SingleTerrainGenerator(10, 10, new ClearTerrain()));
        var unit = Substitute.For<IUnit>();
        unit.Position.Returns((HexPosition?)null);

        // Act
        var reachabilityData = map.GetReachableHexesForUnit(unit, MovementType.Walk, 
            new HashSet<HexCoordinates>(),
            new HashSet<HexCoordinates>());

        // Assert
        reachabilityData.AllReachableHexes.ShouldBeEmpty();
    }

    [Fact]
    public void GetPathsToHexWithAllFacings_ShouldReturnPathsForAllDirections_WhenJumping()
    {
        // Arrange
        var map = new BattleMapFactory()
            .GenerateMap(10, 10, new SingleTerrainGenerator(10, 10, new ClearTerrain()));
        var startPosition = new HexPosition(new HexCoordinates(5, 5), HexDirection.Top);
        var targetHex = new HexCoordinates(5, 7); // 2 hexes away
        var reachabilityData = new ReachableArea([new HexReachabilityData(targetHex, HexSurface.Ground, 0)], []);

        // Act
        var paths = map.GetPathsToHexWithAllFacings(
            startPosition,
            targetHex,
            MovementType.Jump,
            movementPoints: 3,
            reachabilityData,
            2,
            2,
            0);

        // Assert
        paths.Count.ShouldBe(6); // Should have paths for all 6 directions
        foreach (var direction in HexDirectionExtensions.AllDirections)
        {
            paths.ShouldContainKey(direction);
            paths[direction].Destination.Coordinates.ShouldBe(targetHex);
            paths[direction].Destination.Facing.ShouldBe(direction);
        }
    }

    [Fact]
    public void GetPathsToHexWithAllFacings_PassesTheRulesAirborneOffsetToTheJumpProfile()
    {
        // Arrange
        var map = new BattleMapFactory()
            .GenerateMap(10, 10, new SingleTerrainGenerator(10, 10, new ClearTerrain()));
        var startPosition = new HexPosition(new HexCoordinates(5, 5), HexDirection.Top);
        var targetHex = new HexCoordinates(5, 7); // 2 hexes away
        var reachabilityData = new ReachableArea([new HexReachabilityData(targetHex, HexSurface.Ground, 0)], []);

        // Act
        var paths = map.GetPathsToHexWithAllFacings(
            startPosition,
            targetHex,
            MovementType.Jump,
            movementPoints: 3,
            reachabilityData,
            2,
            2,
            0,
            approachWaypointOffset: RulesProvider.GetDfaAirborneBaseOffset());

        // Assert - the approach waypoint carries the rules-provided DFA airborne base
        foreach (var path in paths.Values)
        {
            path.Segments[^1].From.AirborneLevel.ShouldBe(2,
                "the rules provider adds two levels to the higher reference level");
        }
    }

    [Fact]
    public void GetPathsToHexWithAllFacings_ShouldReturnEmptyDictionary_WhenTargetTooFarForJump()
    {
        // Arrange
        var map = new BattleMapFactory()
            .GenerateMap(10, 10, new SingleTerrainGenerator(10, 10, new ClearTerrain()));
        var startPosition = new HexPosition(new HexCoordinates(5, 5), HexDirection.Top);
        var targetHex = new HexCoordinates(5, 9); // 4 hexes away
        var reachabilityData = new ReachableArea([new HexReachabilityData(targetHex, HexSurface.Ground, 0)], []);

        // Act
        var paths = map.GetPathsToHexWithAllFacings(
            startPosition,
            targetHex,
            MovementType.Jump,
            movementPoints: 3, // Not enough to reach
            reachabilityData,
            2,
            2,
            0);

        // Assert
        paths.ShouldBeEmpty();
    }

    [Fact]
    public void GetPathsToHexWithAllFacings_ShouldReturnPathsForForwardMovement()
    {
        // Arrange
        var map = new BattleMapFactory()
            .GenerateMap(10, 10, new SingleTerrainGenerator(10, 10, new ClearTerrain()));
        var startPosition = new HexPosition(new HexCoordinates(5, 5), HexDirection.Top);
        var targetHex = new HexCoordinates(5, 7); // 2 hexes away in the forward direction
        var reachabilityData = new ReachableArea([new HexReachabilityData(targetHex, HexSurface.Ground, 0)], []);

        // Act
        var paths = map.GetPathsToHexWithAllFacings(
            startPosition,
            targetHex,
            MovementType.Walk,
            movementPoints: 5,
            reachabilityData,
            2,
            2,
            0);

        // Assert
        paths.ShouldNotBeEmpty();
        foreach (var path in paths.Values)
        {
            path.Destination.Coordinates.ShouldBe(targetHex);
        }
    }

    [Fact]
    public void GetPathsToHexWithAllFacings_ShouldReturnPathsForBackwardMovement()
    {
        // Arrange
        var map = new BattleMapFactory()
            .GenerateMap(10, 10, new SingleTerrainGenerator(10, 10, new ClearTerrain()));
        var startPosition = new HexPosition(new HexCoordinates(5, 5), HexDirection.Top);
        var targetHex = new HexCoordinates(5, 3); // 2 hexes away in the backward direction
        var reachabilityData = new ReachableArea([], [new HexReachabilityData(targetHex, HexSurface.Ground, 0)]);

        // Act
        var paths = map.GetPathsToHexWithAllFacings(
            startPosition,
            targetHex,
            MovementType.Walk,
            movementPoints: 5,
            reachabilityData,
            2,
            2,
            0);

        // Assert
        paths.ShouldNotBeEmpty();
        foreach (var path in paths.Values)
        {
            path.Destination.Coordinates.ShouldBe(targetHex);
        }
    }

    [Fact]
    public void GetPathsToHexWithAllFacings_ShouldReturnEmptyDictionary_WhenNeitherForwardNorBackward()
    {
        // Arrange
        var map = new BattleMapFactory()
            .GenerateMap(10, 10, new SingleTerrainGenerator(10, 10, new ClearTerrain()));
        var startPosition = new HexPosition(new HexCoordinates(5, 5), HexDirection.Top);
        var targetHex = new HexCoordinates(5, 7);
        var reachabilityData = new ReachableArea([], []);

        // Act
        var paths = map.GetPathsToHexWithAllFacings(
            startPosition,
            targetHex,
            MovementType.Walk,
            movementPoints: 5,
            reachabilityData,
            2,
            2,
            0);

        // Assert
        paths.ShouldBeEmpty();
    }

    [Fact]
    public void GetPathsToHexWithAllFacings_ShouldHandleZeroLengthPath_WhenTargetIsSameHex()
    {
        // Arrange
        var map = new BattleMapFactory()
            .GenerateMap(10, 10, new SingleTerrainGenerator(10, 10, new ClearTerrain()));
        var startPosition = new HexPosition(new HexCoordinates(5, 5), HexDirection.Top);
        var targetHex = new HexCoordinates(5, 5); // Same hex
        var reachabilityData = new ReachableArea([new HexReachabilityData(targetHex, HexSurface.Ground, 0)], []);

        // Act
        var paths = map.GetPathsToHexWithAllFacings(
            startPosition,
            targetHex,
            MovementType.Walk,
            movementPoints: 5,
            reachabilityData,
            2,
            2,
            0);

        // Assert
        paths.ShouldNotBeEmpty();

        // The path for the same facing should have 1 segment
        paths[HexDirection.Top].Segments.Count.ShouldBe(1);

        // Paths for other facings should have turning segments
        paths[HexDirection.TopRight].Segments.Count.ShouldBe(1);
        paths[HexDirection.TopRight].TurnsTaken.ShouldBe(1);
    }

    [Fact]
    public void GetPathsToHexWithAllFacings_ShouldRespectProhibitedHexes()
    {
        // Arrange
        var map = new BattleMapFactory()
            .GenerateMap(10, 10, new SingleTerrainGenerator(10, 10, new ClearTerrain()));
        var startPosition = new HexPosition(new HexCoordinates(5, 5), HexDirection.Top);
        var targetHex = new HexCoordinates(5, 7);
        var reachabilityData = new ReachableArea([new HexReachabilityData(targetHex, HexSurface.Ground, 0)], []);
        var prohibitedHexes = new HashSet<HexCoordinates> { new(5, 6) }; // Block the direct path

        // Act
        var paths = map.GetPathsToHexWithAllFacings(
            startPosition,
            targetHex,
            MovementType.Walk,
            movementPoints: 5,
            reachabilityData,
            2,
            2,
            0,
            prohibitedHexes);

        // Assert - Should either find alternate paths or return empty if no path exists
        // The exact behavior depends on the pathfinding algorithm
        foreach (var path in paths.Values)
        {
            // Verify that prohibited hexes are not in the path
            foreach (var hex in path.Hexes)
            {
                prohibitedHexes.ShouldNotContain(hex);
            }
        }
    }
    
    [Theory]
    [InlineData(MovementType.Walk)]
    [InlineData(MovementType.Run)]
    [InlineData(MovementType.Jump)]
    public void GetReachableHexesForPosition_ShouldIncludeStartHex_ForAllMovementTypes(MovementType movementType)
    {
        // Arrange
        var map = new BattleMapFactory()
            .GenerateMap(10, 10, new SingleTerrainGenerator(10, 10, new ClearTerrain()));
        var startPosition = new HexPosition(new HexCoordinates(5, 5), HexDirection.Top);
        const int movementPoints = 5;
        var friendlyUnitsCoordinates = new HashSet<HexCoordinates> { startPosition.Coordinates };

        // Act
        var reachabilityData = map.GetReachableHexesForPosition(
            startPosition,
            movementPoints,
            canMoveBackward: false,
            movementType: movementType,
            new HashSet<HexCoordinates>(),
            friendlyUnitsCoordinates,
            2,
            2,
            0);
        
        // Assert
        reachabilityData.ForwardReachableHexes.ShouldContain(t => t.Coordinates == startPosition.Coordinates);
        reachabilityData.BackwardReachableHexes.ShouldBeEmpty();
    }
    
    [Fact]
    public void GetReachableHexesForPosition_ForwardMovement_RespectsMaxLevelChange()
    {
        // Arrange
        var map = new BattleMapFactory().GenerateMap(3, 3,
            new SingleTerrainGenerator(3, 3, new ClearTerrain()));

        var hex2 = new Hex(new HexCoordinates(2, 2), level: 3); // 3-level change exceeds the max of 2
        hex2.AddTerrain(new ClearTerrain());
        ((BattleMap)map).AddHex(hex2);
        
        var startPosition = new HexPosition(new HexCoordinates(2, 1), HexDirection.Bottom);

        // Act - Forward movement should respect max level change of 2
        var reachabilityData = map.GetReachableHexesForPosition(
            startPosition,
            movementPoints: 10,
            canMoveBackward: false,
            movementType: MovementType.Walk,
            new HashSet<HexCoordinates>(),
            new HashSet<HexCoordinates>(), 2,
            2,
            0);

        // Assert
        reachabilityData.ForwardReachableHexes.Select(x => x.Coordinates).ShouldNotContain(new HexCoordinates(2, 2), 
            "Hex with 3-level change should not be reachable for forward movement");
        reachabilityData.ForwardReachableHexes.Count.ShouldBe(8);
    }
    
    [Fact]
    public void GetReachableHexesForPosition_BackwardMovement_OnlySameLevelHexes()
    {
        // Arrange
        var map = new BattleMapFactory().GenerateMap(3, 3,
            new SingleTerrainGenerator(3, 3, new ClearTerrain()));
        
        var raisedHex = new Hex(new HexCoordinates(2, 2), level: 1);
        raisedHex.AddTerrain(new ClearTerrain());
        ((BattleMap)map).AddHex(raisedHex);
        
        var startPosition = new HexPosition(new HexCoordinates(2, 1), HexDirection.Top);

        // Act
        var reachabilityData = map.GetReachableHexesForPosition(
            startPosition,
            movementPoints: 10,
            canMoveBackward: true,
            movementType: MovementType.Walk,
            new HashSet<HexCoordinates>(),
            new HashSet<HexCoordinates>(), 2,
            2,
            0);

        // Assert
        // Backward: (2,2) is not reachable
        reachabilityData.BackwardReachableHexes.Select(x => x.Coordinates).ShouldNotContain(new HexCoordinates(2, 2));
        reachabilityData.BackwardReachableHexes.Count.ShouldBe(8);
    }

    [Fact]
    public void GetPathsToHexWithAllFacings_ForwardMovement_RespectsMaxLevelChange2()
    {
        // Arrange - Create a map with steep elevation
        var map = (BattleMap)new BattleMapFactory().CreateEmpty(2, 1);
        
        var hex1 = new Hex(new HexCoordinates(1, 1), level: 0);
        hex1.AddTerrain(new ClearTerrain());
        map.AddHex(hex1);
        
        var hex2 = new Hex(new HexCoordinates(2, 1), level: 3); // 3-level change
        hex2.AddTerrain(new ClearTerrain());
        map.AddHex(hex2);

        var startPosition = new HexPosition(new HexCoordinates(1, 1), HexDirection.TopRight);
        var targetHex = new HexCoordinates(2, 1);
        var reachabilityData = new ReachableArea([], []); // Not reachable due to level restriction

        // Act
        var paths = map.GetPathsToHexWithAllFacings(
            startPosition,
            targetHex,
            MovementType.Walk,
            movementPoints: 10,
            reachabilityData, 2,
            2,
            0);

        // Assert
        paths.ShouldBeEmpty("No paths should exist when hex is not reachable due to level change");
    }

    [Fact]
    public void GetPathsToHexWithAllFacings_BackwardMovement_ProhibitsLevelChanges()
    {
        // Arrange - Create a map with elevation
        var map = (BattleMap)new BattleMapFactory().CreateEmpty(2, 1);
        
        var hex1 = new Hex(new HexCoordinates(1, 1), level: 0);
        hex1.AddTerrain(new ClearTerrain());
        map.AddHex(hex1);
        
        var hex2 = new Hex(new HexCoordinates(2, 1), level: 1); // 1-level change
        hex2.AddTerrain(new ClearTerrain());
        map.AddHex(hex2);

        var startPosition = new HexPosition(new HexCoordinates(2, 1), HexDirection.BottomRight);
        var targetHex = new HexCoordinates(1, 1);
        
        // Target is backward and has level change
        var reachabilityData = new ReachableArea([], [new HexReachabilityData(targetHex, HexSurface.Ground, 0)]);

        // Act
        var paths = map.GetPathsToHexWithAllFacings(
            startPosition,
            targetHex,
            MovementType.Walk,
            movementPoints: 10,
            reachabilityData, 2,
            2,
            0);

        // Assert - No paths because backward movement can't change levels
        paths.ShouldBeEmpty("No backward paths should exist when target has different level");
    }

    [Fact]
    public void GetReachableHexesForPosition_JumpMovement_ReachesHexesWithinJumpCeiling()
    {
        // Arrange - Levels are within the ceiling of start level 0 + 2 Jumping MP
        var map = (BattleMap)new BattleMapFactory().CreateEmpty(3, 1);
        
        var hex1 = new Hex(new HexCoordinates(1, 1), level: 0);
        hex1.AddTerrain(new ClearTerrain());
        map.AddHex(hex1);
        
        var hex2 = new Hex(new HexCoordinates(2, 1), level: 2);
        hex2.AddTerrain(new ClearTerrain());
        map.AddHex(hex2);
        
        var hex3 = new Hex(new HexCoordinates(3, 1), level: 2);
        hex3.AddTerrain(new ClearTerrain());
        map.AddHex(hex3);

        var startPosition = new HexPosition(new HexCoordinates(1, 1), HexDirection.Top);

        // Act
        var reachabilityData = map.GetReachableHexesForPosition(
            startPosition,
            movementPoints: 2,
            canMoveBackward: false,
            movementType: MovementType.Jump,
            new HashSet<HexCoordinates>(),
            new HashSet<HexCoordinates>(), 2,
            2,
            0);

        // Assert - The wrapper passes jump reachability through unchanged
        reachabilityData.AllReachableHexes.Select(x => x.Coordinates).ShouldContain(new HexCoordinates(2, 1));
        reachabilityData.AllReachableHexes.Select(x => x.Coordinates).ShouldContain(new HexCoordinates(3, 1));
        reachabilityData.BackwardReachableHexes.ShouldBeEmpty();
    }

    [Fact]
    public void GetReachableHexesForPosition_JumpMovement_UsesHexHighestSurface()
    {
        var map = (BattleMap)new BattleMapFactory().CreateEmpty(3, 1);
        var hex1 = new Hex(new HexCoordinates(1, 1), level: 0);
        hex1.AddTerrain(new ClearTerrain());
        map.AddHex(hex1);
        var hex2 = new Hex(new HexCoordinates(2, 1), level: 0);
        hex2.AddTerrain(new BridgeTerrain(1, 0));
        map.AddHex(hex2);
        var hex3 = new Hex(new HexCoordinates(3, 1), level: 0);
        hex3.AddTerrain(new ClearTerrain());
        map.AddHex(hex3);

        var startPosition = new HexPosition(new HexCoordinates(1, 1), HexDirection.Top);

        var reachabilityData = map.GetReachableHexesForPosition(
            startPosition,
            movementPoints: 2,
            canMoveBackward: false,
            movementType: MovementType.Jump,
            new HashSet<HexCoordinates>(),
            new HashSet<HexCoordinates>(),
            2,
            2,
            0);

        reachabilityData.ForwardReachableHexes.Count.ShouldBeGreaterThan(0);
        var bridgeHexEntry = reachabilityData.ForwardReachableHexes.Single(t => t.Coordinates == new HexCoordinates(2, 1));
        bridgeHexEntry.Surface.ShouldBe(HexSurface.Bridge, "Bridge hex should use Bridge as highest surface");
        var groundHexEntry = reachabilityData.ForwardReachableHexes.Single(t => t.Coordinates == new HexCoordinates(3, 1));
        groundHexEntry.Surface.ShouldBe(HexSurface.Ground, "Clear hex should use Ground as highest surface");
    }

    [Theory]
    [InlineData(MovementType.Walk)]
    [InlineData(MovementType.Run)]
    [InlineData(MovementType.Jump)]
    public void GetReachableHexesForPosition_PreservesStartHexSurface_ForAllMovementTypes(MovementType movementType)
    {
        var map = new BattleMapFactory()
            .GenerateMap(3, 3, new SingleTerrainGenerator(3, 3, new ClearTerrain()));
        var startPosition = new HexPosition(new HexCoordinates(2, 2), HexDirection.Top, HexSurface.Bridge);

        var reachabilityData = map.GetReachableHexesForPosition(
            startPosition,
            movementPoints: 5,
            canMoveBackward: false,
            movementType: movementType,
            new HashSet<HexCoordinates>(),
            new HashSet<HexCoordinates> { startPosition.Coordinates },
            2,
            2,
            0);

        reachabilityData.ForwardReachableHexes.ShouldContain(t =>
            t.Coordinates == startPosition.Coordinates && t.Surface == HexSurface.Bridge && t.Cost == 0);
    }
    
    [Fact]
    public void GetReachableHexesForUnit_ForwardMovement_IncludesHexWithInsufficientBridgeClearanceByClimbing()
    {
        var map = (BattleMap)new BattleMapFactory().CreateEmpty(2, 1);
        var hex1 = new Hex(new HexCoordinates(1, 1));
        hex1.AddTerrain(new ClearTerrain());
        map.AddHex(hex1);
        var hex2 = new Hex(new HexCoordinates(2, 1));
        hex2.AddTerrain(new BridgeTerrain(1, 0));
        map.AddHex(hex2);

        var unit = Substitute.For<IUnit>();
        unit.Position.Returns(new HexPosition(new HexCoordinates(1, 1), HexDirection.BottomRight));
        unit.GetMovementPoints(MovementType.Walk).Returns(5);
        unit.CanMoveBackward(MovementType.Walk).Returns(false);
        unit.Height.Returns(2);
        unit.MaxLevelChangeForward.Returns(2);

        var reachabilityData = map.GetReachableHexesForUnit(
            unit, MovementType.Walk,
            new HashSet<HexCoordinates>(),
            new HashSet<HexCoordinates>());

        reachabilityData.ForwardReachableHexes.Select(x => x.Coordinates).ShouldContain(new HexCoordinates(2, 1),
            "Hex with bridge clearance 1 should be reachable by unit height 2 via climbing onto the bridge");
    }

    [Fact]
    public void GetReachableHexesForUnit_ForwardMovement_IncludesHexWithSufficientBridgeClearance()
    {
        var map = (BattleMap)new BattleMapFactory().CreateEmpty(2, 1);
        var hex1 = new Hex(new HexCoordinates(1, 1));
        hex1.AddTerrain(new ClearTerrain());
        map.AddHex(hex1);
        var hex2 = new Hex(new HexCoordinates(2, 1));
        hex2.AddTerrain(new BridgeTerrain(1, 0));
        map.AddHex(hex2);

        var unit = Substitute.For<IUnit>();
        unit.Position.Returns(new HexPosition(new HexCoordinates(1, 1), HexDirection.BottomRight));
        unit.GetMovementPoints(MovementType.Walk).Returns(5);
        unit.CanMoveBackward(MovementType.Walk).Returns(false);
        unit.Height.Returns(1);
        unit.MaxLevelChangeForward.Returns(2);

        var reachabilityData = map.GetReachableHexesForUnit(
            unit, MovementType.Walk,
            new HashSet<HexCoordinates>(),
            new HashSet<HexCoordinates>());

        reachabilityData.ForwardReachableHexes.Select(x => x.Coordinates).ShouldContain(new HexCoordinates(2, 1),
            "Hex with bridge clearance 1 should be reachable by unit height 1");
    }

    [Fact]
    public void GetReachableHexesForUnit_RoadToBridgeMovement_BypassesClearanceCheck()
    {
        var map = (BattleMap)new BattleMapFactory().CreateEmpty(2, 1);
        var hex1 = new Hex(new HexCoordinates(1, 1));
        hex1.AddTerrain(new RoadTerrain());
        map.AddHex(hex1);
        var hex2 = new Hex(new HexCoordinates(2, 1));
        hex2.AddTerrain(new BridgeTerrain(1, 0));
        map.AddHex(hex2);

        var unit = Substitute.For<IUnit>();
        unit.Position.Returns(new HexPosition(new HexCoordinates(1, 1), HexDirection.BottomRight));
        unit.GetMovementPoints(MovementType.Walk).Returns(5);
        unit.CanMoveBackward(MovementType.Walk).Returns(false);
        unit.Height.Returns(3);
        unit.MaxLevelChangeForward.Returns(2);

        var reachabilityData = map.GetReachableHexesForUnit(
            unit, MovementType.Walk,
            new HashSet<HexCoordinates>(),
            new HashSet<HexCoordinates>());

        reachabilityData.ForwardReachableHexes.Select(x => x.Coordinates).ShouldContain(new HexCoordinates(2, 1),
            "Road-to-bridge movement should bypass clearance check regardless of unit height");
    }

    [Fact]
    public void GetPathsToHexWithAllFacings_EnteringBridgeOverWater_DoesNotIncludeWaterCost_WhenUnitUsesBridgeSurface()
    {
        // Reproduces movement step 0402:3 -> 0403:3 from the bridge-over-water edge case:
        // water depth 1 with bridge clearance 1 forces a height-2 mech onto the bridge surface,
        // so entering the hex should not also charge water terrain cost.
        var map = (BattleMap)new BattleMapFactory().CreateEmpty(6, 6);

        var approachHex = new Hex(new HexCoordinates(4, 2));
        approachHex.AddTerrain(new ClearTerrain());
        map.AddHex(approachHex);

        var bridgeOverWaterHex = new Hex(new HexCoordinates(4, 3));
        bridgeOverWaterHex.AddTerrain(new WaterTerrain(-1));
        bridgeOverWaterHex.AddTerrain(new BridgeTerrain(0, 0));
        map.AddHex(bridgeOverWaterHex);

        var continuationHex = new Hex(new HexCoordinates(4, 4));
        continuationHex.AddTerrain(new WaterTerrain(-1));
        continuationHex.AddTerrain(new BridgeTerrain(0, 0));
        map.AddHex(continuationHex);

        var startPosition = new HexPosition(new HexCoordinates(4, 2), HexDirection.Bottom);
        var targetHex = new HexCoordinates(4, 3);
        var reachabilityData = map.GetReachableHexesForPosition(
            startPosition,
            movementPoints: 10,
            canMoveBackward: false,
            movementType: MovementType.Walk,
            new HashSet<HexCoordinates>(),
            new HashSet<HexCoordinates>(),
            unitHeight: 2,
            maxLevelChangeForward: 2,
            maxLevelChangeBackward: 0);

        var paths = map.GetPathsToHexWithAllFacings(
            startPosition,
            targetHex,
            MovementType.Walk,
            movementPoints: 10,
            reachabilityData,
            unitHeight: 2,
            maxLevelChangeForward: 2,
            maxLevelChangeBackward: 0,
            targetSurface: HexSurface.Bridge);

        paths.ShouldNotBeEmpty();
        var path = paths[HexDirection.Bottom];
        var bridgeEntrySegment = path.Segments
            .First(s => s.From.Coordinates != s.To.Coordinates && s.To.Coordinates == targetHex);

        bridgeEntrySegment.To.Surface.ShouldBe(HexSurface.Bridge);
        bridgeEntrySegment.Costs
            .Any(c => c is TerrainMovementCost { TerrainId: MakaMekTerrains.Water })
            .ShouldBeFalse("Water cost should not apply when the unit enters on the bridge surface");
        bridgeEntrySegment.Costs
            .Any(c => c is TerrainMovementCost { TerrainId: MakaMekTerrains.Bridge, Value: 0 })
            .ShouldBeTrue();
        bridgeEntrySegment.Cost.ShouldBe(1, "Bridge entry should cost only the base hex entry MP");
    }

    [Fact]
    public void GetDfaAirborneBaseLevel_UsesTheHigherOfTheTwoReferenceLevels()
    {
        // Arrange - the target hex is higher than the approach hex
        var map = CreateFlatMap(5, 5);
        map.GetHex(new HexCoordinates(3, 4))!.WithLevel(2);
        var approach = new HexPosition(new HexCoordinates(3, 3), HexDirection.Top);
        var target = new HexPosition(new HexCoordinates(3, 4), HexDirection.Top);

        // Act & Assert
        map.GetDfaAirborneBaseLevel(approach, target, RulesProvider.GetDfaAirborneBaseOffset()).ShouldBe(4);
        map.GetDfaAirborneBaseLevel(target, approach, RulesProvider.GetDfaAirborneBaseOffset()).ShouldBe(4,
            "the formula is symmetric: the higher hex wins");
    }

    [Fact]
    public void GetDfaAirborneBaseLevel_ApproachHigherThanTarget()
    {
        // Arrange
        var map = CreateFlatMap(5, 5);
        map.GetHex(new HexCoordinates(3, 3))!.WithLevel(3);
        var approach = new HexPosition(new HexCoordinates(3, 3), HexDirection.Top);
        var target = new HexPosition(new HexCoordinates(3, 4), HexDirection.Top);

        // Act & Assert
        map.GetDfaAirborneBaseLevel(approach, target, RulesProvider.GetDfaAirborneBaseOffset()).ShouldBe(5);
    }

    [Fact]
    public void GetDfaAirborneBaseLevel_UsesTheBridgeDeckReferenceLevel()
    {
        // Arrange - the target hex has a bridge over deep water; the deck is the reference
        var map = CreateFlatMap(5, 5);
        var targetHex = map.GetHex(new HexCoordinates(3, 4))!;
        targetHex.AddTerrain(new WaterTerrain(-2));
        targetHex.AddTerrain(new BridgeTerrain(2, 0));
        var approach = new HexPosition(new HexCoordinates(3, 3), HexDirection.Top);
        var target = new HexPosition(new HexCoordinates(3, 4), HexDirection.Top,
            HexSurface.Bridge);

        // Act & Assert
        map.GetDfaAirborneBaseLevel(approach, target, RulesProvider.GetDfaAirborneBaseOffset()).ShouldBe(4,
            "a bridge deck is the reference level, not the riverbed or the raw water surface");
    }

    [Fact]
    public void GetDfaAirborneBaseLevel_UsesTheWaterSurfaceFromTheApproachHex()
    {
        // Arrange - the approach hex is water; its surface (level) is the reference, not the bed
        var map = CreateFlatMap(5, 5);
        var approachHex = map.GetHex(new HexCoordinates(3, 3))!;
        approachHex.AddTerrain(new WaterTerrain(-2));
        var approach = new HexPosition(new HexCoordinates(3, 3), HexDirection.Top);
        var target = new HexPosition(new HexCoordinates(3, 4), HexDirection.Top);

        // Act & Assert
        map.GetDfaAirborneBaseLevel(approach, target, RulesProvider.GetDfaAirborneBaseOffset()).ShouldBe(2,
            "water contributes its surface level, never the riverbed (which would be -2)");
    }

    [Fact]
    public void GetDfaAirborneBaseLevel_ReturnsNull_WhenAHexIsMissing()
    {
        // Arrange
        var map = CreateFlatMap(5, 5);
        var approach = new HexPosition(new HexCoordinates(3, 3), HexDirection.Top);
        var offMapTarget = new HexPosition(new HexCoordinates(9, 9), HexDirection.Top);

        // Act & Assert
        map.GetDfaAirborneBaseLevel(approach, offMapTarget, RulesProvider.GetDfaAirborneBaseOffset()).ShouldBeNull();
        map.GetDfaAirborneBaseLevel(offMapTarget, approach, RulesProvider.GetDfaAirborneBaseOffset()).ShouldBeNull();
    }

    [Fact]
    public void GetReachableMovement_WithoutMovementPoints_ReturnsEmptyArea()
    {
        // Arrange
        var map = CreateFlatMap(5, 5);
        var unit = Substitute.For<IUnit>();
        unit.GetMovementPoints(MovementType.Walk).Returns(0);
        var path = MovementPath.CreateSingleSegmentPath(
            new HexPosition(new HexCoordinates(1, 1), HexDirection.Top));

        // Act
        var reachable = map.GetReachableMovement(
            unit, path, new HashSet<HexCoordinates>(), new HashSet<HexCoordinates>());

        // Assert
        reachable.RemainingMovementPoints.ShouldBe(0);
        reachable.Area.AllReachableCoordinates.ShouldBeEmpty();
    }

    [Fact]
    public void GetReachableMovement_ForProneMech_ReturnsEmptyAreaWithRemainingPoints()
    {
        // Arrange
        var map = CreateFlatMap(5, 5);
        var mech = new MechFactory(
                new TotalWarfareRulesProvider(),
                new ClassicBattletechComponentProvider(),
                Substitute.For<ILocalizationService>())
            .Create(MechFactoryTests.CreateDummyMechData());
        var position = new HexPosition(new HexCoordinates(1, 1), HexDirection.Top);
        mech.Deploy(position, null);
        mech.SetProne();
        var path = MovementPath.CreateSingleSegmentPath(position, MovementType.Walk);

        // Act
        var reachable = map.GetReachableMovement(
            mech, path, new HashSet<HexCoordinates>(), new HashSet<HexCoordinates>());

        // Assert
        reachable.RemainingMovementPoints.ShouldBeGreaterThan(0);
        reachable.Area.AllReachableCoordinates.ShouldBeEmpty();
    }

    [Fact]
    public void GetPathsToHex_WithNoReachableArea_ReturnsNoPaths()
    {
        // Arrange
        var map = CreateFlatMap(5, 5);
        var unit = Substitute.For<IUnit>();
        var path = MovementPath.CreateSingleSegmentPath(
            new HexPosition(new HexCoordinates(1, 1), HexDirection.Top));
        var area = new ReachableArea([], []);

        // Act
        var paths = map.GetPathsToHex(
            unit, path, area, new HashSet<HexCoordinates>(),
            new HexCoordinates(1, 2), null, 0);

        // Assert
        paths.ShouldBeEmpty();
    }

    private static BattleMap CreateFlatMap(int width, int height)
    {
        var map = (BattleMap)new BattleMapFactory().CreateEmpty(width, height);
        for (var q = 1; q <= width; q++)
        {
            for (var r = 1; r <= height; r++)
            {
                map.AddHex(new Hex(new HexCoordinates(q, r)));
            }
        }

        return map;
    }
}
