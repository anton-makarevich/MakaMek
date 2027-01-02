using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Sanet.MakaMek.Assets.Models.Units;
using Sanet.MakaMek.Assets.Services;
using Sanet.MakaMek.Avalonia.Services;
using Sanet.MakaMek.Services;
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
            var spriteService = CreateService(sourcePng, maskPng, hasMasks: true);
            try
            {
                var pristine = await spriteService.GetSpriteSet(Model);
                var masked = spriteService.GetMaskedSpriteSet(
                    Model,
                    new UnitDamageMaskKey([10], new Dictionary<int, double>()),
                    [10],
                    new Dictionary<int, double>());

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

    [Fact]
    public Task GetMaskedSpriteSet_DamagesSurvivingLocation_WithPartialAlpha_InStaticAndAnimatedFrames() =>
        HarnessSession.Run(async () =>
        {
            var sourcePng = CreatePng([unchecked((int)0xFFFFFFFF), unchecked((int)0xFFFFFFFF)]);
            var maskPng = CreatePng([unchecked((int)0xFF0A0000), unchecked((int)0xFF220000)]);
            var spriteService = CreateService(sourcePng, maskPng, hasMasks: true);
            try
            {
                await spriteService.GetSpriteSet(Model);
                var masked = spriteService.GetMaskedSpriteSet(
                    Model,
                    CreateKey((34, 0.5)),
                    [],
                    new Dictionary<int, double> { [34] = 0.5 });

                masked.ShouldNotBeNull();
                masked.StaticOverlay.ShouldNotBeNull();
                masked.AtlasOverlay.ShouldNotBeNull();
                var expectedAlpha = (int)Math.Round(255 * 0.65 * 0.5);
                ReadPixels(masked.StaticOverlay!)[0].ShouldBe(0);
                ((ReadPixels(masked.StaticOverlay!)[1] >> 24) & 0xFF).ShouldBe(expectedAlpha);
                ReadPixels(masked.AtlasOverlay!)[0].ShouldBe(0);
                ((ReadPixels(masked.AtlasOverlay!)[1] >> 24) & 0xFF).ShouldBe(expectedAlpha);
                masked.OverlayFrames.ShouldNotBeNull()["Walk"].ShouldHaveSingleItem()
                    .SourceRect.ShouldBe(UnitSpriteService.GetFrameRect(0, 2, 1, 0, 0));
            }
            finally
            {
                spriteService.ClearCache();
            }
        });

    [Fact]
    public Task GetMaskedSpriteSet_CacheSeparatesDifferentDamageStates() =>
        HarnessSession.Run(async () =>
        {
            var sourcePng = CreatePng([unchecked((int)0xFFFFFFFF), unchecked((int)0xFFFFFFFF)]);
            var maskPng = CreatePng([unchecked((int)0xFF0A0000), unchecked((int)0xFF220000)]);
            var spriteService = CreateService(sourcePng, maskPng, hasMasks: true);
            try
            {
                await spriteService.GetSpriteSet(Model);
                var light = spriteService.GetMaskedSpriteSet(
                    Model,
                    CreateKey((34, 0.25)),
                    [],
                    new Dictionary<int, double> { [34] = 0.25 });
                var heavy = spriteService.GetMaskedSpriteSet(
                    Model,
                    CreateKey((34, 0.75)),
                    [],
                    new Dictionary<int, double> { [34] = 0.75 });
                var lightAgain = spriteService.GetMaskedSpriteSet(
                    Model,
                    CreateKey((34, 0.25)),
                    [],
                    new Dictionary<int, double> { [34] = 0.25 });

                light.ShouldNotBeNull();
                heavy.ShouldNotBeNull();
                light.ShouldNotBeSameAs(heavy);
                lightAgain.ShouldBeSameAs(light);
                var lightAlpha = (ReadPixels(light.StaticOverlay!)[1] >> 24) & 0xFF;
                var heavyAlpha = (ReadPixels(heavy.StaticOverlay!)[1] >> 24) & 0xFF;
                lightAlpha.ShouldBeGreaterThan(0);
                heavyAlpha.ShouldBeGreaterThan(lightAlpha);
            }
            finally
            {
                spriteService.ClearCache();
            }
        });

    [Fact]
    public Task GetMaskedSpriteSet_KeepsLeasedOverlayAlive_AndEvictsItAfterRelease() =>
        HarnessSession.Run(async () =>
        {
            var sourcePng = CreatePng([unchecked((int)0xFFFFFFFF), unchecked((int)0xFFFFFFFF)]);
            var maskPng = CreatePng([unchecked((int)0xFF0A0000), unchecked((int)0xFF220000)]);
            var spriteService = CreateService(sourcePng, maskPng, hasMasks: true);
            try
            {
                await spriteService.GetSpriteSet(Model);
                var kept = spriteService.GetMaskedSpriteSet(
                    Model,
                    CreateKey((34, 0.95)),
                    [],
                    new Dictionary<int, double> { [34] = 0.95 });
                kept.ShouldNotBeNull();
                var keptOverlay = kept.StaticOverlay.ShouldNotBeNull();

                var transientSets = new List<UnitSpriteSet?>();
                for (var index = 0; index < 70; index++)
                {
                    var damage = 0.01 + index * 0.01;
                    transientSets.Add(spriteService.GetMaskedSpriteSet(
                        Model,
                        CreateKey((34, damage)),
                        [],
                        new Dictionary<int, double> { [34] = damage }));
                }

                ReadPixels(keptOverlay)[1].ShouldNotBe(0,
                    "a leased overlay must stay intact while the cache exceeds its cap");
                foreach (var set in transientSets)
                {
                    spriteService.ReleaseMaskedSpriteSet(set);
                }

                var keptAgain = spriteService.GetMaskedSpriteSet(
                    Model,
                    CreateKey((34, 0.95)),
                    [],
                    new Dictionary<int, double> { [34] = 0.95 });
                keptAgain.ShouldBeSameAs(kept, "a leased entry is not evicted while its owner holds it");
                spriteService.ReleaseMaskedSpriteSet(keptAgain);
                spriteService.ReleaseMaskedSpriteSet(kept);

                for (var index = 0; index < 70; index++)
                {
                    var replacement = spriteService.GetMaskedSpriteSet(
                        Model,
                        CreateKey((34, 2.0 + index * 0.01)),
                        [],
                        new Dictionary<int, double> { [34] = 2.0 + index * 0.01 });
                    spriteService.ReleaseMaskedSpriteSet(replacement);
                }

                var recomposed = spriteService.GetMaskedSpriteSet(
                    Model,
                    CreateKey((34, 0.95)),
                    [],
                    new Dictionary<int, double> { [34] = 0.95 });
                recomposed.ShouldNotBeNull();
                recomposed.ShouldNotBeSameAs(kept,
                    "the released least-recently-used entry is evicted and recomposed on the next request");
                spriteService.ReleaseMaskedSpriteSet(recomposed);
            }
            finally
            {
                spriteService.ClearCache();
            }
        });

    [Fact]
    public Task GetMaskedSpriteSet_ReturnsPristine_WhenThePackageHasNoTopDownMask() =>
        HarnessSession.Run(async () =>
        {
            var sourcePng = CreatePng([unchecked((int)0xFFFFFFFF), unchecked((int)0xFFFFFFFF)]);
            var spriteService = CreateService(sourcePng, sourcePng, hasMasks: false);
            try
            {
                var pristine = await spriteService.GetSpriteSet(Model);
                var masked = spriteService.GetMaskedSpriteSet(
                    Model,
                    CreateKey((34, 0.5)),
                    [],
                    new Dictionary<int, double> { [34] = 0.5 });

                pristine.ShouldNotBeNull();
                masked.ShouldBeSameAs(pristine);
                masked.StaticOverlay.ShouldBeNull();
                masked.AtlasOverlay.ShouldBeNull();
            }
            finally
            {
                spriteService.ClearCache();
            }
        });

    [Fact]
    public Task GetMaskedSpriteSet_ReturnsPristine_ForAnEmptyDamageKey() =>
        HarnessSession.Run(async () =>
        {
            var sourcePng = CreatePng([unchecked((int)0xFFFFFFFF), unchecked((int)0xFFFFFFFF)]);
            var maskPng = CreatePng([unchecked((int)0xFF0A0000), unchecked((int)0xFF220000)]);
            var spriteService = CreateService(sourcePng, maskPng, hasMasks: true);
            try
            {
                var pristine = await spriteService.GetSpriteSet(Model);
                var masked = spriteService.GetMaskedSpriteSet(
                    Model,
                    default,
                    [],
                    new Dictionary<int, double>());

                pristine.ShouldNotBeNull();
                masked.ShouldBeSameAs(pristine);
            }
            finally
            {
                spriteService.ClearCache();
            }
        });

    private static UnitSpriteService CreateService(byte[] sourcePng, byte[] maskPng, bool hasMasks)
    {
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
            hasMasks
                ? new UnitPartMaskData(maskPng, new UnitPartMaskSheet
                {
                    CellWidth = 2,
                    CellHeight = 1,
                    Padding = 0,
                    Animations = new Dictionary<string, UnitPartMaskAnimation>
                    {
                        ["Walk"] = new() { Row = 0, Frames = 1 }
                    },
                    Static = new UnitPartMaskCell { Width = 2, Height = 1 }
                }, new Dictionary<string, int>
                {
                    ["LeftArm"] = 10,
                    ["CenterTorso"] = 34
                })
                : null));
        caching.GetUnitPronePartMasks(Model).Returns(Task.FromResult<UnitPartMaskData?>(null));
        caching.GetUnitImage(Model).Returns(Task.FromResult<byte[]?>(sourcePng));
        caching.GetUnitProneImage(Model).Returns(Task.FromResult<byte[]?>(null));
        return new UnitSpriteService(caching, NullLogger<UnitSpriteService>.Instance);
    }

    private static UnitDamageMaskKey CreateKey(params (int PartId, double Damage)[] damage) =>
        new([], damage.ToDictionary(pair => pair.PartId, pair => pair.Damage));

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
