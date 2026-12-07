using System.Reactive.Concurrency;
using Sanet.MakaMek.Core.Data.Game.Commands;
using Sanet.MakaMek.Services;

namespace Sanet.MakaMek.Presentation.Models;

/// <summary>
/// Owns the phase-animation gate, the single release timer and the monotonic clock that measures
/// the deadline. The gate decides which commands wait and the scheduler makes sure the wait can
/// never exceed the configured animation time: every deadline has at most one timer, and a newer
/// animation only ever moves that deadline forward.
/// </summary>
public sealed class PhaseAnimationScheduler
{
    private readonly PhaseAnimationGate _gate;
    private readonly IDispatcherService _dispatcherService;
    private readonly TimeProvider _timeProvider;
    private readonly long _startTimestamp;
    private IDisposable? _releaseSchedule;

    /// <param name="gate">The gate that decides which commands wait.</param>
    /// <param name="dispatcherService">Marshals the actual release back to the UI thread.</param>
    /// <param name="timeProvider">
    /// Monotonic clock used to measure the deadline, so wall-clock changes cannot stretch or skip a
    /// wait. Production registers <see cref="TimeProvider.System"/>; tests supply a controllable clock.
    /// </param>
    public PhaseAnimationScheduler(
        PhaseAnimationGate gate,
        IDispatcherService dispatcherService,
        TimeProvider timeProvider)
    {
        _gate = gate;
        _dispatcherService = dispatcherService;
        _timeProvider = timeProvider;
        _startTimestamp = timeProvider.GetTimestamp();
    }

    private long NowMilliseconds =>
        (long)_timeProvider.GetElapsedTime(_startTimestamp).TotalMilliseconds;

    /// <summary>True while the phase animation deadline is still in the future.</summary>
    public bool IsActive => _gate.IsActive(NowMilliseconds);

    /// <summary>True once a state-advancing command had to wait for a phase animation.</summary>
    public bool IsCatchingUp => _gate.IsCatchingUp;

    /// <summary>True when the presentation must not apply a new game state yet.</summary>
    public bool ShouldHoldGameState => _gate.ShouldHoldGameState(NowMilliseconds);

    /// <summary>True while a release timer is armed. Used by tests to detect a leaked timer.</summary>
    internal bool HasScheduledRelease => _releaseSchedule is not null;

    /// <summary>True when the command has to be queued until the presentation catches up.</summary>
    public bool ShouldDefer(IGameCommand command) => _gate.ShouldDefer(command, NowMilliseconds);

    /// <summary>Queues a command for later replay.</summary>
    public void Enqueue(IGameCommand command) => _gate.Enqueue(command);

    /// <summary>Takes the next queued command, if any.</summary>
    public bool TryDequeue(out IGameCommand? command) => _gate.TryDequeue(out command);

    /// <summary>Marks the end of the catch-up once the queue is empty.</summary>
    public void FinishCatchUp() => _gate.FinishCatchUp();

    /// <summary>
    /// Pushes the deadline to at least <paramref name="duration"/> from now. Overlapping animations
    /// extend the same deadline; a shorter value never shortens an existing wait.
    /// </summary>
    public void Arm(TimeSpan duration) => _gate.Arm(NowMilliseconds, duration);

    /// <summary>
    /// Releases the queued commands once the deadline has passed, or keeps the timer waiting when a
    /// coarse clock fires early. Safe to call more than once: a newer animation may have moved the
    /// deadline forward, in which case this only reschedules.
    /// </summary>
    public void ReleaseIfDue(Action release)
    {
        if (!_gate.IsDue(NowMilliseconds))
        {
            // A deferred game state also waits for this release, so an early timer must be
            // rescheduled even when no command is queued.
            ScheduleRelease(release);
            return;
        }

        CancelRelease();
        _gate.ClearDeadline();
        release();
    }

    /// <summary>
    /// Schedules one release at the current deadline. Overlapping animations replace the previous
    /// schedule, so there is never more than one timer.
    /// </summary>
    public void ScheduleRelease(Action release)
    {
        CancelRelease();

        if (_gate.Remaining(NowMilliseconds) is not { } remaining) return;

        if (remaining <= TimeSpan.Zero)
        {
            ReleaseIfDue(release);
            return;
        }

        // The release is a clock timer, not UI work. Run it on the default scheduler so a blocking
        // test/UI scheduler cannot stretch it, then marshal the actual release back to the UI thread.
        _releaseSchedule = Scheduler.Default.Schedule(
            remaining,
            () => _dispatcherService.RunOnUIThread(() => ReleaseIfDue(release)));
    }

    /// <summary>
    /// Cancels the timer and releases immediately. Test seam: pretends the configured animation
    /// time has elapsed.
    /// </summary>
    public void Expire(Action release)
    {
        CancelRelease();
        _gate.ClearDeadline();
        release();
    }

    /// <summary>Cancels the timer and drops the deadline, the queued commands and the catch-up flag.</summary>
    public void Reset()
    {
        CancelRelease();
        _gate.Reset();
    }

    private void CancelRelease()
    {
        _releaseSchedule?.Dispose();
        _releaseSchedule = null;
    }
}
