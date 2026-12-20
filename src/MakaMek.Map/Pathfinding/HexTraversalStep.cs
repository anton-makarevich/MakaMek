using Sanet.MakaMek.Map.Models;

namespace Sanet.MakaMek.Map.Pathfinding;

/// <summary>
/// One legal step from the current position into an adjacent hex, with the facing turn needed
/// to face it and the overflow-safe accumulated cost from the search's current state.
/// </summary>
internal readonly record struct HexTraversalStep(
    Hex FromHex,
    Hex ToHex,
    HexDirection RequiredFacing,
    HexTransition Transition,
    int TotalCost);
