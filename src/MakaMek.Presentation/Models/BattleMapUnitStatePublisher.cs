using System.Reactive.Concurrency;
using System.Reactive.Linq;
using System.Reactive.Subjects;

namespace Sanet.MakaMek.Presentation.Models;

/// <summary>
/// Publishes immutable <see cref="UnitState"/> snapshots on the dispatcher at presentation update
/// boundaries. Multiple invalidations raised in the same dispatcher batch are coalesced into one
/// flush; an idle board schedules no work at all.
/// </summary>
public sealed class BattleMapUnitStatePublisher : IDisposable
{
    private readonly IScheduler _scheduler;
    private readonly Func<IReadOnlyList<UnitState>> _createStates;
    private readonly Subject<UnitState> _states = new();
    private IDisposable? _scheduledFlush;
    private bool _flushScheduled;
    private bool _isDispatching;
    private bool _isDirty;
    private bool _disposed;

    public BattleMapUnitStatePublisher(IScheduler scheduler, Func<IReadOnlyList<UnitState>> createStates)
    {
        _scheduler = scheduler;
        _createStates = createStates;
    }

    public IObservable<UnitState> States => _states.AsObservable();

    /// <summary>
    /// Marks the snapshots stale and schedules one dispatcher flush. Called from command processing,
    /// selection changes, presentation transitions and explicit invalidation hooks.
    /// </summary>
    public void Invalidate()
    {
        if (_disposed) return;
        _isDirty = true;
        if (_isDispatching) return;
        ScheduleFlush();
    }

    private void ScheduleFlush()
    {
        if (_disposed || _flushScheduled) return;
        _flushScheduled = true;
        var scheduled = _scheduler.Schedule(TimeSpan.Zero, () =>
        {
            _flushScheduled = false;
            _scheduledFlush = null;
            if (!_disposed)
            {
                Flush();
            }
        });

        if (_flushScheduled)
        {
            _scheduledFlush = scheduled;
        }
        else
        {
            scheduled.Dispose();
        }
    }

    private void Flush()
    {
        if (_disposed || !_isDirty) return;
        _isDirty = false;
        if (!_states.HasObservers) return;
        _isDispatching = true;
        try
        {
            var states = _createStates();
            foreach (var state in states)
            {
                if (_disposed) return;
                _states.OnNext(state);
            }
        }
        finally
        {
            _isDispatching = false;
        }

        if (_isDirty && !_disposed)
        {
            ScheduleFlush();
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _scheduledFlush?.Dispose();
        _scheduledFlush = null;
        _states.OnCompleted();
        _states.Dispose();
    }
}
