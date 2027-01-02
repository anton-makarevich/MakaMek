using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Reactive.Concurrency;
using System.Reactive.Disposables;
using System.Reactive.Linq;
using System.Windows.Input;
using AsyncAwaitBestPractices;
using AsyncAwaitBestPractices.MVVM;
using Microsoft.Extensions.Logging;
using Sanet.Localization;
using Sanet.MakaMek.Assets.Services;
using Sanet.MakaMek.Core.Data.Game.Commands;
using Sanet.MakaMek.Core.Data.Game.Commands.Client;
using Sanet.MakaMek.Core.Data.Game.Commands.Server;
using Sanet.MakaMek.Core.Data.Game.Mechanics.PhysicalAttacks;
using Sanet.MakaMek.Core.Models.Game;
using Sanet.MakaMek.Core.Models.Game.Phases;
using Sanet.MakaMek.Core.Models.Game.Players;
using Sanet.MakaMek.Core.Models.Units;
using Sanet.MakaMek.Core.Models.Units.Mechs;
using Sanet.MakaMek.Core.Services.Transport;
using Sanet.MakaMek.Map.Models;
using Sanet.MakaMek.Map.Services;
using Sanet.MakaMek.Presentation.Models;
using Sanet.MakaMek.Presentation.Models.Combat;
using Sanet.MakaMek.Presentation.Models.Highlights;
using Sanet.MakaMek.Presentation.Models.Logger;
using Sanet.MakaMek.Presentation.Models.Movement;
using Sanet.MakaMek.Presentation.UiStates;
using Sanet.MakaMek.Presentation.ViewModels.BattleMapChildren;
using Sanet.MakaMek.Presentation.ViewModels.BattleMapIndicators;
using Sanet.MakaMek.Presentation.ViewModels.Wrappers;
using Sanet.MakaMek.Services;
using Sanet.MVVM.Core.ViewModels;

namespace Sanet.MakaMek.Presentation.ViewModels;

public class BattleMapViewModel : BaseViewModel, IDisposable
{
    private IClientGame? _game;
    private readonly BattleMapPlaybackStreams _playbackStreams;
    private readonly WeaponAttackVisualPublisher _weaponAttackVisualPublisher;
    private readonly WeaponAttackIndicatorsViewModel _weaponAttackIndicators;
    private readonly PhysicalAttackIndicatorsViewModel _physicalAttackIndicators;
    private readonly HighlightBoundaryOutlineTracker _boundaryOutlineTracker;
    private readonly HexHighlightStore _highlights = new();
    /// <summary>
    /// Owns the phase-animation scheduler, the presented snapshot and the deferred command/state
    /// queue, so the view model only reacts to the orchestration instead of implementing it.
    /// </summary>
    private readonly PhasePresentationCoordinator _presentation;
    private readonly ObservableCollection<string> _commandLog = [];
    private readonly ILocalizationService _localizationService;
    private readonly IDispatcherService _dispatcherService;
    private readonly IPlatformService _platformService;
    private readonly IUiStateFactory _uiStateFactory;
    private readonly BattleMapSessionLifecycleViewModel _sessionLifecycle;
    private List<UiEventViewModel> _selectedUnitEvents = [];
    private readonly PropertyChangedEventHandler? _hexConfigurationChangedHandler;
    private readonly InitiativeTracker _initiativeTracker;
    private readonly TurnNotificationsViewModel _turnNotifications;
    private readonly CommandFeedbackViewModel _commandFeedback;
    private readonly SquadNavigationViewModel _squadNavigation;
    private readonly UtilityPanelsViewModel _utilityPanels;
    private readonly MapExportViewModel _mapExport;
    private IDisposable? _pendingCommandsSubscription;
    private Guid? _movementPreviewUnitId;
    private readonly Dictionary<Guid, (IUnit Unit, int References)> _observedUnits = [];
    private readonly Lock _observedUnitsLock = new();

    /// <summary>
    /// The transport connection-status stream the view subscribes to when it attaches. Kept apart
    /// from the constructor so the construction graph does not also depend on the transport adapter.
    /// </summary>
    private IObservable<ConnectionStatus>? _connectionStatusSource;


    public HexCoordinates? DirectionSelectorPosition
    {
        get;
        private set => SetProperty(ref field, value);
    }

    public bool IsDirectionSelectorVisible
    {
        get;
        private set => SetProperty(ref field, value);
    }

    public IEnumerable<HexDirection>? AvailableDirections
    {
        get;
        private set => SetProperty(ref field, value);
    }

    public List<PathSegmentViewModel>? MovementPath
    {
        get;
        private set => SetProperty(ref field, value);
    }

    public bool AnimatePreviewMovementDots
    {
        get
        {
            if (_movementPreviewUnitId is not { } unitId) return false;
            var unit = Game?.FindUnit(unitId);
            return unit is not null && ShouldAnimateMovementDots(unit);
        }
    }

    /// <summary>
    /// Returns whether the movement dots for <paramref name="unit"/> should animate. Only the
    /// locally controlled unit currently selected in the presented Movement phase is animated;
    /// committed paths for other or inactive units hide their dots.
    /// </summary>
    public bool ShouldAnimateMovementDots(IUnit? unit)
    {
        if (unit is null) return false;
        if (_presentation.PresentedPhase != PhaseNames.Movement) return false;
        if (CurrentState is not MovementState movementState) return false;
        if (_presentation.PresentedPhaseStepState?.ActivePlayer.Id != unit.Owner?.Id) return false;
        if (!IsActionableMovementUnit(unit)) return false;

        var session = movementState.Session;
        if (!session.CanPlayerAct) return false;
        if (session.SelectedUnit?.Id != unit.Id) return false;
        if (session.Step == MovementStep.Completed) return false;
        return !unit.HasMoved || session.DeferredUnitId == unit.Id;
    }

    private static bool IsActionableMovementUnit(IUnit unit) =>
        unit.Position is not null
        && !unit.IsDestroyed
        && !unit.IsOutOfCommission
        && !unit.IsShutdown
        && !unit.IsImmobile;

    public List<WeaponAttackIndicatorViewModel>? WeaponAttackIndicators =>
        _weaponAttackIndicators.Indicators;

    /// <summary>
    /// The physical attacks declared for the current turn and not yet fully resolved. One entry per
    /// attacker because a unit declares at most one physical attack per turn.
    /// </summary>
    public List<PhysicalAttackIndicatorViewModel>? PhysicalAttackIndicators =>
        _physicalAttackIndicators.Indicators;

    /// <summary>
    /// Boundary outlines for the current highlighted coordinate group.
    /// </summary>
    public IReadOnlyDictionary<HexCoordinates, HighlightBoundaryOutline> HighlightBoundaryOutlines =>
        _boundaryOutlineTracker.Outlines;

    /// <summary>
    /// Per-coordinate highlight overlay consumed by the map renderer. Highlights are ephemeral
    /// presentation state rather than gameplay map state.
    /// </summary>
    public HexHighlightStore Highlights => _highlights;

    public AimedShotLocationSelectorViewModel? UnitPartSelector
    {
        get;
        private set => SetProperty(ref field, value);
    }

    public bool IsUnitPartSelectorVisible
    {
        get;
        private set => SetProperty(ref field, value);
    }

    public SurfaceSelectorViewModel? SurfaceSelector
    {
        get;
        private set => SetProperty(ref field, value);
    }

    public bool IsSurfaceSelectorVisible
    {
        get;
        private set => SetProperty(ref field, value);
    }

    public HexCoordinates? SurfaceSelectorPosition
    {
        get;
        private set => SetProperty(ref field, value);
    }

    public void ShowSurfaceSelector(HexCoordinates position, SurfaceSelectorViewModel vm)
    {
        SurfaceSelectorPosition = position;
        SurfaceSelector = vm;
        IsSurfaceSelectorVisible = true;
        NotifyStateChanged();
    }

    public void HideSurfaceSelector()
    {
        IsSurfaceSelectorVisible = false;
        SurfaceSelector = null;
        SurfaceSelectorPosition = null;
    }

    public ICommand HideSurfaceSelectorCommand => field ??= new AsyncCommand(() =>
    {
        HideSurfaceSelector();
        return Task.CompletedTask;
    });

    public ICommand SurfaceSelectedCommand { get; }

    public ICommand DirectionSelectedCommand { get; }

    /// <summary>
    /// Gets the sprite service the board hands to its unit controls, or <c>null</c> when animation
    /// support is not registered. The view casts it to <c>IUnitSpriteService&lt;UnitSpriteSet&gt;</c>
    /// because the sprite set is platform specific.
    /// </summary>
    public IUnitSpriteService? UnitSpriteService { get; }

    public BattleMapViewModel(
        IImageService imageService,
        ITerrainAssetService terrainAssetService,
        ILocalizationService localizationService,
        IDispatcherService dispatcherService,
        IPlatformService platformService,
        ICommandPublisher commandPublisher,
        ILogger<BattleMapViewModel> logger,
        IUiStateFactory uiStateFactory,
        BattleMapChildViewModelsFactory childViewModelsFactory,
        ITerrainBitmaskService? terrainBitmaskService = null,
        IUnitSpriteService? unitSpriteService = null)
    {
        ImageService = imageService;
        TerrainAssetService = terrainAssetService;
        TerrainBitmaskService = terrainBitmaskService;
        UnitSpriteService = unitSpriteService;
        _uiStateFactory = uiStateFactory;
        _localizationService = localizationService;
        _dispatcherService = dispatcherService;
        _platformService = platformService;

        var children = childViewModelsFactory.Create(this, logger, _dispatcherService);
        _presentation = children.Presentation;
        _playbackStreams = children.PlaybackStreams;
        _weaponAttackVisualPublisher = children.VisualPublisher;
        _boundaryOutlineTracker = children.OutlineTracker;
        _weaponAttackIndicators = children.WeaponAttackIndicators;
        _physicalAttackIndicators = children.PhysicalAttackIndicators;
        _initiativeTracker = children.InitiativeTracker;
        _turnNotifications = children.TurnNotifications;
        _commandFeedback = children.CommandFeedback;
        _squadNavigation = children.SquadNavigation;
        _utilityPanels = children.UtilityPanels;
        _mapExport = children.MapExport;
        _sessionLifecycle = children.SessionLifecycle;
        HeatProjection = children.HeatProjection;
        SelectedUnitHeatProjection = children.SelectedUnitHeatProjection;
        HexConfiguration = children.HexConfiguration;
        ConnectionStatus = children.ConnectionStatus;

        WireIndicatorNotifications();
        _commandFeedback.PropertyChanged += OnCommandFeedbackPropertyChanged;
        _utilityPanels.PropertyChanged += OnUtilityPanelsPropertyChanged;
        _sessionLifecycle.PropertyChanged += OnSessionLifecyclePropertyChanged;
        CurrentState = CreateInitialState();
        HideBodyPartSelectorCommand = CreateHideBodyPartSelectorCommand();
        SurfaceSelectedCommand = CreateSurfaceSelectedCommand();
        DirectionSelectedCommand = CreateDirectionSelectedCommand();
        _hexConfigurationChangedHandler = (_, _) => NotifyPropertyChanged(nameof(HexConfiguration));
        HexConfiguration.PropertyChanged += _hexConfigurationChangedHandler;
        WireConnectionStatus(commandPublisher);
    }

    private void WireConnectionStatus(ICommandPublisher commandPublisher)
    {
        ConnectionStatus.PropertyChanged += OnConnectionStatusPropertyChanged;
        _connectionStatusSource = commandPublisher.Adapter.ConnectionStatusChanges;
    }

    private static IdleState CreateInitialState() => new();

    private AsyncCommand CreateHideBodyPartSelectorCommand() => new(() =>
    {
        HideAimedShotLocationSelector();
        return Task.CompletedTask;
    });

    private void WireIndicatorNotifications()
    {
        _weaponAttackIndicators.PropertyChanged += OnWeaponAttackIndicatorsChanged;
        _physicalAttackIndicators.PropertyChanged += OnPhysicalAttackIndicatorsChanged;
    }

    private AsyncCommand<HexSurface> CreateSurfaceSelectedCommand() => new(surface =>
    {
        if (IsPresentationCatchingUp) return Task.CompletedTask;
        SurfaceSelector?.SelectSurface(surface);
        return Task.CompletedTask;
    });

    private AsyncCommand<HexDirection> CreateDirectionSelectedCommand() => new(direction =>
    {
        if (IsPresentationCatchingUp) return Task.CompletedTask;
        CurrentState.HandleFacingSelection(direction);
        return Task.CompletedTask;
    });

    private void OnWeaponAttackIndicatorsChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(WeaponAttackIndicatorsViewModel.Indicators))
            NotifyPropertyChanged(nameof(WeaponAttackIndicators));
    }

    private void OnPhysicalAttackIndicatorsChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(PhysicalAttackIndicatorsViewModel.Indicators))
            NotifyPropertyChanged(nameof(PhysicalAttackIndicators));
    }

    /// <summary>
    /// Gets the child ViewModel that tracks connection status.
    /// </summary>
    public ConnectionStatusViewModel ConnectionStatus { get; }

    /// <summary>
    /// Gets whether the connection status banner should be shown on the battle map.
    /// </summary>
    public bool IsConnectionBannerVisible => ConnectionStatus.IsConnectionDegraded;

    private void OnConnectionStatusPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(ConnectionStatusViewModel.IsConnectionDegraded))
        {
            NotifyPropertyChanged(nameof(IsConnectionBannerVisible));
        }
        else if (e.PropertyName == nameof(ConnectionStatusViewModel.OnlineConnectionStatus)
                 && ConnectionStatus.OnlineConnectionStatus == Core.Services.Transport.ConnectionStatus.Closed)
        {
            _sessionLifecycle.HandleTransportClosed();
        }
    }

    /// <summary>
    /// Forwards the session lifecycle state so bindings on the parent keep working while the child
    /// owns the flags.
    /// </summary>
    private void OnSessionLifecyclePropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (string.IsNullOrEmpty(e.PropertyName)) return;
        NotifyPropertyChanged(e.PropertyName);
    }

    public IClientGame? Game
    {
        get => _game;
        set
        {
            _commandFeedback.Clear();
            SetProperty(ref _game, value);
            SubscribeToGameChanges();
        }
    }

    public ILocalizationService LocalizationService => _localizationService;

    public IReadOnlyCollection<string> CommandLog => _commandLog;

    /// <summary>
    /// True while the phase animation deadline is still in the future. Ambient animation does not
    /// arm the deadline and therefore never makes this true.
    /// </summary>
    public bool IsPhaseAnimationActive => _presentation.IsPhaseAnimationActive;

    /// <summary>
    /// True while the presentation is holding back at least one command so the board can finish its
    /// phase animation. Input is refused in this window because the game has already moved on to a
    /// phase the player cannot see yet.
    /// </summary>
    public bool IsPresentationCatchingUp => _presentation.IsCatchingUp;

    /// <summary>
    /// The phase-step state a UI state must be built for: the presented snapshot, because that is
    /// the phase the player sees, falling back to the live state before the first snapshot was
    /// captured. A queued change can have advanced the live game past the snapshot, so the two must
    /// not be mixed when a state captures its active player.
    /// </summary>
    internal PhaseStepState? TransitionPhaseStepState =>
        _presentation.PresentedPhaseStepState ?? Game?.PhaseStepState;

    /// <summary>
    /// Movement commands, already delivered on the UI dispatcher, for unit controls to animate along
    /// their path. Only published while the user has unit animations enabled, because playback needs
    /// MMUX v2 sprite packages. Subscribers must not treat this as state: the unit model already holds
    /// the destination.
    /// </summary>
    public IObservable<MoveUnitCommand> UnitMoveCommands => _playbackStreams.UnitMoveCommands;

    /// <summary>
    /// Immutable unit snapshots emitted on the UI dispatcher whenever unit-visible state changes.
    /// Controls subscribe and render only on emissions instead of polling the model.
    /// </summary>
    public IObservable<UnitState> UnitStates => _playbackStreams.UnitStates;

    /// <summary>
    /// Builds the current snapshot for one unit, used by a newly created control for its initial render.
    /// </summary>
    public UnitState GetUnitState(IUnit unit) => CreateUnitState(unit, CaptureStateContext());

    /// <summary>
    /// Subscribes to the unit's snapshots. The unit is tracked while the subscription lives, so a
    /// control can observe a unit even before a game is attached (for example in previews and tests)
    /// and is released automatically when it disposes.
    /// </summary>
    public IObservable<UnitState> ObserveUnit(IUnit unit) => Observable.Create<UnitState>(observer =>
    {
        TrackUnit(unit);
        var subscription = _playbackStreams.UnitStates
            .Where(state => state.UnitId == unit.Id)
            .Subscribe(observer);
        observer.OnNext(CreateUnitState(unit, CaptureStateContext()));

        return Disposable.Create(() =>
        {
            subscription.Dispose();
            UntrackUnit(unit.Id);
        });
    });

    private void TrackUnit(IUnit unit)
    {
        lock (_observedUnitsLock)
        {
            _observedUnits.TryGetValue(unit.Id, out var entry);
            _observedUnits[unit.Id] = (unit, entry.References + 1);
        }
    }

    private void UntrackUnit(Guid unitId)
    {
        lock (_observedUnitsLock)
        {
            if (!_observedUnits.TryGetValue(unitId, out var entry)) return;

            if (entry.References <= 1)
            {
                _observedUnits.Remove(unitId);
            }
            else
            {
                _observedUnits[unitId] = (entry.Unit, entry.References - 1);
            }
        }
    }

    /// <summary>
    /// Length of one movement playback, from the user's settings. Units move instantly while unit
    /// animations are disabled because no playback command is published in that case.
    /// </summary>
    public TimeSpan UnitAnimationDuration => _playbackStreams.UnitAnimationDuration;

    /// <summary>
    /// Placement changes that must cancel a running movement playback: displacement, skid, fall,
    /// stand-up, and the reset published when the game or the view is replaced.
    /// </summary>
    public IObservable<UnitPlaybackInterruption> UnitPlaybackInterruptions =>
        _playbackStreams.UnitPlaybackInterruptions;

    /// <summary>
    /// Resolved weapon attacks that should be shown as a board effect. Only published while unit
    /// animations are enabled and the weapon has a ranged visual family; the platform layer still
    /// checks that the package carries the MMUX v2 part metadata the effect needs.
    /// </summary>
    public IObservable<WeaponAttackVisualRequest> WeaponAttackVisuals =>
        _playbackStreams.WeaponAttackVisuals;

    /// <summary>
    /// Gets the latest server rejection message for display without opening the command log.
    /// </summary>
    public string? CommandFeedbackLabel => _commandFeedback.CommandFeedbackLabel;

    /// <summary>
    /// Gets whether a command rejection should be shown in the turn-status area.
    /// </summary>
    public bool IsCommandFeedbackVisible => _commandFeedback.IsCommandFeedbackVisible;

    /// <summary>
    /// Gets whether the game has ended, whichever path ended it. The session lifecycle owns the
    /// flag; this is a forwarding property so bindings on the parent keep working.
    /// </summary>
    public bool IsGameOver => _sessionLifecycle.IsGameOver;

    /// <summary>
    /// Gets why the game ended, once it has. Forwards to the session lifecycle.
    /// </summary>
    public GameEndReason GameEndReason => _sessionLifecycle.GameEndReason;

    public ObservableCollection<WeaponSelectionViewModel> WeaponSelectionItems { get; } = [];

    public TargetSelectionViewModel? SelectedTarget
    {
        get;
        set
        {
            SetProperty(ref field, value);
            NotifyPropertyChanged(nameof(IsWeaponSelectionVisible));
        }
    }

    public HeatProjectionViewModel HeatProjection { get; }

    public HeatProjectionViewModel SelectedUnitHeatProjection { get; }

    public bool IsWeaponSelectionVisible
    {
        get => CurrentState is WeaponsAttackState { CurrentStep: WeaponsAttackStep.TargetSelection }
               && SelectedTarget != null
               && field;
        set => SetProperty(ref field, value);
    }

    public void CloseWeaponSelectionCommand()
    {
        IsWeaponSelectionVisible = false;
    }

    /// <summary>
    /// The attack-type rows of the physical attack declaration dialog, or an empty list when the
    /// dialog is closed. Shared by the Physical Attack Phase and by a Charge/DFA declared during
    /// the Movement Phase.
    /// </summary>
    public IReadOnlyList<PhysicalAttackOptionViewModel> PhysicalAttackOptions =>
        (CurrentState as IPhysicalAttackDeclarationState)?.DeclarationOptions ?? [];

    /// <summary>
    /// The target the physical attack declaration dialog is open for, or null.
    /// </summary>
    public IUnit? PhysicalAttackTarget => (CurrentState as IPhysicalAttackDeclarationState)?.DeclarationTarget;

    public bool IsPhysicalAttackDeclarationVisible
        => CurrentState is IPhysicalAttackDeclarationState
        {
            IsDeclarationOpen: true,
            DeclarationTarget: not null
        };

    /// <summary>
    /// Closes the declaration dialog, keeping the attacker and returning to the step the dialog was
    /// opened from.
    /// </summary>
    public void ClosePhysicalAttackDeclarationCommand()
    {
        (CurrentState as IPhysicalAttackDeclarationState)?.CloseDeclaration();
    }

    private void SubscribeToGameChanges()
    {
        _pendingCommandsSubscription?.Dispose();
        _pendingCommandsSubscription = null;
        _presentation.Detach();
        _commandFeedback.Detach();
        ResetPresentation();

        if (Game is null)
        {
            _playbackStreams.InvalidateUnitStates();
            return;
        }

        _commandFeedback.Attach(Game);
        _presentation.Attach(Game);
        var game = Game;
        _pendingCommandsSubscription = Observable
            .FromEvent(
                handler => game.PendingCommandsChanged += handler,
                handler => game.PendingCommandsChanged -= handler)
            .ObserveOn(_dispatcherService.Scheduler)
            .Subscribe(_ =>
            {
                NotifyPropertyChanged(nameof(AnimatePreviewMovementDots));
                _playbackStreams.InvalidateUnitStates();
            });
        _playbackStreams.InvalidateUnitStates();
    }

    /// <summary>
    /// Forwards the feedback label changes so bindings on the parent keep working while the
    /// child owns the state.
    /// </summary>
    private void OnCommandFeedbackPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (string.IsNullOrEmpty(e.PropertyName)) return;
        NotifyPropertyChanged(e.PropertyName);
    }

    private void OnUtilityPanelsPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (string.IsNullOrEmpty(e.PropertyName)) return;
        NotifyPropertyChanged(e.PropertyName);
        if (e.PropertyName != nameof(UtilityPanelsViewModel.IsRecordSheetExpanded)) return;

        NotifyPropertyChanged(nameof(IsRecordSheetButtonVisible));
        NotifyPropertyChanged(nameof(IsRecordSheetPanelVisible));
    }

    internal void ProcessCommand(IGameCommand command)
    {
        if (Game != null)
        {
            var formattedCommand = command.Render(_localizationService, Game);
            _commandLog.Add(formattedCommand);
            NotifyPropertyChanged(nameof(CommandLog));

            if (ShouldClearCommandFeedback(command))
                _commandFeedback.Clear();
        }

        PublishPlaybackEvents(command);

        switch (command)
        {
            case TurnIncrementedCommand turnCommand:
                _initiativeTracker.Reset();
                _turnNotifications.AnnounceTurn(turnCommand.TurnNumber);
                break;
            case ChangePhaseCommand phaseCommand:
                TrackPhaseChange(phaseCommand.Phase);
                _turnNotifications.AnnouncePhase(phaseCommand.Phase);
                break;
            case ChangeActivePlayerCommand { PlayerId: { } activePlayerId }:
                AnnounceActivePlayerIfActing(activePlayerId);
                break;
            case DiceRolledCommand diceRolledCommand when _presentation.CommandStreamPhase == PhaseNames.Initiative:
                ProcessInitiativeRoll(diceRolledCommand);
                break;
            case WeaponAttackDeclarationCommand weaponCommand:
                ProcessWeaponAttackDeclaration(weaponCommand);
                break;
            case WeaponAttackResolutionCommand resolutionCommand:
                ProcessWeaponAttackResolution(resolutionCommand);
                break;
            case MoveUnitCommand moveUnitCommand:
                ProcessMovementAttackDeclaration(moveUnitCommand);
                break;
            case PhysicalAttackCommand physicalAttackCommand:
                ProcessPhysicalAttackDeclaration(physicalAttackCommand);
                break;
            case PhysicalAttackResolutionCommand physicalAttackResolutionCommand:
                ProcessPhysicalAttackResolution(physicalAttackResolutionCommand);
                break;
            case MechStandUpCommand standUpCommand:
                ProcessMechStandUp(standUpCommand.UnitId, false);
                break;
            case MechFallCommand fallCommand:
                if (fallCommand.DamageData != null)
                    ProcessMechStandUp(fallCommand.UnitId, true);
                break;
            case GameEndedCommand gameEndedCommand:
                // Server ended the game - track state to allow UI to respond
                ProcessGameEnded(gameEndedCommand).SafeFireAndForget(ex =>
                    Game?.Logger.LogErrorProcessingGameEndedCommand(ex));
                break;
            case BridgeCollapsedCommand:
                // Terrain mutation handled by ClientGame.OnBridgeCollapsed;
                // HexRenderControl re-renders via TerrainsChanged subscription
                break;
        }

        // Initiative does not publish PhaseStepChanges, so promote the state when
        // the server assigns the next player to roll.
        if (Game?.TurnPhase == PhaseNames.Initiative && command is ChangeActivePlayerCommand)
        {
            _presentation.CapturePresentedGameState();
            UpdateGamePhase();
        }

        RemoveVoidedMovementAttackIndicators();
        NotifyStateChanged();
    }

    private bool ShouldClearCommandFeedback(IGameCommand command) =>
        command is not ErrorCommand && !_presentation.IsCatchingUp;

    /// <summary>
    /// Applies a phase change to the command stream. Declarations outlive the phase they were made
    /// in: a charge or a death from above is declared while moving, a punch during the physical
    /// attack phase, and all of them resolve in the physical attack resolution. That is therefore
    /// the only phase whose end drops whatever is left, and it is also what clears the limbs the
    /// gates rejected, since those publish no resolution of their own.
    ///
    /// Entering initiative clears the last active-player announcement: initiative only assigns an
    /// active player to attribute each roll, so without the reset the first player of the new turn
    /// could stay de-duplicated and never be announced when the movement phase starts.
    /// </summary>
    private void TrackPhaseChange(PhaseNames phase)
    {
        if (_presentation.CommandStreamPhase == PhaseNames.PhysicalAttackResolution)
            ClearPhysicalAttackIndicators();
        _presentation.SetCommandStreamPhase(phase);
        if (phase == PhaseNames.Initiative)
            _turnNotifications.ResetActivePlayerAnnouncement();
    }

    /// <summary>
    /// Announces an active-player change only in a phase where the player actually acts.
    /// Initiative assigns each roller as active, but nobody acts there; announcing those would
    /// queue "your turn" banners that drain after the movement phase has already started.
    /// </summary>
    private void AnnounceActivePlayerIfActing(Guid playerId)
    {
        if (_presentation.CommandStreamPhase == PhaseNames.Initiative) return;
        _turnNotifications.AnnounceActivePlayer(playerId);
    }

    /// <summary>
    /// Applies the presented snapshot to the UI after the coordinator has accepted a new game
    /// state. The coordinator owns the snapshot; the view model owns the states built from it.
    /// </summary>
    internal void OnPresentedStateChanged()
    {
        ClearSelection();
        UpdateGamePhase();
        NotifyStateChanged();
    }

    /// <summary>
    /// Called by a phase animation source when its playback actually starts: movement today, weapon
    /// fire later. Ambient animation (damage smoke and similar) must not call this. The configured
    /// duration is the only input and there is no completion report, so a broken animation can only
    /// delay the presentation by this bounded amount.
    /// </summary>
    public void NotifyPhaseAnimationStarted(TimeSpan duration) =>
        _presentation.NotifyPhaseAnimationStarted(duration);

    /// <summary>Test seam: pretends the configured animation time has elapsed.</summary>
    internal void ExpirePhaseAnimationDeadline() =>
        _presentation.ExpirePhaseAnimationDeadline();

    /// <summary>
    /// Forwards playback-relevant commands to the unit controls. Movement commands animate along their
    /// path; placement-changing commands cancel a playback that the model has already superseded.
    /// </summary>
    private void PublishPlaybackEvents(IGameCommand command)
    {
        _playbackStreams.Publish(command);
    }

    /// <summary>
    /// Cancels every running presentation animation and drops queued commands; called when the game
    /// or the view is replaced.
    /// </summary>
    private void ResetPresentation()
    {
        _presentation.BeginReset();
        _weaponAttackVisualPublisher.Reset();

        try
        {
            _playbackStreams.Reset();
        }
        finally
        {
            // Controls may report a start while they cancel; the reset above is authoritative.
            _presentation.EndReset();
        }
    }

    private void ProcessMechStandUp(Guid unitId, bool isFalling)
    {
        if (CurrentState is not MovementState movementState) return;
        if (isFalling)
        {
            movementState.ResumeMovementAfterFall(unitId);
            return;
        }

        movementState.ResumeMovementAfterStandup(unitId);
    }

    private void ProcessWeaponAttackDeclaration(WeaponAttackDeclarationCommand command)
    {
        if (Game == null) return;
        _weaponAttackIndicators.AddDeclaration(Game, command);
    }

    private void ProcessWeaponAttackResolution(WeaponAttackResolutionCommand command)
    {
        _weaponAttackIndicators.RemoveResolution(command);

        var visual = _weaponAttackVisualPublisher.CreateRequest(Game, command);
        if (visual != null) _playbackStreams.PublishWeaponAttackVisual(visual);
    }

    /// <summary>
    /// Turns a declaration into the badge the map shows, replacing any declaration the same
    /// attacker already made so a repeated command does not stack two badges.
    /// </summary>
    private void ProcessPhysicalAttackDeclaration(PhysicalAttackCommand command)
    {
        if (Game == null) return;

        // A null declaration means the unit makes no attack this turn, which is the common case.
        if (command.Declaration is not { } declaration) return;

        var attacker = Game.FindUnit(command.UnitId);
        if (attacker == null) return;

        var target = Game.FindUnit(declaration.TargetId);
        if (target == null) return;

        UpsertPhysicalAttackIndicator(attacker, target, declaration);
    }

    /// <summary>
    /// Mirrors a Charge or DFA declared as part of a move. The declaration is read from the unit,
    /// which the client filled in from the same broadcast, so the badge shows exactly what the
    /// server stored, distance included.
    /// </summary>
    private void ProcessMovementAttackDeclaration(MoveUnitCommand command)
    {
        if (Game == null || command.Declaration is null) return;

        var attacker = Game.FindUnit(command.UnitId);
        if (attacker?.DeclaredPhysicalAttack is not { } declaration) return;

        var target = Game.FindUnit(declaration.TargetId);
        if (target == null) return;

        UpsertPhysicalAttackIndicator(attacker, target, declaration);
    }

    private void UpsertPhysicalAttackIndicator(IUnit attacker, IUnit target,
        PhysicalAttackDeclarationData declaration)
    {
        _physicalAttackIndicators.Upsert(attacker, target, declaration);
    }

    private void RemoveVoidedMovementAttackIndicators()
    {
        if (Game is null) return;
        _physicalAttackIndicators.RemoveVoided(Game);
    }

    private void ProcessPhysicalAttackResolution(PhysicalAttackResolutionCommand command)
    {
        _physicalAttackIndicators.ApplyResolution(command);
    }

    private void ClearPhysicalAttackIndicators() => _physicalAttackIndicators.Clear();

    private void UpdateGamePhase()
    {
        // The End phase is presented without a step to a player who has no unit left; its state
        // still has to exist so the defeated player can open the results.
        var newState = _uiStateFactory.Create(
            _presentation.PresentedPhase,
            _presentation.PresentedPhaseStepState,
            this);

        if (newState is null) return;

        if (_presentation.PresentedPhase == PhaseNames.End)
            ClearWeaponAttackIndicators();

        TransitionToState(newState);

        // Deployment is the only phase that owns a units-to-deploy list; refresh it after the
        // transition so the visibility binding sees the new state.
        if (newState is DeploymentState)
            ShowUnitsToDeploy();
    }

    private void ClearWeaponAttackIndicators() => _weaponAttackIndicators.Clear();

    private void ShowUnitsToDeploy()
    {
        if (_presentation.PresentedPhaseStepState is not { UnitsToPlay: >= 1 } phaseState)
        {
            UnitsToDeploy = [];
            return;
        }

        UnitsToDeploy = [.. phaseState.ActivePlayer.Units.Where(u => !u.IsDeployed)];
    }

    private void TransitionToState(IUiState newState)
    {
        (CurrentState as MovementState)?.ClearHighlighting();
        CurrentState = newState;
        NotifyStateChanged();
        NotifySelectedUnitChanged();
    }

    private sealed class UnitStateContext(
        IUnit? selectedUnit,
        IUiState currentState,
        IReadOnlyList<StateAction> actions,
        bool isWeaponsPhase)
    {
        public IUnit? SelectedUnit { get; } = selectedUnit;
        public IUiState CurrentState { get; } = currentState;
        public IReadOnlyList<StateAction> Actions { get; } = actions;
        public bool IsWeaponsPhase { get; } = isWeaponsPhase;
    }

    internal IReadOnlyList<UnitState> BuildUnitStates()
    {
        var context = CaptureStateContext();
        var units = new Dictionary<Guid, IUnit>();
        if (Game is { } game)
        {
            foreach (var player in game.Players)
            {
                foreach (var unit in player.Units)
                {
                    units[unit.Id] = unit;
                }
            }
        }

        lock (_observedUnitsLock)
        {
            foreach (var (unitId, entry) in _observedUnits)
            {
                units.TryAdd(unitId, entry.Unit);
            }
        }

        var states = new List<UnitState>(units.Count);
        foreach (var unit in units.Values)
        {
            states.Add(CreateUnitState(unit, context));
        }

        return states;
    }

    private UnitStateContext CaptureStateContext() => new(
        SelectedUnit,
        CurrentState,
        AvailableActions.ToList(),
        CurrentState is WeaponsAttackState);

    private UnitState CreateUnitState(IUnit unit, UnitStateContext context) => new()
    {
        UnitId = unit.Id,
        Position = unit.Position,
        IsDeployed = unit.IsDeployed,
        SelectedUnit = context.SelectedUnit,
        SelectionKind = UnitSelectionKindResolver.Resolve(unit, context.SelectedUnit, context.CurrentState),
        Actions = context.Actions,
        IsWeaponsPhase = context.IsWeaponsPhase,
        TorsoDirection = (unit as Mech)?.TorsoDirection,
        TotalMaxArmor = unit.TotalMaxArmor,
        TotalCurrentArmor = unit.TotalCurrentArmor,
        TotalMaxStructure = unit.TotalMaxStructure,
        TotalCurrentStructure = unit.TotalCurrentStructure,
        Status = unit.Status,
        IsProne = unit.IsProne,
        IsImmobile = unit.IsImmobile,
        Events = unit.Notifications,
        CurrentHeat = unit.CurrentHeat,
        MovementTaken = unit.MovementTaken,
        HasDeclaredMovementAttack = unit.DeclaredPhysicalAttack.IsMovementAttack(),
        AnimateMovementDots = ShouldAnimateMovementDots(unit),
        DestroyedLocationSignature = GetDestroyedLocationSignature(unit)
    };

    private static int GetDestroyedLocationSignature(IUnit unit)
    {
        if (unit.Parts is not { } parts) return 0;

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

    private static readonly string[] StateChangedPropertyNames =
    [
        nameof(Turn),
        nameof(TurnPhaseName),
        nameof(ActivePlayerName),
        nameof(IsLocalPlayerTurn),
        nameof(ActivePlayerTint),
        nameof(ActionInfoLabel),
        nameof(IsCommandFeedbackVisible),
        nameof(IsUserActionLabelVisible),
        nameof(AreUnitsToDeployVisible),
        nameof(WeaponSelectionItems),
        nameof(IsAttackOverlayVisible),
        nameof(Attacker),
        nameof(PhysicalAttackOptions),
        nameof(PhysicalAttackTarget),
        nameof(IsPhysicalAttackDeclarationVisible),
        nameof(IsPlayerActionButtonVisible),
        nameof(IsCancelActionButtonVisible),
        nameof(PlayerActionLabel),
        nameof(AvailableActions),
        nameof(LocalUnits),
        nameof(IsSquadStatusBarVisible),
        nameof(IsNextAvailableUnitVisible),
        nameof(AnimatePreviewMovementDots)
    ];

    public void NotifyStateChanged()
    {
        _playbackStreams.InvalidateUnitStates();
        NotifyStatePropertiesChanged();
        (SelectSquadUnitCommand as AsyncCommand<IUnit>)?.RaiseCanExecuteChanged();

        // Update heat projection when the attacker changes
        HeatProjection.Unit = Attacker;
    }

    private void NotifyStatePropertiesChanged()
    {
        foreach (var propertyName in StateChangedPropertyNames)
            NotifyPropertyChanged(propertyName);
    }

    /// <summary>
    /// Adds a highlight to the specified hexes
    /// </summary>
    /// <param name="coordinates">The hex coordinates to highlight</param>
    /// <param name="highlightType">The type of highlight to add</param>
    internal void HighlightCoordinates(IReadOnlySet<HexCoordinates> coordinates, IHexHighlightType highlightType)
    {
        if (Game?.BattleMap is not { } battleMap) return;

        if (_boundaryOutlineTracker.UpdateFor(coordinates, highlightType))
            NotifyPropertyChanged(nameof(HighlightBoundaryOutlines));

        var mapCoordinates = battleMap.GetHexes().Select(h => h.Coordinates).ToHashSet();
        _highlights.Add(coordinates.Where(mapCoordinates.Contains), highlightType);
    }

    internal void HighlightRegions(
        IReadOnlyDictionary<HexCoordinates, IHexHighlightType> perHexHighlights)
    {
        if (perHexHighlights.Count == 0) return;

        if (_boundaryOutlineTracker.BuildForRegions(perHexHighlights))
            NotifyPropertyChanged(nameof(HighlightBoundaryOutlines));

        if (Game?.BattleMap is not { } battleMap) return;

        var mapCoordinates = battleMap.GetHexes().Select(h => h.Coordinates).ToHashSet();
        _highlights.Add(perHexHighlights
            .Where(pair => mapCoordinates.Contains(pair.Key))
            .ToDictionary(pair => pair.Key, pair => pair.Value));
    }

    /// <summary>
    /// Removes a specific highlight type from the specified hexes
    /// </summary>
    /// <param name="coordinates">The hex coordinates to remove highlight from</param>
    /// <typeparam name="T">The type of highlight to remove</typeparam>
    internal void RemoveHighlight<T>(IReadOnlySet<HexCoordinates> coordinates) where T : IHexHighlightType
    {
        if (Game?.BattleMap == null) return;

        _highlights.Remove<T>(coordinates);

        if (_boundaryOutlineTracker.RemoveFor(coordinates))
            NotifyPropertyChanged(nameof(HighlightBoundaryOutlines));
    }

    /// <summary>
    /// Clears all highlights from all hexes on the map
    /// </summary>
    internal void ClearHighlights()
    {
        if (Game?.BattleMap == null) return;

        _highlights.Clear();

        if (_boundaryOutlineTracker.Clear())
            NotifyPropertyChanged(nameof(HighlightBoundaryOutlines));
    }

    public List<IUnit> UnitsToDeploy
    {
        get;
        private set
        {
            SetProperty(ref field, value);
            NotifyPropertyChanged(nameof(AreUnitsToDeployVisible));
        }
    } = [];

    public bool AreUnitsToDeployVisible => Game is not null
                                           && Game.CanActivePlayerAct
                                           && _presentation.PresentedPhaseStepState?.ActivePlayer.ControlType == PlayerControlType.Human
                                           && CurrentState is DeploymentState
                                           && UnitsToDeploy.Count > 0
                                           && SelectedUnit == null;

    public int Turn => _presentation.PresentedTurn;

    public string TurnPhaseName
    {
        get
        {
            var key = $"Phase_{_presentation.PresentedPhase}";
            return _localizationService.GetString(key);
        }
    }

    public string ActivePlayerName => _presentation.PresentedPhaseStepState?.ActivePlayer.Name ?? string.Empty;

    /// <summary>
    /// Indicates whether the active player is a local human player.
    /// </summary>
    public bool IsLocalPlayerTurn => Game is { } game
        && _presentation.PresentedPhaseStepState is
            { ActivePlayer: { Id: var playerId, ControlType: PlayerControlType.Human } }
        && game.LocalPlayers.Contains(playerId);

    /// <summary>
    /// Pending state-change announcements, in the order they should be shown. The banner control
    /// animates them one at a time and reports each one back through
    /// <see cref="TurnNotificationShownCommand"/>, which is what removes it.
    /// </summary>
    public ObservableCollection<TurnNotification> TurnNotifications => _turnNotifications.TurnNotifications;

    /// <summary>
    /// Invoked by the banner once a notification has finished animating.
    /// </summary>
    public ICommand TurnNotificationShownCommand => _turnNotifications.TurnNotificationShownCommand;

    public string ActivePlayerTint => _presentation.PresentedPhaseStepState?.ActivePlayer.Tint ?? "#FFFFFF";

    /// <summary>
    /// Records an initiative roll and announces the winner once the deciding round is complete.
    /// </summary>
    private void ProcessInitiativeRoll(DiceRolledCommand command)
    {
        if (Game is not { } game
            || game.Players.FirstOrDefault(p => p.Id == command.PlayerId) is not { } player)
            return;

        if (_initiativeTracker.Record(player, command.Roll, game.AlivePlayers) is not { } winner)
            return;

        _turnNotifications.AnnounceInitiativeWinner(winner);
    }

    public bool AreActionsMenuOffMap => _platformService.IsMobile;

    /// <summary>
    /// Returns the available actions for the current UI state, excluding the confirmation that the
    /// fixed player action pair already renders. Used to render action buttons near units on desktop
    /// and in a fixed position overlay on mobile.
    /// </summary>
    public IEnumerable<StateAction> AvailableActions
    {
        get
        {
            if (IsPresentationCatchingUp)
                return [];

            var originatingState = CurrentState;
            return originatingState.GetAvailableActions()
                .Where(action => !action.IsPrimaryAction)
                .Select(action => action with
                {
                    OnExecute = () =>
                    {
                        if (IsPresentationCatchingUp || !ReferenceEquals(CurrentState, originatingState))
                            return;
                        action.OnExecute();
                    }
                });
        }
    }

    public IImageService ImageService { get; }

    public IUnit? SelectedUnit
    {
        get => CurrentState.SelectedUnit;
        set
        {
            if (IsPresentationCatchingUp) return;
            if (value != null && !CurrentState.CanSelectUnit(value))
                return;
            CurrentState.HandleUnitSelectionFromList(value);
            NotifySelectedUnitChanged();
        }
    }

    public void NotifySelectedUnitChanged()
    {
        _playbackStreams.InvalidateUnitStates();
        NotifyPropertyChanged(nameof(SelectedUnit));
        NotifyPropertyChanged(nameof(AreUnitsToDeployVisible));
        NotifyPropertyChanged(nameof(IsRecordSheetButtonVisible));
        NotifyPropertyChanged(nameof(IsRecordSheetPanelVisible));
        NotifyPropertyChanged(nameof(IsNextAvailableUnitVisible));
        NotifyPropertyChanged(nameof(AnimatePreviewMovementDots));
        (SelectSquadUnitCommand as AsyncCommand<IUnit>)?.RaiseCanExecuteChanged();

        UpdateSelectedUnitEvents();

        // Update heat projection for a selected unit
        SelectedUnitHeatProjection.Unit = SelectedUnit;
    }

    public IUnit? Attacker =>
        (CurrentState as ICombatSelectionRoles)?.Attacker
        ?? (CurrentState as IPhysicalAttackDeclarationState)?.DeclarationAttacker;

    public void HandleHexSelection(Hex selectedHex)
    {
        if (IsPresentationCatchingUp) return;
        CurrentState.HandleHexSelection(selectedHex);
    }

    /// <summary>
    /// Resolves a click position in map content pixels to a hex and routes
    /// the selection to the current UI state.
    /// </summary>
    public void SelectHexAt(double x, double y)
    {
        if (Game?.BattleMap == null) return;
        var coords = HexCoordinatesPixelExtensions.FromPixel(x, y);
        var hex = Game.BattleMap.GetHexes()
            .FirstOrDefault(h => h.Coordinates == coords);
        if (hex != null)
            HandleHexSelection(hex);
    }

    private void ClearSelection()
    {
        SelectedUnit = null;
    }

    public string ActionInfoLabel => IsPresentationCatchingUp ? string.Empty : CurrentState.ActionLabel;
    public bool IsUserActionLabelVisible => !IsPresentationCatchingUp && CurrentState.IsActionRequired;

    public string PlayerActionLabel => IsPresentationCatchingUp ? string.Empty : CurrentState.PlayerActionLabel;

    public bool IsPlayerActionButtonVisible =>
        !IsPresentationCatchingUp && CurrentState.CanExecutePlayerAction;

    /// <summary>
    /// Whether the explicit Cancel belongs beside the primary action. It is only offered while the
    /// primary action is on screen and the state can actually cancel what it is confirming.
    /// </summary>
    public bool IsCancelActionButtonVisible =>
        IsPlayerActionButtonVisible && CurrentState.CanCancelAction;

    public void HandlePlayerAction()
    {
        if (IsPresentationCatchingUp) return;
        CurrentState.ExecutePlayerAction();
    }

    public void HandleCancelAction()
    {
        if (IsPresentationCatchingUp) return;
        CurrentState.CancelAction();

        // A cancellation can clear or replace the selected unit without going through the state
        // change that normally refreshes the selection bindings, so refresh them once it settles.
        NotifySelectedUnitChanged();
    }

    public HexRenderConfigurationViewModel HexConfiguration { get; }

    public bool IsCommandLogExpanded
    {
        get => _utilityPanels.IsCommandLogExpanded;
        set => _utilityPanels.IsCommandLogExpanded = value;
    }

    public bool IsRecordSheetExpanded
    {
        get => _utilityPanels.IsRecordSheetExpanded;
        set => _utilityPanels.IsRecordSheetExpanded = value;
    }

    public bool IsMapSettingsPanelVisible
    {
        get => _utilityPanels.IsMapSettingsPanelVisible;
        set => _utilityPanels.IsMapSettingsPanelVisible = value;
    }

    /// <summary>
    /// Gets whether the firing-arc legend should be visible over the map.
    /// </summary>
    public bool IsAttackOverlayVisible => CurrentState is WeaponsAttackState && Attacker != null;

    public bool IsRecordSheetButtonVisible => SelectedUnit != null && !IsRecordSheetExpanded;
    public bool IsRecordSheetPanelVisible => SelectedUnit != null && IsRecordSheetExpanded;

    /// <summary>
    /// Gets the units for the squad status bar: the active player's, including unavailable ones,
    /// while that player is a local human. Empty on a remote player's or a bot's turn.
    /// </summary>
    public IEnumerable<IUnit> LocalUnits => _squadNavigation.LocalUnits;

    public bool IsSquadStatusBarVisible => _squadNavigation.IsSquadStatusBarVisible;

    /// <summary>
    /// Gets whether a local unit is available for selection in the current phase.
    /// </summary>
    public bool IsNextAvailableUnitVisible => _squadNavigation.IsNextAvailableUnitVisible;

    public Task SelectNextAvailableUnit() => _squadNavigation.SelectNextAvailableUnit();

    public void SelectSquadUnit(IUnit? unit) => _squadNavigation.SelectSquadUnit(unit);

    /// <summary>
    /// Opens or closes the command log while keeping other utility panels exclusive.
    /// </summary>
    public void ToggleCommandLog() => _utilityPanels.ToggleCommandLog();

    public void ToggleRecordSheet() => _utilityPanels.ToggleRecordSheet();

    /// <summary>
    /// Opens or closes map settings while keeping other utility panels exclusive.
    /// </summary>
    public void ToggleMapSettings() => _utilityPanels.ToggleMapSettings();

    public IEnumerable<IUnit> Units => Game?.AlivePlayers.SelectMany(p => p.AliveUnits) ?? [];

    /// <summary>
    /// Gets the command that advances to the next available local unit.
    /// </summary>
    public ICommand NextAvailableUnitCommand => _squadNavigation.NextAvailableUnitCommand;

    /// <summary>
    /// Gets the command that selects the unit of a clicked squad tile. It cannot execute for a
    /// unit that is not available, which is what disables that unit's tile.
    /// </summary>
    public ICommand SelectSquadUnitCommand => _squadNavigation.SelectSquadUnitCommand;

    /// <summary>
    /// Callback used after successful squad navigation, without adding a separate map control.
    /// </summary>
    public Action<IUnit>? FocusUnit
    {
        get => _squadNavigation.FocusUnit;
        set => _squadNavigation.FocusUnit = value;
    }

    public IUiState CurrentState { get; private set; }

    public void ShowDirectionSelector(HexCoordinates position, IEnumerable<HexDirection> availableDirections)
    {
        DirectionSelectorPosition = position;
        AvailableDirections = availableDirections;
        IsDirectionSelectorVisible = true;
        NotifyStateChanged();
    }

    public void HideDirectionSelector()
    {
        IsDirectionSelectorVisible = false;
        AvailableDirections = null;
    }

    public void ShowMovementPath(MovementPath? path)
    {
        HideMovementPath();
        if (path == null || path.TotalCost == 0)
        {
            return;
        }

        _movementPreviewUnitId = (CurrentState as MovementState)?.Session.SelectedUnit?.Id;
        var segments = path.Segments.Select(p => new PathSegmentViewModel(p)).ToList();
        MovementPath = segments;
        NotifyPropertyChanged(nameof(AnimatePreviewMovementDots));
    }

    public void HideMovementPath()
    {
        _movementPreviewUnitId = null;
        MovementPath = null;
        NotifyPropertyChanged(nameof(AnimatePreviewMovementDots));
    }

    /// <summary>
    /// List of UI events for the selected unit
    /// </summary>
    public IReadOnlyList<UiEventViewModel> SelectedUnitEvents => _selectedUnitEvents;

    /// <summary>
    /// Updates the list of UI events for the selected unit
    /// </summary>
    private void UpdateSelectedUnitEvents()
    {
        if (SelectedUnit == null)
        {
            _selectedUnitEvents = [];
        }
        else
        {
            _selectedUnitEvents = [.. SelectedUnit.Events.Select(e => new UiEventViewModel(e, _localizationService))];
        }

        NotifyPropertyChanged(nameof(SelectedUnitEvents));
    }

    /// <summary>
    /// Shows the body part selector for aimed shots
    /// </summary>
    public void ShowAimedShotLocationSelector(AimedShotLocationSelectorViewModel aimedShotLocationSelector)
    {
        UnitPartSelector = aimedShotLocationSelector;
        IsUnitPartSelectorVisible = true;
    }

    /// <summary>
    /// Hides the body part selector
    /// </summary>
    public void HideAimedShotLocationSelector()
    {
        UnitPartSelector = null;
        IsUnitPartSelectorVisible = false;
    }

    /// <summary>
    /// Command to hide the body part selector
    /// </summary>
    public ICommand HideBodyPartSelectorCommand { get; }

    /// <summary>
    /// Command that asks for confirmation and leaves the game. Forwards to the session lifecycle.
    /// </summary>
    public ICommand LeaveGameCommand => _sessionLifecycle.LeaveGameCommand;

    /// <summary>
    /// Registers the connector that owns a joined client's connection so the session lifecycle
    /// disconnects it and releases its background lifetime when the game is left or ends.
    /// </summary>
    internal void AttachGuestGameConnector(IGameConnector gameConnector) =>
        _sessionLifecycle.SetGuestGameConnector(gameConnector);

    /// <summary>
    /// Callback provided by the view to capture the current map as PNG bytes.
    /// Returns (PngBytes, WidthPixels, HeightPixels).
    /// </summary>
    public Func<Task<(byte[] PngBytes, int WidthPixels, int HeightPixels)>>? CaptureMap
    {
        get => _mapExport.CaptureMap;
        set => _mapExport.CaptureMap = value;
    }

    /// <summary>
    /// Callback provided by the view to center the map viewport.
    /// </summary>
    public Action? CenterMap
    {
        get => _mapExport.CenterMap;
        set => _mapExport.CenterMap = value;
    }

    public IAsyncCommand CenterMapCommand => _mapExport.CenterMapCommand;

    public IAsyncCommand ExportMapToPdfCommand => _mapExport.ExportMapToPdfCommand;

    public bool CanExportPdf => _mapExport.CanExportPdf;

    public ITerrainAssetService TerrainAssetService { get; }

    public ITerrainBitmaskService? TerrainBitmaskService { get; }

    public IScheduler Scheduler => _dispatcherService.Scheduler;

    private Task ProcessGameEnded(GameEndedCommand command) =>
        _sessionLifecycle.ProcessGameEnded(command);

    /// <summary>
    /// Navigates away from the finished game. Forwards to the session lifecycle, which owns the
    /// end-game flow.
    /// </summary>
    public Task NavigateToEndGame() => _sessionLifecycle.NavigateToEndGame();

    public void Dispose()
    {
        HexConfiguration.PropertyChanged -= _hexConfigurationChangedHandler;
        ConnectionStatus.PropertyChanged -= OnConnectionStatusPropertyChanged;
        ConnectionStatus.Dispose();
        _commandFeedback.PropertyChanged -= OnCommandFeedbackPropertyChanged;
        _commandFeedback.Detach();
        _utilityPanels.PropertyChanged -= OnUtilityPanelsPropertyChanged;
        _sessionLifecycle.PropertyChanged -= OnSessionLifecyclePropertyChanged;
        _pendingCommandsSubscription?.Dispose();
        _pendingCommandsSubscription = null;
        _presentation.Detach();
        ResetPresentation();
        _playbackStreams.Dispose();
        _highlights.Dispose();
        if (Game is { IsDisposed: false })
        {
            Game.Dispose();
        }

        _sessionLifecycle.StopHostingOnDispose();

        GC.SuppressFinalize(this);
    }

    public override void AttachHandlers()
    {
        base.AttachHandlers();
        // Restore game/command subscriptions if the view was re-attached
        // (e.g. re-navigation recreated the view and DetachHandlers disposed them).
        SubscribeToGameChanges();
        if (_connectionStatusSource != null)
        {
            ConnectionStatus.Subscribe(_connectionStatusSource, Scheduler);
        }

        if (_hexConfigurationChangedHandler != null)
        {
            HexConfiguration.PropertyChanged += _hexConfigurationChangedHandler;
        }
    }

    public override void DetachHandlers()
    {
        HexConfiguration.PropertyChanged -= _hexConfigurationChangedHandler;
        base.DetachHandlers();
        _pendingCommandsSubscription?.Dispose();
        _pendingCommandsSubscription = null;
        _presentation.Detach();
        _commandFeedback.Detach();
        ResetPresentation();
        ConnectionStatus.Subscribe(null, Scheduler);
    }
}
