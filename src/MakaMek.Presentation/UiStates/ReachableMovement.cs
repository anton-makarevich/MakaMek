using Sanet.MakaMek.Map.Models;

namespace Sanet.MakaMek.Presentation.UiStates;

/// <summary>
/// Remaining movement points and the area they cover, computed together because reachability is a
/// function of the live movement points.
/// </summary>
public readonly record struct ReachableMovement(int RemainingMovementPoints, ReachableArea Area);
