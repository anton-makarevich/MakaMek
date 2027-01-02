using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Media.Imaging;
using Avalonia.Platform;

namespace Sanet.MakaMek.Avalonia.Services;

/// <summary>
/// Composes the premultiplied black damage overlay of a unit image from its part-id mask: destroyed
/// limbs become completely black, while surviving damaged locations darken proportionally up to
/// <see cref="MaxDamageDarkening"/>. The pristine source image stays untouched and the overlay is
/// drawn above the owner tint in every view.
/// </summary>
/// <remarks>
/// The operation runs once per damage signature and cached copy, not per frame. Both the source
/// image and the mask atlas are decoded PNGs in <see cref="PixelFormat.Bgra8888"/> after
/// transcoding into a writeable buffer, so a row walk is all it takes.
/// </remarks>
internal static class UnitPartMaskComposer
{
    private const int BytesPerPixel = 4;
    private const int RedOffset = 2; // B, G, R, A in little-endian BGRA8888
    private const int AlphaShift = 24;
    private const int AlphaMask = 0xFF;
    private const double MaxDamageDarkening = 0.65;

    /// <summary>
    /// Builds a black overlay for <paramref name="sourceRect"/> from <paramref name="source"/>: pixels
    /// whose mask pixel (read at the same offset from <paramref name="maskRect"/>) belongs to a
    /// destroyed limb are fully black, and surviving locations in <paramref name="damageByPartId"/>
    /// get a partial black tint. Overlay alpha follows the source silhouette so transparent pixels
    /// stay transparent.
    /// </summary>
    /// <returns>The overlay bitmap, or <c>null</c> when the rects are invalid or nothing changes.</returns>
    public static Bitmap? ComposeOverlay(
        Bitmap source,
        PixelRect sourceRect,
        Bitmap maskAtlas,
        PixelRect maskRect,
        IReadOnlyCollection<int> blackenedPartIds,
        IReadOnlyDictionary<int, double> damageByPartId)
    {
        if (blackenedPartIds.Count == 0 && damageByPartId.Count == 0)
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

        var blackened = blackenedPartIds as ISet<int> ?? blackenedPartIds.ToHashSet();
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
        var blacken = new bool[pixelCount];
        using (var maskBuffer = maskCopy.Lock())
        {
            for (var y = 0; y < height; y++)
            {
                for (var x = 0; x < width; x++)
                {
                    var id = ReadRed(maskBuffer, maskRect.X + x, maskRect.Y + y);
                    var index = y * width + x;
                    ids[index] = id;
                    blacken[index] = blackened.Contains(id);
                }
            }
        }

        if (blackened.Count > 0)
        {
            DilateIntoBackground(blacken, ids, width, height);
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
                    var sourceAlpha = (ReadPixel(sourceBuffer, sourceRect, x, y) >> AlphaShift) & AlphaMask;
                    if (sourceAlpha == 0) continue;

                    byte alpha;
                    if (blacken[index])
                    {
                        alpha = (byte)sourceAlpha;
                    }
                    else
                    {
                        if (!damageByPartId.TryGetValue(ids[index], out var rawIntensity)) continue;
                        var intensity = Math.Clamp(rawIntensity, 0d, 1d);
                        if (intensity <= 0) continue;

                        alpha = (byte)Math.Clamp(
                            (int)Math.Round(255 * MaxDamageDarkening * intensity * (sourceAlpha / 255d)),
                            0,
                            AlphaMask);
                    }

                    if (alpha == 0) continue;

                    overlayAlpha[index] = alpha;
                    overlayAny = true;
                }
            }
        }

        if (!overlayAny)
        {
            return null;
        }

        var result = new WriteableBitmap(
            new PixelSize(width, height), source.Dpi, PixelFormat.Bgra8888, AlphaFormat.Premul);
        try
        {
            using var overlayBuffer = result.Lock();
            for (var y = 0; y < height; y++)
            {
                for (var x = 0; x < width; x++)
                {
                    WritePixel(overlayBuffer, x, y, overlayAlpha[y * width + x] << AlphaShift);
                }
            }

            return result;
        }
        catch (Exception)
        {
            result.Dispose();
            throw;
        }
    }

    /// <summary>
    /// Grows the blackened region one pixel into the background. The Freestyle outline and the
    /// sprite's anti-aliasing live just outside the flat part id, so masking exactly on the id leaves
    /// a ghost outline around the blackened limb; a single-pixel dilation consumes it without eating
    /// a neighbour part. Only pixels with the background id (<c>0</c>) grow, so an adjacent surviving
    /// limb keeps its pixels, and the source alpha clip keeps the dilation inside the silhouette.
    /// </summary>
    private static void DilateIntoBackground(bool[] blackened, int[] ids, int width, int height)
    {
        var grown = new bool[blackened.Length];
        Array.Copy(blackened, grown, blackened.Length);

        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                var index = y * width + x;
                if (blackened[index] || ids[index] != 0 || !HasBlackenedNeighbour(blackened, width, height, x, y))
                {
                    continue;
                }

                grown[index] = true;
            }
        }

        Array.Copy(grown, blackened, blackened.Length);
    }

    private static bool HasBlackenedNeighbour(bool[] blackened, int width, int height, int x, int y)
    {
        for (var dy = -1; dy <= 1; dy++)
        {
            for (var dx = -1; dx <= 1; dx++)
            {
                if (dx == 0 && dy == 0) continue;

                var nx = x + dx;
                var ny = y + dy;
                if (nx < 0 || ny < 0 || nx >= width || ny >= height) continue;
                if (blackened[ny * width + nx]) return true;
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
