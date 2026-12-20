using Sanet.MakaMek.Map.Data;

namespace Sanet.MakaMek.Map.Models;

public interface IBattleMap
{
    int Width { get; }
    int Height { get; }
    string Biome { get; }

    /// <summary>
    /// Adds a hex to the map. Throws HexOutsideOfMapBoundariesException if hex coordinates are outside map boundaries
    /// </summary>
    void AddHex(Hex hex);

    Hex? GetHex(HexCoordinates coordinates);

    /// <summary>
    /// Finds a path between two positions, considering facing direction and movement costs
    /// </summary>
    /// <param name="approachWaypointOffset">
    /// Extra levels added to a jump path's approach waypoint above the reference level of the
    /// higher of the approach and destination hexes. The rules layer supplies this value; the map
    /// itself does not know what a Death From Above is. Ignored for non-jump movement.
    /// </param>
    MovementPath? FindPath(HexPosition start,
        HexPosition target,
        MovementType movementType,
        int maxMovementPoints,
        int unitHeight,
        IReadOnlySet<HexCoordinates>? prohibitedHexes = null,
        PathFindingMode pathFindingMode = PathFindingMode.Shortest,
        int? maxLevelChange = null,
        int approachWaypointOffset = 0);

    /// <summary>
    /// Gets all reachable landing states with the given movement points, considering facing.
    /// The result is a materialized snapshot. A positive budget on an existing start hex includes
    /// the start hex at cost 0 on its current surface; every other coordinate reports each
    /// independently reachable surface at its minimum cost. Non-positive budgets and off-map starts
    /// return empty.
    /// </summary>
    IReadOnlyList<HexReachabilityData> GetReachableHexes(
        HexPosition start,
        int maxMovementPoints,
        int unitHeight,
        IReadOnlySet<HexCoordinates>? prohibitedHexes = null,
        int? maxLevelChange = null);

    /// <summary>
    /// Gets all reachable landing states with jumping movement, where each crossed hex costs 1 MP
    /// regardless of terrain or facing direction. The result is a materialized snapshot. A positive
    /// budget on an existing start hex includes the start hex at cost 0 on
    /// <paramref name="startSurface"/>; every other reachable coordinate is reported on the hex's
    /// highest surface because jumping ignores surface transitions. Prohibited hexes block
    /// destinations only. The start surface determines the jump start level (bridge deck or water
    /// bottom) used by the jump-height ceiling. Non-positive budgets and off-map starts return empty.
    /// </summary>
    IReadOnlyList<HexReachabilityData> GetJumpReachableHexes(
        HexCoordinates start,
        int movementPoints,
        IReadOnlySet<HexCoordinates>? prohibitedHexes = null,
        HexSurface startSurface = HexSurface.Ground);

    /// <summary>
    /// Calculates the line of sight between two positions, taking each position's surface and
    /// airborne level directly from the <see cref="HexPosition"/>. A non-null airborne level is an
    /// absolute base (a pending DFA attacker's approach position); the endpoint is then never
    /// treated as submerged and its LOS level is the airborne base plus the supplied height.
    /// </summary>
    /// <param name="from">Source position, including its surface and airborne level.</param>
    /// <param name="to">Target position, including its surface and airborne level.</param>
    /// <param name="attackHeight">Height of the attacking weapon in levels (added to the base level).</param>
    /// <param name="targetHeight">Height of the target unit in levels (added to the base level).</param>
    LineOfSightResult GetLineOfSight(HexPosition from, HexPosition to, int attackHeight, int targetHeight = 0);

    /// <summary>
    /// Calculates the line of sight between two hexes and returns a result with full context.
    /// </summary>
    /// <param name="from">Source hex coordinates</param>
    /// <param name="to">Target hex coordinates</param>
    /// <param name="attackHeight">Height of the attacking weapon in levels (added to hex level).</param>
    /// <param name="targetHeight">Height of the target unit in levels (added to hex level). Defaults to 0 for no target.</param>
    /// <param name="fromSurface">Surface of the attacker endpoint. Defaults to <see cref="HexSurface.Ground"/>,
    /// matching the <see cref="HexPosition"/> overload; pass null to optimistically infer Bridge if a
    /// bridge is present (empty-hex queries).</param>
    /// <param name="toSurface">Surface of the target endpoint. Defaults to <see cref="HexSurface.Ground"/>,
    /// matching the <see cref="HexPosition"/> overload; pass null to optimistically infer Bridge if a
    /// bridge is present (empty-hex queries).</param>
    /// <param name="fromBaseLevel">Absolute base level of the attacker when it is airborne. When supplied,
    /// the LOS level is this base plus <paramref name="attackHeight"/> and the endpoint is never submerged.</param>
    /// <param name="toBaseLevel">Absolute base level of the target when it is airborne. When supplied,
    /// the LOS level is this base plus <paramref name="targetHeight"/> and the endpoint is never submerged.</param>
    /// <param name="isHeightlessQuery">True for an empty-hex query whose target has no unit height;
    /// the calculator then uses only the interpolated LOS line. Defaults to false, matching the
    /// <see cref="HexPosition"/> overload and calculator; empty-hex callers pass true.</param>
    /// <returns>
    /// A <see cref="LineOfSightResult"/> whose <see cref="LineOfSightResult.HasLineOfSight"/> property
    /// indicates whether LOS exists, with additional details about the blocking hex and reason.
    /// </returns>
    LineOfSightResult GetLineOfSight(HexCoordinates from, HexCoordinates to, int attackHeight, int targetHeight = 0, HexSurface? fromSurface = HexSurface.Ground, HexSurface? toSurface = HexSurface.Ground, int? fromBaseLevel = null, int? toBaseLevel = null, bool isHeightlessQuery = false);

    IEnumerable<Hex> GetHexes();

    /// <summary>
    /// Converts the battle map to a data object including biome and hex data
    /// </summary>
    /// <returns>BattleMapData object representing the map</returns>
    BattleMapData ToData();

    /// <summary>
    /// Clears the movement path cache.
    /// </summary>
    void ClearMovementCache();

    /// <summary>
    /// Clears the line of sight cache.
    /// </summary>
    void ClearLosCache();

    bool IsOnMap(HexCoordinates coordinates);

    /// <summary>
    /// Gets the edge information for all 6 edges of a hex
    /// </summary>
    /// <param name="coordinates">The coordinates of the hex</param>
    /// <returns>A list of HexEdge objects for all 6 directions. Returns empty list if hex doesn't exist.</returns>
    IReadOnlyList<HexEdge> GetHexEdges(HexCoordinates coordinates);

    /// <summary>
    /// Returns the hex at <paramref name="changedCoord"/> and all of its neighbors that are on the map.
    /// </summary>
    IEnumerable<HexCoordinates> GetAffectedCoordinates(HexCoordinates changedCoord);
}