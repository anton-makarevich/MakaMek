using System;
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
using Sanet.MakaMek.Presentation.ViewModels.Wrappers;
using Sanet.MakaMek.Services;
using Sanet.MakaMek.Services.Models.UnitPreviews;

namespace Sanet.MakaMek.Avalonia.Controls;

public partial class UnitItemControl : UserControl
{
    /// <summary>Side of the square card image slot declared in the AXAML.</summary>
    private const double IconSize = 110;
    private const string LogArea = nameof(UnitItemControl);

    private int _requestVersion;
    private int _maskRequestVersion = -1;
    private UnitPreview<Bitmap>? _preview;
    private UnitPartMask<Bitmap>? _previewMask;
    private Bitmap? _retiredPreviewImage;
    private Bitmap? _retiredMaskImage;
    private string? _tint;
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
    /// Optional unit whose damage is rendered on the preview. Setup cards leave this unset and stay
    /// pristine; end-game cards bind it to the unit whose final state they show.
    /// </summary>
    public static readonly StyledProperty<IUnit?> DamageSourceProperty =
        AvaloniaProperty.Register<UnitItemControl, IUnit?>(nameof(DamageSource));

    static UnitItemControl()
    {
        // Class handlers are registered once per type: a change on any card reloads that card only.
        PlayerTintProperty.Changed.AddClassHandler<UnitItemControl>((control, _) => control.ReloadImage());
        ImageServiceProperty.Changed.AddClassHandler<UnitItemControl>((control, _) => control.ReloadImage());
        DamageSourceProperty.Changed.AddClassHandler<UnitItemControl>((control, _) => control.OnDamageSourceChanged());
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

    public IUnit? DamageSource
    {
        get => GetValue(DamageSourceProperty);
        set => SetValue(DamageSourceProperty, value);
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
            ReloadImage();
        }
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        _detached = true;
        ++_requestVersion;
        Apply(null, null, isPreview: false, metadata: null);
        DisposePreviewDamage();
        RetireLoadedImages();
        ReleaseRetiredImages(null, null);
        _tint = null;
    }

    private void ReloadImage()
    {
        // Bumped per request so an image that arrives after the card changed hands is discarded.
        var version = ++_requestVersion;
        Apply(null, null, isPreview: false, metadata: null);
        DisposePreviewDamage();
        RetireLoadedImages();
        _tint = null;

        if (_detached || DataContext is not UnitViewModel unitVm || ImageService is not { } service)
        {
            ReleaseRetiredImages(null, null);
            return;
        }

        var imageService = service as IImageService<Bitmap>
            ?? throw new InvalidOperationException(
                $"{nameof(UnitItemControl)} needs a bitmap image service, but {service.GetType().FullName} was registered.");

        // Captured next to the request so the image and the tint always belong together.
        var tint = PlayerTint;
        LoadUnitImage(imageService, unitVm, tint, version).SafeFireAndForget();
    }

    private void OnDamageSourceChanged()
    {
        if (_preview is null) return;

        if (DamageSource is { } source
            && DestroyedPartMaskResolver.HasDamage(source)
            && _previewMask is null
            && _maskRequestVersion != _requestVersion)
        {
            LoadPreviewMask().SafeFireAndForget();
            return;
        }

        RenderPreview();
    }

    private async Task LoadUnitImage(
        IImageService<Bitmap> imageService,
        UnitViewModel unitVm,
        string? tint,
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
            _preview = preview;
            _tint = tint;
            if (DamageSource is { } source
                && DestroyedPartMaskResolver.HasDamage(source)
                && _previewMask is null
                && _maskRequestVersion != version)
            {
                _maskRequestVersion = version;
                var mask = await imageService.GetUnitPreviewPartMasks(model);
                if (version != _requestVersion)
                {
                    DisposeIfUnused(mask?.Image);
                    return;
                }

                if (mask is not null && _previewMask is null)
                {
                    ReleaseRetiredImages(preview.Image, mask.Image);
                    _previewMask = mask;
                }
                else
                {
                    DisposeIfUnused(mask?.Image);
                    ReleaseRetiredImages(preview.Image, _previewMask?.Image);
                }
            }
            else
            {
                ReleaseRetiredImages(preview.Image, _previewMask?.Image);
            }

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

    private async Task LoadPreviewMask()
    {
        if (_maskRequestVersion == _requestVersion) return;
        if (DataContext is not UnitViewModel unitVm
            || ImageService is not IImageService<Bitmap> imageService)
        {
            return;
        }

        _maskRequestVersion = _requestVersion;
        var version = _requestVersion;
        var model = unitVm.Model.ToUpperInvariant();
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
                preview.Image, _previewMask, DamageSource, UnitDamageView.Front);
        }
        catch (Exception exception)
        {
            LogError(
                "Error composing damaged preview for unit '{Model}': {Exception}",
                DataContext is UnitViewModel unit ? unit.Model : "unknown",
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
