using Sanet.MakaMek.Map.Data;
using Sanet.MakaMek.Map.Models;

namespace Sanet.MakaMek.Map.Pathfinding;

/// <summary>
/// Computes every hex a unit can reach within a movement budget, for both walking and jumping
/// movement. Both traversals run through the shared <see cref="HexBreadthFirstSearch"/>; only the
/// successor and legality rules differ.
/// </summary>
public class HexReachabilityCalculator(IHexGrid grid, IHexMovementRules movementRules, IHexJumpRules jumpRules)
{
    private static readonly IReadOnlySet<HexCoordinates> NoProhibitedHexes = new HashSet<HexCoordinates>();

    /// <summary>
    /// Gets all reachable landing states with the given walking movement points, considering facing.
    /// The result is a materialized snapshot. The start hex is included at cost 0 on the start
    /// position's surface. Every other coordinate reports each independently reachable surface
    /// (e.g., both Ground and Bridge on a bridge hex) at its minimum cost. A non-positive budget or
    /// an off-map start returns an empty list.
    /// </summary>
    public virtual IReadOnlyList<HexReachabilityData> GetReachable(
        HexPosition start,
        int maxMovementPoints,
        int unitHeight,
        IReadOnlySet<HexCoordinates>? prohibitedHexes,
        int? maxLevelChange)
    {
        if (grid.GetHex(start.Coordinates) == null || maxMovementPoints <= 0)
            return [];

        var blocked = prohibitedHexes ?? NoProhibitedHexes;

        var costs = HexBreadthFirstSearch.Run(
            start,
            (current, currentCost) => ExpandWalk(current, currentCost, maxMovementPoints, unitHeight, blocked, maxLevelChange));

        var bestCosts = SummariseByHexAndSurface(costs);

        return bestCosts
            .Select(entry => new HexReachabilityData(entry.Key.Coordinates, entry.Key.Surface, entry.Value))
            .ToList();
    }

    /// <summary>
    /// Gets all reachable landing states with jumping movement, where each crossed hex costs 1 MP
    /// regardless of terrain or facing direction. The result is a materialized snapshot. The start
    /// hex is included at cost 0 on the supplied start surface; every other reachable coordinate is
    /// reported on the hex's highest surface because a jump ignores surface transitions. A
    /// non-positive budget or an off-map start returns an empty list.
    /// </summary>
    public virtual IReadOnlyList<HexReachabilityData> GetJumpReachable(
        HexCoordinates start,
        int movementPoints,
        IReadOnlySet<HexCoordinates>? prohibitedHexes,
        HexSurface startSurface)
    {
        var startHex = grid.GetHex(start);
        if (startHex == null || movementPoints <= 0)
            return [];

        var blocked = prohibitedHexes ?? NoProhibitedHexes;
        var ceiling = jumpRules.GetCeiling(startHex, startSurface, movementPoints);

        // A destination is reachable when a legal path of geometric length exists. Prohibited
        // hexes only block destinations: a jump passes over them.
        var distances = HexBreadthFirstSearch.Run(
            start,
            (current, currentDistance) => ExpandJump(current, currentDistance, movementPoints, ceiling));

        return
        [
            new HexReachabilityData(start, startSurface, 0),
            .. distances
                .Where(pair => pair.Key != start
                               && !blocked.Contains(pair.Key)
                               && pair.Value == start.DistanceTo(pair.Key))
                .Select(pair => new HexReachabilityData(
                    pair.Key,
                    grid.GetHex(pair.Key)!.GetHighestSurface(),
                    pair.Value))
        ];
    }

    /// <summary>
    /// Successors of a walking position: every surface of every adjacent hex the movement rules
    /// allow, priced with the entry cost, the turning cost and the elevation cost.
    /// </summary>
    private IEnumerable<(HexPosition Node, int Cost)> ExpandWalk(
        HexPosition current,
        int currentCost,
        int maxMovementPoints,
        int unitHeight,
        IReadOnlySet<HexCoordinates> prohibitedHexes,
        int? maxLevelChange)
    {
        foreach (var step in current.ExpandTraversals(
                     grid,
                     movementRules,
                     prohibitedHexes,
                     unitHeight,
                     maxLevelChange,
                     currentCost,
                     maxMovementPoints))
        {
            yield return (
                new HexPosition(step.ToHex.Coordinates, step.RequiredFacing, step.Transition.Surface),
                step.TotalCost);
        }
    }

    /// <summary>
    /// Successors of a jumping position: each adjacent hex on the map whose reference level clears
    /// the jump ceiling, at a flat cost of one movement point.
    /// </summary>
    private IEnumerable<(HexCoordinates Node, int Cost)> ExpandJump(
        HexCoordinates current,
        int currentDistance,
        int movementPoints,
        int ceiling)
    {
        if (currentDistance >= movementPoints) yield break;

        foreach (var neighbor in current.GetAllNeighbours())
        {
            if (!grid.IsOnMap(neighbor)) continue;

            var neighborHex = grid.GetHex(neighbor);
            if (neighborHex == null || !jumpRules.CanCross(neighborHex, ceiling)) continue;

            yield return (neighbor, currentDistance + 1);
        }
    }

    /// <summary>
    /// Collapses the per-position costs into the cheapest cost per hex and surface, in the order the
    /// positions were first visited.
    /// </summary>
    private static Dictionary<(HexCoordinates Coordinates, HexSurface Surface), int> SummariseByHexAndSurface(
        Dictionary<HexPosition, int> costs)
    {
        var bestCosts = new Dictionary<(HexCoordinates, HexSurface), int>();
        foreach (var (position, cost) in costs)
        {
            var key = (position.Coordinates, position.Surface);
            if (!bestCosts.TryGetValue(key, out var bestCost) || cost < bestCost)
            {
                bestCosts[key] = cost;
            }
        }

        return bestCosts;
    }
}
