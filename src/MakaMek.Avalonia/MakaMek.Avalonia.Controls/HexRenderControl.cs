using System.Collections.Concurrent;
using System.Globalization;
using System.Reactive.Concurrency;
using System.Reactive.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Sanet.Localization;
using Sanet.MakaMek.Assets.Models.Terrains;
using Sanet.MakaMek.Assets.Services;
using Sanet.MakaMek.Avalonia.Controls.Services;
using Sanet.MakaMek.Map.Models;
using Sanet.MakaMek.Map.Models.Terrains;
using Sanet.MakaMek.Presentation;
using Sanet.MakaMek.Presentation.Models.Highlights;

namespace Sanet.MakaMek.Avalonia.Controls;

public class HexRenderControl : Control
{
    private const int OpaqueHexColorLength = 7;
    private const double RotatedTileOverscan = 1 + 2 / HexCoordinatesPixelExtensions.HexWidth;
    private static readonly HexTerrainLayer[] LayerRenderOrder = Enum.GetValues<HexTerrainLayer>();

    private readonly ILocalizationService? _localizationService;
    private readonly ITerrainAssetService _terrainAssetService;
    private readonly DecodedBitmapCache _bitmapCache;
    private readonly HexTerrainScene _scene;
    private readonly IScheduler _scheduler;
    private HexHighlightStore? _highlightStore;
    private IDisposable? _highlightsSubscription;
    private readonly ConcurrentDictionary<string, IReadOnlyList<int>> _assetVariants = new();
    private readonly ConcurrentDictionary<string, int> _selectedVariants = new();
    private HexRenderConfiguration _configuration = HexRenderConfiguration.Default;
    private readonly List<(HexCoordinates Coordinates, HighlightBoundaryOutline Boundary)> _sortedBoundaryOutlines = [];

    private bool _invalidateQueued;
    private readonly Lock _syncLock = new();
    private readonly Dictionary<HexCoordinates, HashSet<string>> _edgeBitmapKeys = [];
    private readonly Dictionary<HexCoordinates, FormattedText> _coordLabelCache = [];
    private readonly Dictionary<HexCoordinates, FormattedText?> _terrainLabelCache = [];
    private readonly Dictionary<HexCoordinates, List<IHexHighlightType>> _sortedHighlightsCache = [];
    private readonly Dictionary<(string RegionKey, double Thickness), Pen> _boundaryPenCache = [];
    private Task? _prefetchTask;

    private readonly Pen _whiteOutlinePen;
    private readonly Pen _whiteHighlightPen;
    private readonly IBrush _whiteHighlightBrush;
    private IBrush _labelBrush;
    private Pen _labelOutlinePen;
    private int _biomeLabelsRequestId;
    private Color? _appliedLabelColor;
    private readonly (Pen Pen, IBrush Fill) _walkHighlight;
    private readonly (Pen Pen, IBrush Fill) _runHighlight;
    private readonly (Pen Pen, IBrush Fill) _jumpHighlight;
    private readonly (Pen Pen, IBrush Fill) _attackHighlight;
    private readonly (Pen Pen, IBrush Fill) _losBlockingHighlight;

    private readonly Geometry _hexPolygon;
    private readonly Point[] _cornerPoints;
    private readonly List<TaskCompletionSource> _renderTcs = [];

    public HexRenderControl(ITerrainAssetService terrainAssetService,
        ILocalizationService? localizationService,
        IScheduler? scheduler,
        IAvaloniaResourcesLocator? resourcesLocator,
        DecodedBitmapCache? bitmapCache = null)
    {
        _localizationService = localizationService;
        _terrainAssetService = terrainAssetService;
        var scheduler1 = scheduler ?? new SynchronizationContextScheduler(SynchronizationContext.Current!);
        _scheduler = scheduler1;
        // The host owns the decoded-bitmap cache, so detaching or replacing this renderer does
        // not throw away textures the next board refresh can reuse.
        _bitmapCache = bitmapCache ?? new DecodedBitmapCache(terrainAssetService, QueueInvalidate);
        _scene = new HexTerrainScene(scheduler1, QueueInvalidate);
        _scene.HexUpdated += OnHexUpdated;
        _scene.HexRemoved += OnHexRemoved;

        _whiteOutlinePen = new Pen(FindBrush(resourcesLocator, "WhiteHighlightBrush", Brushes.White));
        _whiteHighlightPen = new Pen(FindBrush(resourcesLocator, "WhiteHighlightBrush", Brushes.White));
        _whiteHighlightBrush = FindBrush(resourcesLocator, "WhiteHighlightBrush", Brushes.White);
        _labelBrush = _whiteHighlightBrush;
        _labelOutlinePen = _whiteOutlinePen;

        var walkStroke = FindBrush(resourcesLocator, "WalkReachableStrokeBrush", new SolidColorBrush(Color.Parse("#00BFFF")));
        var walkFill = FindBrush(resourcesLocator, "WalkReachableFillBrush", new SolidColorBrush(Color.Parse("#3300BFFF")));
        _walkHighlight = (new Pen(walkStroke), walkFill);

        var runStroke = FindBrush(resourcesLocator, "RunReachableStrokeBrush", new SolidColorBrush(Color.Parse("#4D5BFF")));
        var runFill = FindBrush(resourcesLocator, "RunReachableFillBrush", new SolidColorBrush(Color.Parse("#404D5BFF")));
        _runHighlight = (new Pen(runStroke), runFill);

        var jumpStroke = FindBrush(resourcesLocator, "JumpReachableStrokeBrush", new SolidColorBrush(Color.Parse("#C77DFF")));
        var jumpFill = FindBrush(resourcesLocator, "JumpReachableFillBrush", new SolidColorBrush(Color.Parse("#40C77DFF")));
        _jumpHighlight = (new Pen(jumpStroke), jumpFill);

        var attackStroke = FindBrush(resourcesLocator, "AttackReachableStrokeBrush", new SolidColorBrush(Color.Parse("#FFB347")));
        var attackFill = FindBrush(resourcesLocator, "AttackReachableFillBrush", new SolidColorBrush(Color.Parse("#33FFB347")));
        _attackHighlight = (new Pen(attackStroke), attackFill);

        var losStroke = FindBrush(resourcesLocator, "LosBlockingStrokeBrush", new SolidColorBrush(Color.Parse("#8B0000")));
        var losFill = FindBrush(resourcesLocator, "LosBlockingFillBrush", new SolidColorBrush(Color.Parse("#338B0000")));
        _losBlockingHighlight = (new Pen(losStroke), losFill);

        var corners = HexagonGeometry.GetCorners();
        _cornerPoints = [.. corners.Select(c => new Point(c.X, c.Y))];

        var sg = new StreamGeometry();
        using (var ctx = sg.Open())
        {
            ctx.BeginFigure(_cornerPoints[0]);
            for (var i = 1; i < _cornerPoints.Length; i++)
                ctx.LineTo(_cornerPoints[i]);
            ctx.EndFigure(true);
        }
        _hexPolygon = sg;
    }

    /// <summary>
    /// Sets the render data and configuration. Entries whose hex is unchanged are reused,
    /// so a refresh does not rebuild subscriptions or reload their textures.
    /// </summary>
    /// <param name="data">The complete render data for the board.</param>
    /// <param name="configuration">Render configuration.</param>
    /// <param name="recreate">
    /// Rebuilds one entry from the live map, so terrain changes can refresh a hex and its
    /// neighbours. Optional; without it a terrain change only redraws the existing data.
    /// </param>
    public void SetHexData(IEnumerable<HexRenderData> data, HexRenderConfiguration configuration,
        Func<HexCoordinates, HexRenderData?>? recreate = null)
    {
        _configuration = configuration;
        _scene.SetHexData(data, recreate);
        RefreshBiomeLabels();
        InvalidateVisual();
    }

    /// <summary>
    /// Replaces or inserts individual hex entries without rebuilding the whole renderer.
    /// Only the affected coordinates and their cached labels are touched.
    /// </summary>
    public void UpdateHexEntries(IEnumerable<HexRenderData> data)
    {
        _scene.UpdateHexEntries(data);
        RefreshBiomeLabels();
    }

    /// <summary>Removes hex entries that are no longer on the board.</summary>
    public void RemoveHexEntries(IEnumerable<HexCoordinates> coordinates)
    {
        _scene.RemoveHexEntries(coordinates);
    }

    /// <summary>Queues a redraw of the current scene.</summary>
    public void Invalidate() => QueueInvalidate();

    public void SetBoundaryOutlines(IReadOnlyDictionary<HexCoordinates, HighlightBoundaryOutline>? outlines)
    {
        _boundaryPenCache.Clear();
        _sortedBoundaryOutlines.Clear();
        if (outlines == null)
        {
            InvalidateVisual();
            return;
        }

        foreach (var (coordinates, boundary) in outlines)
        {
            _sortedBoundaryOutlines.Add((coordinates, boundary));
            var key = (boundary.HighlightType.RegionKey, boundary.Thickness);
            if (_boundaryPenCache.ContainsKey(key)) continue;
            var (highlightPen, _) = GetHighlightPenAndFill(boundary.HighlightType);
            _boundaryPenCache[key] = new Pen(highlightPen?.Brush, boundary.Thickness);
        }
        _sortedBoundaryOutlines.Sort(static (first, second) =>
            HexTerrainScene.HexRenderOrderComparer.Instance.Compare(
                first.Coordinates, second.Coordinates));
        InvalidateVisual();
    }

    /// <summary>
    /// The pen this control will draw the given boundary outline with. Test seam: the pen is
    /// resolved from themed resources when the outlines are set, not when they are drawn.
    /// </summary>
    internal Pen BoundaryPenFor(HighlightBoundaryOutline boundary) =>
        _boundaryPenCache[(boundary.HighlightType.RegionKey, boundary.Thickness)];

    /// <summary>
    /// Sets the Presentation highlight store the renderer reads per-hex highlights from and
    /// subscribes to its per-coordinate change notifications.
    /// </summary>
    public void SetHighlightStore(HexHighlightStore? store)
    {
        if (ReferenceEquals(_highlightStore, store)) return;
        _highlightStore = store;
        _sortedHighlightsCache.Clear();
        SubscribeToHighlights();
        InvalidateVisual();
    }

    public void UpdateConfiguration(HexRenderConfiguration configuration)
    {
        _configuration = configuration;
        InvalidateVisual();
    }

    /// <summary>
    /// Decodes every bitmap the current scene needs before the first render, instead of relying
    /// on <see cref="DecodedBitmapCache.GetOrSchedule"/> misses during a render pass.
    /// </summary>
    public Task PrefetchAllBitmapsAsync()
    {
        if (_prefetchTask is { IsCompleted: false }) return _prefetchTask;
        _prefetchTask = PrefetchCoreAsync();
        return _prefetchTask;
    }

    private async Task PrefetchCoreAsync()
    {
        try
        {
            await PrefetchAllBitmapsCoreAsync(_bitmapCache.AssetService);
        }
        catch
        {
            // A prefetch failure is not fatal: the render path still schedules per-key loads.
        }
        finally
        {
            _prefetchTask = null;
        }
    }

    private async Task PrefetchAllBitmapsCoreAsync(ITerrainAssetService assetService)
    {
        var enqueuedKeys = new HashSet<string>();
        var tasks = new List<Task>();
        foreach (var (_, (hex, readOnlyList, canonicalBitmaskResult, roadBitmask)) in _scene.HexData)
        {
            var biome = hex.Biome;

            if (enqueuedKeys.Add(GetAssetVariantsKey(biome, TerrainAssetType.Base, "base")))
                tasks.Add(EnsureBaseVariantsLoadedAsync(assetService, biome));

            tasks.Add(PrefetchEdgesAsync(assetService, biome, readOnlyList, hex.Coordinates));

            if (canonicalBitmaskResult != null)
            {
                var key = DecodedBitmapCache.WaterKey(biome,
                    canonicalBitmaskResult.CanonicalMask, canonicalBitmaskResult.RotationSteps);
                if (enqueuedKeys.Add(key))
                    tasks.Add(PrefetchWaterAsync(assetService, biome, canonicalBitmaskResult));
            }

            if (roadBitmask != null)
            {
                var key = DecodedBitmapCache.RoadKey(biome,
                    roadBitmask.CanonicalMask, roadBitmask.RotationSteps);
                if (enqueuedKeys.Add(key))
                    tasks.Add(PrefetchRoadAsync(assetService, biome, roadBitmask));
            }

            foreach (var terrain in hex.GetTerrains())
            {
                if (terrain.Id == MakaMekTerrains.Clear) continue;
                var terrainType = terrain.Id.ToString().ToLowerInvariant();
                var key = GetAssetVariantsKey(biome, TerrainAssetType.Overlay, terrainType);
                if (enqueuedKeys.Add(key))
                    tasks.Add(EnsureOverlayVariantsLoadedAsync(assetService, biome, terrainType));
            }
        }
        await Task.WhenAll(tasks);
    }

    private Task EnsureBaseVariantsLoadedAsync(ITerrainAssetService assetService, string biome)
    {
        var assetKey = GetAssetVariantsKey(biome, TerrainAssetType.Base, "base");
        if (_assetVariants.TryGetValue(assetKey, out var loaded) &&
            loaded.All(variant => _bitmapCache.IsCached(DecodedBitmapCache.BaseKey(biome, variant))))
            return Task.CompletedTask;

        return _bitmapCache.Schedule(assetKey, async () =>
        {
            try
            {
                var variants = await assetService.GetAvailableVariants(biome, TerrainAssetType.Base, "base");
                await CacheVariantsAsync(
                    variants,
                    variant => DecodedBitmapCache.BaseKey(biome, variant),
                    variant => assetService.GetBaseBiomeImage(biome, variant));
                _assetVariants[assetKey] = variants;
            }
            catch
            {
                _assetVariants.TryAdd(assetKey, []);
            }
        });
    }

    private Task EnsureOverlayVariantsLoadedAsync(ITerrainAssetService assetService, string biome,
        string terrainType)
    {
        var assetKey = GetAssetVariantsKey(biome, TerrainAssetType.Overlay, terrainType);
        if (_assetVariants.TryGetValue(assetKey, out var loaded) &&
            loaded.All(variant => _bitmapCache.IsCached(DecodedBitmapCache.OverlayKey(biome, terrainType, variant))))
            return Task.CompletedTask;

        return _bitmapCache.Schedule(assetKey, async () =>
        {
            try
            {
                var variants = await assetService.GetAvailableVariants(biome, TerrainAssetType.Overlay, terrainType);
                await CacheVariantsAsync(
                    variants,
                    variant => DecodedBitmapCache.OverlayKey(biome, terrainType, variant),
                    variant => assetService.GetTerrainOverlayImage(biome, terrainType, variant));
                _assetVariants[assetKey] = variants;
            }
            catch
            {
                _assetVariants.TryAdd(assetKey, []);
            }
        });
    }

    private async Task CacheVariantsAsync(
        IReadOnlyList<int> variants,
        Func<int, string> cacheKeyForVariant,
        Func<int, Task<byte[]?>> fetchVariant)
    {
        foreach (var variant in variants)
        {
            var cacheKey = cacheKeyForVariant(variant);
            if (_bitmapCache.IsCached(cacheKey)) continue;

            Bitmap? bitmap = null;
            try
            {
                var bytes = await fetchVariant(variant);
                if (bytes != null)
                {
                    using var stream = new MemoryStream(bytes);
                    bitmap = new Bitmap(stream);
                }
            }
            catch
            {
                bitmap = null;
            }
            _bitmapCache.SetCached(cacheKey, bitmap);
        }
    }

    private static string GetAssetVariantsKey(string biomeId, TerrainAssetType assetType, string assetName) =>
        $"variants:{biomeId}:{assetType}:{assetName}";

    private Bitmap? GetOrScheduleBaseBitmap(string biome, HexCoordinates coordinates)
    {
        var assetKey = GetAssetVariantsKey(biome, TerrainAssetType.Base, "base");
        if (!_assetVariants.TryGetValue(assetKey, out var variants))
        {
            _ = EnsureBaseVariantsLoadedAsync(_bitmapCache.AssetService, biome);
            return null;
        }
        if (variants.Count == 0) return null;

        var variant = GetSelectedVariant(biome, TerrainAssetType.Base, "base", variants, coordinates);
        var key = DecodedBitmapCache.BaseKey(biome, variant);
        return _bitmapCache.GetOrSchedule(key,
            () => _bitmapCache.AssetService.GetBaseBiomeImage(biome, variant));
    }

    private Bitmap? GetOrScheduleOverlayBitmap(string biome, string terrainType, HexCoordinates coordinates)
    {
        var assetKey = GetAssetVariantsKey(biome, TerrainAssetType.Overlay, terrainType);
        if (!_assetVariants.TryGetValue(assetKey, out var variants))
        {
            _ = EnsureOverlayVariantsLoadedAsync(_bitmapCache.AssetService, biome, terrainType);
            return null;
        }
        if (variants.Count == 0) return null;

        var variant = GetSelectedVariant(biome, TerrainAssetType.Overlay, terrainType, variants, coordinates);
        var key = DecodedBitmapCache.OverlayKey(biome, terrainType, variant);
        return _bitmapCache.GetOrSchedule(key,
            () => _bitmapCache.AssetService.GetTerrainOverlayImage(biome, terrainType, variant));
    }

    private int GetSelectedVariant(string biome, TerrainAssetType assetType, string assetName,
        IReadOnlyList<int> variants, HexCoordinates coordinates)
    {
        var selectionKey = $"selection:{biome}:{assetType}:{assetName}:{coordinates.Q}:{coordinates.R}";
        return _selectedVariants.GetOrAdd(selectionKey,
            _ => TerrainVariantSelector.SelectVariant(variants, biome, assetName, coordinates));
    }

    private async Task PrefetchEdgesAsync(ITerrainAssetService assetService, string biome,
        IReadOnlyList<HexEdge> edges, HexCoordinates coords)
    {
        foreach (var edge in edges)
        {
            if (edge.ElevationDifference == 0) continue;
            var edgeType = edge.ElevationDifference > 0 ? TerrainAssetType.EdgeTop : TerrainAssetType.EdgeBottom;
            var key = DecodedBitmapCache.EdgeKey(biome, edge.Direction, edgeType.ToString(), coords.Q, coords.R);
            if (_bitmapCache.IsCached(key)) continue;
            var bytes = await assetService.GetEdgeImage(biome, edge.Direction, edgeType, coords);
            if (bytes != null)
            {
                using var stream = new MemoryStream(bytes);
                _bitmapCache.SetCached(key, new Bitmap(stream));
            }
        }
    }

    private async Task PrefetchWaterAsync(ITerrainAssetService assetService, string biome,
        CanonicalBitmaskResult? water)
    {
        if (water == null) return;
        var key = DecodedBitmapCache.WaterKey(biome, water.CanonicalMask, water.RotationSteps);
        if (_bitmapCache.IsCached(key)) return;
        var bytes = await assetService.GetWaterTextureImage(biome, water);
        if (bytes != null)
        {
            using var stream = new MemoryStream(bytes);
            _bitmapCache.SetCached(key, new Bitmap(stream));
        }
    }

    private async Task PrefetchRoadAsync(ITerrainAssetService assetService, string biome,
        CanonicalBitmaskResult? road)
    {
        if (road == null) return;
        var key = DecodedBitmapCache.RoadKey(biome, road.CanonicalMask, road.RotationSteps);
        if (_bitmapCache.IsCached(key)) return;
        var bytes = await assetService.GetRoadTextureImage(biome, road);
        if (bytes != null)
        {
            using var stream = new MemoryStream(bytes);
            _bitmapCache.SetCached(key, new Bitmap(stream));
        }
    }

    private void OnHexUpdated(HexCoordinates coordinates)
    {
        _terrainLabelCache.Remove(coordinates);
        _sortedHighlightsCache.Remove(coordinates);

        if (!_scene.HexData.TryGetValue(coordinates, out var item)) return;
        var updatedKeys = CreateEdgeBitmapKeys(item);
        if (_edgeBitmapKeys.Remove(coordinates, out var previousKeys))
        {
            foreach (var key in previousKeys.Except(updatedKeys))
                _bitmapCache.InvalidateKey(key);
        }

        _edgeBitmapKeys[coordinates] = updatedKeys;
    }

    private void OnHexRemoved(HexCoordinates coordinates)
    {
        _coordLabelCache.Remove(coordinates);
        _terrainLabelCache.Remove(coordinates);
        _sortedHighlightsCache.Remove(coordinates);

        if (_edgeBitmapKeys.Remove(coordinates, out var keys))
        {
            foreach (var key in keys)
                _bitmapCache.InvalidateKey(key);
        }
    }

    private void OnHexHighlightsChanged(IReadOnlyCollection<HexCoordinates> coordinates)
    {
        foreach (var coordinate in coordinates)
            _sortedHighlightsCache.Remove(coordinate);
        QueueInvalidate();
    }

    private void SubscribeToHighlights()
    {
        _highlightsSubscription?.Dispose();
        _highlightsSubscription = _highlightStore?.Changed
            .ObserveOn(_scheduler)
            .Subscribe(OnHexHighlightsChanged);
    }

    private void UnsubscribeFromHighlights()
    {
        _highlightsSubscription?.Dispose();
        _highlightsSubscription = null;
    }

    private string? GetActiveBiome()
    {
        foreach (var (_, (hex, _, _, _)) in _scene.HexData)
        {
            if (!string.IsNullOrEmpty(hex.Biome)) return hex.Biome;
        }

        return null;
    }

    private void RefreshBiomeLabels()
    {
        var requestId = Interlocked.Increment(ref _biomeLabelsRequestId);
        _ = ResolveBiomeLabelsAsync(GetActiveBiome(), requestId);
    }

    private async Task ResolveBiomeLabelsAsync(string? biome, int requestId)
    {
        BiomeManifest? manifest = null;
        if (!string.IsNullOrEmpty(biome))
        {
            try
            {
                manifest = await _terrainAssetService.GetBiomeManifest(biome);
            }
            catch
            {
                manifest = null;
            }
        }

        if (requestId != Volatile.Read(ref _biomeLabelsRequestId)) return;

        var labelsColor = TryGetOpaqueLabelColor(manifest?.LabelsColor);
        RunOnUiThread(() =>
        {
            if (requestId != Volatile.Read(ref _biomeLabelsRequestId)) return;
            ApplyBiomeLabelColor(labelsColor);
        });
    }

    private void ApplyBiomeLabelColor(Color? labelsColor)
    {
        if (_appliedLabelColor == labelsColor) return;

        _appliedLabelColor = labelsColor;
        if (labelsColor is { } color)
        {
            var brush = new SolidColorBrush(color);
            _labelBrush = brush;
            _labelOutlinePen = new Pen(brush);
        }
        else
        {
            _labelBrush = _whiteHighlightBrush;
            _labelOutlinePen = _whiteOutlinePen;
        }

        _coordLabelCache.Clear();
        _terrainLabelCache.Clear();
        QueueInvalidate();
    }

    private static Color? TryGetOpaqueLabelColor(string? labelsColor)
    {
        if (labelsColor is not { Length: OpaqueHexColorLength } || labelsColor[0] != '#') return null;
        for (var i = 1; i < labelsColor.Length; i++)
        {
            if (!Uri.IsHexDigit(labelsColor[i])) return null;
        }

        return Color.TryParse(labelsColor, out var color) ? color : null;
    }

    private static void RunOnUiThread(Action action)
    {
        if (Dispatcher.UIThread.CheckAccess())
        {
            action();
            return;
        }

        Dispatcher.UIThread.Post(action);
    }

    private void OnTerrainLoadProgress(object? sender, ResourceLoadProgressEventArgs e)
    {
        if (e.TotalCount > 0 && e.LoadedCount >= e.TotalCount)
        {
            // Package caches publish the reloaded state just after the final progress event,
            // so resolve metadata on the next dispatcher turn.
            Dispatcher.UIThread.Post(RefreshBiomeLabels);
        }
    }

    private static HashSet<string> CreateEdgeBitmapKeys(HexRenderData item)
    {
        var keys = new HashSet<string>();
        foreach (var edge in item.Edges)
        {
            if (edge.ElevationDifference == 0) continue;
            var edgeType = edge.ElevationDifference > 0
                ? TerrainAssetType.EdgeTop
                : TerrainAssetType.EdgeBottom;
            keys.Add(DecodedBitmapCache.EdgeKey(item.Hex.Biome, edge.Direction,
                edgeType.ToString(), item.Hex.Coordinates.Q, item.Hex.Coordinates.R));
        }

        return keys;
    }

    private void ClearCaches()
    {
        _coordLabelCache.Clear();
        _terrainLabelCache.Clear();
        _sortedHighlightsCache.Clear();
    }

    private void QueueInvalidate()
    {
        lock (_syncLock)
        {
            if (_invalidateQueued) return;
            _invalidateQueued = true;
        }

        Dispatcher.UIThread.Post(() =>
        {
            lock (_syncLock) { _invalidateQueued = false; }
            InvalidateVisual();
        }, DispatcherPriority.Render);
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        // A renderer that was suspended on detach gets its subscriptions back. Terrain may have
        // changed while it was away, so the scene also refreshes its entries.
        _terrainAssetService.LoadProgress -= OnTerrainLoadProgress;
        _terrainAssetService.LoadProgress += OnTerrainLoadProgress;
        _scene.Resume();
        SubscribeToHighlights();
        ClearCaches();
        RefreshBiomeLabels();
        InvalidateVisual();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        _terrainAssetService.LoadProgress -= OnTerrainLoadProgress;
        UnsubscribeFromHighlights();
        foreach (var tcs in _renderTcs) tcs.TrySetCanceled();
        _renderTcs.Clear();
        // The data and the decoded bitmap cache outlive the attachment; only the live hex
        // subscriptions are dropped, and OnAttachedToVisualTree restores them.
        _scene.Suspend();
        base.OnDetachedFromVisualTree(e);
    }

    public override void Render(DrawingContext context)
    {
        var config = _configuration;
        foreach (var layer in LayerRenderOrder)
        {
            switch (layer)
            {
                case HexTerrainLayer.Ground:
                    RenderGround(context);
                    break;
                case HexTerrainLayer.WaterSurface:
                    RenderWaterSurface(context);
                    break;
                case HexTerrainLayer.ElevationEdges:
                    RenderElevationEdges(context);
                    break;
                case HexTerrainLayer.Overlays:
                    RenderOverlays(context);
                    break;
                case HexTerrainLayer.RoadSurface:
                    RenderRoadSurface(context);
                    break;
                case HexTerrainLayer.BridgeDeck:
                    RenderBridgeDeck();
                    break;
                case HexTerrainLayer.OutlineAndHighlights:
                    RenderOutlineAndHighlights(context, config);
                    break;
                case HexTerrainLayer.Labels:
                    RenderLabels(context, config);
                    break;
                case HexTerrainLayer.BoundaryOutlines:
                    RenderBoundaryOutlines(context);
                    break;
                default:
                    throw new ArgumentOutOfRangeException(nameof(layer), layer,
                        "No renderer for terrain layer.");
            }
        }

        foreach (var tcs in _renderTcs) tcs.TrySetResult();
        _renderTcs.Clear();
    }

    private void RenderGround(DrawingContext context)
    {
        const double hexW = HexCoordinatesPixelExtensions.HexWidth;
        const double hexH = HexCoordinatesPixelExtensions.HexHeight;
        foreach (var item in _scene.SortedEntries)
        {
            var hex = item.Hex;
            var coords = hex.Coordinates;
            var baseBitmap = GetOrScheduleBaseBitmap(hex.Biome, coords);
            if (baseBitmap == null) continue;

            context.DrawImage(baseBitmap, new Rect(coords.H, coords.V, hexW, hexH));
        }
    }

    private void RenderWaterSurface(DrawingContext context)
    {
        const double hexW = HexCoordinatesPixelExtensions.HexWidth;
        const double hexH = HexCoordinatesPixelExtensions.HexHeight;
        foreach (var item in _scene.WaterEntries)
        {
            var hex = item.Hex;
            var coords = hex.Coordinates;
            var water = item.WaterBitmask!;
            var waterKey = DecodedBitmapCache.WaterKey(hex.Biome,
                water.CanonicalMask, water.RotationSteps);
            var waterBitmap = _bitmapCache.GetOrSchedule(waterKey,
                () => _bitmapCache.AssetService.GetWaterTextureImage(hex.Biome, water));
            if (waterBitmap == null) continue;

            DrawRotatedBitmap(context, waterBitmap, coords.H, coords.V, hexW, hexH,
                -water.RotationSteps * 60.0);
        }
    }

    private void RenderElevationEdges(DrawingContext context)
    {
        const double hexW = HexCoordinatesPixelExtensions.HexWidth;
        const double hexH = HexCoordinatesPixelExtensions.HexHeight;
        foreach (var (hex, edges, _, _) in _scene.EdgeEntries)
        {
            var coords = hex.Coordinates;
            foreach (var edge in edges)
            {
                if (edge.ElevationDifference == 0) continue;
                var edgeType = edge.ElevationDifference > 0
                    ? TerrainAssetType.EdgeTop
                    : TerrainAssetType.EdgeBottom;
                var edgeKey = DecodedBitmapCache.EdgeKey(hex.Biome, edge.Direction,
                    edgeType.ToString(), coords.Q, coords.R);
                var edgeBitmap = _bitmapCache.GetOrSchedule(edgeKey,
                    () => _bitmapCache.AssetService.GetEdgeImage(hex.Biome, edge.Direction, edgeType, coords));
                if (edgeBitmap != null)
                    context.DrawImage(edgeBitmap, new Rect(coords.H, coords.V, hexW, hexH));
            }
        }
    }

    private void RenderOverlays(DrawingContext context)
    {
        const double hexW = HexCoordinatesPixelExtensions.HexWidth;
        const double hexH = HexCoordinatesPixelExtensions.HexHeight;
        foreach (var item in _scene.OverlayEntries)
        {
            var hex = item.Hex;
            var coords = hex.Coordinates;
            foreach (var terrain in hex.GetTerrains())
            {
                if (terrain.Id == MakaMekTerrains.Clear) continue;
                var terrainType = terrain.Id.ToString().ToLowerInvariant();
                var overlayBitmap = GetOrScheduleOverlayBitmap(hex.Biome, terrainType, coords);
                if (overlayBitmap == null) continue;

                context.DrawImage(overlayBitmap, new Rect(coords.H, coords.V, hexW, hexH));
            }
        }
    }

    private void RenderRoadSurface(DrawingContext context)
    {
        const double hexW = HexCoordinatesPixelExtensions.HexWidth;
        const double hexH = HexCoordinatesPixelExtensions.HexHeight;
        foreach (var item in _scene.RoadEntries)
        {
            var hex = item.Hex;
            var coords = hex.Coordinates;
            var road = item.RoadBitmask!;
            var roadKey = DecodedBitmapCache.RoadKey(hex.Biome,
                road.CanonicalMask, road.RotationSteps);
            var roadBitmap = _bitmapCache.GetOrSchedule(roadKey,
                () => _bitmapCache.AssetService.GetRoadTextureImage(hex.Biome, road));
            if (roadBitmap == null) continue;

            DrawRotatedBitmap(context, roadBitmap, coords.H, coords.V, hexW, hexH,
                -road.RotationSteps * 60.0);
        }
    }

    /// <summary>
    /// Reserved for #1876 once bridge/road assets and masks are split; unused in this pass.
    /// </summary>
    private static void RenderBridgeDeck()
    {
    }

    private void RenderOutlineAndHighlights(DrawingContext context, HexRenderConfiguration config)
    {
        foreach (var item in _scene.SortedEntries)
        {
            var hex = item.Hex;
            var coords = hex.Coordinates;
            var highlights = GetSortedHighlights(coords);
            if (!config.ShowOutline && highlights.Count == 0) continue;

            using (context.PushTransform(Matrix.CreateTranslation(coords.H, coords.V)))
            {
                if (config.ShowOutline)
                    context.DrawGeometry(null, _labelOutlinePen, _hexPolygon);

                foreach (var highlight in highlights)
                {
                    var (pen, fill) = GetHighlightPenAndFill(highlight);
                    if (fill != null || pen != null)
                        context.DrawGeometry(fill, pen, _hexPolygon);
                }
            }
        }
    }

    private void RenderLabels(DrawingContext context, HexRenderConfiguration config)
    {
        if (!config.ShowLabels && !config.ShowHighlightLabels) return;

        const double hexW = HexCoordinatesPixelExtensions.HexWidth;
        const double hexH = HexCoordinatesPixelExtensions.HexHeight;
        foreach (var item in _scene.SortedEntries)
        {
            var hex = item.Hex;
            var coords = hex.Coordinates;
            var highlights = config.ShowHighlightLabels ? GetSortedHighlights(coords) : null;
            if (!config.ShowLabels && (highlights == null || highlights.Count == 0)) continue;

            if (config.ShowLabels)
            {
                if (!_coordLabelCache.TryGetValue(coords, out var coordText))
                {
                    coordText = CreateCoordLabel(coords);
                    _coordLabelCache[coords] = coordText;
                }
                var coordX = coords.H + (hexW - coordText.Width) / 2;
                context.DrawText(coordText, new Point(coordX, coords.V + 2));

                if (!_terrainLabelCache.TryGetValue(coords, out var infoText))
                {
                    var labelContent = GenerateLabelContent(hex);
                    infoText = labelContent != null
                        ? new FormattedText(labelContent, CultureInfo.CurrentCulture,
                            FlowDirection.LeftToRight, Typeface.Default, 11, _labelBrush)
                        : null;
                    _terrainLabelCache[coords] = infoText;
                }
                if (infoText != null)
                {
                    var infoX = coords.H + (hexW - infoText.Width) / 2;
                    var infoY = coords.V + hexH - infoText.Height - 2;
                    context.DrawText(infoText, new Point(infoX, infoY));
                }
            }

            if (config.ShowHighlightLabels && _localizationService != null
                && highlights is { Count: > 0 })
            {
                var highest = highlights[^1];
                var hlText = highest.Render(_localizationService);
                var hlFormatted = new FormattedText(
                    hlText,
                    CultureInfo.CurrentCulture,
                    FlowDirection.LeftToRight,
                    Typeface.Default,
                    9,
                    _labelBrush)
                {
                    MaxTextWidth = hexW - 10,
                    MaxTextHeight = hexH - 10,
                    Trimming = TextTrimming.CharacterEllipsis
                };
                var hlX = coords.H + (hexW - hlFormatted.Width) / 2;
                var hlY = coords.V + (hexH - hlFormatted.Height) / 2;
                context.DrawText(hlFormatted, new Point(hlX, hlY));
            }
        }
    }

    private void RenderBoundaryOutlines(DrawingContext context)
    {
        if (_sortedBoundaryOutlines.Count == 0) return;

        var allDirections = HexDirectionExtensions.AllDirections;
        foreach (var (coords, boundary) in _sortedBoundaryOutlines)
        {
            if (boundary.EdgeMask == 0 || !_scene.HexData.ContainsKey(coords)) continue;

            var bp = _boundaryPenCache[(boundary.HighlightType.RegionKey, boundary.Thickness)];
            for (var i = 0; i < allDirections.Length; i++)
            {
                if ((boundary.EdgeMask & (1 << i)) == 0) continue;
                var (startIdx, endIdx) = allDirections[i].GetHexPointEdgeCornerIndices();
                var start = _cornerPoints[startIdx];
                var end = _cornerPoints[endIdx];
                context.DrawLine(bp,
                    new Point(start.X + coords.H, start.Y + coords.V),
                    new Point(end.X + coords.H, end.Y + coords.V));
            }
        }
    }

    private List<IHexHighlightType> GetSortedHighlights(HexCoordinates coords)
    {
        if (!_sortedHighlightsCache.TryGetValue(coords, out var highlights))
        {
            highlights = _highlightStore is null
                ? []
                : [.. _highlightStore.Get(coords).OrderBy(h => h.RenderOrder)];
            _sortedHighlightsCache[coords] = highlights;
        }

        return highlights;
    }

    private static void DrawRotatedBitmap(DrawingContext context, Bitmap bitmap,
        double originX, double originY, double hexW, double hexH, double angleDegrees)
    {
        var radians = angleDegrees * Math.PI / 180.0;
        var cx = originX + hexW / 2.0;
        var cy = originY + hexH / 2.0;
        var drawWidth = hexW * RotatedTileOverscan;
        var drawHeight = hexH * RotatedTileOverscan;
        var destination = new Rect(
            originX + (hexW - drawWidth) / 2.0,
            originY + (hexH - drawHeight) / 2.0,
            drawWidth,
            drawHeight);
        if (angleDegrees == 0)
        {
            context.DrawImage(bitmap, destination);
            return;
        }

        // Rotate around hex centre, matching old Image.RenderTransformOrigin=Center.
        // The slight overscan hides anti-aliased seam pixels on rotated tiles whose source
        // reaches the canvas border without bleed.
        using (context.PushTransform(Matrix.CreateTranslation(-cx, -cy) *
                                     Matrix.CreateRotation(radians) *
                                     Matrix.CreateTranslation(cx, cy)))
        {
            context.DrawImage(bitmap, destination);
        }
    }

    private (Pen? Pen, IBrush? Fill) GetHighlightPenAndFill(IHexHighlightType highlight)
    {
        return highlight switch
        {
            MovementReachableHighlight { MovementType: MovementType.Run } => _runHighlight,
            MovementReachableHighlight { MovementType: MovementType.Jump } => _jumpHighlight,
            MovementReachableHighlight => _walkHighlight,
            AttackReachableHighlight => _attackHighlight,
            LosBlockingHighlight => _losBlockingHighlight,
            _ => (_whiteHighlightPen, null)
        };
    }

    private static IBrush FindBrush(IAvaloniaResourcesLocator? locator, string key, IBrush fallback)
    {
        return locator?.TryFindResource(key) as IBrush ?? fallback;
    }

    private FormattedText CreateCoordLabel(HexCoordinates coords)
    {
        return new FormattedText(
            coords.ToString(),
            CultureInfo.CurrentCulture,
            FlowDirection.LeftToRight,
            Typeface.Default,
            12,
            _labelBrush);
    }

    private static string? GenerateLabelContent(Hex hex)
    {
        var waterDepth = hex.GetWaterDepth();
        var bridgeHeight = hex.GetBridgeHeight();

        var abbreviated = new List<string>(3);
        if (hex.Level != 0) abbreviated.Add($"L{hex.Level}");
        if (waterDepth.HasValue) abbreviated.Add($"D{waterDepth.Value}");
        if (bridgeHeight.HasValue) abbreviated.Add($"B{bridgeHeight.Value}");

        return abbreviated.Count switch
        {
            0 => null,
            1 when hex.Level != 0 => $"LEVEL {hex.Level}",
            1 when waterDepth.HasValue => $"DEPTH {waterDepth.Value}",
            1 when bridgeHeight.HasValue => $"BRIDGE {bridgeHeight.Value}",
            _ => string.Join(" ", abbreviated)
        };
    }

    public DecodedBitmapCache BitmapCache => _bitmapCache;

    internal IBrush LabelBrushForTest => _labelBrush;
    internal Pen LabelOutlinePenForTest => _labelOutlinePen;

    /// <summary>
    /// Triggers a render pass and returns a task that completes after the next Render() call.
    /// Used to kick off bitmap loads before capturing.
    /// </summary>
    public Task WaitForNextRender()
    {
        var tcs = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _renderTcs.Add(tcs);
        InvalidateVisual();
        return tcs.Task;
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        var extent = GetMapExtentSize();
        return extent is { Width: > 0, Height: > 0 } 
            ? extent 
            : new Size(1, 1);
    }

    /// <summary>
    /// Computes the bounding size of the map in pixels based on hex coordinate extents,
    /// including standard padding. Returns default if no hex data is loaded.
    /// </summary>
    public Size GetMapExtentSize()
    {
        var coordinates = _scene.SortedCoordinates;
        if (coordinates.Count == 0) return default;
        var maxH = coordinates.Max(c => c.H);
        var maxV = coordinates.Max(c => c.V);
        return new Size(
            maxH + 2 * HexCoordinatesPixelExtensions.HexWidth,
            maxV + 3 * HexCoordinatesPixelExtensions.HexHeight);
    }
}
