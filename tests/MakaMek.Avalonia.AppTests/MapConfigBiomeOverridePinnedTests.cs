using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Sanet.MakaMek.Assets.Models.Terrains;
using Sanet.MakaMek.Assets.Services;
using Sanet.MakaMek.Avalonia;
using Sanet.MakaMek.Avalonia.Controls.Fragments;
using Sanet.MakaMek.Avalonia.Views.StartNewGame;
using Sanet.MakaMek.Presentation.ViewModels;
using Sanet.MakaMek.Presentation.ViewModels.Setup;
using Shouldly;

namespace MakaMek.Avalonia.AppTests;

/// <summary>
/// Drives the real new-game setup screens with a map list long enough to scroll. The biome override
/// footer must stay pinned below the tab content instead of scrolling away with the map list or the
/// generated-map controls.
/// </summary>
public class MapConfigBiomeOverridePinnedTests
{
    [Fact]
    public Task WideView_LongMapList_KeepsBiomeOverridePinned() => HarnessSession.Run(async () =>
    {
        await VerifyPinnedFooterAsync(
            new StartNewGameViewWide(),
            width: 1180,
            height: 600,
            outerTabIndex: null,
            prefix: "wide");
    });

    [Fact]
    public Task NarrowView_LongMapList_KeepsBiomeOverridePinned() => HarnessSession.Run(async () =>
    {
        await VerifyPinnedFooterAsync(
            new StartNewGameViewNarrow(),
            width: 400,
            height: 640,
            outerTabIndex: 1,
            prefix: "narrow");
    });

    [Fact]
    public Task WideView_HiddenBiomeOverride_DoesNotReserveRowSpace() => HarnessSession.Run(async () =>
    {
        var services = ((App)Application.Current!).ServiceProvider!;
        using var dispatcher = new TestDispatcherService();
        var session = services.GetRequiredService<GameSetupSession>();
        var terrainService = Substitute.For<ITerrainAssetService>();
        terrainService.GetLoadedBiomes().Returns(
            Task.FromResult<IEnumerable<string>>(["makamek.biomes.grasslands"]));
        terrainService.GetBiomeManifest(Arg.Any<string>()).Returns(
            Task.FromResult<BiomeManifest?>(null));
        var mapConfig = ActivatorUtilities.CreateInstance<MapConfigViewModel>(
            services, dispatcher, terrainService);
        var viewModel = ActivatorUtilities.CreateInstance<StartNewGameViewModel>(
            services, session, mapConfig);
        var view = new StartNewGameViewWide { DataContext = viewModel };
        var window = new Window
        {
            Width = 1180,
            Height = 600,
            Content = view
        };

        try
        {
            window.Show();
            await WaitUntilAsync(window, () =>
                    mapConfig.SelectedMap is not null
                    && !mapConfig.IsLoadingMaps
                    && mapConfig.BiomeOptions.Count == 1
                    && !mapConfig.IsBiomeOverrideVisible,
                "map config should load with only the default biome available");

            var overrideControl = view.GetVisualDescendants()
                .OfType<BiomeOverrideControl>().Single();
            overrideControl.IsVisible.ShouldBeFalse(
                "the whole biome override control should collapse when no alternative biome exists");
            overrideControl.Bounds.Height.ShouldBe(0,
                "the hidden biome override control should not reserve row space");
            SaveFrame(window, "wide-04-override-hidden.png");
        }
        finally
        {
            window.Close();
            viewModel.Dispose();
        }
    });

    private static async Task VerifyPinnedFooterAsync(
        StartNewGameView view,
        int width,
        int height,
        int? outerTabIndex,
        string prefix)
    {
        var services = ((App)Application.Current!).ServiceProvider!;
        using var dispatcher = new TestDispatcherService();
        var session = services.GetRequiredService<GameSetupSession>();
        var mapConfig = ActivatorUtilities.CreateInstance<MapConfigViewModel>(services, dispatcher);
        var viewModel = ActivatorUtilities.CreateInstance<StartNewGameViewModel>(services, session, mapConfig);
        view.DataContext = viewModel;
        var window = new Window
        {
            Width = width,
            Height = height,
            Content = view
        };
        var addedMaps = new List<MapPreviewItem>();

        try
        {
            window.Show();
            if (outerTabIndex is { } tabIndex)
            {
                var outerTabs = view.GetVisualDescendants().OfType<TabControl>().First();
                outerTabs.SelectedIndex = tabIndex;
            }
            Settle(window);

            await WaitUntilAsync(window, () =>
                    mapConfig.IsBiomeOverrideVisible
                    && !mapConfig.IsLoadingMaps
                    && !mapConfig.IsGenerating
                    && mapConfig.SelectedMap?.PreviewImage is Bitmap,
                "map config should load bundled maps and biomes");

            var maps = mapConfig.AvailableMaps.OfType<MapPreviewItem>().ToList();
            maps.ShouldNotBeEmpty("the local terrain pack should provide maps");
            AddDuplicateMaps(mapConfig, maps, addedMaps, count: 16);
            Settle(window);
            await WaitUntilAsync(window,
                () => view.GetVisualDescendants().OfType<MapConfigFragment>().Any()
                      && view.GetVisualDescendants().OfType<BiomeOverrideControl>().Any(),
                "the map config fragment and biome override control should be realized");

            var fragment = view.GetVisualDescendants().OfType<MapConfigFragment>().Single();
            var overrideControl = view.GetVisualDescendants().OfType<BiomeOverrideControl>().Single();
            var innerTabs = fragment.GetVisualDescendants().OfType<TabControl>().Single();
            innerTabs.SelectedIndex = 0;
            Settle(window);

            var mapScroll = fragment.GetVisualDescendants().OfType<ScrollViewer>()
                .Single(scrollViewer => scrollViewer.Name == "MapListScrollViewer");
            mapScroll.Extent.Height.ShouldBeGreaterThan(
                mapScroll.Viewport.Height,
                "the long map list should overflow into its own scroll viewer");

            var checkbox = overrideControl.GetVisualDescendants().OfType<CheckBox>().Single();
            var comboBox = overrideControl.GetVisualDescendants().OfType<ComboBox>().Single();
            AssertFooterVisibleWithinWindow(window, checkbox, comboBox);
            var footerY = FooterY(window, checkbox);
            var selectorY = FooterY(window, comboBox);

            SaveFrame(window, $"{prefix}-01-select-tab-top.png");

            var targetOffset = mapScroll.Extent.Height - mapScroll.Viewport.Height;
            mapScroll.Offset = new Vector(0, targetOffset);
            Settle(window);
            mapScroll.Offset.Y.ShouldBeGreaterThan(0, "the map list should scroll independently");

            AssertFooterVisibleWithinWindow(window, checkbox, comboBox);
            FooterY(window, checkbox).ShouldBe(footerY, 0.5,
                "the biome override footer should stay pinned while the map list scrolls");
            FooterY(window, comboBox).ShouldBe(selectorY, 0.5,
                "the biome selector should stay pinned while the map list scrolls");
            SaveFrame(window, $"{prefix}-02-select-tab-scrolled.png");

            innerTabs.SelectedIndex = 1;
            await WaitUntilAsync(window, () =>
                    mapConfig.SelectedTabIndex == 1
                    && !mapConfig.IsGenerating
                    && mapConfig.PreviewImage is Bitmap,
                "the Generate tab should render its preview");
            Settle(window);

            var generateScroll = fragment.GetVisualDescendants().OfType<ScrollViewer>()
                .Single(scrollViewer => scrollViewer.Name == "GenerateMapScrollViewer");
            generateScroll.Extent.Height.ShouldBeGreaterThan(
                generateScroll.Viewport.Height,
                "the generated-map controls should overflow into their own scroll viewer");
            AssertFooterVisibleWithinWindow(window, checkbox, comboBox);
            FooterY(window, checkbox).ShouldBe(footerY, 0.5,
                "the biome override footer should stay pinned on the Generate tab");
            FooterY(window, comboBox).ShouldBe(selectorY, 0.5,
                "the biome selector should stay pinned on the Generate tab");

            generateScroll.Offset = new Vector(0, generateScroll.Extent.Height - generateScroll.Viewport.Height);
            Settle(window);
            generateScroll.Offset.Y.ShouldBeGreaterThan(0,
                "the generated-map controls should scroll independently");
            AssertFooterVisibleWithinWindow(window, checkbox, comboBox);
            FooterY(window, checkbox).ShouldBe(footerY, 0.5,
                "the biome override footer should stay pinned while the generated-map controls scroll");
            FooterY(window, comboBox).ShouldBe(selectorY, 0.5,
                "the biome selector should stay pinned while the generated-map controls scroll");
            SaveFrame(window, $"{prefix}-03-generate-tab-scrolled.png");
        }
        finally
        {
            foreach (var map in addedMaps)
            {
                mapConfig.AvailableMaps.Remove(map);
            }
            window.Close();
            viewModel.Dispose();
        }
    }

    private static void AddDuplicateMaps(
        MapConfigViewModel mapConfig,
        IReadOnlyList<MapPreviewItem> maps,
        ICollection<MapPreviewItem> addedMaps,
        int count)
    {
        var placeholder = mapConfig.AvailableMaps.OfType<LoadMapPlaceholder>().FirstOrDefault();
        for (var i = 0; i < count; i++)
        {
            var source = maps[i % maps.Count];
            var clone = new MapPreviewItem
            {
                Name = $"{source.Name} #{i + 2}",
                Map = source.Map,
                PreviewImage = source.PreviewImage,
                DefaultBiomeName = source.DefaultBiomeName
            };
            addedMaps.Add(clone);
            if (placeholder is not null)
            {
                mapConfig.AvailableMaps.Insert(mapConfig.AvailableMaps.IndexOf(placeholder), clone);
            }
            else
            {
                mapConfig.AvailableMaps.Add(clone);
            }
        }
    }

    private static void AssertFooterVisibleWithinWindow(Window window, CheckBox checkbox, ComboBox comboBox)
    {
        checkbox.IsEffectivelyVisible.ShouldBeTrue("the biome override checkbox should be visible");
        comboBox.IsEffectivelyVisible.ShouldBeTrue("the biome selector should be visible");

        foreach (var (name, control) in new (string, Control)[]
                 {
                     ("override checkbox", checkbox),
                     ("biome selector", comboBox)
                 })
        {
            var origin = control.TranslatePoint(default, window)
                .ShouldNotBeNull($"{name} should be attached to the window");
            origin.X.ShouldBeGreaterThanOrEqualTo(0, $"{name} should stay inside the left viewport edge");
            origin.Y.ShouldBeGreaterThanOrEqualTo(0, $"{name} should stay inside the top viewport edge");
            (origin.X + control.Bounds.Width).ShouldBeLessThanOrEqualTo(
                window.ClientSize.Width + 0.5,
                $"{name} should fit inside the viewport width");
            (origin.Y + control.Bounds.Height).ShouldBeLessThanOrEqualTo(
                window.ClientSize.Height + 0.5,
                $"{name} should stay visible above the bottom viewport edge");
        }
    }

    private static double FooterY(Window window, Control control) =>
        control.TranslatePoint(default, window).ShouldNotBeNull().Y;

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
                return Path.Combine(directory.FullName, "artifacts", "app-tests", "map-config-biome-override-pinned");
            }
            directory = directory.Parent;
        }

        throw new DirectoryNotFoundException("repository root with data/ was not found");
    }
}
