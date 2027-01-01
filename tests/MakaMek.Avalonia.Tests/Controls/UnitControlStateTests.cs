using System.Reactive.Concurrency;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Microsoft.Extensions.Logging;
using MakaMek.Avalonia.Tests.TestHelpers;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Sanet.Localization;
using Sanet.MakaMek.Assets.Models.Units;
using Sanet.MakaMek.Assets.Services;
using Sanet.MakaMek.Avalonia.Controls;
using Sanet.MakaMek.Avalonia.Controls.Services;
using Sanet.MakaMek.Avalonia.Services;
using Sanet.MakaMek.Core.Events;
using Sanet.MakaMek.Core.Models.Game.Players;
using Sanet.MakaMek.Core.Models.Game.Rules;
using Sanet.MakaMek.Core.Models.Units;
using Sanet.MakaMek.Core.Models.Units.Mechs;
using Sanet.MakaMek.Core.Models.Units.Pilots;
using Sanet.MakaMek.Core.Services.Transport;
using Sanet.MakaMek.Map.Models;
using Sanet.MakaMek.Presentation.UiStates;
using Sanet.MakaMek.Presentation.ViewModels;
using Sanet.MakaMek.Services;
using Shouldly;
using Path = Avalonia.Controls.Shapes.Path;

namespace MakaMek.Avalonia.Tests.Controls;

public class UnitControlStateTests
{
    [Fact]
    public Task Control_DoesNotObserveDirectModelMutation_UntilViewModelInvalidates() => DispatchAsync(async () =>
    {
        using var harness = new Harness();
        var originalX = harness.Position.Coordinates.H;
        Canvas.GetLeft(harness.Control).ShouldBe(originalX, 0.001);

        harness.SetPosition(new HexPosition(new HexCoordinates(4, 5), HexDirection.TopRight));
        harness.SetArmor(3);
        await Task.Delay(80);
        Pump();

        Canvas.GetLeft(harness.Control).ShouldBe(originalX, 0.001,
            "there is no polling timer, so a direct model mutation alone cannot refresh the control");

        harness.ViewModel.NotifyStateChanged();
        Pump();

        Canvas.GetLeft(harness.Control).ShouldBe(harness.Position.Coordinates.H, 0.001);
        ArmorBarOf(harness.Canvas).Value.ShouldBe(3);
    });

    [Fact]
    public Task Control_HidesItself_WhenStateHasNoPosition() => DispatchAsync(() =>
    {
        using var harness = new Harness();
        harness.ViewModel.NotifyStateChanged();
        Pump();
        harness.Control.IsVisible.ShouldBeTrue();

        harness.SetUndeployed();
        harness.ViewModel.NotifyStateChanged();
        Pump();

        harness.Control.IsVisible.ShouldBeFalse();
        harness.Control.ActionButtons.IsVisible.ShouldBeFalse();
        HealthBarsOf(harness.Canvas).IsVisible.ShouldBeFalse();

        harness.SetDeployed();
        harness.ViewModel.NotifyStateChanged();
        Pump();

        harness.Control.IsVisible.ShouldBeTrue();
        HealthBarsOf(harness.Canvas).IsVisible.ShouldBeTrue();
        return Task.CompletedTask;
    });

    [Fact]
    public Task Control_RefreshesStatusAndVisibility_WhenStateIsInvalidated() => DispatchAsync(async () =>
    {
        using var harness = new Harness();
        harness.ViewModel.NotifyStateChanged();
        Pump();
        harness.Control.IsVisible.ShouldBeTrue();
        HealthBarsOf(harness.Canvas).IsVisible.ShouldBeTrue();
        DestroyedCrossOf(harness.Control).IsVisible.ShouldBeFalse();

        harness.SetStatus(UnitStatus.Destroyed);
        harness.ViewModel.NotifyStateChanged();
        Pump();

        DestroyedCrossOf(harness.Control).IsVisible.ShouldBeTrue();
        HealthBarsOf(harness.Canvas).IsVisible.ShouldBeFalse();
    });

    [Fact]
    public Task Control_RebuildsActionsAndSelection_WhenSelectionStateChanges() => DispatchAsync(() =>
    {
        using var harness = new Harness();
        var state = Substitute.For<IUiState>();
        state.SelectedUnit.Returns(harness.Unit);
        state.GetAvailableActions().Returns([new StateAction("Move", true, () => { })]);
        SetCurrentState(harness.ViewModel, state);
        harness.ViewModel.NotifySelectedUnitChanged();
        Pump();

        harness.Control.ActionButtons.IsVisible.ShouldBeTrue();
        harness.Control.ActionButtons.Children.OfType<Button>().Single().Content.ShouldBe("Move");

        state.SelectedUnit.Returns((IUnit?)null);
        state.GetAvailableActions().Returns([]);
        harness.ViewModel.NotifySelectedUnitChanged();
        Pump();

        harness.Control.ActionButtons.IsVisible.ShouldBeFalse();
        harness.Control.ActionButtons.Children.ShouldBeEmpty();
        return Task.CompletedTask;
    });

    [Fact]
    public Task Control_RefreshesActionsAfterClick_InsteadOfHidingThemOnNoOp() => DispatchAsync(() =>
    {
        using var harness = new Harness();
        var state = Substitute.For<IUiState>();
        state.SelectedUnit.Returns(harness.Unit);
        state.GetAvailableActions().Returns([
            new StateAction("Turn torso", true, () => { }),
            new StateAction("Select target", true, () => { })
        ]);
        SetCurrentState(harness.ViewModel, state);
        harness.ViewModel.NotifySelectedUnitChanged();
        Pump();

        var turnTorso = harness.Control.ActionButtons.Children.OfType<Button>()
            .Single(button => Equals(button.Content, "Turn torso"));
        turnTorso.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

        harness.Control.ActionButtons.IsVisible.ShouldBeTrue();
        harness.Control.ActionButtons.Children.OfType<Button>()
            .Select(button => button.Content)
            .ShouldBe(["Turn torso", "Select target"]);
        return Task.CompletedTask;
    });

    [Fact]
    public Task Control_ShowsMarkersForOutOfCommissionMech_AndHidesThemWhenDestroyed() => DispatchAsync(() =>
    {
        var mech = CreateMech();
        mech.Deploy(new HexPosition(new HexCoordinates(1, 2), HexDirection.Top), null);
        mech.SetProne();
        mech.AssignPilot(new MechWarrior("Dead", "Pilot"));
        mech.Pilot!.Kill();
        mech.Status.ShouldBe(UnitStatus.OutOfCommission);

        using var harness = new Harness(mech);
        harness.ViewModel.NotifyStateChanged();
        Pump();

        var statusPanel = harness.Control.Children.OfType<StackPanel>().Single();
        statusPanel.IsVisible.ShouldBeTrue();
        var indicators = statusPanel.Children.OfType<Border>().ToList();
        indicators.Count.ShouldBe(2);
        indicators.All(indicator => indicator.IsVisible).ShouldBeTrue();

        mech.MarkDestroyed();
        harness.ViewModel.NotifyStateChanged();
        Pump();

        statusPanel.IsVisible.ShouldBeFalse();
        indicators.All(indicator => !indicator.IsVisible).ShouldBeTrue();
        return Task.CompletedTask;
    });

    private static Mech CreateMech()
    {
        var head = new Head("Head", 1, 1);
        var centerTorso = new CenterTorso("CenterTorso", 4, 2, 2);
        var leftTorso = new SideTorso("LeftTorso", PartLocation.LeftTorso, 1, 0, 1);
        var rightTorso = new SideTorso("RightTorso", PartLocation.RightTorso, 1, 0, 1);
        var leftArm = new Arm("LeftArm", PartLocation.LeftArm, 2, 1);
        var rightArm = new Arm("RightArm", PartLocation.RightArm, 1, 1);
        var leftLeg = new Leg("LeftLeg", PartLocation.LeftLeg, 1, 1);
        var rightLeg = new Leg("RightLeg", PartLocation.RightLeg, 1, 1);
        return new Mech("Atlas", "AS7-D", 100,
            [head, centerTorso, leftTorso, rightTorso, leftArm, rightArm, leftLeg, rightLeg]);
    }

    private static void SetCurrentState(BattleMapViewModel viewModel, IUiState state)
    {
        typeof(BattleMapViewModel)
            .GetProperty(nameof(BattleMapViewModel.CurrentState))!
            .GetSetMethod(true)!
            .Invoke(viewModel, [state]);
    }

    private static ProgressBar ArmorBarOf(Canvas canvas) =>
        canvas.Children.OfType<StackPanel>()
            .SelectMany(panel => panel.Children)
            .OfType<ProgressBar>()
            .First();

    private static StackPanel HealthBarsOf(Canvas canvas) =>
        canvas.Children.OfType<StackPanel>()
            .Single(panel => panel.Children.OfType<ProgressBar>().Any());

    private static Path DestroyedCrossOf(UnitControl control) =>
        control.Children.OfType<Path>().Last();

    private static void Pump() => Dispatcher.UIThread.RunJobs();

    private static Task DispatchAsync(Func<Task> action)
    {
        var session = HeadlessUnitTestSession.GetOrStartForAssembly(
            typeof(UnitControlStateTests).Assembly);
        return session.Dispatch(async () =>
        {
            await action();
            return true;
        }, CancellationToken.None);
    }

    private sealed class Harness : IDisposable
    {
        private int _armor = 10;
        private UnitStatus _status = UnitStatus.Active;
        private bool _hasPosition = true;

        public Harness(IUnit? unit = null)
        {
            Position = new HexPosition(new HexCoordinates(1, 2), HexDirection.Top);
            if (unit is null)
            {
                Unit = Substitute.For<IUnit>();
                Unit.Id.Returns(Guid.NewGuid());
                Unit.Model.Returns("AS7-D");
                Unit.IsDeployed.Returns(_ => _hasPosition);
                Unit.Position.Returns(_ => _hasPosition ? Position : null);
                Unit.IsOutOfCommission.Returns(false);
                Unit.Owner.Returns((IPlayer?)null);
                Unit.Parts.Returns(new Dictionary<PartLocation, UnitPart>());
                Unit.Notifications.Returns(Array.Empty<UiEvent>());
                Unit.Events.Returns(Array.Empty<UiEvent>());
                Unit.DequeueNotification().Returns((UiEvent?)null);
                Unit.TotalMaxArmor.Returns(12);
                Unit.TotalCurrentArmor.Returns(_ => _armor);
                Unit.TotalMaxStructure.Returns(8);
                Unit.TotalCurrentStructure.Returns(8);
                Unit.Status.Returns(_ => _status);
            }
            else
            {
                Unit = unit;
            }

            var imageService = Substitute.For<IImageService<Bitmap>>();
            imageService.GetImage("units/mechs", "AS7-D")
                .Returns(Task.FromResult<Bitmap?>(null));
            imageService.GetUnitProneImage("AS7-D")
                .Returns(Task.FromResult<Bitmap?>(null));
            var spriteService = Substitute.For<IUnitSpriteService<UnitSpriteSet>>();
            spriteService.GetSpriteSet("AS7-D")
                .Returns(Task.FromResult<UnitSpriteSet?>(null));

            var dispatcher = Substitute.For<IDispatcherService>();
            dispatcher.RunOnUIThread(Arg.InvokeDelegate<Action>());
            dispatcher.Scheduler.Returns(Scheduler.Immediate);
            ViewModel = BattleMapViewModelTestFactory.Create(
                Substitute.For<IImageService>(),
                Substitute.For<ITerrainAssetService>(),
                Substitute.For<ILocalizationService>(),
                dispatcher,
                Substitute.For<IRulesProvider>(),
                Substitute.For<IPlatformService>(),
                Substitute.For<ICombatUiStateFactory>(),
                Substitute.For<ICommandPublisher>(),
                NullLogger<BattleMapViewModel>.Instance);

            Control = new UnitControl(
                Unit,
                imageService,
                ViewModel,
                spriteService,
                Substitute.For<IAvaloniaResourcesLocator>(),
                Substitute.For<ILogger>());
            Canvas = new Canvas();
            Canvas.Children.Add(Control);
            Window = new Window { Width = 400, Height = 400, Content = Canvas };
            Window.Show();
        }

        public IUnit Unit { get; }
        public BattleMapViewModel ViewModel { get; }
        public UnitControl Control { get; }
        public Canvas Canvas { get; }
        public Window Window { get; }
        public HexPosition Position { get; private set; }

        public void SetPosition(HexPosition position) => Position = position;
        public void SetUndeployed() => _hasPosition = false;
        public void SetDeployed() => _hasPosition = true;
        public void SetArmor(int armor) => _armor = armor;
        public void SetStatus(UnitStatus status) => _status = status;

        public void Dispose()
        {
            Control.Dispose();
            Window.Close();
        }
    }
}
