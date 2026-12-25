using System.Reactive.Concurrency;
using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Sanet.MakaMek.Assets.Services;
using Sanet.MakaMek.Avalonia;
using Sanet.MakaMek.Avalonia.Controls;
using Sanet.MakaMek.Avalonia.Controls.Extensions;
using Sanet.MakaMek.Avalonia.Controls.Fragments;
using Sanet.MakaMek.Map.Models;
using Sanet.MakaMek.Map.Services;
using Sanet.MakaMek.Presentation;
using Sanet.MakaMek.Presentation.ViewModels;
using Shouldly;

namespace MakaMek.Avalonia.AppTests;

/// <summary>
/// Renders the shipped Desert and Moon biomes through the real map-config screen and the real
/// Skia board renderer with the local terrain pack, and verifies incompatible picker entries are
/// hidden for wooded/wet maps.
/// </summary>
public class MapConfigDesertMoonBiomeTests
{
    private const string DesertBiome = "makamek.biomes.desert";
    private const string MoonBiome = "makamek.biomes.moon";

    [Fact]
    public Task DesertAndMoonMaps_RenderDistinctPreviewsAndBoardArt() => HarnessSession.Run(async () =>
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
        var terrainService = LocalGameFixture.CreateLocalTerrainService(
            services.GetRequiredService<ILoggerFactory>());

        try
        {
            window.Show();
            await WaitUntilAsync(window, () =>
                    !viewModel.IsLoadingMaps
                    && !viewModel.IsGenerating
                    && viewModel.SelectedMap?.PreviewImage is Bitmap
                    && viewModel.BiomeOptions.Count > 1,
                "map config should load bundled maps and biomes");

            var desertMapItem = viewModel.AvailableMaps.OfType<MapPreviewItem>()
                .Single(item => item.Name == "hills");
            viewModel.SelectMap(desertMapItem);
            await WaitUntilAsync(window, () =>
                    viewModel.SelectedMap == desertMapItem
                    && desertMapItem.Map.Biome == DesertBiome
                    && desertMapItem.PreviewImage is Bitmap
                    && viewModel.BiomeOptions.Any(option => option.Id == DesertBiome)
                    && viewModel.BiomeOptions.Any(option => option.Id == MoonBiome),
                "the desert hills map should render with the desert palette");
            var desertPreview = desertMapItem.PreviewImage.ShouldBeOfType<Bitmap>();
            ContainsPixel(desertPreview, 0xE3, 0xC4, 0x7E).ShouldBeTrue("desert preview should use the clear sand color");
            ContainsPixel(desertPreview, 0xB0, 0x7A, 0x4A).ShouldBeTrue("desert preview should use the rough color");
            SaveFrame(window, "01-desert-map-default.png");
            SaveBitmap(desertPreview, "01-desert-preview.png");

            var moonMapItem = viewModel.AvailableMaps.OfType<MapPreviewItem>()
                .Single(item => item.Name == "moonscape-1");
            viewModel.SelectMap(moonMapItem);
            await WaitUntilAsync(window, () =>
                    viewModel.SelectedMap == moonMapItem
                    && moonMapItem.Map.Biome == MoonBiome
                    && moonMapItem.PreviewImage is Bitmap
                    && viewModel.SelectedBiome?.Id == MoonBiome,
                "the moonscape map should render with the moon palette");
            var moonPreview = moonMapItem.PreviewImage.ShouldBeOfType<Bitmap>();
            ContainsPixel(moonPreview, 0x8F, 0x95, 0x9D).ShouldBeTrue("moon preview should use the clear regolith color");
            ContainsPixel(moonPreview, 0x55, 0x5B, 0x63).ShouldBeTrue("moon preview should use the rough rock color");
            SaveFrame(window, "02-moon-map-default.png");
            SaveBitmap(moonPreview, "02-moon-preview.png");

            var desertBoard = await RenderBoardPngAsync(desertMapItem.Map, terrainService);
            var moonBoard = await RenderBoardPngAsync(moonMapItem.Map, terrainService);
            SavePng(desertBoard, "03-desert-board.png");
            SavePng(moonBoard, "04-moon-board.png");
            var desertPixels = DecodePixels(desertBoard);
            var moonPixels = DecodePixels(moonBoard);
            ContainsByteTriplet(desertPixels, 0xD8, 0xB5, 0x6A).ShouldBeTrue("desert board art should use the sand base palette");
            ContainsByteTriplet(moonPixels, 0x7F, 0x85, 0x8D).ShouldBeTrue("moon board art should use the regolith base palette");
            desertPixels.SequenceEqual(moonPixels).ShouldBeFalse("desert and moon boards should render distinct art");
        }
        finally
        {
            window.Close();
            viewModel.Dispose();
        }
    });

    [Fact]
    public Task WoodedAndWetMaps_OmitMoonFromBiomePicker() => HarnessSession.Run(async () =>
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
                    && viewModel.BiomeOptions.Count > 1,
                "map config should load bundled maps and biomes");

            foreach (var (mapName, fileName) in new[]
                     {
                         ("4sw-woodland", "05-wooded-map-options.png"),
                         ("battletech", "06-wet-map-options.png")
                     })
            {
                var item = viewModel.AvailableMaps.OfType<MapPreviewItem>()
                    .Single(candidate => candidate.Name == mapName);
                viewModel.SelectMap(item);
                await WaitUntilAsync(window, () =>
                        viewModel.SelectedMap == item
                        && item.PreviewImage is Bitmap
                        && viewModel.BiomeOptions.All(option => option.Id != MoonBiome),
                    $"{mapName} should hide the incompatible moon biome");

                viewModel.BiomeOptions.Any(option => option.Id == MoonBiome).ShouldBeFalse();
                viewModel.BiomeOptions.Any(option => option.Id == DesertBiome).ShouldBeFalse();
                SaveFrame(window, fileName);
            }
        }
        finally
        {
            window.Close();
            viewModel.Dispose();
        }
    });

    private static async Task<byte[]> RenderBoardPngAsync(IBattleMap map, ITerrainAssetService terrainService)
    {
        var bitmaskService = new TerrainBitmaskService();
        var hexData = map.GetHexes()
            .Select(hex => bitmaskService.CreateHexRenderData(map, hex.Coordinates))
            .ToList();
        var renderer = new HexRenderControl(terrainService, null, Scheduler.Immediate, null)
        {
            Width = 800,
            Height = 700
        };
        renderer.SetHexData(hexData, HexRenderConfiguration.Default);
        var window = new Window
        {
            Width = 800,
            Height = 700,
            Content = renderer
        };
        try
        {
            window.Show();
            await renderer.PrefetchAllBitmapsAsync();
            window.UpdateLayout();
            Dispatcher.UIThread.RunJobs();
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
            Dispatcher.UIThread.RunJobs();
            return renderer.RenderToPngBytes(800, 700);
        }
        finally
        {
            window.Close();
        }
    }

    private static bool ContainsPixel(Bitmap bitmap, byte r, byte g, byte b) =>
        ContainsByteTriplet(CopyPixels(bitmap), r, g, b);

    private static byte[] DecodePixels(byte[] png)
    {
        using var bitmap = new Bitmap(new MemoryStream(png));
        return CopyPixels(bitmap);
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

    private static bool ContainsByteTriplet(byte[] bytes, byte r, byte g, byte b)
    {
        for (var i = 0; i + 3 < bytes.Length; i += 4)
        {
            if ((bytes[i] == r && bytes[i + 1] == g && bytes[i + 2] == b) ||
                (bytes[i] == b && bytes[i + 1] == g && bytes[i + 2] == r))
            {
                return true;
            }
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

    private static void SaveFrame(Window window, string fileName)
    {
        using var frame = window.CaptureRenderedFrame().ShouldNotBeNull();
        SaveBitmap(frame, fileName);
    }

    private static void SaveBitmap(Bitmap bitmap, string fileName)
    {
        using var stream = File.Create(Path.Combine(ScreenshotDirectory(), fileName));
        bitmap.Save(stream, PngBitmapEncoderOptions.Default);
    }

    private static void SavePng(byte[] bytes, string fileName) =>
        File.WriteAllBytes(Path.Combine(ScreenshotDirectory(), fileName), bytes);

    private static string ScreenshotDirectory()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null)
        {
            if (Directory.Exists(Path.Combine(directory.FullName, "data")))
            {
                var path = Path.Combine(directory.FullName, "artifacts", "app-tests", "desert-moon-biomes");
                Directory.CreateDirectory(path);
                return path;
            }
            directory = directory.Parent;
        }

        throw new DirectoryNotFoundException("repository root with data/ was not found");
    }
}
