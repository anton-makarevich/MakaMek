using Sanet.MakaMek.Map.Factories;
using Sanet.MakaMek.Map.Models;
using Sanet.MakaMek.Map.Pathfinding;
using Sanet.MakaMek.Map.Tests.Pathfinding;
using Shouldly;

namespace Sanet.MakaMek.Map.Tests.Factories;

public class BattleMapCollaboratorFactoriesTests
{
    [Fact]
    public void DefaultFactories_CreateFreshCollaboratorsPerCall()
    {
        // Arrange
        var sut = new BattleMapCollaboratorFactories();
        var grid = TraversalTestMap.BuildClearGrid(2, 2);
        var movementRules = new HexMovementRules();
        var jumpRules = new HexJumpRules();

        // Act & Assert
        sut.CreateMovementPathCache().ShouldNotBeSameAs(sut.CreateMovementPathCache());
        sut.CreateLineOfSightCache().ShouldNotBeSameAs(sut.CreateLineOfSightCache());
        sut.CreatePathfinder(grid, movementRules).ShouldNotBeSameAs(sut.CreatePathfinder(grid, movementRules));
        sut.CreateJumpPathfinder(grid, jumpRules).ShouldNotBeSameAs(sut.CreateJumpPathfinder(grid, jumpRules));
        sut.CreateReachability(grid, movementRules, jumpRules)
            .ShouldNotBeSameAs(sut.CreateReachability(grid, movementRules, jumpRules));
        sut.CreateLineOfSight(grid, new LineOfSightCache())
            .ShouldNotBeSameAs(sut.CreateLineOfSight(grid, new LineOfSightCache()));
    }

    [Fact]
    public void CustomFactories_ReplaceEveryDefaultCreationSeam()
    {
        // Arrange
        var grid = TraversalTestMap.BuildClearGrid(2, 2);
        var movementRules = new HexMovementRules();
        var jumpRules = new HexJumpRules();
        var calls = 0;

        var sut = new BattleMapCollaboratorFactories
        {
            CreateMovementPathCache = () => { calls++; return new MovementPathCache(); },
            CreateLineOfSightCache = () => { calls++; return new LineOfSightCache(); },
            CreatePathfinder = (g, r) => { calls++; return new HexPathfinder(g, r); },
            CreateJumpPathfinder = (g, r) => { calls++; return new JumpPathfinder(g, r); },
            CreateReachability = (g, mr, jr) => { calls++; return new HexReachabilityCalculator(g, mr, jr); },
            CreateLineOfSight = (g, c) => { calls++; return new LineOfSightCalculator(g, c); }
        };

        // Act
        var cache = sut.CreateMovementPathCache();
        var losCache = sut.CreateLineOfSightCache();
        var pathfinder = sut.CreatePathfinder(grid, movementRules);
        var jumpPathfinder = sut.CreateJumpPathfinder(grid, jumpRules);
        var reachability = sut.CreateReachability(grid, movementRules, jumpRules);
        var losCalculator = sut.CreateLineOfSight(grid, losCache);

        // Assert
        calls.ShouldBe(6);
        cache.ShouldBeOfType<MovementPathCache>();
        losCache.ShouldBeOfType<LineOfSightCache>();
        pathfinder.ShouldBeOfType<HexPathfinder>();
        jumpPathfinder.ShouldBeOfType<JumpPathfinder>();
        reachability.ShouldBeOfType<HexReachabilityCalculator>();
        losCalculator.ShouldBeOfType<LineOfSightCalculator>();
    }
}
