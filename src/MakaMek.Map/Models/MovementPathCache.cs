namespace Sanet.MakaMek.Map.Models;

/// <summary>
/// Represents a cached movement path between two positions.
/// </summary>
public class MovementPathCache
{
    private readonly Dictionary<MovementPathCacheKey, MovementPath> _cache = [];

    public void Add(
        MovementPath path,
        int unitHeight,
        int maxMovementPoints = int.MaxValue,
        PathFindingMode pathFindingMode = PathFindingMode.Shortest,
        int? jumpMovementPoints = null,
        HexPosition? keyStart = null,
        HexPosition? keyDestination = null,
        int approachWaypointOffset = 0)
    {
        var key = new MovementPathCacheKey(
            keyStart ?? path.Start,
            keyDestination ?? path.Destination,
            path.IsJump,
            path.MaxLevelChange,
            unitHeight,
            path.MovementType,
            maxMovementPoints,
            pathFindingMode,
            jumpMovementPoints,
            approachWaypointOffset);
        _cache[key] = path;
    }

    public MovementPath? Get(
        HexPosition start,
        HexPosition destination,
        bool isJump,
        int? maxLevelChange = null,
        int unitHeight = 0,
        int? jumpMovementPoints = null,
        int approachWaypointOffset = 0,
        MovementType movementType = MovementType.Walk,
        int maxMovementPoints = int.MaxValue,
        PathFindingMode pathFindingMode = PathFindingMode.Shortest)
    {
        var effectiveMovementType = isJump ? MovementType.Jump : movementType;
        var key = new MovementPathCacheKey(start, destination, isJump, maxLevelChange, unitHeight,
            effectiveMovementType, maxMovementPoints, pathFindingMode, jumpMovementPoints,
            approachWaypointOffset);
        return _cache.TryGetValue(key, out var cachedPath)
            ? cachedPath
            : null;
    }

    public void Invalidate(HexCoordinates coordinate)
    {
        var toRemove = _cache
            .Where(kvp => kvp.Value.Hexes.Contains(coordinate))
            .Select(kvp => kvp.Key)
            .ToList();
        foreach (var key in toRemove)
        {
            _cache.Remove(key);
        }
    }

    public void Clear()
    {
        _cache.Clear();
    }
}
