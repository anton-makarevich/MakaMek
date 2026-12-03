using Sanet.MakaMek.Assets.Models.Units;
using Sanet.MakaMek.Map.Models;

namespace Sanet.MakaMek.Presentation.Models.Combat;

/// <summary>
/// Everything geometry needs to know about one unit's sprite: where its hex is, the sprite cell
/// size, the optional MMUX v2 part rects and the rotation currently shown on the board.
/// </summary>
/// <remarks>
/// A unit with an empty <see cref="Rects"/> dictionary is still useful as a target: its centre is
/// the fallback impact point. A v1 attacker has no part metadata and therefore produces no effect.
/// </remarks>
public sealed record UnitAttackGeometry(
    HexCoordinates Hex,
    int CellWidth,
    int CellHeight,
    IReadOnlyDictionary<string, UnitPartMaskCell> Rects,
    double FacingDegrees)
{
    /// <summary>True when the package shipped part rects for this unit.</summary>
    public bool HasPartRects => Rects.Count > 0;
}
