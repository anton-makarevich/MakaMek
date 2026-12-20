using Sanet.MakaMek.Map.Exceptions;
using Sanet.MakaMek.Map.Factories;
using Sanet.MakaMek.Map.Generators;
using Sanet.MakaMek.Map.Models;
using Sanet.MakaMek.Map.Models.MovementCosts;
using Sanet.MakaMek.Map.Models.Terrains;
using Shouldly;

namespace Sanet.MakaMek.Map.Tests.Models;

public class BattleMapTests
{
    private static readonly IBattleMapFactory BattleMapFactory = new BattleMapFactory();
    [Fact]
    public void Constructor_SetsWidthAndHeight()
    {
        // Arrange & Act
        const int width = 5;
        const int height = 4;
        var sut = new BattleMap(width, height);

        // Assert
        sut.Width.ShouldBe(width);
        sut.Height.ShouldBe(height);
    }

    [Fact]
    public void AddHex_StoresHexInMap()
    {
        // Arrange
        var sut = new BattleMap(1, 1);
        var hex = new Hex(new HexCoordinates(1, 1));

        // Act
        sut.AddHex(hex);

        // Assert
        sut.GetHex(hex.Coordinates).ShouldBe(hex);
    }

    [Theory]
    [InlineData(-1, 0)]  // Left of the sut
    [InlineData(2, 0)]   // Right of the sut
    [InlineData(0, -1)]  // Above the sut
    [InlineData(0, 2)]   // Below the sut
    public void AddHex_OutsideMapBoundaries_ThrowsException(int q, int r)
    {
        // Arrange
        var sut = new BattleMap(2, 2);
        var hex = new Hex(new HexCoordinates(q, r));

        // Act & Assert
        var ex =Should.Throw<HexOutsideOfMapBoundariesException>(()=>sut.AddHex(hex));
        ex.Coordinates.ShouldBe(hex.Coordinates);
        ex.MapWidth.ShouldBe(2); 
        ex.MapHeight.ShouldBe(2);
    }

    [Fact]
    public void FindPath_WithFacingChanges_ConsidersTurningCost()
    {
        // Arrange
        var sut = new BattleMap(3, 1);
        var start = new HexPosition(new HexCoordinates(1, 1), HexDirection.Top);
        var target = new HexPosition(new HexCoordinates(3, 1), HexDirection.Bottom);

        // Add hexes with clear terrain
        for (var q = 1; q <= 3; q++)
        {
            var hex = new Hex(new HexCoordinates(q, 1));
            hex.AddTerrain(new ClearTerrain());
            sut.AddHex(hex);
        }

        // Act
        var path = sut.FindPath(start, target, MovementType.Walk, 10, 1);

        // Assert
        path.ShouldNotBeNull();
        path.Segments.Count.ShouldBe(7); // Should include direction changes
        path.Segments.Select(p => (p.To.Coordinates, p.To.Facing)).ShouldBe([
            (new HexCoordinates(1, 1), HexDirection.TopRight),
            (new HexCoordinates(1, 1), HexDirection.BottomRight),
            (new HexCoordinates(2, 1), HexDirection.BottomRight),
            (new HexCoordinates(2, 1), HexDirection.TopRight),
            (new HexCoordinates(3, 1), HexDirection.TopRight),
            (new HexCoordinates(3, 1), HexDirection.BottomRight),
            (new HexCoordinates(3, 1), HexDirection.Bottom)
        ]);
    }

    [Fact]
    public void GetReachableHexes_WithClearTerrain_ReturnsCorrectHexes()
    {
        // Arrange
        var sut = BattleMapFactory.GenerateMap(5, 5,
            new SingleTerrainGenerator(5, 5, new ClearTerrain()));
        var start = new HexPosition(new HexCoordinates(3, 3), HexDirection.Top);

        // Act
        var reachable = sut.GetReachableHexes(start, 2, 1).ToList();

        // Assert
        reachable.Count.ShouldBe(5); // 
        reachable.All(h => h.Cost <= 2).ShouldBeTrue();
        reachable.Count(h => h.Cost == 1).ShouldBe(1); // 6 adjacent hexes
        reachable.Count(h => h.Cost == 2).ShouldBe(3); // 12 hexes at distance 2
    }

    [Fact]
    public void GetReachableHexes_WithMixedTerrain_ConsidersTerrainCosts()
    {
        // Arrange
        var sut = BattleMapFactory.GenerateMap(2, 2,
            new SingleTerrainGenerator(2, 2, new ClearTerrain()));
        var start = new HexPosition(new HexCoordinates(1, 1), HexDirection.Bottom);

        // Add clear terrain hex
        var clearHex = sut.GetHex(new HexCoordinates(2, 1))!;

        // Add heavy woods hex
        var woodsHex = new Hex(new HexCoordinates(1, 2));
        woodsHex.AddTerrain(new HeavyWoodsTerrain());
        sut.AddHex(woodsHex);

        // Act
        var reachable = sut.GetReachableHexes(start, 2, 1).ToList();

        // Assert
        reachable.Count.ShouldBe(2); // Only the clear hex should be reachable
        reachable.Last().Coordinates.ShouldBe(clearHex.Coordinates);
    }

    [Fact]
    public void GetLineOfSight_WithClearPath_HasLineOfSightTrue()
    {
        // Arrange
        var sut = new BattleMap(4, 1);
        var start = new HexCoordinates(1, 1);
        var end = new HexCoordinates(4, 1);

        // Add clear terrain hexes
        for (var q = 1; q <= 4; q++)
        {
            var hex = new Hex(new HexCoordinates(q, 1));
            hex.AddTerrain(new ClearTerrain());
            sut.AddHex(hex);
        }

        // Act
        var result = sut.GetLineOfSight(start, end, 2, isHeightlessQuery: true);

        // Assert
        result.HasLineOfSight.ShouldBeTrue();
    }
    
    [Fact]
    public void GetLineOfSight_WithMissingFromHex_ReturnsBlockedLos()
    {
        // Arrange
        var sut = new BattleMap(4, 1);
        var start = new HexCoordinates(1, 1);
        var end = new HexCoordinates(4, 1);
        sut.AddHex(new Hex(end));

        // Act
        var result = sut.GetLineOfSight(start, end, 2);

        // Assert
        result.HasLineOfSight.ShouldBeFalse();
        result.BlockReason.ShouldBe(LineOfSightBlockReason.InvalidCoordinates);
        result.BlockingHexCoordinates.ShouldBe(start);
    }
    
    [Fact]
    public void GetLineOfSight_WithMissingToHex_ReturnsBlockedLos()
    {
        // Arrange
        var sut = new BattleMap(4, 1);
        var start = new HexCoordinates(1, 1);
        var end = new HexCoordinates(4, 1);
        sut.AddHex(new Hex(start));

        // Act
        var result = sut.GetLineOfSight(start, end, 2);

        // Assert
        result.HasLineOfSight.ShouldBeFalse();
        result.BlockReason.ShouldBe(LineOfSightBlockReason.InvalidCoordinates);
        result.BlockingHexCoordinates.ShouldBe(end);
    }
    
    [Fact]
    public void GetLineOfSight_WithMissingHexInBetween_ReturnsBlockedLos()
    {
        // Arrange
        var sut = new BattleMap(1, 4);
        var start = new HexCoordinates(1, 1);
        var end = new HexCoordinates(1, 4);
        sut.AddHex(new Hex(start));
        sut.AddHex(new Hex(end));

        // Act
        var result = sut.GetLineOfSight(start, end, 2);

        // Assert
        result.HasLineOfSight.ShouldBeFalse();
        result.BlockReason.ShouldBe(LineOfSightBlockReason.InvalidCoordinates);
        result.BlockingHexCoordinates.ShouldBe(new HexCoordinates(1, 2));
    }

    [Fact]
    public void GetLineOfSight_WithBlockingTerrain_HasLineOfSightFalse()
    {
        // Arrange
        var sut = new BattleMap(4, 1);
        var start = new HexCoordinates(1, 1);
        var end = new HexCoordinates(4, 1);

        // Add clear terrain hexes
        for (var q = 1; q <= 4; q++)
        {
            var hex = new Hex(new HexCoordinates(q, 1));
            hex.AddTerrain(new ClearTerrain());
            sut.AddHex(hex);
        }

        // Add blocking heavy woods in the middle
        var blockingHex = new Hex(new HexCoordinates(2, 1), 2); // Higher base level
        blockingHex.AddTerrain(new HeavyWoodsTerrain()); // Adds 2 more levels
        sut.AddHex(blockingHex);

        // Act
        var result = sut.GetLineOfSight(start, end, 2);

        // Assert
        result.HasLineOfSight.ShouldBeFalse();
    }

    [Fact]
    public void GetReachableHexes_WithComplexTerrainAndFacing_ReachesHexThroughClearPath()
    {
        // Arrange
        var sut = BattleMapFactory.GenerateMap(11, 9,
            new SingleTerrainGenerator(11, 9, new ClearTerrain())); // Size to fit all hexes (0-10, 0-8)

        // Heavy Woods
        var heavyWoodsCoords = new[]
        {
            (4, 7), (5, 7), (6, 8),
            (8, 3), (9, 3), (8, 4), (9, 4),
            (9, 8), (10, 6)
        };
        foreach (var (q, r) in heavyWoodsCoords)
        {
            var hex = sut.GetHex(new HexCoordinates(q, r));
            hex!.RemoveTerrain(MakaMekTerrains.Clear);
            hex.AddTerrain(new HeavyWoodsTerrain());
        }

        // Light Woods
        var lightWoodsCoords = new[]
        {
            (4, 6), (9, 6), (9, 7), (10, 7)
        };
        foreach (var (q, r) in lightWoodsCoords)
        {
            var hex = sut.GetHex(new HexCoordinates(q, r));
            hex!.RemoveTerrain(MakaMekTerrains.Clear);
            hex.AddTerrain(new LightWoodsTerrain());
        }

        // Starting position: 9,5 facing bottom-left (direction 4)
        var start = new HexPosition(new HexCoordinates(9, 5), HexDirection.BottomLeft);
        const int maxMp = 5;

        // Act
        var reachableHexes = sut.GetReachableHexes(start, maxMp, 1).ToList();

        // Assert
        var targetHex = new HexCoordinates(7, 8);
        reachableHexes.ShouldContain(x => x.Coordinates == targetHex,
            "Hex (7,8) should be reachable through path: (9,5)->(8,5)->(7,6)->[turn]->(7,7)->(7,8)");

        // Verify the path exists and respects movement points
        var path = sut.FindPath(
            start,
            new HexPosition(targetHex, HexDirection.Bottom),
            MovementType.Walk,
            maxMp,
            1);

        path.ShouldNotBeNull("A valid path should exist to reach (7,8)");

        path.Segments.Count.ShouldBeLessThanOrEqualTo(maxMp + 1,
            "Path length should not exceed maxMP + 1 (including start position)");

        var pathCoords = path.Segments.Select(p => p.To.Coordinates).Distinct().ToList();
        pathCoords.ShouldContain(new HexCoordinates(8, 5), "Path should go through (8,5)");
        pathCoords.ShouldContain(new HexCoordinates(7, 6), "Path should go through (7,6)");
        pathCoords.ShouldContain(new HexCoordinates(7, 7), "Path should go through (7,7)");
        pathCoords.ShouldContain(targetHex, "Path should reach (7,8)");
    }

    [Fact]
    public void GetReachableHexes_WithProhibitedHexes_ExcludesProhibitedHexes()
    {
        // Arrange
        var sut = BattleMapFactory.GenerateMap(3, 3,
            new SingleTerrainGenerator(3,3, new ClearTerrain()));
        var start = new HexPosition(new HexCoordinates(2, 2), HexDirection.Top);

        // Create prohibited hexes - block two adjacent hexes
        var prohibitedHexes = new HashSet<HexCoordinates>
        {
            new(2, 1), // Hex above start
            new(3, 2)  // Hex to the right of start
        };

        // Act
        var reachable = sut.GetReachableHexes(start, 2, 1, prohibitedHexes).ToList();

        // Assert
        reachable.ShouldNotBeEmpty("Some hexes should be reachable");
        reachable.ShouldNotContain(h => prohibitedHexes.Contains(h.Coordinates), 
            "Prohibited hexes should not be included in reachable hexes");
    }

    [Fact]
    public void FindPath_WithProhibitedHexes_FindsAlternativePath()
    {
        // Arrange
        var sut = BattleMapFactory.GenerateMap(3, 3,
            new SingleTerrainGenerator(3,3, new ClearTerrain()));
        var start = new HexPosition(new HexCoordinates(1, 1), HexDirection.Bottom);
        var target = new HexPosition(new HexCoordinates(3, 3), HexDirection.Bottom);
        
        // Create prohibited hexes that block the direct path
        var prohibitedHexes = new HashSet<HexCoordinates>
        {
            new(2, 2),
            new(3, 2)
        };

        // Act
        var path = sut.FindPath(start, target, MovementType.Walk, 10, 1, prohibitedHexes);

        // Assert
        path.ShouldNotBeNull();
        var pathCoordinates = path.Segments.Select(p => p.To.Coordinates).ToList();
        foreach (var prohibitedHex in prohibitedHexes)
        {
            pathCoordinates.ShouldNotContain(prohibitedHex);
        }
        pathCoordinates.ShouldContain(new HexCoordinates(1, 2)); // Should go around through the left side
        pathCoordinates.ShouldContain(new HexCoordinates(2, 3));
    }

    [Fact]
    public void FindPath_WithTerrainCosts_ShouldConsiderMovementCosts()
    {
        // Arrange
        var sut = BattleMapFactory.GenerateMap(2, 5, 
            new SingleTerrainGenerator(2,5, new ClearTerrain()));
        var start = new HexPosition(new HexCoordinates(1, 1), HexDirection.Bottom);
        var target = new HexPosition(new HexCoordinates(1, 5), HexDirection.Bottom);

        // Add two possible paths:
        // Path 1 (direct but costly): Through heavy woods (1,1)->(1,2)->(1,3)->(1,4)->(1,5)
        //   Total cost: 3+3+3+1 = 10 MP (each heavy woods hex costs 1 entry + 2 terrain = 3)
        // Path 2 (longer but cheaper): Around through clear terrain (1,1)->(2,1)->(2,2)->(2,3)->(2,4)->(1,5)
        //   Total cost: 1+1+1+1+1 = 5 MP (each clear hex costs 1 entry + 0 terrain) + 4 MP (turns) = 9 MP

        // Add heavy woods on the direct path
        var woodsHexes = new[]
        {
            new HexCoordinates(1, 2),
            new HexCoordinates(1, 3),
            new HexCoordinates(1, 4)
        };

        foreach (var coord in woodsHexes)
        {
            var hex = new Hex(coord);
            hex.AddTerrain(new HeavyWoodsTerrain()); // Movement cost 3
            sut.AddHex(hex);
        }

        // Act
        var path = sut.FindPath(start, target, MovementType.Walk, 9, 1);

        // Assert
        path.ShouldNotBeNull("A path should exist within 9 movement points");
        
        // The path should go through clear terrain to avoid heavy woods
        var pathCoords = path.Segments.Select(p => p.To.Coordinates).Distinct().ToList();
        pathCoords.ShouldContain(new HexCoordinates(2, 1), "Path should go through clear terrain at (2,1)");
        pathCoords.ShouldContain(new HexCoordinates(2, 2), "Path should go through clear terrain at (2,2)");
        pathCoords.ShouldContain(new HexCoordinates(2, 3), "Path should go through clear terrain at (2,3)");
        pathCoords.ShouldContain(new HexCoordinates(2, 4), "Path should go through clear terrain at (2,4)");
        woodsHexes.ShouldNotContain(coord => pathCoords.Contains(coord), 
            "Path should avoid all heavy woods hexes");

        // Verify path costs
        var totalCost = path.Segments.Sum(s => s.Cost);
        totalCost.ShouldBe(9, "Total path cost should be 9 MP (5 MP for movement + 4 MP for turns)");
        
        // Verify movement costs
        var movementSegments = path.Segments.Where(s => s.From.Coordinates != s.To.Coordinates).ToList();
        movementSegments.ShouldAllBe(s => s.Cost == 1, "All movement segments should cost 1 MP as they go through clear terrain");
        
        // Verify each movement segment contains both HexEnterMovementCost and TerrainMovementCost
        foreach (var segment in movementSegments)
        {
            segment.Costs.Any(c => c is HexEnterMovementCost).ShouldBeTrue("Each movement segment should have a hex entry cost");
            segment.Costs.Any(c => c is TerrainMovementCost).ShouldBeTrue("Each movement segment should have a terrain cost");
            segment.Costs.Sum(c => c.Value).ShouldBe(1);
        }
        
        // Verify turning costs
        var turnSegments = path.Segments.Where(s => s.From.Coordinates == s.To.Coordinates).ToList();
        turnSegments.Count.ShouldBe(4, "Should have 4 turns");
        turnSegments.ShouldAllBe(s => s.Cost==1, 
            "All turn segments should cost 1 MP");
    }

    [Fact]
    public void FindPath_WithCostBreakdown_ShowsEntryAndTerrainCostSeparately()
    {
        // Arrange
        var sut = BattleMapFactory.GenerateMap(2, 3,
            new SingleTerrainGenerator(2, 3, new ClearTerrain()));
        var start = new HexPosition(new HexCoordinates(1, 1), HexDirection.Bottom);
        var target = new HexPosition(new HexCoordinates(1, 3), HexDirection.Bottom);

        // Set light woods on the middle hex to get non-zero terrain cost
        var middleHex = sut.GetHex(new HexCoordinates(1, 2))!;
        middleHex.RemoveTerrain(MakaMekTerrains.Clear);
        middleHex.AddTerrain(new LightWoodsTerrain());

        // Act
        var path = sut.FindPath(start, target, MovementType.Walk, 10, 1);

        // Assert
        path.ShouldNotBeNull();

        // Get the movement segments (not turning in place)
        var movementSegments = path.Segments
            .Where(s => s.From.Coordinates != s.To.Coordinates).ToList();

        // The segment entering (1,2) with light woods should have both cost types
        var lightWoodsSegment = movementSegments
            .FirstOrDefault(s => s.To.Coordinates == new HexCoordinates(1, 2));
        lightWoodsSegment.ShouldNotBeNull();
        lightWoodsSegment.Costs.Any(c => c is HexEnterMovementCost { Value: 1 }).ShouldBeTrue();
        lightWoodsSegment.Costs.Any(c => c is TerrainMovementCost { TerrainId: MakaMekTerrains.LightWoods, Value: 1 }).ShouldBeTrue();
        lightWoodsSegment.Cost.ShouldBe(2); // 1 entry + 1 terrain
    }

    [Theory]
    [InlineData(typeof(ClearTerrain))] 
    [InlineData(typeof(LightWoodsTerrain))] 
    [InlineData(typeof(HeavyWoodsTerrain))] 
    public void GetJumpReachableHexes_WithDifferentTerrains_IgnoresTerrainCost(Type terrainType)
    {
        // Arrange
        var terrain = (Terrain)Activator.CreateInstance(terrainType)!;
        var sut = BattleMapFactory.GenerateMap(5, 5,
            new SingleTerrainGenerator(5, 5, terrain));
        var start = new HexCoordinates(3, 3);
        const int movementPoints = 2; 

        // Act
        var reachableHexes = sut.GetJumpReachableHexes(start, movementPoints).ToList();

        // Assert
        reachableHexes.Count.ShouldBe(19, 
            $"Should have 19 total reachable hexes with {terrainType.Name}");
        reachableHexes.ShouldContain(h => h.Coordinates == start && h.Cost == 0,
            "Should include start hex at zero cost");
        reachableHexes.All(h => h.Coordinates.DistanceTo(start) <= movementPoints).ShouldBeTrue(
            "All hexes should be within movement range");
        
        // Verify we have the correct number of hexes at each distance
        reachableHexes.Count(h => h.Coordinates.DistanceTo(start) == 1).ShouldBe(6, 
            "Should have 6 hexes at distance 1");
        reachableHexes.Count(h => h.Coordinates.DistanceTo(start) == 2).ShouldBe(12, 
            "Should have 12 hexes at distance 2");
    }

    [Fact]
    public void GetJumpReachableHexes_WithProhibitedHexes_ExcludesProhibitedHexes()
    {
        // Arrange
        var sut = BattleMapFactory.GenerateMap(5, 5,
            new SingleTerrainGenerator(5, 5, new ClearTerrain()));
        var start = new HexCoordinates(3, 3);
        const int movementPoints = 2;

        // Prohibit some adjacent hexes
        var prohibitedHexes = start.GetAllNeighbours().Take(3).ToHashSet();

        // Act
        var reachableHexes = sut.GetJumpReachableHexes(start, movementPoints, prohibitedHexes).ToList();

        // Assert
        foreach (var coordinates in prohibitedHexes)
        {
            reachableHexes.Select(h => h.Coordinates).ShouldNotContain(coordinates);
        }

        reachableHexes.All(h => h.Coordinates.DistanceTo(start) <= movementPoints).ShouldBeTrue();
    }

    [Fact]
    public void GetJumpReachableHexes_AtMapEdge_ReturnsOnlyValidHexes()
    {
        // Arrange
        var sut = BattleMapFactory.GenerateMap(3, 3,
            new SingleTerrainGenerator(3, 3, new ClearTerrain()));
        var start = new HexCoordinates(1, 1); // Corner hex
        const int movementPoints = 2;

        // Act
        var reachableHexes = sut.GetJumpReachableHexes(start, movementPoints).ToList();

        // Assert
        reachableHexes.Select(h => h.Coordinates).ShouldAllBe(h => 
                h.Q >= 1 && h.Q <= 3 && 
                h.R >= 1 && h.R <= 3, 
            "All hexes should be within sut boundaries (Q: 1-3, R: 1-3)");

        reachableHexes.ShouldAllBe(h => 
                h.Coordinates.DistanceTo(start) <= movementPoints,
            $"All hexes should be within {movementPoints} movement points from start");
    }

    [Theory]
    [InlineData(1, 1, 1, 2, 1, true)]  // Adjacent hex, within range
    [InlineData(1, 1, 1, 3, 2, true)]  // Two hexes away, within range
    [InlineData(1, 1, 1, 4, 2, false)] // Three hexes away, out of range
    public void FindJumpPath_ReturnsCorrectPath(int fromQ, int fromR, int toQ, int toR, int mp, bool shouldFindPath)
    {
        // Arrange
        var sut = BattleMapFactory.GenerateMap(5, 5, new SingleTerrainGenerator(5, 5, new HeavyWoodsTerrain()));
        var from = new HexPosition(new HexCoordinates(fromQ, fromR), HexDirection.Top);
        var to = new HexPosition(new HexCoordinates(toQ, toR), HexDirection.Bottom);

        // Act
        var path = sut.FindPath(from, to, MovementType.Jump, mp, 1);

        // Assert
        if (shouldFindPath)
        {
            path.ShouldNotBeNull("Path should be found within movement points");
            path.Segments.Count.ShouldBe(from.Coordinates.DistanceTo(to.Coordinates),
                "Path should have one segment per hex traversed");
            
            // Verify each segment costs 1 MP
            foreach (var pathSegment in path.Segments)
            {
                pathSegment.Cost.ShouldBe(1);
            }
            // Verify the path leads to the target
            path.Segments[^1].To.Coordinates.ShouldBe(to.Coordinates,
                "Path should end at target coordinates");
            path.Segments[^1].To.Facing.ShouldBe(to.Facing,
                "Path should end with target facing");
        }
        else
        {
            path.ShouldBeNull("Path should not be found when target is out of range");
        }
    }

    [Fact]
    public void FindJumpPath_IgnoresTerrainCosts()
    {
        // Arrange
        var sut = BattleMapFactory.GenerateMap(3, 3, new SingleTerrainGenerator(3, 3, new HeavyWoodsTerrain()));
        var from = new HexPosition(new HexCoordinates(1, 1), HexDirection.Top);
        var to = new HexPosition(new HexCoordinates(1, 2), HexDirection.Bottom);

        // Act
        var path = sut.FindPath(from, to, MovementType.Jump, 1, 1);

        // Assert
        path.ShouldNotBeNull("Path should be found regardless of terrain");
        path.Segments.Count.ShouldBe(1, "Path should have one segment for adjacent hex");
        path.Segments[0].Cost.ShouldBe(1, "Cost should be 1 regardless of terrain");
    }

    [Fact]
    public void FindJumpPath_ReturnsNullForInvalidPositions()
    {
        // Arrange
        var sut = BattleMapFactory.GenerateMap(2, 2, new SingleTerrainGenerator(2, 2, new ClearTerrain()));
        var from = new HexPosition(new HexCoordinates(1, 1), HexDirection.Top);
        var invalidTo = new HexPosition(new HexCoordinates(3, 3), HexDirection.Bottom);

        // Act
        var path = sut.FindPath(from, invalidTo, MovementType.Jump, 5, 1);

        // Assert
        path.ShouldBeNull("Path should be null for invalid target position");
    }

    [Fact]
    public void FindJumpPath_ReturnsNull_WhenMapHasNoHexDataInBounds()
    {
        // Arrange - the coordinates are inside the declared bounds but no hexes were added
        var sut = new BattleMap(3, 3);
        var from = new HexPosition(new HexCoordinates(1, 1), HexDirection.Top);
        var to = new HexPosition(new HexCoordinates(2, 1), HexDirection.Top);

        // Act
        var path = sut.FindPath(from, to, MovementType.Jump, 2, 1);

        // Assert
        path.ShouldBeNull("a jump needs real hex data to measure levels");
    }

    [Fact]
    public void IsOnMap_ReturnsTrueForValidCoordinates()
    {
        // Arrange
        var sut = BattleMapFactory.GenerateMap(5, 5,
            new SingleTerrainGenerator(5, 5, new ClearTerrain()));

        // Act
        var isOnMap = sut.IsOnMap(new HexCoordinates(3, 3));

        // Assert
        isOnMap.ShouldBeTrue();
    }
    
    [Fact]
    public void IsOnMap_ReturnsFalseForInvalidCoordinates()
    {
        // Arrange
        var sut = BattleMapFactory.GenerateMap(5, 5,
            new SingleTerrainGenerator(5, 5, new ClearTerrain()));

        // Act
        var isOnMap = sut.IsOnMap(new HexCoordinates(6, 6));

        // Assert
        isOnMap.ShouldBeFalse();
    }

    [Fact]
    public void FindPath_SameHex_ReturnsOnlyTurningSegments()
    {
        // Arrange
        var sut = new BattleMap(2, 2);
        var hex = new Hex(new HexCoordinates(1, 1));
        sut.AddHex(hex);
        var start = new HexPosition(hex.Coordinates, HexDirection.Top);
        var target = new HexPosition(hex.Coordinates, HexDirection.Bottom);

        // Act
        var path = sut.FindPath(start, target, MovementType.Walk, 3, 1);

        // Assert
        path.ShouldNotBeNull();
        path.Segments.Count.ShouldBe(3); // Should take 3 turns to rotate 180 degrees
        path.Segments.All(segment => segment.From.Coordinates == hex.Coordinates).ShouldBeTrue(); // All segments in the same hex
        path.Segments.All(segment => segment.To.Coordinates == hex.Coordinates).ShouldBeTrue();
        path.Segments.All(segment => segment.Cost == 1).ShouldBeTrue(); // Each turn costs 1
        path.Segments[^1].To.Facing.ShouldBe(HexDirection.Bottom); // Should end facing the target direction
    }

    [Fact]
    public void FindPath_SameHex_ExceedingMovementPoints_ReturnsNull()
    {
        // Arrange
        var sut = new BattleMap(2, 2);
        var hex = new Hex(new HexCoordinates(1, 1));
        sut.AddHex(hex);
        var start = new HexPosition(hex.Coordinates, HexDirection.Top);
        var target = new HexPosition(hex.Coordinates, HexDirection.Bottom);

        // Act
        var path = sut.FindPath(start, target, MovementType.Walk, 2, 1); // Only 2 movement points for 3 turns

        // Assert
        path.ShouldBeNull();
    }

    [Fact]
    public void FindPath_SameHex_DifferentSurfaces_ReturnsNull()
    {
        // Arrange
        var sut = new BattleMap(2, 2);
        var hex = new Hex(new HexCoordinates(1, 1));
        sut.AddHex(hex);
        var start = new HexPosition(hex.Coordinates, HexDirection.Top);
        var target = new HexPosition(hex.Coordinates, HexDirection.Bottom, HexSurface.Bridge);

        // Act
        var path = sut.FindPath(start, target, MovementType.Walk, 10, 1);

        // Assert
        path.ShouldBeNull();
    }

    [Fact]
    public void FindPath_LongestMode_SameHex_DifferentSurfaces_ReturnsNull()
    {
        // Arrange
        var sut = new BattleMap(2, 2);
        var hex = new Hex(new HexCoordinates(1, 1));
        sut.AddHex(hex);
        var start = new HexPosition(hex.Coordinates, HexDirection.Top);
        var target = new HexPosition(hex.Coordinates, HexDirection.Bottom, HexSurface.Bridge);

        // Act
        var path = sut.FindPath(start, target, MovementType.Walk, 10, 1, null, PathFindingMode.Longest);

        // Assert
        path.ShouldBeNull();
    }

    [Fact]
    public void FindPath_SameHex_NoTurningNeeded_ReturnsOneSegment_WithNoHexes_AndNoTurns()
    {
        // Arrange
        var sut = new BattleMap(2, 2);
        var hex = new Hex(new HexCoordinates(1, 1));
        sut.AddHex(hex);
        var position = new HexPosition(hex.Coordinates, HexDirection.Top);

        // Act
        var path = sut.FindPath(position, position, MovementType.Jump, 3, 1);

        // Assert
        path.ShouldNotBeNull();
        path.Segments.Count.ShouldBe(1);
        path.Hexes.Count.ShouldBe(1);
        path.HexesTraveled.ShouldBe(0);
        path.TurnsTaken.ShouldBe(0);
        path.TotalCost.ShouldBe(0);
    }

    [Fact]
    public void FindPath_SameHex_SameFacing_Walk_ReturnsSingleZeroCostSegment()
    {
        // Arrange - the unit already stands where it wants to go, facing the right way
        var sut = new BattleMap(2, 2);
        var hex = new Hex(new HexCoordinates(1, 1));
        sut.AddHex(hex);
        var position = new HexPosition(hex.Coordinates, HexDirection.Top);

        // Act
        var path = sut.FindPath(position, position, MovementType.Walk, 3, 1);

        // Assert
        path.ShouldNotBeNull("standing still is a valid walk");
        path.Segments.ShouldHaveSingleItem();
        path.Segments[0].From.ShouldBe(position);
        path.Segments[0].To.ShouldBe(position);
        path.TotalCost.ShouldBe(0);
        path.TurnsTaken.ShouldBe(0);
    }

    [Fact]
    public void GetLineOfSight_HasLineOfSightFalse_WhenCoordinatesAreInvalid()
    {
        // Arrange
        var sut = BattleMapFactory.GenerateMap(5, 5, new SingleTerrainGenerator(5, 5, new ClearTerrain()));
        var invalidCoord = new HexCoordinates(0, 0);
        var validCoord = new HexCoordinates(1, 1);

        // Act & Assert
        sut.GetLineOfSight(invalidCoord, validCoord, 2).HasLineOfSight.ShouldBeFalse();
        sut.GetLineOfSight(validCoord, invalidCoord, 2).HasLineOfSight.ShouldBeFalse();
    }

    [Fact]
    public void GetLineOfSight_HasLineOfSightTrue_WhenSameHex()
    {
        // Arrange
        var sut = BattleMapFactory.GenerateMap(5, 5, new SingleTerrainGenerator(5, 5, new ClearTerrain()));
        var coord = new HexCoordinates(1, 1);

        // Act & Assert
        sut.GetLineOfSight(coord, coord, 2).HasLineOfSight.ShouldBeTrue();
    }

    [Fact]
    public void GetLineOfSight_HasLineOfSightTrue_WhenNoInterveningTerrain()
    {
        // Arrange
        var sut = BattleMapFactory.GenerateMap(5, 5, new SingleTerrainGenerator(5, 5, new ClearTerrain()));
        var from = new HexCoordinates(1, 1);
        var to = new HexCoordinates(1, 3);

        // Act & Assert
        sut.GetLineOfSight(from, to, 2, isHeightlessQuery: true).HasLineOfSight.ShouldBeTrue();
    }

    [Fact]
    public void GetLineOfSight_HasLineOfSightTrue_WhenAdjacentHexes()
    {
        // Arrange
        var sut = BattleMapFactory.GenerateMap(5, 5, new SingleTerrainGenerator(5, 5, new ClearTerrain()));
        var from = new HexCoordinates(1, 1);
        var to = new HexCoordinates(1, 2);

        // Act & Assert
        sut.GetLineOfSight(from, to, 2).HasLineOfSight.ShouldBeTrue();
    }

    [Fact]
    public void GetLineOfSight_HasLineOfSightTrue_WhenInterveningFactorLessThanThree()
    {
        // Arrange
        var sut = BattleMapFactory.GenerateMap(5, 5, new SingleTerrainGenerator(5, 5, new ClearTerrain()));
        var from = new HexCoordinates(1, 1);
        var to = new HexCoordinates(1, 4);

        // Set two light woods (factor 1 each) in between
        var hex1 = sut.GetHex(new HexCoordinates(1, 2))!;
        hex1.RemoveTerrain(MakaMekTerrains.Clear);
        hex1.AddTerrain(new LightWoodsTerrain());

        var hex2 = sut.GetHex(new HexCoordinates(1, 3))!;
        hex2.RemoveTerrain(MakaMekTerrains.Clear);
        hex2.AddTerrain(new LightWoodsTerrain());

        // Act & Assert
        sut.GetLineOfSight(from, to, 2, isHeightlessQuery: true).HasLineOfSight.ShouldBeTrue();
    }

    [Fact]
    public void GetLineOfSight_HasLineOfSightFalse_WhenInterveningFactorEqualsThree()
    {
        // Arrange
        var sut = BattleMapFactory.GenerateMap(5, 5, new SingleTerrainGenerator(5, 5, new ClearTerrain()));
        var from = new HexCoordinates(1, 1);
        var to = new HexCoordinates(1, 4);

        // Set terrain with a total factor of 3 (HeavyWoods=2, LightWoods=1)
        var hex1 = sut.GetHex(new HexCoordinates(1, 2))!;
        hex1.RemoveTerrain(MakaMekTerrains.Clear);
        hex1.AddTerrain(new HeavyWoodsTerrain());

        var hex2 = sut.GetHex(new HexCoordinates(1, 3))!;
        hex2.RemoveTerrain(MakaMekTerrains.Clear);
        hex2.AddTerrain(new LightWoodsTerrain());

        // Act & Assert
        sut.GetLineOfSight(from, to, 2).HasLineOfSight.ShouldBeFalse();
    }

    [Fact]
    public void GetLineOfSight_HasLineOfSightFalse_WhenInterveningFactorGreaterThanThree()
    {
        // Arrange
        var sut = BattleMapFactory.GenerateMap(5, 5, new SingleTerrainGenerator(5, 5, new ClearTerrain()));
        var from = new HexCoordinates(1, 1);
        var to = new HexCoordinates(1, 4);

        // Set terrain with a total factor of 4 (HeavyWoods=2 each)
        var hex1 = sut.GetHex(new HexCoordinates(1, 2))!;
        hex1.RemoveTerrain(MakaMekTerrains.Clear);
        hex1.AddTerrain(new HeavyWoodsTerrain());

        var hex2 = sut.GetHex(new HexCoordinates(1, 3))!;
        hex2.RemoveTerrain(MakaMekTerrains.Clear);
        hex2.AddTerrain(new HeavyWoodsTerrain());

        // Act & Assert
        sut.GetLineOfSight(from, to, 2).HasLineOfSight.ShouldBeFalse();
    }

    [Fact]
    public void GetLineOfSight_IgnoresStartAndEndHexTerrain()
    {
        // Arrange
        var sut = BattleMapFactory.GenerateMap(5, 5, new SingleTerrainGenerator(5, 5, new ClearTerrain()));
        var from = new HexCoordinates(1, 1);
        var to = new HexCoordinates(1, 3);

        // Set HeavyWoods (factor 2) at start and end - should be ignored
        var fromHex = sut.GetHex(from)!;
        fromHex.RemoveTerrain(MakaMekTerrains.Clear);
        fromHex.AddTerrain(new HeavyWoodsTerrain());

        var toHex = sut.GetHex(to)!;
        toHex.RemoveTerrain(MakaMekTerrains.Clear);
        toHex.AddTerrain(new HeavyWoodsTerrain());

        // Set LightWoods (factor 1) in between - not enough to block LOS
        var middleHex = sut.GetHex(new HexCoordinates(1, 2))!;
        middleHex.RemoveTerrain(MakaMekTerrains.Clear);
        middleHex.AddTerrain(new LightWoodsTerrain());

        // Act & Assert
        sut.GetLineOfSight(from, to, 2, isHeightlessQuery: true).HasLineOfSight.ShouldBeTrue();
    }

    [Fact]
    public void GetLineOfSight_WithHeavyWoodsCluster_ShouldBlockLOS()
    {
        // Arrange
        var sut = BattleMapFactory.GenerateMap(10, 10, new SingleTerrainGenerator(10, 10, new ClearTerrain()));
        var attacker = new HexCoordinates(2, 3);
        var target = new HexCoordinates(7, 3);

        // Set up heavy woods cluster
        var heavyWoodsCoords = new[]
        {
            new HexCoordinates(3, 3),
            new HexCoordinates(3, 4),
            new HexCoordinates(4, 3)
        };

        foreach (var coord in heavyWoodsCoords)
        {
            var hex = sut.GetHex(coord)!;
            hex.RemoveTerrain(MakaMekTerrains.Clear);
            hex.AddTerrain(new HeavyWoodsTerrain());
        }

        // Act
        var result = sut.GetLineOfSight(attacker, target, 2);

        // Assert
        // LOS should be blocked because the line passes through multiple heavy woods hexes.
        // Each heavy wood has an intervening factor of 2, and a total intervening factor >= 3 blocks LOS
        result.HasLineOfSight.ShouldBeFalse($"LOS should be blocked by heavy woods cluster between {attacker} and {target}");
    }

    [Fact]
    public void GetLineOfSight_DividedLine_ShouldPreferDefenderOption()
    {
        // Arrange
        var sut = BattleMapFactory.GenerateMap(10, 10, new SingleTerrainGenerator(10, 10, new ClearTerrain()));
        var start = new HexCoordinates(2, 2);
        var end = new HexCoordinates(6, 2);

        // Add heavy forest to (3,2) and (4,2)
        sut.GetHex(new HexCoordinates(3, 2))!.AddTerrain(new HeavyWoodsTerrain());
        sut.GetHex(new HexCoordinates(4, 2))!.AddTerrain(new HeavyWoodsTerrain());

        // Act & Assert
        sut.GetLineOfSight(start, end, 2).HasLineOfSight.ShouldBeFalse(
            "LOS should be blocked because the defender's path through (3,2) with heavy forest is preferred");
    }

    [Fact]
    public void GetLineOfSight_DividedLine_ShouldPreferDefenderSecondaryOption()
    {
        // Arrange
        var sut = BattleMapFactory.GenerateMap(10, 10,
            new SingleTerrainGenerator(10, 10, new ClearTerrain()));
        var start = new HexCoordinates(2, 2);
        var end = new HexCoordinates(6, 2);

        // Add heavy forest to (3,2) and (4,2)
        sut.GetHex(new HexCoordinates(3, 3))!.AddTerrain(new HeavyWoodsTerrain());
        sut.GetHex(new HexCoordinates(4, 2))!.AddTerrain(new HeavyWoodsTerrain());

        // Act & Assert
        sut.GetLineOfSight(start, end, 2).HasLineOfSight.ShouldBeFalse(
            "LOS should be blocked because the defender's path through (3,2) with heavy forest is preferred");
    }

    [Fact]
    public void GetLineOfSight_CacheCleared_ShouldRecalculatePath()
    {
        // Arrange
        var sut = BattleMapFactory.GenerateMap(10, 10,
            new SingleTerrainGenerator(10, 10, new ClearTerrain()));
        var from = new HexCoordinates(2, 2);
        var to = new HexCoordinates(6, 2);

        // Initial LOS with no obstacles
        var initialResult = sut.GetLineOfSight(from, to, 2, isHeightlessQuery: true);
        initialResult.HasLineOfSight.ShouldBeTrue("Should have LOS with no obstacles");

        // Add heavy forest to block LOS
        sut.GetHex(new HexCoordinates(3, 3))!.AddTerrain(new HeavyWoodsTerrain());
        sut.GetHex(new HexCoordinates(4, 2))!.AddTerrain(new HeavyWoodsTerrain());

        // Clear cache to force recalculation
        sut.ClearLosCache();

        // Act & Assert
        var resultAfterChange = sut.GetLineOfSight(from, to, 2, isHeightlessQuery: true);
        resultAfterChange.HasLineOfSight.ShouldBeFalse("LOS should be blocked after changing terrain");
    }

    [Fact]
    public void GetLineOfSight_WhenHexTerrainChanges_RecomputesPathWithoutExplicitClear()
    {
        var sut = BattleMapFactory.GenerateMap(10, 10,
            new SingleTerrainGenerator(10, 10, new ClearTerrain()));
        var from = new HexCoordinates(2, 2);
        var to = new HexCoordinates(6, 2);

        // Initial LOS with no obstacles
        var initialResult = sut.GetLineOfSight(from, to, 2, isHeightlessQuery: true);
        initialResult.HasLineOfSight.ShouldBeTrue("Should have LOS with no obstacles");

        sut.GetHex(new HexCoordinates(3, 3))!.AddTerrain(new HeavyWoodsTerrain());
        sut.GetHex(new HexCoordinates(4, 2))!.AddTerrain(new HeavyWoodsTerrain());

        var resultAfterChange = sut.GetLineOfSight(from, to, 2, isHeightlessQuery: true);

        resultAfterChange.HasLineOfSight.ShouldBeFalse("LOS should be blocked after changing terrain");
    }
    
    [Fact]
    public void GetLineOfSight_WithLosOverWoods_ShouldNotBlock()
    {
        // Arrange
        var sut = BattleMapFactory.GenerateMap(1, 5,
            new SingleTerrainGenerator(1, 5, new ClearTerrain()));
        var from = new HexCoordinates(1, 1);
        var to = new HexCoordinates(1, 5);

        sut.AddHex(new Hex(from,2));
        sut.AddHex(new Hex(to,2));

        sut.GetHex(new HexCoordinates(1, 2))!.AddTerrain(new HeavyWoodsTerrain());
        sut.GetHex(new HexCoordinates(1, 3))!.AddTerrain(new HeavyWoodsTerrain());
        sut.GetHex(new HexCoordinates(1, 4))!.AddTerrain(new HeavyWoodsTerrain());

        // Act
        var result = sut.GetLineOfSight(from, to, 2);

        // Assert
        result.HasLineOfSight.ShouldBeTrue("Should have LOS with no obstacles");
    }

    [Fact]
    public void GetLineOfSight_WithAttackerHeight2_CanSeeOverLevel1Terrain()
    {
        // Arrange
        var sut = new BattleMap(1, 5);
        var start = new HexCoordinates(1, 1);
        var end = new HexCoordinates(1, 5);

        // Add hexes - attacker at level 0, blocking terrain at level 1, target at level 0
        sut.AddHex(new Hex(start)); // Attacker hex at level 0
        sut.AddHex(new Hex(new HexCoordinates(1, 2)));
        sut.AddHex(new Hex(new HexCoordinates(1, 3), 1)); // Level 1 terrain in between
        sut.AddHex(new Hex(new HexCoordinates(1, 4)));
        sut.AddHex(new Hex(end)); // Target hex at level 0

        // Act & Assert
        // Without unit height, LOS is blocked by level 1 terrain (interpolated height at midpoint is 0)
        sut.GetLineOfSight(start, end, 0).HasLineOfSight.ShouldBeFalse("LOS blocked without unit height");
        // With standing mech height (2), can see over level 1 terrain (interpolated height at midpoint is 2)
        sut.GetLineOfSight(start, end, 2, 2).HasLineOfSight.ShouldBeTrue("LOS clear with mech height 2");
    }

    [Fact]
    public void GetLineOfSight_WithProneAttacker_BlockedByLevel1Terrain()
    {
        // Arrange
        var sut = new BattleMap(1, 5);
        var start = new HexCoordinates(1, 1);
        var end = new HexCoordinates(1, 5);

        // Add hexes - attacker at level 0, blocking terrain at level 1, target at level 0
        sut.AddHex(new Hex(start));
        sut.AddHex(new Hex(new HexCoordinates(1, 2)));
        sut.AddHex(new Hex(new HexCoordinates(1, 3), 1)); // Level 1 terrain in between
        sut.AddHex(new Hex(new HexCoordinates(1, 4)));
        sut.AddHex(new Hex(end));

        // Act & Assert
        // Standing mech (height 2) can see over level 1 terrain
        sut.GetLineOfSight(start, end, 2, 2).HasLineOfSight.ShouldBeTrue("LOS clear with standing mech");
        // Prone mech (height 1) cannot see over level 1 terrain
        sut.GetLineOfSight(start, end, 1, 1).HasLineOfSight.ShouldBeFalse("LOS blocked for prone mech");
    }

    [Fact]
    public void GetLineOfSight_WithTargetHeight_HasBetterLOS()
    {
        // Arrange
        var sut = new BattleMap(1, 5);
        var start = new HexCoordinates(1, 1);
        var end = new HexCoordinates(1, 5);

        // Add hexes - attacker at level 0, small hill at level 1, target at level 0
        sut.AddHex(new Hex(start));
        sut.AddHex(new Hex(new HexCoordinates(1, 2)));
        sut.AddHex(new Hex(new HexCoordinates(1, 3), 1)); // Level 1 terrain
        sut.AddHex(new Hex(new HexCoordinates(1, 4)));
        sut.AddHex(new Hex(end));

        // Act & Assert
        // Attacker height 0 (no unit), target height 0 - blocked
        sut.GetLineOfSight(start, end, 0).HasLineOfSight.ShouldBeFalse("LOS blocked with no heights");
        // Attacker height 2, target height 0 - clear (standing mech can see over level 1)
        sut.GetLineOfSight(start, end, 2,1).HasLineOfSight.ShouldBeTrue("LOS clear with attacker height 2");
    }

    [Fact]
    public void GetLineOfSight_AirborneAttackerClearsAHillThatBlocksAGroundedAttacker()
    {
        // Arrange
        var sut = CreateFlatMap(1, 5, (_, _) => 0);
        sut.GetHex(new HexCoordinates(1, 3))!.WithLevel(3);
        var start = new HexCoordinates(1, 1);
        var end = new HexCoordinates(1, 5);

        // Act & Assert
        sut.GetLineOfSight(start, end, attackHeight: 2, targetHeight: 2)
            .HasLineOfSight.ShouldBeFalse("the grounded mech is below the hill");
        sut.GetLineOfSight(start, end, attackHeight: 2, targetHeight: 2, fromBaseLevel: 8)
            .HasLineOfSight.ShouldBeTrue("the airborne base level clears the hill");
    }

    [Fact]
    public void GetLineOfSight_AirborneEndpointOverWaterIsNotSubmerged()
    {
        // Arrange
        var sut = CreateFlatMap(1, 3, (_, _) => 0);
        sut.GetHex(new HexCoordinates(1, 1))!.AddTerrain(new WaterTerrain(-2));
        var start = new HexCoordinates(1, 1);
        var end = new HexCoordinates(1, 3);

        // Act & Assert
        sut.GetLineOfSight(start, end, attackHeight: 2, targetHeight: 2)
            .BlockReason.ShouldBe(LineOfSightBlockReason.WaterSubmersion);
        sut.GetLineOfSight(start, end, attackHeight: 2, targetHeight: 2, fromBaseLevel: 5)
            .HasLineOfSight.ShouldBeTrue("an airborne position is never submerged");
    }

    [Fact]
    public void GetLineOfSight_BaseLevelChangesTheResultFromEitherEndpoint()
    {
        // Arrange
        var sut = CreateFlatMap(1, 5, (_, _) => 0);
        sut.GetHex(new HexCoordinates(1, 3))!.WithLevel(3);
        var start = new HexCoordinates(1, 1);
        var end = new HexCoordinates(1, 5);

        // Act & Assert
        sut.GetLineOfSight(start, end, 2, 2).HasLineOfSight.ShouldBeFalse();
        sut.GetLineOfSight(start, end, 2, 2, toBaseLevel: 6).HasLineOfSight.ShouldBeTrue();
        sut.GetLineOfSight(end, start, 2, 2).HasLineOfSight.ShouldBeFalse();
        sut.GetLineOfSight(end, start, 2, 2, fromBaseLevel: 6).HasLineOfSight.ShouldBeTrue();
    }

    [Fact]
    public void GetLineOfSight_WithPositions_UsesAirborneLevelFromPosition()
    {
        // Arrange - a level 3 hill blocks the grounded mech but not the airborne one
        var sut = CreateFlatMap(1, 5, (_, _) => 0);
        sut.GetHex(new HexCoordinates(1, 3))!.WithLevel(3);
        var grounded = new HexPosition(new HexCoordinates(1, 1), HexDirection.Top);
        var airborne = grounded with { AirborneLevel = 8 };
        var target = new HexPosition(new HexCoordinates(1, 5), HexDirection.Top);

        // Act & Assert
        sut.GetLineOfSight(grounded, target, attackHeight: 2, targetHeight: 2)
            .HasLineOfSight.ShouldBeFalse("the grounded mech is below the hill");
        sut.GetLineOfSight(airborne, target, attackHeight: 2, targetHeight: 2)
            .HasLineOfSight.ShouldBeTrue("the airborne base level stored on the position clears the hill");
    }

    [Fact]
    public void GetLineOfSight_WithPositions_UsesSurfaceFromPosition()
    {
        // Arrange - the target hex is deep water with a bridge deck; its surface decides submersion
        var sut = new BattleMap(1, 3);
        var from = new HexCoordinates(1, 1);
        var to = new HexCoordinates(1, 3);

        var fromHex = new Hex(from);
        fromHex.AddTerrain(new ClearTerrain());
        sut.AddHex(fromHex);
        sut.AddHex(new Hex(new HexCoordinates(1, 2)));

        var toHex = new Hex(to);
        toHex.AddTerrain(new WaterTerrain(-2));
        toHex.AddTerrain(new BridgeTerrain(0, 0));
        sut.AddHex(toHex);

        var attacker = new HexPosition(from, HexDirection.Top);
        var targetOnGround = new HexPosition(to, HexDirection.Top);
        var targetOnBridge = targetOnGround with { Surface = HexSurface.Bridge };

        // Act & Assert
        sut.GetLineOfSight(attacker, targetOnGround, 1, 1)
            .BlockReason.ShouldBe(LineOfSightBlockReason.WaterSubmersion);
        sut.GetLineOfSight(attacker, targetOnBridge, 1, 1)
            .HasLineOfSight.ShouldBeTrue("the bridge surface stored on the position is not submerged");
    }

    [Fact]
    public void ToData_ReturnsCorrectHexDataList()
    {
        // Arrange
        var sut = new BattleMap(3, 3);
        
        // Add hexes with different terrains and levels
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
        var hexDataList = sut.ToData();

        // Assert
        hexDataList.Biome.ShouldBe(sut.Biome);
        hexDataList.HexData.Count.ShouldBe(4);

        // Verify first hex data
        var hexData1 = hexDataList.HexData.First(h => h.Coordinates is { Q: 1, R: 1 });
        hexData1.Level.ShouldBe(0);
        hexData1.Terrains.Select(t => t.Type).ShouldContain(MakaMekTerrains.Clear);

        // Verify second hex data
        var hexData2 = hexDataList.HexData.First(h => h.Coordinates is { Q: 2, R: 2 });
        hexData2.Level.ShouldBe(1);
        hexData2.Terrains.Select(t => t.Type).ShouldContain(MakaMekTerrains.LightWoods);

        // Verify third hex data
        var hexData3 = hexDataList.HexData.First(h => h.Coordinates is { Q: 3, R: 3 });
        hexData3.Level.ShouldBe(2);
        hexData3.Terrains.Select(t => t.Type).ShouldContain(MakaMekTerrains.HeavyWoods);

        // Verify fourth hex data
        var hexData4 = hexDataList.HexData.First(h => h.Coordinates is { Q: 3, R: 1 });
        hexData4.Level.ShouldBe(2);
        hexData4.Terrains.Select(t => t.Type).ShouldContain(MakaMekTerrains.Clear);
        hexData4.Terrains.Select(t => t.Type).ShouldContain(MakaMekTerrains.LightWoods);
        hexData4.Terrains.Select(t => t.Type).ShouldContain(MakaMekTerrains.HeavyWoods);
    }
    
    [Theory]
    [InlineData(PathFindingMode.Shortest)]
    [InlineData(PathFindingMode.Longest)]
    public void FindPath_ShouldCacheResult(PathFindingMode pathFindingMode)
    {
        // Arrange
        var sut = BattleMapFactory.GenerateMap(5, 5, new SingleTerrainGenerator(5, 5, new ClearTerrain()));
        var start = new HexPosition(new HexCoordinates(1, 1), HexDirection.Top);
        var target = new HexPosition(new HexCoordinates(3, 3), HexDirection.Bottom);

        // Act 1
        var path1 = sut.FindPath(start, target, MovementType.Walk, 10, 1, null, pathFindingMode);
        path1.ShouldNotBeNull();
        
        // Act 2
        var path2 = sut.FindPath(start, target, MovementType.Walk, 10, 1, null, pathFindingMode);
        
        // Assert
        path2.ShouldBeSameAs(path1);
    }

    [Fact]
    public void FindPath_ShortAndLongModes_UseDistinctCacheEntries()
    {
        // Arrange
        var sut = BattleMapFactory.GenerateMap(5, 5, new SingleTerrainGenerator(5, 5, new ClearTerrain()));
        var start = new HexPosition(new HexCoordinates(1, 1), HexDirection.Top);
        var target = new HexPosition(new HexCoordinates(3, 3), HexDirection.Bottom);

        // Act
        var shortestPath = sut.FindPath(start, target, MovementType.Walk, 10, 1);
        var longestPath = sut.FindPath(start, target, MovementType.Walk, 10, 1, null, PathFindingMode.Longest);

        // Assert
        shortestPath.ShouldNotBeNull();
        longestPath.ShouldNotBeNull();

        shortestPath.ShouldNotBeSameAs(longestPath);

        longestPath.HexesTraveled.ShouldBeGreaterThanOrEqualTo(shortestPath.HexesTraveled);
    }

    [Fact]
    public void FindPath_WalkCacheEntry_IsNotReusedForRunRequest()
    {
        var sut = BattleMapFactory.GenerateMap(5, 5, new SingleTerrainGenerator(5, 5, new ClearTerrain()));
        var start = new HexPosition(new HexCoordinates(1, 1), HexDirection.Top);
        var target = new HexPosition(new HexCoordinates(3, 3), HexDirection.Bottom);

        var walkPath = sut.FindPath(start, target, MovementType.Walk, 10, 1);
        walkPath.ShouldNotBeNull();
        walkPath.MovementType.ShouldBe(MovementType.Walk);

        var runPath = sut.FindPath(start, target, MovementType.Run, 10, 1);

        runPath.ShouldNotBeNull();
        runPath.MovementType.ShouldBe(MovementType.Run);
        runPath.ShouldNotBeSameAs(walkPath);
    }

    [Fact]
    public void FindPath_LongestCacheEntry_IsRecomputedForLargerBudget()
    {
        var sut = BattleMapFactory.GenerateMap(2, 2, new SingleTerrainGenerator(2, 2, new ClearTerrain()));
        var start = new HexPosition(new HexCoordinates(1, 1), HexDirection.Top);
        var target = new HexPosition(new HexCoordinates(2, 2), HexDirection.Bottom);

        var tightPath = sut.FindPath(start, target, MovementType.Walk, 6, 1, null, PathFindingMode.Longest);
        tightPath.ShouldNotBeNull();
        tightPath.HexesTraveled.ShouldBe(2);

        var fullPath = sut.FindPath(start, target, MovementType.Walk, 12, 1, null, PathFindingMode.Longest);

        fullPath.ShouldNotBeNull();
        fullPath.ShouldNotBeSameAs(tightPath);
        fullPath.HexesTraveled.ShouldBe(3);
    }

    [Fact]
    public void FindPath_AfterAddHex_RecomputesPath()
    {
        var sut = new BattleMap(3, 1);
        for (var q = 1; q <= 3; q++)
        {
            sut.AddHex(new Hex(new HexCoordinates(q, 1)).WithTerrain(new ClearTerrain()));
        }

        var start = new HexPosition(new HexCoordinates(1, 1), HexDirection.Top);
        var target = new HexPosition(new HexCoordinates(3, 1), HexDirection.Bottom);
        var initialPath = sut.FindPath(start, target, MovementType.Walk, 20, 1);
        initialPath.ShouldNotBeNull();

        sut.AddHex(new Hex(new HexCoordinates(2, 1)).WithTerrain(new HeavyWoodsTerrain()));

        var updatedPath = sut.FindPath(start, target, MovementType.Walk, 20, 1);

        updatedPath.ShouldNotBeNull();
        updatedPath.ShouldNotBeSameAs(initialPath);
        updatedPath.TotalCost.ShouldBeGreaterThan(initialPath.TotalCost);
    }

    [Fact]
    public void FindPath_WhenHexTerrainChanges_RecomputesPath()
    {
        var sut = BattleMapFactory.GenerateMap(3, 1,
            new SingleTerrainGenerator(3, 1, new ClearTerrain()));
        var start = new HexPosition(new HexCoordinates(1, 1), HexDirection.Top);
        var target = new HexPosition(new HexCoordinates(3, 1), HexDirection.Bottom);
        var initialPath = sut.FindPath(start, target, MovementType.Walk, 20, 1);
        initialPath.ShouldNotBeNull();

        var middleHex = sut.GetHex(new HexCoordinates(2, 1))!;
        middleHex.RemoveTerrain(MakaMekTerrains.Clear);
        middleHex.AddTerrain(new HeavyWoodsTerrain());

        var updatedPath = sut.FindPath(start, target, MovementType.Walk, 20, 1);

        updatedPath.ShouldNotBeNull();
        updatedPath.ShouldNotBeSameAs(initialPath);
        updatedPath.TotalCost.ShouldBeGreaterThan(initialPath.TotalCost);
    }

    [Fact]
    public void ClearMovementCache_RemovesCachedPaths()
    {
        var sut = BattleMapFactory.GenerateMap(5, 5,
            new SingleTerrainGenerator(5, 5, new ClearTerrain()));
        var start = new HexPosition(new HexCoordinates(1, 1), HexDirection.Top);
        var target = new HexPosition(new HexCoordinates(3, 3), HexDirection.Bottom);
        var initialPath = sut.FindPath(start, target, MovementType.Walk, 10, 1);
        initialPath.ShouldNotBeNull();

        sut.ClearMovementCache();

        var updatedPath = sut.FindPath(start, target, MovementType.Walk, 10, 1);
        updatedPath.ShouldNotBeNull();
        updatedPath.ShouldNotBeSameAs(initialPath);
    }

    [Fact]
    public void FindPath_WithProhibitedHexes_ShouldNotCache()
    {
        // Arrange
        var sut = BattleMapFactory.GenerateMap(5, 5, new SingleTerrainGenerator(5, 5, new ClearTerrain()));
        var start = new HexPosition(new HexCoordinates(1, 1), HexDirection.Top);
        var target = new HexPosition(new HexCoordinates(3, 3), HexDirection.Bottom);
        var prohibited = new HashSet<HexCoordinates> { new(5, 5) }; // Prohibited hex (irrelevant to a path but triggers cache bypass)
        
        // Act 1
        var path1 = sut.FindPath(start, target, MovementType.Walk, 10, 1, prohibited);
        path1.ShouldNotBeNull();
        
        // Act 2
        var path2 = sut.FindPath(start, target, MovementType.Walk, 10, 1, prohibited);
        
        // Assert
        path2.ShouldNotBeSameAs(path1);
    }
    
    [Fact]
    public void FindJumpPath_ShouldCacheResult()
    {
        // Arrange
        var sut = BattleMapFactory.GenerateMap(5, 5, new SingleTerrainGenerator(5, 5, new ClearTerrain()));
        var start = new HexPosition(new HexCoordinates(1, 1), HexDirection.Top);
        var target = new HexPosition(new HexCoordinates(1, 3), HexDirection.Bottom);

        // Act 1
        var path1 = sut.FindPath(start, target, MovementType.Jump, 5, 1);
        path1.ShouldNotBeNull();

        // Act 2
        var path2 = sut.FindPath(start, target, MovementType.Jump, 5, 1);

        // Assert
        path2.ShouldBeSameAs(path1);
    }

    [Fact]
    public void FindPath_LongestMode_MaximizesHexesTraveled()
    {
        // Arrange
        var sut = BattleMapFactory.GenerateMap(5, 5, new SingleTerrainGenerator(5, 5, new ClearTerrain()));
        var start = new HexPosition(new HexCoordinates(1, 1), HexDirection.Top);
        var target = new HexPosition(new HexCoordinates(3, 1), HexDirection.Top);

        // Act - Find paths with both modes
        var shortestPath = sut.FindPath(start, target, MovementType.Walk, 10, 1);
        var longestPath = sut.FindPath(start, target, MovementType.Walk, 10, 1, null, PathFindingMode.Longest);

        // Assert
        shortestPath.ShouldNotBeNull();
        longestPath.ShouldNotBeNull();
        longestPath.HexesTraveled.ShouldBeGreaterThanOrEqualTo(shortestPath.HexesTraveled);
        longestPath.TotalCost.ShouldBeLessThanOrEqualTo(10);
    }

    [Fact]
    public void FindPath_LongestMode_RespectsMovementPointBudget()
    {
        // Arrange
        var sut = BattleMapFactory.GenerateMap(5, 5, new SingleTerrainGenerator(5, 5, new ClearTerrain()));
        var start = new HexPosition(new HexCoordinates(1, 1), HexDirection.Top);
        var target = new HexPosition(new HexCoordinates(2, 1), HexDirection.Top);
        const int maxMovementPoints = 5;

        // Act
        var path = sut.FindPath(start, target, MovementType.Walk, maxMovementPoints, 1, null, PathFindingMode.Longest);

        // Assert
        path.ShouldNotBeNull();
        path.TotalCost.ShouldBeLessThanOrEqualTo(maxMovementPoints);
    }

    [Fact]
    public void FindPath_LongestMode_SameHex_ReturnsTurningSegments()
    {
        // Arrange
        var sut = new BattleMap(2, 2);
        var hex = new Hex(new HexCoordinates(1, 1));
        sut.AddHex(hex);
        var start = new HexPosition(hex.Coordinates, HexDirection.Top);
        var target = new HexPosition(hex.Coordinates, HexDirection.Bottom);

        // Act
        var path = sut.FindPath(start, target, MovementType.Walk, 3, 1, null, PathFindingMode.Longest);

        // Assert
        path.ShouldNotBeNull();
        path.Segments.Count.ShouldBe(3);
        path.HexesTraveled.ShouldBe(0);
        path.TotalCost.ShouldBe(3);
    }

    [Fact]
    public void FindPath_LongestMode_WithProhibitedHexes_AvoidsProhibitedAreas()
    {
        // Arrange
        var sut = BattleMapFactory.GenerateMap(5, 5, new SingleTerrainGenerator(5, 5, new ClearTerrain()));
        var start = new HexPosition(new HexCoordinates(1, 1), HexDirection.Top);
        var target = new HexPosition(new HexCoordinates(3, 1), HexDirection.Top);
        var prohibited = new HashSet<HexCoordinates> { new(2, 1) };

        // Act
        var path = sut.FindPath(start, target, MovementType.Walk, 10, 1, prohibited, PathFindingMode.Longest);

        // Assert
        path.ShouldNotBeNull();
        path.Hexes.ShouldNotContain(prohibited.First());
    }

    [Fact]
    public void FindPath_LongestMode_WithMixedTerrain_ConsidersTerrainCosts()
    {
        // Arrange
        var sut = BattleMapFactory.GenerateMap(4, 2, new SingleTerrainGenerator(4, 2, new ClearTerrain()));

        // Add heavy woods hex that costs more
        var heavyWoodsHex = sut.GetHex(new HexCoordinates(2, 1))!;
        heavyWoodsHex.RemoveTerrain(MakaMekTerrains.Clear);
        heavyWoodsHex.AddTerrain(new HeavyWoodsTerrain());

        var start = new HexPosition(new HexCoordinates(1, 1), HexDirection.TopRight);
        var target = new HexPosition(new HexCoordinates(3, 1), HexDirection.TopRight);

        // Act
        var path = sut.FindPath(start, target, MovementType.Walk, 10, 1, null, PathFindingMode.Longest);

        // Assert
        path.ShouldNotBeNull();
        path.TotalCost.ShouldBeLessThanOrEqualTo(10);
    }

    [Fact]
    public void FindPath_LongestMode_ReturnsNull_WhenTargetUnreachable()
    {
        // Arrange
        var sut = BattleMapFactory.GenerateMap(5, 5, new SingleTerrainGenerator(5, 5, new ClearTerrain()));
        var start = new HexPosition(new HexCoordinates(1, 1), HexDirection.Top);
        var target = new HexPosition(new HexCoordinates(5, 5), HexDirection.Top);
        const int insufficientMovementPoints = 2;

        // Act
        var path = sut.FindPath(start, target, MovementType.Walk, insufficientMovementPoints, 1, null, PathFindingMode.Longest);

        // Assert
        path.ShouldBeNull();
    }

    [Fact]
    public void FindPath_LongestMode_WithTightBudget_FindsOptimalPath()
    {
        // Arrange
        var sut = BattleMapFactory.GenerateMap(3, 3, new SingleTerrainGenerator(3, 3, new ClearTerrain()));
        var start = new HexPosition(new HexCoordinates(1, 1), HexDirection.TopRight);
        var target = new HexPosition(new HexCoordinates(2, 1), HexDirection.TopRight);
        const int tightBudget = 3;

        // Act
        var path = sut.FindPath(start, target, MovementType.Walk, tightBudget, 1, null, PathFindingMode.Longest);

        // Assert
        path.ShouldNotBeNull();
        path.TotalCost.ShouldBeLessThanOrEqualTo(tightBudget);
        path.HexesTraveled.ShouldBeGreaterThan(0);
    }
    
    [Fact]
    public void FindPath_MissingIntermediateHex_ReturnsNull()
    {
        // Arrange: (2, 1) is the only connecting hex between the two clear hexes, but it is absent.
        var sut = new BattleMap(3, 1);
        sut.AddHex(new Hex(new HexCoordinates(1, 1)).WithTerrain(new ClearTerrain()));
        sut.AddHex(new Hex(new HexCoordinates(3, 1)).WithTerrain(new ClearTerrain()));

        var start = new HexPosition(new HexCoordinates(1, 1), HexDirection.Top);
        var target = new HexPosition(new HexCoordinates(3, 1), HexDirection.Top);

        // Act
        var path = sut.FindPath(start, target, MovementType.Walk, 10, 1);

        // Assert
        path.ShouldBeNull();
    }
    
    [Fact]
    public void FindPath_WithLevelChange_AddsLevelCostToMovement()
    {
        // Arrange - Create a sut with elevation changes
        var sut = new BattleMap(3, 2);
        
        // Hex (1,1) -> (2,1) -> (3,1) path
        // (1,1) Q=1 (odd): BottomRight neighbor is (2,1)
        // (2,1) Q=2 (even): TopRight neighbor is (3,1)
        var hex1 = new Hex(new HexCoordinates(1, 1), level: 0);
        hex1.AddTerrain(new ClearTerrain());
        sut.AddHex(hex1);
        
        var hex2 = new Hex(new HexCoordinates(2, 1), level: 1);
        hex2.AddTerrain(new ClearTerrain());
        sut.AddHex(hex2);
        
        var hex3 = new Hex(new HexCoordinates(3, 1), level: 2);
        hex3.AddTerrain(new ClearTerrain());
        sut.AddHex(hex3);

        // Start facing BottomRight so no turn needed to move to (2,1)
        var start = new HexPosition(new HexCoordinates(1, 1), HexDirection.BottomRight);
        var target = new HexPosition(new HexCoordinates(3, 1), HexDirection.TopRight);

        // Act - Find a path with enough MP to cover terrain + level costs
        // Move 1: 1 terrain + 1 level (0->1) = 2 MP
        // Turn at (2,1): from BottomRight to TopRight = 2 turns = 2 MP
        // Move 2: 1 terrain + 1 level (1->2) = 2 MP
        // Total: 6 MP
        var path = sut.FindPath(start, target, MovementType.Walk, 10, 1, maxLevelChange: 2);

        // Assert
        path.ShouldNotBeNull();
        // Verify level costs are included (total should be > terrain-only cost of 2)
        path.TotalCost.ShouldBeGreaterThan(2);
    }

    [Fact]
    public void FindPath_WithLevelChangeDescending_AddsSymmetricLevelCost()
    {
        // Arrange - Create a sut with elevation changes (descending)
        var sut = new BattleMap(3, 2);
        
        // Hex (1,1) -> (2,1) -> (3,1) path
        var hex1 = new Hex(new HexCoordinates(1, 1), level: 2);
        hex1.AddTerrain(new ClearTerrain());
        sut.AddHex(hex1);
        
        var hex2 = new Hex(new HexCoordinates(2, 1), level: 1);
        hex2.AddTerrain(new ClearTerrain());
        sut.AddHex(hex2);
        
        var hex3 = new Hex(new HexCoordinates(3, 1), level: 0);
        hex3.AddTerrain(new ClearTerrain());
        sut.AddHex(hex3);

        var start = new HexPosition(new HexCoordinates(1, 1), HexDirection.BottomRight);
        var target = new HexPosition(new HexCoordinates(3, 1), HexDirection.TopRight);

        // Act - Find a path descending (level 2 -> 1 -> 0)
        var path = sut.FindPath(start, target, MovementType.Walk, 10, 1, maxLevelChange: 2);

        // Assert
        path.ShouldNotBeNull();
        // Verify level costs are included (total should be > terrain-only cost of 2)
        path.TotalCost.ShouldBeGreaterThan(2);
    }

    [Fact]
    public void FindPath_WithTwoLevelChange_CostsTwoExtraMP()
    {
        // Arrange - Create a sut with 2-level change in one step
        var sut = new BattleMap(2, 2);
        
        // (1,1) Q=1 (odd): BottomRight neighbor is (2,1)
        var hex1 = new Hex(new HexCoordinates(1, 1), level: 0);
        hex1.AddTerrain(new ClearTerrain());
        sut.AddHex(hex1);
        
        var hex2 = new Hex(new HexCoordinates(2, 1), level: 2);
        hex2.AddTerrain(new ClearTerrain());
        sut.AddHex(hex2);

        var start = new HexPosition(new HexCoordinates(1, 1), HexDirection.BottomRight);
        var target = new HexPosition(new HexCoordinates(2, 1), HexDirection.BottomRight);

        // Act - Move from level 0 to level 2 (2 level change)
        // Cost: 1 (terrain) + 2 (level change) = 3 MP
        var path = sut.FindPath(start, target, MovementType.Walk, 5, 1, maxLevelChange: 2);

        // Assert
        path.ShouldNotBeNull();
        path.TotalCost.ShouldBe(3, "Path should cost 3 MP: 1 terrain + 2 level change");
    }

    [Theory]
    [InlineData(PathFindingMode.Shortest)]
    [InlineData(PathFindingMode.Longest)]
    public void FindPath_WithMaxLevelChangeExceeded_SkipsHex(PathFindingMode pathFindingMode)
    {
        // Arrange - Create a sut with 3-level change (exceeds max of 2)
        var sut = new BattleMap(3, 2);
        
        // (1,1) Q=1 (odd): BottomRight neighbor is (2,1)
        var hex1 = new Hex(new HexCoordinates(1, 1), level: 0);
        hex1.AddTerrain(new ClearTerrain());
        sut.AddHex(hex1);
        
        var hex2 = new Hex(new HexCoordinates(2, 1), level: 3); // 3 levels up - exceeds max
        hex2.AddTerrain(new ClearTerrain());
        sut.AddHex(hex2);
        
        var hex3 = new Hex(new HexCoordinates(3, 1), level: 0);
        hex3.AddTerrain(new ClearTerrain());
        sut.AddHex(hex3);

        var start = new HexPosition(new HexCoordinates(1, 1), HexDirection.BottomRight);
        var target = new HexPosition(new HexCoordinates(2, 1), HexDirection.BottomRight);

        // Act - Try to move to hex with a 3-level change
        var path = sut.FindPath(start,
            target,
            MovementType.Walk,
            10,
            1,
            maxLevelChange: 2,
            pathFindingMode: pathFindingMode);

        // Assert
        path.ShouldBeNull("Path should not exist when level change exceeds maximum");
    }

    [Fact]
    public void FindPath_WithMaxLevelChange_RoutesAroundSteepHex()
    {
        // Arrange - Create a sut where a direct path has a 3-level change
        var sut = new BattleMap(3, 3);
        
        // Build a connected sut
        for (var q = 1; q <= 3; q++)
        {
            for (var r = 1; r <= 3; r++)
            {
                var level = 0;
                // Make (2,2) a steep hex (level 3)
                if (q == 2 && r == 2) level = 3;
                var hex = new Hex(new HexCoordinates(q, r), level: level);
                hex.AddTerrain(new ClearTerrain());
                sut.AddHex(hex);
            }
        }

        var start = new HexPosition(new HexCoordinates(1, 1), HexDirection.BottomRight);
        var target = new HexPosition(new HexCoordinates(3, 2), HexDirection.BottomRight);

        // Act - Path should go around the steep hex
        var path = sut.FindPath(start, target, MovementType.Walk, 10, 1, maxLevelChange: 2);

        // Assert
        path.ShouldNotBeNull("Path should exist going around steep hex");
        path.Hexes.ShouldNotContain(new HexCoordinates(2, 2), "Should not go through steep hex");
    }

    [Fact]
    public void GetReachableHexes_WithLevelChange_LimitsReachability()
    {
        // Arrange - Create a sut with elevation
        var sut = new BattleMap(3, 2);
        
        // (1,1) -> (2,1) -> (3,1) path
        var hex1 = new Hex(new HexCoordinates(1, 1), level: 0);
        hex1.AddTerrain(new ClearTerrain());
        sut.AddHex(hex1);
        
        var hex2 = new Hex(new HexCoordinates(2, 1), level: 1);
        hex2.AddTerrain(new ClearTerrain());
        sut.AddHex(hex2);
        
        var hex3 = new Hex(new HexCoordinates(3, 1), level: 2);
        hex3.AddTerrain(new ClearTerrain());
        sut.AddHex(hex3);

        var start = new HexPosition(new HexCoordinates(1, 1), HexDirection.BottomRight);

        // Act - With limited MP, elevated hexes may be unreachable.
        // Hex 2: 1 terrain + 1 level = 2 MP.
        // Hex 3: 1+1 + 1+1 = 4 MP (through hex 2)
        var reachable = sut.GetReachableHexes(start, 3, 1, maxLevelChange: 2).ToList();

        // Assert - Start hex is included with cost 0, plus hex 2 (2 MP)
        // Hex 3 requires 4 MP which exceeds 3
        reachable.Count.ShouldBe(2, "Should reach start hex (0 MP) and hex 2 (2 MP)");
        reachable.ShouldContain(r => r.Coordinates == new HexCoordinates(2, 1));
        reachable.ShouldNotContain(r => r.Coordinates == new HexCoordinates(3, 1));
    }

    [Fact]
    public void GetReachableHexes_WithSufficientMP_ClimbsToElevatedHexes()
    {
        // Arrange - Create a sut with elevation
        var sut = new BattleMap(3, 2);
        
        // (1,1) -> (2,1) -> (3,1) path
        var hex1 = new Hex(new HexCoordinates(1, 1), level: 0);
        hex1.AddTerrain(new ClearTerrain());
        sut.AddHex(hex1);
        
        var hex2 = new Hex(new HexCoordinates(2, 1), level: 1);
        hex2.AddTerrain(new ClearTerrain());
        sut.AddHex(hex2);
        
        var hex3 = new Hex(new HexCoordinates(3, 1), level: 2);
        hex3.AddTerrain(new ClearTerrain());
        sut.AddHex(hex3);

        var start = new HexPosition(new HexCoordinates(1, 1), HexDirection.BottomRight);

        // Act - With sufficient MP, all hexes reachable
        var reachable = sut.GetReachableHexes(start, 5, 1, maxLevelChange: 2).ToList();

        // Assert - Start hex is included (cost 0), plus hex 2 (2 MP) and hex 3 (4 MP)
        reachable.Count.ShouldBe(3);
        reachable.ShouldContain(r => r.Coordinates == new HexCoordinates(1, 1));
        reachable.ShouldContain(r => r.Coordinates == new HexCoordinates(2, 1));
        reachable.ShouldContain(r => r.Coordinates == new HexCoordinates(3, 1));
    }

    [Fact]
    public void GetReachableHexes_WithMaxLevelChange_ExcludesSteepHexes()
    {
        // Arrange - Create a sut with steep elevation
        var sut = new BattleMap(2, 2);
        
        // (1,1) Q=1 (odd): BottomRight neighbor is (2,1)
        var hex1 = new Hex(new HexCoordinates(1, 1), level: 0);
        hex1.AddTerrain(new ClearTerrain());
        sut.AddHex(hex1);
        
        var hex2 = new Hex(new HexCoordinates(2, 1), level: 3); // 3-level change
        hex2.AddTerrain(new ClearTerrain());
        sut.AddHex(hex2);

        var start = new HexPosition(new HexCoordinates(1, 1), HexDirection.BottomRight);

        // Act - Max level change of 2 should exclude the 3-level hex
        var reachable = sut.GetReachableHexes(start, 10, 1, maxLevelChange: 2).ToList();

        // Assert - Only start hex reachable (cost 0), steep hex excluded
        reachable.Count.ShouldBe(1, "Only start hex should be reachable");
        reachable[0].Coordinates.ShouldBe(new HexCoordinates(1, 1));
        reachable[0].Cost.ShouldBe(0);
    }

    [Fact]
    public void GetReachableHexes_WithZeroMaxLevelChange_OnlySameLevelHexes()
    {
        // Arrange - Create a sut with mixed elevations
        var sut = new BattleMap(3, 2);
        
        // (1,1) Q=1 (odd): BottomRight neighbor is (2,1), a Bottom neighbor is (1,2)
        var hex1 = new Hex(new HexCoordinates(1, 1), level: 0);
        hex1.AddTerrain(new ClearTerrain());
        sut.AddHex(hex1);
        
        var hex2 = new Hex(new HexCoordinates(2, 1), level: 1); // Different level
        hex2.AddTerrain(new ClearTerrain());
        sut.AddHex(hex2);
        
        var hex3 = new Hex(new HexCoordinates(1, 2), level: 0); // Same level (via a Bottom direction)
        hex3.AddTerrain(new ClearTerrain());
        sut.AddHex(hex3);

        var start = new HexPosition(new HexCoordinates(1, 1), HexDirection.Bottom);

        // Act - With maxLevelChange 0, only same-level hexes reachable
        var reachable = sut.GetReachableHexes(start, 10, 1, maxLevelChange: 0).ToList();

        // Assert - Start hex + same-level neighbor
        reachable.Count.ShouldBe(2);
        reachable.ShouldContain(r => r.Coordinates == new HexCoordinates(1, 1));
        reachable.ShouldContain(r => r.Coordinates == new HexCoordinates(1, 2));
        reachable.ShouldNotContain(r => r.Coordinates == new HexCoordinates(2, 1));
    }

    [Fact]
    public void FindPath_WithNoMaxLevelChange_AllowsAnyLevelChange()
    {
        // Arrange - Create a sut with steep elevation
        var sut = new BattleMap(2, 2);
        
        // (1,1) Q=1 (odd): BottomRight neighbor is (2,1)
        var hex1 = new Hex(new HexCoordinates(1, 1), level: 0);
        hex1.AddTerrain(new ClearTerrain());
        sut.AddHex(hex1);
        
        var hex2 = new Hex(new HexCoordinates(2, 1), level: 5); // 5-level change
        hex2.AddTerrain(new ClearTerrain());
        sut.AddHex(hex2);

        var start = new HexPosition(new HexCoordinates(1, 1), HexDirection.BottomRight);
        var target = new HexPosition(new HexCoordinates(2, 1), HexDirection.BottomRight);

        // Act - No maxLevelChange specified (null default)
        var path = sut.FindPath(start, target, MovementType.Walk, 10, 1);

        // Assert
        path.ShouldNotBeNull("Path should exist when no max level change restriction");
        path.TotalCost.ShouldBe(6, "Cost: 1 terrain + 5 level change");
    }
    
    [Fact]
    public void GetJumpReachableHexes_ExcludesHexesAboveJumpCeiling()
    {
        // Arrange - Create a sut with varying elevations
        var sut = new BattleMap(3, 1);
        
        var hex1 = new Hex(new HexCoordinates(1, 1), level: 0);
        hex1.AddTerrain(new ClearTerrain());
        sut.AddHex(hex1);
        
        var hex2 = new Hex(new HexCoordinates(2, 1), level: 5); // Above the ceiling of 0 + 2
        hex2.AddTerrain(new ClearTerrain());
        sut.AddHex(hex2);
        
        var hex3 = new Hex(new HexCoordinates(3, 1), level: 3); // Also above the ceiling
        hex3.AddTerrain(new ClearTerrain());
        sut.AddHex(hex3);

        var start = new HexCoordinates(1, 1);

        // Act
        var reachable = sut.GetJumpReachableHexes(start, 2).ToList();

        // Assert
        reachable.Count.ShouldBe(1, "Only the start hex is reachable");
        reachable.ShouldContain(h => h.Coordinates == start);
    }

    [Fact]
    public void GetJumpReachableHexes_IncludesHexesWithinJumpCeiling()
    {
        // Arrange
        var sut = new BattleMap(3, 1);
        var hex1 = new Hex(new HexCoordinates(1, 1), level: 0);
        hex1.AddTerrain(new ClearTerrain());
        sut.AddHex(hex1);
        var hex2 = new Hex(new HexCoordinates(2, 1), level: 2);
        hex2.AddTerrain(new ClearTerrain());
        sut.AddHex(hex2);
        var hex3 = new Hex(new HexCoordinates(3, 1), level: 2);
        hex3.AddTerrain(new ClearTerrain());
        sut.AddHex(hex3);

        // Act
        var reachable = sut.GetJumpReachableHexes(new HexCoordinates(1, 1), 2).ToList();

        // Assert
        reachable.Select(h => h.Coordinates).ShouldBe(
            [new HexCoordinates(1, 1), new HexCoordinates(2, 1), new HexCoordinates(3, 1)]);
    }

    [Fact]
    public void FindJumpPath_IgnoresLevelCosts()
    {
        // Arrange - Create a sut with elevation change
        var sut = new BattleMap(2, 1);
        
        var hex1 = new Hex(new HexCoordinates(1, 1), level: 0);
        hex1.AddTerrain(new ClearTerrain());
        sut.AddHex(hex1);
        
        var hex2 = new Hex(new HexCoordinates(2, 1), level: 5); // 5-level difference
        hex2.AddTerrain(new ClearTerrain());
        sut.AddHex(hex2);

        var start = new HexPosition(new HexCoordinates(1, 1), HexDirection.Top);
        var target = new HexPosition(new HexCoordinates(2, 1), HexDirection.Top);

        // Act - Jump should cost 1 MP regardless of level, when the ceiling allows it
        var path = sut.FindPath(start, target, MovementType.Jump, 5, 1);

        // Assert
        path.ShouldNotBeNull();
        path.TotalCost.ShouldBe(1, "Jump should cost 1 MP per hex, ignoring level changes");
    }

    [Fact]
    public void FindJumpPath_RejectsTargetAboveJumpCeiling()
    {
        // Arrange - Create a sut with extreme elevation change
        var sut = new BattleMap(2, 1);
        
        var hex1 = new Hex(new HexCoordinates(1, 1), level: 0);
        hex1.AddTerrain(new ClearTerrain());
        sut.AddHex(hex1);
        
        var hex2 = new Hex(new HexCoordinates(2, 1), level: 10); // 10-level difference
        hex2.AddTerrain(new ClearTerrain());
        sut.AddHex(hex2);

        var start = new HexPosition(new HexCoordinates(1, 1), HexDirection.Top);
        var target = new HexPosition(new HexCoordinates(2, 1), HexDirection.Top);

        // Act - 1 Jumping MP gives a ceiling of level 1
        var path = sut.FindPath(start, target, MovementType.Jump, 1, 1);

        // Assert
        path.ShouldBeNull("A target above starting level plus Jumping MP cannot be reached");
    }

    [Fact]
    public void FindJumpPath_CanJumpDownAnyNumberOfLevels()
    {
        // Arrange
        var sut = new BattleMap(2, 1);
        var hex1 = new Hex(new HexCoordinates(1, 1), level: 10);
        hex1.AddTerrain(new ClearTerrain());
        sut.AddHex(hex1);
        var hex2 = new Hex(new HexCoordinates(2, 1), level: 0);
        hex2.AddTerrain(new ClearTerrain());
        sut.AddHex(hex2);

        var start = new HexPosition(new HexCoordinates(1, 1), HexDirection.Top);
        var target = new HexPosition(new HexCoordinates(2, 1), HexDirection.Top);

        // Act
        var path = sut.FindPath(start, target, MovementType.Jump, 1, 1);

        // Assert
        path.ShouldNotBeNull("A unit with at least 1 Jumping MP may jump down any number of levels");
    }

    [Fact]
    public void FindJumpPath_BuildsVerticalProfileBetweenGroundedEndpoints()
    {
        // Arrange - the last approach hex (3,1) is level 4
        var sut = CreateFlatMap(4, 1, (q, _) => q == 3 ? 4 : 0);
        var start = new HexPosition(new HexCoordinates(1, 1), HexDirection.Top);
        var target = new HexPosition(new HexCoordinates(4, 1), HexDirection.Top);

        // Act
        var path = sut.FindPath(start, target, MovementType.Jump, 4, 1);

        // Assert
        path.ShouldNotBeNull();
        path.Start.AirborneLevel.ShouldBeNull("the jump start is grounded");
        path.Destination.AirborneLevel.ShouldBeNull("the jump destination is grounded");
        path.Segments[0].To.AirborneLevel.ShouldBe(2, "interpolated between level 0 and the approach waypoint 4");
        path.Segments[1].From.AirborneLevel.ShouldBe(2, "shared endpoints keep the same level");
        path.Segments[1].To.AirborneLevel.ShouldBe(4, "the approach hex is a hard waypoint");
        path.Segments[2].From.AirborneLevel.ShouldBe(4, "shared endpoints keep the same level");
        path.Segments[^1].To.AirborneLevel.ShouldBeNull("the jump destination is grounded");
    }

    [Fact]
    public void FindJumpPath_AdjacentJump_PutsWaypointOnStartPosition()
    {
        // Arrange - one hex jump to a higher destination; the start is also the approach hex
        var sut = CreateFlatMap(2, 1, (q, _) => q == 2 ? 3 : 0);
        var start = new HexPosition(new HexCoordinates(1, 1), HexDirection.Top);
        var target = new HexPosition(new HexCoordinates(2, 1), HexDirection.Top);

        // Act
        var path = sut.FindPath(start, target, MovementType.Jump, 3, 1);

        // Assert
        path.ShouldNotBeNull();
        path.Segments.ShouldHaveSingleItem();
        path.Segments[0].From.AirborneLevel.ShouldBe(3,
            "an adjacent jump has no intermediate position, so the start carries the approach waypoint");
        path.Segments[0].To.AirborneLevel.ShouldBeNull("the destination stays grounded");
    }

    [Fact]
    public void FindJumpPath_WithApproachWaypointOffset_IncludesItInTheProfileAndCacheKey()
    {
        // Arrange - an adjacent jump to a level-3 destination, built with and without a rules offset
        var sut = CreateFlatMap(2, 1, (q, _) => q == 2 ? 3 : 0);
        var start = new HexPosition(new HexCoordinates(1, 1), HexDirection.Top);
        var target = new HexPosition(new HexCoordinates(2, 1), HexDirection.Top);

        // Act
        var withoutOffset = sut.FindPath(start, target, MovementType.Jump, 3, 1);
        var withOffset = sut.FindPath(start, target, MovementType.Jump, 3, 1,
            approachWaypointOffset: 2);

        // Assert - the offset is added by the caller and is part of the cache identity
        withoutOffset!.Segments[0].From.AirborneLevel.ShouldBe(3);
        withOffset!.Segments[0].From.AirborneLevel.ShouldBe(5,
            "the caller-supplied offset is applied to the approach waypoint");
    }

    [Fact]
    public void FindJumpPath_AdjacentJumpFromUnderBridge_UsesStandingLevelForCeiling()
    {
        // Arrange - pure level-calculation case: a unit on the ground under a level 0 bridge deck
        // of height 2 has a ceiling of 1 with 1 MP. The start hex is not crossed, so the deck must
        // not block the adjacent clear hex at level 0. A unit cannot fire jump jets under a bridge
        // in play; this exercises the level math only.
        var sut = CreateFlatMap(2, 1, (_, _) => 0);
        sut.GetHex(new HexCoordinates(1, 1))!.AddTerrain(new BridgeTerrain(2, 0));
        var start = new HexPosition(new HexCoordinates(1, 1), HexDirection.Top);
        var target = new HexPosition(new HexCoordinates(2, 1), HexDirection.Top);

        // Act
        var path = sut.FindPath(start, target, MovementType.Jump, 1, 1);
        var reachable = sut.GetJumpReachableHexes(start.Coordinates, 1, startSurface: HexSurface.Ground)
            .Select(h => h.Coordinates)
            .ToList();

        // Assert
        reachable.ShouldContain(target.Coordinates, "reachability includes the start hex and the adjacent target");
        path.ShouldNotBeNull("the start hex reference level is not part of the crossed path");
        path.Segments.ShouldHaveSingleItem();
        path.Destination.Coordinates.ShouldBe(target.Coordinates);
    }

    [Fact]
    public void FindJumpPath_AdjacentJumpFromDeepWater_UsesBottomLevelForCeiling()
    {
        // Arrange - pure level-calculation case: standing on a level 0 riverbed of depth 2 (-2),
        // 1 MP gives a ceiling of -1, so the water surface must not block the adjacent level -1
        // hex. A deep-water unit cannot fire jump jets in play; this exercises the level math only.
        var sut = CreateFlatMap(2, 1, (q, _) => q == 2 ? -1 : 0);
        sut.GetHex(new HexCoordinates(1, 1))!.AddTerrain(new WaterTerrain(-2));
        var start = new HexPosition(new HexCoordinates(1, 1), HexDirection.Top);
        var target = new HexPosition(new HexCoordinates(2, 1), HexDirection.Top);

        // Act
        var path = sut.FindPath(start, target, MovementType.Jump, 1, 1);

        // Assert
        path.ShouldNotBeNull("the water surface above the unit is not part of the crossed path");
        path.Destination.Coordinates.ShouldBe(target.Coordinates);
    }

    [Fact]
    public void FindJumpPath_RejectsRouteWhoseIntermediateHexExceedsCeiling()
    {
        // Arrange - the only route crosses a level 5 hex with a ceiling of 2
        var sut = CreateFlatMap(3, 1, (q, _) => q == 2 ? 5 : 0);
        var start = new HexPosition(new HexCoordinates(1, 1), HexDirection.Top);
        var target = new HexPosition(new HexCoordinates(3, 1), HexDirection.Top);

        // Act
        var path = sut.FindPath(start, target, MovementType.Jump, 2, 1);

        // Assert
        path.ShouldBeNull("every crossed hex must be at or below the ceiling");
    }

    [Fact]
    public void FindJumpPath_ChoosesALegalShortestRouteWhenAnotherIsBlocked()
    {
        // Arrange - two shortest routes via (3,2) and (3,3); the first is too high
        var sut = CreateFlatMap(5, 3, (q, r) => q == 3 && r == 2 ? 5 : 0);
        var start = new HexPosition(new HexCoordinates(2, 2), HexDirection.Top);
        var target = new HexPosition(new HexCoordinates(4, 2), HexDirection.Top);

        // Act
        var path = sut.FindPath(start, target, MovementType.Jump, 2, 1);

        // Assert
        path.ShouldNotBeNull();
        path.StraightLineDistance.ShouldBe(2, "the chosen route must still be a shortest route");
        path.Hexes.ShouldContain(new HexCoordinates(3, 3));
        path.Hexes.ShouldNotContain(new HexCoordinates(3, 2));
    }

    [Fact]
    public void FindJumpPath_BacktracksOutOfAShortestRouteDeadEnd()
    {
        // Arrange - two shortest routes leave the start through (2,1) and (1,2). The first is a
        // dead end: its only shortest continuation (2,2) is above the ceiling, so the search must
        // drop it and try the second branch to reach (2,3).
        var sut = CreateFlatMap(3, 3, (q, r) => q == 2 && r == 2 ? 5 : 0);
        var start = new HexPosition(new HexCoordinates(1, 1), HexDirection.Top);
        var target = new HexPosition(new HexCoordinates(2, 3), HexDirection.Top);

        // Act
        var path = sut.FindPath(start, target, MovementType.Jump, 3, 1);

        // Assert
        path.ShouldNotBeNull("the second shortest route clears the ceiling");
        path.StraightLineDistance.ShouldBe(3, "backtracking must not lengthen the route");
        path.Segments
            .Where(segment => segment.From.Coordinates != segment.To.Coordinates)
            .Select(segment => segment.To.Coordinates)
            .ShouldBe(new[]
            {
                new HexCoordinates(1, 2),
                new HexCoordinates(1, 3),
                new HexCoordinates(2, 3)
            });
        path.Hexes.ShouldNotContain(new HexCoordinates(2, 1), "the dead-end branch must be dropped");
        path.Hexes.ShouldNotContain(new HexCoordinates(2, 2));
        path.Hexes.ShouldContain(new HexCoordinates(1, 2));
        path.Hexes.ShouldContain(new HexCoordinates(1, 3));
    }

    [Fact]
    public void FindJumpPath_IgnoresTreeHeightForClearance()
    {
        // Arrange - a light woods hex still has the underlying level as its reference level
        var sut = CreateFlatMap(4, 1, (_, _) => 0);
        sut.GetHex(new HexCoordinates(2, 1))!.AddTerrain(new LightWoodsTerrain());
        var start = new HexPosition(new HexCoordinates(1, 1), HexDirection.Top);
        var target = new HexPosition(new HexCoordinates(4, 1), HexDirection.Top);

        // Act
        var path = sut.FindPath(start, target, MovementType.Jump, 3, 1);

        // Assert
        path.ShouldNotBeNull("trees do not count toward the jump-height ceiling");
        path.Segments[0].To.AirborneLevel.ShouldBe(0);
    }

    [Fact]
    public void FindJumpPath_UsesBridgeDeckForClearance()
    {
        // Arrange - a level 0 bridge deck of height 2 must clear a ceiling of 1
        var sut = CreateFlatMap(3, 1, (_, _) => 0);
        sut.GetHex(new HexCoordinates(2, 1))!.AddTerrain(new BridgeTerrain(2, 0));
        var start = new HexPosition(new HexCoordinates(1, 1), HexDirection.Top);
        var target = new HexPosition(new HexCoordinates(3, 1), HexDirection.Top);

        // Act
        var oneMpPath = sut.FindPath(start, target, MovementType.Jump, 1, 1);
        var twoMpPath = sut.FindPath(start, target, MovementType.Jump, 2, 1);

        // Assert
        oneMpPath.ShouldBeNull("the bridge deck at level 2 exceeds a ceiling of 1");
        twoMpPath.ShouldNotBeNull("a ceiling of 2 clears the bridge deck");
    }

    [Fact]
    public void FindJumpPath_UsesWaterSurfaceForClearance()
    {
        // Arrange - water at level 2 with depth 3; only its surface counts
        var sut = CreateFlatMap(3, 1, (q, _) => q == 1 ? -2 : q == 2 ? 2 : 0);
        sut.GetHex(new HexCoordinates(2, 1))!.AddTerrain(new WaterTerrain(-3));
        var start = new HexPosition(new HexCoordinates(1, 1), HexDirection.Top);
        var target = new HexPosition(new HexCoordinates(3, 1), HexDirection.Top);

        // Act
        var path = sut.FindPath(start, target, MovementType.Jump, 2, 1);

        // Assert
        path.ShouldBeNull("the water surface is level 2, above the ceiling of 0");
    }

    [Fact]
    public void FindJumpPath_ClampsProfileAboveTheReferenceLevel()
    {
        // Arrange - the profile between low anchors would pass through empty air at (2,1),
        // but that hex is a level 5 hill, so the profile must not dip below it
        var sut = CreateFlatMap(4, 1, (q, _) => q == 2 ? 5 : 0);
        var start = new HexPosition(new HexCoordinates(1, 1), HexDirection.Top);
        var target = new HexPosition(new HexCoordinates(4, 1), HexDirection.Top);

        // Act
        var path = sut.FindPath(start, target, MovementType.Jump, 5, 1);

        // Assert
        path.ShouldNotBeNull();
        path.Segments[0].To.AirborneLevel.ShouldBe(5);
        path.Segments[1].From.AirborneLevel.ShouldBe(5);
    }

    [Fact]
    public void FindJumpPath_DescendingProfile_InterpolatesBelowTheStartLevel()
    {
        // Arrange - a jump from a level 4 hill down to flat ground, with no raised approach hex
        var sut = CreateFlatMap(4, 1, (q, _) => q == 1 ? 4 : 0);
        var start = new HexPosition(new HexCoordinates(1, 1), HexDirection.Top);
        var target = new HexPosition(new HexCoordinates(4, 1), HexDirection.Top);

        // Act
        var path = sut.FindPath(start, target, MovementType.Jump, 3, 1);

        // Assert
        path.ShouldNotBeNull();
        path.Start.AirborneLevel.ShouldBeNull("the jump start is grounded");
        path.Destination.AirborneLevel.ShouldBeNull("the jump destination is grounded");
        path.Segments[0].To.AirborneLevel.ShouldBe(2,
            "the descending profile drops halfway from level 4 to the approach waypoint at level 0");
        path.Segments[1].To.AirborneLevel.ShouldBe(0, "the approach hex is the lowest waypoint");
    }

    [Fact]
    public void FindJumpPath_BridgeStart_UsesBridgeDeckAsStartLevel()
    {
        // Arrange - the bridge deck is level 5, so 1 Jumping MP gives a ceiling of 6
        var sut = CreateFlatMap(2, 1, (q, _) => q == 2 ? 6 : 0);
        sut.GetHex(new HexCoordinates(1, 1))!.AddTerrain(new BridgeTerrain(5, 0));
        var start = new HexPosition(new HexCoordinates(1, 1), HexDirection.Top, HexSurface.Bridge);
        var target = new HexPosition(new HexCoordinates(2, 1), HexDirection.Top);

        // Act
        var path = sut.FindPath(start, target, MovementType.Jump, 1, 1);

        // Assert
        path.ShouldNotBeNull("the bridge deck, not the hex level, is the jump start level");
    }

    [Fact]
    public void FindJumpPath_WaterStart_UsesWaterBottomAsStartLevel()
    {
        // Arrange - water at level 0 with depth 2 starts the jump at level -2
        var sut = CreateFlatMap(2, 1, (q, _) => q == 2 ? 2 : 0);
        sut.GetHex(new HexCoordinates(1, 1))!.AddTerrain(new WaterTerrain(-2));
        var start = new HexPosition(new HexCoordinates(1, 1), HexDirection.Top);
        var target = new HexPosition(new HexCoordinates(2, 1), HexDirection.Top);

        // Act - a ceiling of -2 + 3 = 1 cannot clear a level 2 destination
        var path = sut.FindPath(start, target, MovementType.Jump, 3, 1);

        // Assert
        path.ShouldBeNull("the water bottom, not the surface, is the jump start level");
    }

    [Fact]
    public void FindJumpPath_CacheSeparatesDifferentJumpBudgets()
    {
        // Arrange - the same endpoints yield different ceilings for different budgets
        var sut = CreateFlatMap(2, 1, (q, _) => q == 2 ? 4 : 0);
        var start = new HexPosition(new HexCoordinates(1, 1), HexDirection.Top);
        var target = new HexPosition(new HexCoordinates(2, 1), HexDirection.Top);

        // Act
        var permissivePath = sut.FindPath(start, target, MovementType.Jump, 4, 1);
        var narrowPath = sut.FindPath(start, target, MovementType.Jump, 1, 1);

        // Assert
        permissivePath.ShouldNotBeNull();
        narrowPath.ShouldBeNull("the cached path must not be reused under a tighter jump ceiling");
    }

    [Fact]
    public void GetJumpReachableHexes_ExcludesDestinationWithoutLegalShortestRoute()
    {
        // Arrange - both shortest midpoints are illegal, so only a longer route exists
        var sut = CreateFlatMap(5, 3, (q, r) => q == 3 && (r == 2 || r == 3) ? 5 : 0);
        var start = new HexCoordinates(2, 2);
        var target = new HexCoordinates(4, 2);

        // Act
        var reachable = sut.GetJumpReachableHexes(start, 4).Select(h => h.Coordinates).ToList();

        // Assert
        reachable.ShouldNotContain(target,
            "a longer detour does not make a jump to the destination legal");
        reachable.ShouldContain(start);
    }

    [Fact]
    public void GetJumpReachableHexes_IncludesDestinationWithLegalShortestRoute()
    {
        // Arrange - one of the two shortest midpoints is legal
        var sut = CreateFlatMap(5, 3, (q, r) => q == 3 && r == 2 ? 5 : 0);
        var start = new HexCoordinates(2, 2);

        // Act
        var reachable = sut.GetJumpReachableHexes(start, 2).ToList();

        // Assert
        var target = reachable.Single(h => h.Coordinates == new HexCoordinates(4, 2));
        target.Cost.ShouldBe(2, "cost is the number of hexes in the shortest route");
    }

    [Fact]
    public void GetJumpReachableHexes_CanJumpOverAProhibitedHex()
    {
        // Arrange - the midpoint is prohibited but a jump passes over it
        var sut = CreateFlatMap(3, 1, (_, _) => 0);
        var start = new HexCoordinates(1, 1);
        var target = new HexCoordinates(3, 1);
        var prohibited = new HashSet<HexCoordinates> { new(2, 1) };

        // Act
        var reachable = sut.GetJumpReachableHexes(start, 2, prohibited).Select(h => h.Coordinates).ToList();

        // Assert
        reachable.ShouldContain(target, "prohibited hexes only block destinations");
        reachable.ShouldNotContain(new HexCoordinates(2, 1));
        reachable.ShouldContain(start);
    }

    [Fact]
    public void GetJumpReachableHexes_BridgeStart_UsesBridgeDeckAsStartLevel()
    {
        // Arrange - a level 0 bridge deck of height 5 gives a ceiling of 6 with 1 Jumping MP
        var sut = CreateFlatMap(2, 1, (q, _) => q == 2 ? 6 : 0);
        sut.GetHex(new HexCoordinates(1, 1))!.AddTerrain(new BridgeTerrain(5, 0));
        var start = new HexCoordinates(1, 1);

        // Act
        var fromDeck = sut.GetJumpReachableHexes(start, 1, startSurface: HexSurface.Bridge)
            .Select(h => h.Coordinates).ToList();
        var fromGround = sut.GetJumpReachableHexes(start, 1, startSurface: HexSurface.Ground)
            .Select(h => h.Coordinates).ToList();

        // Assert
        fromDeck.ShouldContain(new HexCoordinates(1, 1));
        fromDeck.ShouldContain(new HexCoordinates(2, 1));
        fromGround.ShouldContain(new HexCoordinates(1, 1));
        fromGround.ShouldNotContain(new HexCoordinates(2, 1),
            "under the bridge the start level is the hex level, not the deck");
    }

    [Fact]
    public void GetJumpReachableHexes_WaterStart_UsesWaterBottomAsStartLevel()
    {
        // Arrange - water at level 0 with depth 2 starts at level -2, so 3 MP give a ceiling of 1
        var sut = CreateFlatMap(2, 1, (q, _) => q == 2 ? 2 : 0);
        sut.GetHex(new HexCoordinates(1, 1))!.AddTerrain(new WaterTerrain(-2));
        var start = new HexCoordinates(1, 1);

        // Act
        var reachable = sut.GetJumpReachableHexes(start, 3).Select(h => h.Coordinates).ToList();

        // Assert
        reachable.ShouldNotContain(new HexCoordinates(2, 1),
            "the water bottom, not the surface, is the jump start level");
        reachable.ShouldContain(new HexCoordinates(1, 1));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void GetJumpReachableHexes_WithNonPositiveMovementPoints_ReturnsEmpty(int movementPoints)
    {
        // Arrange
        var sut = CreateFlatMap(3, 3, (_, _) => 0);

        // Act
        var reachable = sut.GetJumpReachableHexes(new HexCoordinates(2, 2), movementPoints);

        // Assert
        reachable.ShouldBeEmpty("a jump needs at least one movement point");
    }

    [Fact]
    public void GetJumpReachableHexes_WithStartOffTheMap_ReturnsEmpty()
    {
        // Arrange
        var sut = CreateFlatMap(3, 3, (_, _) => 0);

        // Act
        var reachable = sut.GetJumpReachableHexes(new HexCoordinates(0, 0), 2);

        // Assert
        reachable.ShouldBeEmpty("an off-map start has no hex to measure the ceiling from");
    }

    [Fact]
    public void GetHexEdges_ReturnsSixEdges()
    {
        // Arrange
        var sut = BattleMapFactory.GenerateMap(3, 3,
            new SingleTerrainGenerator(3, 3, new ClearTerrain()));
        var coordinates = new HexCoordinates(2, 2);

        // Act
        var edges = sut.GetHexEdges(coordinates);

        // Assert
        edges.Count.ShouldBe(6);
        edges.Select(e => e.Direction).ShouldBe(HexDirectionExtensions.AllDirections);
    }

    [Fact]
    public void GetHexEdges_ReturnsCorrectCoordinates()
    {
        // Arrange
        var sut = BattleMapFactory.GenerateMap(3, 3,
            new SingleTerrainGenerator(3, 3, new ClearTerrain()));
        var coordinates = new HexCoordinates(2, 2);

        // Act
        var edges = sut.GetHexEdges(coordinates);

        // Assert
        edges.ShouldAllBe(e => e.Coordinates == coordinates);
    }

    [Fact]
    public void GetHexEdges_WithSameLevel_ReturnsZeroElevationDifference()
    {
        // Arrange
        var sut = BattleMapFactory.GenerateMap(3, 3,
            new SingleTerrainGenerator(3, 3, new ClearTerrain()));
        var coordinates = new HexCoordinates(2, 2);

        // Act
        var edges = sut.GetHexEdges(coordinates);

        // Assert
        edges.ShouldAllBe(e => e.ElevationDifference == 0);
    }

    [Fact]
    public void GetHexEdges_WithHigherNeighbor_ReturnsNegativeElevationDifference()
    {
        // Arrange
        var sut = new BattleMap(2, 2);
        var centerHex = new Hex(new HexCoordinates(1, 1));
        var higherNeighbor = new Hex(new HexCoordinates(1, 2), 3);
        sut.AddHex(centerHex);
        sut.AddHex(higherNeighbor);

        // Act
        var edges = sut.GetHexEdges(new HexCoordinates(1, 1));

        // Assert
        var topEdge = edges.First(e => e.Direction == HexDirection.Bottom);
        topEdge.ElevationDifference.ShouldBe(-3); // 0 - 3 = -3
    }

    [Fact]
    public void GetHexEdges_WithLowerNeighbor_ReturnsPositiveElevationDifference()
    {
        // Arrange
        var sut = new BattleMap(2, 2);
        var centerHex = new Hex(new HexCoordinates(1, 1), 5);
        var lowerNeighbor = new Hex(new HexCoordinates(1, 2), 2);
        sut.AddHex(centerHex);
        sut.AddHex(lowerNeighbor);

        // Act
        var edges = sut.GetHexEdges(new HexCoordinates(1, 1));

        // Assert
        var topEdge = edges.First(e => e.Direction == HexDirection.Bottom);
        topEdge.ElevationDifference.ShouldBe(3); // 5 - 2 = 3
    }

    [Fact]
    public void GetHexEdges_AtMapBoundary_ReturnsZeroElevationDifferenceForMissingNeighbors()
    {
        // Arrange
        var sut = BattleMapFactory.GenerateMap(2, 2,
            new SingleTerrainGenerator(2, 2, new ClearTerrain()));
        // Make the corner raised 
        sut.AddHex(new Hex(new HexCoordinates(1, 1), level: 2));
        var cornerCoordinates = new HexCoordinates(1, 1);

        // Act
        var edges = sut.GetHexEdges(cornerCoordinates);

        // Assert
        // Corner hex has neighbors outside map boundaries - those should have elevation difference 0
        edges.Count.ShouldBe(6);
        edges
            .Where(e => sut.GetHex(cornerCoordinates.GetNeighbour(e.Direction)) == null)
            .ShouldAllBe(e => e.ElevationDifference == 0);
        edges
            .Where(e => sut.GetHex(cornerCoordinates.GetNeighbour(e.Direction)) != null)
            .ShouldAllBe(e => e.ElevationDifference == 2);
    }

    [Fact]
    public void GetHexEdges_WithNonExistentHex_ReturnsEmptyList()
    {
        // Arrange
        var sut = new BattleMap(2, 2);
        sut.AddHex(new Hex(new HexCoordinates(1, 1)));
        var nonExistentCoords = new HexCoordinates(2, 2);

        // Act
        var edges = sut.GetHexEdges(nonExistentCoords);

        // Assert
        edges.ShouldBeEmpty();
    }

    [Fact]
    public void GetHexEdges_WithMixedElevations_ReturnsCorrectDifferences()
    {
        // Arrange
        var sut = new BattleMap(3, 3);
        var centerHex = new Hex(new HexCoordinates(2, 2), 3);
        sut.AddHex(centerHex);

        // Add neighbors with different levels
        var topNeighbor = new Hex(new HexCoordinates(2, 1), 5);    // Higher
        var bottomNeighbor = new Hex(new HexCoordinates(2, 3), 1); // Lower
        var topRightNeighbor = new Hex(new HexCoordinates(3, 1), 3); // Same
        sut.AddHex(topNeighbor);
        sut.AddHex(bottomNeighbor);
        sut.AddHex(topRightNeighbor);

        // Act
        var edges = sut.GetHexEdges(new HexCoordinates(2, 2));

        // Assert
        var topEdge = edges.First(e => e.Direction == HexDirection.Top);
        topEdge.ElevationDifference.ShouldBe(-2); // 3 - 5 = -2

        var bottomEdge = edges.First(e => e.Direction == HexDirection.Bottom);
        bottomEdge.ElevationDifference.ShouldBe(2); // 3 - 1 = 2

        var topRightEdge = edges.First(e => e.Direction == HexDirection.TopRight);
        topRightEdge.ElevationDifference.ShouldBe(0); // 3 - 3 = 0
    }

    [Fact]
    public void GetLineOfSight_Unblocked_IncludesTargetHexInPath()
    {
        // Arrange
        var sut = new BattleMapFactory()
            .GenerateMap(1, 5, new SingleTerrainGenerator(1, 5, new ClearTerrain()));
        var from = new HexCoordinates(1, 1);
        var to = new HexCoordinates(1, 5);
        
        // Act
        var result = sut.GetLineOfSight(from, to, 2, 2);

        // Assert
        result.HasLineOfSight.ShouldBeTrue();
        result.HexPath.Count.ShouldBe(4, "Path should include all intervening hexes plus target hex");
        
        // Verify the last hex in the path is the target hex
        var lastHexInfo = result.HexPath[^1];
        lastHexInfo.Hex.Coordinates.ShouldBe(to, "Last hex in path should be the target hex");
        
        // Verify the target hex has the correct interpolated height (target level + target height = 0 + 2 = 2)
        lastHexInfo.InterpolatedLosHeight.ShouldBe(2);
        
        // Clear terrain has ceiling 0, which is less than LOS height 2, so the contribution should be 0
        lastHexInfo.InterveningFactor.ShouldBe(0, "Clear terrain should not contribute to intervening factor when below LOS line");
    }

    [Fact]
    public void GetLineOfSight_Unblocked_WithTargetWoods_IncludesTargetContribution()
    {
        // Arrange
        var sut = new BattleMapFactory()
            .GenerateMap(1,3, new SingleTerrainGenerator(1,3, new ClearTerrain()));
        var from = new HexCoordinates(1, 1);
        var to = new HexCoordinates(1, 3);
        
        // Add heavy woods to target hex (ceiling = 2, intervening factor = 2)
        var targetHex = sut.GetHex(to)!;
        targetHex.AddTerrain(new HeavyWoodsTerrain());

        // Act - Attacker height 2, target height 2, LOS line at target = 0 + 2 = 2
        var result = sut.GetLineOfSight(from, to, 2, 2);

        // Assert
        result.HasLineOfSight.ShouldBeTrue();
        result.HexPath.Count.ShouldBe(2, "Path should include intervening hex plus target hex");
        
        // Find the target hex in a path
        var targetHexInfo = result.HexPath[^1];
        targetHexInfo.Hex.Coordinates.ShouldBe(to);
        
        // Heavy woods ceiling (2) >= LOS height (2), so it contributes
        targetHexInfo.InterveningFactor.ShouldBe(2, "Heavy woods at target should contribute intervening factor");
        result.TotalInterveningFactor.ShouldBe(0); // but the target hex doesn't contribute to the total factor
    }

    [Fact]
    public void GetLineOfSight_Blocked_WhenAttackerSubmergedAndTargetNotSubmerged()
    {
        // Arrange
        var sut = new BattleMap(1, 3);
        var from = new HexCoordinates(1, 1);
        var to = new HexCoordinates(1, 3);

        // Attacker hex has deep water (depth -2) with unit height 1 (standing mech)
        var fromHex = new Hex(from);
        fromHex.AddTerrain(new WaterTerrain(-2));
        sut.AddHex(fromHex);
        
        // Target hex has no water
        var toHex = new Hex(to);
        toHex.AddTerrain(new ClearTerrain());
        sut.AddHex(toHex);

        // Act - Attacker is submerged (depth 2 >= height 1), target is not submerged (no water, height 1)
        var result = sut.GetLineOfSight(from, to, 1, 1);

        // Assert
        result.HasLineOfSight.ShouldBeFalse();
        result.BlockReason.ShouldBe(LineOfSightBlockReason.WaterSubmersion);
        result.BlockingHexCoordinates.ShouldBe(from);
    }

    [Fact]
    public void GetLineOfSight_Blocked_WhenTargetSubmergedAndAttackerNotSubmerged()
    {
        // Arrange
        var sut = new BattleMap(1, 3);
        var from = new HexCoordinates(1, 1);
        var to = new HexCoordinates(1, 3);

        // Attacker hex has no water
        var fromHex = new Hex(from);
        fromHex.AddTerrain(new ClearTerrain());
        sut.AddHex(fromHex);

        // Target hex has deep water (depth -2) with unit height 1 (standing mech)
        var toHex = new Hex(to);
        toHex.AddTerrain(new WaterTerrain(-2));
        sut.AddHex(toHex);

        // Act - Attacker is not submerged (no water), target is submerged (depth 2 >= height 1)
        var result = sut.GetLineOfSight(from, to, 1, 1);

        // Assert
        result.HasLineOfSight.ShouldBeFalse();
        result.BlockReason.ShouldBe(LineOfSightBlockReason.WaterSubmersion);
        result.BlockingHexCoordinates.ShouldBe(to);
    }

    [Fact]
    public void GetLineOfSight_Clear_WhenBothUnitsSubmerged()
    {
        // Arrange
        var sut = new BattleMap(1, 3);
        var from = new HexCoordinates(1, 1);
        var to = new HexCoordinates(1, 3);
        var midCoordinates = new HexCoordinates(1, 2);

        // Both hexes have deep water (depth -2) with unit height 1
        var fromHex = new Hex(from);
        fromHex.AddTerrain(new WaterTerrain(-2));
        sut.AddHex(fromHex);
        
        var midHex = new Hex(midCoordinates);
        midHex.AddTerrain(new WaterTerrain(-2));
        sut.AddHex(midHex);
        
        var toHex = new Hex(to);
        toHex.AddTerrain(new WaterTerrain(-2));
        sut.AddHex(toHex);

        // Act - Both are submerged (depth 2 >= height 1), so LOS should be clear
        var result = sut.GetLineOfSight(from, to, 1, 1);

        // Assert
        result.HasLineOfSight.ShouldBeTrue();
    }

    [Fact]
    public void GetLineOfSight_Clear_WhenAttackerInShallowWater_NotSubmerged()
    {
        // Arrange
        var sut = new BattleMap(1, 3);
        var from = new HexCoordinates(1, 1);
        var to = new HexCoordinates(1, 3);

        // Attacker hex has shallow water (depth 0), unit is standing (height 1)
        var fromHex = new Hex(from);
        fromHex.AddTerrain(new WaterTerrain(0));
        sut.AddHex(fromHex);

        sut.AddHex(new Hex(new HexCoordinates(1, 2)));

        var toHex = new Hex(to);
        toHex.AddTerrain(new ClearTerrain());
        sut.AddHex(toHex);

        // Act - Shallow water (depth 0) < unit height (1), so not submerged. Target also isn't submerged (height 1)
        var result = sut.GetLineOfSight(from, to, 1, 1);

        // Assert
        result.HasLineOfSight.ShouldBeTrue();
    }

    [Fact]
    public void GetLineOfSight_Blocked_WhenTargetOnBridgeOverWater_SurfaceOmittedDefaultsToGround()
    {
        var sut = CreateDeepWaterBridgeMapAcross(from: new HexCoordinates(1, 1), to: new HexCoordinates(1, 3));

        var result = sut.GetLineOfSight(new HexCoordinates(1, 1), new HexCoordinates(1, 3), 1, 1);

        result.HasLineOfSight.ShouldBeFalse();
        result.BlockReason.ShouldBe(LineOfSightBlockReason.WaterSubmersion);
    }

    [Fact]
    public void GetLineOfSight_Clear_WhenTargetOnBridgeOverWater_NullSurfaceInfersBridge()
    {
        // Callers that do not know the occupant surface pass null to opt into optimistic bridge inference.
        var sut = CreateDeepWaterBridgeMapAcross(from: new HexCoordinates(1, 1), to: new HexCoordinates(1, 3));

        var result = sut.GetLineOfSight(
            new HexCoordinates(1, 1), new HexCoordinates(1, 3), 1, 1, toSurface: null);

        result.HasLineOfSight.ShouldBeTrue("Optimistic bridge inference should prevent WaterSubmersion block");
    }

    [Fact]
    public void GetLineOfSight_CoordinateDefaultsMatchPositionOverload_ForBridgeEndpoint()
    {
        var sut = CreateDeepWaterBridgeMapAcross(from: new HexCoordinates(1, 1), to: new HexCoordinates(1, 3));
        var from = new HexCoordinates(1, 1);
        var to = new HexCoordinates(1, 3);
        var attacker = new HexPosition(from, HexDirection.Top);
        var targetOnGround = new HexPosition(to, HexDirection.Top);
        var targetOnBridge = targetOnGround with { Surface = HexSurface.Bridge };

        var coordinateDefault = sut.GetLineOfSight(from, to, 1, 1);
        var coordinateGround = sut.GetLineOfSight(from, to, 1, 1, toSurface: HexSurface.Ground);
        var coordinateInferred = sut.GetLineOfSight(from, to, 1, 1, toSurface: null);
        var coordinateBridge = sut.GetLineOfSight(from, to, 1, 1, toSurface: HexSurface.Bridge);
        var positionGround = sut.GetLineOfSight(attacker, targetOnGround, 1, 1);
        var positionBridge = sut.GetLineOfSight(attacker, targetOnBridge, 1, 1);

        coordinateDefault.HasLineOfSight.ShouldBe(positionGround.HasLineOfSight);
        coordinateDefault.BlockReason.ShouldBe(positionGround.BlockReason);
        coordinateGround.HasLineOfSight.ShouldBe(positionGround.HasLineOfSight);
        coordinateInferred.HasLineOfSight.ShouldBeTrue();
        coordinateBridge.HasLineOfSight.ShouldBe(positionBridge.HasLineOfSight);
        positionBridge.HasLineOfSight.ShouldBeTrue();
    }

    [Fact]
    public void GetLineOfSight_CoordinateDefaultsMatchPositionOverload_ForBridgeAttacker()
    {
        var sut = new BattleMap(1, 3);
        var from = new HexCoordinates(1, 1);
        var to = new HexCoordinates(1, 3);
        var fromHex = new Hex(from);
        fromHex.AddTerrain(new WaterTerrain(-2));
        fromHex.AddTerrain(new BridgeTerrain(0, 0));
        sut.AddHex(fromHex);
        sut.AddHex(new Hex(new HexCoordinates(1, 2)));
        var toHex = new Hex(to);
        toHex.AddTerrain(new ClearTerrain());
        sut.AddHex(toHex);

        var attackerOnGround = new HexPosition(from, HexDirection.Top);
        var attackerOnBridge = attackerOnGround with { Surface = HexSurface.Bridge };
        var target = new HexPosition(to, HexDirection.Top);

        var coordinateDefault = sut.GetLineOfSight(from, to, 1, 1);
        var coordinateInferred = sut.GetLineOfSight(from, to, 1, 1, fromSurface: null);
        var positionGround = sut.GetLineOfSight(attackerOnGround, target, 1, 1);
        var positionBridge = sut.GetLineOfSight(attackerOnBridge, target, 1, 1);

        coordinateDefault.HasLineOfSight.ShouldBe(positionGround.HasLineOfSight);
        coordinateDefault.BlockReason.ShouldBe(positionGround.BlockReason);
        positionGround.BlockReason.ShouldBe(LineOfSightBlockReason.WaterSubmersion);
        coordinateInferred.HasLineOfSight.ShouldBe(positionBridge.HasLineOfSight);
        positionBridge.HasLineOfSight.ShouldBeTrue();
    }

    [Fact]
    public void GetLineOfSight_CoordinateDefaultQueryModeMatchesPositionOverload()
    {
        var sut = new BattleMap(1, 3);
        var from = new HexCoordinates(1, 1);
        var to = new HexCoordinates(1, 3);

        var fromHex = new Hex(from);
        fromHex.AddTerrain(new ClearTerrain());
        sut.AddHex(fromHex);
        sut.AddHex(new Hex(new HexCoordinates(1, 2), 2));
        var toHex = new Hex(to, 3);
        toHex.AddTerrain(new ClearTerrain());
        sut.AddHex(toHex);

        var attacker = new HexPosition(from, HexDirection.Top);
        var target = new HexPosition(to, HexDirection.Top);
        var positionResult = sut.GetLineOfSight(attacker, target, 2, 1);
        var coordinateDefault = sut.GetLineOfSight(from, to, 2, 1);
        var heightless = sut.GetLineOfSight(from, to, 2, 1, isHeightlessQuery: true);

        positionResult.HasLineOfSight.ShouldBeFalse();
        coordinateDefault.HasLineOfSight.ShouldBe(positionResult.HasLineOfSight);
        coordinateDefault.BlockReason.ShouldBe(positionResult.BlockReason);
        heightless.HasLineOfSight.ShouldBeTrue();
    }

    private static BattleMap CreateDeepWaterBridgeMapAcross(HexCoordinates from, HexCoordinates to)
    {
        var sut = new BattleMap(1, 3);

        var fromHex = new Hex(from);
        fromHex.AddTerrain(new ClearTerrain());
        sut.AddHex(fromHex);
        sut.AddHex(new Hex(new HexCoordinates(1, 2)));

        var toHex = new Hex(to);
        toHex.AddTerrain(new WaterTerrain(-2));
        toHex.AddTerrain(new BridgeTerrain(0, 0));
        sut.AddHex(toHex);

        return sut;
    }

    [Fact]
    public void GetLineOfSight_Clear_WhenEndpointSuppliedWithBridgeSurfaceOverWater()
    {
        // Occupied endpoint: explicit Bridge surface over deep water should not block.
        var sut = new BattleMap(1, 3);
        var from = new HexCoordinates(1, 1);
        var to = new HexCoordinates(1, 3);

        var fromHex = new Hex(from);
        fromHex.AddTerrain(new ClearTerrain());
        sut.AddHex(fromHex);

        sut.AddHex(new Hex(new HexCoordinates(1, 2)));

        var toHex = new Hex(to);
        toHex.AddTerrain(new WaterTerrain(-2));
        toHex.AddTerrain(new BridgeTerrain(0, 0));
        sut.AddHex(toHex);

        var result = sut.GetLineOfSight(from, to, 1, 1, toSurface: HexSurface.Bridge);

        result.HasLineOfSight.ShouldBeTrue("Explicit Bridge surface should not trigger WaterSubmersion");
    }

    [Fact]
    public void GetLineOfSight_Blocked_WhenEndpointSuppliedWithGroundSurfaceOverDeepWater()
    {
        // Occupied endpoint: explicit Ground surface over deep water should still block.
        var sut = new BattleMap(1, 3);
        var from = new HexCoordinates(1, 1);
        var to = new HexCoordinates(1, 3);

        var fromHex = new Hex(from);
        fromHex.AddTerrain(new ClearTerrain());
        sut.AddHex(fromHex);

        sut.AddHex(new Hex(new HexCoordinates(1, 2)));

        var toHex = new Hex(to);
        toHex.AddTerrain(new WaterTerrain(-2));
        toHex.AddTerrain(new BridgeTerrain(0, 0));
        sut.AddHex(toHex);

        var result = sut.GetLineOfSight(from, to, 1, 1, toSurface: HexSurface.Ground);

        result.HasLineOfSight.ShouldBeFalse();
        result.BlockReason.ShouldBe(LineOfSightBlockReason.WaterSubmersion);
        result.BlockingHexCoordinates.ShouldBe(to);
    }

    [Fact]
    public void GetLineOfSight_Blocked_WhenPlainWaterHex_NoBridge_NoSurfaceSupplied()
    {
        // Control: plain water hex (no bridge, no surface supplied) should still block.
        var sut = new BattleMap(1, 3);
        var from = new HexCoordinates(1, 1);
        var to = new HexCoordinates(1, 3);

        var fromHex = new Hex(from);
        fromHex.AddTerrain(new ClearTerrain());
        sut.AddHex(fromHex);

        sut.AddHex(new Hex(new HexCoordinates(1, 2)));

        var toHex = new Hex(to);
        toHex.AddTerrain(new WaterTerrain(-2));
        sut.AddHex(toHex);

        var result = sut.GetLineOfSight(from, to, 1, 1);

        result.HasLineOfSight.ShouldBeFalse();
        result.BlockReason.ShouldBe(LineOfSightBlockReason.WaterSubmersion);
        result.BlockingHexCoordinates.ShouldBe(to);
    }

    [Fact]
    public void ConvertPathToSegments_AscendingPath_SetsPositiveElevationChange()
    {
        // Arrange
        var sut = new BattleMap(2, 1);
        var hex1 = new Hex(new HexCoordinates(1, 1), level: 0);
        hex1.AddTerrain(new ClearTerrain());
        sut.AddHex(hex1);
        var hex2 = new Hex(new HexCoordinates(2, 1), level: 2);
        hex2.AddTerrain(new ClearTerrain());
        sut.AddHex(hex2);

        var start = new HexPosition(new HexCoordinates(1, 1), HexDirection.BottomRight);
        var target = new HexPosition(new HexCoordinates(2, 1), HexDirection.BottomRight);

        // Act
        var path = sut.FindPath(start, target, MovementType.Walk, 10, 1);

        // Assert
        path.ShouldNotBeNull();
        var movementSegments = path.Segments.Where(s => s.From.Coordinates != s.To.Coordinates).ToList();
        movementSegments.ShouldNotBeEmpty();
        movementSegments[0].ElevationChange.ShouldBe(2); // level 0 -> level 2
    }

    [Fact]
    public void ConvertPathToSegments_DescendingPath_SetsNegativeElevationChange()
    {
        // Arrange
        var sut = new BattleMap(2, 1);
        var hex1 = new Hex(new HexCoordinates(1, 1), level: 3);
        hex1.AddTerrain(new ClearTerrain());
        sut.AddHex(hex1);
        var hex2 = new Hex(new HexCoordinates(2, 1), level: 0);
        hex2.AddTerrain(new ClearTerrain());
        sut.AddHex(hex2);

        var start = new HexPosition(new HexCoordinates(1, 1), HexDirection.BottomRight);
        var target = new HexPosition(new HexCoordinates(2, 1), HexDirection.BottomRight);

        // Act
        var path = sut.FindPath(start, target, MovementType.Walk, 10, 1);

        // Assert
        path.ShouldNotBeNull();
        var movementSegments = path.Segments.Where(s => s.From.Coordinates != s.To.Coordinates).ToList();
        movementSegments.ShouldNotBeEmpty();
        movementSegments[0].ElevationChange.ShouldBe(-3); // level 3 -> level 0
    }

    [Fact]
    public void ConvertPathToSegments_FlatPath_SetsZeroElevationChange()
    {
        // Arrange
        var sut = new BattleMap(2, 1);
        var hex1 = new Hex(new HexCoordinates(1, 1), level: 1);
        hex1.AddTerrain(new ClearTerrain());
        sut.AddHex(hex1);
        var hex2 = new Hex(new HexCoordinates(2, 1), level: 1);
        hex2.AddTerrain(new ClearTerrain());
        sut.AddHex(hex2);

        var start = new HexPosition(new HexCoordinates(1, 1), HexDirection.BottomRight);
        var target = new HexPosition(new HexCoordinates(2, 1), HexDirection.BottomRight);

        // Act
        var path = sut.FindPath(start, target, MovementType.Walk, 10, 1);

        // Assert
        path.ShouldNotBeNull();
        var movementSegments = path.Segments.Where(s => s.From.Coordinates != s.To.Coordinates).ToList();
        movementSegments.ShouldNotBeEmpty();
        movementSegments[0].ElevationChange.ShouldBe(0); // level 1 -> level 1
    }

    [Fact]
    public void ConvertPathToSegments_TurningPath_SetsZeroElevationChange()
    {
        // Arrange
        var sut = new BattleMap(1, 1);
        var hex = new Hex(new HexCoordinates(1, 1), level: 0);
        hex.AddTerrain(new ClearTerrain());
        sut.AddHex(hex);
        var start = new HexPosition(new HexCoordinates(1, 1), HexDirection.Top);
        var target = new HexPosition(new HexCoordinates(1, 1), HexDirection.Bottom);

        // Act
        var path = sut.FindPath(start, target, MovementType.Walk, 3, 1);

        // Assert
        path.ShouldNotBeNull();
        path.Segments.All(s => s.ElevationChange == 0).ShouldBeTrue();
    }

    [Fact]
    public void ConvertPathToSegments_WaterHex_AdjustsElevationForDepth()
    {
        // Arrange
        var sut = new BattleMap(2, 1);
        var hex1 = new Hex(new HexCoordinates(1, 1), level: 2);
        hex1.AddTerrain(new ClearTerrain());
        sut.AddHex(hex1);
        // Water depth 1 (WaterTerrain.Height = -1), effective level = 2 - 1 = 1
        var hex2 = new Hex(new HexCoordinates(2, 1), level: 2);
        hex2.AddTerrain(new WaterTerrain(-1));
        sut.AddHex(hex2);

        var start = new HexPosition(new HexCoordinates(1, 1), HexDirection.BottomRight);
        var target = new HexPosition(new HexCoordinates(2, 1), HexDirection.BottomRight);

        // Act - Effective levels: from=2-0=2, to=2-1=1, change=1-2=-1
        var path = sut.FindPath(start, target, MovementType.Walk, 10, 1);

        // Assert
        path.ShouldNotBeNull();
        var movementSegments = path.Segments.Where(s => s.From.Coordinates != s.To.Coordinates).ToList();
        movementSegments.ShouldNotBeEmpty();
        movementSegments[0].ElevationChange.ShouldBe(-1); // effective level 2 -> effective level 1
    }

    [Fact]
    public void FindJumpPath_SetsElevationChange()
    {
        // Arrange
        var sut = new BattleMap(2, 1);
        var hex1 = new Hex(new HexCoordinates(1, 1), level: 0);
        hex1.AddTerrain(new ClearTerrain());
        sut.AddHex(hex1);
        var hex2 = new Hex(new HexCoordinates(2, 1), level: 3);
        hex2.AddTerrain(new ClearTerrain());
        sut.AddHex(hex2);

        var start = new HexPosition(new HexCoordinates(1, 1), HexDirection.Top);
        var target = new HexPosition(new HexCoordinates(2, 1), HexDirection.Top);

        // Act
        var path = sut.FindPath(start, target, MovementType.Jump, 3, 1);

        // Assert
        path.ShouldNotBeNull();
        path.Segments[0].ElevationChange.ShouldBe(3); // level 0 -> level 3
    }

    [Fact]
    public void FindJumpPath_SameHex_SetsZeroElevationChange()
    {
        // Arrange
        var sut = new BattleMap(1, 1);
        var hex = new Hex(new HexCoordinates(1, 1), level: 5);
        hex.AddTerrain(new ClearTerrain());
        sut.AddHex(hex);
        var position = new HexPosition(new HexCoordinates(1, 1), HexDirection.Top);

        // Act
        var path = sut.FindPath(position, position, MovementType.Jump, 3, 1);

        // Assert
        path.ShouldNotBeNull();
        path.Segments[0].ElevationChange.ShouldBe(0);
    }

    [Fact]
    public void FindPath_WaterDepth0ToDepth1_AddsLevelChangeCost()
    {
        var sut = new BattleMap(2, 1);
        var hex1 = new Hex(new HexCoordinates(1, 1), level: 0);
        hex1.AddTerrain(new ClearTerrain());
        sut.AddHex(hex1);
        var hex2 = new Hex(new HexCoordinates(2, 1), level: 0);
        hex2.AddTerrain(new WaterTerrain(-1));
        sut.AddHex(hex2);

        var start = new HexPosition(new HexCoordinates(1, 1), HexDirection.BottomRight);
        var target = new HexPosition(new HexCoordinates(2, 1), HexDirection.BottomRight);

        var path = sut.FindPath(start, target, MovementType.Walk, 5, 1);

        path.ShouldNotBeNull();
        path.TotalCost.ShouldBe(3);
    }

    [Fact]
    public void FindPath_WaterDepth1ToDepth1_SameBedLevel_NoLevelChangeCost()
    {
        var sut = new BattleMap(2, 1);
        var hex1 = new Hex(new HexCoordinates(1, 1), level: 0);
        hex1.AddTerrain(new WaterTerrain(-1));
        sut.AddHex(hex1);
        var hex2 = new Hex(new HexCoordinates(2, 1), level: 0);
        hex2.AddTerrain(new WaterTerrain(-1));
        sut.AddHex(hex2);

        var start = new HexPosition(new HexCoordinates(1, 1), HexDirection.BottomRight);
        var target = new HexPosition(new HexCoordinates(2, 1), HexDirection.BottomRight);

        var path = sut.FindPath(start, target, MovementType.Walk, 5, 1);

        path.ShouldNotBeNull();
        path.TotalCost.ShouldBe(2);
    }

    [Fact]
    public void FindPath_LandToDepth2Water_AddsLevelChangeCost()
    {
        var sut = new BattleMap(2, 1);
        var hex1 = new Hex(new HexCoordinates(1, 1), level: 1);
        hex1.AddTerrain(new ClearTerrain());
        sut.AddHex(hex1);
        var hex2 = new Hex(new HexCoordinates(2, 1), level: 0);
        hex2.AddTerrain(new WaterTerrain(-2));
        sut.AddHex(hex2);

        var start = new HexPosition(new HexCoordinates(1, 1), HexDirection.BottomRight);
        var target = new HexPosition(new HexCoordinates(2, 1), HexDirection.BottomRight);

        var path = sut.FindPath(start, target, MovementType.Walk, 10, 1);

        path.ShouldNotBeNull();
        path.TotalCost.ShouldBe(7);
    }

    [Fact]
    public void FindPath_ThroughMixedWaterDepth_AccumulatesCorrectCost()
    {
        var sut = new BattleMap(3, 1);
        var hex1 = new Hex(new HexCoordinates(1, 1), level: 0);
        hex1.AddTerrain(new ClearTerrain());
        sut.AddHex(hex1);
        var hex2 = new Hex(new HexCoordinates(2, 1), level: 0);
        hex2.AddTerrain(new WaterTerrain(-1));
        sut.AddHex(hex2);
        var hex3 = new Hex(new HexCoordinates(3, 1), level: 0);
        hex3.AddTerrain(new WaterTerrain(-1));
        sut.AddHex(hex3);

        var start = new HexPosition(new HexCoordinates(1, 1), HexDirection.BottomRight);
        var target = new HexPosition(new HexCoordinates(3, 1), HexDirection.BottomRight);

        var path = sut.FindPath(start, target, MovementType.Walk, 10, 1);

        path.ShouldNotBeNull();
        var movementSegments = path.Segments
            .Where(s => s.From.Coordinates != s.To.Coordinates).ToList();
        movementSegments.Count.ShouldBe(2);
        movementSegments[0].Cost.ShouldBe(3);
        movementSegments[1].Cost.ShouldBe(2);
    }

    [Fact]
    public void GetReachableHexes_WaterDepthChange_ExceedsMovementBudget()
    {
        var sut = new BattleMap(2, 1);
        var hex1 = new Hex(new HexCoordinates(1, 1), level: 0);
        hex1.AddTerrain(new ClearTerrain());
        sut.AddHex(hex1);
        var hex2 = new Hex(new HexCoordinates(2, 1), level: 0);
        hex2.AddTerrain(new WaterTerrain(-1));
        sut.AddHex(hex2);

        var start = new HexPosition(new HexCoordinates(1, 1), HexDirection.BottomRight);

        var reachable = sut.GetReachableHexes(start, 2, 1).ToList();

        reachable.Count.ShouldBe(1);
        reachable[0].Coordinates.ShouldBe(new HexCoordinates(1, 1));
    }

    [Fact]
    public void GetReachableHexes_WaterDepthChange_WithSufficientMP_ReachesWaterHex()
    {
        var sut = new BattleMap(2, 1);
        var hex1 = new Hex(new HexCoordinates(1, 1), level: 0);
        hex1.AddTerrain(new ClearTerrain());
        sut.AddHex(hex1);
        var hex2 = new Hex(new HexCoordinates(2, 1), level: 0);
        hex2.AddTerrain(new WaterTerrain(-1));
        sut.AddHex(hex2);

        var start = new HexPosition(new HexCoordinates(1, 1), HexDirection.BottomRight);

        var reachable = sut.GetReachableHexes(start, 3, 1).ToList();

        reachable.Count.ShouldBe(2);
        reachable.ShouldContain(r => r.Coordinates == new HexCoordinates(2, 1));
    }

    [Fact]
    public void GetReachableHexes_SameWaterDepth_DifferentSurfaceLevels_EvaluatesBedLevel()
    {
        var sut = new BattleMap(2, 1);
        var hex1 = new Hex(new HexCoordinates(1, 1), level: 1);
        hex1.AddTerrain(new WaterTerrain(-1));
        sut.AddHex(hex1);
        var hex2 = new Hex(new HexCoordinates(2, 1), level: 0);
        hex2.AddTerrain(new WaterTerrain(-1));
        sut.AddHex(hex2);

        var start = new HexPosition(new HexCoordinates(1, 1), HexDirection.BottomRight);

        var reachable = sut.GetReachableHexes(start, 3, 1).ToList();
        var reachableWithLessMp = sut.GetReachableHexes(start, 2, 1).ToList();

        reachable.Count.ShouldBe(2);
        reachable.ShouldContain(r => r.Coordinates == new HexCoordinates(2, 1));
        reachableWithLessMp.ShouldNotContain(r => r.Coordinates == new HexCoordinates(2, 1));
        reachable.First(r => r.Coordinates == new HexCoordinates(2, 1)).Cost.ShouldBe(3);
    }

    [Fact]
    public void FindPath_MaxLevelChange2_BlocksDepth3WaterEntry()
    {
        var sut = new BattleMap(2, 1);
        var hex1 = new Hex(new HexCoordinates(1, 1), level: 0);
        hex1.AddTerrain(new ClearTerrain());
        sut.AddHex(hex1);
        var hex2 = new Hex(new HexCoordinates(2, 1), level: 0);
        hex2.AddTerrain(new WaterTerrain(-3));
        sut.AddHex(hex2);

        var start = new HexPosition(new HexCoordinates(1, 1), HexDirection.BottomRight);
        var target = new HexPosition(new HexCoordinates(2, 1), HexDirection.BottomRight);

        var path = sut.FindPath(start, target, MovementType.Walk, 10, 1, maxLevelChange: 2);

        path.ShouldBeNull();
    }

    [Fact]
    public void FindPath_MaxLevelChange2_AllowsDepth2WaterEntry()
    {
        var sut = new BattleMap(2, 1);
        var hex1 = new Hex(new HexCoordinates(1, 1), level: 0);
        hex1.AddTerrain(new ClearTerrain());
        sut.AddHex(hex1);
        var hex2 = new Hex(new HexCoordinates(2, 1), level: 0);
        hex2.AddTerrain(new WaterTerrain(-2));
        sut.AddHex(hex2);

        var start = new HexPosition(new HexCoordinates(1, 1), HexDirection.BottomRight);
        var target = new HexPosition(new HexCoordinates(2, 1), HexDirection.BottomRight);

        var path = sut.FindPath(start, target, MovementType.Walk, 10, 1, maxLevelChange: 2);

        path.ShouldNotBeNull();
        path.TotalCost.ShouldBe(6);
    }

    [Fact]
    public void FindPath_MaxLevelChange0_BlocksWaterDepthChange()
    {
        var sut = new BattleMap(2, 1);
        var hex1 = new Hex(new HexCoordinates(1, 1), level: 0);
        hex1.AddTerrain(new ClearTerrain());
        sut.AddHex(hex1);
        var hex2 = new Hex(new HexCoordinates(2, 1), level: 0);
        hex2.AddTerrain(new WaterTerrain(-1));
        sut.AddHex(hex2);

        var start = new HexPosition(new HexCoordinates(1, 1), HexDirection.BottomRight);
        var target = new HexPosition(new HexCoordinates(2, 1), HexDirection.BottomRight);

        var path = sut.FindPath(start, target, MovementType.Walk, 10, 1, maxLevelChange: 0);

        path.ShouldBeNull();
    }

    [Fact]
    public void FindPath_DifferentSurfaceLevels_SameBedLevel_AllowsMove()
    {
        var sut = new BattleMap(2, 1);
        var hex1 = new Hex(new HexCoordinates(1, 1), level: 2);
        hex1.AddTerrain(new WaterTerrain(-1));
        sut.AddHex(hex1);
        var hex2 = new Hex(new HexCoordinates(2, 1), level: 1);
        hex2.AddTerrain(new WaterTerrain(0));
        sut.AddHex(hex2);

        var start = new HexPosition(new HexCoordinates(1, 1), HexDirection.BottomRight);
        var target = new HexPosition(new HexCoordinates(2, 1), HexDirection.BottomRight);

        var path = sut.FindPath(start, target, MovementType.Walk, 5, 1);

        path.ShouldNotBeNull();
        path.TotalCost.ShouldBe(1);
    }

    [Fact]
    public void GetReachableHexes_InsufficientBridgeClearance_ExcludesHex()
    {
        var sut = new BattleMap(2, 1);
        var hex1 = new Hex(new HexCoordinates(1, 1));
        hex1.AddTerrain(new ClearTerrain());
        sut.AddHex(hex1);
        var hex2 = new Hex(new HexCoordinates(2, 1));
        hex2.AddTerrain(new BridgeTerrain(1, 0));
        sut.AddHex(hex2);

        var start = new HexPosition(new HexCoordinates(1, 1), HexDirection.BottomRight);

        var reachable = sut.GetReachableHexes(start, 1, unitHeight: 2).ToList();

        reachable.ShouldNotContain(h => h.Coordinates == new HexCoordinates(2, 1) && h.Surface == HexSurface.Ground,
            "Hex with bridge clearance 1 should not be reachable on Ground surface by unit height 2");
    }

    [Fact]
    public void GetReachableHexes_SufficientBridgeClearance_IncludesHex()
    {
        var sut = new BattleMap(2, 1);
        var hex1 = new Hex(new HexCoordinates(1, 1));
        hex1.AddTerrain(new ClearTerrain());
        sut.AddHex(hex1);
        var hex2 = new Hex(new HexCoordinates(2, 1));
        hex2.AddTerrain(new BridgeTerrain(1, 0));
        sut.AddHex(hex2);

        var start = new HexPosition(new HexCoordinates(1, 1), HexDirection.BottomRight);

        var reachable = sut.GetReachableHexes(start, 1, unitHeight: 1).ToList();

        reachable.ShouldContain(h => h.Coordinates == new HexCoordinates(2, 1) && h.Surface == HexSurface.Ground,
            "Hex with bridge clearance 1 should be reachable on Ground surface by unit height 1");
    }

    [Fact]
    public void GetReachableHexes_RoadToBridgeMovement_BypassesClearanceCheck()
    {
        var sut = new BattleMap(2, 1);
        var hex1 = new Hex(new HexCoordinates(1, 1));
        hex1.AddTerrain(new RoadTerrain());
        sut.AddHex(hex1);
        var hex2 = new Hex(new HexCoordinates(2, 1));
        hex2.AddTerrain(new BridgeTerrain(1, 0));
        sut.AddHex(hex2);

        var start = new HexPosition(new HexCoordinates(1, 1), HexDirection.BottomRight);

        var reachable = sut.GetReachableHexes(start, 3, unitHeight: 3).ToList();

        reachable.ShouldContain(h => h.Coordinates == new HexCoordinates(2, 1) && h.Surface == HexSurface.Bridge && h.Cost == 2,
            "Road-to-bridge movement should bypass clearance check; cost should be 1 (terrain) + 1 (bridge climb)");
    }

    [Theory]
    [InlineData(PathFindingMode.Shortest)]
    [InlineData(PathFindingMode.Longest)]
    public void FindPath_DifferentUnitHeights_ShouldNotShareCache(PathFindingMode mode)
    {
        var sut = BattleMapFactory.GenerateMap(5, 5, new SingleTerrainGenerator(5, 5, new ClearTerrain()));
        var start = new HexPosition(new HexCoordinates(1, 1), HexDirection.Top);
        var target = new HexPosition(new HexCoordinates(3, 3), HexDirection.Bottom);

        var path1 = sut.FindPath(start, target, MovementType.Walk, 10, 1, null, mode);
        path1.ShouldNotBeNull();

        var path2 = sut.FindPath(start, target, MovementType.Walk, 10, 2, null, mode);
        path2.ShouldNotBeNull();

        path2.ShouldNotBeSameAs(path1);
    }

    [Fact]
    public void FindPath_TallUnitThroughBridgeHex_PathUsesBridgeSurface()
    {
        var sut = new BattleMap(3, 1);
        var hex1 = new Hex(new HexCoordinates(1, 1));
        hex1.AddTerrain(new ClearTerrain());
        sut.AddHex(hex1);
        var hex2 = new Hex(new HexCoordinates(2, 1));
        hex2.AddTerrain(new BridgeTerrain(1, 0));
        sut.AddHex(hex2);
        var hex3 = new Hex(new HexCoordinates(3, 1));
        hex3.AddTerrain(new ClearTerrain());
        sut.AddHex(hex3);

        var start = new HexPosition(new HexCoordinates(1, 1), HexDirection.BottomRight);
        var target = new HexPosition(new HexCoordinates(3, 1), HexDirection.BottomRight);

        var path = sut.FindPath(start, target, MovementType.Walk, 10, unitHeight: 2);

        path.ShouldNotBeNull();
        var bridgeSegment = path.Segments.FirstOrDefault(s => s.To.Coordinates == new HexCoordinates(2, 1));
        bridgeSegment.ShouldNotBeNull();
        bridgeSegment.To.Surface.ShouldBe(HexSurface.Bridge);
    }

    [Fact]
    public void FindPath_ShortUnitUnderBridge_PathUsesGroundSurface()
    {
        var sut = new BattleMap(3, 1);
        var hex1 = new Hex(new HexCoordinates(1, 1));
        hex1.AddTerrain(new ClearTerrain());
        sut.AddHex(hex1);
        var hex2 = new Hex(new HexCoordinates(2, 1));
        hex2.AddTerrain(new BridgeTerrain(2, 0));
        sut.AddHex(hex2);
        var hex3 = new Hex(new HexCoordinates(3, 1));
        hex3.AddTerrain(new ClearTerrain());
        sut.AddHex(hex3);

        var start = new HexPosition(new HexCoordinates(1, 1), HexDirection.BottomRight);
        var target = new HexPosition(new HexCoordinates(3, 1), HexDirection.BottomRight);

        var path = sut.FindPath(start, target, MovementType.Walk, 10, unitHeight: 1);

        path.ShouldNotBeNull();
        var bridgeSegment = path.Segments.FirstOrDefault(s => s.To.Coordinates == new HexCoordinates(2, 1));
        bridgeSegment.ShouldNotBeNull();
        bridgeSegment.To.Surface.ShouldBe(HexSurface.Ground);
    }

    [Fact]
    public void FindPath_TargetOnBridgeSurface_PathEndsOnBridge()
    {
        var sut = new BattleMap(2, 1);
        var hex1 = new Hex(new HexCoordinates(1, 1));
        hex1.AddTerrain(new RoadTerrain());
        sut.AddHex(hex1);
        var hex2 = new Hex(new HexCoordinates(2, 1));
        hex2.AddTerrain(new BridgeTerrain(1, 0));
        sut.AddHex(hex2);

        var start = new HexPosition(new HexCoordinates(1, 1), HexDirection.BottomRight);
        var target = new HexPosition(new HexCoordinates(2, 1), HexDirection.BottomRight, HexSurface.Bridge);

        var path = sut.FindPath(start, target, MovementType.Walk, 10, unitHeight: 1);

        path.ShouldNotBeNull();
        path.Segments[^1].To.Surface.ShouldBe(HexSurface.Bridge);
    }

    [Fact]
    public void FindJumpPath_TargetHexHasBridge_LandsOnBridgeSurface()
    {
        var sut = new BattleMap(2, 1);
        var hex1 = new Hex(new HexCoordinates(1, 1));
        hex1.AddTerrain(new ClearTerrain());
        sut.AddHex(hex1);
        var hex2 = new Hex(new HexCoordinates(2, 1));
        hex2.AddTerrain(new BridgeTerrain(2, 0));
        sut.AddHex(hex2);

        var start = new HexPosition(new HexCoordinates(1, 1), HexDirection.BottomRight);
        var target = new HexPosition(new HexCoordinates(2, 1), HexDirection.BottomRight);

        var path = sut.FindPath(start, target, MovementType.Jump, 5, unitHeight: 2);

        path.ShouldNotBeNull();
        path.Segments[^1].To.Surface.ShouldBe(HexSurface.Bridge);
    }

    [Fact]
    public void FindPath_AlongBridge_NoElevationCost()
    {
        var sut = new BattleMap(3, 1);
        var hex1 = new Hex(new HexCoordinates(1, 1));
        hex1.AddTerrain(new BridgeTerrain(1, 0));
        sut.AddHex(hex1);
        var hex2 = new Hex(new HexCoordinates(2, 1));
        hex2.AddTerrain(new BridgeTerrain(1, 0));
        sut.AddHex(hex2);
        var hex3 = new Hex(new HexCoordinates(3, 1));
        hex3.AddTerrain(new BridgeTerrain(1, 0));
        sut.AddHex(hex3);

        var start = new HexPosition(new HexCoordinates(1, 1), HexDirection.BottomRight, HexSurface.Bridge);
        var target = new HexPosition(new HexCoordinates(3, 1), HexDirection.BottomRight, HexSurface.Bridge);

        var path = sut.FindPath(start, target, MovementType.Walk, 10, unitHeight: 2);

        path.ShouldNotBeNull();
        path.Segments.ShouldAllBe(s => s.ElevationChange == 0);
    }

    [Fact]
    public void GetReachableHexes_ClearToBridge_UnitFitsUnder_ReportsOnlyGroundSurface()
    {
        var sut = new BattleMap(2, 1);
        var hex1 = new Hex(new HexCoordinates(1, 1));
        hex1.AddTerrain(new ClearTerrain());
        sut.AddHex(hex1);
        var hex2 = new Hex(new HexCoordinates(2, 1));
        hex2.AddTerrain(new BridgeTerrain(2, 0));
        sut.AddHex(hex2);

        var start = new HexPosition(new HexCoordinates(1, 1), HexDirection.BottomRight);
        const int mpBudget = 4;

        var reachable = sut.GetReachableHexes(start, mpBudget, unitHeight: 1).ToList();

        // Unit fits under bridge (clearance 2, height 1) and source lacks road —
        // only Ground surface should be reported; Bridge is skipped
        reachable.ShouldContain(h => h.Coordinates == new HexCoordinates(2, 1) && h.Surface == HexSurface.Ground && h.Cost == 1,
            "Ground surface under bridge should be reachable at cost 1");
        reachable.ShouldNotContain(h => h.Coordinates == new HexCoordinates(2, 1) && h.Surface == HexSurface.Bridge,
            "Bridge surface should be skipped when unit fits under and source hex has no road");
    }

    [Fact]
    public void GetReachableHexes_ClearToBridge_UnitDoesNotFit_ReportsOnlyBridgeSurface()
    {
        var sut = new BattleMap(2, 1);
        var hex1 = new Hex(new HexCoordinates(1, 1));
        hex1.AddTerrain(new ClearTerrain());
        sut.AddHex(hex1);
        var hex2 = new Hex(new HexCoordinates(2, 1));
        hex2.AddTerrain(new BridgeTerrain(1, 0));
        sut.AddHex(hex2);

        var start = new HexPosition(new HexCoordinates(1, 1), HexDirection.BottomRight);
        const int mpBudget = 4;

        var reachable = sut.GetReachableHexes(start, mpBudget, unitHeight: 2).ToList();

        // Unit does NOT fit under bridge (clearance 1, height 2) — Ground is blocked by
        // the clearance check, and Bridge remains available as a climb surface
        reachable.ShouldNotContain(h => h.Coordinates == new HexCoordinates(2, 1) && h.Surface == HexSurface.Ground,
            "Ground surface under bridge should be blocked when unit does not fit under");
        reachable.ShouldContain(h => h.Coordinates == new HexCoordinates(2, 1) && h.Surface == HexSurface.Bridge,
            "Bridge surface should be reachable when unit must climb because it does not fit under");
    }

    [Fact]
    public void GetReachableHexes_RoadToBridge_UnitFitsUnder_ReportsBothSurfaces()
    {
        var sut = new BattleMap(2, 1);
        var hex1 = new Hex(new HexCoordinates(1, 1));
        hex1.AddTerrain(new RoadTerrain());
        sut.AddHex(hex1);
        var hex2 = new Hex(new HexCoordinates(2, 1));
        hex2.AddTerrain(new BridgeTerrain(2, 0));
        sut.AddHex(hex2);

        var start = new HexPosition(new HexCoordinates(1, 1), HexDirection.BottomRight);
        const int mpBudget = 4;

        var reachable = sut.GetReachableHexes(start, mpBudget, unitHeight: 1).ToList();

        // Source hex has road so the bridge-skip rule does not apply —
        // both Ground and Bridge surfaces should be reachable
        reachable.ShouldContain(h => h.Coordinates == new HexCoordinates(2, 1) && h.Surface == HexSurface.Ground && h.Cost == 1,
            "Ground surface under bridge should be reachable at cost 1");
        reachable.ShouldContain(h => h.Coordinates == new HexCoordinates(2, 1) && h.Surface == HexSurface.Bridge,
            "Bridge surface should remain reachable when source hex has a road");
    }

    [Fact]
    public void FindPath_ShortestMode_CachedPathExceedsBudget_ReturnsNull()
    {
        var sut = BattleMapFactory.GenerateMap(3, 3, new SingleTerrainGenerator(3, 3, new ClearTerrain()));
        var start = new HexPosition(new HexCoordinates(1, 1), HexDirection.Top);
        var target = new HexPosition(new HexCoordinates(3, 3), HexDirection.Bottom);

        var initialPath = sut.FindPath(start, target, MovementType.Walk, 20, 1);
        initialPath.ShouldNotBeNull();

        var path = sut.FindPath(start, target, MovementType.Walk, 1, 1);

        path.ShouldBeNull();
    }

    [Fact]
    public void FindPath_LongestMode_CachedPathExceedsBudget_SearchesAgain()
    {
        var sut = BattleMapFactory.GenerateMap(5, 5, new SingleTerrainGenerator(5, 5, new ClearTerrain()));
        var start = new HexPosition(new HexCoordinates(1, 1), HexDirection.Top);
        var target = new HexPosition(new HexCoordinates(3, 3), HexDirection.Bottom);
        const int tightBudget = 10;

        // Cache a long path using the full budget
        var initialPath = sut.FindPath(start, target, MovementType.Walk, 20, 1, null, PathFindingMode.Longest);
        initialPath.ShouldNotBeNull();
        // Confirm the cached long path exceeds the tight budget, which is required to trigger re-search
        initialPath.TotalCost.ShouldBeGreaterThan(tightBudget);

        // When the cached path exceeds budget in Longest mode, the algorithm re-searches
        // (unlike Shortest mode which returns null without re-searching)
        var path = sut.FindPath(start, target, MovementType.Walk, tightBudget, 1, null, PathFindingMode.Longest);

        path.ShouldNotBeNull(); // Re-search found a valid path within the tight budget
        path.TotalCost.ShouldBeLessThanOrEqualTo(tightBudget);
        path.HexesTraveled.ShouldBeLessThan(initialPath.HexesTraveled); // Re-searched path is shorter than the cached long path
    }

    [Fact]
    public void FindPath_ShortestMode_VisitedPruning_SkipsMoreExpensiveConvergentPaths()
    {
        // Build a map with two routes converging at (2,2):
        // Route A (cheap):     (1,1) → (2,1)[Clear]      → (2,2): 2 turns + 1 MP + 1 turn + 1 MP = 5 MP
        // Route B (expensive): (1,1) → (1,2)[HeavyWoods] → (2,2): 3 turns + 3 MP + 1 turn + 1 MP + 1 turn = 9 MP.
        // Visited pruning must discard Route B once (2,2) is already reached cheaper via Route A
        var sut = new BattleMap(2, 2);
        var hex11 = new Hex(new HexCoordinates(1, 1));
        hex11.AddTerrain(new ClearTerrain());
        sut.AddHex(hex11);
        var hex21 = new Hex(new HexCoordinates(2, 1));
        hex21.AddTerrain(new ClearTerrain());
        sut.AddHex(hex21);
        var hex12 = new Hex(new HexCoordinates(1, 2));
        hex12.AddTerrain(new HeavyWoodsTerrain());
        sut.AddHex(hex12);
        var hex22 = new Hex(new HexCoordinates(2, 2));
        hex22.AddTerrain(new ClearTerrain());
        sut.AddHex(hex22);

        var start = new HexPosition(new HexCoordinates(1, 1), HexDirection.Top);
        var target = new HexPosition(new HexCoordinates(2, 2), HexDirection.Bottom);

        var path = sut.FindPath(start, target, MovementType.Walk, 20, 1);

        path.ShouldNotBeNull();
        path.TotalCost.ShouldBe(5); // Optimal cost via cheap route; expensive convergent route was pruned
    }

    [Fact]
    public void FindPath_LongestMode_LoopPath_PrefersMoreDistinctHexes()
    {
        // Arrange: 2×2 clear map. Two routes from (1,1) to (2,2):
        // Direct: (1,1) → (2,1) → (2,2)          — HexesTraveled=2, ~5 MP
        // Loop:   (1,1) → (2,1) → (1,2) → (2,2)  — HexesTraveled=3, ~10 MP
        // Longest mode must prefer the loop (more distinct hexes) within the 12 MP budget.
        // The pruning condition (cost<=c AND hexes>=h) must NOT discard the loop path when
        // it arrives at an intermediate hex with more distinct hexes than the direct route did.
        var sut = BattleMapFactory.GenerateMap(2, 2, new SingleTerrainGenerator(2, 2, new ClearTerrain()));
        var start = new HexPosition(new HexCoordinates(1, 1), HexDirection.Top);
        var target = new HexPosition(new HexCoordinates(2, 2), HexDirection.Bottom);

        var path = sut.FindPath(start, target, MovementType.Walk, 12, 1, null, PathFindingMode.Longest);

        path.ShouldNotBeNull();
        path.TotalCost.ShouldBeLessThanOrEqualTo(12);
        path.HexesTraveled.ShouldBe(3); // Loop chosen over the direct 2-hex route
    }

    // ── GetAffectedCoordinates ───────────────────────────────────────────────

    [Fact]
    public void GetAffectedCoordinates_IncludesChangedHex()
    {
        var sut = new BattleMap(3, 3);
        var coord = new HexCoordinates(2, 2);
        sut.AddHex(new Hex(coord));

        var result = sut.GetAffectedCoordinates(coord).ToList();

        result.ShouldContain(coord);
    }

    [Fact]
    public void GetAffectedCoordinates_ExcludesChangedHexWhenOffMap()
    {
        var sut = new BattleMap(1, 1);
        var offMap = new HexCoordinates(5, 5);

        var result = sut.GetAffectedCoordinates(offMap).ToList();

        result.ShouldNotContain(offMap);
    }

    [Fact]
    public void GetAffectedCoordinates_IncludesOnMapNeighbors()
    {
        var sut = new BattleMap(3, 3);
        var coord = new HexCoordinates(1, 1);
        sut.AddHex(new Hex(coord));
        var neighbor = coord.GetNeighbour(HexDirection.TopRight);
        if (sut.IsOnMap(neighbor))
            sut.AddHex(new Hex(neighbor));

        var result = sut.GetAffectedCoordinates(coord).ToList();

        // At minimum the changed coord itself must be present
        result.ShouldContain(coord);
        // Every returned coordinate must be on the map
        foreach (var c in result)
            sut.IsOnMap(c).ShouldBeTrue();
    }

    [Fact]
    public void GetAffectedCoordinates_ExcludesOffMapNeighbors()
    {
        // A 1×1 map — all neighbors of (1,1) are off the map
        var sut = new BattleMap(1, 1);
        var coord = new HexCoordinates(1, 1);
        sut.AddHex(new Hex(coord));

        var result = sut.GetAffectedCoordinates(coord).ToList();

        result.ShouldBe([coord]);
    }

    private static BattleMap CreateFlatMap(int width, int height, Func<int, int, int> levelFor)
    {
        var map = new BattleMap(width, height);
        for (var q = 1; q <= width; q++)
        {
            for (var r = 1; r <= height; r++)
            {
                var hex = new Hex(new HexCoordinates(q, r), levelFor(q, r));
                hex.AddTerrain(new ClearTerrain());
                map.AddHex(hex);
            }
        }

        return map;
    }
}
