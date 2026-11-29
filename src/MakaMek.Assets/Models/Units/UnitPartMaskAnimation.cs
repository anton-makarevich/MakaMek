namespace Sanet.MakaMek.Assets.Models.Units;

/// <summary>One clip stored in an MMUX destroyed-part mask atlas.</summary>
public sealed record UnitPartMaskAnimation
{
    /// <summary>Zero-based atlas row holding this clip's mask frames.</summary>
    public int Row { get; init; }

    /// <summary>Number of frames in the row, left to right.</summary>
    public int Frames { get; init; }
}