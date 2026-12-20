namespace Sanet.MakaMek.Map.Models;

public readonly record struct MovementPathCacheKey(
    HexPosition? Start,
    HexPosition? Destination,
    bool IsJump,
    int? MaxLevelChange,
    int UnitHeight,
    MovementType MovementType = MovementType.Walk,
    int MaxMovementPoints = int.MaxValue,
    PathFindingMode PathFindingMode = PathFindingMode.Shortest,
    int? JumpMovementPoints = null,
    int ApproachWaypointOffset = 0);
