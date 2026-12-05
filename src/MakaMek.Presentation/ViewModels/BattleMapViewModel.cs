using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.Reactive.Concurrency;
using System.Reactive.Linq;
using System.Reactive.Subjects;
using System.Windows.Input;
using AsyncAwaitBestPractices;
using AsyncAwaitBestPractices.MVVM;
using Microsoft.Extensions.Logging;
using Sanet.MakaMek.Assets.Services;
using Sanet.MakaMek.Core.Data.Game;
using Sanet.MakaMek.Core.Data.Game.Commands;
using Sanet.MakaMek.Core.Data.Game.Commands.Client;
using Sanet.MakaMek.Core.Data.Game.Commands.Server;
using Sanet.MakaMek.Core.Data.Game.Mechanics.PhysicalAttacks;
using Sanet.MakaMek.Core.Models.Game;
using Sanet.MakaMek.Core.Models.Game.Mechanics.PhysicalAttack;
using Sanet.MakaMek.Core.Models.Game.Phases;
using Sanet.MakaMek.Core.Models.Game.Players;
using Sanet.MakaMek.Core.Models.Game.Rules;
using Sanet.MakaMek.Core.Models.Units;
using Sanet.MakaMek.Core.Models.Units.Components.Weapons;
using Sanet.MakaMek.Core.Services.Transport;
using Sanet.Localization;
using Sanet.MakaMek.Map.Models;
using Sanet.MakaMek.Map.Models.Highlights;
using Sanet.MakaMek.Map.Services;
using Sanet.MakaMek.Presentation.Models.Combat;
using Sanet.MakaMek.Presentation.Models.Logger;
using Sanet.MakaMek.Presentation.Models.Movement;
using Sanet.MakaMek.Presentation.Models.Presentation;
using Sanet.MakaMek.Presentation.Models.Settings;
using Sanet.MakaMek.Presentation.UiStates;
using Sanet.MakaMek.Presentation.ViewModels.Settings;
using Sanet.MakaMek.Presentation.ViewModels.Wrappers;
using Sanet.MakaMek.Services;
using Sanet.MVVM.Core.Models;
using Sanet.MVVM.Core.ViewModels;


namespace Sanet.MakaMek.Presentation.ViewModels;

/// <summary>
/// Border outline rendering data for a highlighted hex.
/// </summary>
/// <param name="EdgeMask">The 6-bit edge mask to draw.</param>
/// <param name="HighlightType">The highlight the outline belongs to; the renderer resolves its themed brush.</param>
/// <param name="Thickness">The outline stroke thickness.</param>
public sealed record HighlightBoundaryOutline(byte EdgeMask, IHexHighlightType HighlightType, double Thickness);

public class BattleMapViewModel : BaseViewModel, IDisposable
{
    private IClientGame? _game;
    private IDisposable? _gameSubscription;
    private IDisposable? _commandSubscription;
    private readonly Subject<MoveUnitCommand> _unitMoveCommands = new();
    private readonly Subject<UnitPlaybackInterruption> _playbackInterruptions = new();
    private readonly Subject<WeaponAttackVisualRequest> _weaponAttackVisuals = new();
    private readonly HashSet<Guid> _shownWeaponResolutions = [];
    private bool _playbackStreamsDisposed;
    /// <summary>
    /// Coordinates phase animations with the command stream. A single deadline replaces per-animation
    /// bookkeeping: commands that would advance the phase wait until the configured animation time
    /// has elapsed, so a broken animation can never block the game forever.
    /// </summary>
    private readonly PhaseAnimationGate _phaseGate = new();
    private IDisposable? _phaseReleaseSchedule;
    private (int Turn, PhaseNames Phase, PhaseStepState? State)? _deferredGameState;
    private bool _isProcessingCommand;
    private bool _isResettingPresentation;

    /// <summary>Monotonic clock, so system time changes cannot stretch or skip the wait.</summary>
    private static long NowMilliseconds => Environment.TickCount64;
    /// <summary>
    /// The turn/phase/active player the presentation has actually applied. While an animation runs,
    /// the game may already be in the next phase; the status bar reads this snapshot so it keeps
    /// describing the phase the player is still watching.
    /// </summary>
    private int _presentedTurn;
    private PhaseNames _presentedPhase = PhaseNames.Start;
    private PhaseStepState? _presentedPhaseStepState;
    private readonly IObservable<ConnectionStatus>? _connectionStatusSource;
    private readonly ObservableCollection<string> _commandLog = [];
    private readonly ILocalizationService _localizationService;
    private readonly IDispatcherService _dispatcherService;
    private readonly IPlatformService _platformService;
    private readonly ICombatUiStateFactory _combatUiStateFactory;
    private readonly IPdfExportService? _pdfExportService;
    private readonly IFileService? _fileService;
    private readonly GamePresentationService? _gamePresentation;
    private List<UiEventViewModel> _selectedUnitEvents = [];
    private readonly PropertyChangedEventHandler? _hexConfigurationChangedHandler;
    /// <summary>
    /// The latest roll of each player, kept only to report the roll that decided initiative.
    /// </summary>
    private readonly Dictionary<Guid, int> _initiativeRolls = [];
    /// <summary>
    /// The initiative rolls of the turn, re-rolls included, ordered the way the server orders them:
    /// the first round settles who leads and a re-roll only breaks the tie it was called for.
    /// </summary>
    private readonly InitiativeOrder _initiativeOrder = new();
    /// <summary>
    /// The players whose roll decides the round being resolved: everyone alive for the first round,
    /// the players tied at the previous highest roll for every re-roll after that.
    /// </summary>
    private IReadOnlyList<IPlayer> _initiativeRoundRollers = [];
    private bool _initiativeWinnerAnnounced;

    /// <summary>
    /// The phase as of the command currently being processed, which is not the same thing as
    /// <see cref="IClientGame.TurnPhase"/>. Commands are delivered through ObserveOn, so a handler
    /// runs after the command arrived, and the server publishes a whole phase worth of commands in
    /// one synchronous burst: by the time a deferred handler runs, the live phase has often moved
    /// on. Anything in ProcessCommand that needs to know "which phase was this command part of"
    /// must read this, not the game.
    /// </summary>
    private PhaseNames? _commandStreamPhase;
    private IClientGame? _commandFeedbackGame;

    private Dictionary<HexCoordinates, HighlightBoundaryOutline> _highlightBoundaryOutlines =
        new Dictionary<HexCoordinates, HighlightBoundaryOutline>();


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

    public List<WeaponAttackIndicatorViewModel>? WeaponAttackIndicators
    {
        get;
        private set => SetProperty(ref field, value);
    }

    /// <summary>
    /// The physical attacks declared for the current turn and not yet fully resolved. One entry per
    /// attacker because a unit declares at most one physical attack per turn.
    /// </summary>
    public List<PhysicalAttackIndicatorViewModel>? PhysicalAttackIndicators
    {
        get;
        private set => SetProperty(ref field, value);
    }

    /// <summary>
    /// Boundary outlines for the current highlighted coordinate group.
    /// </summary>
    public IReadOnlyDictionary<HexCoordinates, HighlightBoundaryOutline> HighlightBoundaryOutlines =>
        _highlightBoundaryOutlines;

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

    public ICommand HideSurfaceSelectorCommand => new AsyncCommand(() =>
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
        IRulesProvider rulesProvider,
        IPlatformService platformService,
        ICombatUiStateFactory combatUiStateFactory,
        ICommandPublisher commandPublisher,
        ILogger<BattleMapViewModel> logger,
        IPdfExportService? pdfExportService = null,
        IFileService? fileService = null,
        ITerrainBitmaskService? terrainBitmaskService = null,
        IUnitSpriteService? unitSpriteService = null,
        GamePresentationService? gamePresentation = null)
    {
        ImageService = imageService;
        TerrainAssetService = terrainAssetService;
        TerrainBitmaskService = terrainBitmaskService;
        UnitSpriteService = unitSpriteService;
        _combatUiStateFactory = combatUiStateFactory;
        _localizationService = localizationService;
        _dispatcherService = dispatcherService;
        _platformService = platformService;
        _pdfExportService = pdfExportService;
        _fileService = fileService;
        _gamePresentation = gamePresentation;
        CurrentState = new IdleState();
        HideBodyPartSelectorCommand = new AsyncCommand(() =>
        {
            HideAimedShotLocationSelector();
            return Task.CompletedTask;
        });
        HeatProjection = new HeatProjectionViewModel(_localizationService, rulesProvider);
        SelectedUnitHeatProjection = new HeatProjectionViewModel(_localizationService, rulesProvider);
        LeaveGameCommand = new AsyncCommand(LeaveGame);
        NextAvailableUnitCommand = new AsyncCommand(SelectNextAvailableUnit);
        SelectSquadUnitCommand = new AsyncCommand<IUnit>(unit =>
        {
            SelectSquadUnit(unit);
            return Task.CompletedTask;
        }, parameter => parameter is IUnit unit && IsUnitAvailableForNavigation(unit));
        TurnNotificationShownCommand = new AsyncCommand<TurnNotification>(notification =>
        {
            if (notification != null)
                TurnNotifications.Remove(notification);
            return Task.CompletedTask;
        });
        SurfaceSelectedCommand = new AsyncCommand<HexSurface>(surface =>
        {
            if (IsPresentationCatchingUp) return Task.CompletedTask;
            SurfaceSelector?.SelectSurface(surface);
            return Task.CompletedTask;
        });
        DirectionSelectedCommand = new AsyncCommand<HexDirection>(direction =>
        {
            if (IsPresentationCatchingUp) return Task.CompletedTask;
            CurrentState.HandleFacingSelection(direction);
            return Task.CompletedTask;
        });
        HexConfiguration = new HexRenderConfigurationViewModel();
        _hexConfigurationChangedHandler = (_, _) => NotifyPropertyChanged(nameof(HexConfiguration));
        HexConfiguration.PropertyChanged += _hexConfigurationChangedHandler;
        ConnectionStatus = new ConnectionStatusViewModel(null, Scheduler, logger);
        _connectionStatusSource = commandPublisher.Adapter.ConnectionStatusChanges;
        ConnectionStatus.PropertyChanged += OnConnectionStatusPropertyChanged;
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
            HandleTransportClosed();
        }
    }

    private void HandleTransportClosed()
    {
        if (Game == null || IsGameOver) return;
        IsGameOver = true;
        GameEndReason = GameEndReason.HostDisconnected;
        NotifyStateChanged();
        ShowTransportClosedDialogAsync()
            .SafeFireAndForget(ex => Game?.Logger.LogErrorShowingTransportClosedDialog(ex));
    }

    private async Task ShowTransportClosedDialogAsync()
    {
        var okAction = new UiAction
        {
            Title = _localizationService.GetString("Dialog_Ok")
        };

        var selectedAction = await NavigationService.AskForActionAsync(
            _localizationService.GetString("Dialog_GameInterrupted_Title"),
            _localizationService.GetString("Dialog_GameInterrupted_Message"),
            okAction);

        if (selectedAction != okAction) return;

        await GoToMainMenu();
    }

    private async Task LeaveGame()
    {
        // Show confirmation dialog
        var yesAction = new UiAction
        {
            Title = _localizationService.GetString("Dialog_Yes")
        };

        var noAction = new UiAction
        {
            Title = _localizationService.GetString("Dialog_No")
        };

        var selectedAction = await NavigationService.AskForActionAsync(
            _localizationService.GetString("Dialog_LeaveGame_Title"),
            _localizationService.GetString("Dialog_LeaveGame_Message"),
            yesAction,
            noAction);

        // If the user didn't select "Yes", cancel the operation
        if (selectedAction != yesAction)
        {
            return;
        }

        // Send PlayerLeftCommand for each local player
        if (Game != null)
        {
            foreach (var playerId in Game.LocalPlayers)
            {
                if (Game == null || Game.IsDisposed) return;
                Game.LeaveGame(playerId);
            }

            // Small delay to allow command to be sent
            await Task.Delay(100);
        }

        await GoToMainMenu();
    }

    public IClientGame? Game
    {
        get => _game;
        set
        {
            CommandFeedbackLabel = null;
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
    public bool IsPhaseAnimationActive => _phaseGate.IsActive(NowMilliseconds);

    /// <summary>
    /// True while the presentation is holding back at least one command so the board can finish its
    /// phase animation. Input is refused in this window because the game has already moved on to a
    /// phase the player cannot see yet.
    /// </summary>
    public bool IsPresentationCatchingUp => _phaseGate.IsCatchingUp;

    /// <summary>
    /// The phase-step state a UI state must be built for: the presented snapshot, because that is
    /// the phase the player sees, falling back to the live state before the first snapshot was
    /// captured. A queued change can have advanced the live game past the snapshot, so the two must
    /// not be mixed when a state captures its active player.
    /// </summary>
    internal PhaseStepState? TransitionPhaseStepState => _presentedPhaseStepState ?? Game?.PhaseStepState;

    /// <summary>
    /// Movement commands, already delivered on the UI dispatcher, for unit controls to animate along
    /// their path. Only published while the user has unit animations enabled, because playback needs
    /// MMUX v2 sprite packages. Subscribers must not treat this as state: the unit model already holds
    /// the destination.
    /// </summary>
    public IObservable<MoveUnitCommand> UnitMoveCommands => _unitMoveCommands.AsObservable();

    /// <summary>
    /// Length of one movement playback, from the user's settings. Units move instantly while unit
    /// animations are disabled because no playback command is published in that case.
    /// </summary>
    public TimeSpan UnitAnimationDuration =>
        _gamePresentation?.UnitAnimation.Duration
        ?? UnitAnimationSettings.Default.Duration;

    /// <summary>
    /// Placement changes that must cancel a running movement playback: displacement, skid, fall,
    /// stand-up, and the reset published when the game or the view is replaced.
    /// </summary>
    public IObservable<UnitPlaybackInterruption> UnitPlaybackInterruptions =>
        _playbackInterruptions.AsObservable();

    /// <summary>
    /// Resolved weapon attacks that should be shown as a board effect. Only published while unit
    /// animations are enabled and the weapon has a ranged visual family; the platform layer still
    /// checks that the package carries the MMUX v2 part metadata the effect needs.
    /// </summary>
    public IObservable<WeaponAttackVisualRequest> WeaponAttackVisuals =>
        _weaponAttackVisuals.AsObservable();

    /// <summary>
    /// Gets the latest server rejection message for display without opening the command log.
    /// </summary>
    public string? CommandFeedbackLabel
    {
        get;
        private set
        {
            var changed = !string.Equals(field, value, StringComparison.Ordinal);
            SetProperty(ref field, value);
            if (changed)
                NotifyPropertyChanged(nameof(IsCommandFeedbackVisible));
        }
    }

    /// <summary>
    /// Gets whether a command rejection should be shown in the turn-status area.
    /// </summary>
    public bool IsCommandFeedbackVisible => !string.IsNullOrWhiteSpace(CommandFeedbackLabel);

    public bool IsGameOver
    {
        get;
        private set => SetProperty(ref field, value);
    }

    public GameEndReason GameEndReason
    {
        get;
        private set => SetProperty(ref field, value);
    }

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
    /// Closes the declaration dialog and returns to target selection, keeping the attacker.
    /// </summary>
    public void ClosePhysicalAttackDeclarationCommand()
    {
        (CurrentState as IPhysicalAttackDeclarationState)?.CloseDeclaration();
    }

    private void SubscribeToGameChanges()
    {
        _gameSubscription?.Dispose();
        _commandSubscription?.Dispose();
        UnsubscribeFromCommandFeedback();
        ResetPresentation();

        if (Game is null) return;

        _commandFeedbackGame = Game;
        _commandFeedbackGame.CommandTimedOut += OnCommandTimedOut;
        _commandFeedbackGame.CommandRejectedLocally += OnCommandRejectedLocally;

        _commandStreamPhase = Game.TurnPhase;
        CapturePresentedGameState();
        _commandSubscription = Game.Commands
            .ObserveOn(_dispatcherService.Scheduler)
            .Subscribe(OnCommandReceived);

        _gameSubscription = Game.TurnChanges
            .StartWith(Game.Turn)
            .CombineLatest(Game.PhaseChanges.StartWith(Game.TurnPhase),
                Game.PhaseStepChanges.StartWith(Game.PhaseStepState),
                (turn, phase, state) => (turn, phase, state))
            .ObserveOn(_dispatcherService.Scheduler)
            .Subscribe(state =>
            {
                if (_phaseGate.ShouldHoldGameState(NowMilliseconds))
                {
                    _deferredGameState = state;
                    return;
                }

                ApplyGameStateChange(state);
            });
    }

    /// <summary>
    /// Detaches the game event behind the command feedback. Safe to call more than once, and
    /// called from every teardown path so a detached view model never outlives its subscription.
    /// </summary>
    private void UnsubscribeFromCommandFeedback()
    {
        if (_commandFeedbackGame != null)
        {
            _commandFeedbackGame.CommandTimedOut -= OnCommandTimedOut;
            _commandFeedbackGame.CommandRejectedLocally -= OnCommandRejectedLocally;
        }
        _commandFeedbackGame = null;
    }

    /// <summary>
    /// Reports a command the client refused to send. These never reach the server, so no
    /// <see cref="ErrorCommand"/> comes back and this is the only way the player sees them.
    /// </summary>
    private void OnCommandRejectedLocally(ErrorCode errorCode)
    {
        _dispatcherService.RunOnUIThread(() =>
        {
            CommandFeedbackLabel = string.Format(
                CultureInfo.InvariantCulture,
                _localizationService.GetString("BattleMap_CommandRejected"),
                _localizationService.GetString($"Command_Error_{errorCode}"));
        });
    }

    private void OnCommandTimedOut()
    {
        _dispatcherService.RunOnUIThread(() =>
        {
            CommandFeedbackLabel = _localizationService.GetString("BattleMap_CommandTimedOut");
        });
    }

    private void OnCommandReceived(IGameCommand command)
    {
        if (Game == null) return;

        ReleasePhaseAnimationIfDue();

        if (_phaseGate.ShouldDefer(command, NowMilliseconds))
        {
            _phaseGate.Enqueue(command);
            NotifyStateChanged();
            SchedulePhaseAnimationRelease();
            return;
        }

        _isProcessingCommand = true;
        try
        {
            ProcessCommand(command);
        }
        finally
        {
            _isProcessingCommand = false;
        }

        ReleaseDeferredPresentation();
    }

    private void ProcessCommand(IGameCommand command)
    {
        if (Game != null)
        {
            var formattedCommand = command.Render(_localizationService, Game);
            _commandLog.Add(formattedCommand);
            NotifyPropertyChanged(nameof(CommandLog));

            if (command is ErrorCommand)
            {
                CommandFeedbackLabel = string.Format(
                    CultureInfo.InvariantCulture,
                    _localizationService.GetString("BattleMap_CommandRejected"),
                    formattedCommand);
            }
            else if (CommandFeedbackLabel != null)
            {
                CommandFeedbackLabel = null;
            }
        }

        PublishPlaybackEvents(command);

        switch (command)
        {
            case TurnIncrementedCommand turnCommand:
                ResetInitiativeTracking();
                AnnounceTurn(turnCommand.TurnNumber);
                break;
            case ChangePhaseCommand phaseCommand:
                TrackPhaseChange(phaseCommand.Phase);
                AnnouncePhase(phaseCommand.Phase);
                break;
            case ChangeActivePlayerCommand { PlayerId: { } activePlayerId }:
                AnnounceActivePlayerIfActing(activePlayerId);
                break;
            case DiceRolledCommand diceRolledCommand when _commandStreamPhase == PhaseNames.Initiative:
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
            CapturePresentedGameState();
            UpdateGamePhase();
        }

        RemoveVoidedMovementAttackIndicators();
        NotifyStateChanged();
    }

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
        if (_commandStreamPhase == PhaseNames.PhysicalAttackResolution)
            ClearPhysicalAttackIndicators();
        _commandStreamPhase = phase;
        if (phase == PhaseNames.Initiative)
            _announcedActivePlayerId = null;
    }

    /// <summary>
    /// Announces an active-player change only in a phase where the player actually acts.
    /// Initiative assigns each roller as active, but nobody acts there; announcing those would
    /// queue "your turn" banners that drain after the movement phase has already started.
    /// </summary>
    private void AnnounceActivePlayerIfActing(Guid playerId)
    {
        if (_commandStreamPhase == PhaseNames.Initiative) return;
        AnnounceActivePlayer(playerId);
    }

    /// <summary>
    /// Replays the commands that arrived while the phase animation was playing, then applies the
    /// newest game state they led to. Stops again if a replayed animation command arms a new deadline.
    /// </summary>
    private void ReleaseDeferredPresentation()
    {
        if (_isProcessingCommand || _isResettingPresentation || _phaseGate.IsActive(NowMilliseconds))
            return;

        var wasCatchingUp = _phaseGate.IsCatchingUp;

        while (_phaseGate.TryDequeue(out var command) && command is not null)
        {
            _isProcessingCommand = true;
            try
            {
                ProcessCommand(command);
            }
            finally
            {
                _isProcessingCommand = false;
            }

            if (_phaseGate.IsActive(NowMilliseconds))
            {
                SchedulePhaseAnimationRelease();
                return;
            }
        }

        _phaseGate.FinishCatchUp();

        if (_deferredGameState is { } gameState)
        {
            _deferredGameState = null;
            ApplyGameStateChange(gameState);
            return;
        }

        // The catch-up can end without a new game state (an active player or turn change need not
        // publish one). Refresh the dependent action bindings they were suppressed for.
        if (wasCatchingUp)
            NotifyStateChanged();
    }

    private void ApplyGameStateChange((int Turn, PhaseNames Phase, PhaseStepState? State) state)
    {
        _presentedTurn = state.Turn;
        _presentedPhase = state.Phase;
        // Initiative never publishes a phase-step change: its step is captured from the live game
        // when an assignment arrives. A snapshot taken before that assignment still carries the
        // previous phase's step, so applying it would revert the player the presentation shows.
        // Initiative never publishes a phase-step change: its step is captured from the live game
        // when an assignment arrives. A snapshot taken before that assignment still carries the
        // previous phase's step, so applying it would revert the player the presentation shows.
        _presentedPhaseStepState = state.Phase == PhaseNames.Initiative
            ? Game?.PhaseStepState
            : state.State;

        ClearSelection();
        UpdateGamePhase();
        NotifyStateChanged();
    }

    /// <summary>
    /// Takes the current game state as the one the presentation shows. Used on attach and for the
    /// Initiative phase, which never publishes a phase-step change of its own.
    /// </summary>
    private void CapturePresentedGameState()
    {
        _presentedTurn = Game?.Turn ?? 0;
        _presentedPhase = Game?.TurnPhase ?? PhaseNames.Start;
        _presentedPhaseStepState = Game?.PhaseStepState;
    }

    /// <summary>
    /// Called by a phase animation source when its playback actually starts: movement today, weapon
    /// fire later. Ambient animation (damage smoke and similar) must not call this. The configured
    /// duration is the only input and there is no completion report, so a broken animation can only
    /// delay the presentation by this bounded amount.
    /// </summary>
    public void NotifyPhaseAnimationStarted(TimeSpan duration)
    {
        if (_isResettingPresentation) return;
        _phaseGate.Arm(NowMilliseconds, duration);

        // A phase command may already be waiting. Extend its timer to the new deadline; otherwise
        // the next command that waits will start the timer when it is queued.
        if (_phaseGate.IsCatchingUp)
            SchedulePhaseAnimationRelease();
    }

    /// <summary>
    /// Releases queued commands once the deadline has passed. Safe to call more than once: a newer
    /// animation may have moved the deadline forward, in which case this does nothing.
    /// </summary>
    private void ReleasePhaseAnimationIfDue()
    {
        if (!_phaseGate.IsDue(NowMilliseconds))
        {
            // A timer may fire a little early on a coarse clock; keep the queued commands waiting.
            if (!_isResettingPresentation && _phaseGate.IsCatchingUp)
                SchedulePhaseAnimationRelease();
            return;
        }

        _phaseReleaseSchedule?.Dispose();
        _phaseReleaseSchedule = null;
        _phaseGate.ClearDeadline();
        ReleaseDeferredPresentation();
    }

    /// <summary>
    /// Schedules one release at the current deadline. Overlapping animations extend the deadline
    /// and the previous schedule is replaced, so there is never more than one timer.
    /// </summary>
    private void SchedulePhaseAnimationRelease()
    {
        _phaseReleaseSchedule?.Dispose();
        _phaseReleaseSchedule = null;

        if (_phaseGate.Remaining(NowMilliseconds) is not { } remaining) return;

        if (remaining <= TimeSpan.Zero)
        {
            ReleasePhaseAnimationIfDue();
            return;
        }

        // The release is a clock timer, not UI work. Run it on the default scheduler so a blocking
        // test/UI scheduler cannot stretch it, then marshal the actual release back to the UI thread.
        _phaseReleaseSchedule = System.Reactive.Concurrency.Scheduler.Default.Schedule(
            remaining,
            () => _dispatcherService.RunOnUIThread(ReleasePhaseAnimationIfDue));
    }

    /// <summary>Test seam: pretends the configured animation time has elapsed.</summary>
    internal void ExpirePhaseAnimationDeadline()
    {
        _phaseReleaseSchedule?.Dispose();
        _phaseReleaseSchedule = null;
        _phaseGate.ClearDeadline();
        ReleaseDeferredPresentation();
    }

    /// <summary>
    /// Forwards playback-relevant commands to the unit controls. Movement commands animate along their
    /// path; placement-changing commands cancel a playback that the model has already superseded.
    /// </summary>
    private void PublishPlaybackEvents(IGameCommand command)
    {
        if (_playbackStreamsDisposed) return;

        switch (command)
        {
            case MoveUnitCommand { MovementPath.Count: > 0 } move
                when _gamePresentation?.UnitAnimation.IsEnabled == true
                     && move.MovementType != MovementType.StandingStill:
                _unitMoveCommands.OnNext(move);
                break;
            case DisplaceUnitCommand displacement:
                _playbackInterruptions.OnNext(new UnitPlaybackInterruption(displacement.UnitId));
                break;
            case DfaLandingCommand landing:
                _playbackInterruptions.OnNext(new UnitPlaybackInterruption(landing.UnitId));
                break;
            case MechSkidCommand skid:
                _playbackInterruptions.OnNext(new UnitPlaybackInterruption(skid.UnitId));
                break;
            // A fall command is also published when the piloting skill roll succeeds and the mech
            // stays upright; only a real fall changes its place on the board.
            case MechFallCommand { DamageData: not null } fall:
                _playbackInterruptions.OnNext(new UnitPlaybackInterruption(fall.UnitId));
                break;
            case MechStandUpCommand standUp:
                _playbackInterruptions.OnNext(new UnitPlaybackInterruption(standUp.UnitId));
                break;
        }
    }

    /// <summary>
    /// Cancels every running presentation animation and drops queued commands; called when the game
    /// or the view is replaced.
    /// </summary>
    private void ResetPresentation()
    {
        _phaseReleaseSchedule?.Dispose();
        _phaseReleaseSchedule = null;
        _phaseGate.Reset();
        _deferredGameState = null;
        _shownWeaponResolutions.Clear();

        if (_playbackStreamsDisposed) return;

        _isResettingPresentation = true;
        try
        {
            _playbackInterruptions.OnNext(UnitPlaybackInterruption.ResetAll);
        }
        finally
        {
            _isResettingPresentation = false;
            // Controls may report a start while they cancel; the reset above is authoritative.
            _phaseGate.Reset();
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

        var attacker = Game.Players
            .SelectMany(p => p.Units)
            .FirstOrDefault(u => u.Id == command.UnitId);

        if (attacker?.Position == null || attacker.Owner == null) return;

        // Initialize the collection if it's null
        WeaponAttackIndicators ??= [];

        // Dictionary to track offsets per target
        var targetOffsets = new Dictionary<Guid, int>();

        var newIndicators = command.WeaponTargets
            .Select(wt =>
            {
                var assignment = wt.Weapon.Assignments.Count > 0 ? wt.Weapon.Assignments[0] : null;
                if (assignment is null) return null;

                var target = Game.Players
                    .SelectMany(p => p.Units)
                    .FirstOrDefault(u => u.Id == wt.TargetId);

                if (target?.Position == null) throw new InvalidOperationException("The target should be deployed");

                // Get or initialize offset for this target
                var offset = targetOffsets.GetValueOrDefault(target.Id, 5);

                // Initial offset for new target
                // Get the actual weapon from the attacker
                var weapon = attacker.GetMountedComponentAtLocation<Weapon>(
                    assignment.Location,
                    assignment.FirstSlot);

                if (weapon == null) throw new InvalidOperationException("The weapon is not found");

                var indicator = new WeaponAttackIndicatorViewModel
                {
                    From = attacker.Position!.Coordinates,
                    To = target.Position!.Coordinates,
                    Weapon = weapon,
                    AttackerTint = attacker.Owner.Tint,
                    LineOffset = offset,
                    TargetId = target.Id
                };

                // Increment and save offset for this target
                targetOffsets[target.Id] = offset + 5;

                return indicator;
            })
            .Where(indicator => indicator is not null)
            .Select(indicator => indicator!)
            .ToList();

        WeaponAttackIndicators.AddRange(newIndicators);
        NotifyPropertyChanged(nameof(WeaponAttackIndicators));
    }

    private void ProcessWeaponAttackResolution(WeaponAttackResolutionCommand command)
    {
        RemoveWeaponAttackIndicator(command);
        PublishWeaponAttackVisual(command);
    }

    /// <summary>
    /// Removes the declaration badge a resolution replaces. The visual is published separately so
    /// an animation still runs when the declaration was never shown on this client.
    /// </summary>
    private void RemoveWeaponAttackIndicator(WeaponAttackResolutionCommand command)
    {
        if (Game == null || WeaponAttackIndicators == null || WeaponAttackIndicators.Count == 0) return;

        var assignment = command.WeaponData.Assignments.Count > 0 ? command.WeaponData.Assignments[0] : null;
        if (assignment is null) return;

        var indicatorsToRemove = WeaponAttackIndicators
            .Where(indicator =>
                indicator.Weapon.SlotAssignments.Count > 0
                && indicator.Weapon.SlotAssignments[0] is { } slotAssignment
                && slotAssignment.Location == assignment.Location
                && slotAssignment.FirstSlot == assignment.FirstSlot
                && indicator.TargetId == command.TargetId)
            .ToList();

        if (indicatorsToRemove.Count == 0) return;

        foreach (var indicator in indicatorsToRemove)
        {
            WeaponAttackIndicators.Remove(indicator);
        }

        NotifyPropertyChanged(nameof(WeaponAttackIndicators));
    }

    /// <summary>
    /// Turns a resolution into the request the board uses to draw an attack. The gate is armed by
    /// the view only after it has confirmed the units carry the v2 part metadata the effect needs.
    /// </summary>
    private void PublishWeaponAttackVisual(WeaponAttackResolutionCommand command)
    {
        if (Game == null || _gamePresentation?.UnitAnimation.IsEnabled != true) return;
        if (command.WeaponData.Assignments.Count == 0) return;
        if (!_shownWeaponResolutions.Add(command.ResolutionId)) return;

        var style = command.WeaponData.Type.Resolve();
        if (style is null) return;

        var units = Game.Players.SelectMany(player => player.Units).ToList();
        var attacker = units.FirstOrDefault(unit => unit.Id == command.AttackerId);
        var target = units.FirstOrDefault(unit => unit.Id == command.TargetId);
        if (attacker == null || target == null) return;

        var missilesHit = command.ResolutionData.HitLocationsData?.MissilesHit ?? 0;
        var assignment = command.WeaponData.Assignments[0];
        var (clusterSize, clusterCount) = attacker.GetMountedWeaponClusters(
            assignment.Location, assignment.FirstSlot);
        _weaponAttackVisuals.OnNext(new WeaponAttackVisualRequest(
            attacker.Id,
            target.Id,
            command.WeaponData.Type,
            assignment.Location,
            ResolveTargetPart(command.ResolutionData),
            command.ResolutionData.IsHit,
            attacker.Owner?.Tint ?? "#FFFFFF",
            command.WeaponData.Type.ResolveSalvoCount(missilesHit),
            style,
            clusterSize,
            clusterCount));
    }

    private static PartLocation ResolveTargetPart(AttackResolutionData resolution)
    {
        var hitLocation = resolution.HitLocationsData?.HitLocations.FirstOrDefault();
        if (hitLocation is null) return PartLocation.CenterTorso;

        return hitLocation.Damage.Count > 0
            ? hitLocation.Damage[0].Location
            : hitLocation.InitialLocation;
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

        var attacker = Game.Players
            .SelectMany(p => p.Units)
            .FirstOrDefault(u => u.Id == command.UnitId);
        if (attacker == null) return;

        var target = Game.Players
            .SelectMany(p => p.Units)
            .FirstOrDefault(u => u.Id == declaration.TargetId);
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

        var attacker = Game.Players
            .SelectMany(p => p.Units)
            .FirstOrDefault(u => u.Id == command.UnitId);
        if (attacker?.DeclaredPhysicalAttack is not { } declaration) return;

        var target = Game.Players
            .SelectMany(p => p.Units)
            .FirstOrDefault(u => u.Id == declaration.TargetId);
        if (target == null) return;

        UpsertPhysicalAttackIndicator(attacker, target, declaration);
    }

    private void UpsertPhysicalAttackIndicator(IUnit attacker, IUnit target,
        PhysicalAttackDeclarationData declaration)
    {
        if (attacker.Position is not { } attackerPosition || attacker.Owner == null) return;
        if (target.Position is not { } targetPosition) return;

        PhysicalAttackIndicators ??= [];
        PhysicalAttackIndicators.RemoveAll(indicator => indicator.AttackerId == attacker.Id);
        PhysicalAttackIndicators.Add(new PhysicalAttackIndicatorViewModel
        {
            AttackerId = attacker.Id,
            TargetId = target.Id,
            AttackType = declaration.AttackType,
            From = attackerPosition.Coordinates,
            To = targetPosition.Coordinates,
            AttackerTint = attacker.Owner.Tint,
            PendingLimbs = declaration.AttackerLimbs.ToList()
        });
        NotifyPropertyChanged(nameof(PhysicalAttackIndicators));
    }

    /// <summary>
    /// Drops a movement-origin badge once its attacker no longer holds the declaration. The unit
    /// clears a Charge or DFA when it is destroyed, so this is how a voided declaration leaves the
    /// map without a resolution.
    /// </summary>
    private void RemoveVoidedMovementAttackIndicators()
    {
        if (Game == null || PhysicalAttackIndicators is not { Count: > 0 }) return;
        if (!PhysicalAttackIndicators.Any(indicator =>
                PhysicalAttackDefinitions.IsMovementAttack(indicator.AttackType)))
            return;

        var unitsById = Game.Players
            .SelectMany(p => p.Units)
            .ToDictionary(unit => unit.Id);

        var removed = PhysicalAttackIndicators.RemoveAll(indicator =>
            PhysicalAttackDefinitions.IsMovementAttack(indicator.AttackType)
            && (!unitsById.TryGetValue(indicator.AttackerId, out var attacker)
                || !attacker.HasPendingMovementAttack));

        if (removed > 0) NotifyPropertyChanged(nameof(PhysicalAttackIndicators));
    }

    /// <summary>
    /// Removes the limb a resolution reports from its badge; the badge itself only goes when the
    /// last declared limb is resolved. Hits and misses both count, and a command that reports an
    /// already resolved limb changes nothing.
    /// </summary>
    private void ProcessPhysicalAttackResolution(PhysicalAttackResolutionCommand command)
    {
        if (PhysicalAttackIndicators is not { Count: > 0 }) return;

        // A charge or a DFA declared against one unit can resolve against another unit that
        // replaced it in the target hex. The badge belongs to the declared target, so match that
        // instead; Charge and Dfa are mutually exclusive.
        var originalTargetId = command.ResolutionData.Charge?.OriginalTargetId;
        if (originalTargetId is null
            && command.ResolutionData.Dfa is { IsReplacementTarget: true } dfaResolution)
            originalTargetId = dfaResolution.OriginalTargetId;

        var indicatorTargetId = originalTargetId ?? command.TargetId;

        var index = PhysicalAttackIndicators.FindIndex(indicator =>
            indicator.AttackerId == command.AttackerId
            && indicator.TargetId == indicatorTargetId
            && indicator.AttackType == command.ResolutionData.AttackType);
        if (index < 0) return;

        var indicator = PhysicalAttackIndicators[index];

        // A movement-origin attack resolves once for the whole declaration and has no limb
        // remainder, so the badge simply goes away when its resolution is reported.
        if (PhysicalAttackDefinitions.IsMovementAttack(command.ResolutionData.AttackType))
        {
            PhysicalAttackIndicators.RemoveAt(index);
            NotifyPropertyChanged(nameof(PhysicalAttackIndicators));
            return;
        }

        // A paired-arm attack such as Push resolves once for the whole declaration, so its badge
        // has no per-limb remainder. Punch and Kick still clear one limb per resolution.
        if (PhysicalAttackDefinitions.TryGet(command.ResolutionData.AttackType, out var definition)
            && definition.ResolvesAsSingleAttack)
        {
            PhysicalAttackIndicators.RemoveAt(index);
            NotifyPropertyChanged(nameof(PhysicalAttackIndicators));
            return;
        }

        var remainingLimbs = indicator.PendingLimbs
            .Where(limb => limb != command.ResolutionData.AttackerLimb)
            .ToList();

        // The limb was not declared, or it was already resolved.
        if (remainingLimbs.Count == indicator.PendingLimbs.Count) return;

        if (remainingLimbs.Count == 0)
        {
            PhysicalAttackIndicators.RemoveAt(index);
        }
        else
        {
            PhysicalAttackIndicators[index] = indicator with { PendingLimbs = remainingLimbs };
        }

        NotifyPropertyChanged(nameof(PhysicalAttackIndicators));
    }

    /// <summary>
    /// Drops every declaration badge, which happens when the game leaves the physical attack phases.
    /// </summary>
    private void ClearPhysicalAttackIndicators()
    {
        if (PhysicalAttackIndicators is not { Count: > 0 }) return;
        PhysicalAttackIndicators.Clear();
        NotifyPropertyChanged(nameof(PhysicalAttackIndicators));
    }

    private void UpdateGamePhase()
    {
        if (_presentedPhaseStepState is not { } phaseState)
        {
            return;
        }

        var phase = _presentedPhase;
        switch (phase)
        {
            case PhaseNames.Initiative when phaseState.ActivePlayer != null:
                TransitionToState(new InitiativeState(this));
                break;
            case PhaseNames.Deployment when phaseState.ActivePlayer.Units.Any(u => !u.IsDeployed):
                TransitionToState(new DeploymentState(this));
                ShowUnitsToDeploy();
                break;

            case PhaseNames.Movement when phaseState.UnitsToPlay > 0:
                TransitionToState(new MovementState(this));
                break;

            case PhaseNames.WeaponsAttack when phaseState.UnitsToPlay > 0:
                TransitionToState(_combatUiStateFactory.CreateWeaponsAttackState(this));
                break;

            case PhaseNames.PhysicalAttack when phaseState.UnitsToPlay > 0:
                TransitionToState(_combatUiStateFactory.CreatePhysicalAttackState(this));
                break;

            case PhaseNames.End:
                ClearWeaponAttackIndicators();
                TransitionToState(new EndState(this));
                break;

            default:
                TransitionToState(new IdleState());
                break;
        }
    }

    private void ClearWeaponAttackIndicators()
    {
        // Clear weapon attacks during phase transitions
        if (WeaponAttackIndicators is not { Count: > 0 }) return;
        WeaponAttackIndicators.Clear();
        NotifyPropertyChanged(nameof(WeaponAttackIndicators));
    }

    private void ShowUnitsToDeploy()
    {
        if (_presentedPhaseStepState is not { UnitsToPlay: >= 1 } phaseState)
        {
            UnitsToDeploy = [];
            return;
        }

        UnitsToDeploy = phaseState.ActivePlayer.Units.Where(u => !u.IsDeployed).ToList();
    }

    private void TransitionToState(IUiState newState)
    {
        CurrentState = newState;
        NotifyStateChanged();
        NotifySelectedUnitChanged();
    }

    public void NotifyStateChanged()
    {
        NotifyPropertyChanged(nameof(Turn));
        NotifyPropertyChanged(nameof(TurnPhaseName));
        NotifyPropertyChanged(nameof(ActivePlayerName));
        NotifyPropertyChanged(nameof(IsLocalPlayerTurn));
        NotifyPropertyChanged(nameof(ActivePlayerTint));
        NotifyPropertyChanged(nameof(ActionInfoLabel));
        NotifyPropertyChanged(nameof(IsCommandFeedbackVisible));
        NotifyPropertyChanged(nameof(IsUserActionLabelVisible));
        NotifyPropertyChanged(nameof(AreUnitsToDeployVisible));
        NotifyPropertyChanged(nameof(WeaponSelectionItems));
        NotifyPropertyChanged(nameof(IsAttackOverlayVisible));
        NotifyPropertyChanged(nameof(Attacker));
        NotifyPropertyChanged(nameof(PhysicalAttackOptions));
        NotifyPropertyChanged(nameof(PhysicalAttackTarget));
        NotifyPropertyChanged(nameof(IsPhysicalAttackDeclarationVisible));
        NotifyPropertyChanged(nameof(IsPlayerActionButtonVisible));
        NotifyPropertyChanged(nameof(PlayerActionLabel));
        NotifyPropertyChanged(nameof(AvailableActions));
        NotifyPropertyChanged(nameof(LocalUnits));
        NotifyPropertyChanged(nameof(IsSquadStatusBarVisible));
        NotifyPropertyChanged(nameof(IsNextAvailableUnitVisible));
        (SelectSquadUnitCommand as AsyncCommand<IUnit>)?.RaiseCanExecuteChanged();

        // Update heat projection when the attacker changes
        HeatProjection.Unit = Attacker;
    }

    /// <summary>
    /// Adds a highlight to the specified hexes
    /// </summary>
    /// <param name="coordinates">The hex coordinates to highlight</param>
    /// <param name="highlightType">The type of highlight to add</param>
    internal void HighlightCoordinates(IReadOnlySet<HexCoordinates> coordinates, IHexHighlightType highlightType)
    {
        var hexesToHighlight = Game?.BattleMap?.GetHexes().Where(h => coordinates.Contains(h.Coordinates)).ToList();
        if (hexesToHighlight == null) return;
        UpdateHighlightBoundaryOutlines(coordinates, highlightType);
        foreach (var hex in hexesToHighlight)
        {
            hex.AddHighlight(highlightType);
        }
    }

    internal void HighlightRegions(
        IReadOnlyDictionary<HexCoordinates, IHexHighlightType> perHexHighlights)
    {
        if (perHexHighlights.Count == 0) return;

        if (TerrainBitmaskService == null)
        {
            ClearHighlightBoundaryOutlines();
        }
        else
        {
            // Group coordinates by highlight type for boundary computation
            var groups = new Dictionary<Type, (IHexHighlightType Highlight, HashSet<HexCoordinates> Coords)>();
            foreach (var (coord, highlight) in perHexHighlights)
            {
                var highlightType = highlight.GetType();
                if (!groups.TryGetValue(highlightType, out _))
                    groups[highlightType] = (highlight, []);
                groups[highlightType].Coords.Add(coord);
            }

            var merged = new Dictionary<HexCoordinates, HighlightBoundaryOutline>();
            foreach (var (highlight, coords) in groups.Values)
            {
                var outliner = ComputeBoundaryOutlines(coords, highlight);
                // Sets are disjoint per type, so simple addition is safe
                foreach (var (coord, outline) in outliner)
                    merged[coord] = outline;
            }

            _highlightBoundaryOutlines = merged;
            NotifyPropertyChanged(nameof(HighlightBoundaryOutlines));
        }

        // Apply per-hex highlights
        if (Game?.BattleMap == null) return;
        var hexMap = Game.BattleMap.GetHexes().ToDictionary(h => h.Coordinates);
        foreach (var (coord, highlight) in perHexHighlights)
        {
            if (hexMap.TryGetValue(coord, out var hex))
                hex.AddHighlight(highlight);
        }
    }

    /// <summary>
    /// Removes a specific highlight type from the specified hexes
    /// </summary>
    /// <param name="coordinates">The hex coordinates to remove highlight from</param>
    /// <typeparam name="T">The type of highlight to remove</typeparam>
    internal void RemoveHighlight<T>(IReadOnlySet<HexCoordinates> coordinates) where T : IHexHighlightType
    {
        var hexesToUnhighlight = Game?.BattleMap?.GetHexes().Where(h => coordinates.Contains(h.Coordinates)).ToList();
        if (hexesToUnhighlight == null) return;
        foreach (var hex in hexesToUnhighlight)
        {
            hex.RemoveHighlight<T>();
        }

        RemoveHighlightBoundaryOutlines(coordinates);
    }

    /// <summary>
    /// Clears all highlights from all hexes on the map
    /// </summary>
    internal void ClearHighlights()
    {
        var hexes = Game?.BattleMap?.GetHexes().ToList();
        if (hexes == null) return;
        foreach (var hex in hexes)
        {
            hex.ClearHighlights();
        }

        ClearHighlightBoundaryOutlines();
    }

    private void UpdateHighlightBoundaryOutlines(
        IReadOnlySet<HexCoordinates> coordinates,
        IHexHighlightType highlightType)
    {
        if (TerrainBitmaskService == null)
        {
            ClearHighlightBoundaryOutlines();
            return;
        }

        var newOutlines = ComputeBoundaryOutlines(coordinates, highlightType);
        var merged = new Dictionary<HexCoordinates, HighlightBoundaryOutline>(_highlightBoundaryOutlines);
        foreach (var (coord, outline) in newOutlines)
            merged[coord] = outline;
        _highlightBoundaryOutlines = merged;
        NotifyPropertyChanged(nameof(HighlightBoundaryOutlines));
    }

    private Dictionary<HexCoordinates, HighlightBoundaryOutline> ComputeBoundaryOutlines(
        IReadOnlySet<HexCoordinates> coordinates, IHexHighlightType highlightType)
    {
        const double outlineThickness = 2;
        return coordinates
            .Select(c => new
            {
                Coordinates = c,
                Mask = TerrainBitmaskService!.ComputeBoundaryMask(c, coordinates)
            })
            .Where(x => x.Mask != 0)
            .ToDictionary(x => x.Coordinates, x => new HighlightBoundaryOutline(x.Mask, highlightType, outlineThickness));
    }

    private void RemoveHighlightBoundaryOutlines(IReadOnlySet<HexCoordinates> coordinates)
    {
        if (_highlightBoundaryOutlines.Count == 0) return;

        _highlightBoundaryOutlines = _highlightBoundaryOutlines
            .Where(item => !coordinates.Contains(item.Key))
            .ToDictionary(item => item.Key, item => item.Value);

        NotifyPropertyChanged(nameof(HighlightBoundaryOutlines));
    }

    private void ClearHighlightBoundaryOutlines()
    {
        if (_highlightBoundaryOutlines.Count == 0) return;

        _highlightBoundaryOutlines = new Dictionary<HexCoordinates, HighlightBoundaryOutline>();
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
                                           && _presentedPhaseStepState?.ActivePlayer.ControlType == PlayerControlType.Human
                                           && CurrentState is DeploymentState
                                           && UnitsToDeploy.Count > 0
                                           && SelectedUnit == null;

    public int Turn => _presentedTurn;

    public string TurnPhaseName
    {
        get
        {
            var key = $"Phase_{_presentedPhase}";
            return _localizationService.GetString(key);
        }
    }

    public string ActivePlayerName => _presentedPhaseStepState?.ActivePlayer.Name ?? string.Empty;

    /// <summary>
    /// Indicates whether the active player is a local human player.
    /// </summary>
    public bool IsLocalPlayerTurn => Game is { } game
        && _presentedPhaseStepState is
            { ActivePlayer: { Id: var playerId, ControlType: PlayerControlType.Human } }
        && game.LocalPlayers.Contains(playerId);

    /// <summary>
    /// Pending state-change announcements, in the order they should be shown. The banner control
    /// animates them one at a time and reports each one back through
    /// <see cref="TurnNotificationShownCommand"/>, which is what removes it.
    /// </summary>
    public ObservableCollection<TurnNotification> TurnNotifications { get; } = [];

    /// <summary>
    /// Invoked by the banner once a notification has finished animating.
    /// </summary>
    public ICommand TurnNotificationShownCommand { get; }

    private Guid? _announcedActivePlayerId;

    /// <summary>
    /// Queues an announcement, keeping simultaneous ones in <see cref="TurnNotificationKind"/>
    /// order so a new turn always reads turn, then phase, then whose turn it is, whatever order
    /// the server's commands arrive in.
    /// </summary>
    private void Announce(TurnNotification notification)
    {
        var rank = notification.Kind.AnnouncementRank();
        var index = 0;
        while (index < TurnNotifications.Count && TurnNotifications[index].Kind.AnnouncementRank() <= rank)
            index++;
        TurnNotifications.Insert(index, notification);
    }

    private void AnnounceTurn(int turnNumber) => Announce(new TurnNotification(
        TurnNotificationKind.Turn,
        string.Format(CultureInfo.InvariantCulture,
            _localizationService.GetString("BattleMap_Notification_Turn"), turnNumber)
            .ToUpperInvariant(),
        ActivePlayerTint));

    /// <summary>
    /// Announces a phase change, skipping the resolution phases: they are book-keeping steps
    /// rather than phases a player acts in.
    /// </summary>
    private void AnnouncePhase(PhaseNames phase)
    {
        if (phase.ToString().EndsWith("AttackResolution", StringComparison.Ordinal)) return;

        Announce(new TurnNotification(
            TurnNotificationKind.Phase,
            string.Format(CultureInfo.InvariantCulture, _localizationService.GetString("BattleMap_Notification_Phase"),
                _localizationService.GetString($"Phase_{phase}")).ToUpperInvariant(),
            ActivePlayerTint));
    }

    /// <summary>
    /// Announces whose turn it is, once per change. Re-announcing the same player is suppressed:
    /// several commands can arrive while one player is still active.
    /// </summary>
    private void AnnounceActivePlayer(Guid playerId)
    {
        if (Game?.Players.FirstOrDefault(p => p.Id == playerId) is not { } activePlayer) return;
        if (_announcedActivePlayerId == activePlayer.Id) return;
        _announcedActivePlayerId = activePlayer.Id;

        // Announce the player the command names, not the live active player: a queued change is
        // replayed after a later one already reached the game, so the live state would announce the
        // wrong player and suppress the correct one.
        var text = IsLocalHumanPlayer(activePlayer)
            ? _localizationService.GetString("BattleMap_Notification_YourTurn")
            : string.Format(CultureInfo.InvariantCulture,
                _localizationService.GetString("BattleMap_Notification_PlayersTurn"),
                activePlayer.Name);

        Announce(new TurnNotification(
            TurnNotificationKind.ActivePlayer,
            text.ToUpperInvariant(),
            activePlayer.Tint));
    }

    private bool IsLocalHumanPlayer(IPlayer player) =>
        player.ControlType == PlayerControlType.Human
        && Game?.LocalPlayers.Contains(player.Id) == true;

    public string ActivePlayerTint => _presentedPhaseStepState?.ActivePlayer.Tint ?? "#FFFFFF";

    /// <summary>
    /// Records a roll for the initiative banner. A player who has already rolled opens a re-roll:
    /// the server only asks a player to roll twice when they tied the previous round's highest
    /// roll, and that tie is the one this round decides.
    /// </summary>
    private void ProcessInitiativeRoll(DiceRolledCommand command)
    {
        if (Game?.Players.FirstOrDefault(p => p.Id == command.PlayerId) is not { } player) return;

        if (_initiativeOrder.HasPlayerRolledInCurrentRound(player))
        {
            _initiativeRoundRollers = _initiativeOrder.GetTiedPlayers();
            _initiativeOrder.StartNewRoll();
        }
        else if (!_initiativeOrder.HasPlayer(player))
        {
            _initiativeRoundRollers = Game.AlivePlayers;
        }

        _initiativeRolls[player.Id] = command.Roll;
        _initiativeOrder.AddResult(player, command.Roll);

        AnnounceInitiativeWinner();
    }

    /// <summary>
    /// Announces who won initiative, once the round that decides it has been rolled in full and one
    /// player is clear of the rest. A tie is re-rolled server side, so this runs again for the
    /// re-rolls; a turn gets a single announcement because the phase moves on as soon as there is a
    /// winner.
    /// </summary>
    private void AnnounceInitiativeWinner()
    {
        if (_initiativeWinnerAnnounced) return;
        if (!_initiativeRoundRollers.All(_initiativeOrder.HasPlayerRolledInCurrentRound)) return;
        if (GetInitiativeWinner() is not { } winner) return;

        _initiativeWinnerAnnounced = true;
        Announce(new TurnNotification(
            TurnNotificationKind.Initiative,
            string.Format(CultureInfo.InvariantCulture,
                _localizationService.GetString("BattleMap_Notification_InitiativeWinner"),
                winner.Name, _initiativeRolls[winner.Id]).ToUpperInvariant(),
            winner.Tint));
    }

    /// <summary>
    /// The player the server orders first, or null while the lead is still tied. The order settles
    /// the winner of the first round and lets every re-roll break only the tie it was called for,
    /// so a tie left in the round being rolled means another one is still to come. Only called once
    /// a roll has been recorded, so the order is never empty here.
    /// </summary>
    private IPlayer? GetInitiativeWinner()
    {
        if (_initiativeOrder.HasTies()) return null;

        var orderedPlayers = _initiativeOrder.GetOrderedPlayers();
        return orderedPlayers.Count > 0 ? orderedPlayers[0] : null;
    }

    /// <summary>
    /// Clears what the initiative phase of a turn collected, which no later turn can contribute to.
    /// </summary>
    private void ResetInitiativeTracking()
    {
        _initiativeRolls.Clear();
        _initiativeOrder.Clear();
        _initiativeRoundRollers = [];
        _initiativeWinnerAnnounced = false;
    }

    public bool AreActionsMenuOffMap => _platformService.IsMobile;

    /// <summary>
    /// Returns the available actions for the current UI state.
    /// Used on mobile to render action buttons in a fixed position overlay.
    /// </summary>
    public IEnumerable<StateAction> AvailableActions =>
        IsPresentationCatchingUp ? [] : CurrentState.GetAvailableActions();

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
        NotifyPropertyChanged(nameof(SelectedUnit));
        NotifyPropertyChanged(nameof(AreUnitsToDeployVisible));
        NotifyPropertyChanged(nameof(IsRecordSheetButtonVisible));
        NotifyPropertyChanged(nameof(IsRecordSheetPanelVisible));
        NotifyPropertyChanged(nameof(IsNextAvailableUnitVisible));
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

    public void HandlePlayerAction()
    {
        if (IsPresentationCatchingUp) return;
        CurrentState.ExecutePlayerAction();
    }

    public HexRenderConfigurationViewModel HexConfiguration { get; }

    public bool IsCommandLogExpanded
    {
        get;
        set => SetProperty(ref field, value);
    }

    public bool IsRecordSheetExpanded
    {
        get;
        set
        {
            if (value && !field)
            {
                IsCommandLogExpanded = false;
                IsMapSettingsPanelVisible = false;
            }

            SetProperty(ref field, value);
            NotifyPropertyChanged(nameof(IsRecordSheetButtonVisible));
            NotifyPropertyChanged(nameof(IsRecordSheetPanelVisible));
        }
    }

    public bool IsMapSettingsPanelVisible
    {
        get;
        set => SetProperty(ref field, value);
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
    public IEnumerable<IUnit> LocalUnits => IsLocalPlayerTurn
        // A new list each time: the bar rebuilds its tiles from it, which is how they refresh.
        ? _presentedPhaseStepState?.ActivePlayer.Units.ToList() ?? []
        : [];

    public bool IsSquadStatusBarVisible => LocalUnits.Any();

    /// <summary>
    /// Gets whether a local unit is available for selection in the current phase.
    /// </summary>
    public bool IsNextAvailableUnitVisible => LocalUnits.Any(IsUnitAvailableForNavigation);

    private bool IsUnitAvailableForNavigation(IUnit unit)
    {
        if (unit.IsOutOfCommission || unit.IsShutdown || !CurrentState.CanSelectUnit(unit))
            return false;

        // The end phase permits browsing. Action phases must also respect the active
        // player's turn and completed actions; target selection is not squad navigation.
        if (CurrentState is EndState) return true;
        if (!CurrentState.CanHumanPlayerAct() || !CurrentState.IsActiveHumanPlayer()
            || unit.Owner?.Id != _presentedPhaseStepState?.ActivePlayer.Id)
            return false;

        return CurrentState switch
        {
            DeploymentState => SelectedUnit == null && !unit.IsDeployed,
            MovementState => !unit.HasMoved,
            WeaponsAttackState weapons =>
                weapons.CurrentStep is WeaponsAttackStep.SelectingUnit or WeaponsAttackStep.ActionSelection
                && !unit.HasDeclaredWeaponAttack,
            PhysicalAttackState physical =>
                physical.CurrentStep is PhysicalAttackStep.SelectingUnit or PhysicalAttackStep.TargetSelection
                && !unit.HasDeclaredPhysicalAttack,
            _ => false
        };
    }

    /// <summary>
    /// Selects the next available local unit in squad order without opening the record sheet.
    /// </summary>
    public Task SelectNextAvailableUnit()
    {
        if (IsPresentationCatchingUp) return Task.CompletedTask;

        var availableUnits = LocalUnits
            .Where(IsUnitAvailableForNavigation)
            .ToList();
        if (availableUnits.Count == 0) return Task.CompletedTask;

        var currentIndex = SelectedUnit is { } selectedUnit
            ? availableUnits.IndexOf(selectedUnit)
            : -1;
        var nextUnit = availableUnits[(currentIndex + 1) % availableUnits.Count];

        // Reselecting the same unit would restart its unfinished movement or attack.
        if (SelectedUnit != nextUnit)
            SelectedUnit = nextUnit;
        if (SelectedUnit == nextUnit)
            FocusUnit?.Invoke(nextUnit);
        return Task.CompletedTask;
    }

    /// <summary>
    /// Selects a unit from the squad bar under the current state's own selection rules and
    /// centers the map on it, without opening the record sheet.
    /// </summary>
    public void SelectSquadUnit(IUnit? unit)
    {
        if (IsPresentationCatchingUp) return;
        if (unit == null) return;
        // Reselecting the same unit would restart its unfinished movement or attack.
        if (SelectedUnit != unit)
            SelectedUnit = unit;
        if (SelectedUnit == unit)
            FocusUnit?.Invoke(unit);
    }

    /// <summary>
    /// Opens or closes the command log while keeping other utility panels exclusive.
    /// </summary>
    public void ToggleCommandLog()
    {
        var shouldExpand = !IsCommandLogExpanded;
        if (shouldExpand)
        {
            IsRecordSheetExpanded = false;
            IsMapSettingsPanelVisible = false;
        }

        IsCommandLogExpanded = shouldExpand;
    }

    public void ToggleRecordSheet()
    {
        IsRecordSheetExpanded = !IsRecordSheetExpanded;
    }

    /// <summary>
    /// Opens or closes map settings while keeping other utility panels exclusive.
    /// </summary>
    public void ToggleMapSettings()
    {
        var shouldShow = !IsMapSettingsPanelVisible;
        if (shouldShow)
        {
            IsRecordSheetExpanded = false;
            IsCommandLogExpanded = false;
        }

        IsMapSettingsPanelVisible = shouldShow;
    }

    public IEnumerable<IUnit> Units => Game?.AlivePlayers.SelectMany(p => p.AliveUnits) ?? [];

    /// <summary>
    /// Gets the command that advances to the next available local unit.
    /// </summary>
    public ICommand NextAvailableUnitCommand { get; }

    /// <summary>
    /// Gets the command that selects the unit of a clicked squad tile. It cannot execute for a
    /// unit that is not available, which is what disables that unit's tile.
    /// </summary>
    public ICommand SelectSquadUnitCommand { get; }

    /// <summary>
    /// Callback used after successful squad navigation, without adding a separate map control.
    /// </summary>
    public Action<IUnit>? FocusUnit { get; set; }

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

        var segments = path.Segments.Select(p => new PathSegmentViewModel(p)).ToList();
        MovementPath = segments;
    }

    public void HideMovementPath()
    {
        MovementPath = null;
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
            _selectedUnitEvents = SelectedUnit.Events
                .Select(e => new UiEventViewModel(e, _localizationService))
                .ToList();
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

    public ICommand LeaveGameCommand { get; }

    /// <summary>
    /// Callback provided by the view to capture the current map as PNG bytes.
    /// Returns (PngBytes, WidthPixels, HeightPixels).
    /// </summary>
    public Func<Task<(byte[] PngBytes, int WidthPixels, int HeightPixels)>>? CaptureMap { get; set; }

    /// <summary>
    /// Callback provided by the view to center the map viewport.
    /// </summary>
    public Action? CenterMap { get; set; }

    public IAsyncCommand CenterMapCommand => field ??= new AsyncCommand(() =>
    {
        CenterMap?.Invoke();
        return Task.CompletedTask;
    });

    public IAsyncCommand ExportMapToPdfCommand => field ??= new AsyncCommand(async () =>
    {
        if (CaptureMap == null || _pdfExportService == null || _fileService == null) return;
        try
        {
            var (pngBytes, widthPixels, heightPixels) = await CaptureMap();
            if (pngBytes.Length == 0) return;
            var widthPoints = widthPixels * 72 / 96;
            var heightPoints = heightPixels * 72 / 96;
            var pdfBytes = await _pdfExportService.GeneratePdfFromPngAsync(
                pngBytes, widthPoints, heightPoints);
            await _fileService.SaveBinaryFile(
                _localizationService.GetString("BattleMap_ExportPdfDialogTitle"),
                "map.pdf",
                pdfBytes,
                "pdf",
                "PDF files");
        }
        catch (Exception ex)
        {
            Game?.Logger.LogPdfMapExportFailed(ex);
        }
    });

    private readonly bool _canExportPdf =
#if DEBUG
        true;
#else
        false;
#endif

    public bool CanExportPdf => _canExportPdf;

    public ITerrainAssetService TerrainAssetService { get; }

    public ITerrainBitmaskService? TerrainBitmaskService { get; }

    public IScheduler Scheduler => _dispatcherService.Scheduler;

    private async Task ProcessGameEnded(GameEndedCommand command)
    {
        // A terminated connection may already have ended the game (e.g. via the
        // transport-closed flow); do not show a second interruption dialog.
        if (IsGameOver) return;
        IsGameOver = true;
        GameEndReason = command.Reason;
        NotifyStateChanged();

        if (GameEndReason == GameEndReason.Victory)
        {
            // The victory flow is handled by the End phase / EndGameViewModel
            return;
        }

        // If the local client caused the leave, suppress the interruption dialog.
        // The LeaveGame() flow already performs navigation for this client.
        if (GameEndReason == GameEndReason.PlayersLeft
            && command.PlayerId.HasValue
            && Game?.LocalPlayers.Contains(command.PlayerId.Value) == true)
        {
            return;
        }

        // The game ended because of an interruption (e.g. the host disconnected).
        // Inform the player with a single-button dialog and return to the main menu.
        var okAction = new UiAction
        {
            Title = _localizationService.GetString("Dialog_Ok")
        };

        var (title, message) = GameEndReason == GameEndReason.HostDisconnected
            ? (_localizationService.GetString("Dialog_HostDisconnected_Title"),
                _localizationService.GetString("Dialog_HostDisconnected_Message"))
            : (_localizationService.GetString("Dialog_GameInterrupted_Title"),
                _localizationService.GetString("Dialog_GameInterrupted_Message"));

        var selectedAction = await NavigationService.AskForActionAsync(title, message, okAction);

        if (selectedAction != okAction) return;

        await GoToMainMenu();
    }

    public async Task NavigateToEndGame()
    {
        // If the game ended with victory, navigate to the end game screen
        // For other reasons navigate back to a menu
        if (GameEndReason != GameEndReason.Victory || _game == null)
        {
            await GoToMainMenu();
            return;
        }

        var endGameViewModel = await NavigationService.GetNewViewModelAsync<EndGameViewModel>();
        if (endGameViewModel == null)
        {
            await GoToMainMenu();
            return;
        }

        // Initialize the end game view model with the game and reason
        endGameViewModel.Initialize(_game, GameEndReason);
        await NavigationService.NavigateToViewModelAsync(endGameViewModel);
    }

    public void Dispose()
    {
        HexConfiguration.PropertyChanged -= _hexConfigurationChangedHandler;
        ConnectionStatus.PropertyChanged -= OnConnectionStatusPropertyChanged;
        ConnectionStatus.Dispose();
        _gameSubscription?.Dispose();
        _commandSubscription?.Dispose();
        UnsubscribeFromCommandFeedback();
        ResetPresentation();
        _playbackStreamsDisposed = true;
        _unitMoveCommands.OnCompleted();
        _unitMoveCommands.Dispose();
        _playbackInterruptions.OnCompleted();
        _playbackInterruptions.Dispose();
        _weaponAttackVisuals.OnCompleted();
        _weaponAttackVisuals.Dispose();
        if (Game is { IsDisposed: false })
        {
            Game.Dispose();
        }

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
        _gameSubscription?.Dispose();
        _commandSubscription?.Dispose();
        UnsubscribeFromCommandFeedback();
        ResetPresentation();
        ConnectionStatus.Subscribe(null, Scheduler);
    }

    private async Task GoToMainMenu()
    {
        // Dispose of the game
        if (Game != null)
        {
            Game.Dispose();
            Game = null;
        }

        await NavigationService.NavigateToRootAsync();
    }
}
