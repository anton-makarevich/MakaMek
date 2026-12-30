using System.Reactive.Concurrency;
using System.Reactive.Disposables;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Sanet.Localization;
using Sanet.MakaMek.Assets.Services;
using Sanet.MakaMek.Core.Events;
using Sanet.MakaMek.Core.Models.Game.Rules;
using Sanet.MakaMek.Core.Models.Units;
using Sanet.MakaMek.Core.Services.Transport;
using Sanet.MakaMek.Map.Models;
using Sanet.MakaMek.Presentation.Models;
using Sanet.MakaMek.Presentation.Tests.TestHelpers;
using Sanet.MakaMek.Presentation.UiStates;
using Sanet.MakaMek.Presentation.ViewModels;
using Sanet.MakaMek.Services;
using Shouldly;

namespace Sanet.MakaMek.Presentation.Tests.ViewModels;

public class BattleMapViewModelUnitStateTests
{
    [Fact]
    public void ObserveUnit_EmitsInitialSnapshotAndRefreshesOnlyAfterInvalidation()
    {
        var scheduler = new QueuedScheduler();
        var (viewModel, unit, setArmor) = CreateSubject(scheduler);
        var states = new List<UnitState>();
        using var subscription = viewModel.ObserveUnit(unit).Subscribe(states.Add);

        states.Count.ShouldBe(1);
        states[0].UnitId.ShouldBe(unit.Id);
        states[0].TotalCurrentArmor.ShouldBe(10);

        setArmor(4);
        states.Count.ShouldBe(1, "no polling timer should observe a local mutation by itself");

        viewModel.NotifyStateChanged();
        scheduler.PendingCount.ShouldBe(1);
        states.Count.ShouldBe(1);

        scheduler.Run();

        states.Count.ShouldBe(2);
        states[1].TotalCurrentArmor.ShouldBe(4);
    }

    [Fact]
    public void ObserveUnit_RefreshesSelectionAndActionsOnSelectionChange()
    {
        var scheduler = new QueuedScheduler();
        var (viewModel, unit, _) = CreateSubject(scheduler);
        var action = new StateAction("Move", true, () => { });
        var state = Substitute.For<IUiState>();
        state.SelectedUnit.Returns(unit);
        state.GetAvailableActions().Returns(
            [action, new StateAction("Primary", true, () => { }, IsPrimaryAction: true)]);
        typeof(BattleMapViewModel)
            .GetProperty(nameof(BattleMapViewModel.CurrentState))!
            .GetSetMethod(true)!
            .Invoke(viewModel, [state]);

        var states = new List<UnitState>();
        using var subscription = viewModel.ObserveUnit(unit).Subscribe(states.Add);

        viewModel.NotifySelectedUnitChanged();
        scheduler.Run();

        states.Count.ShouldBeGreaterThan(1);
        var latest = states[^1];
        latest.SelectedUnit.ShouldBeSameAs(unit);
        latest.SelectionKind.ShouldBe(UnitSelectionKind.Selected);
        latest.Actions.ShouldHaveSingleItem().Label.ShouldBe("Move");
    }

    [Fact]
    public void NotifyStateChanged_CoalescesSelectionAndStateChangesIntoOneFlush()
    {
        var scheduler = new QueuedScheduler();
        var (viewModel, unit, setArmor) = CreateSubject(scheduler);
        var states = new List<UnitState>();
        using var subscription = viewModel.ObserveUnit(unit).Subscribe(states.Add);

        setArmor(3);
        viewModel.NotifySelectedUnitChanged();
        viewModel.NotifyStateChanged();
        viewModel.NotifyStateChanged();

        scheduler.PendingCount.ShouldBe(1);
        scheduler.Run();

        states.Count.ShouldBe(2);
        states[^1].TotalCurrentArmor.ShouldBe(3);
    }

    [Fact]
    public void DisposeOfUnitSubscription_StopsTrackingTheUnit()
    {
        var scheduler = new QueuedScheduler();
        var (viewModel, unit, setArmor) = CreateSubject(scheduler);
        var states = new List<UnitState>();
        var subscription = viewModel.ObserveUnit(unit).Subscribe(states.Add);

        setArmor(2);
        subscription.Dispose();
        viewModel.NotifyStateChanged();
        scheduler.Run();

        states.Count.ShouldBe(1);
    }

    private static (BattleMapViewModel ViewModel, IUnit Unit, Action<int> SetArmor) CreateSubject(
        QueuedScheduler scheduler)
    {
        var armor = 10;
        var unit = Substitute.For<IUnit>();
        unit.Id.Returns(Guid.NewGuid());
        unit.Model.Returns("AS7-D");
        unit.IsDeployed.Returns(true);
        unit.Position.Returns(new HexPosition(new HexCoordinates(1, 2), HexDirection.Top));
        unit.IsOutOfCommission.Returns(false);
        unit.Parts.Returns(new Dictionary<PartLocation, UnitPart>());
        unit.Notifications.Returns(Array.Empty<UiEvent>());
        unit.Events.Returns(Array.Empty<UiEvent>());
        unit.DequeueNotification().Returns((UiEvent?)null);
        unit.TotalMaxArmor.Returns(12);
        unit.TotalCurrentArmor.Returns(_ => armor);
        unit.TotalMaxStructure.Returns(8);
        unit.TotalCurrentStructure.Returns(8);
        unit.Status.Returns(UnitStatus.Active);

        var dispatcher = Substitute.For<IDispatcherService>();
        dispatcher.RunOnUIThread(Arg.InvokeDelegate<Action>());
        dispatcher.Scheduler.Returns(scheduler);
        var viewModel = BattleMapViewModelTestFactory.Create(
            Substitute.For<IImageService>(),
            Substitute.For<ITerrainAssetService>(),
            Substitute.For<ILocalizationService>(),
            dispatcher,
            Substitute.For<IRulesProvider>(),
            Substitute.For<IPlatformService>(),
            TestCombatUiStateFactory.Create(),
            Substitute.For<ICommandPublisher>(),
            NullLogger<BattleMapViewModel>.Instance);
        return (viewModel, unit, value => armor = value);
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
