using System;
using System.Threading;
using Avalonia.Headless;
using Avalonia.Media.Imaging;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Sanet.MakaMek.Assets.Models.Units;
using Sanet.MakaMek.Assets.Services;
using Sanet.MakaMek.Avalonia.Services;
using Sanet.MakaMek.Services.Models.UnitPreviews;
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

    private static byte[] PngBytes() => Convert.FromBase64String(PngBase64);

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

    private static Task DispatchAsync(Func<Task> action) =>
        HeadlessUnitTestSession.GetOrStartForAssembly(typeof(CachedImageServiceTests).Assembly)
            .Dispatch(async () =>
            {
                await action();
                return true;
            }, CancellationToken.None);
}
