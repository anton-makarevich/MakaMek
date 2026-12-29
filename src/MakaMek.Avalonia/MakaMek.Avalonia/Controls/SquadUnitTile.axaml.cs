using System;
using System.Reactive.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Input;
using AsyncAwaitBestPractices;
using Avalonia;
using Avalonia.Controls;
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

    private int _requestVersion;
    private bool _isPreview;
    private UnitPreview<Bitmap>? _preview;
    private UnitPartMask<Bitmap>? _previewMask;
    private string? _tint;
    private UnitDamageSnapshot? _damageSnapshot;
    private UnitPartMaskComposition? _previewDamage;
    private IDisposable? _damageSubscription;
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
        StartPolling();
        if (_detached)
        {
            _detached = false;
            RenderPreview();
        }
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        StopPolling();
        _detached = true;
        DisposePreviewDamage();
        if (_preview is not null)
        {
            Apply(_preview.Image, _tint, isPreview: true, _preview.Metadata);
        }
    }

    private void StartPolling()
    {
        if (_damageSubscription is not null) return;

        _damageSubscription = Observable
            .Interval(TimeSpan.FromMilliseconds(32))
            .ObserveOn(SynchronizationContext.Current)
            .Select(_ => DataContext is IUnit unit ? UnitDamageSnapshot.Capture(unit) : null)
            .DistinctUntilChanged()
            .Subscribe(OnDamageChanged);
    }

    private void StopPolling()
    {
        _damageSubscription?.Dispose();
        _damageSubscription = null;
    }

    private void OnDamageChanged(UnitDamageSnapshot? snapshot)
    {
        if (DataContext is not IUnit) return;
        if (Equals(snapshot, _damageSnapshot)) return;

        _damageSnapshot = snapshot;
        if (_preview is not null)
        {
            RenderPreview();
        }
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
        DisposePreviewDamage();
        _preview = null;
        _previewMask = null;
        _damageSnapshot = null;
        _tint = null;

        if (DataContext is not IUnit unit || ImageService is not { } service)
        {
            Apply(null, null, isPreview: false, metadata: null);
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
        if (version != _requestVersion) return;
        if (preview is not null)
        {
            var mask = await imageService.GetUnitPreviewPartMasks(model);
            if (version != _requestVersion) return;

            _preview = preview;
            _previewMask = mask;
            _tint = tint;
            _damageSnapshot = UnitDamageSnapshot.Capture(unit);
            RenderPreview();
            return;
        }

        var image = await imageService.GetImage("units/mechs", model);
        if (version != _requestVersion) return;
        Apply(image, tint, isPreview: false, metadata: null);
    }

    private void RenderPreview()
    {
        if (_preview is not { } preview) return;

        DisposePreviewDamage();
        _previewDamage = UnitPreviewDamageComposer.Compose(
            preview.Image, _previewMask, _damageSnapshot, UnitDamageView.Front);
        Apply(
            _previewDamage?.Image ?? preview.Image,
            _tint,
            isPreview: true,
            preview.Metadata,
            _previewDamage?.Overlay);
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
}
