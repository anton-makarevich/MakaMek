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

    [Fact]
    public void UnitStates_Property_ExposesPublisherStream()
    {
        var scheduler = new QueuedScheduler();
        var (viewModel, _, _) = CreateSubject(scheduler);

        viewModel.UnitStates.ShouldNotBeNull();
    }

    [Fact]
    public void GetUnitState_ReturnsSnapshotWithCurrentUnitValues()
    {
        var scheduler = new QueuedScheduler();
        var (viewModel, unit, _) = CreateSubject(scheduler);
        var destroyedPart = Substitute.For<UnitPart>("LA", PartLocation.LeftArm, 5, 5, 1);
        destroyedPart.IsDestroyed.Returns(true);
        var intactPart = Substitute.For<UnitPart>("RA", PartLocation.RightArm, 5, 5, 1);
        intactPart.IsDestroyed.Returns(false);
        unit.Parts.Returns(new Dictionary<PartLocation, UnitPart>
        {
            { PartLocation.LeftArm, destroyedPart },
            { PartLocation.RightArm, intactPart }
        });

        var state = viewModel.GetUnitState(unit);

        state.UnitId.ShouldBe(unit.Id);
        state.IsDeployed.ShouldBeTrue();
        state.TotalCurrentArmor.ShouldBe(10);
        state.DestroyedLocationSignature.ShouldBe(1 << (int)PartLocation.LeftArm);
    }

    [Fact]
    public void GetUnitState_CapturesProneAndImmobileFactsSeparatelyFromStatus()
    {
        var scheduler = new QueuedScheduler();
        var (viewModel, unit, _) = CreateSubject(scheduler);
        unit.Status.Returns(UnitStatus.OutOfCommission);
        unit.IsProne.Returns(true);
        unit.IsImmobile.Returns(true);

        var state = viewModel.GetUnitState(unit);

        state.Status.ShouldBe(UnitStatus.OutOfCommission);
        state.IsProne.ShouldBeTrue();
        state.IsImmobile.ShouldBeTrue();
    }

    [Fact]
    public void BuildUnitStates_IncludesTrackedUnitsAndGameUnits()
    {
        var scheduler = new QueuedScheduler();
        var (viewModel, trackedUnit, _) = CreateSubject(scheduler);
        using var subscription = viewModel.ObserveUnit(trackedUnit).Subscribe(_ => { });

        var gameUnit = Substitute.For<IUnit>();
        gameUnit.Id.Returns(Guid.NewGuid());
        gameUnit.Model.Returns("TST-1");
        gameUnit.IsDeployed.Returns(true);
        gameUnit.Position.Returns(new HexPosition(new HexCoordinates(2, 2), HexDirection.Top));
        gameUnit.Parts.Returns((IReadOnlyDictionary<PartLocation, UnitPart>?)null);
        gameUnit.Notifications.Returns(Array.Empty<UiEvent>());
        gameUnit.Events.Returns(Array.Empty<UiEvent>());
        gameUnit.DequeueNotification().Returns((UiEvent?)null);
        gameUnit.TotalMaxArmor.Returns(1);
        gameUnit.TotalCurrentArmor.Returns(1);
        gameUnit.TotalMaxStructure.Returns(1);
        gameUnit.TotalCurrentStructure.Returns(1);
        gameUnit.Status.Returns(UnitStatus.Active);
        var game = Substitute.For<Sanet.MakaMek.Core.Models.Game.IClientGame>();
        var player = Substitute.For<Sanet.MakaMek.Core.Models.Game.Players.IPlayer>();
        player.Units.Returns(new List<IUnit> { gameUnit });
        game.Players.Returns(new List<Sanet.MakaMek.Core.Models.Game.Players.IPlayer> { player });
        viewModel.Game = game;

        var states = viewModel.BuildUnitStates();

        states.Select(s => s.UnitId).ShouldContain(trackedUnit.Id);
        states.Select(s => s.UnitId).ShouldContain(gameUnit.Id);
    }

    [Fact]
    public void ObserveUnit_DisposingOneOfMultipleSubscriptions_KeepsTrackingUntilLastDisposed()
    {
        var scheduler = new QueuedScheduler();
        var (viewModel, unit, setArmor) = CreateSubject(scheduler);
        var states = new List<UnitState>();
        var sub1 = viewModel.ObserveUnit(unit).Subscribe(_ => { });
        var sub2 = viewModel.ObserveUnit(unit).Subscribe(states.Add);

        sub1.Dispose();
        setArmor(7);
        viewModel.NotifyStateChanged();
        scheduler.Run();

        states.Last().TotalCurrentArmor.ShouldBe(7);

        sub2.Dispose();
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
