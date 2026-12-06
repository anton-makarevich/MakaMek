using Sanet.MakaMek.Map.Models;

namespace Sanet.MakaMek.Presentation.UiStates;

/// <summary>
/// Immutable snapshot of the battlefield facts that constrain a movement, taken when the state is
/// created: hexes occupied by enemy units (impassable) and hexes occupied by friendly units (the
/// unit may pass through but not stop there).
/// </summary>
public sealed record MovementBoard(
    IReadOnlySet<HexCoordinates> ProhibitedHexes,
    IReadOnlySet<HexCoordinates> FriendlyUnitHexes);
