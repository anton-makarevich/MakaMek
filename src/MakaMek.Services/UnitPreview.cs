namespace Sanet.MakaMek.Services;

/// <summary>
/// A unit card/tile preview image (platform-specific object) with the metadata needed to anchor the
/// owner tint overlay to the unit itself instead of the full preview canvas.
/// </summary>
public record UnitPreview(object? Image, UnitPreviewMetadata Metadata);

/// <summary>Typed preview image for an <see cref="IImageService{T}"/>.</summary>
public sealed record UnitPreview<T>(T Image, UnitPreviewMetadata Metadata);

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
