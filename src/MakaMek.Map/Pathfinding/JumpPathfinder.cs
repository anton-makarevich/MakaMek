using Sanet.MakaMek.Map.Models;
using Sanet.MakaMek.Map.Models.MovementCosts;

namespace Sanet.MakaMek.Map.Pathfinding;

/// <summary>
/// Jump-path search over the hex graph. Each crossed hex costs one movement point and must clear
/// the jump ceiling supplied by the injected <see cref="IHexJumpRules"/>; the search picks the
/// first legal shortest route deterministically and builds its single vertical profile.
/// </summary>
public class JumpPathfinder(IHexGrid grid, IHexJumpRules jumpRules)
{
    public virtual MovementPath? Find(
        HexPosition from,
        HexPosition target,
        int movementPoints,
        int approachWaypointOffset,
        MovementPathCache cache)
    {
        if (!grid.IsOnMap(from.Coordinates) || !grid.IsOnMap(target.Coordinates))
            return null;

        var cachedPath = cache.GetPath(
            from,
            target,
            true,
            unitHeight: 0,
            jumpMovementPoints: movementPoints,
            approachWaypointOffset: approachWaypointOffset,
            maxMovementPoints: movementPoints);
        if (cachedPath != null)
            return cachedPath;

        var startHex = grid.GetHex(from.Coordinates);
        var targetHex = grid.GetHex(target.Coordinates);
        if (startHex == null || targetHex == null)
            return null;

        var distance = from.Coordinates.DistanceTo(target.Coordinates);
        if (distance > movementPoints)
            return null;

        if (from.Coordinates == target.Coordinates)
        {
            var sameHexPath = new MovementPath(
                [new PathSegment(from, target, [], ElevationChange: 0)],
                MovementType.Jump);
            cache.Add(sameHexPath, 0, movementPoints,
                jumpMovementPoints: movementPoints,
                keyStart: from, keyDestination: target,
                approachWaypointOffset: approachWaypointOffset);
            return sameHexPath;
        }

        var startLevel = jumpRules.GetStartLevel(startHex, from.Surface);
        var ceiling = jumpRules.GetCeiling(startHex, from.Surface, movementPoints);
        var route = FindFirstLegalRoute(from.Coordinates, target.Coordinates, distance, ceiling);
        if (route == null)
            return null;

        var levels = BuildLevels(route, startLevel, ceiling, approachWaypointOffset);
        var result = BuildPath(from, target, route, levels);
        cache.Add(result, 0, movementPoints,
            jumpMovementPoints: movementPoints,
            keyStart: from, keyDestination: target,
            approachWaypointOffset: approachWaypointOffset);
        return result;
    }

    /// <summary>
    /// Returns the first shortest route from <paramref name="start"/> to <paramref name="target"/>
    /// whose crossed hexes all clear the jump ceiling, or <c>null</c> when no such route exists.
    /// </summary>
    private List<HexCoordinates>? FindFirstLegalRoute(
        HexCoordinates start,
        HexCoordinates target,
        int distance,
        int ceiling)
    {
        var route = new List<HexCoordinates>(distance + 1) { start };
        return TryFind(start, distance) ? route : null;

        bool TryFind(HexCoordinates current, int remaining)
        {
            if (remaining == 0)
                return current == target;

            foreach (var neighbor in current.GetAllNeighbours())
            {
                // Stay on a shortest route: the remaining straight-line distance drops by one.
                if (neighbor.DistanceTo(target) != remaining - 1) continue;

                var neighborHex = grid.GetHex(neighbor);
                if (neighborHex == null || !jumpRules.CanCross(neighborHex, ceiling)) continue;

                route.Add(neighbor);
                if (TryFind(neighbor, remaining - 1))
                    return true;
                route.RemoveAt(route.Count - 1);
            }

            return false;
        }
    }

    /// <summary>
    /// Builds the single vertical profile for the route. Both endpoints are grounded (<c>null</c>);
    /// intermediate positions carry their airborne base level. The last translation's <c>From</c> is
    /// the approach position and is always a hard waypoint at <c>max(reference approach, reference
    /// destination)</c>, whether or not the jump is a DFA, so DFA LOS can read it directly. An
    /// adjacent jump has no intermediate position, so its start position carries that waypoint.
    /// </summary>
    private int?[] BuildLevels(List<HexCoordinates> route, int startLevel, int ceiling,
        int approachWaypointOffset)
    {
        var lastIndex = route.Count - 1;
        var levels = new int?[route.Count];

        var referenceLevels = new int[route.Count];
        for (var i = 0; i <= lastIndex; i++)
            referenceLevels[i] = jumpRules.GetReferenceLevel(grid.GetHex(route[i])!);

        var approachIndex = lastIndex - 1;

        // The stored waypoint is the airborne base the caller supplied for the approach position:
        // the higher of the approach and target reference levels plus the caller's rule offset.
        // It is also the start hex for an adjacent jump. LOS adds the unit height.
        var approachLevel = Math.Max(referenceLevels[approachIndex], referenceLevels[lastIndex])
                            + approachWaypointOffset;

        if (lastIndex == 1)
        {
            levels[0] = approachLevel;
            return levels;
        }

        for (var i = 1; i < approachIndex; i++)
        {
            var interpolated = startLevel
                               + CeilingDivide((approachLevel - startLevel) * i, approachIndex);
            levels[i] = Math.Clamp(interpolated, referenceLevels[i], ceiling);
        }

        levels[approachIndex] = approachLevel;
        return levels;
    }

    private static int CeilingDivide(int numerator, int denominator)
    {
        if (numerator >= 0)
            return (numerator + denominator - 1) / denominator;
        return -(-numerator / denominator);
    }

    private MovementPath BuildPath(
        HexPosition start,
        HexPosition target,
        List<HexCoordinates> route,
        int?[] levels)
    {
        var lastIndex = route.Count - 1;
        var startPosition = start with { AirborneLevel = levels[0] };
        var positions = new List<HexPosition>(route.Count) { startPosition };

        for (var i = 1; i <= lastIndex; i++)
        {
            var coordinates = route[i];
            var hex = grid.GetHex(coordinates)!;
            var facing = i == lastIndex
                ? target.Facing
                : route[i - 1].GetDirectionToNeighbour(coordinates);
            var surface = hex.GetBridgeHeight() != null ? HexSurface.Bridge : HexSurface.Ground;
            positions.Add(new HexPosition(coordinates, facing, surface, levels[i]));
        }

        var segments = new List<PathSegment>(lastIndex);
        for (var i = 0; i < lastIndex; i++)
        {
            var fromHex = grid.GetHex(route[i])!;
            var toHex = grid.GetHex(route[i + 1])!;
            segments.Add(new PathSegment(
                positions[i],
                positions[i + 1],
                [new JumpMovementCost { Value = 1 }],
                ElevationChange: toHex.GetGroundElevationChange(fromHex)));
        }

        return new MovementPath(segments, MovementType.Jump);
    }
}
