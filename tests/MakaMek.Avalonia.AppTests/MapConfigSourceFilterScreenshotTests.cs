using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Microsoft.Extensions.DependencyInjection;
using Sanet.MakaMek.Avalonia;
using Sanet.MakaMek.Avalonia.Controls.Fragments;
using Sanet.MakaMek.Presentation.ViewModels;
using Shouldly;

namespace MakaMek.Avalonia.AppTests;

/// <summary>
/// Drives the assembled map-config screen and filters the bundled maps by their official source.
/// </summary>
public class MapConfigSourceFilterScreenshotTests
{
    [Fact]
    public Task MapConfig_FiltersBundledMapsBySource_AssembledApp() => HarnessSession.Run(async () =>
    {
        var services = ((App)Application.Current!).ServiceProvider!;
        using var dispatcher = new TestDispatcherService();
        var viewModel = ActivatorUtilities.CreateInstance<MapConfigViewModel>(services, dispatcher);
        var fragment = new MapConfigFragment { DataContext = viewModel };
        var window = new Window
        {
            Width = 1180,
            Height = 860,
            Content = fragment
        };

        try
        {
            window.Show();
            await WaitUntilAsync(window, () =>
                    !viewModel.IsLoadingMaps
                    && !viewModel.IsGenerating
                    && viewModel.SelectedMap?.PreviewImage is Bitmap
                    && viewModel.SourceFilter.Options.Count > 2,
                "map config should load bundled maps and build source filter options");

            var allMaps = viewModel.AvailableMaps.OfType<MapPreviewItem>().ToList();
            allMaps.Count.ShouldBeGreaterThan(5);
            allMaps.Select(map => map.Source).Distinct(StringComparer.OrdinalIgnoreCase)
                .ShouldContain("Map Set 2");
            allMaps.Select(map => map.Source).Distinct(StringComparer.OrdinalIgnoreCase)
                .ShouldContain("Map Set 3");

            var cardBorders = fragment.GetVisualDescendants().OfType<Border>()
                .Where(border => border.DataContext is MapPreviewItem)
                .ToList();
            cardBorders.Count.ShouldBe(allMaps.Count);
            foreach (var card in cardBorders)
            {
                card.Bounds.Width.ShouldBe(180, "every map preview tile should have a fixed width");
                card.Bounds.Height.ShouldBe(280, "every map preview tile should have a fixed height");
            }

            var longSourceCard = cardBorders
                .Single(border => ((MapPreviewItem)border.DataContext!).Name == "4sw-woodland");
            await WaitUntilAsync(window, () =>
                    longSourceCard.GetVisualDescendants().OfType<TextBlock>()
                        .Any(text => text.Text == "Grasslands"),
                "the map preview tile should show the resolved biome display name");
            var cardTexts = longSourceCard.GetVisualDescendants().OfType<TextBlock>().ToList();
            cardTexts.Select(text => text.Text).ShouldNotContain("Source",
                "the redundant Source label prefix should be removed from map tiles");
            cardTexts.Select(text => text.Text).ShouldNotContain("Biome",
                "the map preview tile should show only the biome value without a label");
            cardTexts.ShouldContain(text => text.Text == "Grasslands");
            cardTexts.ShouldContain(text => text.Text == "BattlePack: Fourth Succession War");
            cardTexts.Single(text => text.Text == "4sw-woodland")
                .TextTrimming.ShouldBe(TextTrimming.CharacterEllipsis);
            cardTexts.Single(text => text.Text == "BattlePack: Fourth Succession War")
                .TextTrimming.ShouldBe(TextTrimming.CharacterEllipsis);

            var comboBox = fragment.GetVisualDescendants().OfType<ComboBox>().Single();
            comboBox.ItemsSource.ShouldBe(viewModel.SourceFilter.Options);

            var mapSet3 = viewModel.SourceFilter.Options.Single(option => option.Source == "Map Set 3");
            comboBox.SelectedItem = mapSet3;
            Settle(window);
            await WaitUntilAsync(window, () =>
                    viewModel.SourceFilter.SelectedOption?.Source == "Map Set 3"
                    && viewModel.AvailableMaps.OfType<MapPreviewItem>()
                        .All(map => map.Source == "Map Set 3")
                    && RenderedMapCards(fragment).Count == 8
                    && RenderedMapCards(fragment).All(map => map.Source == "Map Set 3")
                    && HasRenderedPlaceholder(fragment),
                "selecting a source should show only matching map cards");

            viewModel.AvailableMaps.OfType<MapPreviewItem>().Count().ShouldBe(8);
            viewModel.AvailableMaps.Last().ShouldBeOfType<LoadMapPlaceholder>();
            RenderedMapCards(fragment).ShouldBe(allMaps.Where(map => map.Source == "Map Set 3").ToList());
            HasRenderedPlaceholder(fragment).ShouldBeTrue();
            viewModel.SelectedMap.ShouldNotBeNull();
            viewModel.SelectedMap!.Source.ShouldBe("Map Set 3");
            viewModel.SelectedMap.IsSelected.ShouldBeTrue();
            SaveFrame(window, "01-filter-map-set-3.png");

            var mapSet2 = viewModel.SourceFilter.Options.Single(option => option.Source == "Map Set 2");
            comboBox.SelectedItem = mapSet2;
            Settle(window);
            await WaitUntilAsync(window, () =>
                    viewModel.AvailableMaps.OfType<MapPreviewItem>()
                        .All(map => map.Source == "Map Set 2")
                    && RenderedMapCards(fragment).Count == 6
                    && RenderedMapCards(fragment).All(map => map.Source == "Map Set 2")
                    && HasRenderedPlaceholder(fragment),
                "switching source should update the visible map cards");

            viewModel.AvailableMaps.OfType<MapPreviewItem>().Count().ShouldBe(6);
            RenderedMapCards(fragment).ShouldBe(allMaps.Where(map => map.Source == "Map Set 2").ToList());
            HasRenderedPlaceholder(fragment).ShouldBeTrue();
            viewModel.SelectedMap.ShouldNotBeNull();
            viewModel.SelectedMap!.Source.ShouldBe("Map Set 2");
            SaveFrame(window, "02-filter-map-set-2.png");

            var allOption = viewModel.SourceFilter.Options.Single(option => option.Source is null);
            comboBox.SelectedItem = allOption;
            Settle(window);
            await WaitUntilAsync(window, () =>
                    viewModel.AvailableMaps.OfType<MapPreviewItem>().Count() == allMaps.Count
                    && RenderedMapCards(fragment).Count == allMaps.Count,
                "selecting All sources should restore every bundled map");

            RenderedMapCards(fragment).ShouldBe(allMaps);
            HasRenderedPlaceholder(fragment).ShouldBeTrue();
            SaveFrame(window, "03-filter-all-sources.png");
        }
        finally
        {
            viewModel.Dispose();
            window.Close();
        }
    });

    [Fact]
    public Task MapConfig_SourceSelectorFitsNarrowViewports_AssembledApp() => HarnessSession.Run(async () =>
    {
        var services = ((App)Application.Current!).ServiceProvider!;
        using var dispatcher = new TestDispatcherService();
        var viewModel = ActivatorUtilities.CreateInstance<MapConfigViewModel>(services, dispatcher);
        var fragment = new MapConfigFragment { DataContext = viewModel };
        var window = new Window
        {
            Width = 320,
            Height = 720,
            Content = fragment
        };

        try
        {
            window.Show();
            await WaitUntilAsync(window, () =>
                    !viewModel.IsLoadingMaps
                    && !viewModel.IsGenerating
                    && viewModel.SelectedMap?.PreviewImage is Bitmap
                    && viewModel.SourceFilter.Options.Count > 2,
                "map config should load bundled maps and build source filter options");

            var comboBox = fragment.GetVisualDescendants().OfType<ComboBox>().Single();
            var longSourceOption = viewModel.SourceFilter.Options
                .Single(option => option.Source == "BattlePack: Fourth Succession War");
            comboBox.SelectedItem = longSourceOption;

            foreach (var width in new[] { 320, 400 })
            {
                window.Width = width;
                Settle(window);
                var origin = comboBox.TranslatePoint(default, window).ShouldNotBeNull();
                (origin.X + comboBox.Bounds.Width).ShouldBeLessThanOrEqualTo(
                    window.ClientSize.Width + 0.5,
                    $"the source selector should fit within a {width}px viewport");
                var selectedLabel = comboBox.GetVisualDescendants().OfType<TextBlock>()
                    .Single(text => text.Text == longSourceOption.Label);
                selectedLabel.TextTrimming.ShouldBe(TextTrimming.CharacterEllipsis);
                SaveFrame(window, $"04-source-selector-{width}.png");
            }
        }
        finally
        {
            viewModel.Dispose();
            window.Close();
        }
    });

    private static List<MapPreviewItem> RenderedMapCards(Control root) =>
        root.GetVisualDescendants().OfType<Border>()
            .Select(border => border.DataContext)
            .OfType<MapPreviewItem>()
            .ToList();

    private static bool HasRenderedPlaceholder(Control root) =>
        root.GetVisualDescendants().OfType<Border>()
            .Any(border => border.DataContext is LoadMapPlaceholder);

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
        var directory = ScreenshotDirectory();
        Directory.CreateDirectory(directory);
        using var stream = File.Create(Path.Combine(directory, fileName));
        frame.Save(stream, PngBitmapEncoderOptions.Default);
    }

    private static string ScreenshotDirectory()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null)
        {
            if (Directory.Exists(Path.Combine(directory.FullName, "data")))
            {
                return Path.Combine(directory.FullName, "artifacts", "app-tests", "map-source-filter");
            }
            directory = directory.Parent;
        }

        throw new DirectoryNotFoundException("repository root with data/ was not found");
    }
}
