using System.Collections.Generic;
using Avalonia.Media.Imaging;

namespace Sanet.MakaMek.Avalonia.Services;

/// <summary>
/// A unit's decoded visuals: the sprite atlas (when the package animates the unit), the static
/// <c>unit.png</c>, the optional <c>unit-prone.png</c> and the destroyed-part mask atlases for the
/// top-down and prone views.
/// </summary>
/// <remarks>
/// The atlas bitmaps are kept alive because the cropped frames reference them. <see cref="StaticImage"/>,
/// <see cref="ProneImage"/> and the mask sets come from the same package, so a damage variant can
/// build overlays for the static art and every animation frame from one owner entry while the prone
/// still composes its own rear-view overlay. The package-level <see cref="MaskPalette"/> is shared by
/// every decoded mask view and retained in composed variants.
/// </remarks>
public sealed class UnitSpriteSet
{
    public UnitSpriteSet(
        string Model,
        Bitmap? Atlas,
        Bitmap? StaticImage,
        int CellWidth,
        int CellHeight,
        IReadOnlyDictionary<string, UnitSpriteClip> Clips,
        UnitPartMaskSet? PartMasks,
        Bitmap? ProneImage = null,
        UnitPartMaskSet? PronePartMasks = null,
        IReadOnlyDictionary<string, int>? MaskPalette = null,
        Bitmap? AtlasOverlay = null,
        Bitmap? StaticOverlay = null,
        IReadOnlyDictionary<string, IReadOnlyList<CroppedBitmap>>? OverlayFrames = null)
    {
        this.Model = Model;
        this.Atlas = Atlas;
        this.StaticImage = StaticImage;
        this.CellWidth = CellWidth;
        this.CellHeight = CellHeight;
        this.Clips = Clips;
        this.PartMasks = PartMasks;
        this.ProneImage = ProneImage;
        this.PronePartMasks = PronePartMasks;
        this.MaskPalette = MaskPalette;
        this.AtlasOverlay = AtlasOverlay;
        this.StaticOverlay = StaticOverlay;
        this.OverlayFrames = OverlayFrames;
    }

    /// <summary>Unit model identifier.</summary>
    public string Model { get; }

    /// <summary>Decoded sprite atlas bitmap, or <c>null</c> for static-only art.</summary>
    public Bitmap? Atlas { get; }

    /// <summary>Decoded static <c>unit.png</c> bitmap.</summary>
    public Bitmap? StaticImage { get; }

    /// <summary>Sprite cell width in pixels.</summary>
    public int CellWidth { get; }

    /// <summary>Sprite cell height in pixels.</summary>
    public int CellHeight { get; }

    /// <summary>Decoded animation clips keyed by clip name.</summary>
    public IReadOnlyDictionary<string, UnitSpriteClip> Clips { get; }

    /// <summary>Top-down destroyed-part mask atlas and geometry.</summary>
    public UnitPartMaskSet? PartMasks { get; }

    /// <summary>Optional standalone prone still bitmap.</summary>
    public Bitmap? ProneImage { get; }

    /// <summary>Prone destroyed-part mask atlas and geometry.</summary>
    public UnitPartMaskSet? PronePartMasks { get; }

    /// <summary>Shared package-level mask palette, or <c>null</c> when no mask view decoded.</summary>
    public IReadOnlyDictionary<string, int>? MaskPalette { get; }

    /// <summary>Optional atlas-sized damage overlay for the top-down sprite frames.</summary>
    public Bitmap? AtlasOverlay { get; }

    /// <summary>Optional static-sized damage overlay for <see cref="StaticImage"/>.</summary>
    public Bitmap? StaticOverlay { get; }

    /// <summary>Optional per-clip frames cropped from <see cref="AtlasOverlay"/>.</summary>
    public IReadOnlyDictionary<string, IReadOnlyList<CroppedBitmap>>? OverlayFrames { get; }
}
