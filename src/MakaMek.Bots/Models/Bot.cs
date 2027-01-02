using Sanet.MakaMek.Bots.Data;
using Sanet.MakaMek.Bots.Models.DecisionEngines;
using Sanet.MakaMek.Bots.Models.Logger;
using Sanet.MakaMek.Bots.Services;
using Sanet.MakaMek.Core.Data.Game.Commands;
using Sanet.MakaMek.Core.Data.Game.Commands.Client;
using Sanet.MakaMek.Core.Data.Game.Commands.Server;
using Sanet.MakaMek.Core.Models.Game;
using Sanet.MakaMek.Core.Models.Game.Phases;
using Sanet.MakaMek.Core.Models.Units;

namespace Sanet.MakaMek.Bots.Models;

/// <summary>
/// Represents a bot player that observes game state and makes automated decisions
/// </summary>
public class Bot : IBot
{
    /// <summary>
    /// How many times a decision is retried when the game does not move on after it.
    /// </summary>
    public const int MaxDecisionRetries = 3;

    private readonly IDecisionEngineProvider _decisionEngineProvider;
    private readonly int _decisionDelayMilliseconds;
    private readonly int _decisionRetryDelayMilliseconds;
    private readonly Func<int, CancellationToken, Task> _delayAsync;
    private readonly object _decisionExecutionSync = new();
    private Task _decisionExecutionTask = Task.CompletedTask;
    private readonly IClientGame _clientGame;
    private int _decisionGeneration;
    private int _consecutiveRejections;
    private TurnState? _currentTurnState;
    private IDisposable? _phaseStateSubscription;
    private IDisposable? _phaseSubscription;
    private IDisposable? _gameCommandsSubscription;
    private bool _isDisposed;
    private readonly CancellationTokenSource _cts = new();

    public Guid PlayerId { get; }
    public BotSettings Settings { get; }

    public Bot(
        Guid playerId,
        IClientGame clientGame,
        IDecisionEngineProvider decisionEngineProvider,
        BotSettings settings = default,
        int decisionDelayMilliseconds = 1000,
        int decisionRetryDelayMilliseconds = 5000,
        Func<int, CancellationToken, Task>? delayAsync = null)
    {
        PlayerId = playerId;
        _clientGame = clientGame;
        _decisionEngineProvider = decisionEngineProvider;
        Settings = settings;
        _decisionDelayMilliseconds = decisionDelayMilliseconds;
        _decisionRetryDelayMilliseconds = decisionRetryDelayMilliseconds;
        _delayAsync = delayAsync ?? Task.Delay;

        // Subscribe to phase changes to update the decision engine
        _phaseSubscription = clientGame.PhaseChanges
            .Subscribe(OnPhaseChanged);

        // Subscribe to active player changes (works for both server-driven and client-driven phases)
        _phaseStateSubscription = clientGame.PhaseStepChanges
            .Subscribe(OnPhaseStateChanged);
        
        // Subscribe to all relevant commands
        _gameCommandsSubscription = clientGame.Commands
            .Subscribe(HandleGameCommand);

        clientGame.CommandRejected += OnCommandRejected;
    }

    /// <summary>
    /// Decides again as soon as the server rejects one of this bot's commands while the bot is still
    /// the active player. The decision starts from the current state rather than the rejected unit:
    /// a rejection such as "already moved" would otherwise repeat. Consecutive rejections are capped,
    /// so a decision the server always refuses cannot loop.
    /// </summary>
    private void OnCommandRejected(ErrorCode errorCode, Guid playerId, Guid _)
    {
        if (_isDisposed || playerId != PlayerId || !IsActivePlayer()) return;

        if (Interlocked.Increment(ref _consecutiveRejections) > MaxDecisionRetries)
        {
            _clientGame.Logger.LogBotGaveUpRetryingDecision(PlayerId, _clientGame.TurnPhase, MaxDecisionRetries);
            return;
        }

        _clientGame.Logger.LogBotRetryingRejectedDecision(PlayerId, _clientGame.TurnPhase, errorCode);
        SetStateActiveUnitId(null);
        StartDecision();
    }

    private bool IsActivePlayer() =>
        _clientGame.PhaseStepState is { } step
        && step.ActivePlayer.Id == PlayerId
        && step.Phase == _clientGame.TurnPhase;

    private void HandleGameCommand(object command)
    {
        if (_isDisposed) return;
        
        switch (command)
        {
            case GameEndedCommand:
                Dispose();
                break;
            case TurnIncrementedCommand turnCmd:
                // Reset state on a new turn
                _currentTurnState = new TurnState(_clientGame.Id, turnCmd.TurnNumber);
                MarkProgress();
                break;
            case WeaponConfigurationCommand weaponConfig:
                if (_clientGame.TurnPhase == PhaseNames.WeaponsAttack
                    && weaponConfig.PlayerId == PlayerId 
                    && _clientGame.PhaseStepState?.ActivePlayer.Id == PlayerId)
                {
                    SetStateActiveUnitId(weaponConfig.UnitId);
                    StartDecision();
                }
                break;
            case MechStandUpCommand standUpCommand:
                // After standup, we need to decide what to do next
                ContinueAfterStandUpOrFall(standUpCommand.UnitId);
                break;
            case MechFallCommand fallCommand:    
                // After (failed) standup, we need to decide what to do next
                ContinueAfterStandUpOrFall(fallCommand.UnitId);
                break;
        }
    }

    /// <summary>
    /// Decides again for a unit that stood up or fell while the server still waits for its move. A
    /// fall check after a completed move (a jump landing) needs no decision: deciding again would
    /// send a second move for the same unit.
    /// </summary>
    private void ContinueAfterStandUpOrFall(Guid unitId)
    {
        if (_clientGame.TurnPhase != PhaseNames.Movement
            || _clientGame.PhaseStepState?.ActivePlayer.Id != PlayerId
            || _clientGame.PhaseStepState?.ActivePlayer.Units.FirstOrDefault(u => u.Id == unitId)
                is null or { HasMoved: true }) return;
        SetStateActiveUnitId(unitId);
        StartDecision();
    }

    private void SetStateActiveUnitId(Guid? unitId)
    {
        _currentTurnState ??= new TurnState(_clientGame.Id, _clientGame.Turn);
        _currentTurnState?.PhaseActiveUnitId = unitId;
    }

    private void OnPhaseStateChanged(PhaseStepState? phaseStepState)
    {
        if (_isDisposed) return;
        MarkProgress();
        Interlocked.Exchange(ref _consecutiveRejections, 0);

        // Check if this bot is now the active player and the phase matches
        if (_clientGame.TurnPhase == phaseStepState?.Phase
            && phaseStepState.Value.ActivePlayer.Id == PlayerId)
        {
            SetStateActiveUnitId(null);
            StartDecision();
        }
    }

    private void OnPhaseChanged(PhaseNames phase)
    {
        if (_isDisposed) return;
        MarkProgress();
        UpdateDecisionEngine(phase);
    }

    /// <summary>
    /// Records that the game moved on, so a pending stall check of an earlier decision stands down.
    /// </summary>
    private int MarkProgress() => Interlocked.Increment(ref _decisionGeneration);

    private void StartDecision()
    {
        var generation = MarkProgress();
        var token = _cts.Token;
        _ = Task.Run(() => RunDecisionWithRetries(generation, token), token);
    }

    /// <summary>
    /// Runs the decision and re-runs it while the game is stuck waiting for this bot: a command
    /// that was rejected, timed out or never sent leaves the bot active with nothing changing.
    /// </summary>
    private async Task RunDecisionWithRetries(int generation, CancellationToken token)
    {
        try
        {
            for (var retry = 1; ; retry++)
            {
                await TryMakeDecision(generation, token);
                if (!await IsStalledAfterRetryDelay(generation, token)) return;

                if (retry > MaxDecisionRetries)
                {
                    _clientGame.Logger.LogBotGaveUpRetryingDecision(PlayerId, _clientGame.TurnPhase, MaxDecisionRetries);
                    return;
                }

                _clientGame.Logger.LogBotRetryingStalledDecision(PlayerId, _clientGame.TurnPhase, retry, MaxDecisionRetries);
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            // The bot was disposed while waiting
        }
    }

    private Task TryMakeDecision(int generation, CancellationToken token)
    {
        lock (_decisionExecutionSync)
        {
            _decisionExecutionTask = RunQueuedDecision(_decisionExecutionTask, generation, token);
            return _decisionExecutionTask;
        }
    }

    private async Task RunQueuedDecision(Task previousDecision, int generation, CancellationToken token)
    {
        await previousDecision;

        try
        {
            token.ThrowIfCancellationRequested();
            await MakeDecision(generation, token);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            var phaseStepState = _clientGame.PhaseStepState;
            _clientGame.Logger.LogBotDecisionFailed(
                PlayerId,
                _clientGame.TurnPhase,
                phaseStepState?.ActivePlayer.Id,
                phaseStepState?.UnitsToPlay,
                ex.Message,
                ex);
        }
    }

    /// <summary>
    /// Waits for the game to react to the decision. A command still awaiting acknowledgement keeps
    /// the wait going; any game progress since the decision started ends it.
    /// </summary>
    private async Task<bool> IsStalledAfterRetryDelay(int generation, CancellationToken token)
    {
        do
        {
            await _delayAsync(_decisionRetryDelayMilliseconds, token);
            if (_isDisposed || generation != Volatile.Read(ref _decisionGeneration)) return false;
        } while (_clientGame.HasPendingCommands);

        return IsActivePlayer();
    }

    private void UpdateDecisionEngine(PhaseNames phase)
    {
        DecisionEngine = _decisionEngineProvider.GetEngineForPhase(phase);
    }

    private async Task MakeDecision(int generation, CancellationToken token)
    {
        if (_isDisposed || DecisionEngine is not { } decisionEngine) return;

        // Get the current Player instance from the game's Players collection
        var player = _clientGame.Players.FirstOrDefault(p => p.Id == PlayerId);
        if (player == null)
        {
            _clientGame.Logger.LogBotPlayerNotFound(PlayerId);
            return;
        }

        var phase = _clientGame.TurnPhase;
        var phaseStepState = _clientGame.PhaseStepState;
        if (phaseStepState is { } activeStep
            && (activeStep.Phase != phase || activeStep.ActivePlayer.Id != PlayerId)) return;

        var phaseActiveUnitId = _currentTurnState?.PhaseActiveUnitId;
        var turnState = _currentTurnState;
        await _delayAsync(_decisionDelayMilliseconds, token);

        if (!IsDecisionContextCurrent(generation, phase, phaseStepState)
            || !IsPinnedUnitEligible(phase, phaseActiveUnitId)) return;

        await decisionEngine.MakeDecision(player, turnState, Settings);
    }

    private bool IsDecisionContextCurrent(int generation, PhaseNames phase, PhaseStepState? expectedPhaseStep)
    {
        if (_isDisposed
            || generation != Volatile.Read(ref _decisionGeneration)
            || _clientGame.TurnPhase != phase) return false;

        var currentPhaseStep = _clientGame.PhaseStepState;
        if (expectedPhaseStep is not { } expectedStep) return currentPhaseStep is null;

        return currentPhaseStep is { } currentStep
            && currentStep.Phase == expectedStep.Phase
            && currentStep.ActivePlayer.Id == expectedStep.ActivePlayer.Id
            && currentStep.UnitsToPlay == expectedStep.UnitsToPlay
            && currentStep.ActivePlayer.Id == PlayerId;
    }

    private bool IsPinnedUnitEligible(PhaseNames phase, Guid? phaseActiveUnitId)
    {
        if (phaseActiveUnitId is not { } unitId) return true;

        var activeUnit = _clientGame.Players
            .FirstOrDefault(player => player.Id == PlayerId)?.Units
            .FirstOrDefault(unit => unit.Id == unitId);
        return activeUnit?.IsStillToActIn(phase) == true;
    }

    public IBotDecisionEngine? DecisionEngine { get; private set; }

    public void Dispose()
    {
        if (_isDisposed) return;
        _isDisposed = true;
        
        _cts.Cancel();
        _cts.Dispose();

        _phaseStateSubscription?.Dispose();
        _phaseStateSubscription = null;

        _phaseSubscription?.Dispose();
        _phaseSubscription = null;

        _gameCommandsSubscription?.Dispose();
        _gameCommandsSubscription = null;

        _clientGame.CommandRejected -= OnCommandRejected;
        
        GC.SuppressFinalize(this);
    }
}

