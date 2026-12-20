using Sanet.MakaMek.Map.Factories;
using System.Reactive.Concurrency;
using System.Reactive.Linq;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Avalonia.VisualTree;
using MakaMek.Avalonia.Tests.TestHelpers;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Sanet.Localization;
using Sanet.MakaMek.Assets.Services;
using Sanet.MakaMek.Avalonia.Controls;
using Sanet.MakaMek.Avalonia.Services;
using Sanet.MakaMek.Avalonia.Views;
using Sanet.MakaMek.Core.Data.Game.Commands;
using Sanet.MakaMek.Core.Events;
using Sanet.MakaMek.Core.Models.Game;
using Sanet.MakaMek.Core.Models.Game.Phases;
using Sanet.MakaMek.Core.Models.Game.Players;
using Sanet.MakaMek.Core.Models.Game.Rules;
using Sanet.MakaMek.Core.Models.Units;
using Sanet.MakaMek.Core.Services.Transport;
using Sanet.MakaMek.Map.Models;
using Sanet.MakaMek.Map.Models.MovementCosts;
using Sanet.MakaMek.Map.Models.Terrains;
using Sanet.MakaMek.Presentation.UiStates;
using Sanet.MakaMek.Presentation.ViewModels;
using Sanet.MakaMek.Services;
using Sanet.MVVM.Core.Views;
using Shouldly;

namespace MakaMek.Avalonia.Tests.Views;

/// <summary>
/// A board render must reconcile what it owns instead of clearing the canvas: units are keyed by
/// id, a destroyed unit keeps its wreck, and the map selectors stay attached. The renderer is
/// created once and its bitmap cache survives every refresh.
/// </summary>
public class BattleMapViewRenderReconciliationTests
{
    [Fact]
    public Task Render_WithTheSameUnits_KeepsTheControlInstances() => Dispatch(() =>
    {
        using var harness = new Harness();
        var before = harness.Controls();

        harness.View.RenderMap(harness.Game);

        var after = harness.Controls();
        after.Count.ShouldBe(before.Count);
        foreach (var pair in before.Zip(after))
            pair.Second.ShouldBeSameAs(pair.First);
    });

    [Fact]
    public Task Render_KeepsTheWreckOfADestroyedUnit() => Dispatch(() =>
    {
        using var harness = new Harness();
        var wreck = harness.Controls().Single(control => control.UnitId == harness.DestroyedUnitId);
        harness.MarkSecondUnitDestroyed();

        harness.View.RenderMap(harness.Game);

        var wreckAfterRender = harness.Controls().SingleOrDefault(control => control.UnitId == harness.DestroyedUnitId);
        wreckAfterRender.ShouldBeSameAs(wreck);
    });

    [Fact]
    public Task Render_RemovesAControlWhoseUnitLeft_WithItsSiblingPanels() => Dispatch(() =>
    {
        using var harness = new Harness();
        var leaving = harness.Controls().Single(control => control.UnitId == harness.DestroyedUnitId);
        var actionButtons = leaving.ActionButtons;
        var wasParented = actionButtons.Parent != null;

        harness.RemoveSecondUnit();
        harness.View.RenderMap(harness.Game);

        harness.Controls().ShouldNotContain(control => control.UnitId == harness.DestroyedUnitId);
        harness.Map.UnitsLayer.Children.ShouldNotContain(leaving);
        if (wasParented)
            actionButtons.Parent.ShouldBeNull();
    });

    [Fact]
    public Task Render_ReusesOneRendererAndKeepsTheSelectorsAttached() => Dispatch(() =>
    {
        using var harness = new Harness();
        var renderer = harness.Renderer();
        var directionSelector = harness.DirectionSelector();
        var surfaceSelector = harness.SurfaceSelector();

        harness.View.RenderMap(harness.Game);
        harness.View.RenderMap(harness.Game);

        harness.Renderers().Count.ShouldBe(1);
        harness.Renderer().ShouldBeSameAs(renderer);
        harness.DirectionSelector().ShouldBeSameAs(directionSelector);
        harness.SurfaceSelector().ShouldBeSameAs(surfaceSelector);
    });

    [Fact]
    public Task Reattach_RestoresThePendingMovementPath() => Dispatch(() =>
    {
        using var harness = new Harness();
        harness.ViewModel.ShowMovementPath(new MovementPath(
            new List<Sanet.MakaMek.Map.Models.PathSegment>
            {
                new(new HexPosition(0, 0, HexDirection.Top),
                    new HexPosition(1, 0, HexDirection.Top),
                    [new TerrainMovementCost { TerrainId = MakaMekTerrains.Clear, Value = 1 }])
            }, MovementType.Walk));
        harness.Map.AmbientBelowLayer.Children.OfType<PathSegmentControl>().Count().ShouldBe(1);

        harness.DetachView();

        harness.Map.AmbientBelowLayer.Children.OfType<PathSegmentControl>().ShouldBeEmpty();

        harness.AttachView();

        harness.Map.AmbientBelowLayer.Children.OfType<PathSegmentControl>().Count().ShouldBe(1);
    });

    private sealed class Harness : IDisposable
    {
        private readonly Window _window;
        private readonly TestUnit _second;
        private readonly List<IUnit> _units;
        private readonly List<IUnit> _aliveUnits;

        public Harness()
        {
            var first = new TestUnit(new HexCoordinates(1, 1));
            _second = new TestUnit(new HexCoordinates(2, 1));
            _units = [first.Unit, _second.Unit];
            _aliveUnits = [first.Unit, _second.Unit];

            var player = Substitute.For<IPlayer>();
            player.Id.Returns(Guid.NewGuid());
            player.Units.Returns(_units);
            player.AliveUnits.Returns(_aliveUnits);

            Game = Substitute.For<IClientGame>();
            Game.Logger.Returns(NullLogger.Instance);
            Game.Players.Returns([player]);
            Game.AlivePlayers.Returns([player]);
            Game.Commands.Returns(Observable.Empty<IGameCommand>());
            Game.TurnChanges.Returns(Observable.Empty<int>());
            Game.PhaseChanges.Returns(Observable.Empty<PhaseNames>());
            Game.PhaseStepChanges.Returns(Observable.Empty<PhaseStepState?>());
            Game.TurnPhase.Returns(PhaseNames.Start);
            Game.BattleMap.Returns((BattleMap)new BattleMapFactory().CreateEmpty(3, 3));

            var spriteService = Substitute.For<IUnitSpriteService<UnitSpriteSet>>();
            var imageService = Substitute.For<IImageService<Bitmap>>();
            var dispatcher = Substitute.For<IDispatcherService>();
            dispatcher.RunOnUIThread(Arg.InvokeDelegate<Action>());
            dispatcher.Scheduler.Returns(Scheduler.Immediate);

            var viewModel = BattleMapViewModelTestFactory.Create(
                imageService,
                Substitute.For<ITerrainAssetService>(),
                Substitute.For<ILocalizationService>(),
                dispatcher,
                Substitute.For<IRulesProvider>(),
                Substitute.For<IPlatformService>(),
                Substitute.For<ICombatUiStateFactory>(),
                Substitute.For<ICommandPublisher>(),
                NullLogger<BattleMapViewModel>.Instance,
                unitSpriteService: spriteService);
            viewModel.Game = Game;
            ViewModel = viewModel;

            View = new BattleMapView();
            ((IBaseView)View).ViewModel = viewModel;
            View.DataContext = viewModel;
            _window = new Window { Width = 1100, Height = 700, Content = View };
            _window.Show();
            Settle();
        }

        public BattleMapView View { get; }
        public BattleMapViewModel ViewModel { get; }
        public IClientGame Game { get; }
        public Guid DestroyedUnitId => _second.Id;

        public HexMap Map => View.GetVisualDescendants().OfType<HexMap>().Single();

        public List<UnitControl> Controls() => Map.UnitsLayer.Children.OfType<UnitControl>().ToList();

        public void DetachView() => _window.Content = null;

        public void AttachView() => _window.Content = View;

        public HexRenderControl Renderer() =>
            View.GetVisualDescendants().OfType<HexRenderControl>().Single();

        public List<HexRenderControl> Renderers() =>
            View.GetVisualDescendants().OfType<HexRenderControl>().ToList();

        public DirectionSelector DirectionSelector() =>
            View.GetVisualDescendants().OfType<DirectionSelector>().Single();

        public SurfaceSelector SurfaceSelector() =>
            View.GetVisualDescendants().OfType<SurfaceSelector>().Single();

        public void MarkSecondUnitDestroyed()
        {
            _second.IsDestroyed = true;
            _aliveUnits.Remove(_second.Unit);
        }

        public void RemoveSecondUnit()
        {
            _units.Remove(_second.Unit);
            _aliveUnits.Remove(_second.Unit);
        }

        public void Dispose() => _window.Close();

        private static void Settle()
        {
            for (var i = 0; i < 10; i++)
            {
                Dispatcher.UIThread.RunJobs();
                AvaloniaHeadlessPlatform.ForceRenderTimerTick();
                Dispatcher.UIThread.RunJobs();
                Thread.Sleep(16);
            }
        }
    }

    private sealed class TestUnit
    {
        public TestUnit(HexCoordinates coordinates)
        {
            Id = Guid.NewGuid();
            var unit = Substitute.For<IUnit>();
            unit.Id.Returns(_ => Id);
            unit.Model.Returns("AS7-D");
            unit.IsDeployed.Returns(true);
            unit.Position.Returns(new HexPosition(coordinates, HexDirection.Top));
            unit.Notifications.Returns(Array.Empty<UiEvent>());
            unit.DequeueNotification().Returns((UiEvent?)null);
            unit.Owner.Returns((IPlayer?)null);
            unit.IsDestroyed.Returns(_ => IsDestroyed);
            unit.Status.Returns(_ => IsDestroyed ? UnitStatus.Destroyed : UnitStatus.Active);
            Unit = unit;
        }

        public Guid Id { get; }
        public bool IsDestroyed { get; set; }
        public IUnit Unit { get; }
    }

    private static Task Dispatch(Action action)
    {
        var session = HeadlessUnitTestSession.GetOrStartForAssembly(
            typeof(BattleMapViewRenderReconciliationTests).Assembly);
        return session.Dispatch(action, CancellationToken.None);
    }
}
