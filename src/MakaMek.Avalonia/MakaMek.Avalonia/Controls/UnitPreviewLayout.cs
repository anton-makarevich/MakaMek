using System;
using Avalonia;
using Avalonia.Media;
using Sanet.MakaMek.Services;

namespace Sanet.MakaMek.Avalonia.Controls;

/// <summary>
/// Maps a preview's canvas metadata onto a fixed UI slot. The image is drawn with <c>Uniform</c>
/// scaling, so the unit rect must be scaled by the same factor and offset before it can be used to
/// anchor the tint overlay.
/// </summary>
internal static class UnitPreviewLayout
{
    /// <summary>
    /// Rect of the whole image inside the slot (letterboxed, centred) for a <c>Uniform</c> fit.
    /// </summary>
    public static Rect ImageRect(UnitPreviewMetadata metadata, double slotWidth, double slotHeight)
    {
        if (metadata.CanvasWidth <= 0 || metadata.CanvasHeight <= 0)
        {
            return new Rect(0, 0, slotWidth, slotHeight);
        }

        var scale = Math.Min(slotWidth / metadata.CanvasWidth, slotHeight / metadata.CanvasHeight);
        var width = metadata.CanvasWidth * scale;
        var height = metadata.CanvasHeight * scale;
        return new Rect((slotWidth - width) / 2, (slotHeight - height) / 2, width, height);
    }

    /// <summary>
    /// Clip geometry for the tint overlay: the unit rect in slot coordinates. Returns <c>null</c> when
    /// the metadata falls back to the full canvas, because the alpha mask already limits the tint.
    /// </summary>
    public static Geometry? TintClip(UnitPreviewMetadata metadata, double slotWidth, double slotHeight)
    {
        var image = ImageRect(metadata, slotWidth, slotHeight);
        if (metadata.CanvasWidth <= 0 || metadata.CanvasHeight <= 0)
        {
            return null;
        }

        var scale = image.Width / metadata.CanvasWidth;
        var unit = new Rect(
            image.X + metadata.UnitX * scale,
            image.Y + metadata.UnitY * scale,
            metadata.UnitWidth * scale,
            metadata.UnitHeight * scale);

        if (unit.Width <= 0 || unit.Height <= 0)
        {
            return null;
        }

        return new RectangleGeometry(unit);
    }
}
