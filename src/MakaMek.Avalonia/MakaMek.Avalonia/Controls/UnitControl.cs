using System;
using System.Collections.Generic;
using System.Linq;
using System.Reactive.Linq;
using System.Threading;
using System.Threading.Tasks;
using AsyncAwaitBestPractices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Media.Immutable;
using Microsoft.Extensions.Logging;
using MonacoLabs.Presto;
using Sanet.MakaMek.Assets.Models.Units;
using Sanet.MakaMek.Avalonia.Controls.Services;
using Sanet.MakaMek.Avalonia.Converters;
using Sanet.MakaMek.Avalonia.Services;
using Sanet.MakaMek.Avalonia.Utils;
using Sanet.MakaMek.Core.Data.Game.Commands.Client;
using Sanet.MakaMek.Core.Data.Game.Mechanics.PhysicalAttacks;
using Sanet.MakaMek.Core.Events;
using Sanet.MakaMek.Core.Models.Units;
using Sanet.MakaMek.Core.Models.Units.Mechs;
using Sanet.MakaMek.Map.Models;
using Sanet.MakaMek.Presentation.Models.Assets;
using Sanet.MakaMek.Presentation.Models.Combat;
using Sanet.MakaMek.Presentation.Models.Movement;
using Sanet.MakaMek.Presentation.UiStates;
using Sanet.MakaMek.Presentation.ViewModels;
using Sanet.MakaMek.Presentation.ViewModels.Wrappers;
using Sanet.MakaMek.Services;
using AvaloniaAnimation = Avalonia.Animation.Animation;
using Timer = MonacoLabs.Presto.Timer;

namespace Sanet.MakaMek.Avalonia.Controls;

public class UnitControl : Grid, IDisposable
{
    private readonly Image _unitImage;
    private readonly IImageService<Bitmap> _imageService;
    private readonly BattleMapViewModel _viewModel;
    private readonly IUnit _unit;
    private readonly IDisposable _subscription;
    private readonly IDisposable? _moveSubscription;
    private readonly IDisposable? _interruptionSubscription;
    private readonly IUnitSpriteService<UnitSpriteSet>? _spriteService;
    private readonly ILogger _logger;
    private readonly ControlScope _playbackScope;
    private readonly Queue<MoveUnitCommand> _pendingMoves = new();
    private readonly ImageBrush _tintMaskBrush = new();
    private Bitmap? _staticUnitImage;
    private Bitmap? _proneUnitImage;
    private UnitSpriteSet? _spriteSet;
    private UnitSpriteSet? _maskedSpriteSet;
    private UnitPartMaskComposition? _damagedProne;
    private int _proneDamageArmor = -1;
    private int _proneDamageStructure = -1;
    private int _proneDamageSignature = -1;
    private int _proneDamageDestroyedLocations = -1;
    private int _damageSignature = -1;
    private int _damageArmor = -1;
    private int _damageStructure = -1;
    private int _damageDestroyedLocations = -1;
    private MovementPlaybackTimeline? _activeTimeline;
    private Timer? _playbackTimer;
    private PlaybackPoint? _displayPosition;
    private double? _displayFacingDegrees;
    private bool _isPlaying;
    private bool _disposed;
    private readonly Image _damageOverlay;
    private readonly Border _tintBorder;
    private readonly StackPanel _actionButtons;
    private readonly StackPanel _healthBars;
    private readonly ProgressBar _armorBar;
    private readonly ProgressBar _structureBar;
    private readonly ProgressBar _heatBar;
    private readonly StackPanel _eventsPanel;
    private readonly StackPanel _statusPanel;
    private readonly Border _proneIndicator;
    private readonly Border _immobileIndicator;
    private readonly TimeSpan _eventDisplayDuration = TimeSpan.FromSeconds(5);
    private readonly List<PathSegmentControl> _unitMovementPathSegments = [];
    private bool _unitMovementPathHasDeclaredAttack;

    // The hexagonal outline that marks the selected unit, and the motion that plays it.
    private readonly SelectionHex _selectionHex;

    private readonly IAvaloniaResourcesLocator _resourcesLocator;

    // Get the contrasting foreground converter from resources
    private readonly ContrastingForegroundConverter? _contrastingForegroundConverter;

    public UnitControl(IUnit unit, IImageService<Bitmap> imageService, BattleMapViewModel viewModel,
        IUnitSpriteService<UnitSpriteSet>? spriteService,
        IAvaloniaResourcesLocator resourcesLocator,
        ILogger logger)
    {
        _unit = unit;
        _imageService = imageService;
        _viewModel = viewModel;
        _spriteService = spriteService;
        _resourcesLocator = resourcesLocator;
        _logger = logger;

        // Every playback timer lives in this scope, so it stops when the control leaves the tree.
        _playbackScope = PrestoAvalonia.CreateScope(this);

        _contrastingForegroundConverter = _resourcesLocator
            .TryFindResource("ContrastingForegroundConverter") as ContrastingForegroundConverter;

        IsHitTestVisible = false;
        Width = HexCoordinatesPixelExtensions.HexWidth;
        Height = HexCoordinatesPixelExtensions.HexHeight;

        _unitImage = new Image
        {
            Width = Width * 0.84,
            Height = Height * 0.84,
            Stretch = Stretch.Fill,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        };

        _tintBorder = new Border
        {
            Width = _unitImage.Width,
            Height = _unitImage.Height,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            Background = new SolidColorBrush(Colors.White),
            Opacity = 0.7
        };

        _damageOverlay = new Image
        {
            Width = _unitImage.Width,
            Height = _unitImage.Height,
            Stretch = Stretch.Fill,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            IsHitTestVisible = false
        };

        _actionButtons = new StackPanel
        {
            Orientation = Orientation.Vertical,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            IsVisible = false,
            IsHitTestVisible = false,
            Spacing = 4,
            Margin = new Thickness(4)
        };

        // Create a health bars panel
        _healthBars = new StackPanel
        {
            Orientation = Orientation.Vertical,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            IsVisible = true,
            IsHitTestVisible = false,
            Spacing = 2,
            Margin = new Thickness(4),
            Width = Width * 0.8
        };

        // Create an events panel for damage labels
        _eventsPanel = new StackPanel
        {
            Orientation = Orientation.Vertical,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            IsVisible = true,
            IsHitTestVisible = false,
            Spacing = 4,
            Margin = new Thickness(4)
        };

        // Get colors from resources with fallbacks
        var armorBrush = _resourcesLocator.TryFindResource("MechArmorBrush") as SolidColorBrush
                         ?? new SolidColorBrush(Colors.LightBlue);
        var structureBrush = _resourcesLocator.TryFindResource("MechStructureBrush") as SolidColorBrush
                             ?? new SolidColorBrush(Colors.Orange);
        var backgroundBrush = new SolidColorBrush(Color.FromArgb(128, 0, 0, 0));
        var heatBrush = _resourcesLocator.TryFindResource("HeatBrush") as SolidColorBrush
                       ?? new SolidColorBrush(Colors.Red);

        // Create an armor bar
        _armorBar = new ProgressBar
        {
            Foreground = armorBrush,
            Background = backgroundBrush,
            Height = 6,
            MinWidth = 0,
            Width = Width * 0.8,
            CornerRadius = new CornerRadius(3),
            Minimum = 0,
            Maximum = 1,
            Value = 1
        };

        // Create a structure bar
        _structureBar = new ProgressBar
        {
            Foreground = structureBrush,
            Background = backgroundBrush,
            Height = 6,
            MinWidth = 0,
            Width = Width * 0.8,
            CornerRadius = new CornerRadius(3),
            Minimum = 0,
            Maximum = 1,
            Value = 1
        };

        // Create a heat level bar (vertical)
        _heatBar = new ProgressBar
        {
            Foreground = heatBrush,
            Background = backgroundBrush,
            Width = 6,
            MinHeight = 0,
            Height = Height * 0.8,
            Orientation = Orientation.Vertical,
            CornerRadius = new CornerRadius(3),
            Minimum = 0,
            Maximum = MaxHeatLevel,
            Value = 0,
        };

        // Add bars to the panel
        _healthBars.Children.Add(_armorBar);
        _healthBars.Children.Add(_structureBar);

        var color = _unit.Owner != null
            ? Color.Parse(_unit.Owner.Tint)
            : Colors.Yellow;

        // The selection outline marks the unit and owns the motion that plays it.
        _selectionHex = new SelectionHex(
            new SolidColorBrush(color),
            _resourcesLocator.TryFindResource("TargetingBrush") as IBrush
            ?? new SolidColorBrush(Colors.IndianRed));

        // Create torso direction indicator
        var torsoArrow = new Path
        {
            Data = new StreamGeometry(),
            Stroke = new SolidColorBrush(Colors.Black),
            StrokeThickness = 1,
            Fill = new SolidColorBrush(color),
            Opacity = 0.8,
            IsVisible = false,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            Width = Width * 0.2,
            Height = Height * 0.2
        };

        // Create arrow geometry using the same style as PathSegmentControl
        var arrowSize = torsoArrow.Width;
        using (var context = ((StreamGeometry)torsoArrow.Data).Open())
        {
            var arrowEndPoint = new Point(arrowSize * 0.5, -arrowSize);
            var leftPoint = new Point(0, 0);
            var rightPoint = new Point(arrowSize, 0);

            context.BeginFigure(arrowEndPoint);
            context.LineTo(leftPoint);
            context.LineTo(rightPoint);
            context.LineTo(arrowEndPoint);
            context.EndFigure(true);
            context.SetFillRule(FillRule.NonZero);
        }

        // Create a destroyed indicator (cross)
        var destroyedCross = new Path
        {
            Data = new StreamGeometry(),
            Stroke = new SolidColorBrush(color),
            StrokeThickness = 4,
            Opacity = 0.8,
            IsVisible = false,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            Width = Width * 0.3,
            Height = Height * 0.3
        };

        // Draw cross-geometry
        var crossSize = destroyedCross.Width;
        using (var context = ((StreamGeometry)destroyedCross.Data).Open())
        {
            // Diagonal line 1
            context.BeginFigure(new Point(0, 0));
            context.LineTo(new Point(crossSize, crossSize));
            // Diagonal line 2
            context.BeginFigure(new Point(crossSize, 0));
            context.LineTo(new Point(0, crossSize));
        }

        // Create status indicators panel
        _statusPanel = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Bottom,
            IsVisible = false,
            Margin = new Thickness(0, 0, 0, 5),
            Spacing = 2
        };

        // Create prone indicator (circular)
        _proneIndicator = CreateStatusIndicator("PR", color);

        // Create immobile indicator (circular)
        _immobileIndicator = CreateStatusIndicator("IM", color);

        // Add indicators to status panel
        _statusPanel.Children.Add(_proneIndicator);
        _statusPanel.Children.Add(_immobileIndicator);

        Children.Add(_selectionHex);
        Children.Add(_unitImage);
        Children.Add(_tintBorder);
        Children.Add(_damageOverlay);
        Children.Add(torsoArrow);
        Children.Add(destroyedCross);
        Children.Add(_statusPanel);

        // Create an observable that polls the unit's position and selection state
        _subscription = Observable
            .Interval(TimeSpan.FromMilliseconds(32)) // ~60fps
            .Select(_ => new UnitState
            {
                Position = _unit.Position,
                IsDeployed = _unit.IsDeployed,
                SelectedUnit = viewModel.SelectedUnit,
                SelectionKind = UnitSelectionKindResolver.Resolve(_unit, viewModel.SelectedUnit, viewModel.CurrentState),
                Actions = viewModel.AvailableActions,
                IsWeaponsPhase = viewModel.CurrentState is WeaponsAttackState,
                TorsoDirection = (_unit as Mech)?.TorsoDirection,
                TotalMaxArmor = _unit.TotalMaxArmor,
                TotalCurrentArmor = _unit.TotalCurrentArmor,
                TotalMaxStructure = _unit.TotalMaxStructure,
                TotalCurrentStructure = _unit.TotalCurrentStructure,
                Status = _unit.Status,
                Events = _unit.Notifications,
                CurrentHeat = _unit.CurrentHeat,
                MovementTaken = _unit.MovementTaken,
                HasDeclaredMovementAttack = _unit.DeclaredPhysicalAttack.IsMovementAttack(),
                AnimateMovementDots = viewModel.ShouldAnimateMovementDots(_unit),
                DestroyedPartSignature = GetDestroyedPartSignature(),
                DestroyedLocationSignature = GetDestroyedLocationSignature()
            })
            .DistinctUntilChanged()
            .ObserveOn(SynchronizationContext.Current) // Ensure events are processed on the UI thread
            .Subscribe(state =>
            {
                // Phase 1: Update state-based visuals (independent of positioning)
                UpdateDestroyedState(destroyedCross);
                ApplyDamageVisuals(
                    state.DestroyedPartSignature,
                    state.TotalCurrentArmor,
                    state.TotalCurrentStructure,
                    state.DestroyedLocationSignature);
                if (!_isPlaying || _unit.ShouldKeepAuthoritativeStill())
                {
                    // A prone or destroyed unit swaps the static image for the shipped standalone
                    // prone image. Destruction also overrides a running playback so no Walk/Run
                    // frame survives it. The poll only fires on state changes, so this is not a
                    // per-frame assignment.
                    ShowAuthoritativeVisual();
                }

                if (state.Position == null) return; // unit is not deployed, no need to display

                UpdateStatusIndicators();
                _selectionHex.Update(state.SelectionKind);
                UpdateRotation(state);

                // Phase 2: Process events (modifies _eventsPanel.Children before positioning)
                ProcessEvents(state.Events);

                // Phase 3: Position all UI elements (depends on final _eventsPanel.Children.Count)
                Render();

                // Phase 4: Update values and content (depends on elements being positioned)
                UpdateActionButtons(state.Actions);
                UpdateHealthBars(state.TotalCurrentArmor, state.TotalMaxArmor, state.TotalCurrentStructure,
                    state.TotalMaxStructure);
                UpdateHeatBar(state.CurrentHeat);
                UpdateMovementPathDisplay(state);
                UpdateTorsoArrow(state, torsoArrow);
            });

        // Movement commands arrive on the UI dispatcher from the view model. They never write unit
        // state: the model already holds the destination, and this control only replays the path.
        _moveSubscription = viewModel.UnitMoveCommands
            .Where(command => command.UnitId == _unit.Id)
            .Subscribe(OnMoveCommand);

        _interruptionSubscription = viewModel.UnitPlaybackInterruptions
            .Where(interruption => interruption.IsResetAll || interruption.UnitId == _unit.Id)
            .Subscribe(_ => CancelPlayback());

        // Initial update
        Render();
        UpdateImage().SafeFireAndForget();
        UpdateHealthBars(_unit.TotalCurrentArmor, _unit.TotalMaxArmor, _unit.TotalCurrentStructure,
            _unit.TotalMaxStructure);
        UpdateHeatBar(_unit.CurrentHeat);
    }

    private static readonly IReadOnlyDictionary<string, UnitPartMaskCell> EmptyPartRects =
        new Dictionary<string, UnitPartMaskCell>();

    private const double MaxHeatLevel = 30;

    private void UpdateHealthBars(int currentArmor, int maxArmor, int currentStructure, int maxStructure)
    {
        // Update armor bar
        _armorBar.Maximum = maxArmor;
        _armorBar.Value = currentArmor;

        // Update structure bar
        _structureBar.Maximum = maxStructure;
        _structureBar.Value = currentStructure;
    }

    private void UpdateHeatBar(int currentHeat)
    {
        _heatBar.Value = currentHeat;
        _heatBar.IsVisible = currentHeat > 0 && !_unit.IsDestroyed;
    }

    private void UpdateActionButtons(IEnumerable<StateAction> actions)
    {
        _actionButtons.Children.Clear();
        _actionButtons.IsVisible = false;

        // On mobile, action buttons are rendered in a fixed overlay in BattleMapView
        if (_viewModel.AreActionsMenuOffMap) return;

        var activeUnit = _viewModel.CurrentState is WeaponsAttackState state
            ? state.Attacker
            : _viewModel.SelectedUnit;

        if (activeUnit != _unit) return;

        foreach (var action in actions)
        {
            if (!action.IsVisible) continue;

            var button = new Button
            {
                HorizontalAlignment = HorizontalAlignment.Stretch,
                Content = action.Label,
                IsEnabled = action.IsEnabled
            };
            button.Classes.Add("actionButtonText");
            if (action.DisabledReason is { } disabledReason)
                ToolTip.SetTip(button, disabledReason);

            button.Click += (_, _) =>
            {
                action.OnExecute();
                _actionButtons.IsVisible = false;
            };

            _actionButtons.Children.Add(button);
            _actionButtons.IsVisible = true;
        }
    }

    private void Render()
    {
        IsVisible = _unit.IsDeployed;

        // While a command is playing back, the display position wins. The model already holds the
        // destination, and the poll must not snap the control there before the animation finishes.
        if (_displayPosition is { } display)
        {
            PositionAttachedElements(display.X, display.Y);
            return;
        }

        if (_unit.Position == null) return;
        var hexPosition = _unit.Position;
        PositionAttachedElements(hexPosition.Coordinates.H, hexPosition.Coordinates.V);
    }

    private void PositionAttachedElements(double leftPos, double topPos)
    {
        SetValue(Canvas.LeftProperty, leftPos);
        SetValue(Canvas.TopProperty, topPos);

        // Update buttons position to follow the unit
        if (_actionButtons.Parent == null && Parent is Canvas canvas)
        {
            canvas.Children.Add(_actionButtons);
        }

        Canvas.SetLeft(_actionButtons, leftPos);
        Canvas.SetTop(_actionButtons, topPos + Height);

        // Update health bars position to follow the unit
        if (_healthBars.Parent == null && Parent is Canvas canvas2)
        {
            canvas2.Children.Add(_healthBars);
            canvas2.Children.Add(_heatBar);
        }

        Canvas.SetLeft(_healthBars, leftPos);
        Canvas.SetTop(_healthBars, topPos - 15); // Position above the unit
        Canvas.SetLeft(_heatBar, leftPos);
        Canvas.SetTop(_heatBar, topPos);

        // Update events panel position to follow the unit
        if (_eventsPanel.Parent == null && Parent is Canvas canvas3)
        {
            canvas3.Children.Add(_eventsPanel);
        }

        Canvas.SetLeft(_eventsPanel, leftPos);
        Canvas.SetTop(_eventsPanel, topPos - 40 - _eventsPanel.Children.Count * 10);

        if (Parent is not Canvas canvas4) return;
        if (_actionButtons.ZIndex < canvas4.Children.Count)
            _actionButtons.ZIndex = canvas4.Children.Count;
    }

    /// <summary>
    /// Processes events from the unit and creates UI elements to display them
    /// </summary>
    /// <param name="events">The events to process</param>
    private void ProcessEvents(IReadOnlyCollection<UiEvent> events)
    {
        if (events.Count == 0) return;

        // Process all events in the queue
        while (_unit.DequeueNotification() is { } uiEvent)
        {
            var template = _viewModel.LocalizationService.GetString($"Events_Unit_{uiEvent.Type}");
            var damageText = string.Format(template, uiEvent.Parameters);
            CreateDamageLabel(damageText, GetEventLabelBackground(uiEvent.Type));
        }
    }

    private IBrush GetEventLabelBackground(UiEventType uiEventType)
    {
        return uiEventType switch
        {
            UiEventType.ArmorDamage => _resourcesLocator.TryFindResource("MechArmorBrush") as SolidColorBrush
                                       ?? new SolidColorBrush(Colors.LightBlue),
            UiEventType.StructureDamage =>
                _resourcesLocator.TryFindResource("MechStructureBrush") as SolidColorBrush
                ?? new SolidColorBrush(Colors.Orange),
            _ => _resourcesLocator.TryFindResource("DestroyedBrush") as SolidColorBrush
                 ?? new SolidColorBrush(Colors.Red)
        };
    }

    /// <summary>
    /// Creates a damage label with animation
    /// </summary>
    /// <param name="damageText">The damage text to display</param>
    /// <param name="background">Label background depends on the event type</param>
    private void CreateDamageLabel(string damageText, IBrush background)
    {
        // Create a border with text
        var textBlock = new TextBlock
        {
            Text = damageText,
            Foreground = new ImmutableSolidColorBrush(Colors.White),
            FontWeight = FontWeight.Bold,
            Background = background,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        };

        // Add to the events panel
        _eventsPanel.Children.Add(textBlock);

        // Start animation
        AnimateDamageLabel(textBlock).SafeFireAndForget();
    }

    /// <summary>
    /// Animates a damage label using keyframe animation and removes it when done
    /// </summary>
    /// <param name="label">The label to animate</param>
    private async Task AnimateDamageLabel(TextBlock label)
    {
        // Get the animation from resources
        if (_resourcesLocator.TryFindResource("DamageLabelAnimation") is AvaloniaAnimation animation)
        {
            // Start the animation and await its completion
            await animation.RunAsync(label);
        }
        else
        {
            // Fallback in case the animation resource isn't found
            await Task.Delay(_eventDisplayDuration);
        }

        // Remove the label from the panel
        _eventsPanel.Children.Remove(label);
    }

    private async Task UpdateImage()
    {
        var model = _unit.Model.ToUpperInvariant();
        var image = await _imageService.GetImage("units/mechs", model);
        if (_disposed) return;

        if (_spriteService != null)
        {
            _spriteSet = await _spriteService.GetSpriteSet(model);
            if (_disposed) return;
            // A unit can be damaged before its visuals finish loading; force the next poll to apply
            // the current damage state against the freshly decoded mask atlas.
            _maskedSpriteSet = null;
            _damageSignature = -1;
            _damageArmor = -1;
            _damageStructure = -1;
            _damageDestroyedLocations = -1;
            DisposeDamagedProne();
        }

        _staticUnitImage = image;
        _proneUnitImage = _spriteSet?.ProneImage ?? await _imageService.GetUnitProneImage(model);
        if (_disposed) return;

        if (_spriteSet is null || _spriteSet.Atlas is null)
        {
            // v1 units keep the historical 84% frame; a mask-only package sizes its static art 1:1.
            _unitImage.Stretch = Stretch.Fill;
            _unitImage.Width = Width * 0.84;
            _unitImage.Height = Height * 0.84;
            _tintBorder.Width = _unitImage.Width;
            _tintBorder.Height = _unitImage.Height;
            _damageOverlay.Width = _unitImage.Width;
            _damageOverlay.Height = _unitImage.Height;
        }

        ApplyDamageVisuals(
            GetDestroyedPartSignature(),
            _unit.TotalCurrentArmor,
            _unit.TotalCurrentStructure,
            GetDestroyedLocationSignature());

        // The prone still is independent of unit.png: a failed static decode must not suppress it.
        // ShowStaticImage() clears the slot on a null static bitmap, so the call is safe either way.
        if (!_isPlaying)
        {
            ShowAuthoritativeVisual();
        }

        // The sprite set decides whether the prone row replaces the PR marker; apply that as soon
        // as the decode finishes, not on the next unit-state change.
        UpdateStatusIndicators();

        // Apply player's tint color if available
        if (_unit.Owner == null) return;
        var color = Color.Parse(_unit.Owner.Tint);
        _tintBorder.Background = new SolidColorBrush(color);
    }

    /// <summary>
    /// Rebuilds the sprite set when the set of destroyed limbs changes. The masked atlas is built
    /// once per damage signature and cached by the sprite service, so this runs on destruction events,
    /// never per frame.
    /// </summary>
    private IReadOnlyDictionary<string, int>? MaskPalette => _spriteSet?.MaskPalette;

    private int GetDestroyedPartSignature()
    {
        var palette = MaskPalette;
        return palette is null ? 0 : DestroyedPartMaskResolver.GetSignature(_unit, palette);
    }

    private int GetDestroyedLocationSignature()
    {
        if (_unit.Parts is not { } parts) return 0;

        var signature = 0;
        foreach (var (location, part) in parts)
        {
            if (part.IsDestroyed)
            {
                signature |= 1 << (int)location;
            }
        }

        return signature;
    }

    private void ApplyDamageVisuals(
        int destroyedPartSignature,
        int totalArmor,
        int totalStructure,
        int destroyedLocations)
    {
        var changed = false;
        if (totalArmor != _damageArmor ||
            totalStructure != _damageStructure ||
            destroyedLocations != _damageDestroyedLocations)
        {
            _damageArmor = totalArmor;
            _damageStructure = totalStructure;
            _damageDestroyedLocations = destroyedLocations;
            changed = true;
        }

        var palette = MaskPalette;
        if (palette is not null && destroyedPartSignature != _damageSignature)
        {
            _maskedSpriteSet = null;

            // Resolve once: the signature and the hidden ids must describe the same unit state.
            var state = DestroyedPartMaskResolver.Resolve(_unit, palette);
            _damageSignature = state.Signature;

            if (state.HasHiddenParts && _spriteService is not null)
            {
                _maskedSpriteSet = _spriteService.GetMaskedSpriteSet(
                    _spriteSet!.Model, state.Signature, state.HiddenPartIds);
            }

            changed = true;
        }

        if (changed && !_isPlaying)
        {
            ShowAuthoritativeVisual();
        }
    }

    private UnitPartMaskComposition? ComposeDamagedProne()
    {
        var set = _spriteSet;
        var palette = MaskPalette;
        if (set?.ProneImage is null
            || set.PronePartMasks is not { } masks
            || palette is null)
        {
            return null;
        }

        try
        {
            var state = DestroyedPartMaskResolver.ResolveDamage(_unit, palette, UnitDamageView.Rear);
            if (!state.HasEffects)
            {
                return null;
            }

            var proneCell = masks.Sheet.Static;
            var maskRect = proneCell is not null
                ? new PixelRect(proneCell.X, proneCell.Y, proneCell.Width, proneCell.Height)
                : new PixelRect(0, 0, masks.Atlas.PixelSize.Width, masks.Atlas.PixelSize.Height);
            var imageRect = new PixelRect(
                0, 0, set.ProneImage.PixelSize.Width, set.ProneImage.PixelSize.Height);
            return UnitPartMaskComposer.ComposeDamaged(
                set.ProneImage,
                imageRect,
                masks.Atlas,
                maskRect,
                state.HiddenPartIds,
                state.DamageByPartId);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error composing damaged prone visual for unit '{Model}'", _unit.Model);
            return null;
        }
    }

    private void MarkProneDamageApplied()
    {
        _proneDamageArmor = _damageArmor;
        _proneDamageStructure = _damageStructure;
        _proneDamageSignature = _damageSignature;
        _proneDamageDestroyedLocations = _damageDestroyedLocations;
    }

    private void DisposeDamagedProne()
    {
        var composition = _damagedProne;
        _damagedProne = null;
        if (composition is not null)
        {
            if (ReferenceEquals(_unitImage.Source, composition.Image))
            {
                _unitImage.Source = null;
            }

            if (ReferenceEquals(_damageOverlay.Source, composition.Overlay))
            {
                _damageOverlay.Source = null;
            }

            if (ReferenceEquals(_tintMaskBrush.Source, composition.Image))
            {
                _tintMaskBrush.Source = null;
                _tintBorder.OpacityMask = null;
            }

            composition.Dispose();
        }

        _proneDamageArmor = -1;
        _proneDamageStructure = -1;
        _proneDamageSignature = -1;
        _proneDamageDestroyedLocations = -1;
    }

    /// <summary>
    /// Shows the still visual a package and the rules agree on: the standalone <c>unit-prone.png</c>
    /// (masked by destroyed-part data when shipped) when the unit is a prone or destroyed 'Mech,
    /// otherwise the static <c>unit.png</c>.
    /// </summary>
    private void ShowAuthoritativeVisual()
    {
        var set = _maskedSpriteSet ?? _spriteSet;
        var proneImage = set?.ProneImage ?? _proneUnitImage;
        if (proneImage is not null
            && UnitStaticVisualResolver.ShouldUseProneImage(_unit, hasProneImage: true))
        {
            var previous = _damagedProne;
            if (_proneDamageArmor != _damageArmor ||
                _proneDamageStructure != _damageStructure ||
                _proneDamageSignature != _damageSignature ||
                _proneDamageDestroyedLocations != _damageDestroyedLocations)
            {
                _damagedProne = ComposeDamagedProne();
                MarkProneDamageApplied();
            }

            ShowImage(_damagedProne?.Image ?? proneImage, _damagedProne?.Overlay);
            if (!ReferenceEquals(previous, _damagedProne))
            {
                previous?.Dispose();
            }

            return;
        }

        ShowStaticImage();
        DisposeDamagedProne();
    }

    /// <summary>
    /// Shows an image in the unit slot and uses the same bitmap as the owner-tint mask, so the tint
    /// follows the sprite frame instead of staying on the idle art.
    /// </summary>
    private void ShowImage(IImage image, Bitmap? damageOverlay = null)
    {
        _unitImage.Source = image;
        _damageOverlay.Source = damageOverlay;

        var set = _maskedSpriteSet ?? _spriteSet;
        if (set?.Atlas is not null && image is CroppedBitmap cropped)
        {
            // CroppedBitmap is not an IImageBrushSource, so the tint mask reads the same sub-rectangle
            // from the atlas the frame was cut from. Relative units avoid pixel/DIP mismatches across
            // platforms and display scales.
            var rect = cropped.SourceRect;
            var atlasSize = set.Atlas.PixelSize;
            _tintMaskBrush.Source = set.Atlas;
            _tintMaskBrush.SourceRect = new RelativeRect(
                rect.X / (double)atlasSize.Width,
                rect.Y / (double)atlasSize.Height,
                rect.Width / (double)atlasSize.Width,
                rect.Height / (double)atlasSize.Height,
                RelativeUnit.Relative);
        }
        else
        {
            _tintMaskBrush.Source = (IImageBrushSource)image;
            _tintMaskBrush.SourceRect = new RelativeRect(0, 0, 1, 1, RelativeUnit.Relative);
        }

        _tintMaskBrush.Stretch = Stretch.Fill;
        _tintBorder.OpacityMask = _tintMaskBrush;

        // A unit with package visuals is drawn 1:1: the control box is sized to the bitmap so sprite
        // pixels equal board pixels and <c>distancePerCycle</c> can be compared with path distance directly.
        if (set is not null)
        {
            var width = image.Size.Width;
            var height = image.Size.Height;
            _unitImage.Stretch = Stretch.Fill;
            _unitImage.Width = width;
            _unitImage.Height = height;
            _tintBorder.Width = width;
            _tintBorder.Height = height;
            _damageOverlay.Width = width;
            _damageOverlay.Height = height;
        }
    }

    private void ShowStaticImage()
    {
        // The masked static art is the same unit.png with hidden limbs erased; a package without a
        // usable static mask cell keeps the pristine image.
        var image = _maskedSpriteSet?.StaticImage ?? _staticUnitImage;
        if (image != null)
        {
            ShowImage(image);
            return;
        }

        _unitImage.Source = null;
        _damageOverlay.Source = null;
        _tintMaskBrush.Source = null;
        _tintBorder.OpacityMask = null;
    }

    /// <summary>
    /// Queues a received movement command for this unit. Commands are replayed one after another so
    /// a chunk that continues after an interrupt (a fall, a bridge collapse) plays after the chunk
    /// that preceded it, each starting from its own path start.
    /// </summary>
    internal void OnMoveCommand(MoveUnitCommand command)
    {
        _pendingMoves.Enqueue(command);
        if (!_isPlaying)
        {
            StartNextPlayback();
        }
    }

    private void StartNextPlayback()
    {
        while (_pendingMoves.Count > 0)
        {
            var command = _pendingMoves.Dequeue();
            // A declared Charge or DFA is modelled as waiting in the approach hex, so its
            // playback must end there too rather than in the target hex.
            var playbackPath = MovementPlaybackPath.Resolve(
                command.MovementPath, command.MovementType, command.Declaration);
            var timeline = MovementPlaybackTimeline.Create(
                playbackPath, command.MovementType, _viewModel.UnitAnimationDuration);
            if (timeline is null) continue; // standing still or a no-op path: nothing to show

            StartPlayback(timeline);
            return;
        }
    }

    private void StartPlayback(MovementPlaybackTimeline timeline)
    {
        _activeTimeline = timeline;
        _isPlaying = true;

        // The model has already arrived; the presentation starts at the path start and follows the
        // same fixed-duration clock for position, facing and sprite frames.
        ApplyPlaybackSample(timeline.Sample(0));

        if (Presto.Defaults.ReducedMotion)
        {
            ApplyPlaybackSample(timeline.Sample(1));
            CompletePlayback();
            return;
        }

        // The configured playback length is the only phase-animation input; the game waits this
        // long at most, so a broken or cancelled animation can never block the next phase.
        _viewModel.NotifyPhaseAnimationStarted(
            TimeSpan.FromMilliseconds(timeline.DurationMilliseconds));

        _playbackTimer = _playbackScope.Execute(_ => Presto.CreateTimer(new TimerParams
        {
            Duration = timeline.DurationMilliseconds,
            Autoplay = true,
            OnUpdate = timer => ApplyPlaybackProgress(timer.Progress),
            OnComplete = _ => CompletePlayback()
        }));
    }

    private void ApplyPlaybackProgress(double progress)
    {
        if (_activeTimeline is null) return;
        ApplyPlaybackSample(_activeTimeline.Sample(progress));
    }

    private void ApplyPlaybackSample(MovementPlaybackSample sample)
    {
        _displayPosition = sample.Position;
        _displayFacingDegrees = sample.FacingDegrees;

        Render();
        RenderTransform = new RotateTransform(sample.FacingDegrees, 0, 0);
        UpdateSpriteFrame(sample);
    }

    private void UpdateSpriteFrame(MovementPlaybackSample sample)
    {
        // A living prone 'Mech and any destroyed unit never play Walk/Run, including turn-only
        // facing changes: keep the authoritative still (prone image when shipped, otherwise
        // unit.png) for the whole playback and let the control rotation carry the turn.
        if (_unit.ShouldKeepAuthoritativeStill())
        {
            ShowAuthoritativeVisual();
            return;
        }

        var spriteSet = _maskedSpriteSet ?? _spriteSet;
        if (spriteSet is null) return;

        var clipName = sample.Clip switch
        {
            MovementPlaybackClip.Walk => "Walk",
            MovementPlaybackClip.Run => "Run",
            _ => null
        };

        if (clipName is null || !spriteSet.Clips.TryGetValue(clipName, out var clip))
        {
            // Jump, prone or a package without this clip: translate with the authoritative still
            // (the standalone prone image when the unit is prone and the package ships one).
            ShowAuthoritativeVisual();
            return;
        }

        var frameIndex = MovementPlaybackTimeline.ResolveFrameIndex(
            sample.SignedDistance, clip.DistancePerCycle, clip.Frames.Count);
        ShowImage(clip.Frames[frameIndex]);
    }

    private void CompletePlayback()
    {
        _playbackTimer = null;
        _activeTimeline = null;
        _isPlaying = false;
        RestoreAuthoritativeVisuals();

        if (_pendingMoves.Count > 0)
        {
            StartNextPlayback();
        }
    }

    /// <summary>
    /// Stops the active playback and drops anything queued: the model has moved in a way the
    /// animation cannot represent (displaced, fell, stood up, was destroyed, or the game changed).
    /// </summary>
    private void CancelPlayback()
    {
        _pendingMoves.Clear();

        var timer = _playbackTimer;
        _playbackTimer = null;
        timer?.Cancel();

        _activeTimeline = null;
        _isPlaying = false;
        RestoreAuthoritativeVisuals();
    }

    /// <summary>
    /// Returns the control to the authoritative model state after a playback: position, facing,
    /// static image and the sprite-frame fallback. Never writes display state back to the unit.
    /// </summary>
    private void RestoreAuthoritativeVisuals()
    {
        _displayPosition = null;
        _displayFacingDegrees = null;

        ShowAuthoritativeVisual();
        Render();

        var facing = (_unit as Mech)?.TorsoDirection
                     ?? _unit.Position?.Facing
                     ?? HexDirection.Top;
        RenderTransform = new RotateTransform((int)facing * 60, 0, 0);
    }

    public bool HandleInteraction(Point position)
    {
        // The action buttons lag the game by up to one poll; never execute one while the
        // presentation is catching up with a phase the player cannot see yet.
        if (_viewModel.IsPresentationCatchingUp) return false;
        if (!_actionButtons.IsVisible)
            return false;

        // Find which button was clicked based on position
        var clickedButton = _actionButtons.Children
            .OfType<Button>()
            .FirstOrDefault(b => b.Bounds.Contains(position));

        if (clickedButton is not { IsEnabled: true, IsVisible: true }) return false;
        // Trigger the button's Click event
        clickedButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        return true;
    }

    /// <summary>The unit this control follows. Used to reconcile controls by id across renders.</summary>
    public Guid UnitId => _unit.Id;

    /// <summary>
    /// The sprite geometry an attack effect needs, or <c>null</c> when the unit is not deployed.
    /// A v1 unit still returns its hex and an empty rect map; the caller decides whether the
    /// attacker metadata is sufficient for an effect.
    /// </summary>
    internal UnitAttackGeometry? GetAttackGeometry()
    {
        if (_unit.Position is not { } position) return null;

        var usesProneVisual = UnitStaticVisualResolver.ShouldUseProneImage(
            _unit, hasProneImage: _spriteSet?.ProneImage is not null || _proneUnitImage is not null);
        var sheet = usesProneVisual
            ? _spriteSet?.PronePartMasks?.Sheet
            : _spriteSet?.PartMasks?.Sheet;
        var facingDegrees = _displayFacingDegrees
                            ?? (_unit is Mech { TorsoDirection: { } torsoDirection }
                                ? (int)torsoDirection * 60
                                : (int)position.Facing * 60);

        return new UnitAttackGeometry(
            position.Coordinates,
            sheet?.CellWidth ?? 0,
            sheet?.CellHeight ?? 0,
            sheet?.Rects ?? EmptyPartRects,
            facingDegrees);
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        if (_unit.MovementTaken is { TotalCost: > 0 } path)
        {
            ShowMovementPath(
                path,
                _unit.DeclaredPhysicalAttack.IsMovementAttack(),
                _viewModel.ShouldAnimateMovementDots(_unit));
        }
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        HideMovementPath();
        base.OnDetachedFromVisualTree(e);
    }

    /// <summary>
    /// Removes the panels this control appended to its parent canvas. They are siblings of
    /// the control, not children, so removing the control alone would orphan them.
    /// </summary>
    public void DetachFromParent()
    {
        HideMovementPath();

        RemoveFromParent(_actionButtons);
        RemoveFromParent(_healthBars);
        RemoveFromParent(_heatBar);
        RemoveFromParent(_eventsPanel);
    }

    private static void RemoveFromParent(Control control)
    {
        if (control.Parent is Canvas canvas)
            canvas.Children.Remove(control);
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;

        CancelPlayback();
        DetachFromParent();
        DisposeDamagedProne();
        _unitImage.Source = null;
        _damageOverlay.Source = null;
        _tintMaskBrush.Source = null;
        _tintBorder.OpacityMask = null;
        _subscription.Dispose();
        _moveSubscription?.Dispose();
        _interruptionSubscription?.Dispose();
        _selectionHex.Dispose();
        _playbackScope.Revert();
    }

    public StackPanel ActionButtons => _actionButtons;

    private Border CreateStatusIndicator(string label, Color color)
    {
        return new Border
        {
            Width = 24,
            Height = 24,
            Background = new SolidColorBrush(color),
            CornerRadius = new CornerRadius(12), // Make it circular
            IsVisible = false,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            Child = new TextBlock
            {
                Text = label.ToUpperInvariant(),
                Foreground = _contrastingForegroundConverter != null
                    ? _contrastingForegroundConverter.Convert(_unit.Owner?.Tint, typeof(IBrush), null, null) as
                        IBrush
                    : new SolidColorBrush(Colors.White),
                FontWeight = FontWeight.Bold,
                FontSize = 12,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            }
        };
    }

    private void ShowMovementPath(MovementPath path, bool hasDeclaredMovementAttack, bool animateDots)
    {
        // Rebuild only when the overlay shape or its declared-attack styling changes. The path
        // itself already drives an update through UnitState; a declaration that arrives without
        // changing the path must still refresh the target-entry styling, and a motion-only change
        // toggles the retained segments instead of restarting their geometry.
        if (_unitMovementPathSegments.Count == path.Segments.Count
            && _unitMovementPathHasDeclaredAttack == hasDeclaredMovementAttack)
        {
            foreach (var segment in _unitMovementPathSegments)
                segment.SetAnimated(animateDots);
            return; // Path and declaration unchanged
        }

        HideMovementPath(); // Clear stale segments

        if (Parent is not Canvas canvas) return;

        var color = _unit.Owner != null
            ? Color.Parse(_unit.Owner.Tint)
            : Colors.Yellow;

        // The full MovementTaken path shows the committed intent and every MP spent. For a
        // declared Charge or DFA, the segments from the last translation onward are the
        // target-entry stretch: the unit waits in the approach hex until the attack resolves,
        // so they are drawn in a distinct "pending attack entry" style instead of implying the
        // unit already stands in the target hex.
        var lastTranslationIndex = path.GetLastTranslationIndex();

        var zIndex = 0;
        for (var index = 0; index < path.Segments.Count; index++)
        {
            var isPendingAttackEntry = hasDeclaredMovementAttack
                                       && lastTranslationIndex >= 0
                                       && index >= lastTranslationIndex;
            var segmentViewModel = new PathSegmentViewModel(
                path.Segments[index], isPendingAttackEntry);
            var segmentControl = new PathSegmentControl(segmentViewModel, color, animateDots);
            _unitMovementPathSegments.Add(segmentControl);
            canvas.Children.Add(segmentControl);
            // Ensure path segments appear below the unit
            zIndex = segmentControl.ZIndex;
        }

        _unitMovementPathHasDeclaredAttack = hasDeclaredMovementAttack;
        ZIndex = zIndex + 1;
    }

    private void HideMovementPath()
    {
        if (_unitMovementPathSegments.Count == 0) return;

        foreach (var pathSegment in _unitMovementPathSegments)
        {
            if (pathSegment.Parent is Canvas canvas)
            {
                canvas.Children.Remove(pathSegment);
            }
            pathSegment.Dispose();
        }

        _unitMovementPathSegments.Clear();
        _unitMovementPathHasDeclaredAttack = false;
    }

    private void UpdateDestroyedState(Path destroyedCross)
    {
        destroyedCross.IsVisible = _unit.IsOutOfCommission;
        _healthBars.IsVisible = !_unit.IsDestroyed;
    }

    private void UpdateStatusIndicators()
    {
        if (_unit is Mech mech)
        {
            var isProne = mech is { IsProne: true, IsDestroyed: false };
            var isImmobile = mech is { IsImmobile: true, IsDestroyed: false };
            // The standalone prone image carries the prone read; the marker is the fallback for a
            // package that has no such image (and stays visible for it).
            var hasProneArt = _proneUnitImage is not null || _spriteSet?.ProneImage is not null;

            _proneIndicator.IsVisible = isProne && !hasProneArt;
            _immobileIndicator.IsVisible = isImmobile;
            _statusPanel.IsVisible = _proneIndicator.IsVisible || isImmobile;
        }
        else
        {
            _proneIndicator.IsVisible = false;
            _immobileIndicator.IsVisible = false;
            _statusPanel.IsVisible = false;
        }
    }

    private void UpdateRotation(UnitState state)
    {
        // Playback owns the body facing while it runs: the path, not the torso, decides where the
        // sprite points. The model-facing value is restored when the playback ends.
        if (_displayFacingDegrees is { } displayFacing)
        {
            RenderTransform = new RotateTransform(displayFacing, 0, 0);
            return;
        }

        var isMech = _unit is Mech;
        var torsoFacing = isMech && state.TorsoDirection.HasValue
            ? (int)state.TorsoDirection.Value
            : (int)state.Position!.Facing;

        // Rotate the entire control to show a torso/unit direction
        RenderTransform = new RotateTransform(torsoFacing * 60, 0, 0);
    }

    private void UpdateMovementPathDisplay(UnitState state)
    {
        // Show movement path when MovementTaken has cost
        if (state.MovementTaken is { TotalCost: > 0 })
        {
            ShowMovementPath(state.MovementTaken, state.HasDeclaredMovementAttack, state.AnimateMovementDots);
        }
        else
        {
            HideMovementPath();
        }
    }

    private void UpdateTorsoArrow(UnitState state, Path torsoArrow)
    {
        if (_unit is not Mech mech)
        {
            torsoArrow.IsVisible = false;
            return;
        }

        torsoArrow.IsVisible = state.IsWeaponsPhase
                               && !_unit.IsDestroyed
                               && state is { TorsoDirection: not null, Position: not null };

        if (!torsoArrow.IsVisible)
            return;

        // Calculate torso arrow rotation
        var torsoFacing = state.TorsoDirection.HasValue
            ? (int)state.TorsoDirection.Value
            : (int)state.Position!.Facing;
        var unitFacing = (int)state.Position!.Facing;

        // Since control is rotated to a torso direction, we need the opposite delta
        var deltaAngle = (unitFacing - torsoFacing + 6) % 6 * 60;
        torsoArrow.RenderTransform = new RotateTransform(deltaAngle);

        // Handle torso twist if it has been used
        if (state.IsWeaponsPhase && mech.HasUsedTorsoTwist && state.TorsoDirection.HasValue)
        {
            (_viewModel.CurrentState as WeaponsAttackState)?.HandleTorsoRotation(_unit.Id);
        }
    }
}