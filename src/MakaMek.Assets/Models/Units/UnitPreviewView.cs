namespace Sanet.MakaMek.Assets.Models.Units;

/// <summary>Camera the preview was rendered from.</summary>
public sealed record UnitPreviewView
{
    public string? Name { get; init; }
    public double PitchDegrees { get; init; }
    public double YawDegrees { get; init; }
}
