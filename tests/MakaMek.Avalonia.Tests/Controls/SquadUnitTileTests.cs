using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using NSubstitute;
using Sanet.MakaMek.Avalonia.Controls;
using Sanet.MakaMek.Core.Models.Game.Players;
using Sanet.MakaMek.Core.Models.Units;
using Sanet.MakaMek.Core.Models.Units.Mechs;
using Sanet.MakaMek.Map.Models;
using Sanet.MakaMek.Services;
using Sanet.MakaMek.Services.Models.UnitPreviews;
using Shouldly;

namespace MakaMek.Avalonia.Tests.Controls;

/// <summary>
/// The tile takes its image service from a declared property, so it can be exercised with a
/// substitute instead of the live app. These cover the binding order, the failure modes and the
/// stale-result rule.
/// </summary>
public class SquadUnitTileTests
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

        var tile = new SquadUnitTile { DataContext = CreateUnit(Model) };
        tile.ImageService = service;

        SourceOf(tile).ShouldBeSameAs(bitmap);
        service.Received(1).GetImage("units/mechs", Model);
    });

    [Fact]
    public Task ServiceFirst_ThenDataContext_RequestsTheUpperCasedModel() => Dispatch(() =>
    {
        var bitmap = CreateBitmap();
        var service = Substitute.For<IImageService<Bitmap>>();
        service.GetImage("units/mechs", Model).Returns(Task.FromResult<Bitmap?>(bitmap));

        var tile = new SquadUnitTile { ImageService = service };
        tile.DataContext = CreateUnit(Model);

        SourceOf(tile).ShouldBeSameAs(bitmap);
        service.Received(1).GetImage("units/mechs", Model);
    });

    [Fact]
    public Task NonBitmapImageService_IsRejected() => Dispatch(() =>
    {
        var tile = new SquadUnitTile { DataContext = CreateUnit(Model) };

        Should.Throw<InvalidOperationException>(() => tile.ImageService = Substitute.For<IImageService>())
            .Message.ShouldContain(nameof(SquadUnitTile));
    });

    [Fact]
    public Task ResultArrivingAfterTheTileChangedHands_IsDiscarded() => DispatchAsync(async () =>
    {
        var firstImage = CreateBitmap();
        var secondImage = CreateBitmap();
        var firstRequest = new TaskCompletionSource<Bitmap?>();

        var service = Substitute.For<IImageService<Bitmap>>();
        service.GetImage("units/mechs", Model).Returns(firstRequest.Task);
        service.GetImage("units/mechs", OtherModel).Returns(Task.FromResult<Bitmap?>(secondImage));

        var tile = new SquadUnitTile { DataContext = CreateUnit(Model) };
        tile.ImageService = service;

        tile.DataContext = CreateUnit(OtherModel);
        SourceOf(tile).ShouldBeSameAs(secondImage);

        firstRequest.SetResult(firstImage);
        await Settle();

        SourceOf(tile).ShouldBeSameAs(secondImage, "the image of the previous unit must not win");
    });

    [Fact]
    public Task NullResult_ClearsTheImageAndTint() => Dispatch(() =>
    {
        var service = Substitute.For<IImageService<Bitmap>>();
        service.GetImage("units/mechs", Model).Returns(Task.FromResult<Bitmap?>(CreateBitmap()));
        service.GetImage("units/mechs", OtherModel).Returns(Task.FromResult<Bitmap?>(null));

        var tile = new SquadUnitTile { DataContext = CreateUnit(Model) };
        tile.ImageService = service;
        SourceOf(tile).ShouldNotBeNull();

        tile.DataContext = CreateUnit(OtherModel);

        SourceOf(tile).ShouldBeNull();
        tile.FindControl<Border>("UnitTint")!.OpacityMask.ShouldBeNull();
    });

    [Fact]
    public Task Preview_IsPreferredAndIsNotRotatedByFacing() => Dispatch(() =>
    {
        var previewBitmap = CreateBitmap();
        var service = Substitute.For<IImageService<Bitmap>>();
        service.GetUnitPreview(Model).Returns(Task.FromResult<UnitPreview<Bitmap>?>(
            new UnitPreview<Bitmap>(previewBitmap, new UnitPreviewMetadata(128, 128, 23, 12, 82, 108, 64, 120))));

        var unit = CreateUnit(Model);
        unit.Facing.Returns(HexDirection.BottomRight);
        var tile = new SquadUnitTile { DataContext = unit, ImageService = service };

        SourceOf(tile).ShouldBeSameAs(previewBitmap);
        service.DidNotReceive().GetImage("units/mechs", Model);
        service.DidNotReceive().GetUnitPreviewPartMasks(Model);
        tile.FindControl<Panel>("UnitIcon")!.RenderTransform
            .ShouldBeNull("a portrait preview must not be turned to the board facing");
    });

    [Fact]
    public Task PreviewWithoutAPackageFallsBackToTheRotatedBoardSprite() => Dispatch(() =>
    {
        var service = Substitute.For<IImageService<Bitmap>>();
        service.GetUnitPreview(Model).Returns(Task.FromResult<UnitPreview<Bitmap>?>(null));
        service.GetImage("units/mechs", Model).Returns(Task.FromResult<Bitmap?>(CreateBitmap()));

        var unit = CreateUnit(Model);
        unit.Facing.Returns(HexDirection.BottomRight);
        var tile = new SquadUnitTile { DataContext = unit, ImageService = service };

        tile.FindControl<Panel>("UnitIcon")!.RenderTransform
            .ShouldBeOfType<RotateTransform>()
            .Angle.ShouldBe((int)HexDirection.BottomRight * 60);
    });

    [Fact]
    public Task PreviewTint_IsAnchoredToTheUnitRect() => Dispatch(() =>
    {
        var service = Substitute.For<IImageService<Bitmap>>();
        service.GetUnitPreview(Model).Returns(Task.FromResult<UnitPreview<Bitmap>?>(
            new UnitPreview<Bitmap>(CreateBitmap(), new UnitPreviewMetadata(128, 128, 23, 12, 82, 108, 64, 120))));

        var owner = Substitute.For<IPlayer>();
        owner.Tint.Returns("#FF0000");
        var unit = CreateUnit(Model);
        unit.Owner.Returns(owner);

        var tile = new SquadUnitTile { DataContext = unit, ImageService = service };

        var tint = tile.FindControl<Border>("UnitTint")!;
        tint.Background.ShouldBeOfType<SolidColorBrush>().Color.ShouldBe(Color.Parse("#FF0000"));
        var mask = tint.OpacityMask.ShouldBeOfType<ImageBrush>();
        // The square 64 px tile is filled by the 128 px canvas, so the unit rect maps 1:1 in
        // relative units instead of covering the whole mask.
        mask.SourceRect.Rect.X.ShouldBe(23.0 / 128, 0.001);
        mask.SourceRect.Rect.Y.ShouldBe(12.0 / 128, 0.001);
        mask.SourceRect.Rect.Width.ShouldBe(82.0 / 128, 0.001);
        mask.SourceRect.Rect.Height.ShouldBe(108.0 / 128, 0.001);
    });

    [Fact]
    public Task PreviewDamage_StaleMaskResult_DoesNotWinOverTheNewUnit() => DispatchAsync(async () =>
    {
        var firstMask = new TaskCompletionSource<UnitPartMask<Bitmap>?>();
        var secondPreview = CreateBitmap();
        var service = Substitute.For<IImageService<Bitmap>>();
        service.GetUnitPreview(Model).Returns(Task.FromResult<UnitPreview<Bitmap>?>(
            new UnitPreview<Bitmap>(CreateBitmap(), new UnitPreviewMetadata(1, 1, 0, 0, 1, 1, 0.5, 1))));
        service.GetUnitPreviewPartMasks(Model).Returns(firstMask.Task);
        service.GetUnitPreview(OtherModel).Returns(Task.FromResult<UnitPreview<Bitmap>?>(
            new UnitPreview<Bitmap>(secondPreview, new UnitPreviewMetadata(1, 1, 0, 0, 1, 1, 0.5, 1))));
        service.GetUnitPreviewPartMasks(OtherModel).Returns(Task.FromResult<UnitPartMask<Bitmap>?>(null));

        var arm = new Arm("LeftArm", PartLocation.LeftArm, 2, 1);
        arm.ApplyDamage(1, HitDirection.Front);
        var tile = new SquadUnitTile { DataContext = CreateUnit(Model, arm), ImageService = service };
        tile.DataContext = CreateUnit(OtherModel);
        SourceOf(tile).ShouldBeSameAs(secondPreview);

        firstMask.SetResult(new UnitPartMask<Bitmap>(
            CreateBitmap(), new Dictionary<string, int> { ["LeftArm"] = 255 }));
        await Settle();

        SourceOf(tile).ShouldBeSameAs(secondPreview);
        tile.FindControl<Image>("DamageOverlay")!.Source.ShouldBeNull();
    });

    [Fact]
    public Task Detach_ReleasesLoadedImages_AndReattachReloads() => DispatchAsync(async () =>
    {
        var firstPreview = CreateBitmap();
        var secondPreview = CreateBitmap();
        var previews = new Queue<Bitmap>([firstPreview, secondPreview]);
        var service = Substitute.For<IImageService<Bitmap>>();
        service.GetUnitPreview(Model).Returns(_ => Task.FromResult<UnitPreview<Bitmap>?>(
            new UnitPreview<Bitmap>(previews.Dequeue(),
                new UnitPreviewMetadata(1, 1, 0, 0, 1, 1, 0.5, 1))));
        var tile = new SquadUnitTile { DataContext = CreateUnit(Model), ImageService = service };
        var window = new Window { Content = tile };
        try
        {
            window.Show();
            await Settle();
            SourceOf(tile).ShouldBeSameAs(firstPreview);

            window.Content = null;
            SourceOf(tile).ShouldBeNull();
            tile.FindControl<Image>("DamageOverlay")!.Source.ShouldBeNull();

            window.Content = tile;
            await Settle();
            SourceOf(tile).ShouldBeSameAs(secondPreview);
        }
        finally
        {
            window.Close();
        }
    });

    private static IImage? SourceOf(SquadUnitTile tile) =>
        tile.FindControl<Image>("UnitImage")!.Source;

    private static Bitmap CreateBitmap() =>
        new(new MemoryStream(Convert.FromBase64String(PngBase64)));

    private static IUnit CreateUnit(string model, UnitPart? part = null)
    {
        var unit = Substitute.For<IUnit>();
        unit.Model.Returns(model);
        unit.Parts.Returns(part is null
            ? new Dictionary<PartLocation, UnitPart>()
            : new Dictionary<PartLocation, UnitPart> { [part.Location] = part });
        return unit;
    }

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
        HeadlessUnitTestSession.GetOrStartForAssembly(typeof(SquadUnitTileTests).Assembly)
            .Dispatch(action, CancellationToken.None);

    private static Task DispatchAsync(Func<Task> action) =>
        HeadlessUnitTestSession.GetOrStartForAssembly(typeof(SquadUnitTileTests).Assembly)
            .Dispatch(async () =>
            {
                await action();
                return true;
            }, CancellationToken.None);
}
