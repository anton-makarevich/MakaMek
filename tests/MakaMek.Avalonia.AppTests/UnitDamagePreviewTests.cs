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
using Sanet.MakaMek.Core.Models.Game.Players;
using Sanet.MakaMek.Core.Models.Units;
using Sanet.MakaMek.Core.Models.Units.Mechs;
using Sanet.MakaMek.Presentation.Models.Assets;
using Sanet.MakaMek.Presentation.ViewModels.Wrappers;
using Sanet.MakaMek.Services;
using Sanet.MakaMek.Services.Models.UnitPreviews;
using Shouldly;

namespace MakaMek.Avalonia.AppTests;

public class UnitDamagePreviewTests
{
    private const string Model = "AS7-D";
    private const string OtherModel = "AWS-8Q";

    [Fact]
    public Task SquadTile_DarkensDamagedLocation_AndKeepsTheTintAligned() => HarnessSession.Run(() =>
    {
        var preview = CreateOpaqueBitmap(2, 1);
        var service = CreatePreviewService(preview);
        var arm = new Arm("LeftArm", PartLocation.LeftArm, 2, 1);
        arm.ApplyDamage(1, HitDirection.Front);
        var unit = CreateUnit(Model, arm);
        var owner = Substitute.For<IPlayer>();
        owner.Tint.Returns("#FF0000");
        unit.Owner.Returns(owner);

        var tile = new SquadUnitTile { DataContext = unit, ImageService = service };

        tile.FindControl<Image>("UnitImage")!.Source.ShouldBeSameAs(preview);
        var overlay = tile.FindControl<Image>("DamageOverlay")!.Source.ShouldBeAssignableTo<Bitmap>();
        PixelAlpha(overlay, 0).ShouldBe(55, "one third damage of the 65% overlay");
        PixelAlpha(overlay, 1).ShouldBe(0, "the undamaged torso stays transparent in the overlay");
        var tintMask = tile.FindControl<Border>("UnitTint")!.OpacityMask.ShouldBeOfType<ImageBrush>();
        tintMask.Source.ShouldBeSameAs(preview);
        return Task.CompletedTask;
    });

    [Fact]
    public Task SquadTile_BlackensDestroyedLimb_AndPreservesNeighbouringLocation() => HarnessSession.Run(() =>
    {
        var preview = CreateOpaqueBitmap(2, 1);
        var service = CreatePreviewService(preview);
        var arm = new Arm("LeftArm", PartLocation.LeftArm, 1, 1);
        arm.BlowOff();
        var unit = CreateUnit(Model, arm);

        var tile = new SquadUnitTile { DataContext = unit, ImageService = service };

        tile.FindControl<Image>("UnitImage")!.Source.ShouldBeSameAs(preview);
        var overlay = tile.FindControl<Image>("DamageOverlay")!.Source.ShouldBeAssignableTo<Bitmap>();
        ReadPixel(overlay, 0).ShouldBe(unchecked((int)0xFF000000),
            "the destroyed arm is completely black");
        ReadPixel(overlay, 1).ShouldBe(0, "the adjacent torso keeps its pixels");
        return Task.CompletedTask;
    });

    [Fact]
    public Task SquadTile_LiveUpdate_ResolvesOnStateRefresh_NotOnATimer() => HarnessSession.Run(async () =>
    {
        var preview = CreateOpaqueBitmap(2, 1);
        var service = CreatePreviewService(preview);
        var arm = new Arm("LeftArm", PartLocation.LeftArm, 4, 1);
        var unit = CreateUnit(Model, arm);
        var tile = new SquadUnitTile { DataContext = unit, ImageService = service };
        var window = new Window { Content = tile };
        try
        {
            window.Show();
            var overlayImage = tile.FindControl<Image>("DamageOverlay")!;
            overlayImage.Source.ShouldBeNull();

            arm.ApplyDamage(1, HitDirection.Front);
            await Task.Delay(120);
            Pump();
            overlayImage.Source.ShouldBeNull("a squad tile has no timer-driven damage refresh");

            tile.DataContext = CreateUnit(Model, arm);
            await WaitForAsync(() => overlayImage.Source is not null);
            var firstOverlay = overlayImage.Source;

            arm.ApplyDamage(1, HitDirection.Front);
            await Task.Delay(120);
            Pump();
            overlayImage.Source.ShouldBeSameAs(firstOverlay,
                "the overlay waits for the state refresh after damage increases");

            tile.DataContext = CreateUnit(Model, arm);
            await WaitForAsync(() => overlayImage.Source is not null
                                    && !ReferenceEquals(overlayImage.Source, firstOverlay));
            var updated = overlayImage.Source.ShouldBeAssignableTo<Bitmap>();
            PixelAlpha(updated, 0).ShouldBe(66, "two fifths damage of the 65% overlay");
        }
        finally
        {
            window.Close();
        }
    });

    [Fact]
    public Task UnitItemControl_UsesPerCardDamageSource_AndSharedModelsKeepDistinctVariants() =>
        HarnessSession.Run(() =>
        {
            var preview = CreateOpaqueBitmap(2, 1);
            var service = CreatePreviewService(preview);
            var lightArm = new Arm("LeftArm", PartLocation.LeftArm, 2, 1);
            lightArm.ApplyDamage(1, HitDirection.Front);
            var heavyArm = new Arm("LeftArm", PartLocation.LeftArm, 2, 1);
            heavyArm.ApplyDamage(2, HitDirection.Front);

            var light = new UnitItemControl
            {
                DataContext = CreateCard(Model), ImageService = service,
                PlayerTint = "#FF0000", DamageSource = CreateUnit(Model, lightArm)
            };
            var heavy = new UnitItemControl
            {
                DataContext = CreateCard(Model), ImageService = service,
                PlayerTint = "#FF0000", DamageSource = CreateUnit(Model, heavyArm)
            };

            var lightOverlay = light.FindControl<Image>("DamageOverlay")!.Source.ShouldBeAssignableTo<Bitmap>();
            var heavyOverlay = heavy.FindControl<Image>("DamageOverlay")!.Source.ShouldBeAssignableTo<Bitmap>();
            lightOverlay.ShouldNotBeSameAs(heavyOverlay);
            PixelAlpha(lightOverlay, 0).ShouldBeGreaterThan(0);
            PixelAlpha(heavyOverlay, 0).ShouldBeGreaterThan(PixelAlpha(lightOverlay, 0));
            light.FindControl<Image>("UnitImage")!.Source.ShouldBeSameAs(preview);
            light.FindControl<Border>("TintBorder")!.OpacityMask.ShouldBeOfType<ImageBrush>()
                .Source.ShouldBeSameAs(preview);

            var destroyedArm = new Arm("LeftArm", PartLocation.LeftArm, 1, 1);
            destroyedArm.BlowOff();
            heavy.DamageSource = CreateUnit(Model, destroyedArm);
            heavy.FindControl<Image>("UnitImage")!.Source.ShouldBeSameAs(preview);
            var blackened = heavy.FindControl<Image>("DamageOverlay")!.Source.ShouldBeAssignableTo<Bitmap>();
            ReadPixel(blackened, 0).ShouldBe(unchecked((int)0xFF000000));
            return Task.CompletedTask;
        });

    [Fact]
    public Task SquadTile_StaleMask_DoesNotWinOverNewUnit() => HarnessSession.Run(async () =>
    {
        var firstMask = new TaskCompletionSource<UnitPartMask<Bitmap>?>();
        var secondPreview = CreateOpaqueBitmap(2, 1);
        var service = Substitute.For<IImageService<Bitmap>>();
        service.GetUnitPreview(Model).Returns(Task.FromResult<UnitPreview<Bitmap>?>(
            new UnitPreview<Bitmap>(CreateOpaqueBitmap(2, 1), CreateMetadata())));
        service.GetUnitPreviewPartMasks(Model).Returns(firstMask.Task);
        service.GetUnitPreview(OtherModel).Returns(Task.FromResult<UnitPreview<Bitmap>?>(
            new UnitPreview<Bitmap>(secondPreview, CreateMetadata())));
        service.GetUnitPreviewPartMasks(OtherModel).Returns(Task.FromResult<UnitPartMask<Bitmap>?>(null));

        var arm = new Arm("LeftArm", PartLocation.LeftArm, 2, 1);
        arm.ApplyDamage(1, HitDirection.Front);
        var tile = new SquadUnitTile { DataContext = CreateUnit(Model, arm), ImageService = service };
        tile.DataContext = CreateUnit(OtherModel);

        firstMask.SetResult(CreateMask(new Dictionary<string, int> { ["LeftArm"] = 10 }));
        await Task.Delay(20);
        Pump();

        tile.FindControl<Image>("UnitImage")!.Source.ShouldBeSameAs(secondPreview);
        tile.FindControl<Image>("DamageOverlay")!.Source.ShouldBeNull();
    });

    private static IImageService<Bitmap> CreatePreviewService(Bitmap preview)
    {
        var service = Substitute.For<IImageService<Bitmap>>();
        service.GetUnitPreview(Model).Returns(Task.FromResult<UnitPreview<Bitmap>?>(
            new UnitPreview<Bitmap>(preview, CreateMetadata())));
        service.GetUnitPreviewPartMasks(Model).Returns(Task.FromResult<UnitPartMask<Bitmap>?>(
            CreateMask(new Dictionary<string, int>
            {
                ["LeftArm"] = 10,
                ["CenterTorso"] = 34
            })));
        return service;
    }

    private static UnitPartMask<Bitmap> CreateMask(IReadOnlyDictionary<string, int> palette) =>
        new(CreateMaskBitmap([10, 34]), palette);

    private static UnitPreviewMetadata CreateMetadata() => new(2, 1, 0, 0, 2, 1, 1, 1);

    private static IUnit CreateUnit(string model, UnitPart? part = null)
    {
        var unit = Substitute.For<IUnit>();
        unit.Model.Returns(model);
        unit.Parts.Returns(part is null
            ? new Dictionary<PartLocation, UnitPart>()
            : new Dictionary<PartLocation, UnitPart> { [part.Location] = part });
        return unit;
    }

    private static UnitViewModel CreateCard(string model) => new(new Sanet.MakaMek.Core.Data.Units.UnitData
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

    private static Bitmap CreateOpaqueBitmap(int width, int height)
    {
        var pixels = new int[width * height];
        Array.Fill(pixels, unchecked((int)0xFFFFFFFF));
        return CreateBitmap(width, height, pixels);
    }

    private static Bitmap CreateMaskBitmap(int[] ids)
    {
        var pixels = ids.Select(id => unchecked((int)(0xFF000000 | (uint)(id << 16)))).ToArray();
        return CreateBitmap(ids.Length, 1, pixels);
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

    private static int PixelAlpha(Bitmap bitmap, int x) => (ReadPixel(bitmap, x) >> 24) & 0xFF;

    private static int ReadPixel(Bitmap bitmap, int x)
    {
        var pixels = new byte[bitmap.PixelSize.Width * bitmap.PixelSize.Height * 4];
        var handle = GCHandle.Alloc(pixels, GCHandleType.Pinned);
        try
        {
            bitmap.CopyPixels(
                new PixelRect(0, 0, bitmap.PixelSize.Width, bitmap.PixelSize.Height),
                handle.AddrOfPinnedObject(),
                pixels.Length,
                bitmap.PixelSize.Width * 4);
        }
        finally
        {
            handle.Free();
        }

        return BitConverter.ToInt32(pixels, x * 4);
    }

    private static void Pump() => Dispatcher.UIThread.RunJobs();

    private static async Task WaitForAsync(Func<bool> condition)
    {
        for (var attempt = 0; attempt < 100; attempt++)
        {
            Pump();
            if (condition()) return;
            await Task.Delay(20);
        }

        condition().ShouldBeTrue();
    }
}
