namespace Sanet.MakaMek.Assets.Models.Units;

/// <summary>
/// An absolute rectangle. <c>static</c> coordinates are inside the mask atlas; <c>rects</c> entries are in
/// cell coordinates of the static pose.
/// </summary>
public sealed record UnitPartMaskCell
{
    public int X { get; init; }
    public int Y { get; init; }
    public int Width { get; init; }
    public int Height { get; init; }
}