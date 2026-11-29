namespace Sanet.MakaMek.Assets.Models.Units;

/// <summary>A rectangle in preview canvas pixels (top-left origin).</summary>
public sealed record UnitPreviewRect
{
    public int X { get; init; }
    public int Y { get; init; }
    public int Width { get; init; }
    public int Height { get; init; }
}
