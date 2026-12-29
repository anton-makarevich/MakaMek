using System;
using System.Threading.Tasks;
using System.Windows.Input;
using AsyncAwaitBestPractices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Sanet.MakaMek.Avalonia.Services;
using Sanet.MakaMek.Presentation.Models.Assets;
using Sanet.MakaMek.Presentation.ViewModels.Wrappers;
using Sanet.MakaMek.Services;
using Sanet.MakaMek.Services.Models.UnitPreviews;

namespace Sanet.MakaMek.Avalonia.Controls;

public partial class UnitItemControl : UserControl
{
    /// <summary>Side of the square card image slot declared in the AXAML.</summary>
    private const double IconSize = 110;

    private int _requestVersion;
    private UnitPreview<Bitmap>? _preview;
    private UnitPartMask<Bitmap>? _previewMask;
    private Bitmap? _retiredPreviewImage;
    private Bitmap? _retiredMaskImage;
    private string? _tint;
    private UnitDamageSnapshot? _damageSnapshot;
    private UnitPartMaskComposition? _previewDamage;
    private bool _detached;

    public static readonly StyledProperty<ICommand?> RemoveCommandProperty =
        AvaloniaProperty.Register<UnitItemControl, ICommand?>(nameof(RemoveCommand));

    public static readonly StyledProperty<object?> RemoveCommandParameterProperty =
        AvaloniaProperty.Register<UnitItemControl, object?>(nameof(RemoveCommandParameter));

    public static readonly StyledProperty<bool> IsRemoveButtonVisibleProperty =
        AvaloniaProperty.Register<UnitItemControl, bool>(nameof(IsRemoveButtonVisible), defaultValue: false);

    public static readonly StyledProperty<ICommand?> InfoCommandProperty =
        AvaloniaProperty.Register<UnitItemControl, ICommand?>(nameof(InfoCommand));

    public static readonly StyledProperty<object?> InfoCommandParameterProperty =
        AvaloniaProperty.Register<UnitItemControl, object?>(nameof(InfoCommandParameter));

    public static readonly StyledProperty<bool> CanEditUnitNameProperty =
        AvaloniaProperty.Register<UnitItemControl, bool>(nameof(CanEditUnitName), defaultValue: true);

    public static readonly StyledProperty<string?> PlayerTintProperty =
        AvaloniaProperty.Register<UnitItemControl, string?>(nameof(PlayerTint));

    /// <summary>
    /// Image service the card loads its preview from. The host view binds it from the screen
    /// ViewModel, so the control declares its dependency instead of locating one.
    /// </summary>
    public static readonly StyledProperty<IImageService?> ImageServiceProperty =
        AvaloniaProperty.Register<UnitItemControl, IImageService?>(nameof(ImageService));

    /// <summary>
    /// Optional end-game damage snapshot. Cards outside the end-game screen leave this unset and
    /// stay pristine.
    /// </summary>
    public static readonly StyledProperty<UnitDamageSnapshot?> DamageSnapshotProperty =
        AvaloniaProperty.Register<UnitItemControl, UnitDamageSnapshot?>(nameof(DamageSnapshot));

    static UnitItemControl()
    {
        // Class handlers are registered once per type: a change on any card reloads that card only.
        PlayerTintProperty.Changed.AddClassHandler<UnitItemControl>((control, _) => control.ReloadImage());
        ImageServiceProperty.Changed.AddClassHandler<UnitItemControl>((control, _) => control.ReloadImage());
        DamageSnapshotProperty.Changed.AddClassHandler<UnitItemControl>((control, _) => control.ReloadImage());
    }

    public ICommand? InfoCommand
    {
        get => GetValue(InfoCommandProperty);
        set => SetValue(InfoCommandProperty, value);
    }

    public object? InfoCommandParameter
    {
        get => GetValue(InfoCommandParameterProperty);
        set => SetValue(InfoCommandParameterProperty, value);
    }

    public ICommand? RemoveCommand
    {
        get => GetValue(RemoveCommandProperty);
        set => SetValue(RemoveCommandProperty, value);
    }

    public object? RemoveCommandParameter
    {
        get => GetValue(RemoveCommandParameterProperty);
        set => SetValue(RemoveCommandParameterProperty, value);
    }

    public bool IsRemoveButtonVisible
    {
        get => GetValue(IsRemoveButtonVisibleProperty);
        set => SetValue(IsRemoveButtonVisibleProperty, value);
    }

    public string? PlayerTint
    {
        get => GetValue(PlayerTintProperty);
        set => SetValue(PlayerTintProperty, value);
    }

    public bool CanEditUnitName
    {
        get => GetValue(CanEditUnitNameProperty);
        set => SetValue(CanEditUnitNameProperty, value);
    }

    public IImageService? ImageService
    {
        get => GetValue(ImageServiceProperty);
        set => SetValue(ImageServiceProperty, value);
    }

    public UnitDamageSnapshot? DamageSnapshot
    {
        get => GetValue(DamageSnapshotProperty);
        set => SetValue(DamageSnapshotProperty, value);
    }

    public UnitItemControl()
    {
        InitializeComponent();
        // Always listen: the service and the card's unit may arrive in either order.
        DataContextChanged += (_, _) => ReloadImage();
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        if (_detached)
        {
            _detached = false;
            RenderPreview();
        }
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        _detached = true;
        if (_preview is not null)
        {
            Apply(_preview.Image, _tint, isPreview: true, _preview.Metadata);
        }
        DisposePreviewDamage();
    }

    private void ReloadImage()
    {
        // Bumped per request so an image that arrives after the card changed hands is discarded.
        var version = ++_requestVersion;
        Apply(null, null, isPreview: false, metadata: null);
        DisposePreviewDamage();
        RetireLoadedImages();
        _damageSnapshot = null;
        _tint = null;

        if (DataContext is not UnitViewModel unitVm || ImageService is not { } service)
        {
            ReleaseRetiredImages(null, null);
            return;
        }

        var imageService = service as IImageService<Bitmap>
            ?? throw new InvalidOperationException(
                $"{nameof(UnitItemControl)} needs a bitmap image service, but {service.GetType().FullName} was registered.");

        // Captured next to the request so the image and the tint always belong together.
        var tint = PlayerTint;
        var snapshot = DamageSnapshot;
        LoadUnitImage(imageService, unitVm, tint, snapshot, version).SafeFireAndForget();
    }

    private async Task LoadUnitImage(
        IImageService<Bitmap> imageService,
        UnitViewModel unitVm,
        string? tint,
        UnitDamageSnapshot? snapshot,
        int version)
    {
        var model = unitVm.Model.ToUpperInvariant();

        // A front preview reads like a mech in a card; the top-down token is the fallback for
        // packages that do not ship one yet.
        var preview = await imageService.GetUnitPreview(model);
        if (version != _requestVersion)
        {
            DisposeIfUnused(preview?.Image);
            return;
        }
        if (preview is not null)
        {
            var mask = snapshot is { IsPristine: false }
                ? await imageService.GetUnitPreviewPartMasks(model)
                : null;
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
            _damageSnapshot = snapshot;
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
        catch (Exception)
        {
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
        if (UnitImage != null) UnitImage.Source = image;
        if (DamageOverlay != null) DamageOverlay.Source = damageOverlay;

        // The 180° turn orients the top-down board token; a portrait preview is already upright.
        if (IconPanel != null)
        {
            IconPanel.RenderTransform = image is not null && !isPreview
                ? new RotateTransform(180)
                : null;
        }

        if (TintBorder == null) return;

        // The tint is cut to the shape of the image, so it only makes sense while both exist.
        if (image == null || string.IsNullOrEmpty(tint) || !Color.TryParse(tint, out var color))
        {
            TintBorder.OpacityMask = null;
            TintBorder.Background = null;
            return;
        }

        // A preview mask is cropped to the unit rect; a board sprite uses the full image, exactly as
        // the Image control draws it.
        TintBorder.OpacityMask = UnitPreviewLayout.CreateTintMask(
            image, isPreview ? metadata : null, IconSize, IconSize);
        TintBorder.Background = new SolidColorBrush(color);
    }

    private void DisposePreviewDamage()
    {
        _previewDamage?.Dispose();
        _previewDamage = null;
    }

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
