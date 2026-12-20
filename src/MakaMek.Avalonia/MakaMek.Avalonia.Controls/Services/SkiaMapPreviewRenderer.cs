using Avalonia.Media.Imaging;
using Microsoft.Extensions.Logging;
using Sanet.MakaMek.Assets.Models.Terrains;
using Sanet.MakaMek.Assets.Services;
using Sanet.MakaMek.Core.Services;
using Sanet.MakaMek.Map.Models;
using Sanet.MakaMek.Map.Models.Terrains;
using Sanet.MakaMek.Map.Services;
using SkiaSharp;

namespace Sanet.MakaMek.Avalonia.Controls.Services;

public class SkiaMapPreviewRenderer : IMapPreviewRenderer
{
    private static readonly SKColor ClearTerrainColor = new(0x8F, 0xA5, 0x57);
    private static readonly SKColor LightWoodsColor = new(0x6B, 0x8E, 0x23);
    private static readonly SKColor HeavyWoodsColor = new(0x55, 0x6B, 0x2F);
    private static readonly SKColor RoughColor = new(0x70, 0x78, 0x72);
    private static readonly SKColor WaterColor = new(0x46, 0x82, 0xB4);
    private static readonly SKColor BackgroundColor = new(0xE0, 0xE0, 0xE0);
    private static readonly SKColor RoadColor = new(0x33, 0x33, 0x33);
    private static readonly SKColor RubbleColor = new(0x8B, 0x7D, 0x6B);
    private const float HexFillScale = 0.95f;
    private const float ElevationOutlineScale = HexFillScale * 0.85f;
    private static readonly (double X, double Y)[] HexCorners = HexagonGeometry.GetCorners();

    private static readonly (float Dx, float Dy)[] DirectionOffsets =
    [
        (0, -43.3f),
        (37.5f, -21.65f),
        (37.5f, 21.65f),
        (0, 43.3f),
        (-37.5f, 21.65f),
        (-37.5f, -21.65f)
    ];

    private readonly ITerrainBitmaskService _bitmaskService;
    private readonly ITerrainAssetService? _terrainAssetService;
    private readonly ILogger<SkiaMapPreviewRenderer>? _logger;

    public SkiaMapPreviewRenderer(
        ITerrainBitmaskService bitmaskService,
        ITerrainAssetService? terrainAssetService = null,
        ILogger<SkiaMapPreviewRenderer>? logger = null)
    {
        _bitmaskService = bitmaskService;
        _terrainAssetService = terrainAssetService;
        _logger = logger;
    }

    public async Task<object?> GeneratePreview(IBattleMap map, int previewWidth = 300, CancellationToken cancellationToken = default)
    {
        if (previewWidth <= 0) throw new ArgumentOutOfRangeException(nameof(previewWidth));

        var manifest = await ResolveManifestAsync(map.Biome, cancellationToken);
        var palette = PreviewPalette.FromManifest(manifest?.PreviewColors);

        return await Task.Run<object?>(() =>
        {
            cancellationToken.ThrowIfCancellationRequested();

            var width = map.Width;
            var height = map.Height;
            const double hexWidth = HexCoordinatesPixelExtensions.HexWidth;
            const double hexHeight = HexCoordinatesPixelExtensions.HexHeight;
            const double horizontalSpacing = hexWidth * 0.75;
            const double verticalShift = hexHeight * 0.5;

            var minX = horizontalSpacing;
            var minY = verticalShift;
            var maxX = width * horizontalSpacing + hexWidth;
            var maxY = height * hexHeight + (width >= 2 ? hexHeight : verticalShift);
            var mapPixelWidth = Math.Max(1, maxX - minX);
            var mapPixelHeight = Math.Max(1, maxY - minY);

            var scale = previewWidth / mapPixelWidth;
            var scaleF = (float)scale;
            var previewHeight = Math.Max(1, (int)Math.Ceiling(mapPixelHeight * scale));

            var hexPixelWidth = (float)(hexWidth * scale);
            var hexPixelHeight = (float)(hexHeight * scale);
            var fillInradius = (float)(hexHeight * 0.5 * scale * HexFillScale);

            var imageInfo = new SKImageInfo(previewWidth, previewHeight);
            using var surface = SKSurface.Create(imageInfo);
            if (surface == null) return null;
            var canvas = surface.Canvas;
            canvas.Clear(palette.Background);

            using var fillPath = CreateHexPath(HexFillScale);
            using var elevationPath = CreateHexPath(ElevationOutlineScale);

            using var paint = new SKPaint();
            paint.IsAntialias = true;
            paint.Style = SKPaintStyle.Fill;

            using var strokePaint = new SKPaint();
            strokePaint.IsAntialias = true;
            strokePaint.Style = SKPaintStyle.Stroke;
            strokePaint.StrokeWidth = (float)(hexWidth * HexFillScale * 0.15);

            using var roadPaint = new SKPaint();
            roadPaint.IsAntialias = true;
            roadPaint.Style = SKPaintStyle.Stroke;
            roadPaint.StrokeWidth = hexPixelWidth * HexFillScale * 0.2f;
            roadPaint.Color = palette.Road;

            using var rubbleDotPaint = new SKPaint();
            rubbleDotPaint.IsAntialias = true;
            rubbleDotPaint.Style = SKPaintStyle.Fill;
            rubbleDotPaint.Color = SKColors.Black;

            for (var q = 1; q <= width; q++)
            {
                for (var r = 1; r <= height; r++)
                {
                    if ((q * height + r) % 64 == 0 && cancellationToken.IsCancellationRequested)
                        return null;

                    var coordinates = new HexCoordinates(q, r);
                    var hex = map.GetHex(coordinates);
                    if (hex == null) continue;

                    var hexX = (float)((coordinates.H - minX) * scale);
                    var hexY = (float)((coordinates.V - minY) * scale);
                    var centerX = hexX + hexPixelWidth * 0.5f;
                    var centerY = hexY + hexPixelHeight * 0.5f;

                    paint.Color = GetTerrainColor(hex, palette);
                    DrawHex(canvas, fillPath, hexX, hexY, scaleF, paint);

                    if (hex.HasTerrain(MakaMekTerrains.Road) || hex.HasTerrain(MakaMekTerrains.Bridge))
                    {
                        var mask = _bitmaskService.ComputeRoadConnectivityMask(map, coordinates);
                        for (var i = 0; i < 6; i++)
                        {
                            if ((mask & (1 << i)) == 0) continue;
                            var offset = DirectionOffsets[i];
                            canvas.DrawLine(centerX, centerY,
                                centerX + offset.Dx * scaleF,
                                centerY + offset.Dy * scaleF,
                                roadPaint);
                        }
                    }

                    if (hex.HasTerrain(MakaMekTerrains.Rubble))
                    {
                        var dots = GenerateRubbleDots(coordinates, fillInradius);
                        foreach (var dot in dots)
                        {
                            canvas.DrawCircle(centerX + dot.OffsetX, centerY + dot.OffsetY, dot.Radius, rubbleDotPaint);
                        }
                    }

                    if (hex.Level == 0) continue;

                    strokePaint.Color = GetElevationRingColor(hex, palette);
                    DrawHex(canvas, elevationPath, hexX, hexY, scaleF, strokePaint);
                }
            }

            using var image = surface.Snapshot();
            using var data = image.Encode(SKEncodedImageFormat.Png, 100);
            using var stream = data.AsStream();
            return new Bitmap(stream);
        }, cancellationToken);
    }

    private static SKPath CreateHexPath(float scale)
    {
        const double centerX = HexCoordinatesPixelExtensions.HexWidth * 0.5;
        const double centerY = HexCoordinatesPixelExtensions.HexHeight * 0.5;
        var path = new SKPath();
        path.MoveTo(
            (float)(centerX + (HexCorners[0].X - centerX) * scale),
            (float)(centerY + (HexCorners[0].Y - centerY) * scale));
        for (var i = 1; i < HexCorners.Length; i++)
        {
            path.LineTo(
                (float)(centerX + (HexCorners[i].X - centerX) * scale),
                (float)(centerY + (HexCorners[i].Y - centerY) * scale));
        }

        path.Close();
        return path;
    }

    private static void DrawHex(SKCanvas canvas, SKPath path, float hexX, float hexY, float scale, SKPaint paint)
    {
        canvas.Save();
        canvas.Translate(hexX, hexY);
        canvas.Scale(scale);
        canvas.DrawPath(path, paint);
        canvas.Restore();
    }

    private static SKColor GetTerrainColor(Hex hex, PreviewPalette palette)
    {
        var terrain = hex.GetTerrains().FirstOrDefault(t => t.Id
            is MakaMekTerrains.Clear
            or MakaMekTerrains.LightWoods
            or MakaMekTerrains.HeavyWoods
            or MakaMekTerrains.Rough
            or MakaMekTerrains.Water
            or MakaMekTerrains.Rubble);

        if (terrain == null)
            return palette.Clear;

        return terrain.Id switch
        {
            MakaMekTerrains.Clear => palette.Clear,
            MakaMekTerrains.LightWoods => palette.LightWoods,
            MakaMekTerrains.HeavyWoods => palette.HeavyWoods,
            MakaMekTerrains.Rough => palette.Rough,
            MakaMekTerrains.Water => palette.Water,
            MakaMekTerrains.Rubble => palette.Rubble,
            _ => palette.Clear
        };
    }

    private static SKColor GetElevationRingColor(Hex hex, PreviewPalette palette)
    {
        if (hex.Level > 0)
        {
            if (palette.ElevationAbove.HasValue)
                return palette.ElevationAbove.Value;
            var darkValue = 0x77L - hex.Level * 0x22L;
            var dark = (byte)Math.Clamp(darkValue, 0x10L, 0x77L);
            return new SKColor(dark, dark, dark);
        }

        if (palette.ElevationBelow.HasValue)
            return palette.ElevationBelow.Value;
        var absLevel = Math.Abs((long)hex.Level);
        var lightValue = 0x88L + absLevel * 0x22L;
        var light = (byte)Math.Clamp(lightValue, 0x88L, 0xFFL);
        return new SKColor(light, light, light, 0xDD);
    }

    private async Task<BiomeManifest?> ResolveManifestAsync(string? biomeId, CancellationToken cancellationToken)
    {
        if (_terrainAssetService == null || string.IsNullOrWhiteSpace(biomeId))
            return null;

        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            return await _terrainAssetService.GetBiomeManifest(biomeId);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger?.LogWarning(ex,
                "Failed to resolve biome manifest for '{BiomeId}'; using default preview palette.",
                biomeId);
            return null;
        }
    }

    private sealed record PreviewPalette(
        SKColor Clear,
        SKColor LightWoods,
        SKColor HeavyWoods,
        SKColor Rough,
        SKColor Water,
        SKColor Road,
        SKColor Rubble,
        SKColor Background,
        SKColor? ElevationAbove,
        SKColor? ElevationBelow)
    {
        public static PreviewPalette FromManifest(BiomePreviewColors? colors) => new(
            Parse(colors?.Clear, ClearTerrainColor),
            Parse(colors?.LightWoods, LightWoodsColor),
            Parse(colors?.HeavyWoods, HeavyWoodsColor),
            Parse(colors?.Rough, RoughColor),
            Parse(colors?.Water, WaterColor),
            Parse(colors?.Road, RoadColor),
            Parse(colors?.Rubble, RubbleColor),
            Parse(colors?.Background, BackgroundColor),
            ParseNullable(colors?.ElevationAbove),
            ParseNullable(colors?.ElevationBelow));

        private static SKColor Parse(string? value, SKColor fallback)
        {
            return ParseNullable(value) ?? fallback;
        }

        private static SKColor? ParseNullable(string? value)
        {
            if (value is not { Length: 7 } || value[0] != '#') return null;
            if (!byte.TryParse(value.AsSpan(1, 2), System.Globalization.NumberStyles.HexNumber, null, out var r)) return null;
            if (!byte.TryParse(value.AsSpan(3, 2), System.Globalization.NumberStyles.HexNumber, null, out var g)) return null;
            if (!byte.TryParse(value.AsSpan(5, 2), System.Globalization.NumberStyles.HexNumber, null, out var b)) return null;
            return new SKColor(r, g, b);
        }
    }

    private static (float OffsetX, float OffsetY, float Radius)[] GenerateRubbleDots(HexCoordinates coordinates, float hexInradius)
    {
        var seed = coordinates.Q * 73856093 ^ coordinates.R * 19349663;
        var random = new Random(seed);
        var count = random.Next(3, 6);
        var dots = new (float OffsetX, float OffsetY, float Radius)[count];

        for (var i = 0; i < count; i++)
        {
            var dotRadius = hexInradius * (0.1f + (float)random.NextDouble() * 0.1f);
            var maxDistance = hexInradius * 0.95f - dotRadius;
            var distance = maxDistance > 0 ? (float)random.NextDouble() * maxDistance : 0;
            var angle = (float)(random.NextDouble() * 2 * Math.PI);

            dots[i] = (
                (float)Math.Cos(angle) * distance,
                (float)Math.Sin(angle) * distance,
                dotRadius);
        }

        return dots;
    }
}
