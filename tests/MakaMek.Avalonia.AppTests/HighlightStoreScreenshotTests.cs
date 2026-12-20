using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Microsoft.Extensions.DependencyInjection;
using Sanet.MakaMek.Avalonia;
using Sanet.MakaMek.Avalonia.Views;
using Sanet.MakaMek.Core.Models.Game.Factories;
using Sanet.MakaMek.Core.Services.Transport;
using Sanet.MakaMek.Map.Factories;
using Sanet.MakaMek.Map.Generators;
using Sanet.MakaMek.Map.Models;
using Sanet.MakaMek.Map.Models.Terrains;
using Sanet.MakaMek.Presentation.Models.Highlights;
using Sanet.MakaMek.Presentation.ViewModels;
using Sanet.MVVM.Core.Views;
using Shouldly;

namespace MakaMek.Avalonia.AppTests;

/// <summary>
/// Renders the real BattleMapView with highlights supplied only through the Presentation-owned
/// highlight store bound to the map, then clears the store and proves the rendered pixels changed.
/// Saves both frames under artifacts/app-tests/highlight-store/ as visual evidence.
/// </summary>
public class HighlightStoreScreenshotTests
{
    [Fact]
    public Task BattleMapView_RendersHighlightsFromStore_AndClearsThem() => HarnessSession.Run(async () =>
    {
        var services = ((App)Application.Current!).ServiceProvider!;
        using var dispatcher = new TestDispatcherService();
        var viewModel = ActivatorUtilities.CreateInstance<BattleMapViewModel>(services, dispatcher);
        var game = services.GetRequiredService<IGameFactory>()
            .CreateClientGame(services.GetRequiredService<ICommandPublisher>());
        var map = services.GetRequiredService<IBattleMapFactory>()
            .GenerateMap(10, 8, new SingleTerrainGenerator(10, 8, new ClearTerrain()));

        viewModel.Game = game;
        game.SetBattleMap(map);
        viewModel.HexConfiguration.ShowHighlightLabels = true;

        var view = new BattleMapView();
        ((IBaseView)view).ViewModel = viewModel;
        view.DataContext = viewModel;
        var window = new Window
        {
            Width = 1180,
            Height = 760,
            Content = view
        };

        try
        {
            window.Show();
            for (var i = 0; i < 20; i++)
            {
                Settle(window);
                await Task.Delay(30);
            }

            var movementCoordinates = new HexCoordinates(2, 2);
            var attackCoordinates = new HexCoordinates(4, 2);
            var losCoordinates = new HexCoordinates(3, 4);
            var bothCoordinates = new HexCoordinates(5, 4);

            viewModel.Highlights.Add(movementCoordinates, new MovementReachableHighlight(MovementType.Walk));
            viewModel.Highlights.Add(attackCoordinates, new AttackReachableHighlight(["Medium Laser", "PPC"]));
            viewModel.Highlights.Add(losCoordinates,
                new LosBlockingHighlight(LineOfSightBlockReason.InterveningTerrain, new HexCoordinates(3, 3)));
            viewModel.Highlights.Add(bothCoordinates, new MovementReachableHighlight(MovementType.Run));
            viewModel.Highlights.Add(bothCoordinates, new AttackReachableHighlight(["Medium Laser"]));

            Settle(window);
            using var highlightedFrame = window.CaptureRenderedFrame().ShouldNotBeNull();
            SaveBitmap(highlightedFrame, "01-highlights-rendered.png");

            viewModel.Highlights.Clear();
            Settle(window);
            using var clearedFrame = window.CaptureRenderedFrame().ShouldNotBeNull();
            SaveBitmap(clearedFrame, "02-highlights-cleared.png");

            var highlighted = CopyPixels(highlightedFrame);
            var cleared = CopyPixels(clearedFrame);
            var changedPixels = 0;
            for (var i = 0; i + 3 < highlighted.Length && i + 3 < cleared.Length; i += 4)
            {
                var delta = Math.Abs(highlighted[i] - cleared[i])
                            + Math.Abs(highlighted[i + 1] - cleared[i + 1])
                            + Math.Abs(highlighted[i + 2] - cleared[i + 2]);
                if (delta > 12) changedPixels++;
            }

            changedPixels.ShouldBeGreaterThan(500,
                "highlights drawn through the Presentation store must visibly change the rendered map");
        }
        finally
        {
            viewModel.Dispose();
            window.Close();
        }
    });

    private static void Settle(Window window)
    {
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        Dispatcher.UIThread.RunJobs();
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
                return Path.Combine(directory.FullName, "artifacts", "app-tests", "highlight-store");
            }

            directory = directory.Parent;
        }

        throw new DirectoryNotFoundException("repository root with data/ was not found");
    }
}
