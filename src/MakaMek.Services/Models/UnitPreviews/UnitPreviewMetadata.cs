namespace Sanet.MakaMek.Services.Models.UnitPreviews;

/// <summary>
/// Canvas and unit geometry of a preview, in canvas pixels. The UI maps these through the same
/// <c>Uniform</c> scale it applies to the image.
/// </summary>
public sealed record UnitPreviewMetadata(
    int CanvasWidth,
    int CanvasHeight,
    int UnitX,
    int UnitY,
    int UnitWidth,
    int UnitHeight,
    double PivotX,
    double PivotY)
{
    /// <summary>
    /// Fallback used when <c>unit-preview.json</c> is missing or unusable: the whole image is the unit
    /// rect, so the tint overlay keeps working.
    /// </summary>
    public static UnitPreviewMetadata FullCanvas(int width, int height) =>
        new(width, height, 0, 0, width, height, width / 2.0, height);
}
