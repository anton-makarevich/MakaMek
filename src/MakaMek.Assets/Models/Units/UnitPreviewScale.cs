namespace Sanet.MakaMek.Assets.Models.Units;

/// <summary>Render scale provenance.</summary>
public sealed record UnitPreviewScale
{
    public double PxPerMetre { get; init; }
    public double CorrectionScale { get; init; }
}
