using System.ComponentModel;
using System.Reactive.Concurrency;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Microsoft.Extensions.Logging;
using MonacoLabs.Presto.Compositor;
using Sanet.MakaMek.Assets.Services;
using Sanet.MakaMek.Avalonia.Controls.Extensions;
using Sanet.MakaMek.Avalonia.Controls.Services;
using Sanet.Localization;
using Sanet.MakaMek.Map.Models;
using Sanet.MakaMek.Presentation;
using Sanet.MakaMek.Presentation.Models.Highlights;
using Sanet.MakaMek.Presentation.ViewModels.Wrappers;

namespace Sanet.MakaMek.Avalonia.Controls;

/// <summary>
/// A canvas control with built-in pan and zoom functionality for hex-based maps.
/// Owns a HexRenderControl internally for rendering all hex tiles.
/// </summary>
public class HexMap : Canvas
{
    public static readonly StyledProperty<IReadOnlyDictionary<HexCoordinates, HighlightBoundaryOutline>?> BoundaryOutlinesProperty =
        AvaloniaProperty.Register<HexMap, IReadOnlyDictionary<HexCoordinates, HighlightBoundaryOutline>?>(
            nameof(BoundaryOutlines));

    public static readonly StyledProperty<HexHighlightStore?> HighlightsProperty =
        AvaloniaProperty.Register<HexMap, HexHighlightStore?>(nameof(Highlights));

    public static readonly StyledProperty<HexRenderConfigurationViewModel?> HexConfigurationProperty =
        AvaloniaProperty.Register<HexMap, HexRenderConfigurationViewModel?>(nameof(HexConfiguration));

    public static readonly StyledProperty<IAvaloniaResourcesLocator?> ResourcesLocatorProperty =
        AvaloniaProperty.Register<HexMap, IAvaloniaResourcesLocator?>(nameof(ResourcesLocator));

    private Point _lastPointerPosition;

    private readonly MatrixTransform _mapTransform = new()
    {
        Matrix = new Matrix(1, 0, 0, 1, 0, 0)
    };

    private readonly MapTransformCalculator _calculator = new();

    private const int SelectionThresholdMilliseconds = 250;
    private const double DragThresholdPixels = 3.0;
    private bool _isManipulating;
    private bool _isZooming;
    private bool _isPressed;
    private CancellationTokenSource? _manipulationTokenSource;
    private Point? _clickPosition;

    private readonly Dictionary<IPointer, Point> _activePointers = [];
    private bool _suppressCapture;

    private HexRenderControl? _hexRenderControl;
    private DecodedBitmapCache? _bitmapCache;

    /// <summary>
    /// Stable layers inside the pan/zoomed map. Board refreshes touch the renderer layer only, so
    /// ambient and weapon effects are never cleared by a rebuild.
    /// </summary>
    public Canvas AmbientBelowLayer { get; } = CreateLayer();

    /// <summary>Unit controls and the sibling panels they append to their parent canvas.</summary>
    public Canvas UnitsLayer { get; } = CreateLayer();

    /// <summary>Effects drawn above units: weapon fire and other ambient-above visuals.</summary>
    public Canvas AmbientAboveLayer { get; } = CreateLayer();

    /// <summary>
    /// Render-thread canvas for particle scenes. It lives inside this map so its coordinates follow
    /// the same pan/zoom transform instead of the top-level overlay.
    /// </summary>
    public CompositorCanvas ParticleLayer { get; } = new() { IsHitTestVisible = false };

    /// <summary>Interaction surfaces: selectors, movement paths and attack declarations.</summary>
    public Canvas UiLayer { get; } = CreateLayer();

    public double MinScale
    {
        get => _calculator.MinScale;
        set => _calculator.MinScale = value;
    }

    public double MaxScale
    {
        get => _calculator.MaxScale;
        set => _calculator.MaxScale = value;
    }

    public double ScaleStep { get; set; } = 0.1;

    /// <summary>
    /// Boundary outlines for highlighted hexes, bound from the view model.
    /// </summary>
    public IReadOnlyDictionary<HexCoordinates, HighlightBoundaryOutline>? BoundaryOutlines
    {
        get => GetValue(BoundaryOutlinesProperty);
        set => SetValue(BoundaryOutlinesProperty, value);
    }

    /// <summary>
    /// Presentation-owned highlight store, bound from the view model. The internal renderer
    /// reads per-hex highlights from it and subscribes to its change notifications.
    /// </summary>
    public HexHighlightStore? Highlights
    {
        get => GetValue(HighlightsProperty);
        set => SetValue(HighlightsProperty, value);
    }

    /// <summary>
    /// Hex render configuration view model, bound from the view model.
    /// The control subscribes to its changes and updates the internal renderer.
    /// </summary>
    public HexRenderConfigurationViewModel? HexConfiguration
    {
        get => GetValue(HexConfigurationProperty);
        set => SetValue(HexConfigurationProperty, value);
    }

    /// <summary>
    /// Resources locator the internal renderer reads its brushes from. The host view supplies it
    /// from the application resources, so the control declares its dependency instead of locating one.
    /// </summary>
    public IAvaloniaResourcesLocator? ResourcesLocator
    {
        get => GetValue(ResourcesLocatorProperty);
        set => SetValue(ResourcesLocatorProperty, value);
    }

    public event EventHandler<Point>? ContentClicked;

    /// <inheritdoc />
    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);
        if (e.Property == BoundaryOutlinesProperty)
        {
            SetBoundaryOutlines(e.GetNewValue<IReadOnlyDictionary<HexCoordinates, HighlightBoundaryOutline>?>());
        }
        else if (e.Property == HighlightsProperty)
        {
            _hexRenderControl?.SetHighlightStore(e.GetNewValue<HexHighlightStore?>());
        }
        else if (e.Property == HexConfigurationProperty)
        {
            if (e.OldValue is HexRenderConfigurationViewModel oldConfiguration)
            {
                oldConfiguration.PropertyChanged -= OnHexConfigurationPropertyChanged;
            }

            if (e.NewValue is HexRenderConfigurationViewModel newConfiguration)
            {
                newConfiguration.PropertyChanged += OnHexConfigurationPropertyChanged;
                UpdateHexConfiguration(newConfiguration.ToConfiguration());
            }
        }
    }

    private void OnHexConfigurationPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (sender is HexRenderConfigurationViewModel configuration)
        {
            UpdateHexConfiguration(configuration.ToConfiguration());
        }
    }

    public HexMap()
    {
        RenderTransform = _mapTransform;
        RenderTransformOrigin = new RelativePoint(new Point(0, 0), RelativeUnit.Absolute);

        PointerPressed += OnPointerPressed;
        PointerMoved += OnPointerMoved;
        PointerReleased += OnPointerReleased;
        PointerWheelChanged += OnPointerWheelChanged;
        PointerCaptureLost += OnPointerCaptureLost;

        Children.Add(AmbientBelowLayer);
        Children.Add(UnitsLayer);
        Children.Add(AmbientAboveLayer);
        Children.Add(ParticleLayer);
        Children.Add(UiLayer);
    }

    private static Canvas CreateLayer() => new() { IsHitTestVisible = false };

    /// <summary>
    /// Sizes the layers to the board extent. The map itself owns pan/zoom, so every child layer must
    /// share the same unscaled size.
    /// </summary>
    public void SetLayerExtent(double width, double height)
    {
        AmbientBelowLayer.Width = width;
        AmbientBelowLayer.Height = height;
        UnitsLayer.Width = width;
        UnitsLayer.Height = height;
        AmbientAboveLayer.Width = width;
        AmbientAboveLayer.Height = height;
        ParticleLayer.Width = width;
        ParticleLayer.Height = height;
        UiLayer.Width = width;
        UiLayer.Height = height;
    }

    private Point LocalToParent(Point local) => _calculator.LocalToParent(local);

    private void SyncTransform() => _mapTransform.Matrix = _calculator.Matrix;

    /// <summary>
    /// Sets the hex render data and configuration. The internal <see cref="HexRenderControl"/> is
    /// created once per asset service and reused on every subsequent call, so a board refresh
    /// keeps its subscriptions, label caches and decoded terrain bitmaps.
    /// </summary>
    /// <param name="data">Hex render data to draw.</param>
    /// <param name="configuration">Render configuration.</param>
    /// <param name="logger">Logger passed to the hex subscriptions.</param>
    /// <param name="terrainAssetService">Terrain assets used to draw hexes.</param>
    /// <param name="localizationService">Optional localization service for labels.</param>
    /// <param name="scheduler">Scheduler the hex subscriptions run on.</param>
    /// <param name="resourcesLocator">
    /// Optional resources locator; hosts that set <see cref="ResourcesLocator"/> from XAML can omit it.
    /// </param>
    /// <param name="renderDataFactory">
    /// Optional factory that rebuilds one hex entry from the live map, used to refresh a hex and
    /// its neighbours after a terrain change.
    /// </param>
    public void SetHexData(
        IEnumerable<HexRenderData> data,
        HexRenderConfiguration configuration,
        ILogger logger,
        ITerrainAssetService terrainAssetService,
        ILocalizationService? localizationService,
        IScheduler scheduler,
        IAvaloniaResourcesLocator? resourcesLocator = null,
        Func<HexCoordinates, HexRenderData?>? renderDataFactory = null)
    {
        if (_bitmapCache != null && !ReferenceEquals(_bitmapCache.AssetService, terrainAssetService))
        {
            // The asset provider changed, so neither the decoded textures nor the renderer that
            // holds a reference to them are valid any more.
            _bitmapCache.Clear();
            _bitmapCache = null;
            if (_hexRenderControl != null)
            {
                Children.Remove(_hexRenderControl);
                _hexRenderControl = null;
            }
        }

        _bitmapCache ??= new DecodedBitmapCache(terrainAssetService, () => _hexRenderControl?.Invalidate());

        if (_hexRenderControl == null)
        {
            _hexRenderControl = new HexRenderControl(terrainAssetService, localizationService, scheduler,
                resourcesLocator ?? ResourcesLocator, _bitmapCache);
            _hexRenderControl.SetBoundaryOutlines(GetValue(BoundaryOutlinesProperty));
            _hexRenderControl.SetHighlightStore(GetValue(HighlightsProperty));
        }

        _hexRenderControl.SetHexData(data, configuration, renderDataFactory);
        EnsureRendererAtBottom(_hexRenderControl);
    }

    private void EnsureRendererAtBottom(HexRenderControl renderer)
    {
        var index = Children.IndexOf(renderer);
        if (index == 0) return;
        if (index > 0) Children.Remove(renderer);
        Children.Insert(0, renderer);
    }

    /// <summary>
    /// Updates individual hex entries on the internal HexRenderControl without recreating the renderer.
    /// The same <see cref="HexRenderControl"/> instance is retained; no Children changes are made.
    /// </summary>
    public void UpdateHexEntries(IEnumerable<HexRenderData> data)
    {
        _hexRenderControl?.UpdateHexEntries(data);
    }

    /// <summary>Removes hex entries that are no longer on the board.</summary>
    public void RemoveHexEntries(IEnumerable<HexCoordinates> coordinates)
    {
        _hexRenderControl?.RemoveHexEntries(coordinates);
    }

    /// <summary>
    /// Decodes every bitmap the current board needs, so the first render does not have to
    /// schedule per-key loads while drawing.
    /// </summary>
    public Task PrefetchAllBitmapsAsync() =>
        _hexRenderControl?.PrefetchAllBitmapsAsync() ?? Task.CompletedTask;

    /// <summary>
    /// Updates the boundary outlines on the internal HexRenderControl.
    /// </summary>
    public void SetBoundaryOutlines(IReadOnlyDictionary<HexCoordinates, HighlightBoundaryOutline>? outlines)
    {
        _hexRenderControl?.SetBoundaryOutlines(outlines);
    }

    /// <summary>
    /// Updates the render configuration on the internal HexRenderControl.
    /// </summary>
    public void UpdateHexConfiguration(HexRenderConfiguration configuration)
    {
        _hexRenderControl?.UpdateConfiguration(configuration);
    }

    private void OnPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (_suppressCapture && e.Pointer.Type is PointerType.Touch or PointerType.Pen)
        {
            _suppressCapture = false;
            return;
        }

        if (e.Pointer.Type is PointerType.Touch or PointerType.Pen)
        {
            try { e.Pointer.Capture(this); } catch { /* ignore */ }
        }

        var localPos = e.GetPosition(this);
        var parentPos = LocalToParent(localPos);
        _activePointers[e.Pointer] = parentPos;

        if (_activePointers.Count >= 2 && !_isZooming)
        {
            StartPinch();
            _isZooming = true;
            _isManipulating = true;
            _manipulationTokenSource?.Cancel();
            return;
        }

        if (_activePointers.Count >= 2) return;

        _lastPointerPosition = parentPos;
        _isManipulating = false;

        _manipulationTokenSource?.Cancel();
        _manipulationTokenSource = new CancellationTokenSource();
        var token = _manipulationTokenSource.Token;
        Task.Delay(SelectionThresholdMilliseconds, token)
            .ContinueWith(_ =>
            {
                Dispatcher.UIThread.Post(() =>
                {
                    if (!token.IsCancellationRequested && !_isZooming)
                        _isManipulating = true;
                });
            }, TaskContinuationOptions.OnlyOnRanToCompletion);
        _isPressed = true;
    }

    private void StartPinch()
    {
        var points = _activePointers.Values.ToArray();
        if (points.Length < 2) return;

        _calculator.StartPinch(points[0], points[1]);
    }

    private void OnPointerMoved(object? sender, PointerEventArgs e)
    {
        if (!_activePointers.ContainsKey(e.Pointer)) return;

        var localPos = e.GetPosition(this);
        var parentPos = LocalToParent(localPos);

        _activePointers[e.Pointer] = parentPos;

        if (_isZooming && _activePointers.Count >= 2)
        {
            UpdatePinch();
            return;
        }

        if (_isZooming) return;

        var currentPoint = e.GetCurrentPoint(this);
        var isMouseDragging = currentPoint.Properties.IsLeftButtonPressed;
        var isTouchOrPen = currentPoint.Pointer.Type is PointerType.Touch or PointerType.Pen
                           && _isPressed;
        if (!isMouseDragging && !isTouchOrPen) return;

        var delta = parentPos - _lastPointerPosition;
        _lastPointerPosition = parentPos;

        if (!_isManipulating && (Math.Abs(delta.X) > DragThresholdPixels || Math.Abs(delta.Y) > DragThresholdPixels))
        {
            _isManipulating = true;
            _manipulationTokenSource?.Cancel();
        }

        if (!_isManipulating) return;

        _calculator.Pan(delta);
        SyncTransform();
    }

    private void UpdatePinch()
    {
        var points = _activePointers.Values.ToArray();
        if (points.Length < 2) return;

        if (_calculator.UpdatePinch(points[0], points[1]))
            SyncTransform();
    }

    private void OnPointerReleased(object? sender, PointerReleasedEventArgs e)
    {
        var wasPressed = _isPressed;
        var wasManipulating = _isManipulating;
        var wasZooming = _isZooming;

        _activePointers.Remove(e.Pointer);
        try { e.Pointer.Capture(null); } catch { /* ignore */ }

        if (wasZooming)
        {
            if (_activePointers.Count >= 2)
            {
                StartPinch();
            }
            else
            {
                _activePointers.Clear();
                _suppressCapture = true;

                _isZooming = false;
                _isManipulating = false;
                _isPressed = false;
                _calculator.ResetPinchSmoothing();
            }
            return;
        }

        _manipulationTokenSource?.Cancel();
        _isPressed = false;
        _isManipulating = false;

        if (_suppressCapture && e.Pointer.Type is PointerType.Touch or PointerType.Pen)
        {
            _suppressCapture = false;
            return;
        }

        if (wasPressed && !wasManipulating)
        {
            _clickPosition = e.GetPosition(this);
            if (_clickPosition.HasValue)
                ContentClicked?.Invoke(this, _clickPosition.Value);
        }
    }

    private void OnPointerCaptureLost(object? sender, PointerCaptureLostEventArgs e)
    {
        _activePointers.Remove(e.Pointer);
        _suppressCapture = false;

        _manipulationTokenSource?.Cancel();
        _isZooming = false;
        _isPressed = false;
        _isManipulating = false;
        _calculator.ResetPinchSmoothing();
    }

    private void OnPointerWheelChanged(object? sender, PointerWheelEventArgs e)
    {
        var parentPos = LocalToParent(e.GetPosition(this));
        var delta = e.Delta.Y * ScaleStep;
        if (_calculator.ApplyZoom(1 + delta, parentPos))
            SyncTransform();
    }

    public void CenterMap()
    {
        _calculator.Center();
        SyncTransform();
    }

    /// <summary>
    /// Pans the map so the given hex is centered in the visible viewport, keeping the current zoom.
    /// </summary>
    public void CenterOnHex(HexCoordinates coordinates)
    {
        // Not this control's own bounds: the canvas is sized to the whole board and overflows its
        // cell, so what the player can see is the parent's size.
        var viewport = this.GetVisualParent()?.Bounds.Size ?? Bounds.Size;
        var hexCenter = new Point(
            coordinates.H + HexCoordinatesPixelExtensions.HexWidth / 2,
            coordinates.V + HexCoordinatesPixelExtensions.HexHeight / 2);
        // Layout centers the canvas in that cell, so its own origin is not the viewport's.
        _calculator.CenterOn(hexCenter, viewport, Bounds.Position);
        SyncTransform();
    }

    public void ResetZoom()
    {
        _calculator.ResetZoom();
        SyncTransform();
    }

    public async Task<byte[]> ToPng()
    {
        var saved = _mapTransform.Matrix;
        _mapTransform.Matrix = new Matrix(1, 0, 0, 1, 0, 0);
        try
        {
            var (w, h) = ComputeCaptureSize();
            if (w <= 0 || h <= 0) return [];

            if (_hexRenderControl == null) return this.RenderToPngBytes(w, h);
            // 1. First render pass — kicks off async bitmap loads
            await _hexRenderControl.WaitForNextRender();

            // 2. Wait for all bitmap loads to finish
            await _hexRenderControl.BitmapCache.WhenAllDecoded();

            // 3. Second render pass — cached bitmaps are now drawn
            await _hexRenderControl.WaitForNextRender();

            return this.RenderToPngBytes(w, h);
        }
        finally
        {
            _mapTransform.Matrix = saved;
        }
    }

    private (int W, int H) ComputeCaptureSize()
    {
        if (!double.IsNaN(Width) && Width > 0 && !double.IsNaN(Height) && Height > 0)
            return ((int)Width, (int)Height);

        if (Bounds is { Width: > 0, Height: > 0 })
            return ((int)Bounds.Width, (int)Bounds.Height);

        if (_hexRenderControl == null) return (0, 0);
        var extent = _hexRenderControl.GetMapExtentSize();
        return extent is { Width: > 0, Height: > 0 } 
            ? ((int)extent.Width, (int)extent.Height) 
            : (0, 0);
    }
}
