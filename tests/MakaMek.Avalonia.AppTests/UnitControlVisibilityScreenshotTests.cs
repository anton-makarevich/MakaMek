using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Microsoft.Extensions.DependencyInjection;
using Sanet.MakaMek.Avalonia;
using Sanet.MakaMek.Avalonia.Controls;
using Sanet.MakaMek.Avalonia.Views;
using Sanet.MakaMek.Core.Data.Game.Commands.Client;
using Sanet.MakaMek.Core.Data.Game.Commands.Server;
using Sanet.MakaMek.Core.Models.Game.Factories;
using Sanet.MakaMek.Core.Models.Game.Phases;
using Sanet.MakaMek.Core.Models.Game.Players;
using Sanet.MakaMek.Core.Models.Units.Pilots;
using Sanet.MakaMek.Core.Services.Transport;
using Sanet.MakaMek.Map.Factories;
using Sanet.MakaMek.Map.Generators;
using Sanet.MakaMek.Map.Models;
using Sanet.MakaMek.Map.Models.Terrains;
using Sanet.MakaMek.Presentation.ViewModels;
using Sanet.MVVM.Core.Views;
using Shouldly;

namespace MakaMek.Avalonia.AppTests;

/// <summary>
/// Rendered end-to-end evidence that a unit control follows the unit's deployment state: it is
/// visible on the assembled board and hides when the unit loses its position.
/// </summary>
public class UnitControlVisibilityScreenshotTests
{
    [Fact]
    public Task BattleMapView_HidesUnitControl_WhenUnitLeavesBoard() => HarnessSession.Run(async () =>
    {
        var services = ((App)Application.Current!).ServiceProvider!;
        using var dispatcher = new TestDispatcherService();
        var viewModel = ActivatorUtilities.CreateInstance<BattleMapViewModel>(services, dispatcher);
        var game = services.GetRequiredService<IGameFactory>()
            .CreateClientGame(services.GetRequiredService<ICommandPublisher>());
        var unitData = (await LocalGameFixture.LoadBundledUnitsAsync(services))
            .Take(1)
            .Select(unit => unit with { Id = Guid.NewGuid() })
            .ToList();
        var player = new Player(Guid.NewGuid(), "Local", PlayerControlType.Human, "#4A90D9");

        viewModel.Game = game;
        game.SetBattleMap(services.GetRequiredService<IBattleMapFactory>()
            .GenerateMap(10, 8, new SingleTerrainGenerator(10, 8, new ClearTerrain())));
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

        var unit = game.Players.SelectMany(p => p.Units).Single();
        unit.AssignPilot(new MechWarrior("Ann", "Lee"));
        game.HandleCommand(new DeployUnitCommand
        {
            GameOriginId = Guid.NewGuid(),
            PlayerId = player.Id,
            UnitId = unit.Id,
            Position = new HexCoordinates(4, 3).ToData(),
            Direction = 0
        });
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

        try
        {
            window.Show();
            await SettleAsync(window);
            var control = view.GetVisualDescendants().OfType<UnitControl>()
                .Single(candidate => candidate.UnitId == unit.Id);
            var unitImage = UnitImageOf(control);
            await WaitAsync(window, () => control.IsVisible && unitImage.Source is not null);
            control.IsVisible.ShouldBeTrue();
            unitImage.Source.ShouldNotBeNull();
            await SaveEvidenceAsync(window, "01-unit-on-board.png");

            unit.RemoveFromBoard();
            viewModel.NotifyStateChanged();
            await WaitAsync(window, () => !control.IsVisible);

            control.IsVisible.ShouldBeFalse();
            var parent = control.Parent.ShouldNotBeNull();
            parent.ShouldBeAssignableTo<Canvas>();
            var healthBars = ((Canvas)parent).Children.OfType<StackPanel>()
                .Single(panel => panel.Children.OfType<ProgressBar>().Any());
            healthBars.IsVisible.ShouldBeFalse("the whole unit control, including its sibling panels, must hide");
            await SaveEvidenceAsync(window, "02-unit-removed-from-board.png");
        }
        finally
        {
            window.Close();
            viewModel.Dispose();
        }
    });

    private static Image UnitImageOf(UnitControl control) =>
        control.Children.OfType<Image>().First();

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

    private static async Task SaveEvidenceAsync(Window window, string fileName)
    {
        Settle(window);
        using var frame = window.CaptureRenderedFrame().ShouldNotBeNull();
        var directory = Path.Combine(ScreenshotRoot(), "unit-state-visibility");
        Directory.CreateDirectory(directory);
        var path = Path.Combine(directory, fileName);
        using (var stream = File.Create(path))
        {
            frame.Save(stream, PngBitmapEncoderOptions.Default);
        }

        new FileInfo(path).Length.ShouldBeGreaterThan(0);
        await Task.CompletedTask;
    }

    private static string ScreenshotRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null)
        {
            if (Directory.Exists(Path.Combine(directory.FullName, "data")))
            {
                return Path.Combine(directory.FullName, "artifacts", "app-tests");
            }

            directory = directory.Parent;
        }

        throw new DirectoryNotFoundException("repository root with data/ was not found");
    }
}
