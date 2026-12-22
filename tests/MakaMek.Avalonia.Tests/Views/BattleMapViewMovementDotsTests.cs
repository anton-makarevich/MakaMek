using System.Reactive.Concurrency;
using System.Reactive.Subjects;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Avalonia.VisualTree;
using MakaMek.Avalonia.Tests.TestHelpers;
using Microsoft.Extensions.Logging.Abstractions;
using MonacoLabs.Presto;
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
using Sanet.MakaMek.Map.Factories;
using Sanet.MakaMek.Map.Generators;
using Sanet.MakaMek.Map.Models;
using Sanet.MakaMek.Map.Models.MovementCosts;
using Sanet.MakaMek.Map.Models.Terrains;
using Sanet.MakaMek.Presentation.UiStates;
using Sanet.MakaMek.Presentation.ViewModels;
using Sanet.MakaMek.Services;
using Sanet.MVVM.Core.Views;
using Shouldly;
using PathSegment = Sanet.MakaMek.Map.Models.PathSegment;

namespace MakaMek.Avalonia.Tests.Views;

/// <summary>
/// Exercises the real BattleMapView overlay wiring: preview geometry rebuilds only when the path
/// changes, eligibility changes toggle its retained segments, and committed unit overlays follow
/// selection and phase transitions without being rebuilt.
/// </summary>
public class BattleMapViewMovementDotsTests
{
    [Fact]
    public Task PreviewOverlay_TogglesEligibilityWithoutReplacingSegments_AndRebuildsOnGeometryChange() =>
        DispatchAsync(async () =>
        {
            using var engine = StartEngine();
            using var harness = new Harness(movementTaken: null);
            harness.EnterMovementPhase();
            harness.SelectUnit();
            harness.ViewModel.ShowMovementPath(CreatePath(new HexCoordinates(1, 2)));
            harness.Settle();

            var initialSegments = harness.PreviewSegments();
            initialSegments.ShouldHaveSingleItem();
            var segment = initialSegments[0];
            var dots = segment.Children.OfType<DirectionalDotsControl>().Single();
            dots.DotsPath.IsVisible.ShouldBeTrue();
            harness.ViewModel.AnimatePreviewMovementDots.ShouldBeTrue();

            // Losing local action permission toggles the retained segment in place.
            harness.CanAct = false;
            harness.RaisePendingCommandsChanged();
            harness.Settle();

            harness.ViewModel.AnimatePreviewMovementDots.ShouldBeFalse();
            harness.PreviewSegments().ShouldHaveSingleItem().ShouldBeSameAs(segment);
            dots.DotsPath.IsVisible.ShouldBeFalse();

            // Restoring permission re-enables motion on that same segment.
            harness.CanAct = true;
            harness.RaisePendingCommandsChanged();
            harness.Settle();

            harness.ViewModel.AnimatePreviewMovementDots.ShouldBeTrue();
            harness.PreviewSegments().ShouldHaveSingleItem().ShouldBeSameAs(segment);
            dots.DotsPath.IsVisible.ShouldBeTrue();
            engine.AdvanceFrames(70);
            harness.Settle();
            dots.DotsPath.StrokeDashOffset.ShouldBeLessThan(0);

            // Changing the geometry still goes through the existing disposal/rebuild flow.
            harness.ViewModel.ShowMovementPath(CreatePath(new HexCoordinates(1, 3)));
            harness.Settle();

            var rebuilt = harness.PreviewSegments();
            rebuilt.ShouldHaveSingleItem();
            rebuilt[0].ShouldNotBeSameAs(segment);
            rebuilt[0].Children.OfType<DirectionalDotsControl>().Single()
                .DotsPath.IsVisible.ShouldBeTrue();
        });

    [Fact]
    public Task CommittedOverlay_FollowsSelectionAndPhaseTransitions_WithoutReplacingSegments() =>
        DispatchAsync(async () =>
        {
            using var engine = StartEngine();
            using var harness = new Harness(movementTaken: CreatePath(new HexCoordinates(1, 2)));
            harness.Settle();

            var committed = harness.CommittedSegments();
            committed.Count.ShouldBe(1);
            var segment = committed[0];
            segment.Children.OfType<DirectionalDotsControl>().Single().DotsPath.IsVisible.ShouldBeFalse();
            engine.IsRunning.ShouldBeFalse("a static committed overlay must not keep the pump alive");

            harness.EnterMovementPhase();
            harness.SelectUnit();
            await harness.SettleUntilAsync(() =>
                segment.Children.OfType<DirectionalDotsControl>().Single().DotsPath.IsVisible);

            var dots = segment.Children.OfType<DirectionalDotsControl>().Single();
            dots.DotsPath.IsVisible.ShouldBeTrue();
            engine.IsRunning.ShouldBeTrue();
            engine.AdvanceFrames(70);
            harness.Settle();
            dots.DotsPath.StrokeDashOffset.ShouldBeLessThan(0);

            harness.SetPhase(PhaseNames.End, unitsToPlay: 0);
            await harness.SettleUntilAsync(() =>
                !segment.Children.OfType<DirectionalDotsControl>().Single().DotsPath.IsVisible);

            harness.CommittedSegments().ShouldHaveSingleItem().ShouldBeSameAs(segment);
            dots.DotsPath.IsVisible.ShouldBeFalse();
            dots.DotsPath.StrokeDashOffset.ShouldBe(0);
        });

    private static MovementPath CreatePath(HexCoordinates destination) =>
        new(
            [
                new PathSegment(
                    new HexPosition(new HexCoordinates(1, 1), HexDirection.Top),
                    new HexPosition(destination, HexDirection.Top),
                    [new TerrainMovementCost { TerrainId = MakaMekTerrains.Clear, Value = 1 }])
            ],
            MovementType.Walk);

    private static Task DispatchAsync(Func<Task> action)
    {
        var session = HeadlessUnitTestSession.GetOrStartForAssembly(
            typeof(BattleMapViewMovementDotsTests).Assembly);
        return session.Dispatch(async () =>
        {
            await action();
            return true;
        }, CancellationToken.None);
    }

    private static TestEngine StartEngine()
    {
        PrestoAvalonia.EnsureInitialized();
        if (Presto.Engine.IsRunning)
        {
            var drain = new ManualFrameSource();
            Presto.Engine.FrameSource = drain;
            for (var i = 0; i < 10 && drain.IsRunning; i++)
                drain.Advance(16);
        }
        var previousReducedMotion = Presto.Defaults.ReducedMotion;
        Presto.Defaults.ReducedMotion = false;
        var frames = new ManualFrameSource();
        var previous = Presto.Engine.FrameSource;
        Presto.Engine.FrameSource = frames;
        return new TestEngine(frames, () =>
        {
            PrestoEngines.Restore(frames, previous, previousReducedMotion);
        });
    }

    private static class PrestoEngines
    {
        public static void Restore(ManualFrameSource frames, IFrameSource? previous, bool reducedMotion)
        {
            for (var i = 0; i < 10 && frames.IsRunning; i++)
                frames.Advance(16);
            Presto.Engine.FrameSource = previous!;
            Presto.Defaults.ReducedMotion = reducedMotion;
        }
    }

    private sealed class TestEngine(ManualFrameSource frames, Action restore) : IDisposable
    {
        public bool IsRunning => frames.IsRunning;

        public void AdvanceFrames(int count)
        {
            for (var i = 0; i < count; i++)
                frames.Advance(16);
        }

        public void Dispose() => restore();
    }

    private sealed class Harness : IDisposable
    {
        private readonly Subject<IGameCommand> _commands = new();
        private readonly BehaviorSubject<int> _turn = new(1);
        private readonly BehaviorSubject<PhaseNames> _phase = new(PhaseNames.Start);
        private readonly BehaviorSubject<PhaseStepState?> _phaseStep = new(null);
        private readonly Window _window;
        private PhaseNames _currentPhase = PhaseNames.Start;
        private PhaseStepState? _currentStep;
        private MovementPath? _movementTaken;
        private readonly IPlayer _player;
        private readonly IUnit _unit;

        public Harness(MovementPath? movementTaken)
        {
            _movementTaken = movementTaken;
            _player = CreatePlayer();
            _unit = CreateUnit();
            Game = CreateGame();

            var dispatcher = Substitute.For<IDispatcherService>();
            dispatcher.RunOnUIThread(Arg.InvokeDelegate<Action>());
            dispatcher.Scheduler.Returns(Scheduler.Immediate);

            ViewModel = BattleMapViewModelTestFactory.Create(
                Substitute.For<IImageService<Bitmap>>(),
                Substitute.For<ITerrainAssetService>(),
                Substitute.For<ILocalizationService>(),
                dispatcher,
                Substitute.For<IRulesProvider>(),
                Substitute.For<IPlatformService>(),
                Substitute.For<ICombatUiStateFactory>(),
                Substitute.For<ICommandPublisher>(),
                NullLogger<BattleMapViewModel>.Instance,
                unitSpriteService: Substitute.For<IUnitSpriteService<UnitSpriteSet>>());
            ViewModel.Game = Game;

            View = new BattleMapView();
            ((IBaseView)View).ViewModel = ViewModel;
            View.DataContext = ViewModel;
            _window = new Window { Width = 1100, Height = 700, Content = View };
            _window.Show();
            Settle();
        }

        public IClientGame Game { get; }

        public BattleMapViewModel ViewModel { get; }

        public BattleMapView View { get; }

        public bool CanAct { get; set; } = true;

        public HexMap Map => View.GetVisualDescendants().OfType<HexMap>().Single();

        public List<PathSegmentControl> PreviewSegments() =>
            Map.AmbientBelowLayer.Children.OfType<PathSegmentControl>().ToList();

        public List<PathSegmentControl> CommittedSegments() =>
            Map.UnitsLayer.Children.OfType<PathSegmentControl>().ToList();

        public void EnterMovementPhase() => SetPhase(PhaseNames.Movement, unitsToPlay: 1);

        public void SetPhase(PhaseNames phase, int unitsToPlay)
        {
            _currentPhase = phase;
            _currentStep = new PhaseStepState(phase, _player, unitsToPlay);
            _phase.OnNext(phase);
            _phaseStep.OnNext(_currentStep);
            Settle();
        }

        public void SelectUnit()
        {
            ViewModel.SelectedUnit = _unit;
            Settle();
        }

        public void RaisePendingCommandsChanged() =>
            Game.PendingCommandsChanged += Raise.Event<Action>();

        public void Settle()
        {
            for (var i = 0; i < 4; i++)
            {
                Dispatcher.UIThread.RunJobs();
                _window.UpdateLayout();
                AvaloniaHeadlessPlatform.ForceRenderTimerTick();
                Dispatcher.UIThread.RunJobs();
            }
        }

        public async Task SettleUntilAsync(Func<bool> condition)
        {
            for (var attempt = 0; attempt < 100; attempt++)
            {
                Dispatcher.UIThread.RunJobs();
                if (condition()) return;
                await Task.Delay(16);
                _window.UpdateLayout();
                AvaloniaHeadlessPlatform.ForceRenderTimerTick();
                Dispatcher.UIThread.RunJobs();
            }
            condition().ShouldBeTrue("the overlay did not update in time");
        }

        private IClientGame CreateGame()
        {
            var game = Substitute.For<IClientGame>();
            var map = (BattleMap)new BattleMapFactory()
                .GenerateMap(6, 6, new SingleTerrainGenerator(6, 6, new ClearTerrain()));
            game.Id.Returns(Guid.NewGuid());
            game.Logger.Returns(NullLogger.Instance);
            game.Commands.Returns(_commands);
            game.TurnChanges.Returns(_turn);
            game.PhaseChanges.Returns(_phase);
            game.PhaseStepChanges.Returns(_phaseStep);
            game.Turn.Returns(_ => _turn.Value);
            game.TurnPhase.Returns(_ => _currentPhase);
            game.PhaseStepState.Returns(_ => _currentStep);
            game.CanActivePlayerAct.Returns(_ => CanAct);
            game.LocalPlayers.Returns(_ => Array.Empty<Guid>());
            game.BattleMap.Returns(map);
            game.Players.Returns([_player]);
            game.AlivePlayers.Returns([_player]);
            return game;
        }

        private static IPlayer CreatePlayer()
        {
            var player = Substitute.For<IPlayer>();
            player.Id.Returns(Guid.NewGuid());
            player.Name.Returns("Local");
            player.Tint.Returns("#FF0000");
            player.ControlType.Returns(PlayerControlType.Human);
            player.CanAct.Returns(true);
            return player;
        }

        private IUnit CreateUnit()
        {
            var unit = Substitute.For<IUnit>();
            unit.Id.Returns(Guid.NewGuid());
            unit.Model.Returns("AS7-D");
            unit.IsDeployed.Returns(true);
            unit.Position.Returns(new HexPosition(new HexCoordinates(1, 1), HexDirection.Top));
            unit.Notifications.Returns(Array.Empty<UiEvent>());
            unit.Owner.Returns(_player);
            unit.DequeueNotification().Returns((UiEvent?)null);
            unit.MovementTaken.Returns(_ => _movementTaken);
            unit.Status.Returns(UnitStatus.Active);
            _player.Units.Returns([unit]);
            _player.AliveUnits.Returns([unit]);
            return unit;
        }

        public void Dispose()
        {
            _window.Close();
            ViewModel.Dispose();
            _commands.Dispose();
            _turn.Dispose();
            _phase.Dispose();
            _phaseStep.Dispose();
        }
    }
}
