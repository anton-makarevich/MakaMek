using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using MakaMek.Avalonia.AppTests;
using Sanet.MakaMek.Avalonia.Services;
using Shouldly;

namespace MakaMek.Avalonia.AppTests.Services;

public class UnitPartMaskComposerTests
{
    [Fact]
    public Task ComposeOverlay_DarkensLocationsProgressivelyUpToMaxOverlay() => HarnessSession.Run(async () =>
    {
        using var source = CreateOpaqueSource(2, 1);
        using var mask = CreateMask([10, 20], width: 2, height: 1);

        using var overlay = UnitPartMaskComposer.ComposeOverlay(
            source,
            FullRect(source),
            mask,
            FullRect(mask),
            [],
            new Dictionary<int, double> { [10] = 0.5, [20] = 1.0 });

        overlay.ShouldNotBeNull();
        var pixels = ReadPixels(overlay);
        pixels[0].ShouldBe(0x53000000, "half damage uses half of the 65% black overlay");
        pixels[1].ShouldBe(unchecked((int)0xA6000000), "full damage uses 65% black");
    });

    [Fact]
    public Task ComposeOverlay_ClipsOverlayToTheSourceSilhouette() => HarnessSession.Run(async () =>
    {
        using var source = CreateBitmap(2, 1,
            [0x00000000, unchecked((int)0x80808080)]);
        using var mask = CreateMask([10, 10], width: 2, height: 1);

        using var overlay = UnitPartMaskComposer.ComposeOverlay(
            source,
            FullRect(source),
            mask,
            FullRect(mask),
            [],
            new Dictionary<int, double> { [10] = 1.0 });

        overlay.ShouldNotBeNull();
        var pixels = ReadPixels(overlay);
        pixels[0].ShouldBe(0, "a transparent source pixel has nothing to darken");
        pixels[1].ShouldBe(unchecked((int)0x53000000),
            "a semi-transparent pixel scales the overlay alpha by its source alpha");
    });

    [Fact]
    public Task ComposeOverlay_BlackensDestroyedLimb_AndPreservesNeighbouringLocation() =>
        HarnessSession.Run(async () =>
        {
            using var source = CreateOpaqueSource(2, 1);
            using var mask = CreateMask([10, 20], width: 2, height: 1);

            using var overlay = UnitPartMaskComposer.ComposeOverlay(
                source,
                FullRect(source),
                mask,
                FullRect(mask),
                blackenedPartIds: [10],
                new Dictionary<int, double> { [20] = 1.0 });

            overlay.ShouldNotBeNull();
            var pixels = ReadPixels(overlay);
            pixels[0].ShouldBe(unchecked((int)0xFF000000),
                "the destroyed limb is completely black");
            pixels[1].ShouldBe(unchecked((int)0xA6000000),
                "the neighbouring location keeps its partial damage darkening");
        });

    [Fact]
    public Task ComposeOverlay_BlackensLimb_ScaledBySourceAlpha() => HarnessSession.Run(async () =>
    {
        using var source = CreateBitmap(1, 1, [unchecked((int)0x80FFFFFF)]);
        using var mask = CreateMask([10], width: 1, height: 1);

        using var overlay = UnitPartMaskComposer.ComposeOverlay(
            source,
            FullRect(source),
            mask,
            FullRect(mask),
            blackenedPartIds: [10],
            new Dictionary<int, double>());

        overlay.ShouldNotBeNull();
        ReadPixels(overlay)[0].ShouldBe(unchecked((int)0x80000000),
            "a blackened silhouette edge keeps the source alpha");
    });

    [Fact]
    public Task ComposeOverlay_DilatesBlackeningIntoBackground_OnlyInsideSilhouette() =>
        HarnessSession.Run(async () =>
        {
            using var source = CreateOpaqueSource(3, 1);
            using var mask = CreateMask([10, 0, 20], width: 3, height: 1);

            using var overlay = UnitPartMaskComposer.ComposeOverlay(
                source,
                FullRect(source),
                mask,
                FullRect(mask),
                blackenedPartIds: [10],
                new Dictionary<int, double>());

            overlay.ShouldNotBeNull();
            var pixels = ReadPixels(overlay);
            pixels[0].ShouldBe(unchecked((int)0xFF000000), "the destroyed location is black");
            pixels[1].ShouldBe(unchecked((int)0xFF000000),
                "background next to a blackened pixel is blacked out");
            pixels[2].ShouldBe(0, "an adjacent surviving location is preserved");
        });

    [Fact]
    public Task ComposeOverlay_DoesNotGrowBlackeningIntoTransparentBackground() =>
        HarnessSession.Run(async () =>
        {
            using var source = CreateBitmap(3, 1,
                [unchecked((int)0xFFFFFFFF), 0, unchecked((int)0xFFFFFFFF)]);
            using var mask = CreateMask([10, 0, 20], width: 3, height: 1);

            using var overlay = UnitPartMaskComposer.ComposeOverlay(
                source,
                FullRect(source),
                mask,
                FullRect(mask),
                blackenedPartIds: [10],
                new Dictionary<int, double>());

            overlay.ShouldNotBeNull();
            var pixels = ReadPixels(overlay);
            pixels[0].ShouldBe(unchecked((int)0xFF000000));
            pixels[1].ShouldBe(0, "transparent background keeps no halo");
            pixels[2].ShouldBe(0);
        });

    [Fact]
    public Task ComposeOverlay_BlackenedLimbWinsOverDamageEntry() => HarnessSession.Run(async () =>
    {
        using var source = CreateOpaqueSource(1, 1);
        using var mask = CreateMask([10], width: 1, height: 1);

        using var overlay = UnitPartMaskComposer.ComposeOverlay(
            source,
            FullRect(source),
            mask,
            FullRect(mask),
            blackenedPartIds: [10],
            new Dictionary<int, double> { [10] = 0.5 });

        overlay.ShouldNotBeNull();
        ReadPixels(overlay)[0].ShouldBe(unchecked((int)0xFF000000));
    });

    [Fact]
    public Task ComposeOverlay_IgnoresUnmappedMaskIds() => HarnessSession.Run(async () =>
    {
        using var source = CreateOpaqueSource(1, 1);
        using var mask = CreateMask([99], width: 1, height: 1);

        var overlay = UnitPartMaskComposer.ComposeOverlay(
            source,
            FullRect(source),
            mask,
            FullRect(mask),
            blackenedPartIds: [10],
            new Dictionary<int, double> { [10] = 1.0 });

        overlay.ShouldBeNull();
    });

    [Fact]
    public Task ComposeOverlay_ReturnsNull_WhenRectsAreInvalidOrMismatchedOrNoEffects() =>
        HarnessSession.Run(() =>
        {
            using var source = CreateOpaqueSource(2, 1);
            using var mask = CreateMask([10, 10], width: 2, height: 1);
            var damage = new Dictionary<int, double> { [10] = 1.0 };

            UnitPartMaskComposer.ComposeOverlay(
                source, FullRect(source), mask, new PixelRect(0, 0, 1, 1), [], damage).ShouldBeNull();
            UnitPartMaskComposer.ComposeOverlay(
                source, new PixelRect(1, 0, 2, 1), mask, FullRect(mask), [], damage).ShouldBeNull();
            UnitPartMaskComposer.ComposeOverlay(
                source, FullRect(source), mask, FullRect(mask), [], new Dictionary<int, double>()).ShouldBeNull();
            return Task.CompletedTask;
        });

    private static PixelRect FullRect(Bitmap bitmap) =>
        new(0, 0, bitmap.PixelSize.Width, bitmap.PixelSize.Height);

    private static Bitmap CreateOpaqueSource(int width, int height)
    {
        var pixels = new int[width * height];
        Array.Fill(pixels, unchecked((int)0xFFFFFFFF));
        return CreateBitmap(width, height, pixels);
    }

    private static Bitmap CreateMask(int[] ids, int width, int height)
    {
        var pixels = new int[width * height];
        for (var index = 0; index < ids.Length; index++)
        {
            pixels[index] = unchecked((int)(0xFF000000 | (uint)(ids[index] << 16)));
        }

        return CreateBitmap(width, height, pixels);
    }

    private static Bitmap CreateBitmap(int width, int height, int[] pixels)
    {
        var bitmap = new WriteableBitmap(
            new PixelSize(width, height),
            new Vector(96, 96),
            PixelFormat.Bgra8888,
            AlphaFormat.Premul);
        using var buffer = bitmap.Lock();
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                Marshal.WriteInt32(
                    buffer.Address + y * buffer.RowBytes + x * 4,
                    pixels[y * width + x]);
            }
        }

        return bitmap;
    }

    private static int[] ReadPixels(Bitmap bitmap)
    {
        var size = bitmap.PixelSize;
        var stride = size.Width * 4;
        var bytes = new byte[stride * size.Height];
        var handle = GCHandle.Alloc(bytes, GCHandleType.Pinned);
        try
        {
            bitmap.CopyPixels(new PixelRect(0, 0, size.Width, size.Height),
                handle.AddrOfPinnedObject(), bytes.Length, stride);
        }
        finally
        {
            handle.Free();
        }

        var pixels = new int[size.Width * size.Height];
        Buffer.BlockCopy(bytes, 0, pixels, 0, bytes.Length);
        return pixels;
    }

}
