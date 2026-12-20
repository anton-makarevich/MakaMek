using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Microsoft.Extensions.DependencyInjection;
using Sanet.MakaMek.Avalonia;
using Sanet.MakaMek.Avalonia.Controls.Fragments;
using Sanet.MakaMek.Presentation.ViewModels;
using Shouldly;

namespace MakaMek.Avalonia.AppTests;

/// <summary>
/// Drives the assembled map-config screen and previews a real map with the production Skia hex
/// renderer, saving the window frame and the native preview bitmap as visual evidence.
/// </summary>
public class MapPreviewHexScreenshotTests
{
    [Fact]
    public Task MapConfig_ShowsHexMapPreview_AssembledApp() => HarnessSession.Run(async () =>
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
                    viewModel.IsBiomeOverrideVisible
                    && !viewModel.IsLoadingMaps
                    && !viewModel.IsGenerating
                    && viewModel.SelectedMap?.PreviewImage is Bitmap
                    && viewModel.PreviewImage is Bitmap,
                "map config should load bundled maps and render their previews with Skia");

            var preview = viewModel.SelectedMap!.PreviewImage.ShouldBeOfType<Bitmap>();
            preview.PixelSize.Width.ShouldBe(300);

            var pixels = CopyPixels(preview);
            var distinctColors = new HashSet<uint>();
            var nonBackgroundPixels = 0;
            for (var i = 0; i + 3 < pixels.Length; i += 4)
            {
                var color = BitConverter.ToUInt32(pixels, i);
                distinctColors.Add(color);
                if (!(pixels[i] == 0xE0 && pixels[i + 1] == 0xE0 && pixels[i + 2] == 0xE0))
                    nonBackgroundPixels++;
            }

            distinctColors.Count.ShouldBeGreaterThan(4, "the preview should contain drawn map cells");
            nonBackgroundPixels.ShouldBeGreaterThan(1000, "the preview should show map content over its background");

            SaveFrame(window, "01-map-config-hex-preview-window.png");
            SaveBitmap(preview, "01-selected-map-hex-preview.png");
        }
        finally
        {
            viewModel.Dispose();
            window.Close();
        }
    });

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
                return Path.Combine(directory.FullName, "artifacts", "app-tests", "map-preview-hexes");
            }
            directory = directory.Parent;
        }

        throw new DirectoryNotFoundException("repository root with data/ was not found");
    }
}
