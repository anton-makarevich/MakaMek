using Sanet.MakaMek.Map.Models;

namespace Sanet.MakaMek.Map.Data;

/// <summary>
/// One reachable landing state: a hex coordinate, the surface the unit occupies there, and the
/// minimum movement cost to reach it.
/// </summary>
public readonly record struct HexReachabilityData(
    HexCoordinates Coordinates,
    HexSurface Surface,
    int Cost);
