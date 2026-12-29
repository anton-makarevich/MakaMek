using Avalonia.Headless;
using Avalonia.Media.Imaging;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Sanet.MakaMek.Assets.Models.Units;
using Sanet.MakaMek.Assets.Services;
using Sanet.MakaMek.Avalonia.Services;
using Shouldly;

namespace MakaMek.Avalonia.Tests.Services;

/// <summary>
/// The preview is an optional extra on top of the static image: a package without one (or with a
/// broken one) must leave today's <c>unit.png</c> path untouched.
/// </summary>
public class CachedImageServiceTests
{
    private const string Model = "AS7-D";

    private const string PngBase64 =
        "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mP8z8BQDwAEhQGAhKmMIQAAAABJRU5ErkJggg==";

    private const string LargerPngBase64 =
        "iVBORw0KGgoAAAANSUhEUgAAAQAAAABACAYAAAD1Xam+AAAA4UlEQVR4nO3UgQnAMADDsBR2eD/fYG9YguQEn+2+Z5uZLbfnfyBJACBMACBMACBMACBMACBMACBMACBMACBMACBMACBMACBMACBMACBMACBMACBMACBMACBMACBMACBMACBMACBMACBMACBMACBMACBMACBMACBMACBMACBMACBMACBMACBMACBMACBMACBMACBMACBMACBMACBMACBMACBMACBMACBMACBMACBMACBMACBMACBMACBMACDsA3ELA7uBKX0+AAAAAElFTkSuQmCC";

    private static readonly Dictionary<string, int> Palette = new()
    {
        ["LeftArm"] = 102,
        ["RightArm"] = 119,
        ["LeftLeg"] = 153,
        ["RightLeg"] = 170
    };

    private static byte[] PngBytes() => Convert.FromBase64String(PngBase64);

    private static byte[] LargerPngBytes() => Convert.FromBase64String(LargerPngBase64);

    private static UnitPartMaskData ValidMask(byte[]? atlas = null) => new(
        atlas ?? PngBytes(),
        new UnitPartMaskSheet
        {
            CellWidth = 1,
            CellHeight = 1,
            Static = new UnitPartMaskCell { Width = 1, Height = 1 }
        },
        Palette);

    private static UnitPreviewSheet DefaultSheet() => new()
    {
        Version = 1,
        Canvas = new UnitPreviewCanvas { Width = 128, Height = 128 },
        UnitRect = new UnitPreviewRect { X = 23, Y = 12, Width = 82, Height = 108 },
        Pivot = new UnitPreviewPoint { X = 64, Y = 120 },
        ColorSpace = "luminance"
    };

    [Fact]
    public Task GetUnitPreview_ReturnsNull_WhenThePackageHasNoPreview() => DispatchAsync(async () =>
    {
        var cache = Substitute.For<IUnitCachingService>();
        cache.GetUnitPreview(Model).Returns(Task.FromResult<UnitPreviewData?>(null));
        var sut = new CachedImageService(cache, NullLogger<CachedImageService>.Instance);

        var result = await sut.GetUnitPreview(Model);

        result.ShouldBeNull();
    });

    [Fact]
    public Task GetUnitPreview_ReturnsTheBitmapAndMeasuredRect() => DispatchAsync(async () =>
    {
        var cache = Substitute.For<IUnitCachingService>();
        cache.GetUnitPreview(Model)
            .Returns(Task.FromResult<UnitPreviewData?>(new UnitPreviewData(PngBytes(), DefaultSheet())));
        var sut = new CachedImageService(cache, NullLogger<CachedImageService>.Instance);

        var result = await sut.GetUnitPreview(Model);

        result.ShouldNotBeNull();
        result.Image.ShouldBeOfType<Bitmap>();
        result.Metadata.CanvasWidth.ShouldBe(128);
        result.Metadata.UnitX.ShouldBe(23);
        result.Metadata.UnitWidth.ShouldBe(82);
        result.Metadata.PivotY.ShouldBe(120);
    });

    [Fact]
    public Task GetUnitPreview_FallsBackToTheFullCanvas_WhenTheSheetIsUnusable() => DispatchAsync(async () =>
    {
        var cache = Substitute.For<IUnitCachingService>();
        cache.GetUnitPreview(Model)
            .Returns(Task.FromResult<UnitPreviewData?>(new UnitPreviewData(PngBytes())));
        var sut = new CachedImageService(cache, NullLogger<CachedImageService>.Instance);

        var result = await sut.GetUnitPreview(Model);

        result.ShouldNotBeNull();
        result.Metadata.CanvasWidth.ShouldBe(1);
        result.Metadata.CanvasHeight.ShouldBe(1);
        result.Metadata.UnitX.ShouldBe(0);
        result.Metadata.UnitWidth.ShouldBe(1);
    });

    [Fact]
    public Task GetUnitPreview_FallsBackToTheUnitRect_WhenTheSheetHasNoPivot() => DispatchAsync(async () =>
    {
        var cache = Substitute.For<IUnitCachingService>();
        var sheet = new UnitPreviewSheet
        {
            Canvas = new UnitPreviewCanvas { Width = 200, Height = 100 },
            UnitRect = new UnitPreviewRect { X = 10, Y = 5, Width = 150, Height = 80 }
        };
        cache.GetUnitPreview(Model)
            .Returns(Task.FromResult<UnitPreviewData?>(new UnitPreviewData(PngBytes(), sheet)));
        var sut = new CachedImageService(cache, NullLogger<CachedImageService>.Instance);

        var result = await sut.GetUnitPreview(Model);

        result.ShouldNotBeNull();
        // Horizontal centre of the canvas and the bottom edge of the unit rect.
        result.Metadata.PivotX.ShouldBe(100);
        result.Metadata.PivotY.ShouldBe(85);
    });

    [Fact]
    public Task GetUnitPreview_ReturnsNull_WhenThePreviewLookupFails() => DispatchAsync(async () =>
    {
        var cache = Substitute.For<IUnitCachingService>();
        cache.GetUnitPreview(Model)
            .Returns<Task<UnitPreviewData?>>(_ => throw new InvalidOperationException("cache failed"));
        var sut = new CachedImageService(cache, NullLogger<CachedImageService>.Instance);

        var result = await sut.GetUnitPreview(Model);

        result.ShouldBeNull("a broken preview must fall back to unit.png instead of failing the card");
    });

    [Fact]
    public Task GetUnitProneImage_ReturnsNull_WhenThePackageHasNoImage() => DispatchAsync(async () =>
    {
        var cache = Substitute.For<IUnitCachingService>();
        cache.GetUnitProneImage(Model).Returns(Task.FromResult<byte[]?>(null));
        var sut = new CachedImageService(cache, NullLogger<CachedImageService>.Instance);

        var result = await sut.GetUnitProneImage(Model);

        result.ShouldBeNull();
    });

    [Fact]
    public Task GetUnitProneImage_ReturnsTheBitmap_WhenThePackageHasOne() => DispatchAsync(async () =>
    {
        var cache = Substitute.For<IUnitCachingService>();
        cache.GetUnitProneImage(Model).Returns(Task.FromResult<byte[]?>(PngBytes()));
        var sut = new CachedImageService(cache, NullLogger<CachedImageService>.Instance);

        var result = await sut.GetUnitProneImage(Model);

        result.ShouldNotBeNull();
        result.PixelSize.Width.ShouldBe(1);
    });

    [Fact]
    public Task GetUnitPreviewPartMasks_ReturnsTheMaskAndPalette_WhenGeometryMatches() => DispatchAsync(async () =>
    {
        var cache = Substitute.For<IUnitCachingService>();
        cache.GetUnitPreview(Model)
            .Returns(Task.FromResult<UnitPreviewData?>(new UnitPreviewData(PngBytes())));
        cache.GetUnitPreviewPartMasks(Model)
            .Returns(Task.FromResult<UnitPartMaskData?>(ValidMask()));
        var sut = new CachedImageService(cache, NullLogger<CachedImageService>.Instance);

        var result = await sut.GetUnitPreviewPartMasks(Model);

        result.ShouldNotBeNull();
        result.Image.PixelSize.Width.ShouldBe(1);
        result.Image.PixelSize.Height.ShouldBe(1);
        result.Palette.ShouldBeSameAs(Palette);
    });

    [Fact]
    public Task GetUnitPreviewPartMasks_ReturnsNull_WhenThePackageHasNoMask() => DispatchAsync(async () =>
    {
        var cache = Substitute.For<IUnitCachingService>();
        cache.GetUnitPreview(Model)
            .Returns(Task.FromResult<UnitPreviewData?>(new UnitPreviewData(PngBytes())));
        cache.GetUnitPreviewPartMasks(Model).Returns(Task.FromResult<UnitPartMaskData?>(null));
        var sut = new CachedImageService(cache, NullLogger<CachedImageService>.Instance);

        (await sut.GetUnitPreviewPartMasks(Model)).ShouldBeNull();
    });

    [Fact]
    public Task GetUnitPreviewPartMasks_ReturnsNull_WhenThePackageHasNoPreview() => DispatchAsync(async () =>
    {
        var cache = Substitute.For<IUnitCachingService>();
        cache.GetUnitPreview(Model).Returns(Task.FromResult<UnitPreviewData?>(null));
        cache.GetUnitPreviewPartMasks(Model).Returns(Task.FromResult<UnitPartMaskData?>(ValidMask()));
        var sut = new CachedImageService(cache, NullLogger<CachedImageService>.Instance);

        (await sut.GetUnitPreviewPartMasks(Model)).ShouldBeNull();
    });

    [Fact]
    public Task GetUnitPreviewPartMasks_ReturnsNull_WhenMaskGeometryDoesNotMatchThePreview() => DispatchAsync(async () =>
    {
        var cache = Substitute.For<IUnitCachingService>();
        cache.GetUnitPreview(Model)
            .Returns(Task.FromResult<UnitPreviewData?>(new UnitPreviewData(PngBytes())));
        cache.GetUnitPreviewPartMasks(Model).Returns(Task.FromResult<UnitPartMaskData?>(ValidMask(LargerPngBytes())));
        var sut = new CachedImageService(cache, NullLogger<CachedImageService>.Instance);

        (await sut.GetUnitPreviewPartMasks(Model)).ShouldBeNull(
            "a mismatched mask must not be applied to differently framed art");
    });

    [Fact]
    public Task GetUnitPreviewPartMasks_ReturnsNull_WhenTheMaskSheetGeometryIsUnusable() => DispatchAsync(async () =>
    {
        var cache = Substitute.For<IUnitCachingService>();
        cache.GetUnitPreview(Model)
            .Returns(Task.FromResult<UnitPreviewData?>(new UnitPreviewData(PngBytes())));
        cache.GetUnitPreviewPartMasks(Model).Returns(Task.FromResult<UnitPartMaskData?>(new UnitPartMaskData(
            PngBytes(),
            new UnitPartMaskSheet { CellWidth = 1, CellHeight = 1 },
            Palette)));
        var sut = new CachedImageService(cache, NullLogger<CachedImageService>.Instance);

        (await sut.GetUnitPreviewPartMasks(Model)).ShouldBeNull();
    });

    [Fact]
    public Task GetUnitPreviewPartMasks_ReturnsNull_WhenTheMaskBytesAreCorrupt() => DispatchAsync(async () =>
    {
        var cache = Substitute.For<IUnitCachingService>();
        cache.GetUnitPreview(Model)
            .Returns(Task.FromResult<UnitPreviewData?>(new UnitPreviewData(PngBytes())));
        cache.GetUnitPreviewPartMasks(Model)
            .Returns(Task.FromResult<UnitPartMaskData?>(ValidMask([1, 2, 3, 4])));
        var sut = new CachedImageService(cache, NullLogger<CachedImageService>.Instance);

        (await sut.GetUnitPreviewPartMasks(Model)).ShouldBeNull();
    });

    [Fact]
    public Task GetUnitPreviewPartMasks_ReturnsNull_WhenTheLookupFails() => DispatchAsync(async () =>
    {
        var cache = Substitute.For<IUnitCachingService>();
        cache.GetUnitPreview(Model)
            .Returns(Task.FromResult<UnitPreviewData?>(new UnitPreviewData(PngBytes())));
        cache.GetUnitPreviewPartMasks(Model)
            .Returns<Task<UnitPartMaskData?>>(_ => throw new InvalidOperationException("cache failed"));
        var sut = new CachedImageService(cache, NullLogger<CachedImageService>.Instance);

        (await sut.GetUnitPreviewPartMasks(Model)).ShouldBeNull();
    });

    private static Task DispatchAsync(Func<Task> action) =>
        HeadlessUnitTestSession.GetOrStartForAssembly(typeof(CachedImageServiceTests).Assembly)
            .Dispatch(async () =>
            {
                await action();
                return true;
            }, CancellationToken.None);
}
