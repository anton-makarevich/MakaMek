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
/// control works with Avalonia colors. These tests pin the two-way conversion the dialog relies on.
/// </summary>
public class ColorPickerViewTests
{
    [Fact]
    public Task TheColorView_ShowsAndWritesBackTheSelectedTint() => Dispatch(() =>
    {
        var viewModel = new ColorPickerViewModel("#123456");
        var window = new Window
        {
            Width = 420,
            Height = 620,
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
