using System.Reactive.Concurrency;
using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using NSubstitute;
using Sanet.MakaMek.Assets.Models.Terrains;
using Sanet.MakaMek.Assets.Services;
using Sanet.MakaMek.Avalonia.Controls;
using Sanet.MakaMek.Avalonia.Controls.Extensions;
using Sanet.MakaMek.Map.Data;
using Sanet.MakaMek.Map.Models;
using Sanet.MakaMek.Presentation;
using Sanet.MakaMek.Map.Models.Terrains;
using Shouldly;

namespace MakaMek.Avalonia.AppTests;

/// <summary>
/// Terrain variants exist per biome package, but the renderer is what turns coordinates into a
/// deterministic variant choice. These tests render real pixels for repeated terrain hexes and
/// assert different coordinates show different variants while the same coordinate stays stable.
/// </summary>
public class HexRenderControlTerrainVariantTests
{
    private const string Biome = "";
    private const int Width = 300;
    private const int Height = 400;

    private const string BlackPng =
        "iVBORw0KGgoAAAANSUhEUgAAAFQAAABICAYAAABof9IhAAAAc0lEQVR42u3QQQ0AAAgEoNP+nbWEHzeIQCWZcKYVCBUqFKFChSJUqFCEChUqFKFChSJUqFCEChWKUKFChSJUqFCEChWKUKFCESpUqFCEChWKUKFCESpUKEKFChWKUKFCESpUKEKFChWKUKFCESpUKEKF/rZzWwGPjgwbBAAAAABJRU5ErkJggg==";
    private const string WhitePng =
        "iVBORw0KGgoAAAANSUhEUgAAAFQAAABICAYAAABof9IhAAAAc0lEQVR42u3QQQ0AAAgEILV/57OEHzeIQCdJcWYUCBUqFKFChSJUqFCEChUqFKFChSJUqFCEChWKUKFChSJUqFCEChWKUKFCESpUqFCEChWKUKFCESpUKEKFChWKUKFCESpUKEKFChWKUKFCESpUKEKF/ra5ngSM0OS5QAAAAABJRU5ErkJggg==";
    private const string RedPng =
        "iVBORw0KGgoAAAANSUhEUgAAAFQAAABICAYAAABof9IhAAAAdElEQVR42u3QQQ0AAAgEoNP+nbWEHzeIQE0y4UwrECpUKEKFCkWoUKEIFSpUKEKFCkWoUKEIFSoUoUKFCkWoUKEIFSoUoUKFIlSoUKEIFSoUoUKFIlSoUIQKFSoUoUKFIlSoUIQKFSoUoUKFIlSoUIQK/W0B4RYCjoaZ9TYAAAAASUVORK5CYII=";
    private const string GreenPng =
        "iVBORw0KGgoAAAANSUhEUgAAAFQAAABICAYAAABof9IhAAAAdElEQVR42u3QQQ0AAAgEoNP+nbWEHzeIQGUy4UwrECpUKEKFCkWoUKEIFSpUKEKFCkWoUKEIFSoUoUKFCkWoUKEIFSoUoUKFIlSoUKEIFSoUoUKFIlSoUIQKFSoUoUKFIlSoUIQKFSoUoUKFIlSoUIQK/W0B4BcCjpASSiQAAAAASUVORK5CYII=";
    private const string BluePng =
        "iVBORw0KGgoAAAANSUhEUgAAAFQAAABICAYAAABof9IhAAAAdElEQVR42u3QQQ0AAAgEoNP+nbWEHzeIQCUz4UwrECpUKEKFCkWoUKEIFSpUKEKFCkWoUKEIFSoUoUKFCkWoUKEIFSoUoUKFIlSoUKEIFSoUoUKFIlSoUIQKFSoUoUKFIlSoUIQKFSoUoUKFIlSoUIQK/W0B3xgCjkz8ZCkAAAAASUVORK5CYII=";

    [Fact]
    public Task Render_SelectsBaseVariantPerHexCoordinate_Deterministically() => HarnessSession.Run(async () =>
    {
        var service = Substitute.For<ITerrainAssetService>();
        service.GetAvailableVariants(Biome, TerrainAssetType.Base, "base")
            .Returns(Task.FromResult<IReadOnlyList<int>>([0, 1]));
        service.GetBaseBiomeImage(Biome, 0).Returns(Task.FromResult<byte[]?>(Png(BlackPng)));
        service.GetBaseBiomeImage(Biome, 1).Returns(Task.FromResult<byte[]?>(Png(WhitePng)));

        var renderer = CreateRenderer(service, new Hex(new HexCoordinates(0, 0)), new Hex(new HexCoordinates(0, 1)));
        await renderer.PrefetchAllBitmapsAsync();
        var window = ShowInWindow(renderer);
        try
        {
            var first = RenderPixels(renderer);
            var second = RenderPixels(renderer);

            var variantAtZero = PixelAt(first, 50, 43);
            var variantAtOne = PixelAt(first, 50, 130);

            variantAtZero.ShouldBe(PixelFromPng(WhitePng), "hex (0,0) must render the white base variant");
            variantAtOne.ShouldBe(PixelFromPng(BlackPng), "hex (0,1) must render the black base variant");
            variantAtZero.ShouldNotBe(variantAtOne, "different hex coordinates must pick different base variants");
            PixelAt(second, 50, 43).ShouldBe(variantAtZero, "the same hex must keep its variant across renders");
            PixelAt(second, 50, 130).ShouldBe(variantAtOne, "the same hex must keep its variant across renders");
        }
        finally
        {
            window.Close();
        }
    });

    [Fact]
    public Task Render_SelectsOverlayVariantPerHexCoordinate_Deterministically() => HarnessSession.Run(async () =>
    {
        var service = Substitute.For<ITerrainAssetService>();
        service.GetAvailableVariants(Biome, TerrainAssetType.Base, "base")
            .Returns(Task.FromResult<IReadOnlyList<int>>([0]));
        service.GetBaseBiomeImage(Biome, 0).Returns(Task.FromResult<byte[]?>(Png(BlackPng)));
        service.GetAvailableVariants(Biome, TerrainAssetType.Overlay, "lightwoods")
            .Returns(Task.FromResult<IReadOnlyList<int>>([0, 1, 2]));
        service.GetTerrainOverlayImage(Biome, "lightwoods", 0).Returns(Task.FromResult<byte[]?>(Png(RedPng)));
        service.GetTerrainOverlayImage(Biome, "lightwoods", 1).Returns(Task.FromResult<byte[]?>(Png(GreenPng)));
        service.GetTerrainOverlayImage(Biome, "lightwoods", 2).Returns(Task.FromResult<byte[]?>(Png(BluePng)));

        var hexAtZero = new Hex(new HexCoordinates(0, 0));
        hexAtZero.AddTerrain(new LightWoodsTerrain());
        var hexAtTwo = new Hex(new HexCoordinates(0, 2));
        hexAtTwo.AddTerrain(new LightWoodsTerrain());

        var renderer = CreateRenderer(service, hexAtZero, hexAtTwo);
        await renderer.PrefetchAllBitmapsAsync();
        var window = ShowInWindow(renderer);
        try
        {
            var first = RenderPixels(renderer);
            var second = RenderPixels(renderer);

            var variantAtZero = PixelAt(first, 50, 43);
            var variantAtTwo = PixelAt(first, 50, 217);

            variantAtZero.ShouldBe(PixelFromPng(BluePng), "hex (0,0) must render the blue overlay variant");
            variantAtTwo.ShouldBe(PixelFromPng(RedPng), "hex (0,2) must render the red overlay variant");
            variantAtZero.ShouldNotBe(variantAtTwo, "different hex coordinates must pick different overlay variants");
            PixelAt(second, 50, 43).ShouldBe(variantAtZero, "the same hex must keep its overlay variant across renders");
            PixelAt(second, 50, 217).ShouldBe(variantAtTwo, "the same hex must keep its overlay variant across renders");
        }
        finally
        {
            window.Close();
        }
    });

    [Fact]
    public Task Render_WhenBaseVariantDiscoveryFails_DoesNotRetryOnEachRender() => HarnessSession.Run(async () =>
    {
        var service = Substitute.For<ITerrainAssetService>();
        service.GetAvailableVariants(Biome, TerrainAssetType.Base, "base")
            .Returns(Task.FromException<IReadOnlyList<int>>(new InvalidOperationException("boom")));

        var renderer = CreateRenderer(service, new Hex(new HexCoordinates(0, 0)));
        await renderer.PrefetchAllBitmapsAsync();
        var window = ShowInWindow(renderer);
        try
        {
            RenderPixels(renderer);
            RenderPixels(renderer);
            await renderer.BitmapCache.WhenAllDecoded();
            Dispatcher.UIThread.RunJobs();
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
            Dispatcher.UIThread.RunJobs();
            RenderPixels(renderer);
            await renderer.BitmapCache.WhenAllDecoded();

            await service.Received(1).GetAvailableVariants(Biome, TerrainAssetType.Base, "base");
        }
        finally
        {
            window.Close();
        }
    });

    [Fact]
    public Task Render_WhenOverlayVariantDiscoveryFails_DoesNotRetryOnEachRender() => HarnessSession.Run(async () =>
    {
        var service = Substitute.For<ITerrainAssetService>();
        service.GetAvailableVariants(Biome, TerrainAssetType.Base, "base")
            .Returns(Task.FromResult<IReadOnlyList<int>>([0]));
        service.GetBaseBiomeImage(Biome, 0).Returns(Task.FromResult<byte[]?>(Png(BlackPng)));
        service.GetAvailableVariants(Biome, TerrainAssetType.Overlay, "lightwoods")
            .Returns(Task.FromException<IReadOnlyList<int>>(new InvalidOperationException("boom")));

        var hex = new Hex(new HexCoordinates(0, 0));
        hex.AddTerrain(new LightWoodsTerrain());

        var renderer = CreateRenderer(service, hex);
        await renderer.PrefetchAllBitmapsAsync();
        var window = ShowInWindow(renderer);
        try
        {
            RenderPixels(renderer);
            RenderPixels(renderer);
            await renderer.BitmapCache.WhenAllDecoded();
            Dispatcher.UIThread.RunJobs();
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
            Dispatcher.UIThread.RunJobs();
            RenderPixels(renderer);
            await renderer.BitmapCache.WhenAllDecoded();

            await service.Received(1).GetAvailableVariants(Biome, TerrainAssetType.Overlay, "lightwoods");
        }
        finally
        {
            window.Close();
        }
    });

    private static HexRenderControl CreateRenderer(ITerrainAssetService service, params Hex[] hexes)
    {
        var renderer = new HexRenderControl(service, null, Scheduler.Immediate, null)
        {
            Width = Width,
            Height = Height
        };
        var data = hexes.Select(hex => new HexRenderData(hex, [], null, null)).ToList();
        renderer.SetHexData(data, new HexRenderConfiguration(false, false, false));
        return renderer;
    }

    private static Window ShowInWindow(HexRenderControl renderer)
    {
        var window = new Window
        {
            Width = Width,
            Height = Height,
            Content = renderer
        };
        window.Show();
        window.UpdateLayout();
        Dispatcher.UIThread.RunJobs();
        AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        Dispatcher.UIThread.RunJobs();
        return window;
    }

    private static byte[] RenderPixels(HexRenderControl renderer)
    {
        var png = renderer.RenderToPngBytes(Width, Height);
        using var bitmap = new Bitmap(new MemoryStream(png));
        return ExtractPixels(bitmap);
    }

    private static byte[] PixelFromPng(string base64)
    {
        using var bitmap = new Bitmap(new MemoryStream(Png(base64)));
        return PixelAt(ExtractPixels(bitmap), 0, 0);
    }

    private static byte[] ExtractPixels(Bitmap bitmap)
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

    private static byte[] PixelAt(byte[] pixels, int x, int y)
    {
        var offset = (y * Width + x) * 4;
        return pixels.AsSpan(offset, 4).ToArray();
    }

    private static byte[] Png(string base64) => Convert.FromBase64String(base64);
}
