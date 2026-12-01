using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Sanet.MakaMek.Avalonia.Views;
using Sanet.MakaMek.Presentation.ViewModels;
using Shouldly;

namespace MakaMek.Avalonia.Tests.Views;

/// <summary>
/// The tint picker keeps its state in the presentation layer as an opaque #RRGGBB string, while the
/// control works with Avalonia colors. These tests pin the two-way conversion the dialog relies on
/// and the layout rule that keeps the picker from being clipped by the dialog.
/// </summary>
public class ColorPickerViewTests
{
    [Theory]
    [InlineData(420, 660)]
    [InlineData(360, 660)]
    public Task ThePicker_IsNeverClippedByItsDialog(int windowWidth, int windowHeight) => Dispatch(() =>
    {
        var viewModel = new ColorPickerViewModel("#123456");
        var view = new ColorPickerView { DataContext = viewModel };
        var window = new Window
        {
            Width = windowWidth,
            Height = windowHeight,
            Content = view
        };

        try
        {
            window.Show();
            Settle();

            var colorView = window.GetVisualDescendants().OfType<ColorView>().Single();
            var tabControl = colorView.GetVisualDescendants().OfType<TabControl>().First();
            var viewbox = view.GetVisualDescendants().OfType<Viewbox>()
                .Single(box => box.GetVisualDescendants().Contains(colorView));

            // The control template lays its content out at a fixed size; constraining the control
            // itself used to clip that content (the spectrum sliders and the hex row were cut off).
            tabControl.Bounds.Width.ShouldBeLessThanOrEqualTo(colorView.Bounds.Width + 0.1);
            tabControl.Bounds.Height.ShouldBeLessThanOrEqualTo(colorView.Bounds.Height + 0.1);

            // On a narrow window the picker scales down instead of overflowing the dialog.
            viewbox.Bounds.Width.ShouldBeLessThanOrEqualTo(view.Bounds.Width + 0.1);
        }
        finally
        {
            window.Close();
        }
    });

    [Fact]
    public Task TheColorView_ShowsAndWritesBackTheSelectedTint() => Dispatch(() =>
    {
        var viewModel = new ColorPickerViewModel("#123456");
        var window = new Window
        {
            Width = 420,
            Height = 660,
            Content = new ColorPickerView { DataContext = viewModel }
        };

        try
        {
            window.Show();
            Settle();

            var colorView = window.GetVisualDescendants().OfType<ColorView>().Single();
            colorView.Color.ShouldBe(Color.Parse("#123456"));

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
            Thread.Sleep(16);
        }
    }

    private static Task Dispatch(Action action)
    {
        var session = HeadlessUnitTestSession.GetOrStartForAssembly(
            typeof(ColorPickerViewTests).Assembly);
        return session.Dispatch(action, CancellationToken.None);
    }
}
