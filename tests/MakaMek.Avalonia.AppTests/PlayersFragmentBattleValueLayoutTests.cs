using System.Runtime.InteropServices;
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
using Sanet.MakaMek.Core.Models.Game.Players;
using Sanet.MakaMek.Presentation.ViewModels;
using Sanet.MakaMek.Presentation.ViewModels.Setup;
using Shouldly;

namespace MakaMek.Avalonia.AppTests;

/// <summary>
/// Drives the real shared players fragment and its Battle Value limit controls through the assembled
/// app. The rendered frames prove that the wrapping label sits above a shrinking slider row at mobile
/// and desktop widths, that the slider value stays bound both ways through resizes and endpoints,
/// and that disabled and locked host states keep the controls read-only.
/// </summary>
public class PlayersFragmentBattleValueLayoutTests
{
    [Fact]
    public Task BattleValueLimitControls_FitNarrowAndWideViewports_RealPlayersFragment() => HarnessSession.Run(async () =>
    {
        var services = ((App)Application.Current!).ServiceProvider!;
        var session = services.GetRequiredService<GameSetupSession>();
        var viewModel = ActivatorUtilities.CreateInstance<StartNewGameViewModel>(services, session);
        var fragment = new PlayersFragment { DataContext = viewModel };
        var window = new Window
        {
            Width = 320,
            Height = 720,
            Content = fragment
        };

        try
        {
            window.Show();
            var checkbox = fragment.FindControl<CheckBox>("BattleValueLimitCheckBox")
                .ShouldNotBeNull();
            var row = fragment.FindControl<Grid>("BattleValueLimitRow")
                .ShouldNotBeNull();
            var slider = fragment.FindControl<Slider>("BattleValueLimitSlider")
                .ShouldNotBeNull();
            var valueText = fragment.FindControl<TextBlock>("BattleValueLimitValue")
                .ShouldNotBeNull();

            await WaitUntilAsync(window, () => checkbox.IsEffectivelyVisible,
                "the BV limit checkbox should be visible for the host");
            checkbox.IsEnabled.ShouldBeTrue();
            checkbox.IsChecked.ShouldBe(false);
            slider.IsEffectivelyVisible.ShouldBeFalse("the setting row should be hidden while the limit is disabled");
            SaveFrame(window, "01-320-limit-disabled.png");

            checkbox.IsChecked = true;
            await WaitUntilAsync(window, () =>
                    viewModel.IsBattleValueLimitEnabled && slider.IsEffectivelyVisible,
                "toggling the checkbox should enable and show the BV limit controls");
            session.MaxBattleValuePerPlayer.ShouldBe(viewModel.BattleValueLimit);

            slider.Value = 2500;
            await WaitUntilAsync(window, () =>
                    viewModel.BattleValueLimit == 2500
                    && valueText.Text == "2500"
                    && session.MaxBattleValuePerPlayer == 2500,
                "moving the slider should update the view model, the session and the displayed value");

            foreach (var width in new[] { 320, 360, 900 })
            {
                window.Width = width;
                Settle(window);
                AssertLayoutFits(window, fragment, checkbox, row, slider, valueText);
                SaveFrame(window, width switch
                {
                    320 => "02-320-limit-enabled.png",
                    360 => "03-360-limit-enabled.png",
                    _ => "04-900-limit-enabled.png"
                });
            }

            slider.Value.ShouldBe(2500);
            valueText.Text.ShouldBe("2500");

            window.Width = 320;
            Settle(window);
            slider.Value = 100;
            await WaitUntilAsync(window, () =>
                    viewModel.BattleValueLimit == 100
                    && valueText.Text == "100"
                    && session.MaxBattleValuePerPlayer == 100,
                "the minimum slider value should round-trip to the view model and session");
            AssertLayoutFits(window, fragment, checkbox, row, slider, valueText);
            SaveFrame(window, "05-320-limit-min.png");

            slider.Value = 10000;
            await WaitUntilAsync(window, () =>
                    viewModel.BattleValueLimit == 10000
                    && valueText.Text == "10000"
                    && session.MaxBattleValuePerPlayer == 10000,
                "the maximum slider value should round-trip to the view model and session");
            AssertLayoutFits(window, fragment, checkbox, row, slider, valueText);
            SaveFrame(window, "06-320-limit-max.png");

            viewModel.BattleValueLimit = 4200;
            await WaitUntilAsync(window, () =>
                    slider.Value == 4200
                    && valueText.Text == "4200"
                    && session.MaxBattleValuePerPlayer == 4200,
                "changing the view model should update the bound slider and value");

            window.Width = 900;
            Settle(window);
            slider.Value.ShouldBe(4200);
            valueText.Text.ShouldBe("4200");
            window.Width = 360;
            Settle(window);
            slider.Value.ShouldBe(4200);
            valueText.Text.ShouldBe("4200");
            AssertLayoutFits(window, fragment, checkbox, row, slider, valueText);

            checkbox.IsChecked = false;
            await WaitUntilAsync(window, () =>
                    !viewModel.IsBattleValueLimitEnabled
                    && !slider.IsEffectivelyVisible
                    && session.MaxBattleValuePerPlayer is null,
                "unchecking the checkbox should disable the limit and hide the row");

            checkbox.IsChecked = true;
            await WaitUntilAsync(window, () =>
                    viewModel.IsBattleValueLimitEnabled
                    && slider.IsEffectivelyVisible
                    && viewModel.BattleValueLimit == 4200,
                "re-enabling the limit should keep the previously selected value");

            await ((IAsyncCommand)viewModel.AddPlayerCommand!).ExecuteAsync();
            var player = session.Players.ShouldHaveSingleItem();
            player.Player.Status = PlayerStatus.Joined;
            viewModel.Notify(nameof(StartNewGameViewModel.CanEditBattleValueLimit));
            await WaitUntilAsync(window, () =>
                    !viewModel.CanEditBattleValueLimit
                    && !checkbox.IsEnabled
                    && !slider.IsEnabled,
                "the host controls should be disabled once a player has joined");

            viewModel.IsBattleValueLimitEnabled = false;
            viewModel.BattleValueLimit = 9000;
            Settle(window);
            viewModel.IsBattleValueLimitEnabled.ShouldBeTrue();
            viewModel.BattleValueLimit.ShouldBe(4200);
            session.MaxBattleValuePerPlayer.ShouldBe(4200);
            checkbox.IsChecked.ShouldBe(true);
            slider.Value.ShouldBe(4200);
            valueText.Text.ShouldBe("4200");
            SaveFrame(window, "07-360-limit-locked.png");
        }
        finally
        {
            viewModel.Dispose();
            window.Close();
        }
    });

    private static void AssertLayoutFits(
        Window window,
        PlayersFragment fragment,
        CheckBox checkbox,
        Grid row,
        Slider slider,
        TextBlock valueText)
    {
        checkbox.Content.ShouldNotBeNull();
        checkbox.IsEffectivelyVisible.ShouldBeTrue();
        slider.IsEffectivelyVisible.ShouldBeTrue();
        valueText.IsEffectivelyVisible.ShouldBeTrue();

        var checkOrigin = checkbox.TranslatePoint(default, fragment)!.Value;
        var rowOrigin = row.TranslatePoint(default, fragment)!.Value;
        var sliderOrigin = slider.TranslatePoint(default, fragment)!.Value;
        var valueOrigin = valueText.TranslatePoint(default, fragment)!.Value;

        rowOrigin.Y.ShouldBeGreaterThanOrEqualTo(
            checkOrigin.Y + checkbox.Bounds.Height - 0.5,
            "the slider row should stack below the checkbox");
        valueOrigin.X.ShouldBeGreaterThanOrEqualTo(
            sliderOrigin.X + slider.Bounds.Width - 0.5,
            "the value should sit to the right of the slider");

        slider.Bounds.Width.ShouldBeGreaterThan(0);
        slider.Bounds.Width.ShouldBeLessThanOrEqualTo(200.5, "the slider should cap at 200 px");
        row.Bounds.Width.ShouldBeGreaterThan(0);
        row.Bounds.Width.ShouldBeLessThanOrEqualTo(260.5, "the slider row should cap at 260 px");

        var viewportWidth = window.ClientSize.Width;
        foreach (var (name, control, origin) in new[]
                 {
                     ("checkbox", (Control)checkbox, checkOrigin),
                     ("slider row", row, rowOrigin),
                     ("slider", slider, sliderOrigin),
                     ("value", valueText, valueOrigin)
                 })
        {
            origin.X.ShouldBeGreaterThanOrEqualTo(0, $"{name} should stay inside the left viewport edge");
            (origin.X + control.Bounds.Width).ShouldBeLessThanOrEqualTo(
                viewportWidth + 0.5,
                $"{name} should fit inside the {viewportWidth}px viewport");
        }

        var scrollViewer = fragment.GetVisualDescendants().OfType<ScrollViewer>()
            .First(scroll => scroll.IsEffectivelyVisible);
        scrollViewer.Extent.Width.ShouldBeLessThanOrEqualTo(
            scrollViewer.Viewport.Width + 0.5,
            "the fragment should not require horizontal scrolling");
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
                return Path.Combine(directory.FullName, "artifacts", "app-tests", "bv-limit-layout");
            }
            directory = directory.Parent;
        }

        throw new DirectoryNotFoundException("repository root with data/ was not found");
    }
}
