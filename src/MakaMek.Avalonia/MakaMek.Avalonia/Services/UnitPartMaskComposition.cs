using System;
using Avalonia.Media.Imaging;

namespace Sanet.MakaMek.Avalonia.Services;

/// <summary>
/// Bitmaps produced by a damage-aware mask composition. <see cref="Image"/> is the source with
/// destroyed limbs erased (or <c>null</c> when nothing was erased), and <see cref="Overlay"/> is the
/// premultiplied black damage overlay (or <c>null</c> when no location is damaged).
/// </summary>
internal sealed class UnitPartMaskComposition : IDisposable
{
    public UnitPartMaskComposition(Bitmap? image, Bitmap? overlay)
    {
        Image = image;
        Overlay = overlay;
    }

    public Bitmap? Image { get; }

    public Bitmap? Overlay { get; }

    public void Dispose()
    {
        Image?.Dispose();
        Overlay?.Dispose();
    }
}
