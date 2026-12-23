using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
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
/// Drives the real map config screen with the real terrain pack and Skia map preview renderer.
/// Selecting the snow biome override must change the rendered preview colors on both tabs, and a
/// generated-map parameter change must keep using the override palette.
/// </summary>
public class MapConfigPreviewOverrideTests
{
    private const string SnowBiome = "makamek.biomes.snow";
    private const string GrasslandsBiome = "makamek.biomes.grasslands";

    [Fact]
    public Task SelectingSnowOverride_UpdatesSelectedAndGeneratedPreviews() => HarnessSession.Run(async () =>
    {
        var services = ((App)Application.Current!).ServiceProvider!;
        using var dispatcher = new TestDispatcherService();
        var viewModel = ActivatorUtilities.CreateInstance<MapConfigViewModel>(services, dispatcher);
        var fragment = new MapConfigFragment { DataContext = viewModel };
        var overrideControl = new BiomeOverrideControl { DataContext = viewModel };
        var page = new Grid { RowDefinitions = new RowDefinitions("*,Auto") };
        page.Children.Add(fragment);
        Grid.SetRow(overrideControl, 1);
        page.Children.Add(overrideControl);
        var window = new Window
        {
            Width = 1180,
            Height = 860,
            Content = page
        };

        try
        {
            window.Show();
            await WaitUntilAsync(window, () =>
                    viewModel.IsBiomeOverrideVisible
                    && !viewModel.IsLoadingMaps
                    && !viewModel.IsGenerating
                    && viewModel.SelectedMap?.PreviewImage is not null
                    && viewModel.PreviewImage is not null
                    && viewModel.BiomeOptions.Count > 1,
                "map config should load maps, biomes and previews from the local terrain pack");

            var checkbox = overrideControl.GetVisualDescendants().OfType<CheckBox>().Single();
            var comboBox = overrideControl.GetVisualDescendants().OfType<ComboBox>().Single();
            var tabControl = fragment.GetVisualDescendants().OfType<TabControl>().Single();

            var selected = viewModel.SelectedMap.ShouldNotBeNull();
            selected.Map.Biome.ShouldBe(GrasslandsBiome);
            var defaultSelectedPreview = selected.PreviewImage.ShouldBeOfType<Bitmap>();
            ContainsPixel(defaultSelectedPreview, 0xE0, 0xE0, 0xE0)
                .ShouldBeTrue("the default preview uses the fallback grasslands background color");
            ContainsPixel(defaultSelectedPreview, 0xC2, 0xD5, 0xE1)
                .ShouldBeFalse("the default preview should not use the snow palette");

            SaveFrame(window, "01-select-tab-default.png");
            SaveBitmap(defaultSelectedPreview, "01-selected-map-preview-default.png");

            // Act - enable the override and select snow from the real controls.
            checkbox.IsChecked = true;
            Settle(window);
            viewModel.IsBiomeOverrideEnabled.ShouldBeTrue();

            var snowOption = viewModel.BiomeOptions.Single(option => option.Id == SnowBiome);
            comboBox.SelectedItem = snowOption;
            Settle(window);
            viewModel.SelectedBiome.ShouldBe(snowOption);

            await WaitUntilAsync(window, () =>
                    viewModel.Map?.Biome == SnowBiome
                    && !ReferenceEquals(selected.PreviewImage, defaultSelectedPreview),
                "the selected map preview should update with the snow override colors");

            var snowSelectedPreview = selected.PreviewImage.ShouldBeOfType<Bitmap>();
            HasSnowPalette(snowSelectedPreview, "selected map override preview");

            SaveFrame(window, "02-select-tab-snow-override.png");
            SaveBitmap(snowSelectedPreview, "02-selected-map-preview-snow.png");

            // Act - switch to the Generate tab and enable the same override there.
            var preTabPreview = viewModel.PreviewImage;
            tabControl.SelectedIndex = 1;
            Settle(window);
            await WaitUntilAsync(window, () =>
                    viewModel.SelectedTabIndex == 1
                    && !viewModel.IsGenerating
                    && viewModel.Map?.Biome == GrasslandsBiome
                    && viewModel.PreviewImage is Bitmap preview
                    && !ReferenceEquals(preview, preTabPreview),
                "the Generate tab should show the generated map with the default biome");

            viewModel.IsBiomeOverrideEnabled.ShouldBeFalse("switching tabs resets the override");

            var defaultGeneratedPreview = viewModel.PreviewImage.ShouldBeOfType<Bitmap>();
            ContainsPixel(defaultGeneratedPreview, 0xE0, 0xE0, 0xE0)
                .ShouldBeTrue("the default generated preview uses the fallback background color");
            ContainsPixel(defaultGeneratedPreview, 0xC2, 0xD5, 0xE1)
                .ShouldBeFalse("the default generated preview should not use the snow palette");
            SaveBitmap(defaultGeneratedPreview, "03-generated-preview-grasslands.png");

            checkbox.IsChecked = true;
            Settle(window);
            viewModel.IsBiomeOverrideEnabled.ShouldBeTrue();
            comboBox.SelectedItem = snowOption;
            Settle(window);
            viewModel.SelectedBiome.ShouldBe(snowOption);

            await WaitUntilAsync(window, () =>
                    viewModel.Map?.Biome == SnowBiome
                    && viewModel.Map?.Height == 17
                    && viewModel.PreviewImage is Bitmap preview
                    && !ReferenceEquals(preview, defaultGeneratedPreview),
                "the generated preview should update with the snow override colors");

            var snowGeneratedPreview = viewModel.PreviewImage.ShouldBeOfType<Bitmap>();
            HasSnowPalette(snowGeneratedPreview, "generated override preview");
            SaveFrame(window, "03-generate-tab-snow-override.png");
            SaveBitmap(snowGeneratedPreview, "03-generated-preview-snow.png");

            // Act - change a parameter; the regenerated preview must keep the override palette.
            viewModel.MapHeight = 12;
            await WaitUntilAsync(window, () =>
                    !viewModel.IsGenerating
                    && viewModel.Map?.Biome == SnowBiome
                    && viewModel.Map?.Height == 12
                    && viewModel.PreviewImage is Bitmap preview
                    && !ReferenceEquals(preview, snowGeneratedPreview),
                "changing the map height should regenerate the map and preview with the snow override");

            viewModel.IsBiomeOverrideEnabled.ShouldBeTrue();
            viewModel.SelectedBiome?.Id.ShouldBe(SnowBiome);
            var regeneratedPreview = viewModel.PreviewImage.ShouldBeOfType<Bitmap>();
            HasSnowPalette(regeneratedPreview, "regenerated override preview");
            SaveFrame(window, "04-generate-tab-snow-override-height-12.png");
            SaveBitmap(regeneratedPreview, "04-generated-preview-snow-height-12.png");

            viewModel.ForestCoverage = 35;
            await WaitUntilAsync(window, () =>
                    !viewModel.IsGenerating
                    && viewModel.Map?.Biome == SnowBiome
                    && viewModel.Map?.Height == 12
                    && viewModel.PreviewImage is Bitmap preview
                    && !ReferenceEquals(preview, regeneratedPreview),
                "changing forest coverage should keep the snow override palette");

            viewModel.IsBiomeOverrideEnabled.ShouldBeTrue();
            viewModel.SelectedBiome?.Id.ShouldBe(SnowBiome);
            var secondRegeneratedPreview = viewModel.PreviewImage.ShouldBeOfType<Bitmap>();
            HasSnowPalette(secondRegeneratedPreview, "second regenerated override preview");
            SaveFrame(window, "05-generate-tab-snow-override-forest-35.png");
            SaveBitmap(secondRegeneratedPreview, "05-generated-preview-snow-forest-35.png");
        }
        finally
        {
            viewModel.Dispose();
            window.Close();
        }
    });

    private static void HasSnowPalette(Bitmap bitmap, string context)
    {
        ContainsPixel(bitmap, 0xE6, 0xEF, 0xF4)
            .ShouldBeTrue($"{context} should use the snow clear color");
        ContainsPixel(bitmap, 0xC2, 0xD5, 0xE1)
            .ShouldBeTrue($"{context} should use the snow background color");
    }

    private static bool ContainsPixel(Bitmap bitmap, byte r, byte g, byte b)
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

        for (var i = 0; i + 3 < pixels.Length; i += 4)
        {
            var c0 = pixels[i];
            var c1 = pixels[i + 1];
            var c2 = pixels[i + 2];
            if (c0 == r && c1 == g && c2 == b) return true;
            if (c2 == r && c1 == g && c0 == b) return true;
        }

        return false;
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
        SaveBitmap(frame, fileName);
    }

    private static void SaveBitmap(Bitmap bitmap, string fileName)
    {
        var directory = ScreenshotDirectory();
        Directory.CreateDirectory(directory);
        using var stream = File.Create(Path.Combine(directory, fileName));
        bitmap.Save(stream, PngBitmapEncoderOptions.Default);
    }

    private static string ScreenshotDirectory()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null)
        {
            if (Directory.Exists(Path.Combine(directory.FullName, "data")))
            {
                return Path.Combine(directory.FullName, "artifacts", "app-tests", "map-config-preview");
            }
            directory = directory.Parent;
        }

        throw new DirectoryNotFoundException("repository root with data/ was not found");
    }
}
