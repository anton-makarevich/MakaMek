using Sanet.MakaMek.Map.Models;
using Sanet.MakaMek.Map.Pathfinding;

namespace Sanet.MakaMek.Map.Factories;

/// <summary>
/// Per-map collaborator factories assembled by <see cref="BattleMapFactory"/>. Each delegate runs
/// for every created map so caches, pathfinders, reachability and line-of-sight calculators keep
/// per-map lifetimes. Composition roots can supply alternative implementations by replacing these delegates.
/// </summary>
public sealed class BattleMapCollaboratorFactories
{
    public Func<MovementPathCache> CreateMovementPathCache { get; init; } =
        static () => new MovementPathCache();

    public Func<LineOfSightCache> CreateLineOfSightCache { get; init; } =
        static () => new LineOfSightCache();

    public Func<IHexGrid, IHexMovementRules, HexPathfinder> CreatePathfinder { get; init; } =
        static (grid, movementRules) => new HexPathfinder(grid, movementRules);

    public Func<IHexGrid, IHexJumpRules, JumpPathfinder> CreateJumpPathfinder { get; init; } =
        static (grid, jumpRules) => new JumpPathfinder(grid, jumpRules);

    public Func<IHexGrid, IHexMovementRules, IHexJumpRules, HexReachabilityCalculator> CreateReachability { get; init; } =
        static (grid, movementRules, jumpRules) => new HexReachabilityCalculator(grid, movementRules, jumpRules);

    public Func<IHexGrid, LineOfSightCache, LineOfSightCalculator> CreateLineOfSight { get; init; } =
        static (grid, cache) => new LineOfSightCalculator(grid, cache);
}
