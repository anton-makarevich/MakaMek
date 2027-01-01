using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Threading;
using Microsoft.Extensions.Logging;
using NSubstitute;
using Sanet.Localization;
using Sanet.MakaMek.Assets.Models.Units;
using Sanet.MakaMek.Assets.Services;
using Sanet.MakaMek.Avalonia.Controls;
using Sanet.MakaMek.Avalonia.Controls.Services;
using Sanet.MakaMek.Avalonia;
using Microsoft.Extensions.DependencyInjection;
using Sanet.MakaMek.Avalonia.Services;
using Sanet.MakaMek.Core.Models.Game.Players;
using Sanet.MakaMek.Core.Models.Units;
using Sanet.MakaMek.Core.Models.Units.Mechs;
using Sanet.MakaMek.Map.Models;
using Sanet.MakaMek.Presentation.UiStates;
using Sanet.MakaMek.Presentation.ViewModels;
using Sanet.MakaMek.Services;
using Shouldly;

namespace MakaMek.Avalonia.AppTests.Controls;

public class UnitControlDamageTests
{
    private const string Model = "AS7-D";

    [Fact]
    public Task ProneImage_DarkensRearTorsoDamage_AndBlackensDestroyedLimbs() => HarnessSession.Run(async () =>
    {
        var (mech, centerTorso, leftArm) = CreateProneMech();
        var proneImage = CreateBitmap(2, 1, [unchecked((int)0xFFFFFFFF), unchecked((int)0xFFFFFFFF)]);
        var mask = CreateMaskBitmap([10, 34]);
        var palette = new Dictionary<string, int>
        {
            ["LeftArm"] = 10,
            ["CenterTorso"] = 34
        };
        var spriteSet = new UnitSpriteSet(
            Model,
            Atlas: null,
            StaticImage: CreateBitmap(2, 1,
                [unchecked((int)0xFFFFFFFF), unchecked((int)0xFFFFFFFF)]),
            CellWidth: 2,
            CellHeight: 1,
            Clips: new Dictionary<string, UnitSpriteClip>(),
            PartMasks: null,
            ProneImage: proneImage,
            PronePartMasks: new UnitPartMaskSet(mask, new UnitPartMaskSheet
            {
                CellWidth = 2,
                CellHeight = 1,
                Static = new UnitPartMaskCell { Width = 2, Height = 1 }
            }),
            MaskPalette: palette);

        var control = CreateControl(mech, spriteSet);
        var window = new Window { Content = control };
        try
        {
            window.Show();
            await WaitForAsync(() => ReferenceEquals(ImageOf(control).Source, proneImage));

            // Rear-only torso damage is visible in the prone rear view.
            centerTorso.ApplyDamage(2, HitDirection.Rear);
            control.RefreshState();
            await WaitForAsync(() => OverlayOf(control).Source is not null);

            var overlay = OverlayOf(control).Source.ShouldBeAssignableTo<Bitmap>();
            ((int)PixelAlpha(overlay, 0)).ShouldBe(0, "the undamaged arm is not darkened");
            ((int)PixelAlpha(overlay, 1)).ShouldBeGreaterThan(0, "the rear-damaged torso is darkened");
            ImageOf(control).Source.ShouldBeSameAs(proneImage,
                "no limb is destroyed yet, so the prone image is unchanged");

            // Destroying an arm blackens it in the prone image too.
            leftArm.BlowOff();
            control.RefreshState();
            await WaitForAsync(() => OverlayOf(control).Source is Bitmap bitmap
                                    && !ReferenceEquals(bitmap, overlay));
            ImageOf(control).Source.ShouldBeSameAs(proneImage,
                "the prone image stays pristine under the damage overlay");
            var updatedOverlay = OverlayOf(control).Source.ShouldBeAssignableTo<Bitmap>();
            ReadPixel(updatedOverlay, 0).ShouldBe(unchecked((int)0xFF000000),
                "the destroyed arm is completely black");
            ((int)PixelAlpha(updatedOverlay, 1)).ShouldBeGreaterThan(0);
        }
        finally
        {
            window.Close();
            control.Dispose();
        }
    });

    [Fact]
    public Task StandingVisual_BlackensDestroyedLimb_WithOverlayAboveTint() => HarnessSession.Run(async () =>
    {
        var (mech, _, leftArm) = CreateProneMech();
        mech.StandUp(HexDirection.Top);
        mech.Deploy(new HexPosition(new HexCoordinates(0, 0), HexDirection.Top), null);
        var owner = new Player(Guid.NewGuid(), "Owner", PlayerControlType.Human, "#00FF00");
        owner.AddUnit(mech);
        var staticImage = CreateBitmap(2, 1,
            [unchecked((int)0xFFFFFFFF), unchecked((int)0xFFFFFFFF)]);
        var overlay = CreateBitmap(2, 1, [unchecked((int)0xFF000000), 0]);
        var mask = CreateMaskBitmap([10, 34]);
        var palette = new Dictionary<string, int>
        {
            ["LeftArm"] = 10,
            ["CenterTorso"] = 34
        };
        var maskSet = new UnitPartMaskSet(mask, new UnitPartMaskSheet
        {
            CellWidth = 2,
            CellHeight = 1,
            Static = new UnitPartMaskCell { Width = 2, Height = 1 }
        });
        var spriteSet = new UnitSpriteSet(
            Model,
            Atlas: null,
            StaticImage: staticImage,
            CellWidth: 2,
            CellHeight: 1,
            Clips: new Dictionary<string, UnitSpriteClip>(),
            PartMasks: maskSet,
            MaskPalette: palette);
        var maskedSpriteSet = new UnitSpriteSet(
            Model,
            Atlas: null,
            StaticImage: staticImage,
            CellWidth: 2,
            CellHeight: 1,
            Clips: new Dictionary<string, UnitSpriteClip>(),
            PartMasks: maskSet,
            MaskPalette: palette,
            StaticOverlay: overlay);
        var control = CreateControl(mech, spriteSet, maskedSpriteSet: maskedSpriteSet);
        var window = new Window { Width = 200, Height = 200, Content = control };
        try
        {
            window.Show();
            await WaitForAsync(() => ReferenceEquals(ImageOf(control).Source, staticImage));
            OverlayOf(control).Source.ShouldBeNull();

            leftArm.BlowOff();
            control.RefreshState();
            await WaitForAsync(() => ReferenceEquals(OverlayOf(control).Source, overlay));

            ImageOf(control).Source.ShouldBeSameAs(staticImage,
                "the blackening overlay leaves the pristine art untouched");
            ReadPixel(overlay, 0).ShouldBe(unchecked((int)0xFF000000),
                "the destroyed arm is completely black in the overlay");
            ReadPixel(overlay, 1).ShouldBe(0);
            control.Children.OfType<Border>().Single().OpacityMask
                .ShouldBeOfType<ImageBrush>().Source.ShouldBeSameAs(staticImage);

            await SettleAsync(window);
            using var frame = window.CaptureRenderedFrame().ShouldNotBeNull();
            var origin = ImageOf(control).TranslatePoint(new Point(0, 0), window)!.Value;
            var scale = frame.PixelSize.Width / window.Bounds.Width;
            var pixels = CopyPixels(frame);
            var frameWidth = frame.PixelSize.Width;
            var armX = (int)Math.Floor((origin.X + 0.5) * scale);
            var torsoX = (int)Math.Floor((origin.X + 1.5) * scale);
            var y = (int)Math.Floor((origin.Y + 0.5) * scale);
            var black = PixelBytes(pixels, frameWidth, armX, y).Select(component => (int)component).ToArray();
            black.Max().ShouldBeLessThanOrEqualTo(8,
                "the destroyed arm renders black above the owner tint");
            var tinted = PixelBytes(pixels, frameWidth, torsoX, y).Select(component => (int)component).ToArray();
            tinted.Max().ShouldBeGreaterThan(150);
            (tinted.Max() - tinted.Min()).ShouldBeGreaterThan(80,
                "the neighbouring pixel keeps the contrasting owner tint");
        }
        finally
        {
            window.Close();
            control.Dispose();
        }
    });

    [Fact]
    public Task StandingVisual_DarkensLocationDamage_Progressively() => HarnessSession.Run(async () =>
    {
        var (mech, centerTorso, _) = CreateProneMech();
        mech.StandUp(HexDirection.Top);
        var staticImage = CreateBitmap(1, 1, [unchecked((int)0xFFFFFFFF)]);
        var mask = CreateMaskBitmap([34]);
        var palette = new Dictionary<string, int> { ["CenterTorso"] = 34 };
        var maskSet = new UnitPartMaskSet(mask, new UnitPartMaskSheet
        {
            CellWidth = 1,
            CellHeight = 1,
            Static = new UnitPartMaskCell { Width = 1, Height = 1 }
        });
        var spriteSet = new UnitSpriteSet(
            Model,
            Atlas: null,
            StaticImage: staticImage,
            CellWidth: 1,
            CellHeight: 1,
            Clips: new Dictionary<string, UnitSpriteClip>(),
            PartMasks: maskSet,
            MaskPalette: palette);
        var partialOverlay = CreateBitmap(1, 1, [unchecked((int)0x37000000)]);
        var maskedSpriteSet = new UnitSpriteSet(
            Model,
            Atlas: null,
            StaticImage: staticImage,
            CellWidth: 1,
            CellHeight: 1,
            Clips: new Dictionary<string, UnitSpriteClip>(),
            PartMasks: maskSet,
            MaskPalette: palette,
            StaticOverlay: partialOverlay);
        var control = CreateControl(mech, spriteSet, maskedSpriteSet: maskedSpriteSet);
        var window = new Window { Content = control };
        try
        {
            window.Show();
            await WaitForAsync(() => ReferenceEquals(ImageOf(control).Source, staticImage));
            OverlayOf(control).Source.ShouldBeNull();

            centerTorso.ApplyDamage(2, HitDirection.Front);
            control.RefreshState();
            await WaitForAsync(() => ReferenceEquals(OverlayOf(control).Source, partialOverlay));

            ImageOf(control).Source.ShouldBeSameAs(staticImage,
                "the damage overlay leaves the pristine art untouched");
            var alpha = (int)PixelAlpha(partialOverlay, 0);
            alpha.ShouldBeGreaterThan(0);
            alpha.ShouldBeLessThan(166, "surviving location damage uses proportional alpha, not maximum black");
        }
        finally
        {
            window.Close();
            control.Dispose();
        }
    });

    [Fact]
    public Task StandingVisual_RearOnlyTorsoDamage_DoesNotRecomposeTopDownOverlay() => HarnessSession.Run(async () =>
    {
        var (mech, centerTorso, _) = CreateProneMech();
        mech.StandUp(HexDirection.Top);
        var staticImage = CreateBitmap(1, 1, [unchecked((int)0xFFFFFFFF)]);
        var mask = CreateMaskBitmap([34]);
        var palette = new Dictionary<string, int> { ["CenterTorso"] = 34 };
        var maskSet = new UnitPartMaskSet(mask, new UnitPartMaskSheet
        {
            CellWidth = 1,
            CellHeight = 1,
            Static = new UnitPartMaskCell { Width = 1, Height = 1 }
        });
        var spriteSet = new UnitSpriteSet(
            Model,
            Atlas: null,
            StaticImage: staticImage,
            CellWidth: 1,
            CellHeight: 1,
            Clips: new Dictionary<string, UnitSpriteClip>(),
            PartMasks: maskSet,
            MaskPalette: palette);
        var partialOverlay = CreateBitmap(1, 1, [unchecked((int)0x37000000)]);
        var maskedSpriteSet = new UnitSpriteSet(
            Model,
            Atlas: null,
            StaticImage: staticImage,
            CellWidth: 1,
            CellHeight: 1,
            Clips: new Dictionary<string, UnitSpriteClip>(),
            PartMasks: maskSet,
            MaskPalette: palette,
            StaticOverlay: partialOverlay);
        IUnitSpriteService<UnitSpriteSet>? capturedService = null;
        var control = CreateControl(mech, spriteSet, maskedSpriteSet: maskedSpriteSet,
            configureSpriteService: service => capturedService = service);
        var window = new Window { Content = control };
        try
        {
            window.Show();
            await WaitForAsync(() => ReferenceEquals(ImageOf(control).Source, staticImage));

            centerTorso.ApplyDamage(1, HitDirection.Front);
            control.RefreshState();
            await WaitForAsync(() => ReferenceEquals(OverlayOf(control).Source, partialOverlay));
            capturedService.ShouldNotBeNull();
            capturedService.Received(1).GetMaskedSpriteSet(
                Model,
                Arg.Any<UnitDamageMaskKey>(),
                Arg.Any<IReadOnlyCollection<int>>(),
                Arg.Any<IReadOnlyDictionary<int, double>>());

            centerTorso.ApplyDamage(1, HitDirection.Rear);
            control.RefreshState();
            await Task.Delay(60);
            Pump();

            capturedService.Received(1).GetMaskedSpriteSet(
                Model,
                Arg.Any<UnitDamageMaskKey>(),
                Arg.Any<IReadOnlyCollection<int>>(),
                Arg.Any<IReadOnlyDictionary<int, double>>());
            OverlayOf(control).Source.ShouldBeSameAs(partialOverlay,
                "rear-only torso armor does not change the front-view top-down overlay");
        }
        finally
        {
            window.Close();
            control.Dispose();
        }
    });

    [Fact]
    public Task StandingUp_WithNoStaticImage_ClearsDamagedProneSources() => HarnessSession.Run(async () =>
    {
        var (mech, centerTorso, leftArm) = CreateProneMech();
        centerTorso.ApplyDamage(2, HitDirection.Rear);
        leftArm.BlowOff();
        var proneImage = CreateBitmap(2, 1, [unchecked((int)0xFFFFFFFF), unchecked((int)0xFFFFFFFF)]);
        var mask = CreateMaskBitmap([10, 34]);
        var palette = new Dictionary<string, int>
        {
            ["LeftArm"] = 10,
            ["CenterTorso"] = 34
        };
        var spriteSet = new UnitSpriteSet(
            Model,
            Atlas: null,
            StaticImage: null,
            CellWidth: 2,
            CellHeight: 1,
            Clips: new Dictionary<string, UnitSpriteClip>(),
            PartMasks: null,
            ProneImage: proneImage,
            PronePartMasks: new UnitPartMaskSet(mask, new UnitPartMaskSheet
            {
                CellWidth = 2,
                CellHeight = 1,
                Static = new UnitPartMaskCell { Width = 2, Height = 1 }
            }),
            MaskPalette: palette);
        var control = CreateControl(mech, spriteSet);
        var window = new Window { Content = control };
        try
        {
            window.Show();
            await WaitForAsync(() => OverlayOf(control).Source is not null
                                    && ImageOf(control).Source is not null);

            mech.StandUp(HexDirection.Top);
            control.RefreshState();
            await WaitForAsync(() => ImageOf(control).Source is null
                                    && OverlayOf(control).Source is null);

            control.Children.OfType<Border>().Single().OpacityMask.ShouldBeNull(
                "the tint mask must not keep a disposed composition bitmap alive");
        }
        finally
        {
            window.Close();
            control.Dispose();
        }
    });

    [Fact]
    public Task ProneImage_RecomposesWhenPartIsBlownOff() => HarnessSession.Run(async () =>
    {
        var (mech, _, _) = CreateProneMech();
        var head = mech.Parts[PartLocation.Head];
        head.ApplyDamage(1, HitDirection.Front);
        var proneImage = CreateBitmap(1, 1, [unchecked((int)0xFFFFFFFF)]);
        var mask = CreateMaskBitmap([50]);
        var palette = new Dictionary<string, int> { ["Head"] = 50 };
        var spriteSet = new UnitSpriteSet(
            Model,
            Atlas: null,
            StaticImage: CreateBitmap(1, 1, [unchecked((int)0xFFFFFFFF)]),
            CellWidth: 1,
            CellHeight: 1,
            Clips: new Dictionary<string, UnitSpriteClip>(),
            PartMasks: null,
            ProneImage: proneImage,
            PronePartMasks: new UnitPartMaskSet(mask, new UnitPartMaskSheet
            {
                CellWidth = 1,
                CellHeight = 1,
                Static = new UnitPartMaskCell { Width = 1, Height = 1 }
            }),
            MaskPalette: palette);
        var control = CreateControl(mech, spriteSet);
        var window = new Window { Content = control };
        try
        {
            window.Show();
            await WaitForAsync(() => OverlayOf(control).Source is not null);
            var firstOverlay = OverlayOf(control).Source.ShouldBeAssignableTo<Bitmap>();
            var firstAlpha = (int)PixelAlpha(firstOverlay, 0);
            firstAlpha.ShouldBeGreaterThan(0);
            firstAlpha.ShouldBeLessThan(166);

            // BlowOff leaves armor and structure totals unchanged; destruction must still invalidate the cache.
            head.BlowOff();
            control.RefreshState();
            await WaitForAsync(() => OverlayOf(control).Source is Bitmap bitmap
                                    && !ReferenceEquals(bitmap, firstOverlay));
            var updated = OverlayOf(control).Source.ShouldBeAssignableTo<Bitmap>();
            ((int)PixelAlpha(updated, 0)).ShouldBe(166, "a destroyed head uses the maximum darkening");
        }
        finally
        {
            window.Close();
            control.Dispose();
        }
    });

    private static UnitControl CreateControl(
        IUnit unit,
        UnitSpriteSet spriteSet,
        Task<Bitmap?>? imageTask = null,
        UnitSpriteSet? maskedSpriteSet = null,
        Action<IUnitSpriteService<UnitSpriteSet>>? configureSpriteService = null)
    {
        var imageService = Substitute.For<IImageService<Bitmap>>();
        imageService.GetImage("units/mechs", Model)
            .Returns(imageTask ?? Task.FromResult<Bitmap?>(spriteSet.StaticImage));
        imageService.GetUnitProneImage(Model).Returns(Task.FromResult<Bitmap?>(null));
        var spriteService = Substitute.For<IUnitSpriteService<UnitSpriteSet>>();
        spriteService.GetSpriteSet(Model).Returns(Task.FromResult<UnitSpriteSet?>(spriteSet));
        if (maskedSpriteSet is not null)
        {
            spriteService.GetMaskedSpriteSet(
                    Model,
                    Arg.Any<UnitDamageMaskKey>(),
                    Arg.Any<IReadOnlyCollection<int>>(),
                    Arg.Any<IReadOnlyDictionary<int, double>>())
                .Returns(maskedSpriteSet);
        }

        configureSpriteService?.Invoke(spriteService);
        var services = ((App)Application.Current!).ServiceProvider!;
        var viewModel = ActivatorUtilities.CreateInstance<BattleMapViewModel>(
            services, new TestDispatcherService());
        return new UnitControl(unit, imageService, viewModel, spriteService,
            Substitute.For<IAvaloniaResourcesLocator>(), Substitute.For<ILogger>());
    }

    [Fact]
    public Task StandingDamage_IsComposedLazily_WhenUnitFallsProne() => HarnessSession.Run(async () =>
    {
        var (mech, centerTorso, _) = CreateProneMech();
        mech.StandUp(HexDirection.Top);
        var proneImage = CreateBitmap(1, 1, [unchecked((int)0xFFFFFFFF)]);
        var mask = CreateMaskBitmap([34]);
        var palette = new Dictionary<string, int> { ["CenterTorso"] = 34 };
        var spriteSet = new UnitSpriteSet(
            Model,
            Atlas: null,
            StaticImage: CreateBitmap(1, 1, [unchecked((int)0xFFFFFFFF)]),
            CellWidth: 1,
            CellHeight: 1,
            Clips: new Dictionary<string, UnitSpriteClip>(),
            PartMasks: null,
            ProneImage: proneImage,
            PronePartMasks: new UnitPartMaskSet(mask, new UnitPartMaskSheet
            {
                CellWidth = 1,
                CellHeight = 1,
                Static = new UnitPartMaskCell { Width = 1, Height = 1 }
            }),
            MaskPalette: palette);
        var control = CreateControl(mech, spriteSet);
        var window = new Window { Content = control };
        try
        {
            window.Show();
            await Task.Delay(60);
            Pump();

            centerTorso.ApplyDamage(2, HitDirection.Rear);
            control.RefreshState();
            await Task.Delay(100);
            Pump();
            OverlayOf(control).Source.ShouldBeNull(
                "standing damage must not compose the prone visual");

            mech.SetProne();
            control.RefreshState();
            await WaitForAsync(() => OverlayOf(control).Source is not null);
            ((int)PixelAlpha(OverlayOf(control).Source.ShouldBeAssignableTo<Bitmap>(), 0))
                .ShouldBeGreaterThan(0);
        }
        finally
        {
            window.Close();
            control.Dispose();
        }
    });

    [Fact]
    public Task DisposedControl_DoesNotApplyDelayedImageOrDamageVisuals() => HarnessSession.Run(async () =>
    {
        var (mech, centerTorso, _) = CreateProneMech();
        centerTorso.ApplyDamage(2, HitDirection.Rear);
        var proneImage = CreateBitmap(1, 1, [unchecked((int)0xFFFFFFFF)]);
        var mask = CreateMaskBitmap([34]);
        var palette = new Dictionary<string, int> { ["CenterTorso"] = 34 };
        var spriteSet = new UnitSpriteSet(
            Model,
            Atlas: null,
            StaticImage: CreateBitmap(1, 1, [unchecked((int)0xFFFFFFFF)]),
            CellWidth: 1,
            CellHeight: 1,
            Clips: new Dictionary<string, UnitSpriteClip>(),
            PartMasks: null,
            ProneImage: proneImage,
            PronePartMasks: new UnitPartMaskSet(mask, new UnitPartMaskSheet
            {
                CellWidth = 1,
                CellHeight = 1,
                Static = new UnitPartMaskCell { Width = 1, Height = 1 }
            }),
            MaskPalette: palette);
        var delayedImage = new TaskCompletionSource<Bitmap?>();
        var control = CreateControl(mech, spriteSet, delayedImage.Task);

        control.Dispose();
        delayedImage.SetResult(spriteSet.StaticImage);
        await Task.Delay(60);
        Pump();

        ImageOf(control).Source.ShouldBeNull();
        OverlayOf(control).Source.ShouldBeNull();
    });

    private static (Mech Mech, CenterTorso CenterTorso, Arm LeftArm) CreateProneMech()
    {
        var head = new Head("Head", 1, 1);
        var centerTorso = new CenterTorso("CenterTorso", 4, 2, 2);
        var leftTorso = new SideTorso("LeftTorso", PartLocation.LeftTorso, 1, 0, 1);
        var rightTorso = new SideTorso("RightTorso", PartLocation.RightTorso, 1, 0, 1);
        var leftArm = new Arm("LeftArm", PartLocation.LeftArm, 2, 1);
        var rightArm = new Arm("RightArm", PartLocation.RightArm, 1, 1);
        var leftLeg = new Leg("LeftLeg", PartLocation.LeftLeg, 1, 1);
        var rightLeg = new Leg("RightLeg", PartLocation.RightLeg, 1, 1);
        var mech = new Mech("Atlas", Model, 100,
            [head, centerTorso, leftTorso, rightTorso, leftArm, rightArm, leftLeg, rightLeg]);
        mech.SetProne();
        return (mech, centerTorso, leftArm);
    }

    private static Image ImageOf(UnitControl control) =>
        control.Children.OfType<Image>().First();

    private static Image OverlayOf(UnitControl control) =>
        control.Children.OfType<Image>().Skip(1).First();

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

    private static byte PixelAlpha(Bitmap bitmap, int index) => (byte)(ReadPixel(bitmap, index) >> 24);

    private static int ReadPixel(Bitmap bitmap, int index)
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

        return BitConverter.ToInt32(pixels, index * 4);
    }

    private static void Pump() => Dispatcher.UIThread.RunJobs();

    private static async Task SettleAsync(Window window)
    {
        for (var i = 0; i < 10; i++)
        {
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
            Dispatcher.UIThread.RunJobs();
            await Task.Delay(20);
        }
    }

    private static byte[] CopyPixels(Bitmap bitmap)
    {
        var size = bitmap.PixelSize;
        var stride = size.Width * 4;
        var pixels = new byte[stride * size.Height];
        var handle = GCHandle.Alloc(pixels, GCHandleType.Pinned);
        try
        {
            bitmap.CopyPixels(
                new PixelRect(0, 0, size.Width, size.Height),
                handle.AddrOfPinnedObject(),
                pixels.Length,
                stride);
        }
        finally
        {
            handle.Free();
        }

        return pixels;
    }

    private static byte[] PixelBytes(byte[] pixels, int width, int x, int y)
    {
        var offset = (y * width + x) * 4;
        return [pixels[offset], pixels[offset + 1], pixels[offset + 2]];
    }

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
