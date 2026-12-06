using Sanet.MakaMek.Core.Models.Game;
using Sanet.MakaMek.Core.Models.Map;
using Sanet.MakaMek.Core.Models.Units;
using Sanet.MakaMek.Core.Models.Units.Mechs;
using Sanet.MakaMek.Map.Models;
using Sanet.MakaMek.Map.Models.MovementCosts;

namespace Sanet.MakaMek.Presentation.UiStates;

/// <summary>
/// Movement geometry for <see cref="MovementState"/>: remaining movement points, reachability and the
/// facing-keyed paths into a target hex. It never mutates the state or the view model; the state
/// stores what these methods return.
/// </summary>
public static class MovementPathfinder
{
    /// <summary>
    /// Movement points left after the already-built part of the path, or 0 when there is no path.
    /// </summary>
    public static int RemainingMovementPoints(IUnit? unit, MovementPath? path) =>
        unit is null || path is null
            ? 0
            : Math.Max(0, unit.GetMovementPoints(path.MovementType) - path.TotalCost);

    public static ReachableMovement ReachableFrom(IUnit unit, MovementPath path, IBattleMap map, MovementBoard board)
    {
        var movementType = path.MovementType;
        var remaining = RemainingMovementPoints(unit, path);
        var area = map.GetReachableHexesForPosition(
            path.Destination,
            remaining,
            unit.CanMoveBackward(movementType),
            movementType,
            board.ProhibitedHexes,
            board.FriendlyUnitHexes,
            unit.Height,
            unit.MaxLevelChangeForward,
            unit.MaxLevelChangeBackward);
        return new ReachableMovement(remaining, area);
    }

    public static Dictionary<HexDirection, MovementPath> PathsToHex(
        IClientGame game,
        IUnit unit,
        MovementPath path,
        ReachableArea area,
        int movementPoints,
        MovementBoard board,
        HexCoordinates targetHex,
        HexSurface? targetSurface)
    {
        if (game.BattleMap is not { } map) return [];

        return map.GetPathsToHexWithAllFacings(
            path.Destination,
            targetHex,
            path.MovementType,
            movementPoints,
            area,
            unit.Height,
            unit.MaxLevelChangeForward,
            unit.MaxLevelChangeBackward,
            board.ProhibitedHexes,
            targetSurface: targetSurface,
            approachWaypointOffset: game.RulesProvider.GetDfaAirborneBaseOffset());
    }

    /// <summary>
    /// Faces a prone mech can rotate to for the given number of steps, each with its rotation cost.
    /// </summary>
    public static Dictionary<HexDirection, MovementPath> ProneRotationPaths(Mech mech, int maxRotateSteps)
    {
        var paths = new Dictionary<HexDirection, MovementPath>();
        if (mech.Position is not { } position || mech.Facing is not { } currentFacing) return paths;

        for (var steps = 1; steps <= maxRotateSteps; steps++)
        {
            Add(mech, position, currentFacing.Rotate(steps), steps);

            if (steps == 3) break; // The opposite direction is already reached at 3 steps

            Add(mech, position, currentFacing.Rotate(-steps), steps);
        }

        return paths;

        void Add(Mech proneMech, HexPosition start, HexDirection direction, int cost)
        {
            paths[direction] = new MovementPath([
                new PathSegment(
                    start,
                    start with { Facing = direction },
                    [
                        new RotationMovementCost
                        {
                            FromFacing = start.Facing,
                            ToFacing = direction,
                            Value = cost
                        }
                    ])
            ], MovementType.Walk);
        }
    }
}

/// <summary>
/// Remaining movement points and the area they cover, computed together because reachability is a
/// function of the live movement points.
/// </summary>
public readonly record struct ReachableMovement(int RemainingMovementPoints, ReachableArea Area);
