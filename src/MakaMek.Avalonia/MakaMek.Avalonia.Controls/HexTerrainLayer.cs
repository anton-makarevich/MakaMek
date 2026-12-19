namespace Sanet.MakaMek.Avalonia.Controls;

/// <summary>
/// Canonical terrain layers in draw order. Declaration order is the draw order and is
/// reused unchanged by the level-ordered rendering in #1876.
/// </summary>
internal enum HexTerrainLayer
{
    Ground,
    WaterSurface,
    ElevationEdges,
    Overlays,
    RoadSurface,
    BridgeDeck,
    OutlineAndHighlights,
    Labels,
    BoundaryOutlines
}
