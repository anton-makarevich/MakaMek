using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Sanet.MakaMek.Avalonia;
using Sanet.MakaMek.Avalonia.Views;
using Sanet.MakaMek.Core.Data.Game.Commands;
using Sanet.MakaMek.Core.Data.Game.Commands.Client;
using Sanet.MakaMek.Core.Data.Game.Commands.Server;
using Sanet.MakaMek.Core.Models.Game.Factories;
using Sanet.MakaMek.Core.Models.Game.Players;
using Sanet.MakaMek.Core.Services.Transport;
using Sanet.MakaMek.Presentation.ViewModels;
using Shouldly;

namespace MakaMek.Avalonia.AppTests;

public class CommandFeedbackRenderingTests
{
    [Fact]
    public Task OwnRejectedCommand_IsVisibleAndLaterClearedInBattleMap() => HarnessSession.Run(async () =>
    {
        var services = ((App)Application.Current!).ServiceProvider!;
        using var dispatcher = new TestDispatcherService();
        var viewModel = ActivatorUtilities.CreateInstance<BattleMapViewModel>(services, dispatcher);

        JoinGameCommand? sentJoin = null;
        var publisher = Substitute.For<ICommandPublisher>();
        publisher.PublishCommand(Arg.Do<JoinGameCommand>(command => sentJoin = command));
        var game = services.GetRequiredService<IGameFactory>().CreateClientGame(publisher);
        viewModel.Game = game;

        var view = new BattleMapView { DataContext = viewModel };
        var window = new Window { Width = 900, Height = 600, Content = view };
        try
        {
            window.Show();
            Settle(window);
            viewModel.NotifyPhaseAnimationStarted(TimeSpan.FromSeconds(2));
            game.HandleCommand(new TurnIncrementedCommand { GameOriginId = Guid.NewGuid(), TurnNumber = 1 });
            Settle(window);

            var player = new Player(Guid.NewGuid(), "Local", PlayerControlType.Human, "#4A90D9");
            _ = game.JoinGameWithUnits(player, [], []);
            var joinCommand = sentJoin.ShouldNotBeNull();
            game.HandleCommand(new ErrorCommand
            {
                GameOriginId = Guid.NewGuid(),
                IdempotencyKey = joinCommand.IdempotencyKey,
                ErrorCode = ErrorCode.ValidationFailed
            });
            game.HandleCommand(new TurnIncrementedCommand { GameOriginId = Guid.NewGuid(), TurnNumber = 2 });
            Settle(window);

            viewModel.CommandFeedbackLabel.ShouldNotBeNull();
            var feedback = view.GetVisualDescendants()
                .OfType<TextBlock>()
                .SingleOrDefault(textBlock => textBlock.Text == viewModel.CommandFeedbackLabel);
            feedback.ShouldNotBeNull("an own-command rejection should be rendered in BattleMapView");
            feedback.IsVisible.ShouldBeTrue();
            feedback.Bounds.Width.ShouldBeGreaterThan(0);
            feedback.Bounds.Height.ShouldBeGreaterThan(0);
            SaveFrame(window, "01-own-rejection-visible.png");

            await WaitUntilAsync(
                window,
                () => viewModel.CommandFeedbackLabel is null,
                "the later accepted command should clear the replayed rejection");

            viewModel.CommandFeedbackLabel.ShouldBeNull();
            view.GetVisualDescendants().OfType<TextBlock>()
                .ShouldNotContain(textBlock => (textBlock.Text ?? string.Empty)
                    .StartsWith("Rejected:", StringComparison.Ordinal));
            SaveFrame(window, "02-later-accepted-command-clears.png");
        }
        finally
        {
            window.Close();
        }
    });

    private static async Task WaitUntilAsync(Window window, Func<bool> condition, string message)
    {
        for (var attempt = 0; attempt < 300; attempt++)
        {
            Settle(window);
            if (condition()) return;
            await Task.Delay(20);
        }

        condition().ShouldBeTrue(message);
    }

    private static void SaveFrame(Window window, string fileName)
    {
        using var frame = window.CaptureRenderedFrame().ShouldNotBeNull();
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root is not null && !Directory.Exists(Path.Combine(root.FullName, "data")))
            root = root.Parent;
        var screenshotDirectory = Path.Combine(
            root.ShouldNotBeNull().FullName, "artifacts", "app-tests", "command-rejection-feedback");
        Directory.CreateDirectory(screenshotDirectory);
        using var stream = File.Create(Path.Combine(screenshotDirectory, fileName));
        frame.Save(stream, PngBitmapEncoderOptions.Default);
    }

    private static void Settle(Window window)
    {
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        Dispatcher.UIThread.RunJobs();
    }
}
