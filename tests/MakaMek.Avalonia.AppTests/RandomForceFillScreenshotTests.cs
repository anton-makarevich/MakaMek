using System.Runtime.InteropServices;
using System.Windows.Input;
using AsyncAwaitBestPractices.MVVM;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Microsoft.Extensions.DependencyInjection;
using Sanet.MakaMek.Avalonia;
using Sanet.MakaMek.Avalonia.Views.StartNewGame.Fragments;
using Sanet.MakaMek.Presentation.ViewModels;
using Sanet.MakaMek.Presentation.ViewModels.Setup;
using Shouldly;

namespace MakaMek.Avalonia.AppTests;

/// <summary>
/// Drives the real shared players fragment and the random-fill button through the assembled app.
/// The rendered frames prove that the add-unit action keeps its full card when alone, collapses above
/// the vertically stacked random-fill card once a BV limit makes random fill available, and that
/// executing its bound command stages a force inside the remaining budget.
/// </summary>
public class RandomForceFillScreenshotTests
{
    [Fact]
    public Task RandomFillButton_StagesForceWithinBudget_RealPlayersFragment() => HarnessSession.Run(async () =>
    {
        var services = ((App)Application.Current!).ServiceProvider!;
        var session = services.GetRequiredService<GameSetupSession>();
        var viewModel = ActivatorUtilities.CreateInstance<StartNewGameViewModel>(services, session);
        var fragment = new PlayersFragment { DataContext = viewModel };
        var window = new Window
        {
            Width = 900,
            Height = 720,
            Content = fragment
        };

        try
        {
            await session.LoadAvailableUnitsAsync();
            session.AvailableUnits.ShouldNotBeEmpty("the local unit pack should provide a catalogue");
            await ((IAsyncCommand)viewModel.AddPlayerCommand!).ExecuteAsync();

            var player = session.Players.ShouldHaveSingleItem();
            window.Show();
            await WaitUntilAsync(window, () =>
                    FindVisibleButton(fragment, player.ShowAvailableUnitsCommand) is not null,
                "the add-unit action should be available for a local player");
            var addButton = FindVisibleButton(fragment, player.ShowAvailableUnitsCommand)!;
            addButton.IsEnabled.ShouldBeTrue();
            addButton.Bounds.Height.ShouldBe(84, 0.5);
            FindCard(fragment, "addUnitCard").Bounds.Height.ShouldBe(120, 0.5);
            FindVisibleButton(fragment, player.AddRandomUnitsCommand)
                .ShouldBeNull("random fill should be hidden without a BV limit");
            SaveFrame(window, "01-add-unit-only.png");

            viewModel.IsBattleValueLimitEnabled = true;
            viewModel.BattleValueLimit = 1000;
            await WaitUntilAsync(window, () =>
                    player.CanAddRandomUnits
                    && FindVisibleButton(fragment, player.AddRandomUnitsCommand) is not null,
                "the random-fill action should be available for a local player in a limited lobby");
            Settle(window);

            var randomButton = FindVisibleButton(fragment, player.AddRandomUnitsCommand)!;
            randomButton.IsEnabled.ShouldBeTrue();
            var addIcon = addButton.GetVisualDescendants().OfType<TextBlock>().Single();
            var randomIcon = randomButton.GetVisualDescendants().OfType<TextBlock>().Single();
            randomIcon.FontFamily.ShouldBe(addIcon.FontFamily);
            randomIcon.FontSize.ShouldBe(addIcon.FontSize);

            var addCard = FindCard(fragment, "addUnitCard");
            var randomCard = FindCard(fragment, "randomFillCard");
            SaveFrame(window, "02-random-fill-available.png");

            addButton.Bounds.Height.ShouldBeLessThan(84, "add-unit shrinks when random fill is available");
            addButton.Bounds.Height.ShouldBe(randomButton.Bounds.Height, 1, "both buttons should share the grid height");
            addCard.Bounds.Height.ShouldBe(randomCard.Bounds.Height, 1, "the stacked cards should share one height");
            var addCardOrigin = addCard.TranslatePoint(default, fragment)!.Value;
            var randomCardOrigin = randomCard.TranslatePoint(default, fragment)!.Value;
            Math.Abs(randomCardOrigin.X - addCardOrigin.X).ShouldBeLessThan(0.5, "the cards should share one column");
            randomCardOrigin.Y.ShouldBeGreaterThanOrEqualTo(
                addCardOrigin.Y + addCard.Bounds.Height,
                "random fill should stack below add unit");

            await ((IAsyncCommand)randomButton.Command!).ExecuteAsync();
            Settle(window);

            player.Units.ShouldNotBeEmpty("executing the bound command should stage units");
            player.UsedBattleValue.ShouldBeLessThanOrEqualTo(1000);
            (player.RemainingBattleValue ?? 0).ShouldBeGreaterThanOrEqualTo(0);
            player.HasRandomAddWarning.ShouldBeFalse();

            SaveFrame(window, "03-random-fill-applied.png");
        }
        finally
        {
            viewModel.Dispose();
            window.Close();
        }
    });

    private static Button? FindVisibleButton(PlayersFragment fragment, ICommand? command) =>
        fragment.GetVisualDescendants().OfType<Button>()
            .SingleOrDefault(candidate => ReferenceEquals(candidate.Command, command)
                                          && candidate.IsEffectivelyVisible);

    private static Border FindCard(PlayersFragment fragment, string styleClass) =>
        fragment.GetVisualDescendants().OfType<Border>()
            .Single(border => border.Classes.Contains(styleClass) && border.IsEffectivelyVisible);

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
        for (var i = 0; i < 5; i++)
        {
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
            Dispatcher.UIThread.RunJobs();
        }
    }

    private static void SaveFrame(Window window, string fileName)
    {
        using var frame = window.CaptureRenderedFrame().ShouldNotBeNull();
        var pixels = CopyPixels(frame);
        var distinctColors = new HashSet<uint>();
        for (var i = 0; i + 3 < pixels.Length; i += 4)
        {
            distinctColors.Add(BitConverter.ToUInt32(pixels, i));
        }
        distinctColors.Count.ShouldBeGreaterThan(4, "the setup screen should render real controls, not a blank frame");

        var directory = ScreenshotDirectory();
        Directory.CreateDirectory(directory);
        using var stream = File.Create(Path.Combine(directory, fileName));
        frame.Save(stream, PngBitmapEncoderOptions.Default);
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

    private static string ScreenshotDirectory()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null)
        {
            if (Directory.Exists(Path.Combine(directory.FullName, "data")))
            {
                return Path.Combine(directory.FullName, "artifacts", "app-tests", "random-force-fill");
            }
            directory = directory.Parent;
        }

        throw new DirectoryNotFoundException("repository root with data/ was not found");
    }
}
