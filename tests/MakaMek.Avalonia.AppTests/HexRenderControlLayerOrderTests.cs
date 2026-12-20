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
using Sanet.MakaMek.Map.Models.Terrains;
using Sanet.MakaMek.Presentation;
using Sanet.MakaMek.Presentation.Models.Highlights;
using Shouldly;
using SkiaSharp;

namespace MakaMek.Avalonia.AppTests;

/// <summary>
/// Locks the canonical terrain layer order and the cross-hex invariants it exists for:
/// every base is drawn before any water/overlay, elevation edges draw over water, and
/// overlays are not cut off by a later neighbour's base.
/// </summary>
public class HexRenderControlLayerOrderTests
{
    private const string Biome = "";
    private const int Width = 300;
    private const int Height = 400;

    private const string WhitePng =
        "iVBORw0KGgoAAAANSUhEUgAAAFQAAABICAYAAABof9IhAAAAc0lEQVR42u3QQQ0AAAgEILV/57OEHzeIQCdJcWYUCBUqFKFChSJUqFCEChUqFKFChSJUqFCEChWKUKFChSJUqFCEChWKUKFCESpUqFCEChWKUKFCESpUKEKFChWKUKFCESpUKEKFChWKUKFCESpUKEKF/ra5ngSM0OS5QAAAAABJRU5ErkJggg==";

    private const string RedPng =
        "iVBORw0KGgoAAAANSUhEUgAAAFQAAABICAYAAABof9IhAAAAdElEQVR42u3QQQ0AAAgEoNP+nbWEHzeIQE0y4UwrECpUKEKFCkWoUKEIFSpUKEKFCkWoUKEIFSoUoUKFCkWoUKEIFSoUoUKFIlSoUKEIFSoUoUKFIlSoUIQKFSoUoUKFIlSoUIQKFSoUoUKFIlSoUIQK/W0B4RYCjoaZ9TYAAAAASUVORK5CYII=";

    private const string BluePng =
        "iVBORw0KGgoAAAANSUhEUgAAAFQAAABICAYAAABof9IhAAAAdElEQVR42u3QQQ0AAAgEoNP+nbWEHzeIQCUz4UwrECpUKEKFCkWoUKEIFSpUKEKFCkWoUKEIFSoUoUKFCkWoUKEIFSoUoUKFIlSoUKEIFSoUoUKFIlSoUIQKFSoUoUKFIlSoUIQKFSoUoUKFIlSoUIQK/W0B3xgCjkz8ZCkAAAAASUVORK5CYII=";

    private static readonly byte[] BlueSilhouettePng = CreateHexSilhouettePng(SKColors.Blue);

    [Fact]
    public void HexTerrainLayer_DeclaresCanonicalDrawOrder()
    {
        Enum.GetValues<HexTerrainLayer>()
            .Select(layer => layer.ToString())
            .ShouldBe(
            [
                "Ground",
                "WaterSurface",
                "ElevationEdges",
                "Overlays",
                "RoadSurface",
                "BridgeDeck",
                "OutlineAndHighlights",
                "Labels",
                "BoundaryOutlines"
            ]);
    }

    [Fact]
    public Task Render_ConnectedWaterHexes_DoNotShowBaseAlongSeam() => HarnessSession.Run(async () =>
    {
        var service = CreateBaseService();
        service.GetWaterTextureImage(Biome, Arg.Any<CanonicalBitmaskResult>())
            .Returns(Task.FromResult<byte[]?>(BlueSilhouettePng));

        var upper = new Hex(new HexCoordinates(1, 1));
        var lower = new Hex(new HexCoordinates(0, 1));
        var water = new CanonicalBitmaskResult(0b000001, 0);
        var data = new[]
        {
            new HexRenderData(upper, [], water, null),
            new HexRenderData(lower, [], water, null)
        };

        var renderer = CreateRenderer(service, data);
        await renderer.PrefetchAllBitmapsAsync();
        var window = ShowInWindow(renderer);
        try
        {
            var pixels = RenderPixels(renderer);
            var blue = PixelFromPng(BlueSilhouettePng, 50, 43);

            // Everything inside the overlap of the two hex rectangles is covered by water
            // silhouettes, so the base colour may not survive anywhere in that region.
            AssertOverlapFilled(pixels, blue, "water");
        }
        finally
        {
            window.Close();
        }
    });

    [Fact]
    public Task Render_ConnectedRoadHexes_DoNotShowBaseAlongSeam() => HarnessSession.Run(async () =>
    {
        var service = CreateBaseService();
        service.GetRoadTextureImage(Biome, Arg.Any<CanonicalBitmaskResult>())
            .Returns(Task.FromResult<byte[]?>(BlueSilhouettePng));

        var upper = new Hex(new HexCoordinates(1, 1));
        var lower = new Hex(new HexCoordinates(0, 1));
        var road = new CanonicalBitmaskResult(0b000001, 0);
        var data = new[]
        {
            new HexRenderData(upper, [], null, road),
            new HexRenderData(lower, [], null, road)
        };

        var renderer = CreateRenderer(service, data);
        await renderer.PrefetchAllBitmapsAsync();
        var window = ShowInWindow(renderer);
        try
        {
            var pixels = RenderPixels(renderer);
            var blue = PixelFromPng(BlueSilhouettePng, 50, 43);

            AssertOverlapFilled(pixels, blue, "road");
        }
        finally
        {
            window.Close();
        }
    });

    [Fact]
    public Task Render_ElevationEdgeOverWater_IsVisibleInsideHex() => HarnessSession.Run(async () =>
    {
        var service = CreateBaseService();
        service.GetWaterTextureImage(Biome, Arg.Any<CanonicalBitmaskResult>())
            .Returns(Task.FromResult<byte[]?>(Png(BluePng)));
        service.GetEdgeImage(Biome, HexDirection.Top, TerrainAssetType.EdgeTop, Arg.Any<HexCoordinates>())
            .Returns(Task.FromResult<byte[]?>(Png(RedPng)));

        var coords = new HexCoordinates(0, 0);
        var hex = new Hex(coords);
        var data = new[]
        {
            new HexRenderData(hex, [new HexEdge(coords, HexDirection.Top, 1)],
                new CanonicalBitmaskResult(0b000001, 0), null)
        };

        var renderer = CreateRenderer(service, data);
        await renderer.PrefetchAllBitmapsAsync();
        var window = ShowInWindow(renderer);
        try
        {
            var pixels = RenderPixels(renderer);

            PixelAt(pixels, 50, 43).ShouldBe(PixelFromPng(Png(RedPng), 0, 0),
                "elevation edges must draw over water");
        }
        finally
        {
            window.Close();
        }
    });

    [Fact]
    public Task Render_OverlayInUpperHex_IsNotCoveredByLowerNeighbourBase() => HarnessSession.Run(async () =>
    {
        var service = CreateBaseService();
        service.GetAvailableVariants(Biome, TerrainAssetType.Overlay, "lightwoods")
            .Returns(Task.FromResult<IReadOnlyList<int>>([0]));
        service.GetTerrainOverlayImage(Biome, "lightwoods", 0)
            .Returns(Task.FromResult<byte[]?>(Png(RedPng)));

        var upper = new Hex(new HexCoordinates(1, 1));
        upper.AddTerrain(new LightWoodsTerrain());
        var lower = new Hex(new HexCoordinates(0, 1));
        var data = new[]
        {
            new HexRenderData(upper, [], null, null),
            new HexRenderData(lower, [], null, null)
        };

        var renderer = CreateRenderer(service, data);
        await renderer.PrefetchAllBitmapsAsync();
        var window = ShowInWindow(renderer);
        try
        {
            var pixels = RenderPixels(renderer);

            // (90, 120) lies inside the lower hex and inside the upper hex's bitmap rect.
            PixelAt(pixels, 90, 120).ShouldBe(PixelFromPng(Png(RedPng), 0, 0),
                "all bases must draw before any overlay");
        }
        finally
        {
            window.Close();
        }
    });

    [Fact]
    public Task Render_BoundaryOutlines_SkipsHexesOutsideTheScene() => HarnessSession.Run(async () =>
    {
        var renderer = CreateRenderer(Substitute.For<ITerrainAssetService>());
        renderer.SetBoundaryOutlines(new Dictionary<HexCoordinates, HighlightBoundaryOutline>
        {
            [new HexCoordinates(0, 0)] = new(
                0b111111, new AttackReachableHighlight(["PPC"]), 4)
        });

        var window = ShowInWindow(renderer);
        try
        {
            var pixels = RenderPixels(renderer);
            for (var i = 3; i < pixels.Length; i += 4)
                pixels[i].ShouldBe((byte)0, "boundary outlines outside the scene must not draw");
        }
        finally
        {
            window.Close();
        }
    });

    [Fact]
    public Task Render_HighlightStore_UpdatesOnChanges_OrdersByRenderOrder_AndClears() => HarnessSession.Run(async () =>
    {
        var service = CreateBaseService();
        var coordinates = new HexCoordinates(0, 0);
        var hex = new Hex(coordinates);
        using var store = new HexHighlightStore();
        var renderer = new HexRenderControl(service, null, Scheduler.Immediate, null)
        {
            Width = Width,
            Height = Height
        };
        renderer.SetHighlightStore(store);
        renderer.SetHexData(
            [new HexRenderData(hex, [], null, null)],
            new HexRenderConfiguration(false, false, false));
        await renderer.PrefetchAllBitmapsAsync();
        var window = ShowInWindow(renderer);
        try
        {
            byte[] Center() => PixelAt(RenderPixels(renderer), 50, 43);

            var baseline = Center();
            var attack = new AttackReachableHighlight(["PPC"]);
            var movement = new MovementReachableHighlight(MovementType.Walk);

            store.Add(coordinates, attack);
            var attackOnly = Center();
            attackOnly.ShouldNotBe(baseline, "adding a highlight to the store must redraw the scene");

            // Attack is added first but has the higher RenderOrder, so it draws over movement.
            store.Add(coordinates, movement);
            var attackInsertedFirst = Center();
            attackInsertedFirst.ShouldNotBe(attackOnly,
                "both simultaneous highlight types must be drawn");

            store.Clear();
            Center().ShouldBe(baseline, "clearing the store must remove the highlight visuals");

            store.Add(coordinates, movement);
            store.Add(coordinates, attack);
            Center().ShouldBe(attackInsertedFirst,
                "draw order is RenderOrder, independent of insertion order");
        }
        finally
        {
            window.Close();
        }
    });

    private static ITerrainAssetService CreateBaseService()
    {
        var service = Substitute.For<ITerrainAssetService>();
        service.GetAvailableVariants(Biome, TerrainAssetType.Base, "base")
            .Returns(Task.FromResult<IReadOnlyList<int>>([0]));
        service.GetBaseBiomeImage(Biome, 0)
            .Returns(Task.FromResult<byte[]?>(Png(WhitePng)));
        return service;
    }

    private static void AssertOverlapFilled(byte[] pixels, byte[] expected, string layer)
    {
        for (var y = 92; y <= 125; y++)
        {
            for (var x = 80; x <= 95; x++)
            {
                var pixel = PixelAt(pixels, x, y);
                for (var channel = 0; channel < 4; channel++)
                {
                    var delta = Math.Abs(pixel[channel] - expected[channel]);
                    delta.ShouldBeLessThanOrEqualTo(2,
                        $"{layer} seam differs at ({x},{y}) channel {channel}: {pixel[channel]} vs {expected[channel]}");
                }
            }
        }
    }

    private static HexRenderControl CreateRenderer(ITerrainAssetService service, params HexRenderData[] data)
    {
        var renderer = new HexRenderControl(service, null, Scheduler.Immediate, null)
        {
            Width = Width,
            Height = Height
        };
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

    private static byte[] PixelFromPng(byte[] png, int x, int y)
    {
        using var bitmap = new Bitmap(new MemoryStream(png));
        return PixelAt(ExtractPixels(bitmap), x, y, bitmap.PixelSize.Width);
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

    private static byte[] PixelAt(byte[] pixels, int x, int y, int width = Width)
    {
        var offset = (y * width + x) * 4;
        return pixels.AsSpan(offset, 4).ToArray();
    }

    private static byte[] Png(string base64) => Convert.FromBase64String(base64);

    private static byte[] CreateHexSilhouettePng(SKColor color)
    {
        const int width = 100;
        const int height = 87;
        using var bitmap = new SKBitmap(width, height);
        using var canvas = new SKCanvas(bitmap);
        canvas.Clear(SKColors.Transparent);
        using var paint = new SKPaint
        {
            Color = color,
            IsAntialias = false,
            Style = SKPaintStyle.Fill
        };
        using var path = new SKPath();
        path.MoveTo(0, height / 2f);
        path.LineTo(width * 0.25f, height);
        path.LineTo(width * 0.75f, height);
        path.LineTo(width, height / 2f);
        path.LineTo(width * 0.75f, 0);
        path.LineTo(width * 0.25f, 0);
        path.Close();
        canvas.DrawPath(path, paint);
        using var image = SKImage.FromBitmap(bitmap);
        using var data = image.Encode(SKEncodedImageFormat.Png, 100);
        return data.ToArray();
    }
}

