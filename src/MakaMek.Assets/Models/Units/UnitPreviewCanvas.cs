namespace Sanet.MakaMek.Assets.Models.Units;

/// <summary>Preview canvas size in pixels.</summary>
public sealed record UnitPreviewCanvas
{
    public int Width { get; init; }
    public int Height { get; init; }
}
