namespace Sanet.MakaMek.Assets.Models.Units;

/// <summary>An absolute rectangle inside the mask atlas.</summary>
public sealed record UnitPartMaskCell
{
    public int X { get; init; }
    public int Y { get; init; }
    public int Width { get; init; }
    public int Height { get; init; }
}