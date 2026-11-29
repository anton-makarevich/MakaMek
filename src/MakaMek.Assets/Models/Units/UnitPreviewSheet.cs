using System.Text.Json.Serialization;

namespace Sanet.MakaMek.Assets.Models.Units;

/// <summary>
/// Metadata for the optional unit preview shipped inside an MMUX package (<c>unit-preview.json</c>):
/// the canvas, the actual unit rect used to anchor the runtime tint overlay and the render provenance.
/// </summary>
/// <remarks>
/// The preview PNG is a canvas, not the unit bounds — a 128 × 128 image contains the mech only inside
/// <see cref="UnitRect"/>. The UI maps that rect through the same <c>Uniform</c> scale it applies to the
/// image, so the tint overlay can be anchored to the silhouette instead of the full canvas.
/// </remarks>
public sealed record UnitPreviewSheet
{
    /// <summary>Metadata schema version; currently <c>1</c>.</summary>
    public int Version { get; init; }

    /// <summary>Preview file name inside the package; always <c>unit-preview.png</c> today.</summary>
    public string? Image { get; init; }

    /// <summary>Canvas size in pixels (1×, not supersampled).</summary>
    public UnitPreviewCanvas? Canvas { get; init; }

    /// <summary>Alpha bounding box of the unit inside the canvas, in canvas pixels.</summary>
    public UnitPreviewRect? UnitRect { get; init; }

    /// <summary>Footprint centre on the ground line, in canvas pixels.</summary>
    public UnitPreviewPoint? Pivot { get; init; }

    /// <summary>Colour contract; previews are luminance-only (<c>luminance</c>) and tinted at runtime.</summary>
    public string? ColorSpace { get; init; }

    /// <summary>Camera view the preview was rendered from.</summary>
    public UnitPreviewView? View { get; init; }

    /// <summary>Scale the preview was rendered at.</summary>
    public UnitPreviewScale? Scale { get; init; }

    /// <summary>
    /// True when the sheet carries a usable canvas and unit rect. A missing or invalid rect is not
    /// fatal: the caller falls back to the full canvas and reports a diagnostic.
    /// </summary>
    [JsonIgnore]
    public bool IsValid =>
        Canvas is { Width: > 0, Height: > 0 } canvas &&
        UnitRect is { Width: > 0, Height: > 0 } rect &&
        rect.X >= 0 &&
        rect.Y >= 0 &&
        rect.X + rect.Width <= canvas.Width &&
        rect.Y + rect.Height <= canvas.Height;
}

/// <summary>Preview canvas size in pixels.</summary>
public sealed record UnitPreviewCanvas
{
    public int Width { get; init; }
    public int Height { get; init; }
}

/// <summary>A rectangle in preview canvas pixels (top-left origin).</summary>
public sealed record UnitPreviewRect
{
    public int X { get; init; }
    public int Y { get; init; }
    public int Width { get; init; }
    public int Height { get; init; }
}

/// <summary>A point in preview canvas pixels (top-left origin).</summary>
public sealed record UnitPreviewPoint
{
    public double X { get; init; }
    public double Y { get; init; }
}

/// <summary>Camera the preview was rendered from.</summary>
public sealed record UnitPreviewView
{
    public string? Name { get; init; }
    public double PitchDegrees { get; init; }
    public double YawDegrees { get; init; }
}

/// <summary>Render scale provenance.</summary>
public sealed record UnitPreviewScale
{
    public double PxPerMetre { get; init; }
    public double CorrectionScale { get; init; }
}

/// <summary>
/// Preview bytes plus their parsed metadata, as stored in the unit cache. <see cref="Sheet"/> is
/// <c>null</c> when the metadata is missing or unusable; the caller then uses the full canvas rect.
/// </summary>
/// <param name="Image">Preview PNG bytes.</param>
/// <param name="Sheet">Parsed <c>unit-preview.json</c>, or <c>null</c> for the full-canvas fallback.</param>
/// <param name="Error">Why the metadata was skipped, so the caller can log it.</param>
public sealed record UnitPreviewData(
    byte[] Image,
    UnitPreviewSheet? Sheet = null,
    string? Error = null);
