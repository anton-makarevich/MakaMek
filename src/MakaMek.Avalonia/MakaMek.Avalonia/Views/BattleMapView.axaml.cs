using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Microsoft.Extensions.Logging;
using MonacoLabs.Presto;
using MonacoLabs.Presto.Compositor;
using Sanet.MakaMek.Avalonia.Controls;
using Sanet.MakaMek.Avalonia.Controls.Services;
using Sanet.MakaMek.Avalonia.Services;
using Sanet.MakaMek.Core.Models.Game;
using Sanet.MakaMek.Map.Models;
using Sanet.MakaMek.Presentation.Models.Combat;
using Sanet.MakaMek.Presentation.ViewModels;
using Sanet.MakaMek.Presentation.ViewModels.Wrappers;
using Sanet.MakaMek.Services;
using Sanet.MVVM.Views.Avalonia;

namespace Sanet.MakaMek.Avalonia.Views;

public partial class BattleMapView : BaseView<BattleMapViewModel>
{
    private readonly Dictionary<Guid, UnitControl> _unitControls = [];
    private readonly List<PathSegmentControl> _movementPathSegments = [];
    private readonly Dictionary<WeaponAttackIndicatorKey, WeaponAttackIndicatorControl> _weaponAttackIndicatorControls = [];
    private readonly Dictionary<Guid, PhysicalAttackIndicatorControl> _physicalAttackIndicators = [];
    private readonly List<IWeaponAttackEffect> _weaponAttackEffects = [];
    private readonly HashSet<IWeaponAttackEffect> _activeParticleEffects = [];
    private IDisposable? _weaponAttackVisualSubscription;

    /// <summary>
    /// Resources locator the map and its overlays read their brushes and glyphs from. The map
    /// declares it as a property and this view's XAML binds it from the application resources,
    /// so it stays a dependency instead of a service lookup.
    /// </summary>
    private IAvaloniaResourcesLocator ResourcesLocator =>
        MapCanvas.ResourcesLocator
        ?? throw new InvalidOperationException(
            $"{nameof(BattleMapView)} needs {nameof(HexMap)}.{nameof(HexMap.ResourcesLocator)} to be bound from the application resources.");

    public BattleMapView()
    {
        InitializeComponent();

        MapCanvas.ContentClicked += OnMapContentClicked;

        // Selectors are XAML children of the canvas, so they stay in place across board refreshes.
        // Z-order keeps them above units and overlays that are appended later.
        DirectionSelector.ZIndex = int.MaxValue;
        SurfaceSelector.ZIndex = int.MaxValue;
    }

    /// <summary>
    /// Refreshes the board without clearing the canvas. Hex data is diffed by the renderer,
    /// unit controls are reconciled by id, and selectors and overlays stay attached.
    /// </summary>
    internal void RenderMap(IGame game)
    {
        var terrainAssetService = ViewModel?.TerrainAssetService;
        if (terrainAssetService == null)
        {
            game.Logger.LogError("Terrain asset service is not available");
            return;
        }

        if (ViewModel is not { } viewModel) return;

        var maxH = 0d;
        var maxV = 0d;

        var hexConfiguration = viewModel.HexConfiguration.ToConfiguration();
        var localizationService = viewModel.LocalizationService;
        var bitmaskService = viewModel.TerrainBitmaskService;
        var battleMap = game.BattleMap;

        var hexDataList = new List<HexRenderData>();
        foreach (var hex in battleMap?.GetHexes() ?? [])
        {
            HexRenderData hexData;
            if (bitmaskService != null && battleMap != null)
            {
                hexData = bitmaskService.CreateHexRenderData(battleMap, hex.Coordinates);
            }
            else
            {
                var edges = battleMap?.GetHexEdges(hex.Coordinates) ?? [];
                hexData = new HexRenderData(hex, edges, null, null);
            }

            hexDataList.Add(hexData);

            if (hex.Coordinates.H > maxH) maxH = hex.Coordinates.H;
            if (hex.Coordinates.V > maxV) maxV = hex.Coordinates.V;
        }

        Func<HexCoordinates, HexRenderData?>? renderDataFactory = null;
        if (bitmaskService != null && battleMap != null)
        {
            renderDataFactory = coordinates => battleMap.GetHex(coordinates) == null
                ? null
                : bitmaskService.CreateHexRenderData(battleMap, coordinates);
        }

        MapCanvas.SetHexData(
            hexDataList,
            hexConfiguration,
            game.Logger,
            terrainAssetService,
            localizationService,
            viewModel.Scheduler,
            renderDataFactory: renderDataFactory);

        ReconcileUnitControls(game, viewModel);

        UpdateCanvasExtent(maxH, maxV);

        UpdateMovementPath();
        UpdateWeaponAttackIndicators();
        UpdatePhysicalAttackIndicators();

        _ = MapCanvas.PrefetchAllBitmapsAsync();
    }

    /// <summary>
    /// Adds controls for new units and removes controls for units that left the game.
    /// Controls of units that are still present - including destroyed ones, whose wreck must
    /// stay visible - are left untouched, so their state and playback subscriptions survive.
    /// </summary>
    private void ReconcileUnitControls(IGame game, BattleMapViewModel viewModel)
    {
        var units = game.Players.SelectMany(player => player.Units).ToList();
        var unitIds = units.Select(unit => unit.Id).ToHashSet();

        foreach (var unitId in _unitControls.Keys.Where(id => !unitIds.Contains(id)).ToList())
        {
            var control = _unitControls[unitId];
            // Dispose while the control is still parented: it removes the sibling panels it
            // appended to the canvas and its own movement-path segments.
            control.Dispose();
            MapCanvas.UnitsLayer.Children.Remove(control);
            _unitControls.Remove(unitId);
        }

        // The control sizes and masks a unit by the package it resolves, not by the animation flag:
        // a v2 package keeps its 1:1 static framing even while playback is disabled.
        var spriteService = viewModel.UnitSpriteService as IUnitSpriteService<UnitSpriteSet>;
        var imageService = (IImageService<Bitmap>)viewModel.ImageService;
        var resourcesLocator = ResourcesLocator;

        foreach (var unit in units)
        {
            if (_unitControls.ContainsKey(unit.Id)) continue;

            var control = new UnitControl(unit, imageService, viewModel, spriteService, resourcesLocator, game.Logger);
            _unitControls[unit.Id] = control;
            MapCanvas.UnitsLayer.Children.Add(control);
        }
    }

    private void UpdateCanvasExtent(double maxH, double maxV)
    {
        var width = maxH + 2 * HexCoordinatesPixelExtensions.HexWidth;
        var height = maxV + 3 * HexCoordinatesPixelExtensions.HexHeight;
        if (!MapCanvas.Width.Equals(width)) MapCanvas.Width = width;
        if (!MapCanvas.Height.Equals(height)) MapCanvas.Height = height;
        MapCanvas.SetLayerExtent(width, height);
    }

    private void OnMapContentClicked(object? sender, Point clickPosition)
    {
        // Handle DirectionSelector interaction
        if (DirectionSelector.IsVisible)
        {
            if (DirectionSelector.Bounds.Contains(clickPosition))
            {
                var directionSelectorPosition = clickPosition - DirectionSelector.Bounds.Position;
                if (DirectionSelector.HandleInteraction(directionSelectorPosition)) return;
            }
        }

        // Handle SurfaceSelector interaction
        if (SurfaceSelector.IsVisible)
        {
            if (SurfaceSelector.Bounds.Contains(clickPosition))
            {
                var surfaceSelectorPosition = clickPosition - SurfaceSelector.Bounds.Position;
                if (SurfaceSelector.HandleInteraction(surfaceSelectorPosition)) return;
            }
        }

        // Handle UnitControl interactions
        foreach (var unit in _unitControls.Values)
        {
            if (!unit.ActionButtons.Bounds.Contains(clickPosition)) continue;
            var unitPosition = clickPosition - unit.ActionButtons.Bounds.Position;
            if (unit.HandleInteraction(unitPosition)) return;
        }

        // Hex selection via pixel→coordinate lookup
        ViewModel?.SelectHexAt(clickPosition.X, clickPosition.Y);
    }

    protected override void OnViewModelSet()
    {
        base.OnViewModelSet();
        if (ViewModel == null) return;
        ViewModel.CaptureMap = CaptureViewMap;
        ViewModel.CenterMap = () => MapCanvas.CenterMap();
        // A unit that has not deployed has no position, so there is nothing to center on.
        ViewModel.FocusUnit = unit =>
        {
            if (unit.Position is { } position) MapCanvas.CenterOnHex(position.Coordinates);
        };
        if (ViewModel.Game is not { } game) return;
        RenderMap(game);
        SubscribeToWeaponAttackVisuals();
        SubscribeToViewModel();
    }

    private async Task<(byte[] PngBytes, int WidthPixels, int HeightPixels)> CaptureViewMap()
    {
        var pngBytes = await MapCanvas.ToPng();
        return (pngBytes, (int)MapCanvas.Width, (int)MapCanvas.Height);
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(ViewModel.MovementPath))
        {
            UpdateMovementPath();
        }
        else if (e.PropertyName == nameof(ViewModel.WeaponAttackIndicators))
        {
            UpdateWeaponAttackIndicators();
        }
        else if (e.PropertyName == nameof(ViewModel.PhysicalAttackIndicators))
        {
            UpdatePhysicalAttackIndicators();
        }
        else if (e.PropertyName == nameof(ViewModel.AnimatePreviewMovementDots))
        {
            UpdateMovementPathAnimation();
        }
    }

    private void UpdateMovementPath()
    {
        if (ViewModel == null) return;

        DisposeMovementPathIndicators();

        if (ViewModel.MovementPath == null) return;

        var color = Color.TryParse(ViewModel.ActivePlayerTint, out var parsed)
            ? parsed
            : Colors.Yellow;

        foreach (var pathSegmentViewModel in ViewModel.MovementPath)
        {
            var segmentControl = new PathSegmentControl(
                pathSegmentViewModel,
                color,
                ViewModel.AnimatePreviewMovementDots);
            MapCanvas.AmbientBelowLayer.Children.Add(segmentControl);
            _movementPathSegments.Add(segmentControl);
        }
    }

    private void UpdateMovementPathAnimation()
    {
        if (ViewModel == null) return;
        var isAnimated = ViewModel.AnimatePreviewMovementDots;
        foreach (var segment in _movementPathSegments)
            segment.SetAnimated(isAnimated);
    }

    private void DisposeMovementPathIndicators()
    {
        foreach (var pathSegmentControl in _movementPathSegments)
        {
            MapCanvas.AmbientBelowLayer.Children.Remove(pathSegmentControl);
            pathSegmentControl.Dispose();
        }

        _movementPathSegments.Clear();
    }

    /// <summary>
    /// Keeps the weapon declaration indicators in step with the view model without rebuilding the
    /// ones that are still the same declaration, so resolving one attack does not restart the dots
    /// animation on every other line. They are inert and live on the UI layer above the units so
    /// declarations stay readable like the physical attack badges.
    /// </summary>
    private void UpdateWeaponAttackIndicators()
    {
        var indicators = ViewModel?.WeaponAttackIndicators;
        if (indicators is not { Count: > 0 })
        {
            DisposeWeaponAttackIndicators();
            return;
        }

        var currentKeys = indicators.Select(indicator => indicator.Key).ToHashSet();
        foreach (var key in _weaponAttackIndicatorControls.Keys
                     .Where(key => !currentKeys.Contains(key))
                     .ToList())
        {
            RemoveWeaponAttackIndicator(key);
        }

        foreach (var indicator in indicators)
        {
            var key = indicator.Key;
            if (_weaponAttackIndicatorControls.TryGetValue(key, out var existing))
            {
                if (existing.Shows(indicator)) continue;
                RemoveWeaponAttackIndicator(key);
            }

            var control = new WeaponAttackIndicatorControl(indicator);
            _weaponAttackIndicatorControls[key] = control;
            MapCanvas.UiLayer.Children.Add(control);
        }
    }

    private void RemoveWeaponAttackIndicator(WeaponAttackIndicatorKey key)
    {
        if (!_weaponAttackIndicatorControls.Remove(key, out var control)) return;
        MapCanvas.UiLayer.Children.Remove(control);
        control.Dispose();
    }

    private void DisposeWeaponAttackIndicators()
    {
        foreach (var control in _weaponAttackIndicatorControls.Values)
        {
            MapCanvas.UiLayer.Children.Remove(control);
            control.Dispose();
        }

        _weaponAttackIndicatorControls.Clear();
    }

    /// <summary>
    /// Keeps the attack badges in step with the view model without rebuilding the ones that are
    /// still running: a rebuilt badge would restart its entrance and pulse every time a limb
    /// resolves.
    /// </summary>
    private void UpdatePhysicalAttackIndicators()
    {
        var indicators = ViewModel?.PhysicalAttackIndicators;
        if (indicators is not { Count: > 0 })
        {
            DisposePhysicalAttackIndicators();
            return;
        }

        foreach (var attackerId in _physicalAttackIndicators.Keys
                     .Where(id => indicators.All(indicator => indicator.AttackerId != id))
                     .ToList())
        {
            RemovePhysicalAttackIndicator(attackerId);
        }

        foreach (var indicator in indicators)
        {
            if (_physicalAttackIndicators.TryGetValue(indicator.AttackerId, out var existing))
            {
                if (existing.Shows(indicator)) continue;
                RemovePhysicalAttackIndicator(indicator.AttackerId);
            }

            var control = new PhysicalAttackIndicatorControl(indicator, ResourcesLocator);
            _physicalAttackIndicators[indicator.AttackerId] = control;
            MapCanvas.UiLayer.Children.Add(control);
        }
    }

    private void RemovePhysicalAttackIndicator(Guid attackerId)
    {
        if (!_physicalAttackIndicators.Remove(attackerId, out var control)) return;
        MapCanvas.UiLayer.Children.Remove(control);
        control.Dispose();
    }

    private void DisposePhysicalAttackIndicators()
    {
        foreach (var control in _physicalAttackIndicators.Values)
        {
            MapCanvas.UiLayer.Children.Remove(control);
            control.Dispose();
        }

        _physicalAttackIndicators.Clear();
    }

    private void SubscribeToViewModel()
    {
        if (ViewModel is null) return;
        ViewModel.PropertyChanged -= OnViewModelPropertyChanged;
        ViewModel.PropertyChanged += OnViewModelPropertyChanged;
    }

    private void UnsubscribeFromViewModel()
    {
        if (ViewModel is null) return;
        ViewModel.PropertyChanged -= OnViewModelPropertyChanged;
    }

    private void SubscribeToWeaponAttackVisuals()
    {
        _weaponAttackVisualSubscription?.Dispose();
        _weaponAttackVisualSubscription = null;
        if (ViewModel is null) return;

        _weaponAttackVisualSubscription = ViewModel.WeaponAttackVisuals
            .Subscribe(OnWeaponAttackVisualRequested);
    }

    /// <summary>
    /// Builds the board-space visual for one resolved attack. Missing v2 part metadata or a missing
    /// unit control simply skips the effect: a cosmetic visual must never throw or block the game.
    /// </summary>
    private void OnWeaponAttackVisualRequested(WeaponAttackVisualRequest request)
    {
        if (!_unitControls.TryGetValue(request.AttackerId, out var attacker)) return;
        if (!_unitControls.TryGetValue(request.TargetId, out var target)) return;

        var attackerGeometry = attacker.GetAttackGeometry();
        var targetGeometry = target.GetAttackGeometry();
        if (attackerGeometry is null || targetGeometry is null) return;

        var reducedMotion = Presto.Defaults.ReducedMotion;
        var missAngle = Random.Shared.NextDouble() * 360;
        var visual = WeaponAttackVisualFactory.Create(
            request, attackerGeometry, targetGeometry, missAngle, reducedMotion);
        if (visual is null) return;

        var effect = CreateWeaponAttackEffect(visual);
        var usesParticleLayer = effect is IParticleLayerEffect { UsesParticleLayer: true };
        if (usesParticleLayer)
        {
            // The scene ticks every frame while it is attached, so it exists only while a particle
            // effect is live instead of running an idle render loop on the map for the whole game.
            MapCanvas.ParticleLayer.Scene ??= new ParticleScene();
            _activeParticleEffects.Add(effect);
        }

        effect.Completed += (_, _) =>
        {
            _weaponAttackEffects.Remove(effect);
            if (usesParticleLayer) ReleaseParticleScene(effect);
        };
        _weaponAttackEffects.Add(effect);
        MapCanvas.AmbientAboveLayer.Children.Add(effect.Control);

        if (visual.PhaseHoldDuration > TimeSpan.Zero)
        {
            ViewModel?.NotifyPhaseAnimationStarted(visual.PhaseHoldDuration);
        }
    }

    private IWeaponAttackEffect CreateWeaponAttackEffect(WeaponAttackVisual visual)
    {
        if (visual.Kind == WeaponAttackVisualKind.Laser
            && visual.ResolveLaserProfile() is { } profile)
        {
            return new LaserBeamControl(visual, profile, ResourcesLocator, MapCanvas.Width, MapCanvas.Height);
        }

        if (visual.Kind == WeaponAttackVisualKind.Ppc
            && visual.ResolvePpcProfile() is { } ppc)
        {
            return new PpcBoltControl(
                visual, ppc, ResourcesLocator, MapCanvas.Width, MapCanvas.Height);
        }

        if (visual.Kind == WeaponAttackVisualKind.Ballistic
            && visual.ResolveBallisticProfile() is { } ballistic)
        {
            return new BallisticRoundControl(
                visual, ballistic, ResourcesLocator, MapCanvas.Width, MapCanvas.Height);
        }

        if (visual.Kind == WeaponAttackVisualKind.Missile
            && visual.ResolveMissileProfile() is { } missile)
        {
            return new MissileSalvoControl(
                visual, missile, MapCanvas.ParticleLayer, ResourcesLocator,
                MapCanvas.Width, MapCanvas.Height);
        }

        if (visual.Kind == WeaponAttackVisualKind.Flamer
            && visual.ResolveFlamerProfile() is { } flamer)
        {
            return new FlamerJetControl(
                visual, flamer, MapCanvas.ParticleLayer, ResourcesLocator,
                MapCanvas.Width, MapCanvas.Height);
        }

        return new WeaponAttackEffectControl(visual, ResourcesLocator, MapCanvas.Width, MapCanvas.Height);
    }

    private void ReleaseParticleScene(IWeaponAttackEffect effect)
    {
        _activeParticleEffects.Remove(effect);
        if (_activeParticleEffects.Count == 0)
        {
            MapCanvas.ParticleLayer.Scene = null;
        }
    }

    private void ClearWeaponAttackEffects()
    {
        foreach (var effect in _weaponAttackEffects.ToList())
        {
            effect.Dispose();
        }

        _weaponAttackEffects.Clear();
        _activeParticleEffects.Clear();
        MapCanvas.ParticleLayer.Scene = null;
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        // The declarations these overlays mark may still be pending if the view was detached mid-phase.
        UpdateMovementPath();
        UpdateWeaponAttackIndicators();
        UpdatePhysicalAttackIndicators();
        SubscribeToViewModel();
        SubscribeToWeaponAttackVisuals();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        // The badges and attack effects animate, and Presto only pauses the animations of a detached
        // control by default, which keeps them alive against a visual tree that is gone.
        UnsubscribeFromViewModel();
        DisposePhysicalAttackIndicators();
        DisposeMovementPathIndicators();
        DisposeWeaponAttackIndicators();
        _weaponAttackVisualSubscription?.Dispose();
        _weaponAttackVisualSubscription = null;
        ClearWeaponAttackEffects();
        base.OnDetachedFromVisualTree(e);
    }
}
