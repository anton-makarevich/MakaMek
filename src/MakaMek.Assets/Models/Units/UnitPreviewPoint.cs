namespace Sanet.MakaMek.Assets.Models.Units;

/// <summary>A point in preview canvas pixels (top-left origin).</summary>
public sealed record UnitPreviewPoint
{
    public double X { get; init; }
    public double Y { get; init; }
}
