using System;
using Avalonia;
using Avalonia.Media;
using Sanet.MakaMek.Services.Models.UnitPreviews;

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
    /// Opacity mask for the tint overlay. The mask shows the unit rect of the preview instead of the
    /// full letterboxed canvas, so a patterned tint can be anchored to the silhouette. A plain
    /// <c>Uniform</c> mask is used when the metadata is unavailable (board sprites).
    /// </summary>
    /// <remarks>
    /// The mask is cropped with the brush's own source/destination rects rather than
    /// <c>Visual.Clip</c>: a clip also crops the brush's destination, which shrinks the masked image
    /// into the clip rectangle instead of cropping it.
    /// </remarks>
    public static IBrush CreateTintMask(
        IImageBrushSource? image,
        UnitPreviewMetadata? metadata,
        double slotWidth,
        double slotHeight)
    {
        if (metadata is null ||
            metadata.CanvasWidth <= 0 ||
            metadata.CanvasHeight <= 0 ||
            metadata.UnitWidth <= 0 ||
            metadata.UnitHeight <= 0)
        {
            return new ImageBrush { Source = image, Stretch = Stretch.Uniform };
        }

        var imageRect = ImageRect(metadata, slotWidth, slotHeight);
        var scale = imageRect.Width / metadata.CanvasWidth;
        var source = new RelativeRect(
            metadata.UnitX / (double)metadata.CanvasWidth,
            metadata.UnitY / (double)metadata.CanvasHeight,
            metadata.UnitWidth / (double)metadata.CanvasWidth,
            metadata.UnitHeight / (double)metadata.CanvasHeight,
            RelativeUnit.Relative);
        var destination = new RelativeRect(
            (imageRect.X + metadata.UnitX * scale) / slotWidth,
            (imageRect.Y + metadata.UnitY * scale) / slotHeight,
            metadata.UnitWidth * scale / slotWidth,
            metadata.UnitHeight * scale / slotHeight,
            RelativeUnit.Relative);

        return new ImageBrush
        {
            Source = image,
            Stretch = Stretch.Fill,
            SourceRect = source,
            DestinationRect = destination,
        };
    }
}
