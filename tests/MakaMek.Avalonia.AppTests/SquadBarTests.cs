using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Automation.Provider;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Microsoft.Extensions.DependencyInjection;
using Sanet.MakaMek.Avalonia;
using Sanet.MakaMek.Avalonia.Controls;
using Sanet.MakaMek.Avalonia.Views;
using Sanet.MakaMek.Core.Data.Game;
using Sanet.MakaMek.Core.Data.Game.Commands.Client;
using Sanet.MakaMek.Core.Data.Game.Commands.Server;
using Sanet.MakaMek.Core.Models.Game;
using Sanet.MakaMek.Core.Models.Game.Factories;
using Sanet.MakaMek.Core.Models.Game.Phases;
using Sanet.MakaMek.Core.Models.Game.Players;
using Sanet.MakaMek.Core.Models.Units;
using Sanet.MakaMek.Core.Models.Units.Pilots;
using Sanet.MakaMek.Core.Services.Transport;
using Sanet.MakaMek.Map.Factories;
using Sanet.MakaMek.Map.Generators;
using Sanet.MakaMek.Map.Models;
using Sanet.MakaMek.Map.Models.Terrains;
using Sanet.MakaMek.Presentation.UiStates;
using Sanet.MakaMek.Presentation.ViewModels;
using Sanet.MVVM.Core.Views;
using Shouldly;
using SkiaSharp;
using Path = Avalonia.Controls.Shapes.Path;

namespace MakaMek.Avalonia.AppTests;

/// <summary>
/// The squad bar inside the real BattleMapView, over a real game holding units from the
/// repository's own data folder.
///
/// BattleMapViewModelTests covers what a tile click does to the selection. What it cannot cover is
/// whether the view binds a tile to that at all, and whether the bar and the buttons above it share
/// the bottom edge without covering each other.
/// </summary>
public class SquadBarTests
{
    [Fact]
    public Task SquadBar_ShowsATilePerLocalUnit() => HarnessSession.Run(async () =>
    {
        var (window, view, viewModel) = await ShowBattleMapWithSquad();
        try
        {
            viewModel.LocalUnits.Count().ShouldBe(4, "the fixture joins one player with four units");

            var bar = view.FindControl<Border>("SquadBar").ShouldNotBeNull();
            bar.IsEffectivelyVisible.ShouldBeTrue();
            var tiles = bar.GetVisualDescendants().OfType<SquadUnitTile>().ToList();
            tiles.Select(tile => tile.DataContext).ShouldBe(viewModel.LocalUnits);
        }
        finally
        {
            window.Close();
        }
    });

    [Fact]
    public Task Tile_ShowsWhatIdentifiesTheUnit() => HarnessSession.Run(async () =>
    {
        var (window, view, viewModel) = await ShowBattleMapWithSquad();
        try
        {
            var unit = viewModel.LocalUnits.First();
            var tile = view.GetVisualDescendants().OfType<SquadUnitTile>().First();

            var unitName = tile.FindControl<TextBlock>("UnitName")!;
            unitName.Text.ShouldBe(unit.Model);
            var button = tile.GetVisualDescendants().OfType<Button>().First();
            AutomationProperties.GetName(button).ShouldBe($"{unit.Pilot!.Name} {unit.Model}");
            var pilotName = tile.FindControl<TextBlock>("PilotName")!;
            pilotName.Text.ShouldBe(unit.Pilot!.Name);
            var movement = tile.FindControl<TextBlock>("Movement")!;
            movement.Text.ShouldBe($"MP {unit.AvailableWalkingPoints}/{unit.AvailableRunningPoints}");
            tile.FindControl<TextBlock>("Jump")!.IsVisible.ShouldBe(unit.AvailableJumpingPoints > 0);

            var injuries = tile.FindControl<SegmentedProgressBar>("PilotInjuries")!;
            injuries.Maximum.ShouldBe(unit.Pilot.Health);
            injuries.Value.ShouldBe(unit.Pilot.Injuries);

            // Pilot name spans the whole tile as the header, the health bar sits directly under it,
            // the unit name and MP share the right column, and the icon reaches the bottom edge.
            var pilotTop = pilotName.TranslatePoint(new Point(0, 0), tile)!.Value;
            var injuriesTop = injuries.TranslatePoint(new Point(0, 0), tile)!.Value;
            var unitNameTop = unitName.TranslatePoint(new Point(0, 0), tile)!.Value;
            var movementTop = movement.TranslatePoint(new Point(0, 0), tile)!.Value;
            var icon = tile.FindControl<Panel>("UnitIcon")!;
            icon.Bounds.Width.ShouldBe(64);
            icon.Bounds.Height.ShouldBe(64);
            var iconBottom = icon.TranslatePoint(new Point(0, icon.Bounds.Height), tile)!.Value.Y;

            pilotTop.Y.ShouldBeLessThan(injuriesTop.Y);
            injuriesTop.Y.ShouldBeLessThan(unitNameTop.Y);
            pilotName.Bounds.Width.ShouldBeGreaterThan(unitName.Bounds.Width);
            injuries.Bounds.Width.ShouldBeGreaterThan(unitName.Bounds.Width,
                "the health bar spans the tile under the pilot name");
            injuries.Bounds.Height.ShouldBeLessThanOrEqualTo(4, "the health bar stays thin");
            injuriesTop.X.ShouldBe(pilotTop.X, 0.5, "the health bar starts under the pilot name");
            movementTop.Y.ShouldBeGreaterThan(unitNameTop.Y);
            movementTop.X.ShouldBe(unitNameTop.X, 0.5, "MP belongs under the unit name");
            (tile.Bounds.Height - iconBottom).ShouldBeLessThanOrEqualTo(8,
                "the unit icon fills the tile down to its bottom padding");

            // Armor, structure and heat are shown on the unit token itself; tonnage was dropped too.
            var texts = tile.GetVisualDescendants().OfType<TextBlock>()
                .Select(text => text.Text ?? string.Empty)
                .ToList();
            texts.ShouldNotContain($"{unit.Tonnage}t", "tonnage is not shown in the tile");
            texts.ShouldNotContain($"Heat {unit.CurrentHeat}", "heat is not shown in the tile");
            tile.GetVisualDescendants().OfType<Control>()
                .Where(control => control is ProgressBar or SegmentedProgressBar)
                .ShouldBe([injuries], "only the pilot injury bar remains in the tile");

            tile.FindControl<Path>("NotOperationalMark")!.IsVisible
                .ShouldBeFalse("a fresh unit is operational");

            using var frame = window.CaptureRenderedFrame().ShouldNotBeNull();
            var directory = ScreenshotDirectory();
            Directory.CreateDirectory(directory);
            var screenshotPath = System.IO.Path.Combine(directory, "01-squad-bar-tile-layout.png");
            using (var stream = File.Create(screenshotPath))
            {
                frame.Save(stream, PngBitmapEncoderOptions.Default);
            }
            new FileInfo(screenshotPath).Length.ShouldBeGreaterThan(0);
        }
        finally
        {
            window.Close();
        }
    });

    [Fact]
    public Task PilotHealthBar_IsSplitIntoOneSegmentPerHealthPoint_AndShowsInjuries() => HarnessSession.Run(async () =>
    {
        var (window, view, viewModel) = await ShowBattleMapWithSquad();
        try
        {
            var unit = viewModel.LocalUnits.First();
            var pilot = unit.Pilot!;
            pilot.Hit(2);
            viewModel.NotifyStateChanged();
            Settle(window);

            var tile = Tiles(view).First();
            var healthBar = tile.FindControl<SegmentedProgressBar>("PilotInjuries")!;
            ((int)healthBar.Maximum).ShouldBe(pilot.Health);
            ((int)healthBar.Value).ShouldBe(pilot.Injuries);

            var peer = ControlAutomationPeer.CreatePeerForElement(healthBar).ShouldNotBeNull();
            var rangeProvider = peer.GetProvider<IRangeValueProvider>().ShouldNotBeNull();
            rangeProvider.Value.ShouldBe(pilot.Injuries);
            rangeProvider.Maximum.ShouldBe(pilot.Health);
            rangeProvider.IsReadOnly.ShouldBeTrue();

            using var frame = window.CaptureRenderedFrame().ShouldNotBeNull();
            var pixels = CopyPixels(frame);
            var origin = healthBar.TranslatePoint(new Point(0, 0), window)!.Value;
            var scale = frame.PixelSize.Width / window.Bounds.Width;
            var segments = (int)healthBar.Maximum;
            var segmentWidth = (healthBar.Bounds.Width - healthBar.Gap * (segments - 1)) / segments;
            var y = (int)Math.Round((origin.Y + healthBar.Bounds.Height / 2) * scale);

            var tileOrigin = tile.TranslatePoint(new Point(0, 0), window)!.Value;
            var backgroundX = (int)Math.Round((tileOrigin.X + tile.Bounds.Width - 4) * scale);
            var backgroundPixel = PixelBytes(pixels, frame.PixelSize.Width, backgroundX, y);

            var hitOutlineColor = Color.Parse("#D32F2F");
            var healthyColor = Color.Parse("#6B8E23");
            var healthySegments = segments - pilot.Injuries;
            var outlineY = (int)Math.Floor((origin.Y + healthBar.OutlineThickness / 2) * scale);
            for (var index = 0; index < segments; index++)
            {
                var x = (int)Math.Round(
                    (origin.X + index * (segmentWidth + healthBar.Gap) + segmentWidth / 2) * scale);
                if (index < healthySegments)
                {
                    PixelMatches(pixels, frame.PixelSize.Width, x, y, healthyColor)
                        .ShouldBeTrue($"segment {index} of the pilot health bar is remaining health");
                    continue;
                }

                PixelBytes(pixels, frame.PixelSize.Width, x, y).ShouldBe(backgroundPixel,
                    $"hit segment {index} shows the tile background through its interior");
                PixelMatches(pixels, frame.PixelSize.Width, x, y, healthyColor)
                    .ShouldBeFalse($"hit segment {index} is empty, not filled as healthy");
                PixelMatches(pixels, frame.PixelSize.Width, x, y, hitOutlineColor)
                    .ShouldBeFalse($"hit segment {index} shows the tile background through its interior");
                PixelMatches(pixels, frame.PixelSize.Width, x, outlineY, hitOutlineColor)
                    .ShouldBeTrue($"hit segment {index} keeps its outline");
            }

            var gapX = (int)Math.Round((origin.X + segmentWidth + healthBar.Gap / 2) * scale);
            PixelMatches(pixels, frame.PixelSize.Width, gapX, y, hitOutlineColor)
                .ShouldBeFalse("health points are separated by a gap, not one continuous fill");
            PixelMatches(pixels, frame.PixelSize.Width, gapX, y, healthyColor)
                .ShouldBeFalse("health points are separated by a gap, not one continuous fill");

            Directory.CreateDirectory(ScreenshotDirectory());
            var screenshotPath = System.IO.Path.Combine(
                ScreenshotDirectory(), "04-squad-bar-segmented-injuries.png");
            using (var stream = File.Create(screenshotPath))
            {
                frame.Save(stream, PngBitmapEncoderOptions.Default);
            }
            new FileInfo(screenshotPath).Length.ShouldBeGreaterThan(0);

            var bar = view.FindControl<Border>("SquadBar")!;
            var barOrigin = bar.TranslatePoint(new Point(0, 0), window)!.Value;
            var closeupPath = System.IO.Path.Combine(
                ScreenshotDirectory(), "05-squad-bar-injured-closeup.png");
            SaveRegion(frame, new Rect(barOrigin, bar.Bounds.Size), window.Bounds.Size, closeupPath);
            new FileInfo(closeupPath).Length.ShouldBeGreaterThan(0);
        }
        finally
        {
            window.Close();
        }
    });

    [Fact]
    public Task TileCreatedForAnAlreadyInjuredPilot_ShowsAllInjuries() => HarnessSession.Run(async () =>
    {
        var (window, view, _) = await ShowBattleMapWithSquad(firstPilotInjuries: 3);
        try
        {
            var tile = Tiles(view).First();
            var healthBar = tile.FindControl<SegmentedProgressBar>("PilotInjuries")!;

            ((int)healthBar.Maximum).ShouldBe(6);
            ((int)healthBar.Value).ShouldBe(3,
                "a tile realized after the pilot was already injured keeps all three injuries");
        }
        finally
        {
            window.Close();
        }
    });

    [Fact]
    public Task ClickingATile_SelectsItsUnit_AndOutlinesOnlyThatTile() => HarnessSession.Run(async () =>
    {
        var (window, view, viewModel) = await ShowBattleMapWithSquad();
        try
        {
            viewModel.CurrentState.ShouldBeOfType<EndState>();
            var third = viewModel.LocalUnits.ElementAt(2);
            Tiles(view).ShouldAllBe(tile => !tile.IsActive);

            var map = view.FindControl<HexMap>("MapCanvas").ShouldNotBeNull();
            var before = map.RenderTransform?.Value;

            Click(window, Tiles(view)[2]);

            viewModel.SelectedUnit.ShouldBe(third);
            viewModel.IsRecordSheetExpanded.ShouldBeFalse("a tile click selects, it does not open the sheet");
            (map.RenderTransform?.Value == before).ShouldBeFalse("a tile click brings its unit into view");
            ShouldBeCentredOn(map, third);
            // Asked again: the bar rebuilds its tiles whenever LocalUnits is raised.
            Tiles(view).Select(tile => tile.IsActive).ShouldBe([false, false, true, false]);
        }
        finally
        {
            window.Close();
        }
    });

    [Fact]
    public Task TileOfAnUnavailableUnit_IsDisabledAndGreyed() => HarnessSession.Run(async () =>
    {
        var (window, view, viewModel) = await ShowBattleMapWithSquad();
        try
        {
            var second = viewModel.LocalUnits.ElementAt(1);
            second.Shutdown(new ShutdownData { Reason = ShutdownReason.Heat, Turn = 1 });
            viewModel.NotifyStateChanged();
            Settle(window);

            var tiles = Tiles(view);
            tiles.Select(tile => tile.GetVisualDescendants().OfType<Button>().First().IsEffectivelyEnabled)
                .ShouldBe([true, false, true, true]);
            tiles.Select(tile => tile.GetVisualDescendants().OfType<Border>()
                    .First(border => border.Classes.Contains("tile")).Opacity)
                .ShouldBe([1, 0.45, 1, 1]);
            tiles.Select(tile => tile.FindControl<Path>("NotOperationalMark")!.IsVisible)
                .ShouldBe([false, false, false, false],
                    "a shutdown unit is unavailable, not destroyed, so it is not crossed out");

            using (var frame = window.CaptureRenderedFrame().ShouldNotBeNull())
            {
                Directory.CreateDirectory(ScreenshotDirectory());
                var screenshotPath = System.IO.Path.Combine(
                    ScreenshotDirectory(), "02-squad-bar-shutdown-greyed.png");
                using var stream = File.Create(screenshotPath);
                frame.Save(stream, PngBitmapEncoderOptions.Default);
            }

            Click(window, tiles[1]);

            viewModel.SelectedUnit.ShouldBeNull("a disabled tile does not select its unit");
        }
        finally
        {
            window.Close();
        }
    });

    [Fact]
    public Task TileOfADestroyedUnit_IsCrossedOut() => HarnessSession.Run(async () =>
    {
        var (window, view, viewModel) = await ShowBattleMapWithSquad();
        try
        {
            var second = viewModel.LocalUnits.ElementAt(1);
            second.MarkDestroyed();
            viewModel.NotifyStateChanged();
            Settle(window);

            var tiles = Tiles(view);
            tiles.Select(tile => tile.FindControl<Path>("NotOperationalMark")!.IsVisible)
                .ShouldBe([false, true, false, false], "the bar rebuilds its tiles when the state changes");

            var markBounds = tiles[1]
                .FindControl<Path>("NotOperationalMark")!.Data!.Bounds;
            var icon = tiles[1].FindControl<Panel>("UnitIcon")!;
            markBounds.Center.X.ShouldBe(icon.Bounds.Width / 2, 0.01,
                "the destroyed cross is centered on the unit icon");
            markBounds.Center.Y.ShouldBe(icon.Bounds.Height / 2, 0.01,
                "the destroyed cross is centered on the unit icon");
            markBounds.Width.ShouldBeGreaterThan(icon.Bounds.Width * 0.75,
                "the destroyed cross scales with the unit icon");
            markBounds.Height.ShouldBeGreaterThan(icon.Bounds.Height * 0.75,
                "the destroyed cross scales with the unit icon");

            using (var frame = window.CaptureRenderedFrame().ShouldNotBeNull())
            {
                Directory.CreateDirectory(ScreenshotDirectory());
                var screenshotPath = System.IO.Path.Combine(
                    ScreenshotDirectory(), "03-squad-bar-destroyed-cross.png");
                using var stream = File.Create(screenshotPath);
                frame.Save(stream, PngBitmapEncoderOptions.Default);
            }
        }
        finally
        {
            window.Close();
        }
    });

    [Fact]
    public Task TileIcon_IsTintedAndTurned_LikeTheUnitOnTheMap() => HarnessSession.Run(async () =>
    {
        var (window, view, viewModel) = await ShowBattleMapWithSquad();
        try
        {
            var tiles = Tiles(view);
            var units = viewModel.LocalUnits.ToList();
            units.Select(unit => unit.Facing).Distinct().Count().ShouldBe(4, "the fixture faces each unit differently");
            // The images are decoded off the UI thread, and the tint is cut from them.
            for (var i = 0; i < 100 && tiles.Any(tile => tile.FindControl<Image>("UnitImage")!.Source == null); i++)
            {
                await Task.Delay(50);
                Settle(window);
            }

            for (var i = 0; i < tiles.Count; i++)
            {
                var icon = tiles[i].FindControl<Panel>("UnitIcon").ShouldNotBeNull();
                icon.RenderTransform.ShouldBeOfType<RotateTransform>().Angle.ShouldBe((int)units[i].Facing!.Value * 60);

                var tint = tiles[i].FindControl<Border>("UnitTint").ShouldNotBeNull();
                tint.Background.ShouldBeOfType<SolidColorBrush>().Color.ShouldBe(Color.Parse(units[i].Owner!.Tint));
                ReferenceEquals(tint.OpacityMask.ShouldBeOfType<ImageBrush>().Source,
                        tiles[i].FindControl<Image>("UnitImage")!.Source.ShouldNotBeNull())
                    .ShouldBeTrue("the tint is cut to the shape of the unit image");
            }
        }
        finally
        {
            window.Close();
        }
    });

    [Fact]
    public Task BottomButtons_SitAboveTheSquadBar_OnANarrowScreen() => HarnessSession.Run(async () =>
    {
        var (window, view, _) = await ShowBattleMapWithSquad(width: 430, height: 880);
        try
        {
            var bar = view.FindControl<Border>("SquadBar").ShouldNotBeNull();
            var barTop = bar.TranslatePoint(new Point(0, 0), view)!.Value.Y;

            foreach (var button in view.GetVisualDescendants().OfType<Button>()
                         .Where(b => b.IsEffectivelyVisible && !bar.IsVisualAncestorOf(b)))
            {
                var bottom = button.TranslatePoint(new Point(0, button.Bounds.Height), view)!.Value.Y;
                bottom.ShouldBeLessThanOrEqualTo(barTop, $"{button.Name ?? button.Content} overlaps the squad bar");
            }
        }
        finally
        {
            window.Close();
        }
    });

    [Fact]
    public Task Bar_KeepsPressesOffTheMapBeneathIt() => HarnessSession.Run(async () =>
    {
        var (window, view, _) = await ShowBattleMapWithSquad(width: 430, height: 880);
        try
        {
            var bar = view.FindControl<Border>("SquadBar").ShouldNotBeNull();

            // 2,2 is inside the bar's padding, where no tile covers the map.
            var point = bar.TranslatePoint(new Point(2, 2), window)!.Value;
            window.InputHitTest(point).ShouldBe(bar, "a press on the bar's padding must not reach the map");
        }
        finally
        {
            window.Close();
        }
    });

    [Fact]
    public Task Bar_ScrollsItsTiles_OnANarrowScreen() => HarnessSession.Run(async () =>
    {
        var (window, view, _) = await ShowBattleMapWithSquad(width: 430, height: 880);
        try
        {
            var bar = view.FindControl<Border>("SquadBar").ShouldNotBeNull();
            var scroll = bar.GetVisualDescendants().OfType<ScrollViewer>().First();

            scroll.Extent.Width.ShouldBeGreaterThan(scroll.Viewport.Width,
                "four tiles do not fit a phone width, so the bar has to scroll");
            bar.Bounds.Width.ShouldBeLessThanOrEqualTo(view.Bounds.Width, "the bar stays within the screen");
        }
        finally
        {
            window.Close();
        }
    });

    private static void SaveRegion(Bitmap frame, Rect region, Size windowSize, string path)
    {
        using var stream = new MemoryStream();
        frame.Save(stream, PngBitmapEncoderOptions.Default);
        stream.Position = 0;
        using var source = SKBitmap.Decode(stream).ShouldNotBeNull();
        var scaleX = source.Width / windowSize.Width;
        var scaleY = source.Height / windowSize.Height;
        var crop = new SKRectI(
            (int)Math.Floor(region.X * scaleX),
            (int)Math.Floor(region.Y * scaleY),
            (int)Math.Ceiling(region.Right * scaleX),
            (int)Math.Ceiling(region.Bottom * scaleY));
        using var image = SKImage.FromBitmap(source);
        using var subset = image.Subset(crop).ShouldNotBeNull();
        using var cropped = SKBitmap.FromImage(subset);
        using var data = cropped.Encode(SKEncodedImageFormat.Png, 100);
        File.WriteAllBytes(path, data.ToArray());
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

    private static bool PixelMatches(byte[] pixels, int width, int x, int y, Color color)
    {
        var offset = (y * width + x) * 4;
        var c0 = pixels[offset];
        var c1 = pixels[offset + 1];
        var c2 = pixels[offset + 2];
        return (c0 == color.R && c1 == color.G && c2 == color.B)
               || (c2 == color.R && c1 == color.G && c0 == color.B);
    }

    private static string ScreenshotDirectory()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null)
        {
            if (Directory.Exists(System.IO.Path.Combine(directory.FullName, "data")))
            {
                return System.IO.Path.Combine(directory.FullName, "artifacts", "app-tests", "squad-bar");
            }

            directory = directory.Parent;
        }

        throw new DirectoryNotFoundException("repository root with data/ was not found");
    }

    private static List<SquadUnitTile> Tiles(BattleMapView view) =>
        view.GetVisualDescendants().OfType<SquadUnitTile>().ToList();

    /// <summary>
    /// The unit's hex centre lands in the middle of the visual parent's viewport (the parent clips
    /// the oversized canvas, so it is the visible viewport). Measured where the hex is drawn, which
    /// takes in both the render transform and where layout put the canvas.
    /// </summary>
    private static void ShouldBeCentredOn(HexMap map, IUnit unit)
    {
        var position = unit.Position.ShouldNotBeNull("the unit is deployed");
        var hexCentre = new Point(
            position.Coordinates.H + HexCoordinatesPixelExtensions.HexWidth / 2,
            position.Coordinates.V + HexCoordinatesPixelExtensions.HexHeight / 2);
        var parent = map.GetVisualParent().ShouldNotBeNull();
        var rendered = map.TranslatePoint(hexCentre, parent).ShouldNotBeNull();
        var viewport = parent.Bounds.Size;
        map.Bounds.Position.ShouldNotBe(default, "the fixture's canvas does not start at the viewport's corner");
        rendered.X.ShouldBe(viewport.Width / 2, 0.01, "the unit is centred horizontally");
        rendered.Y.ShouldBe(viewport.Height / 2, 0.01, "the unit is centred vertically");
    }

    private static void Click(Window window, Control control)
    {
        var point = control.TranslatePoint(
            new Point(control.Bounds.Width / 2, control.Bounds.Height / 2), window)!.Value;
        window.MouseDown(point, MouseButton.Left);
        window.MouseUp(point, MouseButton.Left);
        Settle(window);
    }

    private static async Task<(Window Window, BattleMapView View, BattleMapViewModel ViewModel)>
        ShowBattleMapWithSquad(int width = 1280, int height = 800, int firstPilotInjuries = 0)
    {
        var services = ((App)Application.Current!).ServiceProvider!;
        var viewModel = ActivatorUtilities.CreateInstance<BattleMapViewModel>(
            services, new TestDispatcherService());
        var game = CreateClientGame(services);

        var units = (await LocalGameFixture.LoadBundledUnitsAsync(services)).Take(4).ToList();
        var player = new Player(Guid.NewGuid(), "Local", PlayerControlType.Human, "#4A90D9");

        viewModel.Game = game;
        game.SetBattleMap(services.GetRequiredService<IBattleMapFactory>()
            .GenerateMap(12, 10, new SingleTerrainGenerator(12, 10, new ClearTerrain())));
        _ = game.JoinGameWithUnits(player, units, []);
        game.HandleCommand(new JoinGameCommand
        {
            GameOriginId = Guid.NewGuid(),
            PlayerId = player.Id,
            PlayerName = player.Name,
            Tint = player.Tint,
            Units = units,
            PilotAssignments = []
        });

        var hex = 1;
        foreach (var unit in game.Players.SelectMany(p => p.Units))
        {
            var pilot = new MechWarrior("Ann", $"Lee {hex}");
            if (hex == 1 && firstPilotInjuries > 0)
            {
                pilot.Hit(firstPilotInjuries);
            }
            unit.AssignPilot(pilot);
            game.HandleCommand(new DeployUnitCommand
            {
                GameOriginId = Guid.NewGuid(),
                PlayerId = player.Id,
                UnitId = unit.Id,
                Position = new HexCoordinates(hex + 3, hex + 2).ToData(),
                Direction = hex - 1
            });
            hex++;
        }

        // The end phase lets any unit be selected, so a tile click has something to do.
        game.HandleCommand(new ChangePhaseCommand { GameOriginId = Guid.NewGuid(), Phase = PhaseNames.End });
        game.HandleCommand(new ChangeActivePlayerCommand
        {
            GameOriginId = Guid.NewGuid(),
            PlayerId = player.Id,
            UnitsToPlay = 0
        });

        var view = new BattleMapView();
        ((IBaseView)view).ViewModel = viewModel;
        view.DataContext = viewModel;
        var window = new Window { Width = width, Height = height, Content = view };
        window.Show();

        // Unit images and hex tiles are decoded off the UI thread.
        for (var i = 0; i < 15; i++)
        {
            Settle(window);
            await Task.Delay(40);
        }

        Settle(window);
        return (window, view, viewModel);
    }

    private static ClientGame CreateClientGame(IServiceProvider services) =>
        services.GetRequiredService<IGameFactory>()
            .CreateClientGame(services.GetRequiredService<ICommandPublisher>());

    private static void Settle(Window window)
    {
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        Dispatcher.UIThread.RunJobs();
    }
}
