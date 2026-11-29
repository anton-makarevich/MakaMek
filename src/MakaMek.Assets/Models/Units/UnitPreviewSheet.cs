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

    /// <summary>Preview file name inside the package; fixed to <c>unit-preview.png</c>.</summary>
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
        Canvas is { Width: > 0, Height: > 0 } &&
        UnitRect is { Width: > 0, Height: > 0, X: >= 0, Y: >= 0 } &&
        (long)UnitRect.X + UnitRect.Width <= Canvas.Width &&
        (long)UnitRect.Y + UnitRect.Height <= Canvas.Height;
}
