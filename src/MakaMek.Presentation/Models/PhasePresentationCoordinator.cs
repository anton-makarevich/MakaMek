using System.Reactive.Linq;
using Sanet.MakaMek.Core.Data.Game.Commands;
using Sanet.MakaMek.Core.Models.Game;
using Sanet.MakaMek.Core.Models.Game.Phases;
using Sanet.MakaMek.Services;

namespace Sanet.MakaMek.Presentation.Models;

/// <summary>
/// Owns the presentation side of the phase orchestration: the phase-animation scheduler, the
/// presented snapshot and the deferred command/game-state queue. Commands are delivered through the
/// game's stream, held while an animation runs, and replayed in arrival order; the presented snapshot
/// is what the status bar and the UI state read while the live game may already be ahead.
/// </summary>
public sealed class PhasePresentationCoordinator
{
    private readonly PhaseAnimationScheduler _scheduler;
    private readonly IDispatcherService _dispatcherService;
    private readonly Func<IClientGame?> _gameAccessor;
    private readonly Action<IGameCommand> _processCommand;
    private readonly Action _presentedStateChanged;
    private readonly Action _notifyStateChanged;

    private IDisposable? _gameSubscription;
    private IDisposable? _commandSubscription;
    private (int Turn, PhaseNames Phase, PhaseStepState? State)? _deferredGameState;
    private bool _isProcessingCommand;
    private bool _isResettingPresentation;
    private int _presentedTurn;
    private PhaseNames _presentedPhase = PhaseNames.Start;
    private PhaseStepState? _presentedPhaseStepState;

    public PhasePresentationCoordinator(
        PhaseAnimationScheduler scheduler,
        IDispatcherService dispatcherService,
        Func<IClientGame?> gameAccessor,
        Action<IGameCommand> processCommand,
        Action presentedStateChanged,
        Action notifyStateChanged)
    {
        _scheduler = scheduler;
        _dispatcherService = dispatcherService;
        _gameAccessor = gameAccessor;
        _processCommand = processCommand;
        _presentedStateChanged = presentedStateChanged;
        _notifyStateChanged = notifyStateChanged;
    }

    /// <summary>The turn the presentation has actually applied.</summary>
    public int PresentedTurn => _presentedTurn;

    /// <summary>The phase the presentation has actually applied.</summary>
    public PhaseNames PresentedPhase => _presentedPhase;

    /// <summary>
    /// The phase-step state the presentation has actually applied. The UI states read this instead
    /// of the live game while the catch-up is running.
    /// </summary>
    public PhaseStepState? PresentedPhaseStepState => _presentedPhaseStepState;

    /// <summary>
    /// The phase as of the command currently being processed, which is not the same thing as the live
    /// <see cref="IClientGame.TurnPhase"/>: commands are delivered through ObserveOn, and the server
    /// publishes a whole phase worth of commands in one synchronous burst.
    /// </summary>
    public PhaseNames? CommandStreamPhase { get; private set; }

    /// <summary>True while the phase animation deadline is still in the future.</summary>
    public bool IsPhaseAnimationActive => _scheduler.IsActive;

    /// <summary>True while the presentation is holding back at least one command.</summary>
    public bool IsCatchingUp => _scheduler.IsCatchingUp;

    /// <summary>Subscribes to the game's command and state streams, replacing any previous game.</summary>
    public void Attach(IClientGame game)
    {
        Detach();

        CommandStreamPhase = game.TurnPhase;
        CapturePresentedGameState();

        _commandSubscription = game.Commands
            .ObserveOn(_dispatcherService.Scheduler)
            .Subscribe(HandleCommand);

        _gameSubscription = game.TurnChanges
            .StartWith(game.Turn)
            .CombineLatest(game.PhaseChanges.StartWith(game.TurnPhase),
                game.PhaseStepChanges.StartWith(game.PhaseStepState),
                (turn, phase, state) => (turn, phase, state))
            .ObserveOn(_dispatcherService.Scheduler)
            .Subscribe(OnGameStateChanged);
    }

    /// <summary>Stops observing the current game.</summary>
    public void Detach()
    {
        _gameSubscription?.Dispose();
        _commandSubscription?.Dispose();
        _gameSubscription = null;
        _commandSubscription = null;

        // Drop anything the detached game had deferred; its timer must not replay a command into
        // the next game.
        _scheduler.Reset();
        _deferredGameState = null;
    }

    /// <summary>
    /// Processes a command from the game stream: queues it while a phase animation runs, otherwise
    /// applies it and drains anything that was waiting.
    /// </summary>
    public void HandleCommand(IGameCommand command)
    {
        if (_gameAccessor() == null) return;

        ReleaseIfDue();

        if (_scheduler.ShouldDefer(command))
        {
            _scheduler.Enqueue(command);
            _notifyStateChanged();
            _scheduler.ScheduleRelease(ReleaseDeferredPresentation);
            return;
        }

        Process(command);
        ReleaseDeferredPresentation();
    }

    /// <summary>Records the phase the command stream is currently in.</summary>
    public void SetCommandStreamPhase(PhaseNames phase) => CommandStreamPhase = phase;

    /// <summary>
    /// Takes the current game state as the one the presentation shows. Used on attach and for the
    /// Initiative phase, which never publishes a phase-step change of its own.
    /// </summary>
    public void CapturePresentedGameState()
    {
        if (_gameAccessor() is not { } game) return;

        _presentedTurn = game.Turn;
        _presentedPhase = game.TurnPhase;
        _presentedPhaseStepState = game.PhaseStepState;
    }

    /// <summary>
    /// Called by a phase animation source when its playback actually starts. Does nothing while the
    /// presentation is being reset, so cancellation cannot arm a new wait.
    /// </summary>
    public void NotifyPhaseAnimationStarted(TimeSpan duration)
    {
        if (_isResettingPresentation) return;
        _scheduler.Arm(duration);

        // Arm the release together with the deadline: a game state can be held while nothing is
        // queued, so waiting for the next command would leave the presentation frozen.
        _scheduler.ScheduleRelease(ReleaseDeferredPresentation);
    }

    /// <summary>Test seam: pretends the configured animation time has elapsed.</summary>
    public void ExpirePhaseAnimationDeadline() =>
        _scheduler.Expire(ReleaseDeferredPresentation);

    /// <summary>
    /// Starts a presentation reset: cancels the animation deadline and drops the deferred state.
    /// Call <see cref="EndReset"/> when the collaborating playback streams have been reset too.
    /// </summary>
    public void BeginReset()
    {
        _scheduler.Reset();
        _deferredGameState = null;
        _isResettingPresentation = true;
    }

    /// <summary>
    /// Finishes a presentation reset. Controls may report a start while they cancel; the reset is
    /// authoritative, so the scheduler is cleared again.
    /// </summary>
    public void EndReset()
    {
        _isResettingPresentation = false;
        _scheduler.Reset();
    }

    private void ReleaseIfDue() => _scheduler.ReleaseIfDue(ReleaseDeferredPresentation);

    private void Process(IGameCommand command)
    {
        _isProcessingCommand = true;
        try
        {
            _processCommand(command);
        }
        finally
        {
            _isProcessingCommand = false;
        }
    }

    /// <summary>
    /// Replays the commands that arrived while the phase animation was playing, then applies the
    /// newest game state they led to. Stops again if a replayed animation command arms a new deadline.
    /// </summary>
    private void ReleaseDeferredPresentation()
    {
        if (_isProcessingCommand || _isResettingPresentation || _scheduler.IsActive)
            return;

        var wasCatchingUp = _scheduler.IsCatchingUp;

        while (_scheduler.TryDequeue(out var command) && command is not null)
        {
            Process(command);

            if (_scheduler.IsActive)
            {
                _scheduler.ScheduleRelease(ReleaseDeferredPresentation);
                return;
            }
        }

        _scheduler.FinishCatchUp();

        if (_deferredGameState is { } gameState)
        {
            _deferredGameState = null;
            ApplyGameState(gameState);
            return;
        }

        // The catch-up can end without a new game state (an active player or turn change need not
        // publish one). Refresh the dependent action bindings they were suppressed for.
        if (wasCatchingUp)
            _notifyStateChanged();
    }

    private void OnGameStateChanged((int Turn, PhaseNames Phase, PhaseStepState? State) state)
    {
        if (_scheduler.ShouldHoldGameState)
        {
            _deferredGameState = state;
            return;
        }
        
        _deferredGameState = null;
        ApplyGameState(state);
    }

    private void ApplyGameState((int Turn, PhaseNames Phase, PhaseStepState? State) state)
    {
        _presentedTurn = state.Turn;
        _presentedPhase = state.Phase;
        // Initiative never publishes a phase-step change: its step is captured from the live game
        // when an assignment arrives. A snapshot taken before that assignment still carries the
        // previous phase's step, so applying it would revert the player the presentation shows.
        _presentedPhaseStepState = state.Phase == PhaseNames.Initiative
            ? _gameAccessor()?.PhaseStepState
            : state.State;

        _presentedStateChanged();
    }
}
