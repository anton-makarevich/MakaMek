using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Microsoft.Extensions.DependencyInjection;
using Sanet.MakaMek.Avalonia;
using Sanet.MakaMek.Avalonia.Controls;
using Sanet.MakaMek.Avalonia.Views;
using Sanet.MakaMek.Avalonia.Views.EndGame;
using Sanet.MakaMek.Core.Data.Game;
using Sanet.MakaMek.Core.Data.Game.Commands.Client;
using Sanet.MakaMek.Core.Data.Game.Commands.Server;
using Sanet.MakaMek.Core.Data.Units;
using Sanet.MakaMek.Core.Models.Game;
using Sanet.MakaMek.Core.Models.Game.Factories;
using Sanet.MakaMek.Core.Models.Game.Phases;
using Sanet.MakaMek.Core.Models.Game.Players;
using Sanet.MakaMek.Core.Models.Units;
using Sanet.MakaMek.Core.Models.Units.Pilots;
using Sanet.MakaMek.Core.Services.Transport;
using Sanet.MakaMek.Map.Factories;
using Sanet.MakaMek.Map.Data;
using Sanet.MakaMek.Map.Generators;
using Sanet.MakaMek.Map.Models;
using Sanet.MakaMek.Map.Models.MovementCosts;
using Sanet.MakaMek.Map.Models.Terrains;
using Sanet.MakaMek.Presentation.ViewModels;
using Sanet.MVVM.Core.Views;
using Shouldly;

namespace MakaMek.Avalonia.AppTests;

/// <summary>
/// Rendered end-to-end evidence that damaged previews and prone renderings are composed from the
/// shipped package masks. Uses the real Skia renderer and the repository's bundled unit packages.
/// </summary>
public class UnitDamagePreviewScreenshotTests
{
    [Fact]
    public Task SquadBar_ShowsDamageOnThePreview() => HarnessSession.Run(async () =>
    {
        var (window, view, viewModel, _, _) = await ShowBattleMapWithSquad();
        try
        {
            var unit = viewModel.LocalUnits.First();
            DamageUnit(unit);

            viewModel.NotifyStateChanged();
            Settle(window);
            await WaitAsync(window, () => view.GetVisualDescendants().OfType<SquadUnitTile>()
                .Any(candidate => ReferenceEquals(candidate.DataContext, unit)
                                  && candidate.FindControl<Image>("DamageOverlay")?.Source is not null));

            var tile = view.GetVisualDescendants().OfType<SquadUnitTile>()
                .First(candidate => ReferenceEquals(candidate.DataContext, unit));
            tile.FindControl<Image>("DamageOverlay")!.Source.ShouldNotBeNull();
            await SaveEvidenceAsync(window, view, "01-squad-bar-damaged-preview.png", "SquadBar");
        }
        finally
        {
            window.Close();
        }
    });

    [Fact]
    public Task BattleMap_ShowsBlackenedLimbOnStandingTopDown() => HarnessSession.Run(async () =>
    {
        var (window, view, viewModel, _, _) = await ShowBattleMapWithSquad();
        try
        {
            var unit = viewModel.LocalUnits.First();
            if (unit.Parts.TryGetValue(PartLocation.LeftArm, out var leftArm))
            {
                leftArm.ApplyDamage(leftArm.MaxArmor + leftArm.MaxStructure, HitDirection.Front);
            }

            viewModel.NotifyStateChanged();
            var control = view.GetVisualDescendants().OfType<UnitControl>()
                .First(candidate => candidate.UnitId == unit.Id);
            await WaitAsync(window, () => OverlaySourceOf(control) is not null);

            OverlaySourceOf(control).ShouldNotBeNull();
            await SaveEvidenceAsync(window, view, "05-battle-map-top-down-blackened-limb.png", "SquadBar");
            await SaveControlEvidenceAsync(window, control, "06-top-down-unit-closeup.png");
        }
        finally
        {
            window.Close();
        }
    });

    [Fact]
    public Task BattleMap_ShowsProgressiveDamageOnStandingTopDown() => HarnessSession.Run(async () =>
    {
        var (window, view, viewModel, _, _) = await ShowBattleMapWithSquad();
        try
        {
            var unit = viewModel.LocalUnits.First();
            var centerTorso = unit.Parts[PartLocation.CenterTorso];
            centerTorso.ApplyDamage(1, HitDirection.Front);

            viewModel.NotifyStateChanged();
            var control = view.GetVisualDescendants().OfType<UnitControl>()
                .First(candidate => candidate.UnitId == unit.Id);
            await WaitAsync(window, () => OverlaySourceOf(control) is not null);

            OverlaySourceOf(control).ShouldNotBeNull();
            await SaveEvidenceAsync(window, view,
                "07-battle-map-top-down-progressive-damage.png", "SquadBar");
            await SaveControlEvidenceAsync(window, control, "08-top-down-progressive-damage-closeup.png");
        }
        finally
        {
            window.Close();
        }
    });

    [Fact]
    public Task BattleMap_ShowsProgressiveDamageOnAnimatedWalkFrames() => HarnessSession.Run(async () =>
    {
        var (window, view, viewModel, _, _) = await ShowBattleMapWithSquad();
        try
        {
            var unit = viewModel.LocalUnits.First();
            unit.Parts[PartLocation.CenterTorso].ApplyDamage(1, HitDirection.Front);
            viewModel.NotifyStateChanged();
            var control = view.GetVisualDescendants().OfType<UnitControl>()
                .First(candidate => candidate.UnitId == unit.Id);
            await WaitAsync(window, () => OverlaySourceOf(control) is Bitmap);
            OverlaySourceOf(control).ShouldNotBeNull();

            var origin = unit.Position
                ?? throw new InvalidOperationException("The deployed unit has no position.");
            var destination = new HexPosition(
                new HexCoordinates((int)origin.Coordinates.H + 1, (int)origin.Coordinates.V),
                origin.Facing);
            control.OnMoveCommand(new MoveUnitCommand
            {
                GameOriginId = Guid.NewGuid(),
                UnitId = unit.Id,
                PlayerId = Guid.Empty,
                MovementType = MovementType.Walk,
                IsCompleted = true,
                MovementPath =
                [
                    new PathSegmentData
                    {
                        From = origin.ToData(),
                        To = destination.ToData(),
                        Costs =
                        [
                            new TerrainMovementCost
                            {
                                TerrainId = MakaMekTerrains.Clear,
                                Value = 1
                            }
                        ]
                    }
                ]
            });

            await WaitAsync(window, () =>
                UnitImageSourceOf(control) is CroppedBitmap &&
                OverlaySourceOf(control) is CroppedBitmap);

            UnitImageSourceOf(control).ShouldBeAssignableTo<CroppedBitmap>();
            OverlaySourceOf(control).ShouldBeAssignableTo<CroppedBitmap>();
            await SaveEvidenceAsync(window, view,
                "09-battle-map-top-down-animated-progressive-damage.png", "SquadBar");
        }
        finally
        {
            window.Close();
        }
    });

    [Fact]
    public Task BattleMap_ShowsDamageOnProneRearRendering() => HarnessSession.Run(async () =>
    {
        var (window, view, viewModel, _, _) = await ShowBattleMapWithSquad();
        try
        {
            var unit = viewModel.LocalUnits.First();
            unit.Parts[PartLocation.CenterTorso].ApplyDamage(2, HitDirection.Rear);
            if (unit.Parts.TryGetValue(PartLocation.LeftArm, out var leftArm))
            {
                leftArm.ApplyDamage(leftArm.MaxArmor + leftArm.MaxStructure, HitDirection.Front);
            }

            if (unit is Sanet.MakaMek.Core.Models.Units.Mechs.Mech mech)
            {
                mech.SetProne();
            }

            viewModel.NotifyStateChanged();
            var control = view.GetVisualDescendants().OfType<UnitControl>()
                .First(candidate => candidate.UnitId == unit.Id);
            await WaitAsync(window, () => OverlaySourceOf(control) is not null);

            OverlaySourceOf(control).ShouldNotBeNull();
            await SaveEvidenceAsync(window, view, "03-battle-map-prone-damaged.png", "SquadBar");
            await SaveControlEvidenceAsync(window, control, "04-prone-unit-closeup.png");
        }
        finally
        {
            window.Close();
        }
    });

    [Fact]
    public Task EndGameScreen_ShowsDamageFromTheUnitState() => HarnessSession.Run(async () =>
    {
        var services = ((App)Application.Current!).ServiceProvider!;
        var (_, _, _, game, units) = await CreateDeployedGame();
        try
        {
            var damagedUnit = game.Players.SelectMany(player => player.Units).First();
            var pristineUnit = game.Players.SelectMany(player => player.Units).Skip(1).First();
            DamageUnit(damagedUnit);

            var endGameViewModel = ActivatorUtilities.CreateInstance<EndGameViewModel>(services);
            endGameViewModel.Initialize(game, GameEndReason.Victory);

            var view = new EndGameView();
            ((IBaseView)view).ViewModel = endGameViewModel;
            view.DataContext = endGameViewModel;
            var window = new Window { Width = 900, Height = 600, Content = view };
            try
            {
                window.Show();
                await WaitAsync(window, () =>
                    view.GetVisualDescendants().OfType<UnitItemControl>()
                        .Any(control => control.FindControl<Image>("DamageOverlay")?.Source is not null));

                var cards = view.GetVisualDescendants().OfType<UnitItemControl>().ToList();
                cards.Any(card => card.FindControl<Image>("DamageOverlay")?.Source is not null)
                    .ShouldBeTrue("the damaged end-game unit shows its damage");
                cards.Any(card => card.FindControl<Image>("DamageOverlay")?.Source is null)
                    .ShouldBeTrue("the pristine end-game unit stays unchanged");
                await SaveEvidenceAsync(window, view, "02-end-game-damaged-card.png", "EndGame");
            }
            finally
            {
                window.Close();
            }
        }
        finally
        {
            game.Dispose();
        }
    });

    private static void DamageUnit(IUnit unit)
    {
        if (unit.Parts.TryGetValue(PartLocation.LeftArm, out var leftArm))
        {
            leftArm.ApplyDamage(leftArm.MaxArmor + leftArm.MaxStructure, HitDirection.Front);
        }

        if (unit.Parts.TryGetValue(PartLocation.CenterTorso, out var centerTorso))
        {
            centerTorso.ApplyDamage(2, HitDirection.Front);
        }
    }

    private static IImage? UnitImageSourceOf(UnitControl control) =>
        control.Children.OfType<Image>().First().Source;

    private static IImage? OverlaySourceOf(UnitControl control) =>
        control.Children.OfType<Image>().Skip(1).First().Source;

    private static async Task<(Window Window, BattleMapView View, BattleMapViewModel ViewModel,
        ClientGame Game, IReadOnlyList<UnitData> UnitData)> CreateDeployedGame(
        int width = 1280, int height = 800)
    {
        var services = ((App)Application.Current!).ServiceProvider!;
        var viewModel = ActivatorUtilities.CreateInstance<BattleMapViewModel>(
            services, new TestDispatcherService());
        var game = services.GetRequiredService<IGameFactory>()
            .CreateClientGame(services.GetRequiredService<ICommandPublisher>());
        var unitData = (await LocalGameFixture.LoadBundledUnitsAsync(services))
            .Take(2)
            .Select(unit => unit with { Id = Guid.NewGuid() })
            .ToList();
        var player = new Player(Guid.NewGuid(), "Local", PlayerControlType.Human, "#4A90D9");

        viewModel.Game = game;
        game.SetBattleMap(services.GetRequiredService<IBattleMapFactory>()
            .GenerateMap(12, 10, new SingleTerrainGenerator(12, 10, new ClearTerrain())));
        _ = game.JoinGameWithUnits(player, unitData, []);
        game.HandleCommand(new JoinGameCommand
        {
            GameOriginId = Guid.NewGuid(),
            PlayerId = player.Id,
            PlayerName = player.Name,
            Tint = player.Tint,
            Units = unitData,
            PilotAssignments = []
        });

        var hex = 1;
        foreach (var unit in game.Players.SelectMany(p => p.Units))
        {
            unit.AssignPilot(new MechWarrior("Ann", $"Lee {hex}"));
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
        await SettleAsync(window);
        return (window, view, viewModel, game, unitData);
    }

    private static async Task<(Window Window, BattleMapView View, BattleMapViewModel ViewModel,
        ClientGame Game, IReadOnlyList<UnitData> UnitData)> ShowBattleMapWithSquad()
    {
        var services = ((App)Application.Current!).ServiceProvider!;
        var viewModel = ActivatorUtilities.CreateInstance<BattleMapViewModel>(
            services, new TestDispatcherService());
        var game = services.GetRequiredService<IGameFactory>()
            .CreateClientGame(services.GetRequiredService<ICommandPublisher>());
        var unitData = (await LocalGameFixture.LoadBundledUnitsAsync(services))
            .Take(4)
            .Select(unit => unit with { Id = Guid.NewGuid() })
            .ToList();
        var player = new Player(Guid.NewGuid(), "Local", PlayerControlType.Human, "#4A90D9");

        viewModel.Game = game;
        game.SetBattleMap(services.GetRequiredService<IBattleMapFactory>()
            .GenerateMap(12, 10, new SingleTerrainGenerator(12, 10, new ClearTerrain())));
        _ = game.JoinGameWithUnits(player, unitData, []);
        game.HandleCommand(new JoinGameCommand
        {
            GameOriginId = Guid.NewGuid(),
            PlayerId = player.Id,
            PlayerName = player.Name,
            Tint = player.Tint,
            Units = unitData,
            PilotAssignments = []
        });

        var hex = 1;
        foreach (var unit in game.Players.SelectMany(p => p.Units))
        {
            unit.AssignPilot(new MechWarrior("Ann", $"Lee {hex}"));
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
        var window = new Window { Width = 1280, Height = 800, Content = view };
        window.Show();
        await SettleAsync(window);
        return (window, view, viewModel, game, unitData);
    }

    private static async Task WaitAsync(Window window, Func<bool> condition)
    {
        for (var attempt = 0; attempt < 300; attempt++)
        {
            Settle(window);
            if (condition()) return;
            await Task.Delay(20);
        }

        condition().ShouldBeTrue();
    }

    private static async Task SettleAsync(Window window)
    {
        for (var i = 0; i < 15; i++)
        {
            Settle(window);
            await Task.Delay(40);
        }

        Settle(window);
    }

    private static void Settle(Window window)
    {
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        Dispatcher.UIThread.RunJobs();
    }

    private static async Task SaveEvidenceAsync(
        Window window, Control root, string fileName, string folder)
    {
        Settle(window);
        using var frame = window.CaptureRenderedFrame().ShouldNotBeNull();
        var directory = System.IO.Path.Combine(ScreenshotRoot(), folder);
        Directory.CreateDirectory(directory);
        var path = System.IO.Path.Combine(directory, fileName);
        using (var stream = File.Create(path))
        {
            frame.Save(stream, PngBitmapEncoderOptions.Default);
        }

        new FileInfo(path).Length.ShouldBeGreaterThan(0);
    }

    private static async Task SaveControlEvidenceAsync(Window window, Control control, string fileName)
    {
        Settle(window);
        using var frame = window.CaptureRenderedFrame().ShouldNotBeNull();
        var origin = control.TranslatePoint(new Point(0, 0), window)!.Value;
        var directory = System.IO.Path.Combine(ScreenshotRoot(), "SquadBar");
        Directory.CreateDirectory(directory);
        var path = System.IO.Path.Combine(directory, fileName);
        SaveRegion(frame, new Rect(origin, control.Bounds.Size), window.Bounds.Size, path);
        new FileInfo(path).Length.ShouldBeGreaterThan(0);
        await Task.CompletedTask;
    }

    private static void SaveRegion(Bitmap frame, Rect region, Size windowSize, string path)
    {
        using var stream = new MemoryStream();
        frame.Save(stream, PngBitmapEncoderOptions.Default);
        stream.Position = 0;
        using var source = SkiaSharp.SKBitmap.Decode(stream).ShouldNotBeNull();
        var scaleX = source.Width / windowSize.Width;
        var scaleY = source.Height / windowSize.Height;
        var crop = new SkiaSharp.SKRectI(
            (int)Math.Floor(region.X * scaleX),
            (int)Math.Floor(region.Y * scaleY),
            (int)Math.Ceiling(region.Right * scaleX),
            (int)Math.Ceiling(region.Bottom * scaleY));
        using var image = SkiaSharp.SKImage.FromBitmap(source);
        using var subset = image.Subset(crop).ShouldNotBeNull();
        using var cropped = SkiaSharp.SKBitmap.FromImage(subset);
        using var data = cropped.Encode(SkiaSharp.SKEncodedImageFormat.Png, 100);
        File.WriteAllBytes(path, data.ToArray());
    }

    private static string ScreenshotRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null)
        {
            if (Directory.Exists(System.IO.Path.Combine(directory.FullName, "data")))
            {
                return System.IO.Path.Combine(directory.FullName, "artifacts", "app-tests", "unit-damage-preview");
            }

            directory = directory.Parent;
        }

        throw new DirectoryNotFoundException("repository root with data/ was not found");
    }
}
