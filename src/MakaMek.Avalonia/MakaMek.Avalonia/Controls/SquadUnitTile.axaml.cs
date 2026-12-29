using System;
using System.Reactive.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Input;
using AsyncAwaitBestPractices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Logging;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Sanet.MakaMek.Avalonia.Services;
using Sanet.MakaMek.Core.Models.Units;
using Sanet.MakaMek.Presentation.Models.Assets;
using Sanet.MakaMek.Services;
using Sanet.MakaMek.Services.Models.UnitPreviews;

namespace Sanet.MakaMek.Avalonia.Controls;

/// <summary>
/// One unit in the squad bar: enough to find and identify it, and a click to select it.
/// </summary>
public partial class SquadUnitTile : UserControl
{
    /// <summary>Side of the square tile image slot declared in the AXAML.</summary>
    private const double IconSize = 64;
    private const string LogArea = nameof(SquadUnitTile);

    // One shared 60 fps ticker for every attached tile; tiles cancel their own subscription on detach.
    private static readonly IObservable<long> DamagePollTicks =
        Observable.Interval(TimeSpan.FromMilliseconds(32)).Publish().RefCount();

    private int _requestVersion;
    private int _maskRequestVersion = -1;
    private bool _isPreview;
    private UnitPreview<Bitmap>? _preview;
    private UnitPartMask<Bitmap>? _previewMask;
    private Bitmap? _retiredPreviewImage;
    private Bitmap? _retiredMaskImage;
    private string? _tint;
    private UnitDamageSnapshot? _damageSnapshot;
    private UnitPartMaskComposition? _previewDamage;
    private IDisposable? _damageSubscription;
    private bool _isAttached;
    private bool _detached;

    public static readonly StyledProperty<ICommand?> SelectCommandProperty =
        AvaloniaProperty.Register<SquadUnitTile, ICommand?>(nameof(SelectCommand));

    public static readonly StyledProperty<bool> IsActiveProperty =
        AvaloniaProperty.Register<SquadUnitTile, bool>(nameof(IsActive));

    /// <summary>
    /// Image service the tile loads its icon from. The host view binds it from
    /// <c>BattleMapViewModel</c>, so the tile declares its dependency instead of locating one.
    /// </summary>
    public static readonly StyledProperty<IImageService?> ImageServiceProperty =
        AvaloniaProperty.Register<SquadUnitTile, IImageService?>(nameof(ImageService));

    static SquadUnitTile()
    {
        ImageServiceProperty.Changed.AddClassHandler<SquadUnitTile>((tile, _) => tile.LoadUnitImage());
    }

    /// <summary>
    /// Gets or sets the command that selects this tile's unit.
    /// </summary>
    public ICommand? SelectCommand
    {
        get => GetValue(SelectCommandProperty);
        set => SetValue(SelectCommandProperty, value);
    }

    /// <summary>
    /// Gets or sets whether this tile's unit is the one being acted with.
    /// </summary>
    public bool IsActive
    {
        get => GetValue(IsActiveProperty);
        set => SetValue(IsActiveProperty, value);
    }

    /// <summary>
    /// Gets or sets the image service the tile's icon is loaded from.
    /// </summary>
    public IImageService? ImageService
    {
        get => GetValue(ImageServiceProperty);
        set => SetValue(ImageServiceProperty, value);
    }

    public SquadUnitTile()
    {
        InitializeComponent();

        DataContextChanged += (_, _) =>
        {
            ShowFacing();
            LoadUnitImage();
        };
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _isAttached = true;
        if (_preview is not null && DataContext is IUnit unit)
        {
            OnDamageChanged(UnitDamageSnapshot.Capture(unit));
        }
        if (_detached)
        {
            _detached = false;
            RenderPreview();
        }
        StartPolling();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        _isAttached = false;
        StopPolling();
        _detached = true;
        if (_preview is not null)
        {
            Apply(_preview.Image, _tint, isPreview: true, _preview.Metadata);
        }
        DisposePreviewDamage();
    }

    private void StartPolling()
    {
        StopPolling();
        if (!_isAttached || _preview is null || DataContext is not IUnit unit) return;

        var initialSignature = UnitDamageSnapshot.GetChangeSignature(unit);
        _damageSubscription = DamagePollTicks
            .Select(_ => UnitDamageSnapshot.GetChangeSignature(unit))
            .StartWith(initialSignature)
            .DistinctUntilChanged()
            .Skip(1)
            .ObserveOn(SynchronizationContext.Current)
            .Subscribe(_ => OnDamagePolled(unit));
    }

    private void StopPolling()
    {
        _damageSubscription?.Dispose();
        _damageSubscription = null;
    }

    private void OnDamagePolled(IUnit unit)
    {
        if (!ReferenceEquals(DataContext, unit)) return;
        OnDamageChanged(UnitDamageSnapshot.Capture(unit));
    }

    private void OnDamageChanged(UnitDamageSnapshot? snapshot)
    {
        if (DataContext is not IUnit unit) return;
        if (Equals(snapshot, _damageSnapshot)) return;

        _damageSnapshot = snapshot;
        if (_preview is null) return;

        if (snapshot is { IsPristine: false } && _previewMask is null && _maskRequestVersion != _requestVersion)
        {
            EnsurePreviewMask(unit).SafeFireAndForget();
            return;
        }
        RenderPreview();
    }

    private void ShowFacing()
    {
        // A unit that has not deployed has no facing and stays upright. A portrait preview is never
        // turned: the top-down facing exists to orient the board token, not the identity image.
        UnitIcon.RenderTransform = !_isPreview && DataContext is IUnit { Facing: { } facing }
            ? new RotateTransform((int)facing * 60)
            : null;
    }

    private void LoadUnitImage()
    {
        // Bumped per request so an image that arrives after the tile changed hands is discarded.
        var version = ++_requestVersion;
        StopPolling();
        Apply(null, null, isPreview: false, metadata: null);
        DisposePreviewDamage();
        RetireLoadedImages();
        _damageSnapshot = null;
        _tint = null;

        if (DataContext is not IUnit unit || ImageService is not { } service)
        {
            ReleaseRetiredImages(null, null);
            return;
        }

        var imageService = service as IImageService<Bitmap>
            ?? throw new InvalidOperationException(
                $"{nameof(SquadUnitTile)} needs a bitmap image service, but {service.GetType().FullName} was registered.");

        // Captured next to the request so the image and the tint always belong together.
        var tint = unit.Owner?.Tint;
        FetchImage(imageService, unit, tint, version).SafeFireAndForget();
    }

    private async Task FetchImage(IImageService<Bitmap> imageService, IUnit unit, string? tint, int version)
    {
        var model = unit.Model.ToUpperInvariant();

        var preview = await imageService.GetUnitPreview(model);
        if (version != _requestVersion)
        {
            DisposeIfUnused(preview?.Image);
            return;
        }
        if (preview is not null)
        {
            var snapshot = UnitDamageSnapshot.Capture(unit);
            UnitPartMask<Bitmap>? mask = null;
            if (!snapshot.IsPristine)
            {
                _maskRequestVersion = version;
                mask = await imageService.GetUnitPreviewPartMasks(model);
            }
            if (version != _requestVersion)
            {
                DisposeIfUnused(preview.Image);
                DisposeIfUnused(mask?.Image);
                return;
            }

            ReleaseRetiredImages(preview.Image, mask?.Image);
            _preview = preview;
            _previewMask = mask;
            _tint = tint;
            _damageSnapshot = UnitDamageSnapshot.Capture(unit);
            StartPolling();
            RenderPreview();
            return;
        }

        var image = await imageService.GetImage("units/mechs", model);
        if (version != _requestVersion)
        {
            DisposeIfUnused(image);
            return;
        }
        ReleaseRetiredImages(image, null);
        Apply(image, tint, isPreview: false, metadata: null);
    }

    private async Task EnsurePreviewMask(IUnit unit)
    {
        if (_maskRequestVersion == _requestVersion) return;
        _maskRequestVersion = _requestVersion;
        if (ImageService is not IImageService<Bitmap> imageService) return;

        var version = _requestVersion;
        var model = unit.Model.ToUpperInvariant();
        var mask = await imageService.GetUnitPreviewPartMasks(model);
        if (version != _requestVersion)
        {
            DisposeIfUnused(mask?.Image);
            return;
        }
        if (mask is null || _previewMask is not null)
        {
            DisposeIfUnused(mask?.Image);
            RenderPreview();
            return;
        }

        _previewMask = mask;
        RenderPreview();
    }

    private void RenderPreview()
    {
        if (_detached || _preview is not { } preview) return;

        var previous = _previewDamage;
        UnitPartMaskComposition? composition = null;
        try
        {
            composition = UnitPreviewDamageComposer.Compose(
                preview.Image, _previewMask, _damageSnapshot, UnitDamageView.Front);
        }
        catch (Exception exception)
        {
            LogError(
                "Error composing damaged preview for unit '{Model}': {Exception}",
                DataContext is IUnit unit ? unit.Model : "unknown",
                exception);
            composition?.Dispose();
            composition = null;
        }

        _previewDamage = composition;
        Apply(
            composition?.Image ?? preview.Image,
            _tint,
            isPreview: true,
            preview.Metadata,
            composition?.Overlay);
        previous?.Dispose();
    }

    private void Apply(
        Bitmap? image,
        string? tint,
        bool isPreview,
        UnitPreviewMetadata? metadata,
        Bitmap? damageOverlay = null)
    {
        _isPreview = isPreview;
        if (UnitImage != null) UnitImage.Source = image;
        if (DamageOverlay != null) DamageOverlay.Source = damageOverlay;
        ShowFacing();

        if (UnitTint == null) return;

        // The tint is cut to the shape of the image, so it only makes sense while both exist.
        if (image == null || string.IsNullOrEmpty(tint) || !Color.TryParse(tint, out var color))
        {
            UnitTint.OpacityMask = null;
            UnitTint.Background = null;
            return;
        }

        UnitTint.OpacityMask = UnitPreviewLayout.CreateTintMask(
            image, isPreview ? metadata : null, IconSize, IconSize);
        UnitTint.Background = new SolidColorBrush(color);
    }

    private void DisposePreviewDamage()
    {
        _previewDamage?.Dispose();
        _previewDamage = null;
    }

    private void LogError(string messageTemplate, params object?[] propertyValues) =>
        Logger.Sink?.Log(LogEventLevel.Error, LogArea, this, messageTemplate, propertyValues);

    private void RetireLoadedImages()
    {
        if (_preview is null && _previewMask is null) return;

        ReleaseRetiredImages(null, null);
        _retiredPreviewImage = _preview?.Image;
        _retiredMaskImage = _previewMask?.Image;
        _preview = null;
        _previewMask = null;
    }

    private void ReleaseRetiredImages(Bitmap? keepFirst, Bitmap? keepSecond)
    {
        var retiredPreview = _retiredPreviewImage;
        var retiredMask = _retiredMaskImage;
        _retiredPreviewImage = null;
        _retiredMaskImage = null;

        if (retiredPreview is not null &&
            !ReferenceEquals(retiredPreview, keepFirst) &&
            !ReferenceEquals(retiredPreview, keepSecond))
        {
            retiredPreview.Dispose();
        }

        if (retiredMask is not null &&
            !ReferenceEquals(retiredMask, keepFirst) &&
            !ReferenceEquals(retiredMask, keepSecond) &&
            !ReferenceEquals(retiredMask, retiredPreview))
        {
            retiredMask.Dispose();
        }
    }

    private void DisposeIfUnused(Bitmap? bitmap)
    {
        if (bitmap is null) return;
        if (ReferenceEquals(bitmap, _preview?.Image) ||
            ReferenceEquals(bitmap, _previewMask?.Image) ||
            ReferenceEquals(bitmap, _retiredPreviewImage) ||
            ReferenceEquals(bitmap, _retiredMaskImage))
        {
            return;
        }

        bitmap.Dispose();
    }
}
