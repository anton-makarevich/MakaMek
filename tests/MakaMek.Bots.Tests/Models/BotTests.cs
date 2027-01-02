using System.Collections.Concurrent;
using System.Reactive.Linq;
using System.Reactive.Subjects;
using Microsoft.Extensions.Logging;
using NSubstitute;
using Sanet.MakaMek.Bots.Data;
using Sanet.MakaMek.Bots.Models;
using Sanet.MakaMek.Bots.Models.DecisionEngines;
using Sanet.MakaMek.Bots.Models.Evaluation;
using Sanet.MakaMek.Bots.Services;
using Sanet.MakaMek.Core.Data.Game.Commands;
using Sanet.MakaMek.Core.Data.Game.Commands.Client;
using Sanet.MakaMek.Core.Data.Game.Commands.Server;
using Sanet.MakaMek.Core.Data.Game.Mechanics;
using Sanet.MakaMek.Core.Data.Game.Mechanics.PilotingSkillRollContexts;
using Sanet.MakaMek.Core.Data.Units.Components;
using Sanet.MakaMek.Core.Models.Game;
using Sanet.MakaMek.Core.Models.Game.Phases;
using Sanet.MakaMek.Core.Models.Game.Players;
using Sanet.MakaMek.Core.Models.Units;
using Sanet.MakaMek.Map.Models;
using Shouldly;

namespace Sanet.MakaMek.Bots.Tests.Models;

public class BotTests : IDisposable
{
    private readonly IClientGame _clientGame= Substitute.For<IClientGame>();
    private readonly IPlayer _player = Substitute.For<IPlayer>();
    private readonly Subject<IGameCommand> _commandSubject;
    private readonly Subject<PhaseStepState?> _phaseStepChanges;
    private readonly Subject<PhaseNames> _phaseSubject;
    private readonly IDecisionEngineProvider _decisionEngineProvider = Substitute.For<IDecisionEngineProvider>();
    private readonly Bot _sut;
    private readonly IBotDecisionEngine _movementEngine = Substitute.For<IBotDecisionEngine>();

    public BotTests()
    {
        _commandSubject = new Subject<IGameCommand>();
        _phaseStepChanges = new Subject<PhaseStepState?>();
        _phaseSubject = new Subject<PhaseNames>();

        _player.Id.Returns(Guid.NewGuid());
        _player.Name.Returns("Test Bot");
        _clientGame.TurnPhase.ReturnsForAnyArgs(PhaseNames.Movement);
        _clientGame.Commands.Returns(_commandSubject.AsObservable());
        _clientGame.PhaseStepChanges.Returns(_phaseStepChanges.AsObservable());
        _clientGame.PhaseChanges.Returns(_phaseSubject.AsObservable());
        _clientGame.Id.Returns(Guid.NewGuid());
        _clientGame.PhaseStepState.Returns((PhaseStepState?)null);

        // Set up Players collection to return the player
        _clientGame.Players.Returns(new List<IPlayer> { _player });

        // Configure a mock provider to return appropriate engines for different phases

        // Engine's MakeDecision now accepts IPlayer parameter and BotSettings
        _movementEngine.MakeDecision(Arg.Any<IPlayer>(), Arg.Any<ITurnState>(), Arg.Any<BotSettings>())
            .Returns(Task.CompletedTask);
        _decisionEngineProvider.GetEngineForPhase(PhaseNames.Movement).Returns(_movementEngine);

        _sut = new Bot(_player.Id, _clientGame, _decisionEngineProvider, BotSettings.Default, decisionDelayMilliseconds: 0);
    }

    [Fact]
    public void Constructor_ShouldInitializeProperties()
    {
        // Assert
        _sut.PlayerId.ShouldBe(_player.Id);
    }

    [Fact]
    public void Constructor_ShouldSubscribeToClientGameObservables()
    {
        // Arrange
        var decisionEngineProvider = Substitute.For<IDecisionEngineProvider>();
        var movementEngine = Substitute.For<IBotDecisionEngine>();
        decisionEngineProvider.GetEngineForPhase(PhaseNames.Movement).Returns(movementEngine);

        // Act - Create a new bot and trigger phase change
        using var bot = new Bot(_player.Id, _clientGame, decisionEngineProvider, BotSettings.Default);
        _phaseSubject.OnNext(PhaseNames.Movement);

        // Assert
        bot.DecisionEngine.ShouldBe(movementEngine);
    }

    [Fact]
    public void OnPhaseChanged_WhenPhaseChanges_ShouldUpdateDecisionEngine()
    {
        // Arrange
        var movementEngine = Substitute.For<IBotDecisionEngine>();
        _decisionEngineProvider.GetEngineForPhase(PhaseNames.Movement).Returns(movementEngine);

        // Act
        _phaseSubject.OnNext(PhaseNames.Movement);

        // Assert
        _sut.DecisionEngine.ShouldBe(movementEngine);
    }

    [Fact]
    public async Task OnActivePlayerChanged_WhenActivePlayerIsThisBot_ShouldMakeDecision()
    {
        // Arrange - Set up the decision engine first
        _phaseSubject.OnNext(PhaseNames.Movement);

        // Act
        _phaseStepChanges.OnNext(new PhaseStepState(PhaseNames.Movement, _player, 1));

        // Assert
        await WaitUntilAsync(() => _movementEngine.ReceivedCalls().Any());
        await _movementEngine.Received(1).MakeDecision(_player, Arg.Any<ITurnState>(), Arg.Any<BotSettings>());
    }
    
    [Fact]
    public void OnActivePlayerChanged_WhenPhaseMismatch_ShouldNotMakeDecision()
    {
        // Arrange - Set up the decision engine first
        _clientGame.TurnPhase.Returns(PhaseNames.Initiative);
        _phaseSubject.OnNext(PhaseNames.Movement);

        // Act
        _phaseStepChanges.OnNext(new PhaseStepState(PhaseNames.Movement, _player, 1));

        // Assert
        _movementEngine.DidNotReceive().MakeDecision(Arg.Any<IPlayer>(), Arg.Any<ITurnState>(), Arg.Any<BotSettings>());
    }

    [Fact]
    public async Task OnActivePlayerChanged_WhenPhaseStepAppearsDuringDecisionDelay_ShouldDiscardDecision()
    {
        // Arrange
        var activeStep = new PhaseStepState(PhaseNames.Movement, _player, 1);
        var delay = new ControlledDelay();
        _clientGame.TurnPhase.Returns(PhaseNames.Movement);
        _clientGame.PhaseStepState.Returns((PhaseStepState?)null);
        _sut.Dispose();
        using var bot = new Bot(_player.Id, _clientGame, _decisionEngineProvider, BotSettings.Default,
            decisionDelayMilliseconds: 300, delayAsync: delay.DelayAsync);
        _phaseSubject.OnNext(PhaseNames.Movement);
        _phaseStepChanges.OnNext(activeStep);
        await delay.WaitForCallAsync(1);

        // Act - the step state becomes available without a phase-step notification
        _clientGame.PhaseStepState.Returns(activeStep);
        delay.Release(1);
        await delay.WaitForCallAsync(2);

        // Assert
        await _movementEngine.DidNotReceive().MakeDecision(Arg.Any<IPlayer>(), Arg.Any<ITurnState>(), Arg.Any<BotSettings>());
    }

    [Fact]
    public async Task OnActivePlayerChanged_WhenCurrentStepDiffersFromEvent_ShouldDiscardDecision()
    {
        // Arrange
        var activeStep = new PhaseStepState(PhaseNames.Movement, _player, 1);
        var delay = new ControlledDelay();
        _clientGame.TurnPhase.Returns(PhaseNames.Movement);
        _clientGame.PhaseStepState.Returns(new PhaseStepState(PhaseNames.End, _player, 1));
        _sut.Dispose();
        using var bot = new Bot(_player.Id, _clientGame, _decisionEngineProvider, BotSettings.Default,
            decisionDelayMilliseconds: 0, delayAsync: delay.DelayAsync);
        _phaseSubject.OnNext(PhaseNames.Movement);

        // Act
        _phaseStepChanges.OnNext(activeStep);
        await delay.WaitForCallAsync(1);

        // Assert
        await _movementEngine.DidNotReceive().MakeDecision(Arg.Any<IPlayer>(), Arg.Any<ITurnState>(), Arg.Any<BotSettings>());
    }

    [Fact]
    public async Task Dispose_DuringDecisionDelay_ShouldDiscardDecision()
    {
        // Arrange
        var activeStep = new PhaseStepState(PhaseNames.Movement, _player, 1);
        var delay = new ControlledDelay();
        _clientGame.TurnPhase.Returns(PhaseNames.Movement);
        _clientGame.PhaseStepState.Returns(activeStep);
        _sut.Dispose();
        using var bot = new Bot(_player.Id, _clientGame, _decisionEngineProvider, BotSettings.Default,
            decisionDelayMilliseconds: 300, delayAsync: delay.DelayAsync);
        _phaseSubject.OnNext(PhaseNames.Movement);
        _phaseStepChanges.OnNext(activeStep);
        await delay.WaitForCallAsync(1);

        // Act
        bot.Dispose();
        await delay.WaitForCompletionAsync(1);

        // Assert
        await _movementEngine.DidNotReceive().MakeDecision(Arg.Any<IPlayer>(), Arg.Any<ITurnState>(), Arg.Any<BotSettings>());
    }

    [Theory]
    [InlineData(PhaseNames.End, false, 1)]
    [InlineData(PhaseNames.Movement, true, 1)]
    [InlineData(PhaseNames.Movement, false, 2)]
    public async Task OnActivePlayerChanged_WhenPhaseStepFieldsChangeDuringDecisionDelay_ShouldDiscardDecision(
        PhaseNames currentPhase, bool useOtherPlayer, int unitsToPlay)
    {
        // Arrange
        var activeStep = new PhaseStepState(PhaseNames.Movement, _player, 1);
        var delay = new ControlledDelay();
        var currentPlayer = _player;
        if (useOtherPlayer)
        {
            currentPlayer = Substitute.For<IPlayer>();
            currentPlayer.Id.Returns(Guid.NewGuid());
        }
        var currentStep = new PhaseStepState(currentPhase, currentPlayer, unitsToPlay);
        _clientGame.TurnPhase.Returns(PhaseNames.Movement);
        _clientGame.PhaseStepState.Returns(activeStep);
        _sut.Dispose();
        using var bot = new Bot(_player.Id, _clientGame, _decisionEngineProvider, BotSettings.Default,
            decisionDelayMilliseconds: 300, delayAsync: delay.DelayAsync);
        _phaseSubject.OnNext(PhaseNames.Movement);
        _phaseStepChanges.OnNext(activeStep);
        await delay.WaitForCallAsync(1);

        // Act - the snapshot changes without a phase-step notification
        _clientGame.PhaseStepState.Returns(currentStep);
        delay.Release(1);
        await delay.WaitForCallAsync(2);

        // Assert
        await _movementEngine.DidNotReceive().MakeDecision(Arg.Any<IPlayer>(), Arg.Any<ITurnState>(), Arg.Any<BotSettings>());
    }

    [Fact]
    public async Task OnPhaseChanged_DuringDecisionDelay_ShouldDiscardTheOldPhaseDecision()
    {
        // Arrange
        var delay = new ControlledDelay();
        var endPhaseEngine = Substitute.For<IBotDecisionEngine>();
        var otherPlayer = Substitute.For<IPlayer>();
        otherPlayer.Id.Returns(Guid.NewGuid());
        var nextStep = new PhaseStepState(PhaseNames.End, otherPlayer, 0);
        var endPhaseDecisionStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        endPhaseEngine.MakeDecision(Arg.Any<IPlayer>(), Arg.Any<ITurnState>(), Arg.Any<BotSettings>())
            .Returns(_ =>
            {
                _clientGame.PhaseStepState.Returns(nextStep);
                _phaseStepChanges.OnNext(nextStep);
                endPhaseDecisionStarted.TrySetResult();
                return Task.CompletedTask;
            });
        _decisionEngineProvider.GetEngineForPhase(PhaseNames.End).Returns(endPhaseEngine);
        _clientGame.TurnPhase.Returns(PhaseNames.Movement);
        _clientGame.PhaseStepState.Returns(new PhaseStepState(PhaseNames.Movement, _player, 1));
        _sut.Dispose();
        using var bot = new Bot(_player.Id, _clientGame, _decisionEngineProvider, BotSettings.Default,
            decisionDelayMilliseconds: 300, delayAsync: delay.DelayAsync);
        _phaseSubject.OnNext(PhaseNames.Movement);
        _phaseStepChanges.OnNext(new PhaseStepState(PhaseNames.Movement, _player, 1));
        await delay.WaitForCallAsync(1);

        // Act - the old scheduled movement decision becomes stale before its delay expires
        _clientGame.TurnPhase.Returns(PhaseNames.End);
        _clientGame.PhaseStepState.Returns(new PhaseStepState(PhaseNames.End, _player, 0));
        _phaseSubject.OnNext(PhaseNames.End);
        _phaseStepChanges.OnNext(new PhaseStepState(PhaseNames.End, _player, 0));
        delay.Release(1);
        await delay.WaitForCallAsync(2);
        delay.Release(2);
        await delay.WaitForCallAsync(3);
        delay.Release(3);
        await endPhaseDecisionStarted.Task.WaitAsync(TimeSpan.FromSeconds(5));

        // Assert - only the fresh end-phase decision executes
        await endPhaseEngine.Received(1).MakeDecision(_player, Arg.Any<ITurnState>(), Arg.Any<BotSettings>());
        await _movementEngine.DidNotReceive().MakeDecision(Arg.Any<IPlayer>(), Arg.Any<ITurnState>(), Arg.Any<BotSettings>());
    }

    [Fact]
    public async Task OnActivePlayerChanged_DuringDecisionDelay_ShouldDiscardOldDecisionAndRunFreshBotTurn()
    {
        // Arrange
        var delay = new ControlledDelay();
        var otherPlayer = Substitute.For<IPlayer>();
        otherPlayer.Id.Returns(Guid.NewGuid());
        var firstStep = new PhaseStepState(PhaseNames.Movement, _player, 1);
        var otherPlayersStep = new PhaseStepState(PhaseNames.Movement, otherPlayer, 1);
        var nextBotStep = new PhaseStepState(PhaseNames.Movement, _player, 2);
        _movementEngine.MakeDecision(Arg.Any<IPlayer>(), Arg.Any<ITurnState>(), Arg.Any<BotSettings>())
            .Returns(_ =>
            {
                _clientGame.PhaseStepState.Returns(otherPlayersStep);
                _phaseStepChanges.OnNext(otherPlayersStep);
                return Task.CompletedTask;
            });
        _clientGame.TurnPhase.Returns(PhaseNames.Movement);
        _clientGame.PhaseStepState.Returns(firstStep);
        _sut.Dispose();
        using var bot = new Bot(_player.Id, _clientGame, _decisionEngineProvider, BotSettings.Default,
            decisionDelayMilliseconds: 300, delayAsync: delay.DelayAsync);
        _phaseSubject.OnNext(PhaseNames.Movement);
        _phaseStepChanges.OnNext(firstStep);
        await delay.WaitForCallAsync(1);

        // Act - the active step advances away and then returns with a fresh step for this bot
        _clientGame.PhaseStepState.Returns(otherPlayersStep);
        _phaseStepChanges.OnNext(otherPlayersStep);
        _clientGame.PhaseStepState.Returns(nextBotStep);
        _phaseStepChanges.OnNext(nextBotStep);
        delay.Release(1);
        await delay.WaitForCallAsync(2);
        delay.Release(2);
        await delay.WaitForCallAsync(3);
        delay.Release(3);
        await WaitUntilAsync(() => _movementEngine.ReceivedCalls().Any());

        // Assert - the stale request was discarded and the new active step got one decision
        await _movementEngine.Received(1).MakeDecision(_player, Arg.Any<ITurnState>(), Arg.Any<BotSettings>());
    }

    [Fact]
    public void OnActivePlayerChanged_WhenActivePlayerIsOtherPlayer_ShouldNotMakeDecision()
    {
        // Arrange
        var otherPlayer = Substitute.For<IPlayer>();
        otherPlayer.Id.Returns(Guid.NewGuid());

        // Act
        _phaseStepChanges.OnNext(new PhaseStepState(PhaseNames.Movement, otherPlayer, 1));

        // Assert
        _movementEngine.DidNotReceive().MakeDecision(Arg.Any<IPlayer>(), Arg.Any<ITurnState>(), Arg.Any<BotSettings>());
    }

    [Fact]
    public void OnActivePlayerChanged_WhenActivePlayerIsNull_ShouldNotMakeDecision()
    {
        // Act
        _phaseStepChanges.OnNext(null);

        // Assert
        _movementEngine.DidNotReceive().MakeDecision(Arg.Any<IPlayer>(), Arg.Any<ITurnState>(), Arg.Any<BotSettings>());
    }

    [Fact]
    public void OnGameEnded_WhenGameEndedCommand_ShouldDispose()
    {
        // Arrange
        var gameEndedCommand = new GameEndedCommand
        {
            GameOriginId = _clientGame.Id,
            Reason = GameEndReason.Victory
        };

        // Set up the decision engine first
        _phaseSubject.OnNext(PhaseNames.Movement);

        // Act - Send GameEndedCommand through Commands observable
        _commandSubject.OnNext(gameEndedCommand);

        // Assert - Verify that the bot was disposed by checking that subsequent active player changes don't trigger decisions
        Should.NotThrow(() =>
        {
            _phaseSubject.OnNext(PhaseNames.Movement);
            _phaseStepChanges.OnNext(new PhaseStepState(PhaseNames.Movement, _player, 1));
        });
    }

    [Fact]
    public void Dispose_ShouldUnsubscribeFromObservables()
    {
        // Act
        _sut.Dispose();

        // Assert - Should not throw when triggering observables after disposal
        _phaseSubject.OnNext(PhaseNames.Movement);
        _phaseStepChanges.OnNext(new PhaseStepState(PhaseNames.Movement, _player, 1));
    }

    [Fact]
    public void Dispose_ShouldPreventActionsAfterDisposal()
    {
        // Arrange
        _phaseSubject.OnNext(PhaseNames.Movement);

        // Act
        _sut.Dispose();
        _phaseStepChanges.OnNext(new PhaseStepState(PhaseNames.Movement, _player, 1));

        // Assert - Should not make a decision after disposal
        _movementEngine.DidNotReceive().MakeDecision(Arg.Any<IPlayer>(), Arg.Any<ITurnState>(), Arg.Any<BotSettings>());
    }

    [Fact]
    public async Task OnActivePlayerChanged_WhenPlayerNotFound_ShouldWriteToLog()
    {
        // Arrange
        var clientGame = Substitute.For<IClientGame>();
        var logger = Substitute.For<ILogger<ClientGame>>();
        var commandSubject = new Subject<IGameCommand>();
        var phaseStepChanges = new Subject<PhaseStepState?>();
        var phaseSubject = new Subject<PhaseNames>();
        var decisionEngineProvider = Substitute.For<IDecisionEngineProvider>();
        var movementEngine = Substitute.For<IBotDecisionEngine>();
        var playerId = Guid.NewGuid();
        var player = Substitute.For<IPlayer>();
        player.Id.Returns(playerId);

        clientGame.Commands.Returns(commandSubject.AsObservable());
        clientGame.TurnPhase.Returns(PhaseNames.Movement);
        clientGame.PhaseStepChanges.Returns(phaseStepChanges.AsObservable());
        clientGame.PhaseChanges.Returns(phaseSubject.AsObservable());
        clientGame.Id.Returns(Guid.NewGuid());
        clientGame.Players.Returns(new List<IPlayer>()); // Empty player list
        clientGame.Logger.Returns(logger);

        decisionEngineProvider.GetEngineForPhase(PhaseNames.Movement).Returns(movementEngine);

        try
        {
            using var bot = new Bot(playerId, clientGame, decisionEngineProvider, BotSettings.Default);

            // Set up the decision engine
            phaseSubject.OnNext(PhaseNames.Movement);

            // Act - Trigger decision-making when a player is not found
            phaseStepChanges.OnNext(new PhaseStepState(PhaseNames.Movement, player, 1));

            // Give async operation time to complete
            await WaitUntilAsync(() => logger.ReceivedCalls().Any());

            // Assert
            logger.Received(1).Log(
                LogLevel.Warning,
                Arg.Any<EventId>(),
                Arg.Is<object>(o => o.ToString()!.Contains($"Bot with PlayerId {playerId} not found in game players")),
                Arg.Any<Exception>(),
                Arg.Any<Func<object, Exception?, string>>());
        }
        finally
        {
            commandSubject.Dispose();
            phaseStepChanges.Dispose();
            phaseSubject.Dispose();
        }
    }

    [Fact]
    public async Task OnActivePlayerChanged_InEndPhase_ShouldMakeDecision()
    {
        // Arrange - Simulate End Phase (client-driven)
        var endPhaseEngine = Substitute.For<IBotDecisionEngine>();
        endPhaseEngine.MakeDecision(Arg.Any<IPlayer>(), Arg.Any<ITurnState>(), Arg.Any<BotSettings>()).Returns(Task.CompletedTask);
        _decisionEngineProvider.GetEngineForPhase(PhaseNames.End).Returns(endPhaseEngine);
        _clientGame.TurnPhase.Returns(PhaseNames.End);

        // Act - Phase changes to End, then active player is set (client-driven)
        _phaseSubject.OnNext(PhaseNames.End);
        _phaseStepChanges.OnNext(new PhaseStepState(PhaseNames.End, _player, 0));

        // Assert - Bot should act in the End Phase
        await WaitUntilAsync(() => endPhaseEngine.ReceivedCalls().Any());
        await endPhaseEngine.Received(1).MakeDecision(_player, Arg.Any<ITurnState>(), Arg.Any<BotSettings>());
    }

    [Fact]
    public async Task OnWeaponConfigurationCommand_WhenActivePlayerMatches_ShouldMakeDecision()
    {
        // Arrange
        var weaponsEngine = Substitute.For<IBotDecisionEngine>();
        weaponsEngine.MakeDecision(Arg.Any<IPlayer>(), Arg.Any<ITurnState>(), Arg.Any<BotSettings>()).Returns(Task.CompletedTask);
        _decisionEngineProvider.GetEngineForPhase(PhaseNames.WeaponsAttack).Returns(weaponsEngine);
        
        _clientGame.TurnPhase.Returns(PhaseNames.WeaponsAttack);
        _clientGame.PhaseStepState.Returns(new PhaseStepState(PhaseNames.WeaponsAttack, _player, 1));
        var unit = Substitute.For<IUnit>();
        var unitId = Guid.NewGuid();
        unit.Id.Returns(unitId);
        _player.Units.Returns([unit]);

        var weaponConfigCommand = new WeaponConfigurationCommand
        {
            PlayerId = _player.Id,
            UnitId = unitId,
            Configuration = new WeaponConfiguration
            {
                Type = WeaponConfigurationType.TorsoRotation,
                Value = 1
            },
            GameOriginId = _clientGame.Id,
            Timestamp = DateTime.UtcNow
        };

        // Set up the decision engine
        _phaseSubject.OnNext(PhaseNames.WeaponsAttack);

        // Act
        _commandSubject.OnNext(weaponConfigCommand);

        // Assert
        await WaitUntilAsync(() => weaponsEngine.ReceivedCalls().Any());
        await weaponsEngine.Received(1).MakeDecision(_player, Arg.Is<ITurnState>(ts => ts.PhaseActiveUnitId == weaponConfigCommand.UnitId), Arg.Any<BotSettings>());
    }

    [Fact]
    public void OnWeaponConfigurationCommand_WhenActivePlayerIsDifferent_ShouldNotMakeDecision()
    {
        // Arrange
        var weaponsEngine = Substitute.For<IBotDecisionEngine>();
        weaponsEngine.MakeDecision(Arg.Any<IPlayer>(), Arg.Any<ITurnState>(), Arg.Any<BotSettings>()).Returns(Task.CompletedTask);
        _decisionEngineProvider.GetEngineForPhase(PhaseNames.WeaponsAttack).Returns(weaponsEngine);
        
        var otherPlayer = Substitute.For<IPlayer>();
        otherPlayer.Id.Returns(Guid.NewGuid());
        
        _clientGame.TurnPhase.Returns(PhaseNames.WeaponsAttack);
        _clientGame.PhaseStepState.Returns(new PhaseStepState(PhaseNames.WeaponsAttack, otherPlayer, 1));

        var weaponConfigCommand = new WeaponConfigurationCommand
        {
            PlayerId = _player.Id,
            UnitId = Guid.NewGuid(),
            Configuration = new WeaponConfiguration
            {
                Type = WeaponConfigurationType.TorsoRotation,
                Value = 1
            },
            GameOriginId = _clientGame.Id,
            Timestamp = DateTime.UtcNow
        };

        // Set up the decision engine
        _phaseSubject.OnNext(PhaseNames.WeaponsAttack);

        // Act
        _commandSubject.OnNext(weaponConfigCommand);

        // Assert
        weaponsEngine.DidNotReceive().MakeDecision(Arg.Any<IPlayer>(), Arg.Any<ITurnState>(), Arg.Any<BotSettings>());
    }

    [Fact]
    public async Task MakeDecision_ShouldPassTurnStateWithCorrectGameIdAndTurnNumber()
    {
        // Arrange
        ITurnState? capturedTurnState = null;
        _movementEngine.MakeDecision(Arg.Any<IPlayer>(),
            Arg.Do<ITurnState>(ts => capturedTurnState = ts), Arg.Any<BotSettings>()).Returns(Task.CompletedTask);
        
        // Set up game properties
        var expectedGameId = Guid.NewGuid();
        const int expectedTurnNumber = 5;
        _clientGame.Id.Returns(expectedGameId);
        _clientGame.Turn.Returns(expectedTurnNumber);

        // Act - Trigger decision-making
        _phaseSubject.OnNext(PhaseNames.Movement);
        _phaseStepChanges.OnNext(new PhaseStepState(PhaseNames.Movement, _player, 1));

        await WaitUntilAsync(() => capturedTurnState != null);

        // Assert
        capturedTurnState.ShouldNotBeNull();
        capturedTurnState.PhaseActiveUnitId.ShouldBeNull();
        capturedTurnState.GameId.ShouldBe(expectedGameId);
        capturedTurnState.TurnNumber.ShouldBe(expectedTurnNumber);
    }

    [Fact]
    public async Task OnTurnIncrementedCommand_ShouldResetTurnStateWithNewTurnNumber()
    {
        // Arrange
        ITurnState? capturedTurnState = null;
        _movementEngine.MakeDecision(Arg.Any<IPlayer>(), 
            Arg.Do<ITurnState>(ts => capturedTurnState = ts), Arg.Any<BotSettings>()).Returns(Task.CompletedTask);
        
        var expectedGameId = Guid.NewGuid();
        const int initialTurnNumber = 3;
        const int newTurnNumber = 4;
        _clientGame.Id.Returns(expectedGameId);
        _clientGame.Turn.Returns(initialTurnNumber);

        // Set up the initial phase and make the first decision to establish the initial state
        _phaseSubject.OnNext(PhaseNames.Movement);
        _phaseStepChanges.OnNext(new PhaseStepState(PhaseNames.Movement, _player, 1));
        await WaitUntilAsync(() => capturedTurnState != null);
        
        // Reset captured state for next test
        capturedTurnState = null;
        _clientGame.Turn.Returns(newTurnNumber);

        // Act - Send TurnIncrementedCommand and trigger a new decision
        var turnIncrementedCommand = new TurnIncrementedCommand
        {
            GameOriginId = expectedGameId,
            TurnNumber = newTurnNumber,
            Timestamp = DateTime.UtcNow
        };
        _commandSubject.OnNext(turnIncrementedCommand);
        _phaseStepChanges.OnNext(new PhaseStepState(PhaseNames.Movement, _player, 1));

        await WaitUntilAsync(() => capturedTurnState != null);

        // Assert
        capturedTurnState.ShouldNotBeNull();
        capturedTurnState.GameId.ShouldBe(expectedGameId);
        capturedTurnState.TurnNumber.ShouldBe(newTurnNumber);
    }

    [Fact]
    public async Task OnMechStandUpCommand_WhenUnitBelongsToBot_ShouldMakeDecision()
    {
        // Arrange
        var movementEngine = Substitute.For<IBotDecisionEngine>();
        movementEngine.MakeDecision(Arg.Any<IPlayer>(), Arg.Any<ITurnState>(), Arg.Any<BotSettings>()).Returns(Task.CompletedTask);
        _decisionEngineProvider.GetEngineForPhase(PhaseNames.Movement).Returns(movementEngine);

        _clientGame.TurnPhase.Returns(PhaseNames.Movement);
        _clientGame.PhaseStepState.Returns(new PhaseStepState(PhaseNames.Movement, _player, 1));
        
        // Set up a unit belonging to bot
        var unitId = Guid.NewGuid();
        var botUnit = Substitute.For<IUnit>();
        botUnit.Id.Returns(unitId);
        _player.Units.Returns(new List<IUnit> { botUnit });

        var standUpCommand = new MechStandUpCommand
        {
            GameOriginId = _clientGame.Id,
            UnitId = unitId,
            PilotingSkillRoll = new PilotingSkillRollData
            {
                RollContext = new PilotingSkillRollContext(PilotingSkillRollType.GyroHit),
                DiceResults = [],
                IsSuccessful = false,
                PsrBreakdown = new PsrBreakdown
                {
                    BasePilotingSkill = 0,
                    Modifiers = []
                }
            }, // Dummy data
            NewFacing = HexDirection.Top,
            Timestamp = DateTime.UtcNow
        };

        // Set up the decision engine
        _phaseSubject.OnNext(PhaseNames.Movement);

        // Act
        _commandSubject.OnNext(standUpCommand);

        // Assert
        await WaitUntilAsync(() => movementEngine.ReceivedCalls().Any());
        await movementEngine.Received(1).MakeDecision(_player, Arg.Is<ITurnState>(ts => ts.PhaseActiveUnitId == unitId), Arg.Any<BotSettings>());
    }

    [Fact]
    public void OnMechStandUpCommand_WhenUnitDoesNotBelongToBot_ShouldNotMakeDecision()
    {
        // Arrange
        var movementEngine = Substitute.For<IBotDecisionEngine>();
        movementEngine.MakeDecision(Arg.Any<IPlayer>(), Arg.Any<ITurnState>(), Arg.Any<BotSettings>()).Returns(Task.CompletedTask);
        _decisionEngineProvider.GetEngineForPhase(PhaseNames.Movement).Returns(movementEngine);

        _clientGame.TurnPhase.Returns(PhaseNames.Movement);
        _clientGame.PhaseStepState.Returns(new PhaseStepState(PhaseNames.Movement, _player, 1));

        // Set up a unit NOT belonging to bot
        var unitId = Guid.NewGuid(); // Unit ID
        _player.Units.Returns(new List<IUnit>()); // Bot has no units

        var standUpCommand = new MechStandUpCommand
        {
            GameOriginId = _clientGame.Id,
            UnitId = unitId, // Some other unit
            PilotingSkillRoll = new PilotingSkillRollData
            {
                RollContext = new PilotingSkillRollContext(PilotingSkillRollType.GyroHit),
                DiceResults = [],
                IsSuccessful = false,
                PsrBreakdown = new PsrBreakdown
                {
                    BasePilotingSkill = 0,
                    Modifiers = []
                }
            },
            NewFacing = HexDirection.Top,
            Timestamp = DateTime.UtcNow
        };

        // Set up the decision engine
        _phaseSubject.OnNext(PhaseNames.Movement);

        // Act
        _commandSubject.OnNext(standUpCommand);

        // Assert
        movementEngine.DidNotReceive().MakeDecision(Arg.Any<IPlayer>(), Arg.Any<ITurnState>(), Arg.Any<BotSettings>());
    }
    
    [Fact]
    public async Task OnMechFallCommand_WhenUnitBelongsToBot_ShouldMakeDecision()
    {
        // Arrange
        var movementEngine = Substitute.For<IBotDecisionEngine>();
        movementEngine.MakeDecision(Arg.Any<IPlayer>(), Arg.Any<ITurnState>(), Arg.Any<BotSettings>()).Returns(Task.CompletedTask);
        _decisionEngineProvider.GetEngineForPhase(PhaseNames.Movement).Returns(movementEngine);

        _clientGame.TurnPhase.Returns(PhaseNames.Movement);
        _clientGame.PhaseStepState.Returns(new PhaseStepState(PhaseNames.Movement, _player, 1));
        
        // Set up a unit belonging to bot
        var unitId = Guid.NewGuid();
        var botUnit = Substitute.For<IUnit>();
        botUnit.Id.Returns(unitId);
        _player.Units.Returns(new List<IUnit> { botUnit });

        var fallCommand = new MechFallCommand
        {
            GameOriginId = _clientGame.Id,
            UnitId = unitId,
            Timestamp = DateTime.UtcNow,
            DamageData = null
        };

        // Set up the decision engine
        _phaseSubject.OnNext(PhaseNames.Movement);

        // Act
        _commandSubject.OnNext(fallCommand);

        // Assert
        await WaitUntilAsync(() => movementEngine.ReceivedCalls().Any());
        await movementEngine.Received(1).MakeDecision(_player, Arg.Is<ITurnState>(ts => ts.PhaseActiveUnitId == unitId), Arg.Any<BotSettings>());
    }

    [Fact]
    public void OnMechFallCommand_WhenUnitHasCompletedItsMove_ShouldNotMakeDecision()
    {
        // Arrange - a jump landing check: the server already completed the move and moved the turn on,
        // so deciding again would send a second move for the same unit
        var movementEngine = Substitute.For<IBotDecisionEngine>();
        movementEngine.MakeDecision(Arg.Any<IPlayer>(), Arg.Any<ITurnState>(), Arg.Any<BotSettings>()).Returns(Task.CompletedTask);
        _decisionEngineProvider.GetEngineForPhase(PhaseNames.Movement).Returns(movementEngine);

        _clientGame.TurnPhase.Returns(PhaseNames.Movement);
        _clientGame.PhaseStepState.Returns(new PhaseStepState(PhaseNames.Movement, _player, 1));

        var unitId = Guid.NewGuid();
        var botUnit = Substitute.For<IUnit>();
        botUnit.Id.Returns(unitId);
        botUnit.HasMoved.Returns(true);
        _player.Units.Returns(new List<IUnit> { botUnit });

        var fallCommand = new MechFallCommand
        {
            GameOriginId = _clientGame.Id,
            UnitId = unitId,
            Timestamp = DateTime.UtcNow,
            DamageData = null
        };

        _phaseSubject.OnNext(PhaseNames.Movement);

        // Act
        _commandSubject.OnNext(fallCommand);

        // Assert
        movementEngine.DidNotReceive().MakeDecision(Arg.Any<IPlayer>(), Arg.Any<ITurnState>(), Arg.Any<BotSettings>());
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task OnMechFallCommand_WhenWaterOrRubbleFallCompletesMovementDuringDecisionDelay_ShouldNotSubmitAnotherAction(bool isWaterFall)
    {
        // Arrange
        var delay = new ControlledDelay();
        _sut.Dispose();
        var movementEngine = new MovementEngine(_clientGame, Substitute.For<ITacticalEvaluator>());
        _decisionEngineProvider.GetEngineForPhase(PhaseNames.Movement).Returns(movementEngine);
        _clientGame.TurnPhase.Returns(PhaseNames.Movement);
        _clientGame.PhaseStepState.Returns(new PhaseStepState(PhaseNames.Movement, _player, 1));

        var unit = Sanet.MakaMek.Bots.Tests.Models.DecisionEngines.MovementEngineTests.CreateTestMech();
        unit.SetProne();
        _player.Units.Returns([unit]);
        _player.AliveUnits.Returns([unit]);
        _clientGame.Players.Returns([_player]);

        using var bot = new Bot(_player.Id, _clientGame, _decisionEngineProvider, BotSettings.Default,
            decisionDelayMilliseconds: 250, delayAsync: delay.DelayAsync);

        // Act - movement completion arrives after a water or rubble fall but before the delayed decision
        _phaseSubject.OnNext(PhaseNames.Movement);
        _commandSubject.OnNext(new MechFallCommand
        {
            GameOriginId = _clientGame.Id,
            UnitId = unit.Id,
            Timestamp = DateTime.UtcNow,
            DamageData = null,
            FallPilotingSkillRoll = new PilotingSkillRollData
            {
                RollContext = isWaterFall ? new EnteringDeepWaterRollContext(1) : new RubbleEntryRollContext(),
                DiceResults = [2, 2],
                IsSuccessful = false,
                PsrBreakdown = new PsrBreakdown { BasePilotingSkill = 4, Modifiers = [] }
            }
        });
        await delay.WaitForCallAsync(1);
        unit.Move(MovementPath.CreateSingleSegmentPath(unit.Position!), null);
        delay.Release(1);
        await delay.WaitForCallAsync(2);

        // Assert - the now-completed unit no longer produces a movement or stand-up command
        await _clientGame.DidNotReceive().MoveUnit(Arg.Any<MoveUnitCommand>());
        await _clientGame.DidNotReceive().TryStandupUnit(Arg.Any<TryStandupCommand>());
    }

    [Fact]
    public async Task OnMechFallCommand_WhenUnitRemainsEligibleToAct_ShouldAllowStandup()
    {
        // Arrange
        _sut.Dispose();
        var movementEngine = new MovementEngine(_clientGame, Substitute.For<ITacticalEvaluator>());
        _decisionEngineProvider.GetEngineForPhase(PhaseNames.Movement).Returns(movementEngine);
        _clientGame.TurnPhase.Returns(PhaseNames.Movement);
        _clientGame.PhaseStepState.Returns(new PhaseStepState(PhaseNames.Movement, _player, 1));

        var unit = Sanet.MakaMek.Bots.Tests.Models.DecisionEngines.MovementEngineTests.CreateTestMech();
        unit.SetProne();
        _player.Units.Returns([unit]);
        _player.AliveUnits.Returns([unit]);
        _clientGame.Players.Returns([_player]);
        TryStandupCommand? standupCommand = null;
        _clientGame.TryStandupUnit(Arg.Do<TryStandupCommand>(command => standupCommand = command))
            .Returns(Task.FromResult(true));

        using var bot = new Bot(_player.Id, _clientGame, _decisionEngineProvider, BotSettings.Default,
            decisionDelayMilliseconds: 0);

        // Act
        _phaseSubject.OnNext(PhaseNames.Movement);
        _commandSubject.OnNext(new MechFallCommand
        {
            GameOriginId = _clientGame.Id,
            UnitId = unit.Id,
            Timestamp = DateTime.UtcNow,
            DamageData = null,
            FallPilotingSkillRoll = new PilotingSkillRollData
            {
                RollContext = new RubbleEntryRollContext(),
                DiceResults = [2, 2],
                IsSuccessful = false,
                PsrBreakdown = new PsrBreakdown { BasePilotingSkill = 4, Modifiers = [] }
            }
        });

        // Assert
        await WaitUntilAsync(() => standupCommand is not null);
        standupCommand!.Value.UnitId.ShouldBe(unit.Id);
        await _clientGame.Received(1).TryStandupUnit(Arg.Any<TryStandupCommand>());
    }

    [Theory]
    [InlineData(true, false, false)]
    [InlineData(false, true, false)]
    [InlineData(false, false, true)]
    public async Task OnMovementDecision_WhenPinnedUnitStopsBeingEligibleDuringDelay_ShouldSkipDecision(
        bool markUnitMoved, bool removeUnit, bool removePlayer)
    {
        // Arrange
        var activeStep = new PhaseStepState(PhaseNames.Movement, _player, 1);
        var delay = new ControlledDelay();
        var unit = Substitute.For<IUnit>();
        unit.Id.Returns(Guid.NewGuid());
        unit.IsOutOfCommission.Returns(false);
        unit.HasMoved.Returns(false);
        var units = new List<IUnit> { unit };
        var players = new List<IPlayer> { _player };
        _player.Units.Returns(units);
        _clientGame.Players.Returns(players);
        _clientGame.TurnPhase.Returns(PhaseNames.Movement);
        _clientGame.PhaseStepState.Returns(activeStep);
        _sut.Dispose();
        using var bot = new Bot(_player.Id, _clientGame, _decisionEngineProvider, BotSettings.Default,
            decisionDelayMilliseconds: 300, delayAsync: delay.DelayAsync);
        _phaseSubject.OnNext(PhaseNames.Movement);
        _commandSubject.OnNext(new MechStandUpCommand
        {
            GameOriginId = _clientGame.Id,
            UnitId = unit.Id,
            PilotingSkillRoll = null!,
            NewFacing = HexDirection.Top
        });
        await delay.WaitForCallAsync(1);

        // Act - invalidate the pinned unit without advancing the phase-step snapshot
        if (markUnitMoved) unit.HasMoved.Returns(true);
        if (removeUnit) units.Clear();
        if (removePlayer) players.Clear();
        delay.Release(1);
        await delay.WaitForCallAsync(2);

        // Assert
        await _movementEngine.DidNotReceive().MakeDecision(Arg.Any<IPlayer>(), Arg.Any<ITurnState>(), Arg.Any<BotSettings>());
    }

    [Fact]
    public void OnMechFallCommand_WhenUnitDoesNotBelongToBot_ShouldNotMakeDecision()
    {
        // Arrange
        var movementEngine = Substitute.For<IBotDecisionEngine>();
        movementEngine.MakeDecision(Arg.Any<IPlayer>(), Arg.Any<ITurnState>(), Arg.Any<BotSettings>()).Returns(Task.CompletedTask);
        _decisionEngineProvider.GetEngineForPhase(PhaseNames.Movement).Returns(movementEngine);

        _clientGame.TurnPhase.Returns(PhaseNames.Movement);
        _clientGame.PhaseStepState.Returns(new PhaseStepState(PhaseNames.Movement, _player, 1));

        // Set up a unit NOT belonging to bot
        var unitId = Guid.NewGuid(); // Unit ID
        _player.Units.Returns(new List<IUnit>()); // Bot has no units

        var fallCommand = new MechFallCommand
        {
            GameOriginId = _clientGame.Id,
            UnitId = unitId, // Some other unit
            Timestamp = DateTime.UtcNow,
            DamageData = null
        };

        // Set up the decision engine
        _phaseSubject.OnNext(PhaseNames.Movement);

        // Act
        _commandSubject.OnNext(fallCommand);

        // Assert
        movementEngine.DidNotReceive().MakeDecision(Arg.Any<IPlayer>(), Arg.Any<ITurnState>(), Arg.Any<BotSettings>());
    }
    
    [Fact]
    public void OnMechFallCommand_WhenNotMovementPhase_ShouldNotMakeDecision()
    {
        // Arrange
        const PhaseNames phase = PhaseNames.WeaponsAttack;
        var decisionEngine = Substitute.For<IBotDecisionEngine>();
        decisionEngine.MakeDecision(Arg.Any<IPlayer>(), Arg.Any<ITurnState>(), Arg.Any<BotSettings>()).Returns(Task.CompletedTask);
        _decisionEngineProvider.GetEngineForPhase(phase).Returns(decisionEngine);

        _clientGame.TurnPhase.Returns(phase);
        _clientGame.PhaseStepState.Returns(new PhaseStepState(phase, _player, 1));
        
        // Set up a unit belonging to bot
        var unitId = Guid.NewGuid();
        var botUnit = Substitute.For<IUnit>();
        botUnit.Id.Returns(unitId);
        _player.Units.Returns(new List<IUnit> { botUnit });

        var fallCommand = new MechFallCommand
        {
            GameOriginId = _clientGame.Id,
            UnitId = unitId,
            Timestamp = DateTime.UtcNow,
            DamageData = null
        };

        // Set up the decision engine
        _phaseSubject.OnNext(phase);

        // Act
        _commandSubject.OnNext(fallCommand);

        // Assert
        decisionEngine.DidNotReceive().MakeDecision(Arg.Any<IPlayer>(), Arg.Any<ITurnState>(), Arg.Any<BotSettings>());
    }

    [Fact]
    public async Task MakeDecision_ShouldPassConfiguredBotSettings()
    {
        var settings = new BotSettings(0.7f);
        var decisionEngineProvider = Substitute.For<IDecisionEngineProvider>();
        var movementEngine = Substitute.For<IBotDecisionEngine>();
        movementEngine.MakeDecision(Arg.Any<IPlayer>(), Arg.Any<ITurnState>(), Arg.Any<BotSettings>())
            .Returns(Task.CompletedTask);
        decisionEngineProvider.GetEngineForPhase(PhaseNames.Movement).Returns(movementEngine);

        using var bot = new Bot(
            _player.Id,
            _clientGame,
            decisionEngineProvider,
            settings,
            decisionDelayMilliseconds: 0);

        _phaseSubject.OnNext(PhaseNames.Movement);
        _phaseStepChanges.OnNext(new PhaseStepState(PhaseNames.Movement, _player, 1));

        await WaitUntilAsync(() => movementEngine.ReceivedCalls().Any());

        await movementEngine.Received().MakeDecision(
            _player,
            Arg.Any<ITurnState>(),
            Arg.Is<BotSettings>(s => Math.Abs(s.AggressivenessIndex - 0.7f) < 0.05));
    }

    [Fact]
    public async Task MakeDecision_WhenEngineThrows_ShouldLogErrorAndRetry()
    {
        // Arrange
        var logger = Substitute.For<ILogger>();
        _clientGame.Logger.Returns(logger);
        var activeStep = new PhaseStepState(PhaseNames.Movement, _player, 3);
        _clientGame.PhaseStepState.Returns(activeStep);
        var engine = Substitute.For<IBotDecisionEngine>();
        engine.MakeDecision(Arg.Any<IPlayer>(), Arg.Any<ITurnState>(), Arg.Any<BotSettings>())
            .Returns(_ => Task.FromException(new InvalidOperationException("engine failure")), _ => Task.CompletedTask);
        using var bot = CreateBotWithShortRetryDelay(engine);

        // Act
        _phaseStepChanges.OnNext(activeStep);

        // Assert
        await WaitUntilAsync(() => engine.ReceivedCalls().Count() >= 2);
        var errorLog = logger.ReceivedCalls().Single(call =>
            call.GetArguments()[0] is LogLevel.Error
            && call.GetArguments()[2] is IReadOnlyList<KeyValuePair<string, object?>> state
            && state.Any(entry => entry.Key == "Message" && Equals(entry.Value, "engine failure")));
        var errorState = (IReadOnlyList<KeyValuePair<string, object?>>)errorLog.GetArguments()[2]!;
        errorState.ShouldContain(entry => entry.Key == "Message" && Equals(entry.Value, "engine failure"));
        errorState.ShouldContain(entry => entry.Key == "Phase" && Equals(entry.Value, PhaseNames.Movement));
        errorState.ShouldContain(entry => entry.Key == "ActivePlayerId" && Equals(entry.Value, _player.Id));
        errorState.ShouldContain(entry => entry.Key == "UnitsToPlay" && Equals(entry.Value, 3));
    }

    [Fact]
    public async Task MakeDecision_WhenBotStaysActiveWithoutProgress_ShouldRetryDecision()
    {
        // Arrange - the engine returns without the game moving on, as when its command is not sent
        var logger = Substitute.For<ILogger>();
        _clientGame.Logger.Returns(logger);
        var activeStep = new PhaseStepState(PhaseNames.Movement, _player, 1);
        _clientGame.PhaseStepState.Returns(activeStep);
        var engine = Substitute.For<IBotDecisionEngine>();
        engine.MakeDecision(Arg.Any<IPlayer>(), Arg.Any<ITurnState>(), Arg.Any<BotSettings>())
            .Returns(Task.CompletedTask);
        using var bot = CreateBotWithShortRetryDelay(engine);

        // Act
        _phaseStepChanges.OnNext(activeStep);

        // Assert
        await WaitUntilAsync(() => engine.ReceivedCalls().Count() >= 2);
        logger.Received().Log(
            LogLevel.Warning,
            Arg.Any<EventId>(),
            Arg.Is<object>(o => o.ToString()!.Contains("retrying (1/3)")),
            Arg.Any<Exception>(),
            Arg.Any<Func<object, Exception?, string>>());
    }

    [Fact]
    public async Task MakeDecision_WhenGameMovesOn_ShouldNotRetryDecision()
    {
        // Arrange - the engine's command is accepted and the server hands the turn to another player
        var otherPlayer = Substitute.For<IPlayer>();
        otherPlayer.Id.Returns(Guid.NewGuid());
        var activeStep = new PhaseStepState(PhaseNames.Movement, _player, 1);
        var nextStep = new PhaseStepState(PhaseNames.Movement, otherPlayer, 1);
        var delay = new ControlledDelay();
        _clientGame.PhaseStepState.Returns(activeStep);
        var engine = Substitute.For<IBotDecisionEngine>();
        engine.MakeDecision(Arg.Any<IPlayer>(), Arg.Any<ITurnState>(), Arg.Any<BotSettings>())
            .Returns(_ =>
            {
                _clientGame.PhaseStepState.Returns(nextStep);
                _phaseStepChanges.OnNext(nextStep);
                return Task.CompletedTask;
            });
        using var bot = CreateBotWithShortRetryDelay(engine, delayAsync: delay.DelayAsync);

        // Act
        _phaseStepChanges.OnNext(activeStep);
        await delay.WaitForCallAsync(1);
        delay.Release(1);
        await WaitUntilAsync(() => engine.ReceivedCalls().Any());
        await delay.WaitForCallAsync(2);

        // Assert
        await engine.Received(1).MakeDecision(Arg.Any<IPlayer>(), Arg.Any<ITurnState>(), Arg.Any<BotSettings>());
    }

    [Fact]
    public async Task MakeDecision_WhenCommandAwaitsAcknowledgement_ShouldWaitInsteadOfRetrying()
    {
        // Arrange - the bot's command is still in flight for longer than the retry delay
        var activeStep = new PhaseStepState(PhaseNames.Movement, _player, 1);
        var delay = new ControlledDelay();
        _clientGame.PhaseStepState.Returns(activeStep);
        _clientGame.HasPendingCommands.Returns(true);
        var engine = Substitute.For<IBotDecisionEngine>();
        engine.MakeDecision(Arg.Any<IPlayer>(), Arg.Any<ITurnState>(), Arg.Any<BotSettings>())
            .Returns(Task.CompletedTask);
        using var bot = CreateBotWithShortRetryDelay(engine, delayAsync: delay.DelayAsync);

        // Act
        _phaseStepChanges.OnNext(activeStep);
        await delay.WaitForCallAsync(1);
        delay.Release(1);
        await WaitUntilAsync(() => engine.ReceivedCalls().Any());
        await delay.WaitForCallAsync(2);
        delay.Release(2);
        await delay.WaitForCallAsync(3);

        // Assert
        await engine.Received(1).MakeDecision(Arg.Any<IPlayer>(), Arg.Any<ITurnState>(), Arg.Any<BotSettings>());
    }

    [Fact]
    public async Task MakeDecision_WhenRetriesAreExhausted_ShouldLogErrorAndStopRetrying()
    {
        // Arrange
        var logger = Substitute.For<ILogger>();
        _clientGame.Logger.Returns(logger);
        var activeStep = new PhaseStepState(PhaseNames.Movement, _player, 1);
        _clientGame.PhaseStepState.Returns(activeStep);
        var engine = Substitute.For<IBotDecisionEngine>();
        engine.MakeDecision(Arg.Any<IPlayer>(), Arg.Any<ITurnState>(), Arg.Any<BotSettings>())
            .Returns(Task.CompletedTask);
        using var bot = CreateBotWithShortRetryDelay(engine, retryDelayMilliseconds: 10);

        // Act
        _phaseStepChanges.OnNext(activeStep);
        await WaitUntilAsync(() => logger.ReceivedCalls().Any(call =>
            call.GetArguments()[0] is LogLevel.Error));

        // Assert - the first decision plus three retries, then the bot gives up
        await engine.Received(4).MakeDecision(Arg.Any<IPlayer>(), Arg.Any<ITurnState>(), Arg.Any<BotSettings>());
        logger.Received(1).Log(
            LogLevel.Error,
            Arg.Any<EventId>(),
            Arg.Is<object>(o => o.ToString()!.Contains("gave up")),
            Arg.Any<Exception>(),
            Arg.Any<Func<object, Exception?, string>>());
    }

    [Fact]
    public async Task OnCommandRejected_DuringInFlightEndPhaseDecision_ShouldWaitForTheCurrentDecision()
    {
        var activeStep = new PhaseStepState(PhaseNames.End, _player, 0);
        var delay = new ControlledDelay();
        var firstDecisionStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var releaseFirstDecision = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var decisionOrder = new ConcurrentQueue<string>();
        var decisionCount = 0;
        var endPhaseEngine = Substitute.For<IBotDecisionEngine>();
        endPhaseEngine.MakeDecision(Arg.Any<IPlayer>(), Arg.Any<ITurnState>(), Arg.Any<BotSettings>())
            .Returns(async _ =>
            {
                var call = Interlocked.Increment(ref decisionCount);
                decisionOrder.Enqueue($"start-{call}");
                if (call == 1)
                {
                    firstDecisionStarted.TrySetResult();
                    await releaseFirstDecision.Task;
                }
                decisionOrder.Enqueue($"end-{call}");
            });
        _decisionEngineProvider.GetEngineForPhase(PhaseNames.End).Returns(endPhaseEngine);
        _clientGame.TurnPhase.Returns(PhaseNames.End);
        _clientGame.PhaseStepState.Returns(activeStep);
        _sut.Dispose();
        using var bot = new Bot(_player.Id, _clientGame, _decisionEngineProvider, BotSettings.Default,
            decisionDelayMilliseconds: 0, delayAsync: delay.DelayAsync);
        _phaseSubject.OnNext(PhaseNames.End);
        _phaseStepChanges.OnNext(activeStep);
        await delay.WaitForCallAsync(1);
        delay.Release(1);
        await firstDecisionStarted.Task.WaitAsync(TimeSpan.FromSeconds(5));

        // The rejected startup queues a retry behind the original End-phase decision.
        _clientGame.CommandRejected += Raise.Event<Action<ErrorCode, Guid, Guid>>(
            ErrorCode.InvalidGameState, _player.Id, Guid.NewGuid());

        releaseFirstDecision.TrySetResult();
        await delay.WaitForCallAsync(2);
        delay.Release(2);
        await delay.WaitForCallAsync(3);
        delay.Release(3);
        await WaitUntilAsync(() => endPhaseEngine.ReceivedCalls().Count() == 2);

        decisionOrder.ToArray().ShouldBe(["start-1", "end-1", "start-2", "end-2"]);
    }

    [Fact]
    public async Task OnCommandRejected_WhenBotIsStillActive_ShouldDecideAgainFromTheCurrentState()
    {
        // Arrange - the bot's move for a unit that had already moved was rejected
        var activeStep = new PhaseStepState(PhaseNames.Movement, _player, 1);
        _clientGame.PhaseStepState.Returns(activeStep);
        ITurnState? capturedTurnState = null;
        _movementEngine.MakeDecision(Arg.Any<IPlayer>(), Arg.Do<ITurnState>(ts => capturedTurnState = ts), Arg.Any<BotSettings>())
            .Returns(Task.CompletedTask);
        _phaseSubject.OnNext(PhaseNames.Movement);
        var botUnit = Substitute.For<IUnit>();
        botUnit.Id.Returns(Guid.NewGuid());
        _player.Units.Returns(new List<IUnit> { botUnit });
        _commandSubject.OnNext(new MechStandUpCommand
        {
            GameOriginId = _clientGame.Id,
            UnitId = botUnit.Id,
            PilotingSkillRoll = null!,
            NewFacing = HexDirection.Top
        });
        await WaitUntilAsync(() => _movementEngine.ReceivedCalls().Count() == 1);

        // Act
        _clientGame.CommandRejected += Raise.Event<Action<ErrorCode, Guid, Guid>>(
            ErrorCode.InvalidGameState, _player.Id, Guid.NewGuid());

        // Assert - decided again, without pinning the unit whose command was rejected
        await WaitUntilAsync(() => _movementEngine.ReceivedCalls().Count() == 2);
        capturedTurnState.ShouldNotBeNull();
        capturedTurnState.PhaseActiveUnitId.ShouldBeNull();
    }

    [Fact]
    public void OnCommandRejected_ForAnotherPlayer_ShouldNotDecide()
    {
        // Arrange - the human's command on the same client was rejected
        _clientGame.PhaseStepState.Returns(new PhaseStepState(PhaseNames.Movement, _player, 1));
        _phaseSubject.OnNext(PhaseNames.Movement);

        // Act
        _clientGame.CommandRejected += Raise.Event<Action<ErrorCode, Guid, Guid>>(ErrorCode.InvalidGameState, Guid.NewGuid(), Guid.NewGuid());

        // Assert
        _movementEngine.DidNotReceive().MakeDecision(Arg.Any<IPlayer>(), Arg.Any<ITurnState>(), Arg.Any<BotSettings>());
    }

    [Fact]
    public void OnCommandRejected_WhenBotIsNoLongerActive_ShouldNotDecide()
    {
        // Arrange - the turn has already moved on to another player
        var otherPlayer = Substitute.For<IPlayer>();
        otherPlayer.Id.Returns(Guid.NewGuid());
        _clientGame.PhaseStepState.Returns(new PhaseStepState(PhaseNames.Movement, otherPlayer, 1));
        _phaseSubject.OnNext(PhaseNames.Movement);

        // Act
        _clientGame.CommandRejected += Raise.Event<Action<ErrorCode, Guid, Guid>>(
            ErrorCode.InvalidGameState, _player.Id, Guid.NewGuid());

        // Assert
        _movementEngine.DidNotReceive().MakeDecision(Arg.Any<IPlayer>(), Arg.Any<ITurnState>(), Arg.Any<BotSettings>());
    }

    [Fact]
    public async Task OnCommandRejected_WhenEveryDecisionIsRejected_ShouldStopAfterTheRetryLimit()
    {
        // Arrange - a decision the server always rejects must not loop forever
        var logger = Substitute.For<ILogger>();
        _clientGame.Logger.Returns(logger);
        _clientGame.PhaseStepState.Returns(new PhaseStepState(PhaseNames.Movement, _player, 1));
        _movementEngine.MakeDecision(Arg.Any<IPlayer>(), Arg.Any<ITurnState>(), Arg.Any<BotSettings>())
            .Returns(_ =>
            {
                _clientGame.CommandRejected += Raise.Event<Action<ErrorCode, Guid, Guid>>(
                    ErrorCode.InvalidGameState, _player.Id, Guid.NewGuid());
                return Task.CompletedTask;
            });
        _phaseSubject.OnNext(PhaseNames.Movement);

        // Act
        _clientGame.CommandRejected += Raise.Event<Action<ErrorCode, Guid, Guid>>(
            ErrorCode.InvalidGameState, _player.Id, Guid.NewGuid());

        // Assert - three immediate retries, then the bot gives up
        await WaitUntilAsync(() => logger.ReceivedCalls().Any(call => call.GetArguments()[0] is LogLevel.Error));
        await _movementEngine.Received(Bot.MaxDecisionRetries)
            .MakeDecision(Arg.Any<IPlayer>(), Arg.Any<ITurnState>(), Arg.Any<BotSettings>());
    }

    /// <summary>
    /// Replaces the fixture bot, which waits the production retry delay, with one that retries quickly.
    /// </summary>
    private Bot CreateBotWithShortRetryDelay(
        IBotDecisionEngine engine,
        int retryDelayMilliseconds = 20,
        Func<int, CancellationToken, Task>? delayAsync = null)
    {
        _sut.Dispose();
        _decisionEngineProvider.GetEngineForPhase(PhaseNames.Movement).Returns(engine);
        var bot = new Bot(_player.Id, _clientGame, _decisionEngineProvider, BotSettings.Default,
            decisionDelayMilliseconds: 0,
            decisionRetryDelayMilliseconds: retryDelayMilliseconds,
            delayAsync: delayAsync);
        _phaseSubject.OnNext(PhaseNames.Movement);
        return bot;
    }

    private sealed class ControlledDelay
    {
        private readonly ConcurrentDictionary<int, TaskCompletionSource> _calls = new();
        private readonly ConcurrentDictionary<int, TaskCompletionSource> _releases = new();
        private readonly ConcurrentDictionary<int, TaskCompletionSource> _completions = new();
        private int _callCount;

        public Task WaitForCallAsync(int call) => GetSignal(_calls, call).Task.WaitAsync(TimeSpan.FromSeconds(5));

        public Task WaitForCompletionAsync(int call) =>
            GetSignal(_completions, call).Task.WaitAsync(TimeSpan.FromSeconds(5));

        public void Release(int call) => GetSignal(_releases, call).TrySetResult();

        public async Task DelayAsync(int _, CancellationToken cancellationToken)
        {
            var call = Interlocked.Increment(ref _callCount);
            GetSignal(_calls, call).TrySetResult();
            try
            {
                await GetSignal(_releases, call).Task.WaitAsync(cancellationToken);
            }
            finally
            {
                GetSignal(_completions, call).TrySetResult();
            }
        }

        private static TaskCompletionSource GetSignal(
            ConcurrentDictionary<int, TaskCompletionSource> signals,
            int call) => signals.GetOrAdd(call, _ => new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously));
    }

    private static async Task WaitUntilAsync(Func<bool> condition, int timeoutMilliseconds = 5000)
    {
        var deadline = Environment.TickCount64 + timeoutMilliseconds;
        while (!condition())
        {
            if (Environment.TickCount64 >= deadline)
                throw new TimeoutException($"Condition was not met within {timeoutMilliseconds} ms.");
            await Task.Delay(10);
        }
    }

    public void Dispose()
    {
        _sut.Dispose();
        _commandSubject.Dispose();
        _phaseStepChanges.Dispose();
        _phaseSubject.Dispose();
    }
}
