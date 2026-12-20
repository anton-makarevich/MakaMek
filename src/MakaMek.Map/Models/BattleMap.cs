using Sanet.MakaMek.Map.Data;
using Sanet.MakaMek.Map.Pathfinding;

namespace Sanet.MakaMek.Map.Models;

/// <summary>
/// Represents the game battle map, managing hexes and providing pathfinding capabilities.
/// The map itself is a thin hex store: pathfinding, reachability and line-of-sight work is
/// delegated to the dedicated collaborators in <see cref="Pathfinding"/>.
/// </summary>
public class BattleMap : IBattleMap
{
    private const string DefaultBiome = "makamek.biomes.grasslands";

    private readonly HexGrid _grid;
    private readonly LineOfSightCache _losCache;
    private readonly MovementPathCache _movementPathCache;
    private readonly HexTerrainChangeTracker _terrainChanges;
    private readonly HexPathfinder _pathfinder;
    private readonly JumpPathfinder _jumpPathfinder;
    private readonly HexReachabilityCalculator _reachability;
    private readonly LineOfSightCalculator _lineOfSight;

    /// <summary>
    /// Creates a battle map with the default map collaborators.
    /// </summary>
    public BattleMap(int width, int height, string biome = DefaultBiome)
    {
        _grid = new HexGrid(width, height, biome);
        _losCache = new LineOfSightCache();
        _movementPathCache = new MovementPathCache();
        _terrainChanges = new HexTerrainChangeTracker(_movementPathCache, _losCache);
        var movementRules = new HexMovementRules();
        var jumpRules = new HexJumpRules();
        _pathfinder = new HexPathfinder(_grid, movementRules);
        _jumpPathfinder = new JumpPathfinder(_grid, jumpRules);
        _reachability = new HexReachabilityCalculator(_grid, movementRules, jumpRules);
        _lineOfSight = new LineOfSightCalculator(_grid, _losCache);
    }

    public int Width => _grid.Width;

    public int Height => _grid.Height;

    public string Biome => _grid.Biome;

    /// <summary>
    /// Adds a hex to the map. Throws HexOutsideOfMapBoundariesException if hex coordinates are outside map boundaries.
    /// Stamps the map's biome onto the hex.
    /// </summary>
    public void AddHex(Hex hex)
    {
        _grid.AddHex(hex);
        _terrainChanges.Track(hex);
        ClearMovementCache();
        _losCache.Clear();
    }

    public Hex? GetHex(HexCoordinates coordinates)
    {
        return _grid.GetHex(coordinates);
    }

    /// <summary>
    /// Finds a path between two positions, considering facing direction and movement costs
    /// </summary>
    public MovementPath? FindPath(HexPosition start,
        HexPosition target,
        MovementType movementType,
        int maxMovementPoints,
        int unitHeight,
        IReadOnlySet<HexCoordinates>? prohibitedHexes = null,
        PathFindingMode pathFindingMode = PathFindingMode.Shortest,
        int? maxLevelChange = null,
        int approachWaypointOffset = 0)
    {
        if (movementType == MovementType.Jump)
        {
            return _jumpPathfinder.Find(
                start,
                target,
                maxMovementPoints,
                approachWaypointOffset,
                _movementPathCache);
        }

        var request = new PathRequest(
            pathFindingMode,
            start,
            target,
            movementType,
            maxMovementPoints,
            unitHeight,
            prohibitedHexes,
            maxLevelChange);

        return _pathfinder.Find(request, _movementPathCache);
    }

    /// <summary>
    /// Gets all reachable landing states with the given movement points, considering facing.
    /// The result is a materialized snapshot that includes the start hex at cost 0 on its current
    /// surface (when the start exists and the budget is positive) and every independently
    /// reachable surface of each other reachable coordinate.
    /// </summary>
    public IReadOnlyList<HexReachabilityData> GetReachableHexes(
        HexPosition start,
        int maxMovementPoints,
        int unitHeight,
        IReadOnlySet<HexCoordinates>? prohibitedHexes = null,
        int? maxLevelChange = null)
    {
        return _reachability.GetReachable(start, maxMovementPoints, unitHeight, prohibitedHexes, maxLevelChange);
    }

    /// <summary>
    /// Gets all reachable landing states with jumping movement, where each crossed hex costs 1 MP
    /// regardless of terrain or facing direction. The result is a materialized snapshot that
    /// includes the start hex at cost 0 on <paramref name="startSurface"/> (when the start exists
    /// and the budget is positive) and one entry per reachable destination on its highest surface.
    /// </summary>
    public IReadOnlyList<HexReachabilityData> GetJumpReachableHexes(
        HexCoordinates start,
        int movementPoints,
        IReadOnlySet<HexCoordinates>? prohibitedHexes = null,
        HexSurface startSurface = HexSurface.Ground)
    {
        return _reachability.GetJumpReachable(start, movementPoints, prohibitedHexes, startSurface);
    }

    /// <summary>
    /// Calculates the line of sight between two positions, taking each position's surface and
    /// airborne level directly from the <see cref="HexPosition"/>.
    /// </summary>
    public LineOfSightResult GetLineOfSight(HexPosition from, HexPosition to, int attackHeight, int targetHeight = 0)
        => GetLineOfSight(
            from.Coordinates,
            to.Coordinates,
            attackHeight,
            targetHeight,
            from.Surface,
            to.Surface,
            from.AirborneLevel,
            to.AirborneLevel,
            isHeightlessQuery: false);

    /// <summary>
    /// Calculates the line of sight between two hexes and returns a result with full context.
    /// </summary>
    /// <param name="from">Source hex coordinates</param>
    /// <param name="to">Target hex coordinates</param>
    /// <param name="attackHeight">Height of the attacking weapon in levels (added to hex level).</param>
    /// <param name="targetHeight">Height of the target unit in levels (added to hex level). Defaults to 0 for no target.</param>
    /// <param name="fromSurface">Surface of the attacker endpoint. Defaults to <see cref="HexSurface.Ground"/>,
    /// matching the <see cref="HexPosition"/> overload; pass null to optimistically infer Bridge when a
    /// bridge is present (empty-hex queries).</param>
    /// <param name="toSurface">Surface of the target endpoint. Defaults to <see cref="HexSurface.Ground"/>,
    /// matching the <see cref="HexPosition"/> overload; pass null to optimistically infer Bridge when a
    /// bridge is present (empty-hex queries).</param>
    /// <param name="fromBaseLevel">Absolute base level of the attacker when it is airborne (for example a
    /// pending DFA approach position). When supplied, it replaces the surface standing level and the
    /// endpoint is never treated as submerged.</param>
    /// <param name="toBaseLevel">Absolute base level of the target when it is airborne. When supplied,
    /// it replaces the surface standing level and the endpoint is never treated as submerged.</param>
    /// <param name="isHeightlessQuery">True for an empty-hex query whose target has no unit height;
    /// the calculator then uses only the interpolated LOS line. Defaults to false, matching the
    /// <see cref="HexPosition"/> overload and <see cref="Pathfinding.LineOfSightCalculator"/>; empty-hex
    /// callers pass true.</param>
    public LineOfSightResult GetLineOfSight(HexCoordinates from, HexCoordinates to, int attackHeight,
        int targetHeight = 0, HexSurface? fromSurface = HexSurface.Ground, HexSurface? toSurface = HexSurface.Ground,
        int? fromBaseLevel = null, int? toBaseLevel = null, bool isHeightlessQuery = false)
    {
        return _lineOfSight.Get(from, to, attackHeight, targetHeight, fromSurface, toSurface,
            fromBaseLevel, toBaseLevel, isHeightlessQuery);
    }

    public IEnumerable<Hex> GetHexes()
    {
        return _grid.GetHexes();
    }

    /// <summary>
    /// Converts the battle map to a data object including biome and hex data
    /// </summary>
    /// <returns>BattleMapData object representing the map</returns>
    public BattleMapData ToData()
    {
        return new BattleMapData
        {
            Biome = _grid.Biome,
            HexData = [.. _grid.GetHexes().Select(hex => hex.ToData())]
        };
    }

    /// <summary>
    /// Clears the movement path cache.
    /// </summary>
    public void ClearMovementCache()
    {
        _movementPathCache.Clear();
    }

    /// <summary>
    /// Clears the line of sight cache. Should be called at the end of each turn.
    /// </summary>
    public void ClearLosCache()
    {
        _losCache.Clear();
    }

    public IEnumerable<HexCoordinates> GetAffectedCoordinates(HexCoordinates changedCoord)
    {
        return _grid.GetAffectedCoordinates(changedCoord);
    }

    public bool IsOnMap(HexCoordinates coordinates)
    {
        return _grid.IsOnMap(coordinates);
    }

    /// <summary>
    /// Gets the edge information for all 6 edges of a hex
    /// </summary>
    /// <param name="coordinates">The coordinates of the hex</param>
    /// <returns>A list of HexEdge objects for all 6 directions. Returns an empty list if hex doesn't exist.</returns>
    public IReadOnlyList<HexEdge> GetHexEdges(HexCoordinates coordinates)
    {
        var hex = GetHex(coordinates);
        if (hex == null)
            return [];

        var edges = new List<HexEdge>(6);

        foreach (var direction in HexDirectionExtensions.AllDirections)
        {
            var neighborCoords = coordinates.GetNeighbour(direction);
            var neighborHex = GetHex(neighborCoords);

            // If neighbor doesn't exist (map boundary), treat as elevation difference 0
            var elevationDifference = neighborHex != null
                ? hex.GetLevelDifference(neighborHex)
                : 0;

            edges.Add(new HexEdge(coordinates, direction, elevationDifference));
        }

        return edges;
    }
}
