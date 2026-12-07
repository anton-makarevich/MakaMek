using System.Reactive.Concurrency;
using System.Reactive.Subjects;
using NSubstitute;
using Sanet.MakaMek.Core.Data.Game.Commands;
using Sanet.MakaMek.Core.Data.Game.Commands.Client;
using Sanet.MakaMek.Core.Data.Game.Commands.Server;
using Sanet.MakaMek.Core.Models.Game;
using Sanet.MakaMek.Core.Models.Game.Phases;
using Sanet.MakaMek.Core.Models.Game.Players;
using Sanet.MakaMek.Map.Data;
using Sanet.MakaMek.Map.Models;
using Sanet.MakaMek.Presentation.Models;
using Sanet.MakaMek.Services;
using Shouldly;

namespace Sanet.MakaMek.Presentation.Tests.Models;

public class PhasePresentationCoordinatorTests : IDisposable
{
    private readonly IClientGame _game = Substitute.For<IClientGame>();
    private readonly Subject<IGameCommand> _commands = new();
    private readonly Subject<int> _turnChanges = new();
    private readonly Subject<PhaseNames> _phaseChanges = new();
    private readonly Subject<PhaseStepState?> _stepChanges = new();
    private readonly List<IGameCommand> _processedCommands = [];
    private readonly List<string> _presentedChanges = [];
    private readonly List<string> _notifications = [];
    private IClientGame? _currentGame;
    private readonly PhasePresentationCoordinator _sut;
    private readonly PhaseAnimationScheduler _scheduler;

    public PhasePresentationCoordinatorTests()
    {
        var dispatcherService = Substitute.For<IDispatcherService>();
        dispatcherService.Scheduler.Returns(Scheduler.Immediate);
        dispatcherService.RunOnUIThread(Arg.InvokeDelegate<Action>());

        var scheduler = new PhaseAnimationScheduler(
            new PhaseAnimationGate(),
            dispatcherService,
            TimeProvider.System);
        _scheduler = scheduler;

        _currentGame = _game;
        _game.Commands.Returns(_commands);
        _game.TurnChanges.Returns(_turnChanges);
        _game.PhaseChanges.Returns(_phaseChanges);
        _game.PhaseStepChanges.Returns(_stepChanges);
        _game.Turn.Returns(3);
        _game.TurnPhase.Returns(PhaseNames.Movement);
        var initialStep = Step(PhaseNames.Movement, "First");
        _game.PhaseStepState.Returns(initialStep);

        _sut = new PhasePresentationCoordinator(
            scheduler,
            dispatcherService,
            () => _currentGame,
            command => _processedCommands.Add(command),
            () => _presentedChanges.Add("changed"),
            () => _notifications.Add("notified"));
    }

    [Fact]
    public void Attach_CapturesThePresentedSnapshotAndTheCommandStreamPhase()
    {
        _sut.Attach(_game);

        _sut.PresentedTurn.ShouldBe(3);
        _sut.PresentedPhase.ShouldBe(PhaseNames.Movement);
        _sut.PresentedPhaseStepState!.Value.ActivePlayer.Name.ShouldBe("First");
        _sut.CommandStreamPhase.ShouldBe(PhaseNames.Movement);
        _presentedChanges.ShouldHaveSingleItem("the attach snapshot is applied immediately");
    }

    [Fact]
    public void Attach_SubscribesToTheCommandStream()
    {
        _sut.Attach(_game);
        var command = PhaseChange(PhaseNames.WeaponsAttack);

        _commands.OnNext(command);

        _processedCommands.ShouldHaveSingleItem().ShouldBe(command);
    }

    [Fact]
    public void HandleCommand_WhileTheAnimationIsActive_DefersAndReplays()
    {
        _sut.Attach(_game);
        _sut.NotifyPhaseAnimationStarted(TimeSpan.FromSeconds(5));
        var command = PhaseChange(PhaseNames.WeaponsAttack);

        _commands.OnNext(command);

        _processedCommands.ShouldBeEmpty();
        _sut.IsCatchingUp.ShouldBeTrue();

        _sut.ExpirePhaseAnimationDeadline();

        _processedCommands.ShouldHaveSingleItem().ShouldBe(command);
        _sut.IsCatchingUp.ShouldBeFalse();
    }

    [Fact]
    public void Detach_DropsCommandsDeferredForTheDetachedGame()
    {
        _sut.Attach(_game);
        _sut.NotifyPhaseAnimationStarted(TimeSpan.FromSeconds(5));
        _commands.OnNext(PhaseChange(PhaseNames.WeaponsAttack));
        _processedCommands.ShouldBeEmpty();

        _sut.Detach();

        _sut.IsCatchingUp.ShouldBeFalse();
        _sut.ExpirePhaseAnimationDeadline();

        _processedCommands.ShouldBeEmpty("a detached game's deferred command must not replay");
    }

    [Fact]
    public void DeferredCommands_ReplayInArrivalOrder()
    {
        _sut.Attach(_game);
        _sut.NotifyPhaseAnimationStarted(TimeSpan.FromSeconds(5));
        var first = PhaseChange(PhaseNames.WeaponsAttack);
        var second = PhaseChange(PhaseNames.PhysicalAttack);

        _sut.HandleCommand(first);
        _sut.HandleCommand(second);
        _processedCommands.ShouldBeEmpty();

        _sut.ExpirePhaseAnimationDeadline();

        _processedCommands.ShouldBe([first, second]);
    }

    [Fact]
    public void GameState_IsHeldUntilTheAnimationDeadlineAndThenApplied()
    {
        _sut.Attach(_game);
        _sut.NotifyPhaseAnimationStarted(TimeSpan.FromSeconds(5));

        _phaseChanges.OnNext(PhaseNames.WeaponsAttack);

        _sut.PresentedPhase.ShouldBe(PhaseNames.Movement);

        _sut.ExpirePhaseAnimationDeadline();

        _sut.PresentedPhase.ShouldBe(PhaseNames.WeaponsAttack);
    }

    [Fact]
    public void NotifyPhaseAnimationStarted_ArmsTheReleaseWithoutAQueuedCommand()
    {
        _sut.Attach(_game);

        _sut.NotifyPhaseAnimationStarted(TimeSpan.FromSeconds(5));

        _scheduler.HasScheduledRelease.ShouldBeTrue(
            "a game state deferred while the gate is active must drain at the deadline");
    }

    [Fact]
    public void GameState_DeferredWithoutAQueuedCommand_IsAppliedAtTheDeadline()
    {
        _sut.Attach(_game);
        _sut.NotifyPhaseAnimationStarted(TimeSpan.FromSeconds(5));

        _phaseChanges.OnNext(PhaseNames.WeaponsAttack);

        _sut.IsCatchingUp.ShouldBeFalse("no command was queued, only the game state changed");

        _sut.ExpirePhaseAnimationDeadline();

        _sut.PresentedPhase.ShouldBe(PhaseNames.WeaponsAttack);
    }

    [Fact]
    public void GameState_AppliedAfterTheDeadline_DropsTheStaleDeferredSnapshot()
    {
        var clock = new ManualTimeProvider();
        var dispatcherService = Substitute.For<IDispatcherService>();
        dispatcherService.Scheduler.Returns(Scheduler.Immediate);
        dispatcherService.RunOnUIThread(Arg.InvokeDelegate<Action>());
        var coordinator = new PhasePresentationCoordinator(
            new PhaseAnimationScheduler(new PhaseAnimationGate(), dispatcherService, clock),
            dispatcherService,
            () => _game,
            command => _processedCommands.Add(command),
            () => _presentedChanges.Add("changed"),
            () => _notifications.Add("notified"));

        try
        {
            coordinator.Attach(_game);
            coordinator.NotifyPhaseAnimationStarted(TimeSpan.FromSeconds(5));
            _phaseChanges.OnNext(PhaseNames.WeaponsAttack);
            clock.Advance(5_000);

            _stepChanges.OnNext(Step(PhaseNames.WeaponsAttack, "Second"));

            coordinator.PresentedPhaseStepState!.Value.ActivePlayer.Name.ShouldBe("Second");

            coordinator.ExpirePhaseAnimationDeadline();

            coordinator.PresentedPhaseStepState!.Value.ActivePlayer.Name.ShouldBe(
                "Second", "the release must not re-apply the older deferred snapshot");
        }
        finally
        {
            coordinator.Detach();
        }
    }

    [Fact]
    public void InitiativeSnapshot_UsesTheLivePhaseStepForTheActivePlayer()
    {
        _sut.Attach(_game);
        var initiativeStep = Step(PhaseNames.Initiative, "Second");
        _game.PhaseStepState.Returns(initiativeStep);

        _phaseChanges.OnNext(PhaseNames.Initiative);

        _sut.PresentedPhase.ShouldBe(PhaseNames.Initiative);
        _sut.PresentedPhaseStepState!.Value.ActivePlayer.Name.ShouldBe("Second");
    }

    [Fact]
    public void SetCommandStreamPhase_TracksTheCommandThatIsBeingProcessed()
    {
        _sut.SetCommandStreamPhase(PhaseNames.PhysicalAttackResolution);

        _sut.CommandStreamPhase.ShouldBe(PhaseNames.PhysicalAttackResolution);
    }

    [Fact]
    public void Reset_DropsTheDeadlineAndTheQueuedCommands()
    {
        _sut.Attach(_game);
        _sut.NotifyPhaseAnimationStarted(TimeSpan.FromSeconds(5));
        _sut.HandleCommand(PhaseChange(PhaseNames.WeaponsAttack));

        _sut.BeginReset();
        _sut.EndReset();

        _sut.IsPhaseAnimationActive.ShouldBeFalse();
        _sut.IsCatchingUp.ShouldBeFalse();
        _sut.ExpirePhaseAnimationDeadline();
        _processedCommands.ShouldBeEmpty("the queued command was dropped by the reset");
    }

    [Fact]
    public void NotifyPhaseAnimationStarted_IsIgnoredDuringReset()
    {
        _sut.BeginReset();

        _sut.NotifyPhaseAnimationStarted(TimeSpan.FromSeconds(5));

        _sut.IsPhaseAnimationActive.ShouldBeFalse();

        _sut.EndReset();
        _sut.NotifyPhaseAnimationStarted(TimeSpan.FromSeconds(5));

        _sut.IsPhaseAnimationActive.ShouldBeTrue();
    }

    [Fact]
    public void Attach_WithoutAPhaseStep_KeepsTheInitiativeSnapshotEmpty()
    {
        _sut.Attach(_game);
        _currentGame = null;

        _phaseChanges.OnNext(PhaseNames.Initiative);

        _sut.PresentedPhase.ShouldBe(PhaseNames.Initiative);
        _sut.PresentedPhaseStepState.ShouldBeNull("there is no live game to take the step from");
    }

    [Fact]
    public void ReleaseTriggeredWhileACommandIsProcessed_WaitsForThatCommandToFinish()
    {
        var dispatcherService = Substitute.For<IDispatcherService>();
        dispatcherService.Scheduler.Returns(Scheduler.Immediate);
        dispatcherService.RunOnUIThread(Arg.InvokeDelegate<Action>());

        var scheduler = new PhaseAnimationScheduler(
            new PhaseAnimationGate(),
            dispatcherService,
            TimeProvider.System);
        var processed = new List<IGameCommand>();
        List<IGameCommand>? processedInsideTheCallback = null;
        PhasePresentationCoordinator? coordinator = null;
        coordinator = new PhasePresentationCoordinator(
            scheduler,
            dispatcherService,
            () => _game,
            command =>
            {
                processed.Add(command);
                if (processedInsideTheCallback != null) return;
                coordinator!.ExpirePhaseAnimationDeadline();
                processedInsideTheCallback = [.. processed];
            },
            () => { },
            () => { });

        coordinator.NotifyPhaseAnimationStarted(TimeSpan.FromSeconds(5));
        var deferred = PhaseChange(PhaseNames.WeaponsAttack);
        coordinator.HandleCommand(deferred);
        var playback = new MoveUnitCommand
        {
            GameOriginId = Guid.NewGuid(),
            UnitId = Guid.NewGuid(),
            MovementType = MovementType.Walk,
            MovementPath = []
        };

        coordinator.HandleCommand(playback);

        processedInsideTheCallback.ShouldBe([playback]);
        processed.ShouldBe([playback, deferred], "the deferred command replays once the playback has been applied");
    }

    [Fact]
    public void CatchUpEnd_NotifiesTheDependentBindingsWhenNoGameStateWasDeferred()
    {
        _sut.Attach(_game);
        _sut.NotifyPhaseAnimationStarted(TimeSpan.FromSeconds(5));
        _sut.HandleCommand(PhaseChange(PhaseNames.WeaponsAttack));
        var notificationsBeforeRelease = _notifications.Count;

        _sut.ExpirePhaseAnimationDeadline();

        _notifications.Count.ShouldBeGreaterThan(notificationsBeforeRelease);
    }

    [Fact]
    public void HandleCommand_DoesNothingWithoutAGame()
    {
        _currentGame = null;

        _sut.HandleCommand(PhaseChange(PhaseNames.WeaponsAttack));

        _processedCommands.ShouldBeEmpty();
    }

    [Fact]
    public void Detach_StopsProcessingCommands()
    {
        _sut.Attach(_game);
        _sut.Detach();

        _commands.OnNext(PhaseChange(PhaseNames.WeaponsAttack));

        _processedCommands.ShouldBeEmpty();
    }

    [Fact]
    public void PlaybackCommand_IsProcessedWhileTheAnimationIsActive()
    {
        _sut.Attach(_game);
        _sut.NotifyPhaseAnimationStarted(TimeSpan.FromSeconds(5));
        var playbackCommand = new BridgeCollapsedCommand
        {
            GameOriginId = Guid.NewGuid(),
            Coordinates = new HexCoordinateData(0, 0),
            TriggeringUnitId = Guid.NewGuid()
        };

        _sut.HandleCommand(playbackCommand);

        _processedCommands.ShouldHaveSingleItem().ShouldBe(playbackCommand);
    }

    public void Dispose()
    {
        _sut.Detach();
        _commands.Dispose();
        _turnChanges.Dispose();
        _phaseChanges.Dispose();
        _stepChanges.Dispose();
    }

    private static PhaseStepState Step(PhaseNames phase, string playerName)
    {
        var player = Substitute.For<IPlayer>();
        player.Name.Returns(playerName);
        player.Units.Returns([]);
        return new PhaseStepState(phase, player, 1);
    }

    private static ChangePhaseCommand PhaseChange(PhaseNames phase) => new()
    {
        GameOriginId = Guid.NewGuid(),
        Phase = phase
    };

    private sealed class ManualTimeProvider : TimeProvider
    {
        private long _timestamp;

        public override long TimestampFrequency => 1_000;

        public override long GetTimestamp() => _timestamp;

        public void Advance(long milliseconds) => _timestamp += milliseconds;
    }
}
