using System.Reactive.Linq;
using Microsoft.Extensions.Logging;
using NSubstitute;
using Sanet.Localization;
using Sanet.MakaMek.Assets.Services;
using Sanet.MakaMek.Core.Data.Game.Commands;
using Sanet.MakaMek.Core.Models.Game;
using Sanet.MakaMek.Core.Models.Game.Phases;
using Sanet.MakaMek.Core.Models.Game.Players;
using Sanet.MakaMek.Core.Models.Game.Rules;
using Sanet.MakaMek.Core.Models.Units;
using Sanet.MakaMek.Core.Services.Transport;
using Sanet.MakaMek.Presentation.UiStates;
using Sanet.MakaMek.Presentation.ViewModels;
using Sanet.MakaMek.Services;
using Shouldly;

namespace Sanet.MakaMek.Presentation.Tests.UiStates;

public class BattleMapUiStateFactoryTests
{
    [Fact]
    public void StartPhase_CreatesIdleState()
    {
        var viewModel = CreateViewModel();
        var sut = CreateFactory();
        var phaseState = CreatePhaseState(PhaseNames.Start);

        CreateState(sut, PhaseNames.Start, phaseState, viewModel).ShouldBeOfType<IdleState>();
    }

    [Fact]
    public void InitiativeWithActivePlayer_CreatesInitiativeState()
    {
        var viewModel = CreateViewModel();
        var sut = CreateFactory();
        var phaseState = CreatePhaseState(PhaseNames.Initiative);

        CreateState(sut, PhaseNames.Initiative, phaseState, viewModel).ShouldBeOfType<InitiativeState>();
    }

    [Fact]
    public void InitiativeWithoutActivePlayer_CreatesIdleState()
    {
        var viewModel = CreateViewModel();
        var sut = CreateFactory();
        var phaseState = new PhaseStepState(PhaseNames.Initiative, null!, 0);

        CreateState(sut, PhaseNames.Initiative, phaseState, viewModel).ShouldBeOfType<IdleState>();
    }

    [Fact]
    public void DeploymentWithUndeployedUnits_CreatesDeploymentState()
    {
        var viewModel = CreateViewModel();
        var sut = CreateFactory();
        var unit = Substitute.For<IUnit>();
        unit.IsDeployed.Returns(false);
        var phaseState = CreatePhaseState(PhaseNames.Deployment, [unit]);

        CreateState(sut, PhaseNames.Deployment, phaseState, viewModel).ShouldBeOfType<DeploymentState>();
    }

    [Fact]
    public void DeploymentWithEveryUnitDeployed_CreatesIdleState()
    {
        var viewModel = CreateViewModel();
        var sut = CreateFactory();
        var unit = Substitute.For<IUnit>();
        unit.IsDeployed.Returns(true);
        var phaseState = CreatePhaseState(PhaseNames.Deployment, [unit]);

        CreateState(sut, PhaseNames.Deployment, phaseState, viewModel).ShouldBeOfType<IdleState>();
    }

    [Fact]
    public void MovementWithUnitsToPlay_CreatesMovementState()
    {
        var viewModel = CreateViewModel();
        var sut = CreateFactory();
        var phaseState = CreatePhaseState(PhaseNames.Movement, unitsToPlay: 1);

        CreateState(sut, PhaseNames.Movement, phaseState, viewModel).ShouldBeOfType<MovementState>();
    }

    [Fact]
    public void MovementWithoutUnitsToPlay_CreatesIdleState()
    {
        var viewModel = CreateViewModel();
        var sut = CreateFactory();
        var phaseState = CreatePhaseState(PhaseNames.Movement, unitsToPlay: 0);

        CreateState(sut, PhaseNames.Movement, phaseState, viewModel).ShouldBeOfType<IdleState>();
    }

    [Fact]
    public void WeaponsAttackWithUnitsToPlay_DelegatesToTheCombatFactory()
    {
        var viewModel = CreateViewModel();
        var recorder = new RecordingCombatUiStateFactory(TestCombatUiStateFactory.Create());
        var sut = new BattleMapUiStateFactory(recorder);
        var phaseState = CreatePhaseState(PhaseNames.WeaponsAttack, unitsToPlay: 1);

        var state = CreateState(sut, PhaseNames.WeaponsAttack, phaseState, viewModel);

        state.ShouldBeOfType<WeaponsAttackState>();
        state.ShouldBeSameAs(recorder.WeaponsAttackState);
    }

    [Fact]
    public void WeaponsAttackWithoutUnitsToPlay_CreatesIdleStateWithoutCallingTheCombatFactory()
    {
        var viewModel = CreateViewModel();
        var recorder = new RecordingCombatUiStateFactory(TestCombatUiStateFactory.Create());
        var sut = new BattleMapUiStateFactory(recorder);
        var phaseState = CreatePhaseState(PhaseNames.WeaponsAttack, unitsToPlay: 0);

        CreateState(sut, PhaseNames.WeaponsAttack, phaseState, viewModel).ShouldBeOfType<IdleState>();
        recorder.WeaponsAttackState.ShouldBeNull();
    }

    [Fact]
    public void PhysicalAttackWithUnitsToPlay_DelegatesToTheCombatFactory()
    {
        var viewModel = CreateViewModel();
        var recorder = new RecordingCombatUiStateFactory(TestCombatUiStateFactory.Create());
        var sut = new BattleMapUiStateFactory(recorder);
        var phaseState = CreatePhaseState(PhaseNames.PhysicalAttack, unitsToPlay: 1);

        var state = CreateState(sut, PhaseNames.PhysicalAttack, phaseState, viewModel);

        state.ShouldBeOfType<PhysicalAttackState>();
        state.ShouldBeSameAs(recorder.PhysicalAttackState);
    }

    [Fact]
    public void PhysicalAttackWithoutUnitsToPlay_CreatesIdleStateWithoutCallingTheCombatFactory()
    {
        var viewModel = CreateViewModel();
        var recorder = new RecordingCombatUiStateFactory(TestCombatUiStateFactory.Create());
        var sut = new BattleMapUiStateFactory(recorder);
        var phaseState = CreatePhaseState(PhaseNames.PhysicalAttack, unitsToPlay: 0);

        CreateState(sut, PhaseNames.PhysicalAttack, phaseState, viewModel).ShouldBeOfType<IdleState>();
        recorder.PhysicalAttackState.ShouldBeNull();
    }

    [Fact]
    public void ResolutionPhases_CreateIdleState()
    {
        var viewModel = CreateViewModel();
        var sut = CreateFactory();
        var weaponResolution = CreatePhaseState(PhaseNames.WeaponAttackResolution, unitsToPlay: 1);
        var physicalResolution = CreatePhaseState(PhaseNames.PhysicalAttackResolution, unitsToPlay: 1);

        CreateState(sut, PhaseNames.WeaponAttackResolution, weaponResolution, viewModel)
            .ShouldBeOfType<IdleState>();
        CreateState(sut, PhaseNames.PhysicalAttackResolution, physicalResolution, viewModel)
            .ShouldBeOfType<IdleState>();
    }

    [Fact]
    public void EndPhase_CreatesEndState()
    {
        var viewModel = CreateViewModel();
        var sut = CreateFactory();
        var phaseState = CreatePhaseState(PhaseNames.End);

        CreateState(sut, PhaseNames.End, phaseState, viewModel).ShouldBeOfType<EndState>();
    }

    [Fact]
    public void EndPhaseWithoutAStep_CreatesEndState()
    {
        var viewModel = CreateViewModel();
        var sut = CreateFactory();

        CreateState(sut, PhaseNames.End, null, viewModel).ShouldBeOfType<EndState>();
    }

    [Fact]
    public void PhaseWithoutAStepAndWithoutEndInteraction_CreatesNoState()
    {
        var viewModel = CreateViewModel();
        var sut = CreateFactory();

        CreateState(sut, PhaseNames.Movement, null, viewModel).ShouldBeNull();
        CreateState(sut, PhaseNames.Initiative, null, viewModel).ShouldBeNull();
        CreateState(sut, PhaseNames.Start, null, viewModel).ShouldBeNull();
    }

    /// <summary>
    /// The UI states read the active player from the presented snapshot, which the coordinator
    /// captures from the game when the view model attaches to it. The test therefore publishes the
    /// same snapshot through an attached game fixture before asking the factory for a state.
    /// </summary>
    private static IUiState? CreateState(
        IUiStateFactory factory,
        PhaseNames phase,
        PhaseStepState? phaseState,
        BattleMapViewModel viewModel)
    {
        AttachGame(viewModel, phase, phaseState);
        return factory.Create(phase, phaseState, viewModel);
    }

    private static void AttachGame(
        BattleMapViewModel viewModel,
        PhaseNames phase,
        PhaseStepState? phaseState)
    {
        var game = Substitute.For<IClientGame>();
        game.Turn.Returns(1);
        game.TurnPhase.Returns(phase);
        game.PhaseStepState.Returns(phaseState);
        game.Players.Returns([]);
        game.AlivePlayers.Returns([]);
        game.LocalPlayers.Returns([]);
        game.Commands.Returns(Observable.Never<IGameCommand>());
        game.TurnChanges.Returns(Observable.Never<int>());
        game.PhaseChanges.Returns(Observable.Never<PhaseNames>());
        game.PhaseStepChanges.Returns(Observable.Never<PhaseStepState?>());

        viewModel.Game = game;
    }

    private static IUiStateFactory CreateFactory() =>
        new BattleMapUiStateFactory(TestCombatUiStateFactory.Create());

    private static PhaseStepState CreatePhaseState(
        PhaseNames phase,
        IReadOnlyList<IUnit>? units = null,
        int unitsToPlay = 0)
    {
        var player = Substitute.For<IPlayer>();
        player.Units.Returns(units ?? []);
        return new PhaseStepState(phase, player, unitsToPlay);
    }

    private static BattleMapViewModel CreateViewModel()
    {
        var dispatcherService = Substitute.For<IDispatcherService>();
        dispatcherService.RunOnUIThread(Arg.InvokeDelegate<Action>());
        dispatcherService.Scheduler.Returns(System.Reactive.Concurrency.Scheduler.Immediate);

        return TestHelpers.BattleMapViewModelTestFactory.Create(
            Substitute.For<IImageService>(),
            Substitute.For<ITerrainAssetService>(),
            Substitute.For<ILocalizationService>(),
            dispatcherService,
            Substitute.For<IRulesProvider>(),
            Substitute.For<IPlatformService>(),
            TestCombatUiStateFactory.Create(),
            Substitute.For<ICommandPublisher>(),
            Substitute.For<ILogger<BattleMapViewModel>>());
    }

    private sealed class RecordingCombatUiStateFactory(ICombatUiStateFactory inner)
        : ICombatUiStateFactory
    {
        public WeaponsAttackState? WeaponsAttackState { get; private set; }
        public PhysicalAttackState? PhysicalAttackState { get; private set; }

        public WeaponsAttackState CreateWeaponsAttackState(BattleMapViewModel viewModel) =>
            WeaponsAttackState = inner.CreateWeaponsAttackState(viewModel);

        public PhysicalAttackState CreatePhysicalAttackState(BattleMapViewModel viewModel) =>
            PhysicalAttackState = inner.CreatePhysicalAttackState(viewModel);
    }
}
