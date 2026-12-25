using System.Reflection;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Microsoft.Extensions.DependencyInjection;
using Sanet.MakaMek.Avalonia;
using Sanet.MakaMek.Avalonia.Views.StartNewGame.Fragments;
using Sanet.MakaMek.Core.Models.Game.Players;
using Sanet.MakaMek.Presentation.ViewModels;
using Sanet.MakaMek.Presentation.ViewModels.Setup;
using Shouldly;

namespace MakaMek.Avalonia.AppTests;

/// <summary>
/// Renders the real network setup fragment and proves the multiplayer enable button is disabled
/// with a visible explanation after a player has joined the lobby.
/// </summary>
public class NetworkFragmentMultiplayerLockTests
{
    [Fact]
    public Task EnableMultiplayer_AfterPlayerJoins_ShowsDisabledReason() => HarnessSession.Run(async () =>
    {
        var services = ((App)Application.Current!).ServiceProvider!;
        var session = services.GetRequiredService<GameSetupSession>();
        var viewModel = ActivatorUtilities.CreateInstance<StartNewGameViewModel>(services, session);
        var fragment = new NetworkFragment { DataContext = viewModel };
        var window = new Window
        {
            Width = 360,
            Height = 640,
            Content = fragment
        };

        try
        {
            window.Show();
            await WaitUntilAsync(window,
                () => fragment.GetVisualDescendants().OfType<Button>()
                    .Any(b => b.Command == viewModel.EnableMultiplayerCommand),
                "the enable multiplayer button should be rendered");

            var button = fragment.GetVisualDescendants().OfType<Button>()
                .Single(b => b.Command == viewModel.EnableMultiplayerCommand);
            var status = fragment.FindControl<TextBlock>("HostingStatusText").ShouldNotBeNull();
            const string expectedReason = "Multiplayer cannot be enabled after a player has joined.";

            button.IsVisible.ShouldBeTrue();
            viewModel.EnableMultiplayerCommand.CanExecute(null).ShouldBeTrue();
            viewModel.HostingStatusText.ShouldBeEmpty();
            status.Text.ShouldBeEmpty();
            SaveFrame(window, "01-before-join-enabled.png");

            if (session.Players.Count == 0)
            {
                viewModel.AddPlayerCommand!.Execute(null);
            }
            await WaitUntilAsync(window, () => session.Players.Count > 0, "a local player should be added");
            session.Players.First().Player.Status = PlayerStatus.Joined;

            var controllerField = typeof(StartNewGameViewModel).GetField("_controller",
                BindingFlags.Instance | BindingFlags.NonPublic);
            controllerField.ShouldNotBeNull();
            var controller = controllerField.GetValue(viewModel).ShouldNotBeNull();
            var refresh = controller.GetType().GetMethod("RefreshMultiplayerAvailability",
                BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
            refresh.ShouldNotBeNull();
            refresh.Invoke(controller, null);

            await WaitUntilAsync(window,
                () => !viewModel.EnableMultiplayerCommand.CanExecute(null)
                      && viewModel.HostingStatusText == expectedReason,
                "joining should disable multiplayer and expose the explanation");

            Settle(window);
            status.Text.ShouldBe(expectedReason);
            button.IsEffectivelyEnabled.ShouldBeFalse();
            status.Bounds.Width.ShouldBeGreaterThan(0);
            status.Bounds.Width.ShouldBeLessThanOrEqualTo(window.ClientSize.Width + 0.5);
            SaveFrame(window, "02-after-join-disabled-with-reason.png");

            window.Width = 320;
            Settle(window);
            status.Text.ShouldBe(expectedReason);
            status.Bounds.Width.ShouldBeLessThanOrEqualTo(window.ClientSize.Width + 0.5);
            SaveFrame(window, "03-after-join-narrow.png");
        }
        finally
        {
            viewModel.Dispose();
            window.Close();
        }
    });

    private static void SaveFrame(Window window, string fileName)
    {
        Settle(window);
        var root = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../../"));
        var output = Path.Combine(root, "artifacts", "app-tests", "network-multiplayer-lock", fileName);
        Directory.CreateDirectory(Path.GetDirectoryName(output)!);
        using var frame = window.CaptureRenderedFrame().ShouldNotBeNull($"frame should render for {fileName}");
        using var stream = File.Create(output);
        frame.Save(stream, PngBitmapEncoderOptions.Default);
    }

    private static async Task WaitUntilAsync(Window window, Func<bool> condition, string message)
    {
        for (var attempt = 0; attempt < 300; attempt++)
        {
            Dispatcher.UIThread.RunJobs();
            if (condition()) return;
            await Task.Delay(20);
            window.UpdateLayout();
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
            Dispatcher.UIThread.RunJobs();
        }

        condition().ShouldBeTrue(message);
    }

    private static void Settle(Window window)
    {
        for (var i = 0; i < 4; i++)
        {
            window.UpdateLayout();
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
            Dispatcher.UIThread.RunJobs();
        }
    }
}
