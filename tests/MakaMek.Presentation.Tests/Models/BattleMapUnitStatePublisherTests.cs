using System.Reactive.Concurrency;
using System.Reactive.Disposables;
using Sanet.MakaMek.Presentation.Models;
using Shouldly;

namespace Sanet.MakaMek.Presentation.Tests.Models;

public class BattleMapUnitStatePublisherTests
{
    [Fact]
    public void Invalidate_CoalescesMarksUntilTheSchedulerRuns()
    {
        var scheduler = new QueuedScheduler();
        var builds = 0;
        var publisher = new BattleMapUnitStatePublisher(scheduler, () =>
        {
            builds++;
            return [new UnitState { UnitId = Guid.NewGuid() }];
        });
        var states = new List<UnitState>();
        using var subscription = publisher.States.Subscribe(states.Add);

        publisher.Invalidate();
        publisher.Invalidate();
        publisher.Invalidate();

        scheduler.PendingCount.ShouldBe(1);
        builds.ShouldBe(0);
        states.ShouldBeEmpty();

        scheduler.Run();

        builds.ShouldBe(1);
        states.Count.ShouldBe(1);
    }

    [Fact]
    public void Invalidate_AfterAFlush_SchedulesTheNextFlush()
    {
        var scheduler = new QueuedScheduler();
        var builds = 0;
        var publisher = new BattleMapUnitStatePublisher(scheduler, () =>
        {
            builds++;
            return [new UnitState { UnitId = Guid.NewGuid() }];
        });
        using var subscription = publisher.States.Subscribe(_ => { });

        publisher.Invalidate();
        scheduler.Run();
        publisher.Invalidate();
        scheduler.Run();

        builds.ShouldBe(2);
    }

    [Fact]
    public void Invalidate_DuringFlush_SchedulesAnotherFlush()
    {
        var scheduler = new QueuedScheduler();
        var builds = 0;
        BattleMapUnitStatePublisher? publisher = null;
        publisher = new BattleMapUnitStatePublisher(scheduler, () =>
        {
            builds++;
            return [new UnitState { UnitId = Guid.NewGuid() }];
        });
        var first = true;
        using var subscription = publisher.States.Subscribe(_ =>
        {
            if (!first) return;
            first = false;
            publisher.Invalidate();
        });

        publisher.Invalidate();
        scheduler.Run();

        builds.ShouldBe(2);
    }

    [Fact]
    public void Dispose_CancelsScheduledFlushAndCompletesStream()
    {
        var scheduler = new QueuedScheduler();
        var builds = 0;
        var completed = false;
        var publisher = new BattleMapUnitStatePublisher(scheduler, () =>
        {
            builds++;
            return [new UnitState { UnitId = Guid.NewGuid() }];
        });
        using var subscription = publisher.States.Subscribe(_ => { }, () => completed = true);

        publisher.Invalidate();
        publisher.Dispose();
        scheduler.Run();

        builds.ShouldBe(0);
        completed.ShouldBeTrue();
    }

    private sealed class QueuedScheduler : IScheduler
    {
        private readonly Queue<ScheduledAction> _queue = new();

        public DateTimeOffset Now => DateTimeOffset.UtcNow;
        public int PendingCount => _queue.Count;

        public IDisposable Schedule<TState>(TState state,
            Func<IScheduler, TState, IDisposable> action)
        {
            var scheduled = new ScheduledAction(() => action(this, state));
            _queue.Enqueue(scheduled);
            return Disposable.Create(() => scheduled.Cancelled = true);
        }

        public IDisposable Schedule<TState>(TState state, TimeSpan dueTime,
            Func<IScheduler, TState, IDisposable> action) => Schedule(state, action);

        public IDisposable Schedule<TState>(TState state, DateTimeOffset dueTime,
            Func<IScheduler, TState, IDisposable> action) => Schedule(state, action);

        public void Run()
        {
            while (_queue.TryDequeue(out var scheduled))
            {
                if (!scheduled.Cancelled) scheduled.Action();
            }
        }

        private sealed class ScheduledAction(Action action)
        {
            public Action Action { get; } = action;
            public bool Cancelled { get; set; }
        }
    }
}
