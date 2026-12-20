using Sanet.MakaMek.Map.Factories;
using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Media.Imaging;
using Sanet.MakaMek.Avalonia.Controls.Services;
using Sanet.MakaMek.Map.Models;
using Sanet.MakaMek.Map.Models.Terrains;
using Sanet.MakaMek.Map.Services;
using Shouldly;

namespace MakaMek.Avalonia.AppTests;

/// <summary>
/// The preview must apply the same road-level rule as the map renderer: a road or bridge
/// neighbour two or more levels away is not connected. These tests drive the concrete
/// <see cref="SkiaMapPreviewRenderer"/> end to end and inspect the rendered pixels, so a
/// regression to raw masks (which would draw the connection regardless of level) fails here.
///
/// This lives in the AppTests assembly because it is the one configured with real Skia drawing;
/// MakaMek.Avalonia.Tests uses no-op headless drawing, where the produced bitmap is a 1x1
/// placeholder with no pixels to inspect.
/// </summary>
public class MapPreviewRendererTests
{
    private const int PreviewWidth = 300;
    private const double HexWidth = HexCoordinatesPixelExtensions.HexWidth;
    private const double HexHeight = HexCoordinatesPixelExtensions.HexHeight;
    private const double HorizontalSpacing = HexWidth * 0.75;
    private const double FillScale = 0.95;
    private const double ElevationOutlineScale = FillScale * 0.85;

    private const byte BackgroundColor = 0xE0;
    private const byte ClearRed = 0x8F;
    private const byte ClearGreen = 0xA5;
    private const byte ClearBlue = 0x57;
    private const byte RoadGray = 0x33;

    [Fact]
    public Task GeneratePreview_DoesNotConnectBridgeTwoLevelsAboveRoad() => HarnessSession.Run(async () =>
    {
        // baseline: the neighbour exists but carries no road/bridge, so no connection can be drawn
        var baseline = await RenderPixels(CreateMap(neighbourTerrain: null));

        // rejected: the bridge surface is two levels above the road surface
        var rejected = await RenderPixels(CreateMap(new BridgeTerrain(2, 0)));

        // accepted: the bridge surface is one level above the road surface
        var accepted = await RenderPixels(CreateMap(new BridgeTerrain(1, 0)));

        // The rejected neighbour must render exactly like a neighbour with no road at all.
        rejected.ShouldBe(baseline);
        // Sanity check: the accepted neighbour does draw a connecting line.
        accepted.ShouldNotBe(baseline);
    });

    [Fact]
    public Task GeneratePreview_DrawsSixSidedFlatTopHexCells() => HarnessSession.Run(async () =>
    {
        var map = (BattleMap)new BattleMapFactory().CreateEmpty(1, 1);
        map.AddHex(new Hex(new HexCoordinates(1, 1)));
        var image = await RenderImage(map);

        var (scale, _) = GridMetrics(1, 1, PreviewWidth);
        var (centerX, centerY) = HexCenter(1, 1, scale);
        var fillApothem = HexHeight * 0.5 * FillScale * scale;
        var fillRadius = HexWidth * 0.5 * FillScale * scale;

        bool IsFill(int x, int y) =>
            image.DistanceToColor(x, y, ClearRed, ClearGreen, ClearBlue)
            < image.DistanceToColor(x, y, BackgroundColor, BackgroundColor, BackgroundColor);

        for (var i = 0; i < 6; i++)
        {
            var sideDistance = ScanBoundary(image, centerX, centerY, Math.PI / 6 + i * Math.PI / 3, IsFill);
            var vertexDistance = ScanBoundary(image, centerX, centerY, i * Math.PI / 3, IsFill);

            Math.Abs(sideDistance - fillApothem).ShouldBeLessThan(3.5,
                $"side {i} should be the flat edge of the hex at the fill apothem");
            Math.Abs(vertexDistance - fillRadius).ShouldBeLessThan(4.0,
                $"vertex {i} should reach the fill circumradius");
            vertexDistance.ShouldBeGreaterThan(sideDistance + 5.0,
                "a flat-top hex must extend farther at its vertices than at its flat sides");
        }
    });

    [Fact]
    public Task GeneratePreview_StaggersColumnsAndPreservesCellColors() => HarnessSession.Run(async () =>
    {
        var map = (BattleMap)new BattleMapFactory().CreateEmpty(2, 2);
        map.AddHex(new Hex(new HexCoordinates(1, 1)));
        var water = new Hex(new HexCoordinates(2, 1));
        water.AddTerrain(new WaterTerrain(-1));
        map.AddHex(water);
        var rough = new Hex(new HexCoordinates(1, 2));
        rough.AddTerrain(new RoughTerrain());
        map.AddHex(rough);
        var lightWoods = new Hex(new HexCoordinates(2, 2));
        lightWoods.AddTerrain(new LightWoodsTerrain());
        map.AddHex(lightWoods);

        var image = await RenderImage(map);
        var (scale, _) = GridMetrics(2, 2, PreviewWidth);

        AssertCenterColor(image, 1, 1, scale, ClearRed, ClearGreen, ClearBlue, "clear hex (1,1)");
        AssertCenterColor(image, 2, 1, scale, 0x46, 0x82, 0xB4, "water hex (2,1)");
        AssertCenterColor(image, 1, 2, scale, 0x70, 0x78, 0x72, "rough hex (1,2)");
        AssertCenterColor(image, 2, 2, scale, 0x6B, 0x8E, 0x23, "light woods hex (2,2)");

        var (_, firstColumnRow1Y) = HexCenter(1, 1, scale);
        var (_, secondColumnRow1Y) = HexCenter(2, 1, scale);
        (secondColumnRow1Y - firstColumnRow1Y).ShouldBe(HexHeight * 0.5 * scale, 0.01,
            "odd and even columns must be staggered by half a hex");
    });

    [Fact]
    public Task GeneratePreview_KeepsPerimeterVisible_OnSingleColumnMap() => HarnessSession.Run(async () =>
    {
        var map = CreateClearMap(1, 4);
        var image = await RenderImage(map);
        var (scale, expectedHeight) = GridMetrics(1, 4, PreviewWidth);

        image.Width.ShouldBe(PreviewWidth);
        image.Height.ShouldBe(expectedHeight);
        AssertBackgroundBorder(image);

        for (var r = 1; r <= 4; r++)
            AssertCenterColor(image, 1, r, scale, ClearRed, ClearGreen, ClearBlue, $"single-column hex (1,{r})");
    });

    [Fact]
    public Task GeneratePreview_KeepsPerimeterVisible_OnRectangularMap() => HarnessSession.Run(async () =>
    {
        var map = CreateClearMap(3, 2);
        var image = await RenderImage(map);
        var (scale, expectedHeight) = GridMetrics(3, 2, PreviewWidth);

        image.Width.ShouldBe(PreviewWidth);
        image.Height.ShouldBe(expectedHeight);
        AssertBackgroundBorder(image);

        for (var q = 1; q <= 3; q++)
        {
            for (var r = 1; r <= 2; r++)
                AssertCenterColor(image, q, r, scale, ClearRed, ClearGreen, ClearBlue, $"rectangular hex ({q},{r})");
        }
    });

    [Fact]
    public Task GeneratePreview_DrawsElevationOutlineAroundEveryHexSide() => HarnessSession.Run(async () =>
    {
        var elevatedMap = (BattleMap)new BattleMapFactory().CreateEmpty(1, 1);
        elevatedMap.AddHex(new Hex(new HexCoordinates(1, 1), 1));
        var elevated = await RenderImage(elevatedMap);

        var (scale, _) = GridMetrics(1, 1, PreviewWidth);
        var (centerX, centerY) = HexCenter(1, 1, scale);
        AssertCenterColor(elevated, 1, 1, scale, ClearRed, ClearGreen, ClearBlue, "elevated hex fill");

        const byte outlineGray = 0x55;
        var outlineApothem = HexHeight * 0.5 * ElevationOutlineScale * scale;
        for (var i = 0; i < 6; i++)
        {
            var angle = Math.PI / 6 + i * Math.PI / 3;
            var x = (int)Math.Round(centerX + Math.Cos(angle) * outlineApothem);
            var y = (int)Math.Round(centerY + Math.Sin(angle) * outlineApothem);
            ShouldHaveColor(elevated, x, y, outlineGray, outlineGray, outlineGray,
                $"elevation outline at side {i}", tolerance: 3);
        }

        var flatMap = (BattleMap)new BattleMapFactory().CreateEmpty(1, 1);
        flatMap.AddHex(new Hex(new HexCoordinates(1, 1)));
        var flat = await RenderImage(flatMap);
        flat.HasApproximateColor(outlineGray, outlineGray, outlineGray, tolerance: 3)
            .ShouldBeFalse("a level-0 hex must not draw an elevation outline");
    });

    [Fact]
    public Task GeneratePreview_KeepsRubbleDotsInsideTheirHex() => HarnessSession.Run(async () =>
    {
        var map = (BattleMap)new BattleMapFactory().CreateEmpty(1, 1);
        var hex = new Hex(new HexCoordinates(1, 1));
        hex.AddTerrain(new RubbleTerrain());
        map.AddHex(hex);
        var image = await RenderImage(map);

        var (scale, _) = GridMetrics(1, 1, PreviewWidth);
        var (centerX, centerY) = HexCenter(1, 1, scale);
        var fillApothem = HexHeight * 0.5 * FillScale * scale;
        const double halfSqrt3 = 0.8660254037844386;

        var darkPixels = 0;
        for (var y = 0; y < image.Height; y++)
        {
            for (var x = 0; x < image.Width; x++)
            {
                var (c0, c1, c2, _) = image.PixelAt(x, y);
                if (Math.Max(c0, Math.Max(c1, c2)) >= 80) continue;

                darkPixels++;
                var dx = x + 0.5 - centerX;
                var dy = y + 0.5 - centerY;
                var hexDistance = Math.Max(Math.Abs(dy),
                    Math.Max(Math.Abs(halfSqrt3 * dx + 0.5 * dy),
                        Math.Abs(halfSqrt3 * dx - 0.5 * dy)));
                hexDistance.ShouldBeLessThanOrEqualTo(fillApothem + 1.5,
                    $"rubble pixel ({x},{y}) must stay inside the hex cell");
            }
        }

        darkPixels.ShouldBeGreaterThan(0, "the rubble hex should draw dark rubble dots");
    });

    [Fact]
    public Task GeneratePreview_DrawsRoadAcrossSharedHexEdge() => HarnessSession.Run(async () =>
    {
        var roadMap = CreateClearMap(2, 2);
        roadMap.GetHex(new HexCoordinates(2, 1))!.AddTerrain(new RoadTerrain());
        roadMap.GetHex(new HexCoordinates(2, 2))!.AddTerrain(new RoadTerrain());
        var roadImage = await RenderImage(roadMap);

        var (scale, _) = GridMetrics(2, 2, PreviewWidth);
        var (firstX, firstY) = HexCenter(2, 1, scale);
        var (secondX, secondY) = HexCenter(2, 2, scale);
        var midX = (int)Math.Round((firstX + secondX) / 2);
        var midY = (int)Math.Round((firstY + secondY) / 2);

        ShouldHaveColor(roadImage, midX, midY - 2, RoadGray, RoadGray, RoadGray,
            "road connection at the shared edge");
        ShouldHaveColor(roadImage, midX, midY + 2, RoadGray, RoadGray, RoadGray,
            "road connection at the shared edge from the other hex");

        var clearImage = await RenderImage(CreateClearMap(2, 2));
        clearImage.Matches(midX, midY - 2, BackgroundColor, BackgroundColor, BackgroundColor, tolerance: 2)
            .ShouldBeTrue("a clear neighbour pair must leave the shared-edge gap as background");
    });

    private static BattleMap CreateMap(Terrain? neighbourTerrain)
    {
        var map = (BattleMap)new BattleMapFactory().CreateEmpty(3, 3);

        var road = new Hex(new HexCoordinates(2, 2));
        road.AddTerrain(new RoadTerrain());
        map.AddHex(road);

        var neighbour = new Hex(new HexCoordinates(2, 1));
        if (neighbourTerrain != null)
            neighbour.AddTerrain(neighbourTerrain);
        map.AddHex(neighbour);

        return map;
    }

    private static BattleMap CreateClearMap(int width, int height)
    {
        var map = (BattleMap)new BattleMapFactory().CreateEmpty(width, height);
        for (var q = 1; q <= width; q++)
        {
            for (var r = 1; r <= height; r++)
                map.AddHex(new Hex(new HexCoordinates(q, r)));
        }

        return map;
    }

    private static (double Scale, int Height) GridMetrics(int width, int height, int previewWidth)
    {
        var mapPixelWidth = width * HorizontalSpacing + HexWidth - HorizontalSpacing;
        var mapPixelHeight = height * HexHeight + (width >= 2 ? HexHeight * 0.5 : 0);
        var scale = previewWidth / mapPixelWidth;
        return (scale, Math.Max(1, (int)Math.Ceiling(mapPixelHeight * scale)));
    }

    private static (double X, double Y) HexCenter(int q, int r, double scale)
    {
        var hexX = (q - 1) * HorizontalSpacing * scale;
        var v = r * HexHeight - (q % 2 == 0 ? 0 : HexHeight * 0.5);
        var hexY = (v - HexHeight * 0.5) * scale;
        return (hexX + HexWidth * 0.5 * scale, hexY + HexHeight * 0.5 * scale);
    }

    private static void AssertCenterColor(RenderedImage image, int q, int r, double scale,
        byte red, byte green, byte blue, string context)
    {
        var (centerX, centerY) = HexCenter(q, r, scale);
        ShouldHaveColor(image, (int)Math.Round(centerX), (int)Math.Round(centerY),
            red, green, blue, context);
    }

    private static void ShouldHaveColor(RenderedImage image, int x, int y, byte red, byte green, byte blue,
        string context, int tolerance = 2)
    {
        image.Matches(x, y, red, green, blue, tolerance)
            .ShouldBeTrue($"{context}: expected color ({red},{green},{blue}) at ({x},{y}), got {image.ColorTextAt(x, y)}");
    }

    private static void AssertBackgroundBorder(RenderedImage image)
    {
        for (var x = 0; x < image.Width; x++)
        {
            image.Matches(x, 0, BackgroundColor, BackgroundColor, BackgroundColor, tolerance: 0)
                .ShouldBeTrue($"top border pixel ({x},0) must stay background");
            image.Matches(x, image.Height - 1, BackgroundColor, BackgroundColor, BackgroundColor, tolerance: 0)
                .ShouldBeTrue($"bottom border pixel ({x},{image.Height - 1}) must stay background");
        }

        for (var y = 0; y < image.Height; y++)
        {
            image.Matches(0, y, BackgroundColor, BackgroundColor, BackgroundColor, tolerance: 0)
                .ShouldBeTrue($"left border pixel (0,{y}) must stay background");
            image.Matches(image.Width - 1, y, BackgroundColor, BackgroundColor, BackgroundColor, tolerance: 0)
                .ShouldBeTrue($"right border pixel ({image.Width - 1},{y}) must stay background");
        }
    }

    private static double ScanBoundary(RenderedImage image, double centerX, double centerY, double angle,
        Func<int, int, bool> isInside)
    {
        var maxDistance = Math.Max(image.Width, image.Height);
        var lastInside = 0.0;
        var seenInside = false;
        for (var distance = 0.0; distance <= maxDistance; distance += 0.25)
        {
            var x = (int)Math.Round(centerX + Math.Cos(angle) * distance);
            var y = (int)Math.Round(centerY + Math.Sin(angle) * distance);
            if (x < 0 || y < 0 || x >= image.Width || y >= image.Height) break;

            if (isInside(x, y))
            {
                seenInside = true;
                lastInside = distance;
            }
            else if (seenInside)
            {
                break;
            }
        }

        return lastInside;
    }

    private static async Task<byte[]> RenderPixels(BattleMap map) =>
        (await RenderImage(map)).Pixels;

    private static async Task<RenderedImage> RenderImage(BattleMap map)
    {
        var renderer = new SkiaMapPreviewRenderer(new TerrainBitmaskService());
        var result = await renderer.GeneratePreview(map, PreviewWidth);
        using var bitmap = result.ShouldBeOfType<Bitmap>();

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

        return new RenderedImage(size.Width, size.Height, pixels);
    }

    private sealed class RenderedImage(int width, int height, byte[] pixels)
    {
        public int Width { get; } = width;
        public int Height { get; } = height;
        public byte[] Pixels { get; } = pixels;

        public (byte C0, byte C1, byte C2, byte Alpha) PixelAt(int x, int y)
        {
            var index = (y * Width + x) * 4;
            return (Pixels[index], Pixels[index + 1], Pixels[index + 2], Pixels[index + 3]);
        }

        public int DistanceToColor(int x, int y, byte red, byte green, byte blue)
        {
            var (c0, c1, c2, _) = PixelAt(x, y);
            var straight = Math.Abs(c0 - red) + Math.Abs(c1 - green) + Math.Abs(c2 - blue);
            var swapped = Math.Abs(c2 - red) + Math.Abs(c1 - green) + Math.Abs(c0 - blue);
            return Math.Min(straight, swapped);
        }

        public bool Matches(int x, int y, byte red, byte green, byte blue, int tolerance) =>
            DistanceToColor(x, y, red, green, blue) <= tolerance * 3;

        public bool HasApproximateColor(byte red, byte green, byte blue, int tolerance)
        {
            for (var y = 0; y < Height; y++)
            {
                for (var x = 0; x < Width; x++)
                {
                    if (Matches(x, y, red, green, blue, tolerance)) return true;
                }
            }

            return false;
        }

        public string ColorTextAt(int x, int y)
        {
            var (c0, c1, c2, alpha) = PixelAt(x, y);
            return $"({c0},{c1},{c2},{alpha})";
        }
    }
}
