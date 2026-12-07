using NSubstitute;
using Sanet.MakaMek.Core.Data.Game.Commands.Client;
using Sanet.MakaMek.Core.Data.Game.Commands.Server;
using Sanet.MakaMek.Core.Models.Game.Phases;
using Sanet.MakaMek.Map.Data;
using Sanet.MakaMek.Map.Models;
using Sanet.MakaMek.Presentation.Models;
using Sanet.MakaMek.Services;
using Shouldly;

namespace Sanet.MakaMek.Presentation.Tests.Models;

public class PhaseAnimationSchedulerTests : IDisposable
{
    private readonly IDispatcherService _dispatcherService = Substitute.For<IDispatcherService>();
    private readonly ManualTimeProvider _timeProvider = new();
    private readonly PhaseAnimationScheduler _sut;

    public PhaseAnimationSchedulerTests()
    {
        _dispatcherService.RunOnUIThread(Arg.InvokeDelegate<Action>());
        _sut = new PhaseAnimationScheduler(new PhaseAnimationGate(), _dispatcherService, _timeProvider);
    }

    [Fact]
    public void Arm_ActivatesTheDeadlineUntilItPasses()
    {
        _sut.Arm(TimeSpan.FromSeconds(5));

        _sut.IsActive.ShouldBeTrue();

        _timeProvider.Advance(4_999);
        _sut.IsActive.ShouldBeTrue();

        _timeProvider.Advance(1);
        _sut.IsActive.ShouldBeFalse();
    }

    [Fact]
    public void Arm_WithNoDurationDoesNotStartAWait()
    {
        _sut.Arm(TimeSpan.Zero);

        _sut.IsActive.ShouldBeFalse();
    }

    [Fact]
    public void OverlappingAnimations_ExtendTheDeadlineButNeverShortenIt()
    {
        _sut.Arm(TimeSpan.FromSeconds(5));

        _timeProvider.Advance(1_000);
        _sut.Arm(TimeSpan.FromSeconds(2));

        _sut.IsActive.ShouldBeTrue("a shorter animation must keep the original deadline");

        _timeProvider.Advance(3_999);
        _sut.IsActive.ShouldBeTrue();
        _timeProvider.Advance(1);
        _sut.IsActive.ShouldBeFalse();
    }

    [Fact]
    public void LaterAnimation_ExtendsTheExistingDeadline()
    {
        _sut.Arm(TimeSpan.FromSeconds(2));

        _timeProvider.Advance(1_000);
        _sut.Arm(TimeSpan.FromSeconds(5));

        _timeProvider.Advance(4_000);
        _sut.IsActive.ShouldBeTrue("the later animation moved the deadline forward");
        _timeProvider.Advance(1_000);
        _sut.IsActive.ShouldBeFalse();
    }

    [Fact]
    public void StateAdvancingCommand_IsDeferredWhileTheDeadlineIsActive()
    {
        _sut.Arm(TimeSpan.FromSeconds(5));

        _sut.ShouldDefer(PhaseChange(PhaseNames.Movement)).ShouldBeTrue();

        _sut.IsCatchingUp.ShouldBeTrue();
    }

    [Fact]
    public void PlaybackCommand_IsNeverDeferred()
    {
        _sut.Arm(TimeSpan.FromSeconds(5));

        _sut.ShouldDefer(Move()).ShouldBeFalse();

        _sut.IsCatchingUp.ShouldBeFalse();
    }

    [Fact]
    public void OnceCatchingUp_EveryNonPlaybackCommandWaits()
    {
        _sut.Arm(TimeSpan.FromSeconds(5));
        _sut.ShouldDefer(PhaseChange(PhaseNames.Movement)).ShouldBeTrue();

        _sut.ShouldDefer(StaleCommand()).ShouldBeTrue();
    }

    [Fact]
    public void QueuedCommands_ReplayInArrivalOrder()
    {
        _sut.Arm(TimeSpan.FromSeconds(5));
        var first = PhaseChange(PhaseNames.Movement);
        var second = PhaseChange(PhaseNames.WeaponsAttack);
        _sut.Enqueue(first);
        _sut.Enqueue(second);

        _sut.TryDequeue(out var replayedFirst).ShouldBeTrue();
        _sut.TryDequeue(out var replayedSecond).ShouldBeTrue();
        _sut.TryDequeue(out _).ShouldBeFalse();

        replayedFirst.ShouldBe(first);
        replayedSecond.ShouldBe(second);
    }

    [Fact]
    public void FinishCatchUp_ClearsTheCatchingUpFlag()
    {
        _sut.Arm(TimeSpan.FromSeconds(5));
        _sut.ShouldDefer(PhaseChange(PhaseNames.Movement)).ShouldBeTrue();

        _sut.FinishCatchUp();

        _sut.IsCatchingUp.ShouldBeFalse();
        _sut.IsActive.ShouldBeTrue("the animation deadline is independent of the catch-up flag");
    }

    [Fact]
    public void ShouldHoldGameState_IsTrueWhileTheDeadlineIsActive()
    {
        _sut.Arm(TimeSpan.FromSeconds(5));

        _sut.ShouldHoldGameState.ShouldBeTrue();

        _timeProvider.Advance(5_000);
        _sut.ShouldHoldGameState.ShouldBeFalse();
    }

    [Fact]
    public void ShouldHoldGameState_IsTrueWhileCatchingUpEvenAfterTheDeadline()
    {
        _sut.Arm(TimeSpan.FromSeconds(5));
        _sut.ShouldDefer(PhaseChange(PhaseNames.Movement)).ShouldBeTrue();
        _sut.FinishCatchUp();
        _sut.Enqueue(PhaseChange(PhaseNames.Movement));
        _timeProvider.Advance(5_000);

        _sut.ShouldHoldGameState.ShouldBeTrue();
    }

    [Fact]
    public void ReleaseIfDue_ReleasesOnceTheDeadlineHasPassed()
    {
        _sut.Arm(TimeSpan.FromSeconds(1));
        _timeProvider.Advance(1_000);
        var released = false;

        _sut.ReleaseIfDue(() => released = true);

        released.ShouldBeTrue();
        _sut.IsActive.ShouldBeFalse();
    }

    [Fact]
    public void ReleaseIfDue_WhenNoDeadlineIsArmed_StillRunsTheRelease()
    {
        var released = false;

        _sut.ReleaseIfDue(() => released = true);

        released.ShouldBeTrue("the parent release is idempotent and drains any stale queue");
    }

    [Fact]
    public void ReleaseIfDue_KeepsWaiting_WhenTheTimerFiresEarly()
    {
        _sut.Arm(TimeSpan.FromSeconds(5));
        _sut.ShouldDefer(PhaseChange(PhaseNames.Movement)).ShouldBeTrue();
        _timeProvider.Advance(1_000);
        var released = false;

        _sut.ReleaseIfDue(() => released = true);

        released.ShouldBeFalse("a coarse clock fired early; the queued command must keep waiting");
        _sut.HasScheduledRelease.ShouldBeTrue();

        _timeProvider.Advance(4_000);
        _sut.ReleaseIfDue(() => released = true);

        released.ShouldBeTrue();
        _sut.HasScheduledRelease.ShouldBeFalse();
    }

    [Fact]
    public void ReleaseIfDue_ReschedulesAnEarlyTimerWithoutQueuedCommands()
    {
        _sut.Arm(TimeSpan.FromSeconds(5));
        _timeProvider.Advance(1_000);

        _sut.ReleaseIfDue(() => { });

        _sut.HasScheduledRelease.ShouldBeTrue(
            "a deferred game state also waits for the release, even with no command queued");
    }

    [Fact]
    public void ScheduleRelease_ReplacesThePreviousTimer()
    {
        _sut.Arm(TimeSpan.FromSeconds(5));
        _sut.ShouldDefer(PhaseChange(PhaseNames.Movement)).ShouldBeTrue();

        _sut.ScheduleRelease(() => { });
        _sut.ScheduleRelease(() => { });

        _sut.HasScheduledRelease.ShouldBeTrue();
    }

    [Fact]
    public void ScheduleRelease_WithoutADeadline_DoesNotArmATimer()
    {
        _sut.ScheduleRelease(() => { });

        _sut.HasScheduledRelease.ShouldBeFalse();
    }

    [Fact]
    public void ScheduleRelease_WhenTheDeadlineIsAlreadyDue_ReleasesImmediately()
    {
        _sut.Arm(TimeSpan.FromSeconds(5));
        _timeProvider.Advance(5_000);
        var released = false;

        _sut.ScheduleRelease(() => released = true);

        released.ShouldBeTrue("a deadline that has already passed cannot wait for a timer");
        _sut.HasScheduledRelease.ShouldBeFalse();
    }

    [Fact]
    public void ScheduleRelease_WhenTheTimerFires_ReleasesThroughTheUiThread()
    {
        var clock = new ManualTimeProvider();
        var dispatcherService = Substitute.For<IDispatcherService>();
        using var released = new ManualResetEventSlim();
        dispatcherService
            .When(service => service.RunOnUIThread(Arg.Any<Action>()))
            .Do(call =>
            {
                clock.Advance(50);
                call.Arg<Action>().Invoke();
            });
        var sut = new PhaseAnimationScheduler(
            new PhaseAnimationGate(),
            dispatcherService,
            clock);
        sut.Arm(TimeSpan.FromMilliseconds(50));

        sut.ScheduleRelease(released.Set);
        var fired = released.Wait(TimeSpan.FromSeconds(5));
        sut.Reset();

        fired.ShouldBeTrue("the release timer must fire once the deadline passes");
        dispatcherService.Received(1).RunOnUIThread(Arg.Any<Action>());
    }

    [Fact]
    public void Expire_CancelsTheTimerAndReleasesImmediately()
    {
        _sut.Arm(TimeSpan.FromSeconds(5));
        _sut.ShouldDefer(PhaseChange(PhaseNames.Movement)).ShouldBeTrue();
        _sut.ScheduleRelease(() => { });
        var released = false;

        _sut.Expire(() => released = true);

        released.ShouldBeTrue();
        _sut.HasScheduledRelease.ShouldBeFalse();
    }

    [Fact]
    public void Reset_DropsDeadlineQueueAndTimer()
    {
        _sut.Arm(TimeSpan.FromSeconds(5));
        _sut.ShouldDefer(PhaseChange(PhaseNames.Movement)).ShouldBeTrue();
        _sut.Enqueue(PhaseChange(PhaseNames.Movement));
        _sut.ScheduleRelease(() => { });

        _sut.Reset();

        _sut.IsActive.ShouldBeFalse();
        _sut.IsCatchingUp.ShouldBeFalse();
        _sut.HasScheduledRelease.ShouldBeFalse();
        _sut.TryDequeue(out _).ShouldBeFalse();
    }

    public void Dispose() => _sut.Reset();

    private static ChangePhaseCommand PhaseChange(PhaseNames phase) => new()
    {
        GameOriginId = Guid.NewGuid(),
        Phase = phase
    };

    private static MoveUnitCommand Move() => new()
    {
        GameOriginId = Guid.NewGuid(),
        UnitId = Guid.NewGuid(),
        MovementType = MovementType.Walk,
        MovementPath = []
    };

    private static BridgeCollapsedCommand StaleCommand() => new()
    {
        GameOriginId = Guid.NewGuid(),
        Coordinates = new HexCoordinateData(0, 0),
        TriggeringUnitId = Guid.NewGuid()
    };

    private sealed class ManualTimeProvider : TimeProvider
    {
        private long _timestamp;

        public override long TimestampFrequency => 1_000;

        public override long GetTimestamp() => _timestamp;

        public void Advance(long milliseconds) => _timestamp += milliseconds;
    }
}
