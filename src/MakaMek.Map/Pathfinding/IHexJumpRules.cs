using Sanet.MakaMek.Map.Models;

namespace Sanet.MakaMek.Map.Pathfinding;

/// <summary>
/// Supplies the jump-movement rules shared by jump pathfinding and jump reachability: the vertical
/// ceiling a jump must stay under and the reference level of each hex it crosses.
/// </summary>
public interface IHexJumpRules
{
    /// <summary>
    /// The standing level in the jump's start hex: the bridge deck on a bridge, the hex bottom in
    /// water, otherwise the hex level.
    /// </summary>
    int GetStartLevel(Hex startHex, HexSurface startSurface);

    /// <summary>
    /// The highest reference level the jump may cross, derived from its starting level and budget.
    /// </summary>
    int GetCeiling(Hex startHex, HexSurface startSurface, int movementPoints);

    /// <summary>
    /// The level a jumping unit must clear when crossing this hex: the bridge deck when the
    /// bridge is the top surface, otherwise the hex level (the water surface, never the bottom).
    /// </summary>
    int GetReferenceLevel(Hex hex);

    /// <summary>
    /// Whether a hex can be crossed or landed in under the given ceiling.
    /// </summary>
    bool CanCross(Hex hex, int ceiling);

    /// <summary>
    /// The surface a jump path occupies in this hex: the bridge deck when a bridge is present,
    /// otherwise the ground surface.
    /// </summary>
    HexSurface GetSurface(Hex hex);

    /// <summary>
    /// The ground-level elevation change from <paramref name="fromHex"/> to <paramref name="toHex"/>,
    /// accounting for water depth.
    /// </summary>
    int GetGroundElevationChange(Hex fromHex, Hex toHex);
}
