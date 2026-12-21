using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Sanet.MakaMek.Avalonia;
using Sanet.MakaMek.Avalonia.Controls;
using Sanet.MakaMek.Avalonia.Views;
using Sanet.MakaMek.Core.Data.Game;
using Sanet.MakaMek.Core.Data.Game.Commands.Client;
using Sanet.MakaMek.Core.Data.Game.Commands.Server;
using Sanet.MakaMek.Core.Models.Game;
using Sanet.MakaMek.Core.Models.Game.Dice;
using Sanet.MakaMek.Core.Models.Game.Factories;
using Sanet.MakaMek.Core.Models.Game.Phases;
using Sanet.MakaMek.Core.Models.Game.Players;
using Sanet.MakaMek.Core.Models.Units;
using Sanet.MakaMek.Core.Models.Units.Components.Weapons;
using Sanet.MakaMek.Core.Models.Units.Pilots;
using Sanet.MakaMek.Core.Services.Transport;
using Sanet.MakaMek.Map.Factories;
using Sanet.MakaMek.Map.Generators;
using Sanet.MakaMek.Map.Models;
using Sanet.MakaMek.Map.Models.MovementCosts;
using Sanet.MakaMek.Map.Models.Terrains;
using Sanet.MakaMek.Presentation.UiStates;
using Sanet.MakaMek.Presentation.ViewModels;
using Sanet.MakaMek.Presentation.ViewModels.Wrappers;
using Sanet.MVVM.Core.Views;
using Shouldly;

namespace MakaMek.Avalonia.AppTests;

/// <summary>
/// Renders the real BattleMapView with a declared weapon attack and a movement path on the
/// bundled board, proving both directional indicator families appear in the expected positions and
/// that clearing the phase removes the weapon indicators. Saves rendered frames under
/// artifacts/app-tests/directional-indicators/ as visual evidence.
/// </summary>
public class DirectionalIndicatorRenderingTests
{
    [Fact]
    public Task BattleMapView_RendersMovementAndWeaponIndicators_AndClearsThemOnPhaseEnd() =>
        HarnessSession.Run(async () =>
        {
            var (window, view, viewModel, game, player, opponent, _) =
                await ShowBattleMapWithDeclaredAttack();
            try
            {
                var map = view.GetVisualDescendants().OfType<HexMap>().Single();
                var weaponControls = map.UiLayer.Children.OfType<WeaponAttackIndicatorControl>().ToList();
                var movementControls = map.AmbientBelowLayer.Children.OfType<PathSegmentControl>().ToList();
                weaponControls.Count.ShouldBeGreaterThan(0, "the declared weapons draw attack indicators");
                movementControls.Count.ShouldBe(2, "the two-segment movement path draws two segment controls");
                viewModel.WeaponAttackIndicators.ShouldNotBeNull();
                foreach (var control in weaponControls.Concat<Control>(movementControls))
                {
                    control.IsHitTestVisible.ShouldBeFalse("indicators must not intercept map input");
                    double.IsFinite(control.Width).ShouldBeTrue();
                    double.IsFinite(control.Height).ShouldBeTrue();
                    control.Width.ShouldBeGreaterThan(0);
                    control.Height.ShouldBeGreaterThan(0);
                    var left = Canvas.GetLeft(control);
                    var top = Canvas.GetTop(control);
                    double.IsFinite(left).ShouldBeTrue("the control is placed on the canvas");
                    double.IsFinite(top).ShouldBeTrue("the control is placed on the canvas");
                    left.ShouldBeGreaterThanOrEqualTo(0);
                    top.ShouldBeGreaterThanOrEqualTo(0);
                    (left + control.Width).ShouldBeLessThanOrEqualTo(map.Width);
                    (top + control.Height).ShouldBeLessThanOrEqualTo(map.Height);
                }

                using var withIndicators = window.CaptureRenderedFrame().ShouldNotBeNull();
                SaveBitmap(withIndicators, "01-weapon-and-movement-indicators.png");

                viewModel.HideMovementPath();
                Settle(window);
                map.AmbientBelowLayer.Children.OfType<PathSegmentControl>().ShouldBeEmpty();
                using var weaponOnly = window.CaptureRenderedFrame().ShouldNotBeNull();
                SaveBitmap(weaponOnly, "02-weapon-indicators.png");

                ChangedPixels(withIndicators, weaponOnly).ShouldBeGreaterThan(
                    50, "hiding the movement path must visibly change the rendered board");

                game.HandleCommand(new ChangePhaseCommand
                {
                    GameOriginId = Guid.NewGuid(),
                    Phase = PhaseNames.End
                });
                Settle(window);

                map.UiLayer.Children.OfType<WeaponAttackIndicatorControl>().ShouldBeEmpty(
                    "ending the phase clears the unresolved weapon declaration indicators");
                using var cleared = window.CaptureRenderedFrame().ShouldNotBeNull();
                SaveBitmap(cleared, "03-indicators-cleared.png");
                ChangedPixels(weaponOnly, cleared).ShouldBeGreaterThan(
                    50, "clearing the weapon indicators must visibly change the rendered board");
            }
            finally
            {
                window.Close();
            }
        });

    [Fact]
    public Task DeclaringAndResolvingOneAttack_ReusesUnchangedIndicatorControls() =>
        HarnessSession.Run(async () =>
        {
            var (window, view, viewModel, game, player, _, weapons) =
                await ShowBattleMapWithDeclaredAttack();
            try
            {
                var map = view.GetVisualDescendants().OfType<HexMap>().Single();
                var initial = map.UiLayer.Children.OfType<WeaponAttackIndicatorControl>().ToList();
                initial.Count.ShouldBe(3);
                viewModel.WeaponAttackIndicators.ShouldNotBeNull();

                var attacker = UnitOf(game, player.Id);
                var targetId = viewModel.WeaponAttackIndicators![0].TargetId;
                var extraWeapon = attacker.GetAllComponents<Weapon>()
                    .Where(weapon => weapon.SlotAssignments.Count > 0)
                    .Skip(3)
                    .First();
                game.HandleCommand(new WeaponAttackDeclarationCommand
                {
                    GameOriginId = Guid.NewGuid(),
                    PlayerId = player.Id,
                    UnitId = attacker.Id,
                    WeaponTargets =
                    [
                        new WeaponTargetData
                        {
                            TargetId = targetId,
                            IsPrimaryTarget = true,
                            Weapon = extraWeapon.ToData()
                        }
                    ]
                });
                Settle(window);

                var afterAdd = map.UiLayer.Children.OfType<WeaponAttackIndicatorControl>().ToList();
                afterAdd.Count.ShouldBe(4);
                foreach (var old in initial)
                {
                    afterAdd.Single(control => control.ViewModel.Key == old.ViewModel.Key)
                        .ShouldBeSameAs(old, "adding another declaration must keep the running indicators");
                }

                var resolvedWeapon = weapons[0];
                var assignment = resolvedWeapon.SlotAssignments[0];
                var resolvedKey = new WeaponAttackIndicatorKey(
                    attacker.Id, targetId, assignment.Location, assignment.FirstSlot);
                game.HandleCommand(new WeaponAttackResolutionCommand
                {
                    ResolutionId = Guid.NewGuid(),
                    PlayerId = player.Id,
                    AttackerId = attacker.Id,
                    TargetId = targetId,
                    WeaponData = resolvedWeapon.ToData(),
                    ResolutionData = new AttackResolutionData(
                        ToHitNumber: 7,
                        AttackRoll: [new DiceResult(6)],
                        IsHit: true,
                        AttackDirection: HitDirection.Front,
                        ExternalHeat: 0),
                    GameOriginId = Guid.NewGuid()
                });
                Settle(window);

                var afterResolve = map.UiLayer.Children.OfType<WeaponAttackIndicatorControl>().ToList();
                afterResolve.Count.ShouldBe(3);
                afterResolve.ShouldNotContain(control => control.ViewModel.Key == resolvedKey);
                foreach (var old in initial.Where(control => control.ViewModel.Key != resolvedKey))
                {
                    afterResolve.Single(control => control.ViewModel.Key == old.ViewModel.Key)
                        .ShouldBeSameAs(old, "resolving one declaration must keep the other indicators running");
                }
            }
            finally
            {
                window.Close();
            }
        });

    private static async Task<(Window Window, BattleMapView View, BattleMapViewModel ViewModel,
        ClientGame Game, Player Player, IUnit Opponent, List<Weapon> Weapons)>
        ShowBattleMapWithDeclaredAttack()
    {
        var services = ((App)Application.Current!).ServiceProvider!;
        var viewModel = ActivatorUtilities.CreateInstance<BattleMapViewModel>(
            services, new TestDispatcherService());

        JoinGameCommand? sentJoin = null;
        var publisher = Substitute.For<ICommandPublisher>();
        publisher.PublishCommand(Arg.Do<JoinGameCommand>(command => sentJoin = command));
        var game = services.GetRequiredService<IGameFactory>().CreateClientGame(publisher);

        var atlas = (await LocalGameFixture.LoadBundledUnitsAsync(services))
            .First(unit => unit.Model == "AS7-D");
        var player = new Player(Guid.NewGuid(), "Local", PlayerControlType.Human, "#4A90D9");
        var opponentId = Guid.NewGuid();

        viewModel.Game = game;
        game.SetBattleMap(services.GetRequiredService<IBattleMapFactory>()
            .GenerateMap(12, 10, new SingleTerrainGenerator(12, 10, new ClearTerrain())));
        _ = game.JoinGameWithUnits(player, [atlas with { Id = Guid.NewGuid() }], []);
        game.HandleCommand(sentJoin.ShouldNotBeNull() with { GameOriginId = Guid.NewGuid() });
        game.HandleCommand(new JoinGameCommand
        {
            GameOriginId = Guid.NewGuid(),
            PlayerId = opponentId,
            PlayerName = "Opponent",
            Tint = "#D94A4A",
            Units = [atlas with { Id = Guid.NewGuid() }],
            PilotAssignments = []
        });

        foreach (var owner in game.Players)
        {
            var isLocal = owner.Id == player.Id;
            foreach (var unit in owner.Units)
            {
                unit.AssignPilot(new MechWarrior("Ann", "Lee"));
                game.HandleCommand(new DeployUnitCommand
                {
                    GameOriginId = Guid.NewGuid(),
                    PlayerId = owner.Id,
                    UnitId = unit.Id,
                    Position = new HexCoordinates(5, isLocal ? 6 : 4).ToData(),
                    Direction = isLocal ? 0 : 3
                });
                unit.Move(MovementPath.CreateSingleSegmentPath(unit.Position!), null, true);
            }
        }

        game.HandleCommand(new ChangePhaseCommand
        {
            GameOriginId = Guid.NewGuid(),
            Phase = PhaseNames.WeaponsAttack
        });
        game.HandleCommand(new ChangeActivePlayerCommand
        {
            GameOriginId = Guid.NewGuid(),
            PlayerId = player.Id,
            UnitsToPlay = 1
        });

        var view = new BattleMapView();
        ((IBaseView)view).ViewModel = viewModel;
        view.DataContext = viewModel;
        var window = new Window { Width = 1180, Height = 760, Content = view };
        window.Show();
        Settle(window);

        var state = viewModel.CurrentState.ShouldBeOfType<WeaponsAttackState>();
        state.HandleUnitSelectionFromList(UnitOf(game, player.Id));
        var selectTarget = viewModel.LocalizationService.GetString("Action_SelectTarget");
        state.GetAvailableActions().First(action => action.Label == selectTarget).OnExecute();
        state.HandleUnitSelectionFromList(UnitOf(game, opponentId));
        Settle(window);

        var attacker = UnitOf(game, player.Id);
        var target = UnitOf(game, opponentId);
        var weapons = attacker.GetAllComponents<Weapon>()
            .Where(weapon => weapon.SlotAssignments.Count > 0)
            .Take(3)
            .ToList();
        weapons.ShouldNotBeEmpty("the Atlas has mounted weapons to declare");
        game.HandleCommand(new WeaponAttackDeclarationCommand
        {
            GameOriginId = Guid.NewGuid(),
            PlayerId = player.Id,
            UnitId = attacker.Id,
            WeaponTargets = weapons.Select(weapon => new WeaponTargetData
            {
                TargetId = target.Id,
                IsPrimaryTarget = true,
                Weapon = weapon.ToData()
            }).ToList()
        });

        viewModel.ShowMovementPath(new MovementPath(
            [
                new PathSegment(
                    new HexPosition(new HexCoordinates(6, 6), HexDirection.Top),
                    new HexPosition(new HexCoordinates(7, 6), HexDirection.Top),
                    [new TerrainMovementCost { TerrainId = MakaMekTerrains.Clear, Value = 1 }]),
                new PathSegment(
                    new HexPosition(new HexCoordinates(7, 6), HexDirection.Top),
                    new HexPosition(new HexCoordinates(8, 6), HexDirection.Top),
                    [new TerrainMovementCost { TerrainId = MakaMekTerrains.Clear, Value = 1 }])
            ],
            MovementType.Walk));
        Settle(window);

        return (window, view, viewModel, game, player, target, weapons);
    }

    private static IUnit UnitOf(ClientGame game, Guid playerId) =>
        game.Players.First(player => player.Id == playerId).Units.First();

    private static void Settle(Window window)
    {
        for (var i = 0; i < 4; i++)
        {
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
            Dispatcher.UIThread.RunJobs();
        }
    }

    private static int ChangedPixels(Bitmap first, Bitmap second)
    {
        var a = CopyPixels(first);
        var b = CopyPixels(second);
        var changed = 0;
        for (var i = 0; i + 3 < a.Length && i + 3 < b.Length; i += 4)
        {
            var delta = Math.Abs(a[i] - b[i])
                        + Math.Abs(a[i + 1] - b[i + 1])
                        + Math.Abs(a[i + 2] - b[i + 2]);
            if (delta > 12) changed++;
        }
        return changed;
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

    private static void SaveBitmap(Bitmap bitmap, string fileName)
    {
        var directory = ScreenshotDirectory();
        Directory.CreateDirectory(directory);
        using var stream = File.Create(Path.Combine(directory, fileName));
        bitmap.Save(stream, PngBitmapEncoderOptions.Default);
    }

    private static string ScreenshotDirectory()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null)
        {
            if (Directory.Exists(Path.Combine(directory.FullName, "data")))
            {
                return Path.Combine(directory.FullName, "artifacts", "app-tests", "directional-indicators");
            }
            directory = directory.Parent;
        }
        throw new DirectoryNotFoundException("repository root with data/ was not found");
    }
}
