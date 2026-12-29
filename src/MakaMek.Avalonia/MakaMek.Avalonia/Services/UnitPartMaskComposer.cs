using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Media.Imaging;
using Avalonia.Platform;

namespace Sanet.MakaMek.Avalonia.Services;

/// <summary>
/// Composes a masked copy of a sprite atlas or the static unit image: pixels whose mask id belongs to a
/// destroyed limb become transparent, and the sprite's anti-aliased fringe is covered by dilating the
/// cut one pixel into the background.
/// </summary>
/// <remarks>
/// The operation runs once per damage signature and cached copy, not per frame. Both the sprite atlas
/// and the mask atlas are decoded PNGs in <see cref="PixelFormat.Bgra8888"/> after transcoding into a
/// writeable buffer, so a row walk is all it takes.
/// </remarks>
internal static class UnitPartMaskComposer
{
    private const int BytesPerPixel = 4;
    private const int RedOffset = 2; // B, G, R, A in little-endian BGRA8888
    private const int AlphaShift = 24;
    private const int AlphaMask = 0xFF;
    private const double MaxDamageDarkening = 0.65;

    /// <summary>
    /// Copies <paramref name="sourceRect"/> from <paramref name="source"/>, erasing every pixel whose
    /// mask pixel (read at the same offset from <paramref name="maskRect"/>) is in
    /// <paramref name="hiddenPartIds"/>.
    /// </summary>
    /// <returns>The masked bitmap, or <c>null</c> when the rects are outside their bitmaps.</returns>
    public static Bitmap? Compose(
        Bitmap source,
        PixelRect sourceRect,
        Bitmap maskAtlas,
        PixelRect maskRect,
        IReadOnlyCollection<int> hiddenPartIds)
    {
        if (hiddenPartIds.Count == 0)
        {
            return null;
        }

        if (!Contains(source.PixelSize, sourceRect) || !Contains(maskAtlas.PixelSize, maskRect))
        {
            return null;
        }

        if (sourceRect.Width != maskRect.Width || sourceRect.Height != maskRect.Height)
        {
            return null;
        }

        var hidden = hiddenPartIds as ISet<int> ?? hiddenPartIds.ToHashSet();
        var width = sourceRect.Width;
        var height = sourceRect.Height;
        var pixelCount = width * height;

        // Copy both source bitmaps into controlled BGRA buffers so the row walk sees one well-known format.
        using var sourceCopy = new WriteableBitmap(
            source.PixelSize, source.Dpi, PixelFormat.Bgra8888, AlphaFormat.Premul);
        using (var sourceBuffer = sourceCopy.Lock())
        {
            source.CopyPixels(sourceBuffer);
        }

        using var maskCopy = new WriteableBitmap(
            maskAtlas.PixelSize, maskAtlas.Dpi, PixelFormat.Bgra8888, AlphaFormat.Premul);
        using (var maskBuffer = maskCopy.Lock())
        {
            maskAtlas.CopyPixels(maskBuffer);
        }

        var ids = new int[pixelCount];
        var erase = new bool[pixelCount];
        using (var maskBuffer = maskCopy.Lock())
        {
            for (var y = 0; y < height; y++)
            {
                for (var x = 0; x < width; x++)
                {
                    var id = ReadRed(maskBuffer, maskRect.X + x, maskRect.Y + y);
                    var index = y * width + x;
                    ids[index] = id;
                    erase[index] = hidden.Contains(id);
                }
            }
        }

        DilateIntoBackground(erase, ids, width, height);

        var result = new WriteableBitmap(
            new PixelSize(width, height), source.Dpi, PixelFormat.Bgra8888, AlphaFormat.Premul);
        using (var resultBuffer = result.Lock())
        using (var sourceBuffer = sourceCopy.Lock())
        {
            for (var y = 0; y < height; y++)
            {
                for (var x = 0; x < width; x++)
                {
                    if (erase[y * width + x])
                    {
                        // A fully transparent pixel; premultiplied alpha makes zero the consistent value.
                        WritePixel(resultBuffer, x, y, 0);
                        continue;
                    }

                    var value = Marshal.ReadInt32(
                        sourceBuffer.Address + (sourceRect.Y + y) * sourceBuffer.RowBytes
                        + (sourceRect.X + x) * BytesPerPixel);
                    WritePixel(resultBuffer, x, y, value);
                }
            }
        }

        return result;
    }

    /// <summary>
    /// Composes a damaged view of a unit still: erased limbs become transparent in the image and the
    /// damaged locations get a separate premultiplied black overlay, clipped to the surviving source
    /// silhouette and scaled up to <see cref="MaxDamageDarkening"/> at full damage.
    /// </summary>
    /// <returns>The composed bitmaps, or <c>null</c> when the rects are invalid or nothing changes.</returns>
    public static UnitPartMaskComposition? ComposeDamaged(
        Bitmap source,
        PixelRect sourceRect,
        Bitmap maskAtlas,
        PixelRect maskRect,
        IReadOnlyCollection<int> hiddenPartIds,
        IReadOnlyDictionary<int, double> damageByPartId)
    {
        if (hiddenPartIds.Count == 0 && damageByPartId.Count == 0)
        {
            return null;
        }

        if (!Contains(source.PixelSize, sourceRect) || !Contains(maskAtlas.PixelSize, maskRect))
        {
            return null;
        }

        if (sourceRect.Width != maskRect.Width || sourceRect.Height != maskRect.Height)
        {
            return null;
        }

        var hidden = hiddenPartIds as ISet<int> ?? hiddenPartIds.ToHashSet();
        var width = sourceRect.Width;
        var height = sourceRect.Height;
        var pixelCount = width * height;

        using var sourceCopy = new WriteableBitmap(
            source.PixelSize, source.Dpi, PixelFormat.Bgra8888, AlphaFormat.Premul);
        using (var sourceBuffer = sourceCopy.Lock())
        {
            source.CopyPixels(sourceBuffer);
        }

        using var maskCopy = new WriteableBitmap(
            maskAtlas.PixelSize, maskAtlas.Dpi, PixelFormat.Bgra8888, AlphaFormat.Premul);
        using (var maskBuffer = maskCopy.Lock())
        {
            maskAtlas.CopyPixels(maskBuffer);
        }

        var ids = new int[pixelCount];
        var erase = new bool[pixelCount];
        using (var maskBuffer = maskCopy.Lock())
        {
            for (var y = 0; y < height; y++)
            {
                for (var x = 0; x < width; x++)
                {
                    var id = ReadRed(maskBuffer, maskRect.X + x, maskRect.Y + y);
                    var index = y * width + x;
                    ids[index] = id;
                    erase[index] = hidden.Contains(id);
                }
            }
        }

        if (hidden.Count > 0)
        {
            DilateIntoBackground(erase, ids, width, height);
        }

        var eraseAny = false;
        for (var index = 0; index < pixelCount; index++)
        {
            if (erase[index])
            {
                eraseAny = true;
                break;
            }
        }

        var overlayAlpha = new byte[pixelCount];
        var overlayAny = false;
        using (var sourceBuffer = sourceCopy.Lock())
        {
            for (var y = 0; y < height; y++)
            {
                for (var x = 0; x < width; x++)
                {
                    var index = y * width + x;
                    if (erase[index]) continue;

                    if (!damageByPartId.TryGetValue(ids[index], out var rawIntensity)) continue;
                    var intensity = Math.Clamp(rawIntensity, 0d, 1d);
                    if (intensity <= 0) continue;

                    var value = ReadPixel(sourceBuffer, sourceRect, x, y);
                    var sourceAlpha = (value >> AlphaShift) & AlphaMask;
                    if (sourceAlpha == 0) continue;

                    var alpha = (byte)Math.Clamp(
                        (int)Math.Round(255 * MaxDamageDarkening * intensity * (sourceAlpha / 255d)),
                        0,
                        AlphaMask);
                    if (alpha == 0) continue;

                    overlayAlpha[index] = alpha;
                    overlayAny = true;
                }
            }
        }

        if (!eraseAny && !overlayAny)
        {
            return null;
        }

        WriteableBitmap? imageResult = null;
        WriteableBitmap? overlayResult = null;
        try
        {
            if (eraseAny)
            {
                imageResult = new WriteableBitmap(
                    new PixelSize(width, height), source.Dpi, PixelFormat.Bgra8888, AlphaFormat.Premul);
                using var resultBuffer = imageResult.Lock();
                using var sourceBuffer = sourceCopy.Lock();
                for (var y = 0; y < height; y++)
                {
                    for (var x = 0; x < width; x++)
                    {
                        if (erase[y * width + x])
                        {
                            WritePixel(resultBuffer, x, y, 0);
                            continue;
                        }

                        WritePixel(resultBuffer, x, y, ReadPixel(sourceBuffer, sourceRect, x, y));
                    }
                }
            }

            if (overlayAny)
            {
                overlayResult = new WriteableBitmap(
                    new PixelSize(width, height), source.Dpi, PixelFormat.Bgra8888, AlphaFormat.Premul);
                using var overlayBuffer = overlayResult.Lock();
                for (var y = 0; y < height; y++)
                {
                    for (var x = 0; x < width; x++)
                    {
                        var index = y * width + x;
                        var alpha = erase[index] ? 0 : overlayAlpha[index];
                        WritePixel(overlayBuffer, x, y, alpha << AlphaShift);
                    }
                }
            }

            return new UnitPartMaskComposition(imageResult, overlayResult);
        }
        catch (Exception)
        {
            imageResult?.Dispose();
            overlayResult?.Dispose();
            throw;
        }
    }

    /// <summary>
    /// Grows the erased region one pixel into the background. The Freestyle outline and the sprite's
    /// anti-aliasing live just outside the flat part id, so cutting exactly on the mask leaves a ghost
    /// outline of the missing limb; a single-pixel dilation consumes it without eating a neighbour part.
    /// Only pixels with the background id (<c>0</c>) grow, so an adjacent surviving limb keeps its pixels.
    /// </summary>
    private static void DilateIntoBackground(bool[] erase, int[] ids, int width, int height)
    {
        var grown = new bool[erase.Length];
        Array.Copy(erase, grown, erase.Length);

        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                var index = y * width + x;
                if (erase[index] || ids[index] != 0 || !HasErasedNeighbour(erase, width, height, x, y))
                {
                    continue;
                }

                grown[index] = true;
            }
        }

        Array.Copy(grown, erase, erase.Length);
    }

    private static bool HasErasedNeighbour(bool[] erase, int width, int height, int x, int y)
    {
        for (var dy = -1; dy <= 1; dy++)
        {
            for (var dx = -1; dx <= 1; dx++)
            {
                if (dx == 0 && dy == 0) continue;

                var nx = x + dx;
                var ny = y + dy;
                if (nx < 0 || ny < 0 || nx >= width || ny >= height) continue;
                if (erase[ny * width + nx]) return true;
            }
        }

        return false;
    }

    private static bool Contains(PixelSize size, PixelRect rect) =>
        rect.X >= 0 &&
        rect.Y >= 0 &&
        rect.Width > 0 &&
        rect.Height > 0 &&
        rect.Right <= size.Width &&
        rect.Bottom <= size.Height;

    private static int ReadRed(ILockedFramebuffer buffer, int x, int y) =>
        Marshal.ReadByte(buffer.Address + y * buffer.RowBytes + x * BytesPerPixel + RedOffset);

    private static int ReadPixel(ILockedFramebuffer buffer, PixelRect sourceRect, int x, int y) =>
        Marshal.ReadInt32(
            buffer.Address + (sourceRect.Y + y) * buffer.RowBytes
            + (sourceRect.X + x) * BytesPerPixel);

    private static void WritePixel(ILockedFramebuffer buffer, int x, int y, int value) =>
        Marshal.WriteInt32(buffer.Address + y * buffer.RowBytes + x * BytesPerPixel, value);
}
