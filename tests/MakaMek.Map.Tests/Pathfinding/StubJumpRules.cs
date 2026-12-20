using Sanet.MakaMek.Map.Models;
using Sanet.MakaMek.Map.Pathfinding;

namespace Sanet.MakaMek.Map.Tests.Pathfinding;

/// <summary>
/// Test double that lets a test override the jump ceiling, reference levels and crossing
/// predicate independently of the real hex heights.
/// </summary>
internal sealed class StubJumpRules : IHexJumpRules
{
    public int StartLevel { get; set; }

    public int Ceiling { get; set; }

    public int ReferenceLevel { get; set; }

    public HexSurface Surface { get; set; } = HexSurface.Ground;

    public int GroundElevationChange { get; set; }

    public Func<Hex, int, bool> CanCrossPredicate { get; set; } = (_, _) => true;

    public int CeilingCalls { get; private set; }

    public int ReferenceLevelCalls { get; private set; }

    public int CanCrossCalls { get; private set; }

    public int SurfaceCalls { get; private set; }

    public int GroundElevationChangeCalls { get; private set; }

    public HexSurface? LastCeilingSurface { get; private set; }

    public int? LastCeilingMovementPoints { get; private set; }

    public int GetStartLevel(Hex startHex, HexSurface startSurface)
    {
        return StartLevel;
    }

    public int GetCeiling(Hex startHex, HexSurface startSurface, int movementPoints)
    {
        CeilingCalls++;
        LastCeilingSurface = startSurface;
        LastCeilingMovementPoints = movementPoints;
        return Ceiling;
    }

    public int GetReferenceLevel(Hex hex)
    {
        ReferenceLevelCalls++;
        return ReferenceLevel;
    }

    public bool CanCross(Hex hex, int ceiling)
    {
        CanCrossCalls++;
        return CanCrossPredicate(hex, ceiling);
    }

    public HexSurface GetSurface(Hex hex)
    {
        SurfaceCalls++;
        return Surface;
    }

    public int GetGroundElevationChange(Hex fromHex, Hex toHex)
    {
        GroundElevationChangeCalls++;
        return GroundElevationChange;
    }
}
