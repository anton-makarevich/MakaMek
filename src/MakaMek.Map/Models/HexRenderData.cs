namespace Sanet.MakaMek.Map.Models;

public sealed record HexRenderData(
    Hex Hex,
    IReadOnlyList<HexEdge> Edges,
    CanonicalBitmaskResult? WaterBitmask,
    CanonicalBitmaskResult? RoadBitmask);
