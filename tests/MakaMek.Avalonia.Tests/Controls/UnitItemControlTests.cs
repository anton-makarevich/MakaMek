using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Threading;
using NSubstitute;
using Sanet.MakaMek.Avalonia.Controls;
using Sanet.MakaMek.Core.Data.Units;
using Sanet.MakaMek.Core.Models.Units;
using Sanet.MakaMek.Presentation.Models.Assets;
using Sanet.MakaMek.Presentation.ViewModels.Wrappers;
using Sanet.MakaMek.Services;
using Sanet.MakaMek.Services.Models.UnitPreviews;
using Shouldly;

namespace MakaMek.Avalonia.Tests.Controls;

/// <summary>
/// The card takes its image service from a declared property, so it can be exercised with a
/// substitute instead of the live app. These cover the binding order, the failure modes and the
/// stale-result rule.
/// </summary>
public class UnitItemControlTests
{
    private const string Model = "AS7-D";
    private const string OtherModel = "AWS-8Q";

    private const string PngBase64 =
        "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mP8z8BQDwAEhQGAhKmMIQAAAABJRU5ErkJggg==";

    [Fact]
    public Task DataContextFirst_ThenService_RequestsTheUpperCasedModel() => Dispatch(() =>
    {
        var bitmap = CreateBitmap();
        var service = Substitute.For<IImageService<Bitmap>>();
        service.GetImage("units/mechs", Model).Returns(Task.FromResult<Bitmap?>(bitmap));

        var control = new UnitItemControl { DataContext = CreateUnit(Model) };
        control.ImageService = service;

        SourceOf(control).ShouldBeSameAs(bitmap);
        service.Received(1).GetImage("units/mechs", Model);
    });

    [Fact]
    public Task ServiceFirst_ThenDataContext_RequestsTheUpperCasedModel() => Dispatch(() =>
    {
        var bitmap = CreateBitmap();
        var service = Substitute.For<IImageService<Bitmap>>();
        service.GetImage("units/mechs", Model).Returns(Task.FromResult<Bitmap?>(bitmap));

        var control = new UnitItemControl { ImageService = service };
        control.DataContext = CreateUnit(Model);

        SourceOf(control).ShouldBeSameAs(bitmap);
        service.Received(1).GetImage("units/mechs", Model);
    });

    [Fact]
    public Task NonBitmapImageService_IsRejected() => Dispatch(() =>
    {
        var control = new UnitItemControl { DataContext = CreateUnit(Model) };

        Should.Throw<InvalidOperationException>(() => control.ImageService = Substitute.For<IImageService>())
            .Message.ShouldContain(nameof(UnitItemControl));
    });

    [Fact]
    public async Task ResultArrivingAfterTheCardChangedHands_IsDiscarded() => DispatchAsync(async () =>
    {
        var firstImage = CreateBitmap();
        var secondImage = CreateBitmap();
        var firstRequest = new TaskCompletionSource<Bitmap?>();

        var service = Substitute.For<IImageService<Bitmap>>();
        service.GetImage("units/mechs", Model).Returns(firstRequest.Task);
        service.GetImage("units/mechs", OtherModel).Returns(Task.FromResult<Bitmap?>(secondImage));

        var control = new UnitItemControl { DataContext = CreateUnit(Model) };
        control.ImageService = service;

        control.DataContext = CreateUnit(OtherModel);
        SourceOf(control).ShouldBeSameAs(secondImage);

        firstRequest.SetResult(firstImage);
        await Settle();

        SourceOf(control).ShouldBeSameAs(secondImage, "the image of the previous unit must not win");
    });

    [Fact]
    public Task NullResult_ClearsTheImage() => Dispatch(() =>
    {
        var service = Substitute.For<IImageService<Bitmap>>();
        service.GetImage("units/mechs", Model).Returns(Task.FromResult<Bitmap?>(CreateBitmap()));
        service.GetImage("units/mechs", OtherModel).Returns(Task.FromResult<Bitmap?>(null));

        var control = new UnitItemControl { DataContext = CreateUnit(Model) };
        control.ImageService = service;
        SourceOf(control).ShouldNotBeNull();

        control.DataContext = CreateUnit(OtherModel);

        SourceOf(control).ShouldBeNull();
        TileTintOf(control).OpacityMask.ShouldBeNull();
    });

    [Fact]
    public async Task PlayerTintChange_ReloadsOncePerControl_NotOncePerConstructedCard() => DispatchAsync(async () =>
    {
        var bitmap = CreateBitmap();
        var service = Substitute.For<IImageService<Bitmap>>();
        service.GetImage("units/mechs", Model).Returns(Task.FromResult<Bitmap?>(bitmap));

        // A second card is what used to make every tint change reload twice: each constructor
        // registered another class handler for the whole type.
        var changed = new UnitItemControl { DataContext = CreateUnit(Model), ImageService = service };
        _ = new UnitItemControl { DataContext = CreateUnit(Model), ImageService = service };
        await Settle();

        service.ClearReceivedCalls();
        changed.PlayerTint = "#FF0000";
        await Settle();

        await service.Received(1).GetImage("units/mechs", Model);
        TileTintOf(changed).Background.ShouldBeOfType<SolidColorBrush>()
            .Color.ShouldBe(Color.Parse("#FF0000"));
    });

    [Fact]
    public Task Preview_IsPreferredOverTheBoardSprite() => Dispatch(() =>
    {
        var previewBitmap = CreateBitmap();
        var boardBitmap = CreateBitmap();
        var service = Substitute.For<IImageService<Bitmap>>();
        service.GetUnitPreview(Model).Returns(Task.FromResult<UnitPreview<Bitmap>?>(
            new UnitPreview<Bitmap>(previewBitmap, CreateMetadata())));
        service.GetImage("units/mechs", Model).Returns(Task.FromResult<Bitmap?>(boardBitmap));

        var control = new UnitItemControl { DataContext = CreateUnit(Model), ImageService = service };

        SourceOf(control).ShouldBeSameAs(previewBitmap);
        service.DidNotReceive().GetImage("units/mechs", Model);
        IconPanelOf(control).RenderTransform.ShouldBeNull("a portrait preview is never turned 180°");
    });

    [Fact]
    public Task PreviewWithoutAPackageFallsBackToTheBoardSprite() => Dispatch(() =>
    {
        var boardBitmap = CreateBitmap();
        var service = Substitute.For<IImageService<Bitmap>>();
        service.GetUnitPreview(Model).Returns(Task.FromResult<UnitPreview<Bitmap>?>(null));
        service.GetImage("units/mechs", Model).Returns(Task.FromResult<Bitmap?>(boardBitmap));

        var control = new UnitItemControl { DataContext = CreateUnit(Model), ImageService = service };

        SourceOf(control).ShouldBeSameAs(boardBitmap);
        IconPanelOf(control).RenderTransform.ShouldBeOfType<RotateTransform>();
    });

    [Fact]
    public Task PreviewTint_IsAnchoredToTheUnitRect() => Dispatch(() =>
    {
        var service = Substitute.For<IImageService<Bitmap>>();
        service.GetUnitPreview(Model).Returns(Task.FromResult<UnitPreview<Bitmap>?>(
            new UnitPreview<Bitmap>(CreateBitmap(), CreateMetadata())));

        var control = new UnitItemControl
        {
            DataContext = CreateUnit(Model),
            ImageService = service,
            PlayerTint = "#FF0000"
        };

        var tint = TileTintOf(control);
        tint.Background.ShouldBeOfType<SolidColorBrush>().Color.ShouldBe(Color.Parse("#FF0000"));
        var mask = tint.OpacityMask.ShouldBeOfType<ImageBrush>();
        // The square card slot is filled by the 128 px canvas, so the unit rect maps 1:1 in relative
        // units: x 23/128, y 12/128, 82/128 x 108/128.
        mask.SourceRect.Rect.X.ShouldBe(23.0 / 128, 0.001);
        mask.SourceRect.Rect.Y.ShouldBe(12.0 / 128, 0.001);
        mask.SourceRect.Rect.Width.ShouldBe(82.0 / 128, 0.001);
        mask.SourceRect.Rect.Height.ShouldBe(108.0 / 128, 0.001);
        mask.DestinationRect.Rect.Width.ShouldBe(82.0 / 128, 0.001);
    });

    [Fact]
    public Task BoardSpriteTint_UsesTheFullImageMask() => Dispatch(() =>
    {
        var service = Substitute.For<IImageService<Bitmap>>();
        service.GetImage("units/mechs", Model).Returns(Task.FromResult<Bitmap?>(CreateBitmap()));

        var control = new UnitItemControl
        {
            DataContext = CreateUnit(Model),
            ImageService = service,
            PlayerTint = "#FF0000"
        };

        var mask = TileTintOf(control).OpacityMask.ShouldBeOfType<ImageBrush>();
        mask.Stretch.ShouldBe(Stretch.Uniform);
        mask.SourceRect.ShouldBe(RelativeRect.Fill);
    });

    [Fact]
    public Task SetupCard_WithoutDamageSnapshot_StaysPristineAndSkipsMasks() => Dispatch(() =>
    {
        var previewBitmap = CreateBitmap();
        var service = Substitute.For<IImageService<Bitmap>>();
        service.GetUnitPreview(Model).Returns(Task.FromResult<UnitPreview<Bitmap>?>(
            new UnitPreview<Bitmap>(previewBitmap, CreateMetadata())));

        var control = new UnitItemControl { DataContext = CreateUnit(Model), ImageService = service };

        SourceOf(control).ShouldBeSameAs(previewBitmap);
        control.FindControl<Image>("DamageOverlay")!.Source.ShouldBeNull();
        service.DidNotReceive().GetUnitPreviewPartMasks(Model);
    });

    [Fact]
    public Task PristineCard_DoesNotRequestPreviewMasks_AndStaysUnmodified() => Dispatch(() =>
    {
        var previewBitmap = CreateBitmap();
        var service = Substitute.For<IImageService<Bitmap>>();
        service.GetUnitPreview(Model).Returns(Task.FromResult<UnitPreview<Bitmap>?>(
            new UnitPreview<Bitmap>(previewBitmap, CreateMetadata())));

        var control = new UnitItemControl
        {
            DataContext = CreateUnit(Model),
            ImageService = service,
            DamageSnapshot = new UnitDamageSnapshot(
            [
                new UnitPartDamage(PartLocation.LeftArm, false, 2, 2, 0, 0, 1, 1)
            ])
        };

        SourceOf(control).ShouldBeSameAs(previewBitmap);
        control.FindControl<Image>("DamageOverlay")!.Source.ShouldBeNull();
        service.DidNotReceive().GetUnitPreviewPartMasks(Model);
    });

    [Fact]
    public Task DamageSnapshot_WithoutUsableMask_KeepsTheExistingPreview() => Dispatch(() =>
    {
        var previewBitmap = CreateBitmap();
        var service = Substitute.For<IImageService<Bitmap>>();
        service.GetUnitPreview(Model).Returns(Task.FromResult<UnitPreview<Bitmap>?>(
            new UnitPreview<Bitmap>(previewBitmap, CreateMetadata())));
        service.GetUnitPreviewPartMasks(Model).Returns(Task.FromResult<UnitPartMask<Bitmap>?>(null));

        var control = new UnitItemControl
        {
            DataContext = CreateUnit(Model),
            ImageService = service,
            DamageSnapshot = new UnitDamageSnapshot(
            [
                new UnitPartDamage(PartLocation.LeftArm, true, 0, 1, 0, 0, 0, 1)
            ])
        };

        SourceOf(control).ShouldBeSameAs(previewBitmap);
        control.FindControl<Image>("DamageOverlay")!.Source.ShouldBeNull();
    });

    [Fact]
    public async Task DamageSnapshotChange_ReusesLoadedPreviewAndMask() => DispatchAsync(async () =>
    {
        var previewBitmap = CreateBitmap();
        var maskBitmap = CreateMaskBitmap([1]);
        var service = Substitute.For<IImageService<Bitmap>>();
        service.GetUnitPreview(Model).Returns(Task.FromResult<UnitPreview<Bitmap>?>(
            new UnitPreview<Bitmap>(previewBitmap, CreateMetadata())));
        service.GetUnitPreviewPartMasks(Model).Returns(Task.FromResult<UnitPartMask<Bitmap>?>(
            new UnitPartMask<Bitmap>(maskBitmap, new Dictionary<string, int> { ["LeftArm"] = 1 })));
        var lightDamage = new UnitDamageSnapshot(
        [
            new UnitPartDamage(PartLocation.LeftArm, false, 1, 2, 0, 0, 1, 1)
        ]);
        var heavyDamage = new UnitDamageSnapshot(
        [
            new UnitPartDamage(PartLocation.LeftArm, false, 0, 2, 0, 0, 0, 1)
        ]);
        var control = new UnitItemControl
        {
            DataContext = CreateUnit(Model),
            ImageService = service,
            DamageSnapshot = lightDamage
        };
        await Settle();

        control.DamageSnapshot = heavyDamage;
        await Settle();

        SourceOf(control).ShouldBeSameAs(previewBitmap);
        control.FindControl<Image>("DamageOverlay")!.Source.ShouldNotBeNull();
        await service.Received(1).GetUnitPreview(Model);
        await service.Received(1).GetUnitPreviewPartMasks(Model);
    });

    [Fact]
    public async Task DamageSnapshotChange_BeforePreviewArrives_DoesNotReloadPreview() => DispatchAsync(async () =>
    {
        var previewBitmap = CreateBitmap();
        var previewRequest = new TaskCompletionSource<UnitPreview<Bitmap>?>();
        var service = Substitute.For<IImageService<Bitmap>>();
        service.GetUnitPreview(Model).Returns(previewRequest.Task);
        service.GetUnitPreviewPartMasks(Model).Returns(Task.FromResult<UnitPartMask<Bitmap>?>(null));
        var control = new UnitItemControl
        {
            DataContext = CreateUnit(Model),
            ImageService = service
        };

        control.DamageSnapshot = new UnitDamageSnapshot(
        [
            new UnitPartDamage(PartLocation.LeftArm, false, 1, 2, 0, 0, 1, 1)
        ]);
        previewRequest.SetResult(new UnitPreview<Bitmap>(previewBitmap, CreateMetadata()));
        await Settle();

        SourceOf(control).ShouldBeSameAs(previewBitmap);
        await service.Received(1).GetUnitPreview(Model);
    });

    private static Bitmap CreateMaskBitmap(int[] ids)
    {
        var bitmap = new WriteableBitmap(
            new PixelSize(ids.Length, 1),
            new Vector(96, 96),
            PixelFormat.Bgra8888,
            AlphaFormat.Premul);
        using var buffer = bitmap.Lock();
        for (var x = 0; x < ids.Length; x++)
        {
            Marshal.WriteInt32(
                buffer.Address + x * 4,
                unchecked((int)(0xFF000000 | (uint)(ids[x] << 16))));
        }

        return bitmap;
    }

    private static UnitPreviewMetadata CreateMetadata() =>
        new(128, 128, 23, 12, 82, 108, 64, 120);

    private static Panel IconPanelOf(UnitItemControl control) =>
        control.FindControl<Panel>("IconPanel")!;

    private static IImage? SourceOf(UnitItemControl control) =>
        control.FindControl<Image>("UnitImage")!.Source;

    private static Border TileTintOf(UnitItemControl control) =>
        control.FindControl<Border>("TintBorder")!;

    private static Bitmap CreateBitmap() =>
        new(new MemoryStream(Convert.FromBase64String(PngBase64)));

    private static UnitViewModel CreateUnit(string model) => new(new UnitData
    {
        Id = Guid.NewGuid(),
        Chassis = "Atlas",
        Model = model,
        Mass = 100,
        EngineRating = 300,
        EngineType = "Fusion",
        ArmorValues = [],
        Equipment = [],
        AdditionalAttributes = new Dictionary<string, string>(),
        Quirks = new Dictionary<string, string>()
    });

    /// <summary>Lets the fire-and-forget reload finish on the UI thread.</summary>
    private static async Task Settle()
    {
        for (var i = 0; i < 5; i++)
        {
            Dispatcher.UIThread.RunJobs();
            await Task.Delay(1);
        }
    }

    private static Task Dispatch(Action action) =>
        HeadlessUnitTestSession.GetOrStartForAssembly(typeof(UnitItemControlTests).Assembly)
            .Dispatch(action, CancellationToken.None);

    private static void DispatchAsync(Func<Task> action)
    {
        HeadlessUnitTestSession.GetOrStartForAssembly(typeof(UnitItemControlTests).Assembly)
            .Dispatch(async () =>
            {
                await action();
                return true;
            }, CancellationToken.None);
    }
}
