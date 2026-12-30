using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Headless;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Sanet.MakaMek.Assets.Models.Units;
using Sanet.MakaMek.Assets.Services;
using Sanet.MakaMek.Avalonia.Services;
using Shouldly;

namespace MakaMek.Avalonia.AppTests.Services;

public class UnitSpriteServiceDamageTests
{
    private const string Model = "AS7-D";

    [Fact]
    public Task GetMaskedSpriteSet_BlackensDestroyedLimb_InStaticAndAnimatedFrames() =>
        HarnessSession.Run(async () =>
        {
            var sourcePng = CreatePng([unchecked((int)0xFFFFFFFF), unchecked((int)0xFFFFFFFF)]);
            var maskPng = CreatePng([unchecked((int)0xFF0A0000), unchecked((int)0xFF220000)]);
            var palette = new Dictionary<string, int>
            {
                ["LeftArm"] = 10,
                ["CenterTorso"] = 34
            };
            var caching = Substitute.For<IUnitCachingService>();
            caching.GetUnitAnimation(Model).Returns(Task.FromResult<UnitAnimationData?>(
                new UnitAnimationData(sourcePng, new UnitSpriteSheet
                {
                    CellWidth = 2,
                    CellHeight = 1,
                    Padding = 0,
                    Animations = new Dictionary<string, UnitSpriteAnimation>
                    {
                        ["Walk"] = new()
                        {
                            Row = 0,
                            Frames = 1,
                            Loop = true,
                            Fps = 1,
                            DistancePerCycle = 1
                        }
                    }
                })));
            caching.GetUnitPartMasks(Model).Returns(Task.FromResult<UnitPartMaskData?>(
                new UnitPartMaskData(maskPng, new UnitPartMaskSheet
                {
                    CellWidth = 2,
                    CellHeight = 1,
                    Padding = 0,
                    Animations = new Dictionary<string, UnitPartMaskAnimation>
                    {
                        ["Walk"] = new() { Row = 0, Frames = 1 }
                    },
                    Static = new UnitPartMaskCell { Width = 2, Height = 1 }
                }, palette)));
            caching.GetUnitPronePartMasks(Model).Returns(Task.FromResult<UnitPartMaskData?>(null));
            caching.GetUnitImage(Model).Returns(Task.FromResult<byte[]?>(sourcePng));
            caching.GetUnitProneImage(Model).Returns(Task.FromResult<byte[]?>(null));

            var spriteService = new UnitSpriteService(caching, NullLogger<UnitSpriteService>.Instance);
            try
            {
                var pristine = await spriteService.GetSpriteSet(Model);
                var masked = spriteService.GetMaskedSpriteSet(Model, signature: 1, blackenedPartIds: [10]);

                pristine.ShouldNotBeNull();
                masked.ShouldNotBeNull();
                masked.Atlas.ShouldBeSameAs(pristine.Atlas);
                masked.StaticImage.ShouldBeSameAs(pristine.StaticImage);
                masked.AtlasOverlay.ShouldNotBeNull();
                masked.StaticOverlay.ShouldNotBeNull();
                masked.Clips["Walk"].Frames.ShouldBeSameAs(pristine.Clips["Walk"].Frames);
                masked.OverlayFrames.ShouldNotBeNull()["Walk"].Count.ShouldBe(1);

                ReadPixels(masked.StaticOverlay!)[0].ShouldBe(unchecked((int)0xFF000000));
                ReadPixels(masked.StaticOverlay!)[1].ShouldBe(0);
                ReadPixels(masked.AtlasOverlay!)[0].ShouldBe(unchecked((int)0xFF000000));
                ReadPixels(masked.AtlasOverlay!)[1].ShouldBe(0);
            }
            finally
            {
                spriteService.ClearCache();
            }
        });

    private static byte[] CreatePng(int[] pixels)
    {
        using var bitmap = new WriteableBitmap(
            new PixelSize(pixels.Length, 1),
            new Vector(96, 96),
            PixelFormat.Bgra8888,
            AlphaFormat.Premul);
        using (var buffer = bitmap.Lock())
        {
            for (var index = 0; index < pixels.Length; index++)
            {
                Marshal.WriteInt32(buffer.Address + index * 4, pixels[index]);
            }
        }

        using var stream = new MemoryStream();
        bitmap.Save(stream, PngBitmapEncoderOptions.Default);
        return stream.ToArray();
    }

    private static int[] ReadPixels(Bitmap bitmap)
    {
        var size = bitmap.PixelSize;
        var bytes = new byte[size.Width * size.Height * 4];
        var handle = GCHandle.Alloc(bytes, GCHandleType.Pinned);
        try
        {
            bitmap.CopyPixels(
                new PixelRect(0, 0, size.Width, size.Height),
                handle.AddrOfPinnedObject(),
                bytes.Length,
                size.Width * 4);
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
