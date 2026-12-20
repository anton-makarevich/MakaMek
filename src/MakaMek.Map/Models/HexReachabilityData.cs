namespace Sanet.MakaMek.Map.Models;

/// <summary>
/// One reachable landing state: a hex coordinate, the surface the unit occupies there, and the
/// minimum movement cost to reach it.
/// </summary>
public readonly record struct HexReachabilityData(
    HexCoordinates Coordinates,
    HexSurface Surface,
    int Cost);
