using Sanet.MakaMek.Map.Models;

namespace Sanet.MakaMek.Map.Pathfinding;

/// <summary>
/// BattleTech jump-movement rules: the jump ceiling is the unit's standing level in its start hex
/// plus its jumping movement points, and every crossed hex must stay at or below that ceiling.
/// </summary>
public sealed class HexJumpRules : IHexJumpRules
{
    public int GetStartLevel(Hex startHex, HexSurface startSurface)
    {
        return startHex.GetStandingLevel(startSurface);
    }

    public int GetCeiling(Hex startHex, HexSurface startSurface, int movementPoints)
    {
        return GetStartLevel(startHex, startSurface) + movementPoints;
    }

    public int GetReferenceLevel(Hex hex)
    {
        return hex.GetReferenceLevel();
    }

    public bool CanCross(Hex hex, int ceiling)
    {
        return GetReferenceLevel(hex) <= ceiling;
    }

    public HexSurface GetSurface(Hex hex)
    {
        return hex.GetBridgeHeight() is not null ? HexSurface.Bridge : HexSurface.Ground;
    }

    public int GetGroundElevationChange(Hex fromHex, Hex toHex)
    {
        return toHex.GetGroundElevationChange(fromHex);
    }
}
