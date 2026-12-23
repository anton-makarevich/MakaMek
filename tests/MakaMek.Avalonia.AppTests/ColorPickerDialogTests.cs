using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Microsoft.Extensions.DependencyInjection;
using Sanet.Localization;
using Sanet.MakaMek.Avalonia;
using Sanet.MakaMek.Avalonia.Controls.TemplatedControls;
using Sanet.MakaMek.Avalonia.Views;
using Sanet.MakaMek.Presentation.ViewModels;
using Shouldly;

namespace MakaMek.Avalonia.AppTests;

/// <summary>
/// The tint dialog inside the real application: the control theme, the localization resources and the
/// presentation binding all come from the assembled app rather than from a test stub. The stub-app
/// tests cannot prove that the color-picker theme is registered in <c>App.axaml</c> or that the new
/// resource keys exist, so those wiring mistakes would only show up here.
/// </summary>
public class ColorPickerDialogTests
{
    [Fact]
    public Task TheDialog_RendersWithTheRealThemeAndLocalization() => HarnessSession.Run(() =>
    {
        var app = Application.Current as App;
        app.ShouldNotBeNull("the headless platform should have started the real App");
        var localizationService = app.ServiceProvider!.GetRequiredService<ILocalizationService>();

        var viewModel = new ColorPickerViewModel("#8844CC");
        var view = new ColorPickerView { DataContext = viewModel };
        var window = new Window
        {
            Width = 420,
            Height = 700,
            Content = view
        };

        try
        {
            window.Show();
            Settle();

            // Localization keys added for this dialog must reach the view through the real service.
            var panel = window.GetVisualDescendants().OfType<GamePanel>().Single();
            panel.Title.ShouldBe(localizationService.GetString("Players_Tint_Title"));

            var colorView = window.GetVisualDescendants().OfType<ColorView>().Single();
            var tabControl = colorView.GetVisualDescendants().OfType<TabControl>().First();

            // The dialog shows its own tint swatch next to the "units will use this color" label;
            // the control's built-in previewer would duplicate it.
            colorView.GetVisualDescendants().OfType<ColorPreviewer>().First().IsVisible.ShouldBeFalse();

            // The Fluent template lays its content out at a fixed size; nothing may be clipped.
            tabControl.Bounds.Width.ShouldBeLessThanOrEqualTo(colorView.Bounds.Width + 0.1);
            tabControl.Bounds.Height.ShouldBeLessThanOrEqualTo(colorView.Bounds.Height + 0.1);

            // Real drawing (UseHeadlessDrawing = false): a blank frame means the control theme for
            // the color picker was not registered and the picker rendered nothing.
            using var frame = window.CaptureRenderedFrame();
            frame.ShouldNotBeNull();
            DistinctPixelCount(frame).ShouldBeGreaterThan(1);

            colorView.Color = Colors.Red;
            Settle();
            viewModel.SelectedTint.ShouldBe("#FF0000");
        }
        finally
        {
            window.Close();
        }
    });

    private static void Settle()
    {
        for (var i = 0; i < 10; i++)
        {
            Dispatcher.UIThread.RunJobs();
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
            Dispatcher.UIThread.RunJobs();
        }
    }

    /// <summary>How many distinct pixel values a captured frame contains.</summary>
    private static int DistinctPixelCount(WriteableBitmap frame)
    {
        using var buffer = frame.Lock();
        var pixels = new byte[buffer.RowBytes * buffer.Size.Height];
        Marshal.Copy(buffer.Address, pixels, 0, pixels.Length);
        var seen = new HashSet<uint>();
        for (var i = 0; i + 3 < pixels.Length; i += 4)
            seen.Add(BitConverter.ToUInt32(pixels, i));
        return seen.Count;
    }
}
