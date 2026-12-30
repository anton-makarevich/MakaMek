using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Microsoft.Extensions.DependencyInjection;
using Sanet.MakaMek.Avalonia.Controls;
using NSubstitute;
using Sanet.MakaMek.Avalonia;
using Sanet.MakaMek.Avalonia.Views;
using Sanet.MakaMek.Core.Data.Game.Commands.Client;
using Sanet.MakaMek.Core.Data.Game.Commands.Server;
using Sanet.MakaMek.Core.Models.Game.Factories;
using Sanet.MakaMek.Core.Models.Game.Phases;
using Sanet.MakaMek.Core.Models.Game.Players;
using Sanet.MakaMek.Core.Models.Units.Mechs;
using Sanet.MakaMek.Core.Models.Units.Pilots;
using Sanet.MakaMek.Core.Services.Transport;
using Sanet.MakaMek.Map.Factories;
using Sanet.MakaMek.Map.Generators;
using Sanet.MakaMek.Map.Models;
using Sanet.MakaMek.Map.Models.Terrains;
using Sanet.MakaMek.Presentation.Models.Highlights;
using Sanet.MakaMek.Presentation.UiStates;
using Sanet.MakaMek.Presentation.ViewModels;
using Sanet.MVVM.Core.Views;
using Shouldly;

namespace MakaMek.Avalonia.AppTests;

/// <summary>
/// Drives a prone 'Mech's facing change in the real BattleMapView and proves the board no longer
/// highlights neighbouring hexes (Total Warfare, p. 49). Saves the frames under
/// artifacts/app-tests/prone-movement/ as visual evidence.
/// </summary>
public class ProneMovementScreenshotTests
{
    [Fact]
    public Task ProneMech_RotatingInHex_HighlightsNoOtherHexes_AndConfirmsWithPlainLabel() =>
        HarnessSession.Run(async () =>
        {
            var services = ((App)Application.Current!).ServiceProvider!;
            using var dispatcher = new TestDispatcherService();
            var viewModel = ActivatorUtilities.CreateInstance<BattleMapViewModel>(services, dispatcher);

            JoinGameCommand? sentJoin = null;
            var publisher = Substitute.For<ICommandPublisher>();
            publisher.PublishCommand(Arg.Do<JoinGameCommand>(command => sentJoin = command));
            var game = services.GetRequiredService<IGameFactory>().CreateClientGame(publisher);
            var unitData = (await LocalGameFixture.LoadBundledUnitsAsync(services))
                .First(unit => unit.Model == "SHD-2H");
            var player = new Player(Guid.NewGuid(), "Local", PlayerControlType.Human, "#4A90D9");

            viewModel.Game = game;
            game.SetBattleMap(services.GetRequiredService<IBattleMapFactory>()
                .GenerateMap(17, 17, new SingleTerrainGenerator(17, 17, new ClearTerrain())));
            _ = game.JoinGameWithUnits(player, [unitData with { Id = Guid.NewGuid() }], []);
            game.HandleCommand(sentJoin.ShouldNotBeNull() with { GameOriginId = Guid.NewGuid() });

            var unit = game.Players.Single().Units.Single();
            unit.AssignPilot(new MechWarrior("Ann", "Lee"));
            var mech = unit.ShouldBeAssignableTo<Mech>();
            var origin = new HexCoordinates(9, 9);
            game.HandleCommand(new DeployUnitCommand
            {
                GameOriginId = Guid.NewGuid(),
                PlayerId = player.Id,
                UnitId = unit.Id,
                Position = origin.ToData(),
                Direction = (int)HexDirection.Top
            });
            game.HandleCommand(new ChangePhaseCommand
            {
                GameOriginId = Guid.NewGuid(),
                Phase = PhaseNames.Movement
            });
            game.HandleCommand(new ChangeActivePlayerCommand
            {
                GameOriginId = Guid.NewGuid(),
                PlayerId = player.Id,
                UnitsToPlay = 1
            });
            mech.SetProne();
            viewModel.HexConfiguration.ShowHighlightLabels = true;

            var view = new BattleMapView();
            ((IBaseView)view).ViewModel = viewModel;
            view.DataContext = viewModel;
            var window = new Window { Width = 1400, Height = 1400, Content = view };
            try
            {
                window.Show();
                for (var i = 0; i < 20; i++)
                {
                    Settle(window);
                    await Task.Delay(30);
                }

                var state = viewModel.CurrentState.ShouldBeOfType<MovementState>();
                state.HandleHexSelection(new Hex(origin));
                Settle(window);
                state.CurrentMovementStep.ShouldBe(MovementStep.SelectingMovementType);
                viewModel.SelectedUnit.ShouldBe(mech);
                viewModel.Highlights.GetAll().Values
                    .SelectMany(highlights => highlights)
                    .OfType<MovementReachableHighlight>()
                    .ShouldBeEmpty("a prone mech cannot be highlighted as able to reach another hex");
                SaveFrame(window, "01-prone-mech-selected.png");

                var changeFacing = state.GetAvailableActions()
                    .First(action => action.Label.Contains("Change Facing"));
                changeFacing.OnExecute();
                Settle(window);
                state.CurrentMovementStep.ShouldBe(MovementStep.SelectingDirection);
                viewModel.IsDirectionSelectorVisible.ShouldBeTrue();
                viewModel.DirectionSelectorPosition.ShouldBe(origin);
                var directions = viewModel.AvailableDirections.ShouldNotBeNull();
                directions.ShouldNotBeEmpty();
                var directionSelector = view.GetVisualDescendants().OfType<DirectionSelector>().Single();
                directionSelector.IsVisible.ShouldBeTrue();
                directionSelector.IsEffectivelyVisible.ShouldBeTrue();
                SaveFrame(window, "02-change-facing-directions.png");

                var topRightButton = directionSelector.FindControl<Button>("TopRightButton").ShouldNotBeNull();
                topRightButton.IsVisible.ShouldBeTrue();
                topRightButton.IsEffectivelyVisible.ShouldBeTrue();
                Click(window, topRightButton);
                state.CurrentMovementStep.ShouldBe(MovementStep.ConfirmMovement);
                state.ActionLabel.ShouldBe("Confirm movement");
                viewModel.MovementPath.ShouldNotBeNull();
                viewModel.MovementPath.Last().To.Coordinates.ShouldBe(origin);
                viewModel.Highlights.GetAll().Values
                    .SelectMany(highlights => highlights)
                    .OfType<MovementReachableHighlight>()
                    .ShouldBeEmpty("rotating in place leaves no reachable hexes highlighted");
                SaveFrame(window, "03-prone-rotation-confirmed.png");

                state.HandleHexSelection(new Hex(new HexCoordinates(9, 7)));
                Settle(window);
                state.CurrentMovementStep.ShouldBe(MovementStep.ConfirmMovement);
                state.ActionLabel.ShouldBe("Confirm movement");
                viewModel.MovementPath.Last().To.Coordinates.ShouldBe(origin);
                SaveFrame(window, "04-other-hex-click-ignored.png");
            }
            finally
            {
                viewModel.Dispose();
                window.Close();
            }
        });

    private static void Settle(Window window)
    {
        for (var i = 0; i < 4; i++)
        {
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        }
        Dispatcher.UIThread.RunJobs();
    }

    private static void Click(Window window, Control control)
    {
        var point = control.TranslatePoint(
            new Point(control.Bounds.Width / 2, control.Bounds.Height / 2), window)!.Value;
        window.MouseDown(point, MouseButton.Left);
        window.MouseUp(point, MouseButton.Left);
        Settle(window);
    }

    private static void SaveFrame(Window window, string fileName)
    {
        using var frame = window.CaptureRenderedFrame().ShouldNotBeNull();
        var directory = ScreenshotDirectory();
        Directory.CreateDirectory(directory);
        var path = Path.Combine(directory, fileName);
        using (var stream = File.Create(path))
        {
            frame.Save(stream, PngBitmapEncoderOptions.Default);
        }
        new FileInfo(path).Length.ShouldBeGreaterThan(0);
    }

    private static string ScreenshotDirectory()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null)
        {
            if (Directory.Exists(Path.Combine(directory.FullName, "data")))
            {
                return Path.Combine(directory.FullName, "artifacts", "app-tests", "prone-movement");
            }

            directory = directory.Parent;
        }

        throw new DirectoryNotFoundException("repository root with data/ was not found");
    }
}
