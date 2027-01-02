using System.Reactive.Concurrency;
using System.Reactive.Subjects;
using Microsoft.Extensions.Logging;
using NSubstitute;
using Sanet.MakaMek.Assets.Services;
using Sanet.MakaMek.Core.Data.Game;
using Sanet.MakaMek.Core.Data.Game.Commands;
using Sanet.MakaMek.Core.Data.Game.Commands.Client;
using Sanet.MakaMek.Core.Data.Game.Commands.Server;
using Sanet.MakaMek.Core.Data.Game.Mechanics;
using Sanet.MakaMek.Core.Data.Game.Mechanics.PhysicalAttacks;
using Sanet.MakaMek.Core.Data.Game.Mechanics.PilotingSkillRollContexts;
using Sanet.MakaMek.Core.Data.Units.Components;
using Sanet.MakaMek.Core.Models.Game;
using Sanet.MakaMek.Core.Services.Transport;
using Sanet.MakaMek.Core.Models.Game.Dice;
using Sanet.MakaMek.Core.Models.Game.Mechanics;
using Sanet.MakaMek.Core.Models.Game.Mechanics.PhysicalAttack;
using Sanet.MakaMek.Core.Models.Game.Mechanics.Mechs.Falling;
using Sanet.MakaMek.Core.Models.Game.Phases;
using Sanet.MakaMek.Core.Models.Game.Players;
using Sanet.MakaMek.Core.Models.Game.Rules;
using Sanet.MakaMek.Core.Models.Units;
using Sanet.MakaMek.Core.Models.Units.Components;
using Sanet.MakaMek.Core.Models.Units.Components.Engines;
using Sanet.MakaMek.Core.Models.Units.Components.Internal;
using Sanet.MakaMek.Core.Models.Units.Mechs;
using Sanet.MakaMek.Core.Models.Units.Pilots;
using Sanet.MakaMek.Core.Tests.Utils;
using Sanet.MakaMek.Core.Utils;
using Sanet.Localization;
using Sanet.MakaMek.Map.Data;
using Sanet.MakaMek.Map.Factories;
using Sanet.MakaMek.Map.Generators;
using Sanet.MakaMek.Map.Models;
using Sanet.MakaMek.Presentation.Models.Highlights;
using Sanet.MakaMek.Map.Models.MovementCosts;
using Sanet.MakaMek.Map.Models.Terrains;
using Sanet.MakaMek.Presentation.UiStates;
using Sanet.MakaMek.Presentation.ViewModels;
using Sanet.MakaMek.Services;
using Shouldly;

namespace Sanet.MakaMek.Presentation.Tests.UiStates;

public class MovementStateTests
{
    private readonly IToHitCalculator _toHitCalculator = Substitute.For<IToHitCalculator>();
    private readonly IPilotingSkillCalculator _pilotingSkillCalculator = Substitute.For<IPilotingSkillCalculator>();
    private readonly MovementState _sut;
    private readonly IClientGame _game;
    private readonly Unit _unit1;
    private readonly Unit _unit2;
    private readonly Player _player;
    private readonly Hex _hex1;
    private readonly BattleMapViewModel _battleMapViewModel;
    private readonly IPilot _pilot = Substitute.For<IPilot>();
    private readonly IRulesProvider _rulesProvider = new TotalWarfareRulesProvider();
    private readonly IComponentProvider _componentProvider = new ClassicBattletechComponentProvider();
    private readonly ILocalizationService _localizationService = Substitute.For<ILocalizationService>();
    private static readonly IBattleMapFactory BattleMapFactory = new BattleMapFactory();
    private readonly IImageService _imageService = Substitute.For<IImageService>();
    private readonly ITerrainAssetService _terrainAssetsService = Substitute.For<ITerrainAssetService>();
    private readonly Subject<IGameCommand> _commands = new();

    private static void BindViewModelCurrentStateTo(MovementState state, BattleMapViewModel viewModel)
    {
        typeof(BattleMapViewModel).GetProperty(nameof(BattleMapViewModel.CurrentState))!
            .GetSetMethod(true)!.Invoke(viewModel, [state]);
    }

    public MovementStateTests()
    {
        // Mock localization service responses
        _localizationService.GetString("Action_SelectUnitToMove").Returns("Select unit to move");
        _localizationService.GetString("Action_SelectMovementType").Returns("Select movement type");
        _localizationService.GetString("Action_SelectTargetHexOrMovementType").Returns("Select target hex or movement type");
        _localizationService.GetString("Action_SelectTargetHex").Returns("Select target hex");
        _localizationService.GetString("Action_SelectTargetHexOrEnemy").Returns("Select target hex or enemy");
        _localizationService.GetString("Action_ConfirmMovementAttack").Returns("Confirm or cancel the attack declaration");
        _localizationService.GetString("Action_DeclareCharge").Returns("Declare Charge");
        _localizationService.GetString("Action_DeclareDfa").Returns("Declare Death From Above");
        _localizationService.GetString("PhysicalAttackDeclaration_MovementHexesMoved")
            .Returns("Hexes moved before entering the target hex: {0}");
        _localizationService.GetString("PhysicalAttackDeclaration_MovementDamage_Target")
            .Returns("Damage to target: {0}");
        _localizationService.GetString("PhysicalAttackDeclaration_MovementDamage_Attacker")
            .Returns("Damage to attacker: {0}");
        _localizationService.GetString("PhysicalAttackDeclaration_ChargePsr").Returns("Charge PSR");
        _localizationService.GetString("PhysicalAttackDeclaration_DfaPsr").Returns("DFA PSR");
        _localizationService.GetString("PhysicalAttackDeclaration_ChargeMiss").Returns("Charge miss");
        _localizationService.GetString("PhysicalAttackDeclaration_DfaMiss").Returns("DFA miss");
        _localizationService.GetString("PhysicalAttackDeclaration_MovementFacing").Returns("Target facing");
        _localizationService.GetString("PhysicalAttackDeclaration_NoWeaponOrPhysicalAttacks").Returns("No attacks");
        _localizationService.GetString("Action_SelectFacingDirection").Returns("Select facing direction");
        _localizationService.GetString("Action_MoveUnit").Returns("Move Unit");
        _localizationService.GetString("Action_ConfirmMovement").Returns("Confirm movement");
        _localizationService.GetString("Action_ConfirmOrSelectNextHex").Returns("Confirm or select next hex");
        _localizationService.GetString("Action_StandStill").Returns("Stand Still");
        _localizationService.GetString("Action_StayProne").Returns("Stay Prone");
        _localizationService.GetString("Action_MovementPoints").Returns("{0} | MP: {1}");
        _localizationService.GetString("MovementType_Walk").Returns("Walk");
        _localizationService.GetString("MovementType_Run").Returns("Run");
        _localizationService.GetString("MovementType_Jump").Returns("Jump");
        _localizationService.GetString("Action_AttemptStandup").Returns("Attempt Standup");
        _localizationService.GetString("Action_ChangeFacing").Returns("Change Facing | MP: {0}");
        _localizationService.GetString("Action_SelectSurface").Returns("Select surface");
        _localizationService.GetString("Surface_Ground").Returns("Ground");
        _localizationService.GetString("Surface_Bridge").Returns("On the bridge");
        _localizationService.GetString("Surface_Option_WithCost").Returns("{0} — {1} MP");

        var dispatcherService = Substitute.For<IDispatcherService>();
        dispatcherService.Scheduler.Returns(Scheduler.Immediate);

         _battleMapViewModel = TestHelpers.BattleMapViewModelTestFactory.Create(_imageService,
             _terrainAssetsService,
             _localizationService,
             dispatcherService,
             _rulesProvider,
             Substitute.For<IPlatformService>(),
             TestCombatUiStateFactory.Create(_localizationService),
             Substitute.For<ICommandPublisher>(),
             Substitute.For<ILogger<BattleMapViewModel>>());
        var playerId = Guid.NewGuid();
        var playerId2 = Guid.NewGuid();

        _pilot.IsConscious.Returns(true);
        var equipment = new List<ComponentData>
                {
                    new()
                    {
                        Type = MakaMekComponent.JumpJet,
                        Assignments = [new LocationSlotAssignment(PartLocation.CenterTorso, 10, 1)]
                    },
                    new()
                    {
                        Type = MakaMekComponent.JumpJet,
                        Assignments = [new LocationSlotAssignment(PartLocation.CenterTorso, 11, 1)]
                    },
                    new()
                    {
                        Type = MakaMekComponent.Engine,
                        Assignments = [
                            new LocationSlotAssignment(PartLocation.CenterTorso, 0, 3),
                            new LocationSlotAssignment(PartLocation.CenterTorso, 7, 3)
                        ],
                        SpecificData = new EngineStateData(EngineType.Fusion, 160)
                    }
                };
        var unitData = MechFactoryTests.CreateDummyMechData(equipment,true);
        unitData.Id = Guid.NewGuid();

        var mechFactory = new MechFactory(
            _rulesProvider,
            _componentProvider,
            _localizationService);
        _unit1 = mechFactory.Create(unitData);
        var targetUnitData = MechFactoryTests.CreateDummyMechData(equipment, true);
        targetUnitData.Id = Guid.NewGuid();
        _unit2 = mechFactory.Create(targetUnitData);
        _unit1.AssignPilot(_pilot);

        // Create two adjacent hexes
        _hex1 = new Hex(new HexCoordinates(1, 1));

        // Create a real battle map
        IBattleMap battleMap = BattleMapFactory.GenerateMap(
            2, 11,
            new SingleTerrainGenerator(2,11, new ClearTerrain()));

        // Create players with units
        _player = new Player(playerId, "Player1", PlayerControlType.Human);
        _player.AddUnit(_unit1);

        var player2 = new Player(playerId2, "Player2", PlayerControlType.Human);
        player2.AddUnit(_unit2);

        // Create mock IClientGame
        _game = Substitute.For<IClientGame>();
        _game.BattleMap.Returns(battleMap);
        _game.Players.Returns(new List<IPlayer> { _player, player2 });
        _game.AlivePlayers.Returns(new List<IPlayer> { _player, player2 });
        _game.PilotingSkillCalculator.Returns(_pilotingSkillCalculator);
        _game.ToHitCalculator.Returns(_toHitCalculator);
        _game.RulesProvider.Returns(_rulesProvider);
        _game.MovementAttackValidator.Returns(new MovementAttackValidator());
        _game.TurnPhase.Returns(PhaseNames.Movement);
        _game.PhaseStepState.Returns(new PhaseStepState(PhaseNames.Movement, _player, 1));
        _game.CanActivePlayerAct.Returns(true);
        _game.LocalPlayers.Returns(new List<Guid> { playerId });
        _game.Commands.Returns(_commands);
        _localizationService.GetString("Command_ChangePhase").Returns("Phase changed");
        _localizationService.GetString("BattleMap_Notification_Phase").Returns("Phase {0}");
        _localizationService.GetString("Phase_WeaponsAttack").Returns("Weapons Attack");

        _battleMapViewModel.Game = _game;
        _sut = new MovementState(MovementSession.Create(_battleMapViewModel, null, new MovementAttackCoordinator(_battleMapViewModel)));
        BindViewModelCurrentStateTo(_sut, _battleMapViewModel);
    }

    [Fact]
    public void InitialState_HasSelectUnitAction()
    {
        // Assert
        _sut.ActionLabel.ShouldBe("Select unit to move");
        _sut.IsActionRequired.ShouldBeTrue();
    }

    [Fact]
    public void InitialState_CannotExecutePlayerAction()
    {
        // Assert
        _sut.CanExecutePlayerAction.ShouldBeFalse();
    }

    private void SetPhase(PhaseNames phase)
    {
        _game.TurnPhase.Returns(phase);
        _game.PhaseStepState.Returns(phase == PhaseNames.Start
            ? null
            : new PhaseStepState(phase, _player, 1));
    }

    private void SetActivePlayer()
    {
        _game.PhaseStepState.Returns(new PhaseStepState(PhaseNames.Movement, _player, 1));
        _game.CanActivePlayerAct.Returns(true);
    }

    /// <summary>
    /// Puts the view model's presentation behind the game: a phase command waits for an armed
    /// animation deadline, so the state refuses input until the deadline expires.
    /// </summary>
    private void BeginCatchingUp()
    {
        _battleMapViewModel.NotifyPhaseAnimationStarted(TimeSpan.FromMinutes(5));
        _commands.OnNext(new ChangePhaseCommand
        {
            GameOriginId = Guid.NewGuid(),
            Phase = PhaseNames.WeaponsAttack
        });
        _battleMapViewModel.IsPresentationCatchingUp.ShouldBeTrue();
    }

    private void EndCatchingUp() => _battleMapViewModel.ExpirePhaseAnimationDeadline();



    [Fact]
    public void HandleUnitSelection_TransitionsToMovementTypeSelection()
    {
        // Act
        _sut.HandleUnitSelectionFromList(_unit1);

        // Assert
        _sut.ActionLabel.ShouldBe("Select movement type");
    }

    [Fact]
    public void HandleUnitSelectionFromList_ResetsAndSwitchesUnit_WhenDifferentUnitIsAlreadySelected()
    {
        // Arrange
        SetPhase(PhaseNames.Movement);
        SetActivePlayer();
        var position = new HexPosition(new HexCoordinates(1, 2), HexDirection.Bottom);
        _unit1.Deploy(position, null);
        _sut.HandleUnitSelectionFromList(_unit1);
        _sut.CurrentMovementStep.ShouldBe(MovementStep.SelectingMovementType);
        _battleMapViewModel.SelectedUnit.ShouldBe(_unit1);

        // Act
        _sut.HandleUnitSelectionFromList(_unit2);

        // Assert
        _battleMapViewModel.SelectedUnit.ShouldBe(_unit2);
        _sut.CurrentMovementStep.ShouldBe(MovementStep.SelectingMovementType);
    }

    [Fact]
    public void HandleMovementTypeSelection_TransitionsToHexSelection()
    {
        // Arrange
        _unit1.Deploy(new HexPosition(new HexCoordinates(1,2),HexDirection.Bottom), null);
        _sut.HandleUnitSelectionFromList(_unit1);

        // Act
        _sut.HandleMovementTypeSelection(MovementType.Walk);

        // Assert
        _sut.ActionLabel.ShouldBe("Select target hex or enemy");
    }

    [Fact]
    public void HandleHexSelection_TransitionsToDirectionSelection()
    {
        // Arrange
        _unit1.Deploy(new HexPosition(new HexCoordinates(1,2),HexDirection.Bottom), null);
        _sut.HandleUnitSelectionFromList(_unit1);
        _sut.HandleMovementTypeSelection(MovementType.Walk);

        // Act
        _sut.HandleHexSelection(_hex1);

        // Assert
        _sut.ActionLabel.ShouldBe("Select facing direction");
    }

    [Fact]
    public void HandleHexSelection_SelectsUnit_WhenUnitIsOnHex()
    {
        // Arrange
        SetPhase(PhaseNames.Movement);
        SetActivePlayer();
        var state = _battleMapViewModel.CurrentState;
        var position = new HexPosition(new HexCoordinates(1, 1),HexDirection.Bottom);
        var unit = _battleMapViewModel.Units.First();
        unit.Deploy(position, null);
        var hex = new Hex(position.Coordinates);

        // Act
        state.HandleHexSelection(hex);

        // Assert
        _battleMapViewModel.SelectedUnit.ShouldBe(unit);
        state.ActionLabel.ShouldBe("Select target hex or movement type");
    }

    [Fact]
    public void HandleHexSelection_SelectsUnit_WhenUnitIsOnHex_AndOtherUnitIsSelected()
    {
        // Arrange
        SetPhase(PhaseNames.Movement);
        SetActivePlayer();
        var state = _battleMapViewModel.CurrentState;
        var position = new HexPosition(new HexCoordinates(1, 1),HexDirection.Bottom);
        var unit = _battleMapViewModel.Units.First();
        unit.Deploy(position, null);
        var hex = new Hex(position.Coordinates);
        _battleMapViewModel.SelectedUnit = _unit2;

        // Act
        state.HandleHexSelection(hex);

        // Assert
        _battleMapViewModel.SelectedUnit.ShouldBe(unit);
        state.ActionLabel.ShouldBe("Select target hex or movement type");
    }

    [Fact]
    public void HandleHexSelection_DoesNotSelectsUnit_WhenUnitIsOnHex_ButNotOwnedByActivePlayer()
    {
        // Arrange
        SetPhase(PhaseNames.Movement);
        SetActivePlayer();
        var state = _battleMapViewModel.CurrentState;
        var position = new HexCoordinates(1, 1);
        var unit = _battleMapViewModel.Units.Last();
        unit.Deploy(new HexPosition(position,HexDirection.Bottom), null);
        var hex = new Hex(position);

        // Act
        state.HandleHexSelection(hex);

        // Assert
        _battleMapViewModel.SelectedUnit.ShouldBeNull();
    }

    [Fact]
    public void HandleHexSelection_DoesNothing_WhenNoUnitOnHex()
    {
        // Arrange
        var hex = new Hex(new HexCoordinates(1, 1));
        _unit1.Deploy(new HexPosition(1, 2, HexDirection.Bottom), null);
        var newPosition = new HexPosition(new HexCoordinates(2, 2), HexDirection.Top);
        _unit1.Move(
            new MovementPath(
            [new PathSegment(new HexPosition(1, 2, HexDirection.Bottom), newPosition, [new TerrainMovementCost { TerrainId = MakaMekTerrains.Clear, Value = 1 }])],
            MovementType.Walk), null);

        // Act
        _sut.HandleHexSelection(hex);

        // Assert
        _sut.ActionLabel.ShouldBe("Select unit to move");
    }

    [Fact]
    public void Constructor_ShouldThrow_IfGameNull()
    {
        // Arrange
        _battleMapViewModel.Game=null;
        // Act & Assert
        Should.Throw<InvalidOperationException>(() => new MovementState(MovementSession.Create(_battleMapViewModel, null, new MovementAttackCoordinator(_battleMapViewModel))));
    }

    [Fact]
    public void Constructor_ShouldThrow_IfActivePlayerNull()
    {
        // Arrange
        var gameWithNullPlayer = Substitute.For<IClientGame>();
        gameWithNullPlayer.PhaseStepState.Returns((PhaseStepState?)null);

        var dispatcherService = Substitute.For<IDispatcherService>();
        dispatcherService.Scheduler.Returns(Scheduler.Immediate);
        var viewModel = TestHelpers.BattleMapViewModelTestFactory.Create(_imageService,
            _terrainAssetsService,
            _localizationService, dispatcherService, _rulesProvider,
            Substitute.For<IPlatformService>(),
            TestCombatUiStateFactory.Create(_localizationService),
            Substitute.For<ICommandPublisher>(),
            Substitute.For<ILogger<BattleMapViewModel>>());
        viewModel.Game = gameWithNullPlayer;

        // Act & Assert
        Should.Throw<InvalidOperationException>(() => new MovementState(MovementSession.Create(viewModel, null, new MovementAttackCoordinator(viewModel))));
    }

    [Fact]
    public void Constructor_UsesThePresentedPlayer_WhenTheLiveStepHasMovedOn()
    {
        // Arrange - the presentation shows the Movement snapshot, but the live game already moved on
        // to the next phase and cleared its step before that change is presented.
        var friendlyPosition = new HexPosition(new HexCoordinates(1, 1), HexDirection.Bottom);
        var enemyPosition = new HexPosition(new HexCoordinates(1, 2), HexDirection.Bottom);
        _unit1.Deploy(friendlyPosition, null);
        _unit2.Deploy(enemyPosition, null);

        var presentation = typeof(BattleMapViewModel)
            .GetField("_presentation",
                System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!
            .GetValue(_battleMapViewModel)!;
        presentation.GetType()
            .GetField("_presentedPhaseStepState",
                System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!
            .SetValue(presentation, new PhaseStepState(PhaseNames.Movement, _player, 1));

        _game.TurnPhase.Returns(PhaseNames.WeaponsAttack);
        _game.PhaseStepState.Returns((PhaseStepState?)null);

        // Act
        var session = Should.NotThrow(() => MovementSession.Create(
            _battleMapViewModel, null, new MovementAttackCoordinator(_battleMapViewModel)));

        // Assert - the snapshot is built for the player the snapshot shows, not for the live step.
        session.Board.FriendlyUnitHexes.ShouldContain(friendlyPosition.Coordinates);
        session.Board.ProhibitedHexes.ShouldContain(enemyPosition.Coordinates);
    }

    [Fact]
    public void HandleTargetHexSelection_ShowsDirectionSelector_WithPossibleDirections()
    {
        // Arrange
        SetPhase(PhaseNames.Movement);
        SetActivePlayer();
        var position = new HexPosition(new HexCoordinates(1, 1), HexDirection.Bottom);
        var unit = _battleMapViewModel.Units.First();
        unit.Deploy(position, null);
        _sut.HandleUnitSelectionFromList(unit);
        _sut.HandleMovementTypeSelection(MovementType.Walk);

        var targetHex = _game.BattleMap!.GetHex(new HexCoordinates(1, 2))!;

        // Act
        _sut.HandleHexSelection(targetHex);

        // Assert
        _battleMapViewModel.IsDirectionSelectorVisible.ShouldBeTrue();
        _battleMapViewModel.DirectionSelectorPosition.ShouldBe(targetHex.Coordinates);
        _battleMapViewModel.AvailableDirections.ShouldNotBeEmpty();
        // All directions should be available for adjacent hex with clear terrain
        _battleMapViewModel.AvailableDirections.ToList().Count.ShouldBe(6);
    }

    [Fact]
    public void HandleTargetHexSelection_AutoSelectsTheOnlyFacing_AndWaitsForConfirmation()
    {
        // Arrange
        SetPhase(PhaseNames.Movement);
        SetActivePlayer();
        var position = new HexPosition(new HexCoordinates(1, 1), HexDirection.Bottom);
        var unit = _battleMapViewModel.Units.First();
        unit.Deploy(position, null);
        _sut.HandleUnitSelectionFromList(unit);
        _sut.HandleMovementTypeSelection(MovementType.Walk);

        // Uses every walking MP, so the facing cannot be changed at the destination.
        var targetHex = _game.BattleMap!.GetHex(new HexCoordinates(1, 9))!;
        MoveUnitCommand? sent = null;
        _game.MoveUnit(Arg.Do<MoveUnitCommand>(command => sent = command));

        // Act
        _sut.HandleHexSelection(targetHex);

        // Assert - the only legal facing is applied without a selection step.
        _sut.CurrentMovementStep.ShouldBe(MovementStep.ConfirmMovement);
        _sut.ActionLabel.ShouldBe("Confirm movement");
        _sut.CanExecutePlayerAction.ShouldBeTrue();
        _battleMapViewModel.AvailableDirections.ShouldNotBeNull();
        _battleMapViewModel.AvailableDirections.ShouldHaveSingleItem().ShouldBe(HexDirection.Bottom);
        _battleMapViewModel.MovementPath.ShouldNotBeNull();
        _battleMapViewModel.MovementPath.Last().To.Coordinates.ShouldBe(targetHex.Coordinates);
        _battleMapViewModel.MovementPath.Last().To.Facing.ShouldBe(HexDirection.Bottom);
        sent.ShouldBeNull();

        // Act - the player still confirms the move.
        _sut.ExecutePlayerAction();

        // Assert
        sent.ShouldNotBeNull();
        sent.Value.MovementPath[^1].To.Coordinates.ShouldBe(
            new HexCoordinateData(targetHex.Coordinates.Q, targetHex.Coordinates.R));
        sent.Value.MovementPath[^1].To.Facing.ShouldBe((int)HexDirection.Bottom);
        _sut.CurrentMovementStep.ShouldBe(MovementStep.Completed);
    }

    [Fact]
    public void HandleSurfaceSelection_AutoSelectsTheOnlyFacing_ForTheChosenSurface()
    {
        // Arrange - climbing onto the bridge spends every MP, leaving a single facing.
        SetPhase(PhaseNames.Movement);
        SetActivePlayer();
        var unit = _battleMapViewModel.Units.First();
        unit.Deploy(new HexPosition(new HexCoordinates(1, 1), HexDirection.Bottom), null);
        var targetHex = _game.BattleMap!.GetHex(new HexCoordinates(1, 7))!;
        targetHex.AddTerrain(new BridgeTerrain(2, 0));
        _game.BattleMap.GetHex(new HexCoordinates(1, 6))!.AddTerrain(new RoadTerrain());
        _sut.HandleUnitSelectionFromList(unit);
        _sut.HandleMovementTypeSelection(MovementType.Walk);
        _sut.HandleHexSelection(targetHex);
        _sut.CurrentMovementStep.ShouldBe(MovementStep.SelectingSurface);
        var surfaceSelector = _battleMapViewModel.SurfaceSelector;
        surfaceSelector.ShouldNotBeNull();
        MoveUnitCommand? sent = null;
        _game.MoveUnit(Arg.Do<MoveUnitCommand>(command => sent = command));

        // Act
        surfaceSelector.SelectSurface(HexSurface.Bridge);

        // Assert
        _sut.CurrentMovementStep.ShouldBe(MovementStep.ConfirmMovement);
        _battleMapViewModel.IsSurfaceSelectorVisible.ShouldBeFalse();
        _battleMapViewModel.AvailableDirections.ShouldNotBeNull();
        _battleMapViewModel.AvailableDirections.ShouldHaveSingleItem().ShouldBe(HexDirection.Bottom);
        _battleMapViewModel.MovementPath.ShouldNotBeNull();
        _battleMapViewModel.MovementPath.Last().To.Coordinates.ShouldBe(targetHex.Coordinates);
        sent.ShouldBeNull();
    }

    [Fact]
    public void HandleHexSelection_AutoSelectsTheOnlyFacing_WhenContinuingAnExistingPath()
    {
        // Arrange
        SetPhase(PhaseNames.Movement);
        SetActivePlayer();
        var position = new HexPosition(new HexCoordinates(1, 1), HexDirection.Bottom);
        var unit = _battleMapViewModel.Units.First();
        unit.Deploy(position, null);
        _sut.HandleUnitSelectionFromList(unit);
        _sut.HandleMovementTypeSelection(MovementType.Walk);

        var waypoint = _game.BattleMap!.GetHex(new HexCoordinates(1, 5))!;
        _sut.HandleHexSelection(waypoint);
        _sut.CurrentMovementStep.ShouldBe(MovementStep.SelectingDirection);
        _sut.HandleFacingSelection(HexDirection.Bottom);
        _sut.CurrentMovementStep.ShouldBe(MovementStep.ConfirmMovement);
        MoveUnitCommand? sent = null;
        _game.MoveUnit(Arg.Do<MoveUnitCommand>(command => sent = command));

        // Act - the next leg uses the last four MP, leaving no facing choice.
        var targetHex = _game.BattleMap.GetHex(new HexCoordinates(1, 9))!;
        _sut.HandleHexSelection(targetHex);

        // Assert
        _sut.CurrentMovementStep.ShouldBe(MovementStep.ConfirmMovement);
        _battleMapViewModel.AvailableDirections.ShouldNotBeNull();
        _battleMapViewModel.AvailableDirections.ShouldHaveSingleItem().ShouldBe(HexDirection.Bottom);
        _battleMapViewModel.MovementPath.ShouldNotBeNull();
        _battleMapViewModel.MovementPath.Last().To.Coordinates.ShouldBe(targetHex.Coordinates);
        _battleMapViewModel.MovementPath.Last().To.Facing.ShouldBe(HexDirection.Bottom);
        sent.ShouldBeNull();
    }

    [Fact]
    public void RouteDirections_WithoutOptions_KeepsTheManualSelectionStep()
    {
        // Arrange
        var targetHex = new HexCoordinates(1, 2);
        _sut.Session.Step = MovementStep.SelectingTargetHex;
        _sut.Session.PossibleDirections = new Dictionary<HexDirection, MovementPath>();

        // Act
        MovementPathController.RouteDirections(_sut.Session, targetHex);

        // Assert
        _sut.CurrentMovementStep.ShouldBe(MovementStep.SelectingDirection);
        _sut.Session.TargetHex.ShouldBe(targetHex);
    }

    [Fact]
    public void HandleHexSelection_ResetsHighlighting_WhenUnitIsReselected()
    {
        // Arrange
        SetPhase(PhaseNames.Movement);
        SetActivePlayer();
        var position = new HexPosition(new HexCoordinates(1, 1), HexDirection.Bottom);
        var unit = _battleMapViewModel.Units.First();
        unit.Deploy(position, null);
        _battleMapViewModel.SelectedUnit = unit;
        _sut.HandleMovementTypeSelection(MovementType.Walk);
        var targetHex = _game.BattleMap!.GetHex(new HexCoordinates(1, 2))!;
        _sut.HandleHexSelection(targetHex);

        // Act
        _sut.HandleHexSelection(new Hex(position.Coordinates));

        // Assert
        _battleMapViewModel.DirectionSelectorPosition.ShouldBe(position.Coordinates);
        _battleMapViewModel.IsDirectionSelectorVisible.ShouldBeTrue();
    }

    [Fact]
    public void HandleTargetHexSelection_DoesNotShowDirectionSelector_ForUnreachableHex()
    {
        // Arrange
        SetPhase(PhaseNames.Movement);
        SetActivePlayer();
        var position = new HexPosition(new HexCoordinates(1, 1), HexDirection.Bottom);
        var unit = _battleMapViewModel.Units.First();
        unit.Deploy(position, null);
        _sut.HandleUnitSelectionFromList(unit);
        _sut.HandleMovementTypeSelection(MovementType.Walk);

        // Create a hex that is too far to reach
        var unreachableHex = new Hex(new HexCoordinates(10, 10));

        // Act
        _sut.HandleHexSelection(unreachableHex);

        // Assert
        _battleMapViewModel.IsDirectionSelectorVisible.ShouldBeFalse();
        _battleMapViewModel.AvailableDirections.ShouldBeNull();
    }

    [Fact]
    public void HandleTargetHexSelection_CancelSurfaceSelector_ReturnsToSelectingTargetHexStep()
    {
        // Arrange
        SetPhase(PhaseNames.Movement);
        SetActivePlayer();
        var position = new HexPosition(new HexCoordinates(1, 1), HexDirection.Bottom);
        var unit = _battleMapViewModel.Units.First();
        unit.Deploy(position, null);

        // Road on start hex so both Ground and Bridge surfaces are reachable on the bridge hex
        _game.BattleMap!.GetHex(new HexCoordinates(1, 1))!.AddTerrain(new RoadTerrain());

        // Add bridge terrain to create multiple surfaces (Ground + Bridge)
        var targetHex = _game.BattleMap.GetHex(new HexCoordinates(1, 2))!;
        targetHex.AddTerrain(new BridgeTerrain(2, 0));

        _sut.HandleUnitSelectionFromList(unit);
        _sut.HandleMovementTypeSelection(MovementType.Walk);

        // Act - select the bridge hex, which should trigger surface selector
        _sut.HandleHexSelection(targetHex);

        // Assert surface selector is shown
        _battleMapViewModel.IsSurfaceSelectorVisible.ShouldBeTrue();
        _sut.CurrentMovementStep.ShouldBe(MovementStep.SelectingSurface);
        var surfaceSelector = _battleMapViewModel.SurfaceSelector;
        surfaceSelector.ShouldNotBeNull();

        // Act - cancel the surface selector
        surfaceSelector.CancelCommand.Execute(null);

        // Assert - back to selecting target hex
        _battleMapViewModel.IsSurfaceSelectorVisible.ShouldBeFalse();
        _sut.CurrentMovementStep.ShouldBe(MovementStep.SelectingTargetHex);
    }

    [Fact]
    public void HandleTargetHexSelection_SelectSurfaceFromSelector_TransitionsToDirectionSelection()
    {
        // Arrange
        SetPhase(PhaseNames.Movement);
        SetActivePlayer();
        var position = new HexPosition(new HexCoordinates(1, 1), HexDirection.Bottom);
        var unit = _battleMapViewModel.Units.First();
        unit.Deploy(position, null);

        _game.BattleMap!.GetHex(new HexCoordinates(1, 1))!.AddTerrain(new RoadTerrain());

        // Add bridge terrain to create multiple surfaces (Ground + Bridge)
        var targetHex = _game.BattleMap.GetHex(new HexCoordinates(1, 2))!;
        targetHex.AddTerrain(new BridgeTerrain(2, 0));

        _sut.HandleUnitSelectionFromList(unit);
        _sut.HandleMovementTypeSelection(MovementType.Walk);

        // Select the bridge hex to trigger surface selector
        _sut.HandleHexSelection(targetHex);
        _sut.CurrentMovementStep.ShouldBe(MovementStep.SelectingSurface);
        _battleMapViewModel.IsSurfaceSelectorVisible.ShouldBeTrue();
        var surfaceSelector = _battleMapViewModel.SurfaceSelector;
        surfaceSelector.ShouldNotBeNull();

        // Act - select a surface (Ground)
        surfaceSelector.SelectSurface(HexSurface.Ground);

        // Assert - should transition to direction selection
        _battleMapViewModel.IsSurfaceSelectorVisible.ShouldBeFalse();
        _battleMapViewModel.IsDirectionSelectorVisible.ShouldBeTrue();
        _battleMapViewModel.DirectionSelectorPosition.ShouldBe(targetHex.Coordinates);
        _battleMapViewModel.AvailableDirections.ShouldNotBeEmpty();
        _sut.CurrentMovementStep.ShouldBe(MovementStep.SelectingDirection);
    }

    [Fact]
    public void SelectingSurfaceStep_HasCorrectActionLabel()
    {
        // Arrange
        SetPhase(PhaseNames.Movement);
        SetActivePlayer();
        var position = new HexPosition(new HexCoordinates(1, 1), HexDirection.Bottom);
        var unit = _battleMapViewModel.Units.First();
        unit.Deploy(position, null);

        _game.BattleMap!.GetHex(new HexCoordinates(1, 1))!.AddTerrain(new RoadTerrain());

        var targetHex = _game.BattleMap.GetHex(new HexCoordinates(1, 2))!;
        targetHex.AddTerrain(new BridgeTerrain(2, 0));

        _sut.HandleUnitSelectionFromList(unit);
        _sut.HandleMovementTypeSelection(MovementType.Walk);

        // Act
        _sut.HandleHexSelection(targetHex);

        // Assert
        _sut.CurrentMovementStep.ShouldBe(MovementStep.SelectingSurface);
        _sut.ActionLabel.ShouldBe("Select surface");
    }

    [Fact]
    public void HandleFacingSelection_ShouldCallTryStandupUnit_WhenInSelectingStandingUpDirectionStep()
    {
        // Arrange
        SetPhase(PhaseNames.Movement);
        SetActivePlayer();

        var position = new HexPosition(new HexCoordinates(1, 1), HexDirection.Bottom);
        var unit = _battleMapViewModel.Units.First() as Mech;
        unit!.Deploy(position, null);
        unit.AssignPilot(_pilot);
        unit.SetProne();
        _pilotingSkillCalculator.GetPsrBreakdown(unit, new PilotingSkillRollContext(PilotingSkillRollType.StandupAttempt))
            .Returns(new PsrBreakdown
            {
                BasePilotingSkill = 4,
                Modifiers = []
            });
        _sut.HandleUnitSelectionFromList(unit);
        _sut.GetAvailableActions().First(a => a.Label.Contains("Walk")).OnExecute();

        // Act
        _sut.HandleFacingSelection(HexDirection.BottomLeft);

        // Assert
        _game.Received().TryStandupUnit(Arg.Is<TryStandupCommand>(cmd =>
            cmd.UnitId == unit.Id && cmd.NewFacing == HexDirection.BottomLeft));
        _battleMapViewModel.IsDirectionSelectorVisible.ShouldBeFalse();
    }

    [Fact]
    public void HandleFacingSelection_DisplaysPath_WhenInDirectionSelectionStep()
    {
        // Arrange
        SetPhase(PhaseNames.Movement);
        SetActivePlayer();
        var position = new HexPosition(new HexCoordinates(1, 1), HexDirection.Bottom);
        var unit = _battleMapViewModel.Units.First();
        unit.Deploy(position, null);
        _sut.HandleUnitSelectionFromList(unit);
        _sut.HandleMovementTypeSelection(MovementType.Walk);

        var targetHex = _game.BattleMap!.GetHex(new HexCoordinates(1, 2))!;
        _sut.HandleHexSelection(targetHex);

        // Act
        _sut.HandleFacingSelection(HexDirection.Top);

        // Assert
        _battleMapViewModel.MovementPath.ShouldNotBeNull();
        _battleMapViewModel.MovementPath.Last().To.Coordinates.ShouldBe(targetHex.Coordinates);
        _battleMapViewModel.MovementPath.Last().To.Facing.ShouldBe(HexDirection.Top);
    }

    [Fact]
    public void HandleFacingSelection_ShouldNotCrash_WhenMovingToSamePosition()
    {
        // Arrange
        SetPhase(PhaseNames.Movement);
        SetActivePlayer();
        var position = new HexPosition(new HexCoordinates(1, 1), HexDirection.Bottom);
        var unit = _battleMapViewModel.Units.First();
        unit.Deploy(position, null);
        _sut.HandleUnitSelectionFromList(unit);
        _sut.HandleMovementTypeSelection(MovementType.Walk);

        var targetHex = _game.BattleMap!.GetHex(position.Coordinates)!;
        _sut.HandleHexSelection(targetHex);

        // Act
        _sut.HandleFacingSelection(HexDirection.Bottom);
    }

    [Fact]
    public void HandleFacingSelection_DoesNothing_WhenNotInDirectionSelectionStep()
    {
        // Arrange
        SetPhase(PhaseNames.Movement);
        SetActivePlayer();

        // Act
        _sut.HandleFacingSelection(HexDirection.Top);

        // Assert
        _sut.ActionLabel.ShouldBe("Select unit to move");
    }

    [Fact]
    public void HandleMovementTypeSelection_CalculatesBackwardReachableHexes_WhenWalking()
    {
        // Arrange
        var startPosition = new HexPosition(new HexCoordinates(1, 1), HexDirection.Top);
        _unit1.Deploy(startPosition, null);
        _sut.HandleUnitSelectionFromList(_unit1);

        // Act
        _sut.HandleMovementTypeSelection(MovementType.Walk);

        // Assert
        // The hex behind the unit (at 1,2) should be reachable
        
        _battleMapViewModel.Highlights.Has<MovementReachableHighlight>(new HexCoordinates(1, 9)).ShouldBeTrue();
    }

    [Fact]
    public void HandleMovementTypeSelection_DoesNotCalculateBackwardReachableHexes_WhenRunning()
    {
        // Arrange
        var startPosition = new HexPosition(new HexCoordinates(1, 1), HexDirection.Top);
        _unit1.Deploy(startPosition, null);
        _sut.HandleUnitSelectionFromList(_unit1);

        // Act
        _sut.HandleMovementTypeSelection(MovementType.Run);

        // Assert
        // The hex behind the unit (at 1,11) should not be reachable (12 running MP are not enough to reach it)
        
        _battleMapViewModel.Highlights.Has<MovementReachableHighlight>(new HexCoordinates(1, 11)).ShouldBeFalse();
    }

    [Fact]
    public void HandleTargetHexSelection_AllowsBackwardMovement_WhenWalking()
    {
        // Arrange
        var startPosition = new HexPosition(new HexCoordinates(1, 1), HexDirection.Bottom);
        _unit1.Deploy(startPosition, null);
        _sut.HandleUnitSelectionFromList(_unit1);
        _sut.HandleMovementTypeSelection(MovementType.Walk);
        var targetHex = _game.BattleMap!.GetHex(new HexCoordinates(1, 2))!;

        // Act
        _sut.HandleHexSelection(targetHex);

        // Assert
        _battleMapViewModel.IsDirectionSelectorVisible.ShouldBeTrue();
        _battleMapViewModel.DirectionSelectorPosition.ShouldBe(targetHex.Coordinates);
    }

    [Fact]
    public void HandleTargetHexSelection_SwapsDirectionsForBackwardMovement()
    {
        // Arrange
        var startPosition = new HexPosition(new HexCoordinates(1, 1), HexDirection.Top);
        _unit1.Deploy(startPosition, null);
        _sut.HandleUnitSelectionFromList(_unit1);
        _sut.HandleMovementTypeSelection(MovementType.Walk);
        var targetHex = _game.BattleMap!.GetHex(new HexCoordinates(1, 4))!;
        _sut.HandleHexSelection(targetHex);

        // Act
        _sut.HandleFacingSelection(HexDirection.Top);

        // Assert
        // Check that the path segments have correct facing directions
        var path = _battleMapViewModel.MovementPath;
        path.ShouldNotBeNull();
        path[0].From.Facing.ShouldBe(HexDirection.Top); // Original facing
        path[0].To.Coordinates.ShouldBe(new HexCoordinates(1, 2)); // Target hex
        path[0].To.Facing.ShouldBe(HexDirection.Top); // Maintains facing for backward movement
        path.Last().To.Coordinates.ShouldBe(targetHex.Coordinates);
        path.Last().To.Facing.ShouldBe(HexDirection.Top);
    }

    [Fact]
    public void HandleUnitSelection_RedirectionsToStartHex_WhenUnitSelectedAgain()
    {
        // Arrange
        var startPosition = new HexPosition(new HexCoordinates(1, 1), HexDirection.Top);
        var unit = _battleMapViewModel.Units.First();
        unit.Deploy(startPosition, null);
        var unitHex = _game.BattleMap!.GetHex(unit.Position!.Coordinates)!;
        _sut.HandleHexSelection(unitHex);
        _sut.HandleMovementTypeSelection(MovementType.Walk);
        var targetHex = _game.BattleMap.GetHex(new HexCoordinates(1, 4))!;
        _sut.HandleHexSelection(targetHex);
        _sut.HandleFacingSelection(HexDirection.Top);

        // Act
        _sut.HandleHexSelection(unitHex);

        // Assert
        _battleMapViewModel.DirectionSelectorPosition.ShouldBe(startPosition.Coordinates);
        _battleMapViewModel.IsDirectionSelectorVisible.ShouldBeTrue();
        _battleMapViewModel.MovementPath.ShouldNotBeNull();
    }

    [Fact]
    public void HandleMovementTypeSelection_ForJumping_CalculatesReachableHexes()
    {
        // Arrange
        var position = new HexPosition(new HexCoordinates(1, 2), HexDirection.Bottom);
        _unit1.Deploy(position, null);
        _sut.HandleUnitSelectionFromList(_unit1);

        // Act
        _sut.HandleMovementTypeSelection(MovementType.Jump);

        // Assert
        var reachableHexes = _game.BattleMap!.GetHexes()
            .Count(h => _battleMapViewModel.Highlights.Has<MovementReachableHighlight>(h.Coordinates));
        reachableHexes.ShouldBeGreaterThan(0, "Should highlight reachable hexes");

        // Verify only hexes within jump rangeBracket are highlighted
        foreach (var hex in _game.BattleMap.GetHexes())
        {
            if (_battleMapViewModel.Highlights.Has<MovementReachableHighlight>(hex.Coordinates))
            {
                hex.Coordinates.DistanceTo(position.Coordinates)
                    .ShouldBeLessThanOrEqualTo(_unit1.GetMovementPoints(MovementType.Jump),
                        "Should only highlight hexes within jump rangeBracket");
            }
        }
    }

    [Fact]
    public void HandleTargetHexSelection_ForJumping_ShowsAllDirections()
    {
        // Arrange
        var startPosition = new HexPosition(new HexCoordinates(1, 2), HexDirection.Bottom);
        _unit1.Deploy(startPosition, null);
        _sut.HandleUnitSelectionFromList(_unit1);
        _sut.HandleMovementTypeSelection(MovementType.Jump);

        var targetHex = _game.BattleMap!.GetHex(new HexCoordinates(1, 3))!;

        // Act
        _sut.HandleHexSelection(targetHex);

        // Assert
        _battleMapViewModel.IsDirectionSelectorVisible.ShouldBeTrue("Should show direction selector");
        _battleMapViewModel.DirectionSelectorPosition.ShouldBe(targetHex.Coordinates);
        _battleMapViewModel.AvailableDirections!.ToList().Count.ShouldBe(6, "All directions should be available for jumping");
    }

    [Fact]
    public void HandleMovementTypeSelection_CompletesMovement_WhenStandingStill()
    {
        // Arrange
        var startPosition = new HexPosition(new HexCoordinates(1,2), HexDirection.Bottom);
        _unit1.Deploy(startPosition, null);
        _sut.HandleUnitSelectionFromList(_unit1);

        // Act
        _sut.HandleMovementTypeSelection(MovementType.StandingStill);

        // Assert
        _sut.ActionLabel.ShouldBe(string.Empty); // Movement should be completed
    }

    [Fact]
    public void HandleMovementTypeSelection_IncludesCurrentHex_InReachableHexes()
    {
        // Arrange
        var position = new HexPosition(new HexCoordinates(1, 2), HexDirection.Bottom);
        _unit1.Deploy(position, null);
        _sut.HandleUnitSelectionFromList(_unit1);

        // Act
        _sut.HandleMovementTypeSelection(MovementType.Walk);

        // Assert
        var reachableHexes = _battleMapViewModel.Game!.BattleMap!.GetHexes()
            .Where(h => _battleMapViewModel.Highlights.Has<MovementReachableHighlight>(h.Coordinates))
            .Select(h => h.Coordinates)
            .ToList();
        reachableHexes.ShouldContain(position.Coordinates);
    }

    [Fact]
    public void HandleTargetHexSelection_ShowsDirectionSelector_WhenSelectingCurrentHex()
    {
        // Arrange
        var position = new HexPosition(new HexCoordinates(1, 2), HexDirection.Bottom);
        _unit1.Deploy(position, null);
        _sut.HandleUnitSelectionFromList(_unit1);
        _sut.HandleMovementTypeSelection(MovementType.Walk);
        var currentHex = _battleMapViewModel.Game!.BattleMap!.GetHex(position.Coordinates);

        // Act
        _sut.HandleHexSelection(currentHex!);

        // Assert
        _battleMapViewModel.IsDirectionSelectorVisible.ShouldBeTrue();
        _battleMapViewModel.DirectionSelectorPosition.ShouldBe(position.Coordinates);
    }

    [Fact]
    public void HandleTargetHexSelection_ResetsSelection_WhenClickingOutsideReachableHexes()
    {
        // Arrange
        var unit = _battleMapViewModel.Units.First();
        var startPosition = new HexPosition(new HexCoordinates(1, 2), HexDirection.Top);
        unit.Deploy(startPosition, null);
        var unitHex = _game.BattleMap!.GetHex(unit.Position!.Coordinates)!;
        _sut.HandleHexSelection(unitHex);
        _sut.HandleUnitSelectionFromList(unit);
        _sut.HandleMovementTypeSelection(MovementType.Walk);
        var unreachableHex = _battleMapViewModel.Game!.BattleMap!.GetHex(new HexCoordinates(1, 11)); // Far away hex

        // Act
        _sut.HandleHexSelection(unreachableHex!);

        // Assert
        _battleMapViewModel.SelectedUnit.ShouldBeNull(); // Selection should be reset
        _sut.CurrentMovementStep.ShouldBe(MovementStep.SelectingUnit); // Back to an initial step
        _battleMapViewModel.Game.BattleMap.GetHexes()
            .Any(h => _battleMapViewModel.Highlights.Has<MovementReachableHighlight>(h.Coordinates))
            .ShouldBeFalse(); // No highlighted hexes
    }

    [Fact]
    public void HandleTargetHexSelection_ShouldNotResetSelection_WhenClickingOutsideReachableHexes_ButInPostStandupMovement()
    {
        // Arrange
        var position = new HexPosition(new HexCoordinates(1, 2), HexDirection.Bottom);
        var proneMech = _battleMapViewModel.Units.First() as Mech;
        _pilotingSkillCalculator.GetPsrBreakdown(proneMech!, new PilotingSkillRollContext(PilotingSkillRollType.StandupAttempt))
            .Returns(new PsrBreakdown
            {
                BasePilotingSkill = 4,
                Modifiers = []
            });
        proneMech!.Deploy(position, null);
        proneMech.AssignPilot(_pilot);
        proneMech.SetProne();
        var unitHex = _game.BattleMap!.GetHex(proneMech.Position!.Coordinates)!;
        _sut.HandleHexSelection(unitHex);
        _sut.HandleUnitSelectionFromList(proneMech);

        var walkStandupAction = _sut.GetAvailableActions().First(a => a.Label.StartsWith("Walk"));
        walkStandupAction.OnExecute();
        _sut.HandleFacingSelection(HexDirection.Bottom);
        proneMech.StandUp(HexDirection.Bottom);
        _sut.ResumeMovementAfterStandup(proneMech.Id);
        var unreachableHex = _battleMapViewModel.Game!.BattleMap!.GetHex(new HexCoordinates(1, 11)); // Far away hex

        // Act
        _sut.HandleHexSelection(unreachableHex!);

        // Assert
        _battleMapViewModel.SelectedUnit.ShouldBe(proneMech); // Selection should not be reset
        _battleMapViewModel.Game.BattleMap.GetHexes()
            .Any(h => _battleMapViewModel.Highlights.Has<MovementReachableHighlight>(h.Coordinates))
            .ShouldBeTrue();
    }

    [Fact]
    public void HandleDirectionSelection_ResetsSelection_WhenClickingOutsideReachableHexes()
    {
        // Arrange
        var unit = _battleMapViewModel.Units.First();
        var startPosition = new HexPosition(new HexCoordinates(1, 2), HexDirection.Top);
        unit.Deploy(startPosition, null);
        var unitHex = _game.BattleMap!.GetHex(unit.Position!.Coordinates)!;
        _sut.HandleHexSelection(unitHex);
        _sut.HandleUnitSelectionFromList(unit);
        _sut.HandleMovementTypeSelection(MovementType.Walk);

        // Move to direction selection step by clicking a reachable hex
        var reachableHex = _game.BattleMap!.GetHex(new HexCoordinates(1, 3))!;
        _sut.HandleHexSelection(reachableHex);
        _sut.CurrentMovementStep.ShouldBe(MovementStep.SelectingDirection);

        var unreachableHex = _battleMapViewModel.Game!.BattleMap!.GetHex(new HexCoordinates(1, 11))!; // Far away hex

        // Act
        _sut.HandleHexSelection(unreachableHex);

        // Assert
        _battleMapViewModel.SelectedUnit.ShouldBeNull(); // Selection should be reset
        _sut.CurrentMovementStep.ShouldBe(MovementStep.SelectingUnit); // Back to initial step
        _battleMapViewModel.Game.BattleMap.GetHexes()
            .Any(h => _battleMapViewModel.Highlights.Has<MovementReachableHighlight>(h.Coordinates))
            .ShouldBeFalse(); // No highlighted hexes
    }

    [Fact]
    public void HandleDirectionSelection_ShouldNotResetSelection_WhenClickingOutsideReachableHexes_ButInPostStandupMovement()
    {
        // Arrange
        var position = new HexPosition(new HexCoordinates(1, 2), HexDirection.Bottom);
        var proneMech = _battleMapViewModel.Units.First() as Mech;
        _pilotingSkillCalculator.GetPsrBreakdown(proneMech!, new PilotingSkillRollContext(PilotingSkillRollType.StandupAttempt))
            .Returns(new PsrBreakdown
            {
                BasePilotingSkill = 4,
                Modifiers = []
            });
        proneMech!.Deploy(position, null);
        proneMech.AssignPilot(_pilot);
        proneMech.SetProne();
        var unitHex = _game.BattleMap!.GetHex(proneMech.Position!.Coordinates)!;
        _sut.HandleHexSelection(unitHex);
        _sut.HandleUnitSelectionFromList(proneMech);

        var walkStandupAction = _sut.GetAvailableActions().First(a => a.Label.StartsWith("Walk"));
        walkStandupAction.OnExecute();
        _sut.HandleFacingSelection(HexDirection.Bottom);
        proneMech.StandUp(HexDirection.Bottom);
        _sut.ResumeMovementAfterStandup(proneMech.Id);

        // Move to direction selection step by clicking a reachable hex
        var reachableHex = _game.BattleMap!.GetHex(new HexCoordinates(1, 3))!;
        _sut.HandleHexSelection(reachableHex);
        _sut.CurrentMovementStep.ShouldBe(MovementStep.SelectingDirection);

        var unreachableHex = _battleMapViewModel.Game!.BattleMap!.GetHex(new HexCoordinates(1, 11))!; // Far away hex

        // Act
        _sut.HandleHexSelection(unreachableHex);

        // Assert
        _battleMapViewModel.SelectedUnit.ShouldBe(proneMech); // Selection should NOT be reset
        _battleMapViewModel.Game.BattleMap.GetHexes()
            .Any(h => _battleMapViewModel.Highlights.Has<MovementReachableHighlight>(h.Coordinates))
            .ShouldBeTrue(); // Hexes should still be highlighted
    }

    [Fact]
    public void GetAvailableActions_NoSelectedUnit_ReturnsEmpty()
    {
        // Act
        var actions = _sut.GetAvailableActions();

        // Assert
        actions.ShouldBeEmpty();
    }

    [Theory]
    [InlineData(MovementType.StandingStill)]
    [InlineData(MovementType.Run)]
    [InlineData(MovementType.Walk)]
    [InlineData(MovementType.Jump)]
    public void GetAvailableActions_NotInMovementTypeSelection_ReturnsEmpty(MovementType type)
    {
        // Arrange
        _unit1.Deploy(new HexPosition(new HexCoordinates(1,2),HexDirection.Bottom), null);
        _sut.HandleUnitSelectionFromList(_unit1);
        _sut.HandleMovementTypeSelection(type); // This moves us past movement type selection

        // Act
        var actions = _sut.GetAvailableActions();

        // Assert
        actions.ShouldBeEmpty();
    }

    [Fact]
    public void GetAvailableActions_InMovementTypeSelection_ReturnsMovementOptions()
    {
        // Arrange
        _sut.HandleUnitSelectionFromList(_unit1);

        // Act
        var actions = _sut.GetAvailableActions().ToList();

        // Assert
        actions.Count.ShouldBe(4); // Stand Still, Walk, Run, Jump (since the unit has jump jets)
        actions[0].Label.ShouldBe("Stand Still");
        actions[1].Label.ShouldBe($"Walk | MP: {_unit1.GetMovementPoints(MovementType.Walk)}");
        actions[2].Label.ShouldBe($"Run | MP: {_unit1.GetMovementPoints(MovementType.Run)}");
        actions[3].Label.ShouldBe($"Jump | MP: {_unit1.GetMovementPoints(MovementType.Jump)}");
    }

    [Fact]
    public void GetAvailableActions_ShouldNotReturnRunOption_WhenMechCannotRun()
    {
        // Arrange
        _sut.HandleUnitSelectionFromList(_unit1);
        var leg = _unit1.Parts[PartLocation.LeftLeg];
        leg.ApplyDamage(20, HitDirection.Front); // Destroy the leg

        // Act
        var actions = _sut.GetAvailableActions().ToList();

        // Assert
        actions.Count.ShouldBe(3); // Stand Still, Walk, Jump (since the unit has jump jets)
        actions[0].Label.ShouldBe("Stand Still");
        actions[1].Label.ShouldBe($"Walk | MP: {_unit1.GetMovementPoints(MovementType.Walk)}");
        actions[2].Label.ShouldBe($"Jump | MP: {_unit1.GetMovementPoints(MovementType.Jump)}");
    }

    [Fact]
    public void GetAvailableActions_ShouldReturnStillOnly_InMovementTypeSelection_WhenUnitIsImmobile()
    {
        // Arrange
        _sut.HandleUnitSelectionFromList(_unit1);
        var shutdownData = new ShutdownData { Reason = ShutdownReason.Voluntary, Turn = 1 };
        _unit1.Shutdown(shutdownData);

        // Act
        var actions = _sut.GetAvailableActions().ToList();

        // Assert
        actions.Count.ShouldBe(1); // Stand Still only
        actions[0].Label.ShouldBe("Stand Still");
    }

    [Fact]
    public void GetAvailableActions_NoJumpJets_DoesNotShowJumpOption()
    {
        // Arrange
        var unitData = MechFactoryTests.CreateDummyMechData();
        var unitWithoutJumpJets = new MechFactory(
                _rulesProvider,
                _componentProvider,
                _localizationService)
            .Create(unitData);
        _sut.HandleUnitSelectionFromList(unitWithoutJumpJets);
        unitWithoutJumpJets.AssignPilot(_pilot);

        // Act
        var actions = _sut.GetAvailableActions().ToList();

        // Assert
        actions.Count.ShouldBe(3); // Stand Still, Walk, Run
        actions.ShouldNotContain(a => a.Label.StartsWith("Jump"));
    }


    [Fact]
    public void GetAvailableActions_ProneMech_ShowsBothStandupAndChangeFacingActions()
    {
        // Arrange
        var proneMech = _unit1 as Mech;
        _pilotingSkillCalculator.GetPsrBreakdown(proneMech!, new PilotingSkillRollContext(PilotingSkillRollType.StandupAttempt))
            .Returns(new PsrBreakdown
            {
                BasePilotingSkill = 4,
                Modifiers = []
            });
        proneMech!.SetProne();
        _sut.HandleUnitSelectionFromList(proneMech);

        // Act
        var actions = _sut.GetAvailableActions().ToList();

        // Assert
        actions.Count.ShouldBe(4, "Prone mech should have 2 standup actions, change facing, and stay prone actions");

        var standupWalkAction = actions.FirstOrDefault(a => a.Label.Contains("Walk"));
        standupWalkAction.ShouldNotBeNull("Should have standup action for walk");
        standupWalkAction.Label.ShouldBe("Walk | MP: 8 (92%)");

        var standupRunAction = actions.FirstOrDefault(a => a.Label.Contains("Run"));
        standupRunAction.ShouldNotBeNull("Should have standup action for walk");
        standupRunAction.Label.ShouldBe("Run | MP: 12 (92%)");

        var changeFacingAction = actions.FirstOrDefault(a => a.Label.Contains("Change Facing"));
        changeFacingAction.ShouldNotBeNull("Should have change facing action");
        changeFacingAction.Label.ShouldBe("Change Facing | MP: 8", "Should show available MP in localized format");

        var stayProneAction = actions.FirstOrDefault(a => a.Label.Contains("Stay Prone"));
        stayProneAction.ShouldNotBeNull("Should have stay prone action");
        stayProneAction.Label.ShouldBe("Stay Prone");
    }

    [Fact]
    public void GetAvailableActions_ForProneMech_ShouldReturnStillOnly_WhenUnitIsImmobile()
    {
        // Arrange
        _sut.HandleUnitSelectionFromList(_unit1);
        var shutdownData = new ShutdownData { Reason = ShutdownReason.Voluntary, Turn = 1 };
        var proneMech = _unit1 as Mech;
        proneMech!.SetProne();
        proneMech.Shutdown(shutdownData);

        // Act
        var actions = _sut.GetAvailableActions().ToList();

        // Assert
        actions.Count.ShouldBe(1); // Stand Still only
        actions[0].Label.ShouldBe("Stay Prone");
    }

    [Fact]
    public void GetAvailableActions_ShouldContainAttemptStandupWithoutMovementAction_WhenMechIsProne_AndHasMinimumMovement()
    {
        // Arrange
        var proneMech = _unit1 as Mech;
        _pilotingSkillCalculator.GetPsrBreakdown(proneMech!, new PilotingSkillRollContext(PilotingSkillRollType.StandupAttempt))
            .Returns(new PsrBreakdown
            {
                BasePilotingSkill = 4,
                Modifiers = []
            });
        proneMech!.SetProne();
        var leg = proneMech.Parts[PartLocation.LeftLeg];
        leg.ApplyDamage(20, HitDirection.Front); // Destroy the leg
        _sut.HandleUnitSelectionFromList(proneMech);

        // Act
        var actions = _sut.GetAvailableActions().ToList();

        // Assert
        actions.Count.ShouldBe(3, "Prone mech with minimum movement should have 1 standup action, stay prone action and change facing action");
        var standupAction = actions.FirstOrDefault(a => a.Label.Contains("Attempt Standup"));
        standupAction.ShouldNotBeNull("Should have standup action");
    }

    [Fact]
    public void GetAvailableActions_ProneMech_CannotStandup_StillHasStayProneAction()
    {
        // Arrange
        _pilotingSkillCalculator.GetPsrBreakdown(Arg.Any<Mech>(), new PilotingSkillRollContext(PilotingSkillRollType.StandupAttempt))
            .Returns(new PsrBreakdown
            {
                BasePilotingSkill = 4,
                Modifiers = []
            });
        // Set up a prone Mech that cannot stand up
        var proneMech = _unit1 as Mech;
        proneMech!.SetProne();
        proneMech.Shutdown(new ShutdownData { Reason = ShutdownReason.Voluntary, Turn = 1 }); // shutdown cannot stand up
        _sut.HandleUnitSelectionFromList(proneMech);

        // Act
        var actions = _sut.GetAvailableActions().ToList();

        // Assert
        actions.Count.ShouldBe(1, "Prone mech that cannot stand up should still have stay prone action");
        var stayProneAction = actions.FirstOrDefault(a => a.Label.Contains("Stay Prone"));
        stayProneAction.ShouldNotBeNull("Should have stay prone action even when cannot stand up");
    }

    [Theory]
    [InlineData("Run")]
    [InlineData("Walk")]
    public void GetAvailableActions_ExecutingAction_UpdatesState(string startWithLabel)
    {
        // Arrange
        _unit1.Deploy(new HexPosition(new HexCoordinates(1,2),HexDirection.Bottom), null);
        _sut.HandleUnitSelectionFromList(_unit1);
        var actions = _sut.GetAvailableActions().ToList();
        var walkAction = actions.First(a => a.Label.StartsWith(startWithLabel));

        // Act
        walkAction.OnExecute();

        // Assert
        _sut.CurrentMovementStep.ShouldBe(MovementStep.SelectingTargetHex);
    }

    [Fact]
    public void GetAvailableActions_ExecutingStandingAction_CompletesState()
    {
        // Arrange
        _unit1.Deploy(new HexPosition(new HexCoordinates(1,2),HexDirection.Bottom), null);
        _sut.HandleUnitSelectionFromList(_unit1);
        var actions = _sut.GetAvailableActions().ToList();
        var walkAction = actions.First(a => a.Label.StartsWith("Stand"));

        // Act
        walkAction.OnExecute();

        // Assert
        _sut.CurrentMovementStep.ShouldBe(MovementStep.Completed);
    }

    [Fact]
    public void HandleFacingSelection_TransitionsToConfirmMovement_AfterSelectingDirection()
    {
        // Arrange
        SetPhase(PhaseNames.Movement);
        SetActivePlayer();
        var position = new HexPosition(new HexCoordinates(1, 1), HexDirection.Bottom);
        var unit = _battleMapViewModel.Units.First();
        unit.Deploy(position, null);
        _sut.HandleUnitSelectionFromList(unit);
        _sut.HandleMovementTypeSelection(MovementType.Walk);

        var targetHex = _game.BattleMap!.GetHex(new HexCoordinates(1, 2))!;
        _sut.HandleHexSelection(targetHex);

        // Act
        _sut.HandleFacingSelection(HexDirection.Top);

        // Assert
        _battleMapViewModel.MovementPath.ShouldNotBeNull();
        _sut.ActionLabel.ShouldBe("Confirm or select next hex");
    }

    [Fact]
    public void HandleHexSelection_ContinuesPathBuilding_WhenInConfirmMovementStep_AndMovementPointsRemain()
    {
        // Arrange
        SetPhase(PhaseNames.Movement);
        SetActivePlayer();
        var position = new HexPosition(new HexCoordinates(1, 1), HexDirection.Bottom);
        var unit = _battleMapViewModel.Units.First();
        unit.Deploy(position, null);
        _sut.HandleUnitSelectionFromList(unit);
        _sut.HandleMovementTypeSelection(MovementType.Walk);

        var firstTargetHex = _game.BattleMap!.GetHex(new HexCoordinates(1, 2))!;
        _sut.HandleHexSelection(firstTargetHex);

        // First direction selection transitions to ConfirmMovement
        _sut.HandleFacingSelection(HexDirection.Top);
        _sut.CurrentMovementStep.ShouldBe(MovementStep.ConfirmMovement);

        var pathAfterFirstLeg = _battleMapViewModel.MovementPath;
        pathAfterFirstLeg.ShouldNotBeNull();
        pathAfterFirstLeg.Last().To.Coordinates.ShouldBe(firstTargetHex.Coordinates);

        // Act - click another reachable hex while in the confirmation step
        var nextTargetHex = _game.BattleMap!.GetHex(new HexCoordinates(1, 3))!;
        _sut.HandleHexSelection(nextTargetHex);

        // Assert
        _sut.ActionLabel.ShouldBe("Select facing direction");
        _battleMapViewModel.IsDirectionSelectorVisible.ShouldBeTrue();
        _battleMapViewModel.DirectionSelectorPosition.ShouldBe(nextTargetHex.Coordinates);
        _battleMapViewModel.AvailableDirections.ShouldNotBeEmpty();
        _battleMapViewModel.MovementPath.ShouldBe(pathAfterFirstLeg);
    }

    [Fact]
    public void HandleFacingSelection_CompletesMovement_WhenInConfirmMovementStep()
    {
        // Arrange
        SetPhase(PhaseNames.Movement);
        SetActivePlayer();
        var position = new HexPosition(new HexCoordinates(1, 1), HexDirection.Bottom);
        var unit = _battleMapViewModel.Units.First();
        unit.Deploy(position, null);
        _sut.HandleUnitSelectionFromList(unit);
        _sut.HandleMovementTypeSelection(MovementType.Walk);

        var targetHex = _game.BattleMap!.GetHex(new HexCoordinates(1, 2))!;
        _sut.HandleHexSelection(targetHex);

        // First selection transitions to ConfirmMovement
        _sut.HandleFacingSelection(HexDirection.Top);

        // Act - Second selection confirms the movement
        _sut.HandleFacingSelection(HexDirection.Top);

        // Assert
        _battleMapViewModel.IsDirectionSelectorVisible.ShouldBeFalse();
        _sut.ActionLabel.ShouldBeEmpty();
        _sut.IsActionRequired.ShouldBeFalse();
        foreach (var hex in _battleMapViewModel.Game!.BattleMap!.GetHexes())
        {
            _battleMapViewModel.Highlights.Has<MovementReachableHighlight>(hex.Coordinates).ShouldBeFalse();
        }
    }

    [Fact]
    public void ExecutePlayerAction_CompletesMovement_WhenInConfirmMovementStep()
    {
        // Arrange
        SetPhase(PhaseNames.Movement);
        SetActivePlayer();
        var position = new HexPosition(new HexCoordinates(1, 1), HexDirection.Bottom);
        var unit = _battleMapViewModel.Units.First();
        unit.Deploy(position, null);
        _sut.HandleUnitSelectionFromList(unit);
        _sut.HandleMovementTypeSelection(MovementType.Walk);

        var targetHex = _game.BattleMap!.GetHex(new HexCoordinates(1, 2))!;
        _sut.HandleHexSelection(targetHex);
        _sut.CanExecutePlayerAction.ShouldBeFalse();

        // First selection transitions to ConfirmMovement
        _sut.HandleFacingSelection(HexDirection.Top);
        _sut.CanExecutePlayerAction.ShouldBeTrue();
        _sut.PlayerActionLabel.ShouldBe("Move Unit");
        _sut.ExecutePlayerAction();

        // Assert
        _battleMapViewModel.IsDirectionSelectorVisible.ShouldBeFalse();
    }

    [Fact]
    public void CancelAction_ResetsSelection_WhenInConfirmMovementStep()
    {
        // Arrange
        SetPhase(PhaseNames.Movement);
        SetActivePlayer();
        var unit = _battleMapViewModel.Units.First();
        unit.Deploy(new HexPosition(new HexCoordinates(1, 1), HexDirection.Bottom), null);
        _sut.HandleUnitSelectionFromList(unit);
        _sut.HandleMovementTypeSelection(MovementType.Walk);
        _sut.HandleHexSelection(_game.BattleMap!.GetHex(new HexCoordinates(1, 2))!);
        _sut.HandleFacingSelection(HexDirection.Top);
        _sut.CurrentMovementStep.ShouldBe(MovementStep.ConfirmMovement);
        _sut.CanCancelAction.ShouldBeTrue();

        // Act
        _sut.CancelAction();

        // Assert
        _sut.CurrentMovementStep.ShouldBe(MovementStep.SelectingUnit);
        _battleMapViewModel.SelectedUnit.ShouldBeNull();
        _game.DidNotReceive().MoveUnit(Arg.Any<MoveUnitCommand>());
    }

    [Fact]
    public void CancelAction_ClosesDeclaration_WhenInConfirmMovementAttackStep()
    {
        // Arrange
        var targetPosition = DeployChargePair();
        _game.PhysicalAttackCalculator.Returns(new PhysicalAttackCalculator(_rulesProvider));
        SelectAttackerAndMovementType(MovementType.Walk);
        _sut.HandleHexSelection(new Hex(targetPosition.Coordinates));
        _sut.CurrentMovementStep.ShouldBe(MovementStep.ConfirmMovementAttack);
        _sut.CanCancelAction.ShouldBeTrue();

        // Act
        _sut.CancelAction();

        // Assert - the declaration is dropped and the attacker keeps its partial move context.
        _sut.IsDeclarationOpen.ShouldBeFalse();
        _sut.CurrentMovementStep.ShouldBe(MovementStep.SelectingTargetHex);
        _sut.Session.SelectedUnit.ShouldBe(_unit1);
        _game.DidNotReceive().MoveUnit(Arg.Any<MoveUnitCommand>());
    }

    [Fact]
    public void CancelAction_ClearsUnsubmittedPostStandupPath_ButKeepsLockedUnitAndMovementType()
    {
        // Arrange
        SetPhase(PhaseNames.Movement);
        SetActivePlayer();
        var proneMech = _battleMapViewModel.Units.First() as Mech;
        _pilotingSkillCalculator.GetPsrBreakdown(proneMech!, new PilotingSkillRollContext(PilotingSkillRollType.StandupAttempt))
            .Returns(new PsrBreakdown { BasePilotingSkill = 4, Modifiers = [] });
        proneMech!.Deploy(new HexPosition(new HexCoordinates(1, 1), HexDirection.Bottom), null);
        proneMech.AssignPilot(_pilot);
        proneMech.SetProne();

        _sut.HandleUnitSelectionFromList(proneMech);
        _sut.GetAvailableActions().First(a => a.Label.StartsWith("Walk")).OnExecute();
        _sut.HandleFacingSelection(HexDirection.Bottom);
        proneMech.StandUp(HexDirection.Bottom);
        _sut.ResumeMovementAfterStandup(proneMech.Id);
        _sut.HandleHexSelection(_game.BattleMap!.GetHex(new HexCoordinates(1, 2))!);
        _sut.HandleFacingSelection(HexDirection.Top);
        _sut.CurrentMovementStep.ShouldBe(MovementStep.ConfirmMovement);
        _sut.CanCancelAction.ShouldBeTrue();

        // Act
        _sut.CancelAction();

        // Assert - the committed standup keeps the unit and movement type, only the unsubmitted
        // path is discarded.
        _sut.CurrentMovementStep.ShouldBe(MovementStep.SelectingTargetHex);
        _sut.Session.SelectedUnit.ShouldBe(proneMech);
        _sut.Session.IsPostStandupMovement.ShouldBeTrue();
        _sut.Session.SelectedPath!.MovementType.ShouldBe(MovementType.Walk);
        _sut.Session.SelectedPath!.TotalCost.ShouldBe(0);
        _game.DidNotReceive().MoveUnit(Arg.Any<MoveUnitCommand>());
    }

    [Fact]
    public void CancelAction_DoesNothing_WhilePresentationIsCatchingUp()
    {
        // Arrange
        SetPhase(PhaseNames.Movement);
        SetActivePlayer();
        var unit = _battleMapViewModel.Units.First();
        unit.Deploy(new HexPosition(new HexCoordinates(1, 1), HexDirection.Bottom), null);
        _sut.HandleUnitSelectionFromList(unit);
        _sut.HandleMovementTypeSelection(MovementType.Walk);
        _sut.HandleHexSelection(_game.BattleMap!.GetHex(new HexCoordinates(1, 2))!);
        _sut.HandleFacingSelection(HexDirection.Top);
        _sut.CurrentMovementStep.ShouldBe(MovementStep.ConfirmMovement);

        BeginCatchingUp();

        // Act
        _sut.CancelAction();

        // Assert
        _sut.CurrentMovementStep.ShouldBe(MovementStep.ConfirmMovement);
        _sut.CanCancelAction.ShouldBeFalse();

        EndCatchingUp();
    }

    [Fact]
    public void CancelAction_DoesNothing_WhenTheActivePlayerCannotAct()
    {
        // Arrange
        SetPhase(PhaseNames.Movement);
        SetActivePlayer();
        var unit = _battleMapViewModel.Units.First();
        unit.Deploy(new HexPosition(new HexCoordinates(1, 1), HexDirection.Bottom), null);
        _sut.HandleUnitSelectionFromList(unit);
        _sut.HandleMovementTypeSelection(MovementType.Walk);
        _sut.HandleHexSelection(_game.BattleMap!.GetHex(new HexCoordinates(1, 2))!);
        _sut.HandleFacingSelection(HexDirection.Top);
        _game.CanActivePlayerAct.Returns(false);

        // Act
        _sut.CancelAction();

        // Assert
        _sut.CurrentMovementStep.ShouldBe(MovementStep.ConfirmMovement);
        _sut.CanCancelAction.ShouldBeFalse();
    }

    [Fact]
    public void CanExecutePlayerAction_IsFalse_WhenTheActivePlayerCannotAct()
    {
        // Arrange
        SetPhase(PhaseNames.Movement);
        SetActivePlayer();
        var unit = _battleMapViewModel.Units.First();
        unit.Deploy(new HexPosition(new HexCoordinates(1, 1), HexDirection.Bottom), null);
        _sut.HandleUnitSelectionFromList(unit);
        _sut.HandleMovementTypeSelection(MovementType.Walk);
        _sut.HandleHexSelection(_game.BattleMap!.GetHex(new HexCoordinates(1, 2))!);
        _sut.HandleFacingSelection(HexDirection.Top);
        _sut.CanExecutePlayerAction.ShouldBeTrue();

        _game.CanActivePlayerAct.Returns(false);

        // Assert
        _sut.CanExecutePlayerAction.ShouldBeFalse();
        _sut.CanCancelAction.ShouldBeFalse();
    }

    [Fact]
    public void ExecutePlayerAction_DoesNotSubmit_WhenTheActivePlayerCannotAct()
    {
        // Arrange
        SetPhase(PhaseNames.Movement);
        SetActivePlayer();
        var unit = _battleMapViewModel.Units.First();
        unit.Deploy(new HexPosition(new HexCoordinates(1, 1), HexDirection.Bottom), null);
        _sut.HandleUnitSelectionFromList(unit);
        _sut.HandleMovementTypeSelection(MovementType.Walk);
        _sut.HandleHexSelection(_game.BattleMap!.GetHex(new HexCoordinates(1, 2))!);
        _sut.HandleFacingSelection(HexDirection.Top);
        _game.CanActivePlayerAct.Returns(false);

        // Act
        _sut.ExecutePlayerAction();

        // Assert
        _game.DidNotReceive().MoveUnit(Arg.Any<MoveUnitCommand>());
        _sut.CurrentMovementStep.ShouldBe(MovementStep.ConfirmMovement);
    }

    [Fact]
    public void ConfirmMovement_SendsStandingStillCommand_WhenWalkSelectedButCurrentPositionTargeted()
    {
        // Arrange
        SetPhase(PhaseNames.Movement);
        SetActivePlayer();
        var position = new HexPosition(new HexCoordinates(1, 1), HexDirection.Bottom);
        var unit = _battleMapViewModel.Units.First();
        unit.Deploy(position, null);
        _sut.HandleUnitSelectionFromList(unit);
        _sut.HandleMovementTypeSelection(MovementType.Walk);

        // Act - Select the current hex as a target (same coordinates and direction)
        var currentHex = _game.BattleMap!.GetHex(position.Coordinates)!;
        _sut.HandleHexSelection(currentHex);

        // The direction selector should show with the current direction
        _battleMapViewModel.IsDirectionSelectorVisible.ShouldBeTrue();

        // Select the same direction (confirming movement to the same position)
        _sut.HandleFacingSelection(position.Facing);

        // Confirm the movement
        _sut.ExecutePlayerAction();

        // Assert - Should send a Standing Still command, not a Walk command
        _game.Received().MoveUnit(Arg.Is<MoveUnitCommand>(cmd =>
            cmd.MovementType == MovementType.StandingStill &&
            cmd.MovementPath.Count == 1 &&
            cmd.MovementPath[0].From.Coordinates.Q == position.Coordinates.Q &&
            cmd.MovementPath[0].From.Coordinates.R == position.Coordinates.R &&
            cmd.MovementPath[0].To.Coordinates.Q == position.Coordinates.Q &&
            cmd.MovementPath[0].To.Coordinates.R == position.Coordinates.R));
    }

    [Fact]
    public void PlayerActionLabel_ReturnsEmptyString_WhenNotInConfirmMovementStep()
    {
        // Arrange
        _sut.HandleUnitSelectionFromList(_unit1);

        // Act
        var result = _sut.PlayerActionLabel;

        // Assert
        result.ShouldBe(string.Empty);
    }

    [Fact]
    public void ActionLabel_ShouldBeSelectDirection_WhenInSelectingStandingUpDirectionStep()
    {
        // Arrange
        var position = new HexPosition(new HexCoordinates(1, 1), HexDirection.Bottom);
        var unit = _battleMapViewModel.Units.First() as Mech;
        unit!.Deploy(position, null);
        unit.AssignPilot(_pilot);
        unit.SetProne();
        _pilotingSkillCalculator.GetPsrBreakdown(unit, new PilotingSkillRollContext(PilotingSkillRollType.StandupAttempt))
            .Returns(new PsrBreakdown
            {
                BasePilotingSkill = 4,
                Modifiers = []
            });
        _sut.HandleUnitSelectionFromList(unit);
        _sut.GetAvailableActions().First(a => a.Label.Contains("Walk")).OnExecute();

        // Act
        var result = _sut.ActionLabel;

        // Assert
        result.ShouldBe("Select facing direction");
    }

    [Fact]
    public void HandleStandupAttempt_ShowsDirectionSelector()
    {
        // Arrange
        SetPhase(PhaseNames.Movement);
        SetActivePlayer();

        // Set up a prone Mech
        var proneMech = _unit1 as Mech;
        _pilotingSkillCalculator.GetPsrBreakdown(proneMech!, new PilotingSkillRollContext(PilotingSkillRollType.StandupAttempt))
            .Returns(new PsrBreakdown
            {
                BasePilotingSkill = 4,
                Modifiers = []
            });
        proneMech!.Deploy(new HexPosition(1,1,HexDirection.Bottom), null);
        proneMech.SetProne();
        _sut.HandleUnitSelectionFromList(proneMech);
        var standupAction = _sut.GetAvailableActions().First(a=> a.Label.Contains("Walk"));

        // Act
        standupAction.OnExecute();

        // Assert
        _battleMapViewModel.IsDirectionSelectorVisible.ShouldBeTrue();
    }

    [Fact]
    public void HandleStandupAttempt_ShouldNotSendTryStandupCommand_WhenNoActivePlayer()
    {
        // Arrange
        SetPhase(PhaseNames.Movement);
        SetActivePlayer();

        // Set up a prone Mech
        var proneMech = _unit1 as Mech;
        _pilotingSkillCalculator.GetPsrBreakdown(proneMech!, new PilotingSkillRollContext(PilotingSkillRollType.StandupAttempt))
            .Returns(new PsrBreakdown
            {
                BasePilotingSkill = 4,
                Modifiers = []
            });
        proneMech!.SetProne();
        _sut.HandleUnitSelectionFromList(proneMech);
        var standupAction = _sut.GetAvailableActions().First();
        SetPhase(PhaseNames.Start); //no active player in that phase

        // Act
        standupAction.OnExecute();

        // Assert
        _game.DidNotReceive().TryStandupUnit(Arg.Any<TryStandupCommand>());
    }

    [Fact]
    public void GetAvailableActions_MechJustStoodUp_ExcludesJumpAction()
    {
        // Arrange
        var unitData = MechFactoryTests.CreateDummyMechData() with
        {
            Equipment =
            [
                new ComponentData
                {
                    Type = MakaMekComponent.LRM5,
                    Assignments = [new LocationSlotAssignment(PartLocation.LeftTorso, 1, 1)]
                },
                new ComponentData
                {
                    Type = MakaMekComponent.MediumLaser,
                    Assignments = [new LocationSlotAssignment(PartLocation.RightTorso, 1, 1)]
                }
            ]
        };

        var mechThatStoodUp = new MechFactory(
                _rulesProvider,
                _componentProvider,
                _localizationService)
            .Create(unitData);
        mechThatStoodUp.AssignPilot(_pilot);

        // Simulate the mech having just stood up
        mechThatStoodUp.SetProne();
        mechThatStoodUp.RegisterStandupAttempt();
        mechThatStoodUp.StandUp(HexDirection.Bottom);

        _sut.HandleUnitSelectionFromList(mechThatStoodUp);

        // Act
        var actions = _sut.GetAvailableActions().ToList();

        // Assert
        actions.Count.ShouldBe(3); // Stand Still, Walk, Run (no Jump due to standing up)
        var jumpAction = actions.FirstOrDefault(a => a.Label.StartsWith("Jump"));
        jumpAction.ShouldBeNull("Jump action should not be included when mech just stood up");
    }

    [Fact]
    public void GetAvailableActions_WhenJumpWithDamagedGyro_ShouldIncludeProbability()
    {
        // Arrange
        var mech = _unit1 as Mech;

        // Damage the gyro to require PSR
        var gyro = mech!.GetAllComponents<Gyro>().First();
        gyro.Hit();

        _sut.HandleUnitSelectionFromList(mech);

        // Mock PSR breakdown for damaged gyro jump
        var psrBreakdown = new PsrBreakdown
        {
            BasePilotingSkill = 4,
            Modifiers = []
        };

        _pilotingSkillCalculator
            .GetPsrBreakdown(mech, new PilotingSkillRollContext(PilotingSkillRollType.JumpWithDamage))
            .Returns(psrBreakdown);

        // Act
        var actions = _sut.GetAvailableActions().ToList();

        // Assert
        var jumpAction = actions.FirstOrDefault(a => a.Label.Contains("Jump"));
        jumpAction.ShouldNotBeNull();
        jumpAction.Label.ShouldContain("("); // Should contain probability percentage
        jumpAction.Label.ShouldContain("%)"); // Should contain a percentage symbol

    }

    [Fact]
    public void GetAvailableActions_ProneMech_StayProneAction_CompletesMovement()
    {
        // Arrange
        _unit1.Deploy(new HexPosition(1,1,HexDirection.Bottom), null);
        var proneMech = _unit1 as Mech;
        _pilotingSkillCalculator.GetPsrBreakdown(proneMech!, new PilotingSkillRollContext(PilotingSkillRollType.StandupAttempt))
            .Returns(new PsrBreakdown
            {
                BasePilotingSkill = 4,
                Modifiers = []
            });
        proneMech!.SetProne();
        _sut.HandleUnitSelectionFromList(proneMech);

        var actions = _sut.GetAvailableActions().ToList();
        var stayProneAction = actions.FirstOrDefault(a => a.Label.Contains("Stay Prone"));
        stayProneAction.ShouldNotBeNull();

        // Act
        stayProneAction.OnExecute();

        // Assert
        _sut.CurrentMovementStep.ShouldBe(MovementStep.Completed, "Stay prone should complete movement like standing still");
    }

    [Fact]
    public void HandleProneFacingChange_ShowsDirectionSelector_WithValidDirections()
    {
        // Arrange
        SetPhase(PhaseNames.Movement);
        SetActivePlayer();
        var proneMech = _unit1 as Mech;

        // Set up piloting skill calculator mock
        _pilotingSkillCalculator.GetPsrBreakdown(proneMech!, new PilotingSkillRollContext(PilotingSkillRollType.StandupAttempt))
            .Returns(new PsrBreakdown
            {
                BasePilotingSkill = 4,
                Modifiers = []
            });

        var position = new HexPosition(new HexCoordinates(1, 1), HexDirection.Bottom);
        proneMech!.Deploy(position, null);
        proneMech.SetProne();
        _sut.HandleUnitSelectionFromList(proneMech);

        var actions = _sut.GetAvailableActions().ToList();
        var changeFacingAction = actions.FirstOrDefault(a => a.Label.Contains("Change Facing"));
        changeFacingAction.ShouldNotBeNull();

        // Act
        changeFacingAction.OnExecute();

        // Assert
        _battleMapViewModel.IsDirectionSelectorVisible.ShouldBeTrue("Direction selector should be visible");
        _battleMapViewModel.DirectionSelectorPosition.ShouldBe(position.Coordinates, "Direction selector should be at mech position");
        _battleMapViewModel.AvailableDirections.ShouldNotBeNull("Available directions should not be null");

        var availableDirections = _battleMapViewModel.AvailableDirections.ToList();
        availableDirections.ShouldNotBeEmpty("Should have available directions");

        // Should not include the current facing direction
        availableDirections.ShouldNotContain(HexDirection.Bottom, "Should not include current facing direction");

        // With 4 MP, should be able to rotate up to 3 hexsides in either direction
        // This means we can reach: Top (3 steps), TopRight (2 steps), BottomRight (1 step),
        // BottomLeft (1 step), TopLeft (2 steps) - all except Bottom (current facing)
        availableDirections.Count.ShouldBe(5, "Should have 5 available directions (all except current facing)");

        _sut.ActionLabel.ShouldBe("Select facing direction", "Should transition to direction selection step");
    }

    [Fact]
    public void ResumeMovementAfterStandup_ShouldHighlightReachableHexes_WhenMechStoodUp()
    {
        // Arrange
        var position = new HexPosition(new HexCoordinates(1, 2), HexDirection.Bottom);
        _unit1.Deploy(position, null);
        var proneMech = _unit1 as Mech;
        _pilotingSkillCalculator.GetPsrBreakdown(proneMech!, new PilotingSkillRollContext(PilotingSkillRollType.StandupAttempt))
            .Returns(new PsrBreakdown
            {
                BasePilotingSkill = 4,
                Modifiers = []
            });
        proneMech!.SetProne();
        _sut.HandleUnitSelectionFromList(proneMech);

        var walkStandupAction = _sut.GetAvailableActions().First(a => a.Label.StartsWith("Walk"));
        walkStandupAction.OnExecute();
        proneMech.StandUp(HexDirection.Bottom);

        // Act
        _sut.ResumeMovementAfterStandup(proneMech.Id);

        // Assert
        var reachableHexes = _battleMapViewModel.Game!.BattleMap!.GetHexes()
            .Where(h => _battleMapViewModel.Highlights.Has<MovementReachableHighlight>(h.Coordinates))
            .ToList();
        reachableHexes.ShouldNotBeEmpty();
    }

    [Fact]
    public void ResumeMovementAfterStandup_ShouldNotHighlightReachableHexes_WhenMechIsProne()
    {
        // Arrange
        var position = new HexPosition(new HexCoordinates(1, 2), HexDirection.Bottom);
        _unit1.Deploy(position, null);
        var proneMech = _unit1 as Mech;
        _pilotingSkillCalculator.GetPsrBreakdown(proneMech!, new PilotingSkillRollContext(PilotingSkillRollType.StandupAttempt))
            .Returns(new PsrBreakdown
            {
                BasePilotingSkill = 4,
                Modifiers = []
            });
        proneMech!.SetProne();
        _sut.HandleUnitSelectionFromList(proneMech);

        var walkStandupAction = _sut.GetAvailableActions().First(a => a.Label.StartsWith("Walk"));
        walkStandupAction.OnExecute();

        // Act
        _sut.ResumeMovementAfterStandup(proneMech.Id);

        // Assert
        var reachableHexes = _battleMapViewModel.Game!.BattleMap!.GetHexes()
            .Where(h => _battleMapViewModel.Highlights.Has<MovementReachableHighlight>(h.Coordinates))
            .ToList();
        reachableHexes.ShouldBeEmpty();
    }

    [Fact]
    public void ResumeMovementAfterStandup_ShouldNotHighlightReachableHexes_WhenMechHasNoMp()
    {
        // Arrange
        var position = new HexPosition(new HexCoordinates(1, 2), HexDirection.Bottom);
        _unit1.Deploy(position, null);
        var proneMech = _unit1 as Mech;
        _pilotingSkillCalculator.GetPsrBreakdown(proneMech!, new PilotingSkillRollContext(PilotingSkillRollType.StandupAttempt))
            .Returns(new PsrBreakdown
            {
                BasePilotingSkill = 4,
                Modifiers = []
            });
        var leg = proneMech!.Parts[PartLocation.LeftLeg];
        proneMech.SetProne();
        _sut.HandleUnitSelectionFromList(proneMech);

        var walkStandupAction = _sut.GetAvailableActions().First(a => a.Label.StartsWith("Walk"));
        walkStandupAction.OnExecute();
        proneMech.StandUp(HexDirection.Bottom);
        leg.ApplyDamage(100, HitDirection.Front); // Destroy the leg
        proneMech.RegisterStandupAttempt(MovementType.Walk);

        // Act
        _sut.ResumeMovementAfterStandup(proneMech.Id);

        // Assert
        var reachableHexes = _battleMapViewModel.Game!.BattleMap!.GetHexes()
            .Where(h => _battleMapViewModel.Highlights.Has<MovementReachableHighlight>(h.Coordinates))
            .ToList();
        reachableHexes.ShouldBeEmpty();
    }

    [Fact]
    public void HandleHexSelection_DoesNotDeselectUnit_WhenClickingSameUnitHexAfterUnitSelection()
    {
        // Arrange
        SetPhase(PhaseNames.Movement);
        SetActivePlayer();
        var unit = _battleMapViewModel.Units.First();
        var position = new HexPosition(new HexCoordinates(1, 1), HexDirection.Bottom);
        unit.Deploy(position, null);
        _sut.HandleUnitSelectionFromList(unit);
        _sut.CurrentMovementStep.ShouldBe(MovementStep.SelectingMovementType);

        // Act - click the same unit's hex while not in SelectingUnit step
        _sut.HandleHexSelection(new Hex(position.Coordinates));

        // Assert - unit remains selected; hex click was delegated to the step (no-op in SelectingMovementType)
        _battleMapViewModel.SelectedUnit.ShouldBe(unit);
        _sut.CurrentMovementStep.ShouldBe(MovementStep.SelectingMovementType);
    }

    [Fact]
    public void HandleHexSelection_DeselectsUnit_WhenClickingSameUnitHexInSelectingUnitStep()
    { 
        // Arrange
        SetPhase(PhaseNames.Movement);
        SetActivePlayer();
        var unit = _battleMapViewModel.Units.First();
        var position = new HexPosition(new HexCoordinates(1, 1), HexDirection.Bottom);
        unit.Deploy(position, null);

        // Set _selectedUnit directly via reflection to simulate being in SelectingUnit
        // with a unit already selected — a state not reachable through the public setter
        _sut.Session.SelectedUnit = unit;

        var unitHex = new Hex(position.Coordinates);

        // Act
        _sut.HandleHexSelection(unitHex);

        // Assert - unit is deselected, hex click is consumed, step remains SelectingUnit
        _battleMapViewModel.SelectedUnit.ShouldBeNull();
        _sut.CurrentMovementStep.ShouldBe(MovementStep.SelectingUnit);
    }

    [Fact]
    public void ConfirmMovementStep_ActionLabel_ReturnsConfirmOrSelectNextHex_WhenWalkWithRemainingMPs()
    {
        // Arrange
        var startPosition = new HexPosition(new HexCoordinates(1, 1), HexDirection.Bottom);
        _unit1.Deploy(startPosition, null);
        _sut.HandleUnitSelectionFromList(_unit1);
        _sut.HandleMovementTypeSelection(MovementType.Walk);

        var targetHex = _game.BattleMap!.GetHex(new HexCoordinates(1, 2))!;
        _sut.HandleHexSelection(targetHex);
        _sut.HandleFacingSelection(HexDirection.Top);

        // Act
        var actionLabel = _sut.ActionLabel;

        // Assert
        actionLabel.ShouldBe("Confirm or select next hex");
    }

    [Fact]
    public void ConfirmMovementStep_ActionLabel_ReturnsConfirmOrSelectNextHex_WhenRunWithRemainingMPs()
    {
        // Arrange
        var startPosition = new HexPosition(new HexCoordinates(1, 1), HexDirection.Bottom);
        _unit1.Deploy(startPosition, null);
        _sut.HandleUnitSelectionFromList(_unit1);
        _sut.HandleMovementTypeSelection(MovementType.Run);

        var targetHex = _game.BattleMap!.GetHex(new HexCoordinates(1, 2))!;
        _sut.HandleHexSelection(targetHex);
        _sut.HandleFacingSelection(HexDirection.Top);

        // Act
        var actionLabel = _sut.ActionLabel;

        // Assert
        actionLabel.ShouldBe("Confirm or select next hex");
    }

    [Fact]
    public void ConfirmMovementStep_ActionLabel_ReturnsConfirmMovement_WhenWalkWithNoRemainingMPs()
    {
        // Arrange
        var startPosition = new HexPosition(new HexCoordinates(1, 1), HexDirection.Bottom);
        _unit1.Deploy(startPosition, null);
        _sut.HandleUnitSelectionFromList(_unit1);
        _sut.HandleMovementTypeSelection(MovementType.Walk);

        // Move to a hex that uses all walking MPs (move 8 hexes to use all 8 walking MPs).
        // The only legal facing is selected automatically, so no facing pick is needed.
        var targetHex = _game.BattleMap!.GetHex(new HexCoordinates(1, 9))!;
        _sut.HandleHexSelection(targetHex);

        // Act
        var actionLabel = _sut.ActionLabel;

        // Assert
        actionLabel.ShouldBe("Confirm movement");
    }

    [Fact]
    public void ConfirmMovementStep_ActionLabel_ReturnsConfirmMovement_WhenJump()
    {
        // Arrange
        var startPosition = new HexPosition(new HexCoordinates(1, 1), HexDirection.Bottom);
        _unit1.Deploy(startPosition, null);
        _sut.HandleUnitSelectionFromList(_unit1);
        _sut.HandleMovementTypeSelection(MovementType.Jump);

        var targetHex = _game.BattleMap!.GetHex(new HexCoordinates(1, 3))!;
        _sut.HandleHexSelection(targetHex);
        _sut.HandleFacingSelection(HexDirection.Top);

        // Act
        var actionLabel = _sut.ActionLabel;

        // Assert
        actionLabel.ShouldBe("Confirm movement");
    }

    [Fact]
    public void ConfirmMovementStep_ActionLabel_ReturnsConfirmMovement_WhenStandingStill()
    {
        // Arrange
        var startPosition = new HexPosition(new HexCoordinates(1, 1), HexDirection.Bottom);
        _unit1.Deploy(startPosition, null);
        _sut.HandleUnitSelectionFromList(_unit1);
        _sut.HandleMovementTypeSelection(MovementType.StandingStill);

        // Act
        var actionLabel = _sut.ActionLabel;

        // Assert
        actionLabel.ShouldBe(string.Empty); // Standing still completes movement immediately
    }

    [Fact]
    public void ConfirmMovementStep_ResetsSelection_WhenClickingOutsideReachableHexes_WithRemainingMPs()
    {
        // Arrange
        var unit = _battleMapViewModel.Units.First();
        var startPosition = new HexPosition(new HexCoordinates(1, 2), HexDirection.Top);
        unit.Deploy(startPosition, null);
        var unitHex = _game.BattleMap!.GetHex(unit.Position!.Coordinates)!;
        _sut.HandleHexSelection(unitHex);
        _sut.HandleUnitSelectionFromList(unit);
        _sut.HandleMovementTypeSelection(MovementType.Walk);

        var reachableHex = _game.BattleMap!.GetHex(new HexCoordinates(1, 3))!;
        _sut.HandleHexSelection(reachableHex);
        _sut.HandleFacingSelection(HexDirection.Top);
        _sut.CurrentMovementStep.ShouldBe(MovementStep.ConfirmMovement);

        var unreachableHex = _battleMapViewModel.Game!.BattleMap!.GetHex(new HexCoordinates(1, 11))!;

        // Act
        _sut.HandleHexSelection(unreachableHex);

        // Assert
        _battleMapViewModel.SelectedUnit.ShouldBeNull();
        _sut.CurrentMovementStep.ShouldBe(MovementStep.SelectingUnit);
        _battleMapViewModel.Game.BattleMap.GetHexes()
            .Any(h => _battleMapViewModel.Highlights.Has<MovementReachableHighlight>(h.Coordinates))
            .ShouldBeFalse();
    }

    [Fact]
    public void ConfirmMovementStep_ResetsSelection_WhenClickingOutsideReachableHexes_WithNoRemainingMPs()
    {
        // Arrange
        var unit = _battleMapViewModel.Units.First();
        var startPosition = new HexPosition(new HexCoordinates(1, 1), HexDirection.Bottom);
        unit.Deploy(startPosition, null);
        var unitHex = _game.BattleMap!.GetHex(unit.Position!.Coordinates)!;
        _sut.HandleHexSelection(unitHex);
        _sut.HandleUnitSelectionFromList(unit);
        _sut.HandleMovementTypeSelection(MovementType.Walk);

        // Move to a hex that uses all walking MPs (8 hexes to use all 8 walking MPs). The only
        // legal facing is selected automatically, leaving the move at the confirmation step.
        var targetHex = _game.BattleMap!.GetHex(new HexCoordinates(1, 9))!;
        _sut.HandleHexSelection(targetHex);
        _sut.CurrentMovementStep.ShouldBe(MovementStep.ConfirmMovement);

        var unreachableHex = new Hex(new HexCoordinates(10, 10));

        // Act
        _sut.HandleHexSelection(unreachableHex);

        // Assert
        _battleMapViewModel.SelectedUnit.ShouldBeNull();
        _sut.CurrentMovementStep.ShouldBe(MovementStep.SelectingUnit);
    }

    [Fact]
    public void ConfirmMovementStep_ResetsSelection_WhenClickingOutsideReachableHexes_ForJump()
    {
        // Arrange
        var unit = _battleMapViewModel.Units.First();
        var startPosition = new HexPosition(new HexCoordinates(1, 2), HexDirection.Bottom);
        unit.Deploy(startPosition, null);
        var unitHex = _game.BattleMap!.GetHex(unit.Position!.Coordinates)!;
        _sut.HandleHexSelection(unitHex);
        _sut.HandleUnitSelectionFromList(unit);
        _sut.HandleMovementTypeSelection(MovementType.Jump);

        var targetHex = _game.BattleMap!.GetHex(new HexCoordinates(1, 3))!;
        _sut.HandleHexSelection(targetHex);
        _sut.HandleFacingSelection(HexDirection.Top);
        _sut.CurrentMovementStep.ShouldBe(MovementStep.ConfirmMovement);

        var unreachableHex = new Hex(new HexCoordinates(10, 10));

        // Act
        _sut.HandleHexSelection(unreachableHex);

        // Assert
        _battleMapViewModel.SelectedUnit.ShouldBeNull();
        _sut.CurrentMovementStep.ShouldBe(MovementStep.SelectingUnit);
    }

    [Fact]
    public void ConfirmMovementStep_ShouldNotResetSelection_WhenClickingOutsideReachableHexes_ButInPostStandupMovement()
    {
        // Arrange
        var position = new HexPosition(new HexCoordinates(1, 2), HexDirection.Bottom);
        var proneMech = _battleMapViewModel.Units.First() as Mech;
        _pilotingSkillCalculator.GetPsrBreakdown(proneMech!, new PilotingSkillRollContext(PilotingSkillRollType.StandupAttempt))
            .Returns(new PsrBreakdown
            {
                BasePilotingSkill = 4,
                Modifiers = []
            });
        proneMech!.Deploy(position, null);
        proneMech.AssignPilot(_pilot);
        proneMech.SetProne();
        var unitHex = _game.BattleMap!.GetHex(proneMech.Position!.Coordinates)!;
        _sut.HandleHexSelection(unitHex);
        _sut.HandleUnitSelectionFromList(proneMech);

        var walkStandupAction = _sut.GetAvailableActions().First(a => a.Label.StartsWith("Walk"));
        walkStandupAction.OnExecute();
        _sut.HandleFacingSelection(HexDirection.Bottom);
        proneMech.StandUp(HexDirection.Bottom);
        _sut.ResumeMovementAfterStandup(proneMech.Id);

        // Move to confirm step
        var reachableHex = _game.BattleMap!.GetHex(new HexCoordinates(1, 3))!;
        _sut.HandleHexSelection(reachableHex);
        _sut.HandleFacingSelection(HexDirection.Top);
        _sut.CurrentMovementStep.ShouldBe(MovementStep.ConfirmMovement);

        var unreachableHex = _battleMapViewModel.Game!.BattleMap!.GetHex(new HexCoordinates(1, 11))!;

        // Act
        _sut.HandleHexSelection(unreachableHex);

        // Assert
        _battleMapViewModel.SelectedUnit.ShouldBe(proneMech); // Selection should NOT be reset
        _battleMapViewModel.Game.BattleMap.GetHexes()
            .Any(h => _battleMapViewModel.Highlights.Has<MovementReachableHighlight>(h.Coordinates))
            .ShouldBeTrue(); // Hexes should still be highlighted
    }
    [Fact]
    public void PostStandupContinuationMoveCommand_ShouldPreserveMovementType_AndStartFromCurrentPosition()
    {
        // Arrange
        SetPhase(PhaseNames.Movement);
        SetActivePlayer();
        var position = new HexPosition(new HexCoordinates(1, 1), HexDirection.Bottom);
        var proneMech = _battleMapViewModel.Units.First() as Mech;
        _pilotingSkillCalculator.GetPsrBreakdown(proneMech!, new PilotingSkillRollContext(PilotingSkillRollType.StandupAttempt))
            .Returns(new PsrBreakdown { BasePilotingSkill = 4, Modifiers = [] });
        proneMech!.Deploy(position, null);
        proneMech.AssignPilot(_pilot);
        proneMech.SetProne();

        // Select unit and choose Walk movement type
        _sut.HandleUnitSelectionFromList(proneMech);
        var walkStandupAction = _sut.GetAvailableActions().First(a => a.Label.StartsWith("Walk"));
        walkStandupAction.OnExecute();

        // Standup facing selection
        _sut.HandleFacingSelection(HexDirection.Bottom);
        proneMech.StandUp(HexDirection.Bottom);

        // Resume movement after standup
        _sut.ResumeMovementAfterStandup(proneMech.Id);

        // Move to a reachable hex and select direction
        var targetHex = _game.BattleMap!.GetHex(new HexCoordinates(1, 2))!;
        _sut.HandleHexSelection(targetHex);
        _sut.HandleFacingSelection(HexDirection.Top);

        // Act - confirm the movement
        _sut.ExecutePlayerAction();

        // Assert - command was sent with the original movement type
        _game.Received().MoveUnit(Arg.Is<MoveUnitCommand>(cmd =>
            cmd.MovementType == MovementType.Walk &&
            cmd.MovementPath.Count > 0 &&
            cmd.MovementPath[0].From.Coordinates.Q == 1 &&
            cmd.MovementPath[0].From.Coordinates.R == 1));
    }

    [Fact]
    public void ResumeMovementAfterFall_ShouldIgnoreUnit_WhenUnitIsNotProneMech()
    {
        // Arrange
        var unit = Substitute.For<IUnit>();
        unit.Position.Returns(new HexPosition(new HexCoordinates(1, 1), HexDirection.Top), null);
        _sut.HandleUnitSelectionFromList(unit);
        var stepBefore = _sut.CurrentMovementStep;

        // Act & Assert - no crash, state unchanged
        Should.NotThrow(() => _sut.ResumeMovementAfterFall(unit.Id));
        _sut.CurrentMovementStep.ShouldBe(stepBefore);
    }

    [Fact]
    public void ResumeMovementAfterFall_ShouldRebuildPath_WhenSelectedPathIsNull()
    {
        // Arrange
        var mech = _unit1 as Mech;
        mech!.Deploy(new HexPosition(new HexCoordinates(1, 1), HexDirection.Top), null);
        mech.SetProne();
        _sut.HandleUnitSelectionFromList(mech);

        // Act & Assert - path is rebuilt at the mech position, no exception
        Should.NotThrow(() => _sut.ResumeMovementAfterFall(mech.Id));
        _sut.CurrentMovementStep.ShouldBe(MovementStep.SelectingMovementType);
    }

    [Fact]
    public void ResumeMovementAfterFall_ShouldCompleteMovement_WhenMechCannotStandUp()
    {
        // Arrange
        SetPhase(PhaseNames.Movement);
        SetActivePlayer();
        var mech = _unit1 as Mech;
        // Deploy the mech so it has a valid position
        mech!.Deploy(new HexPosition(new HexCoordinates(1, 1), HexDirection.Top), null);
        mech.SetProne();
        mech.Shutdown(new ShutdownData { Reason = ShutdownReason.Voluntary, Turn = 1 }); // Shutdown mech cannot stand up

        _sut.HandleUnitSelectionFromList(mech);
        _sut.HandleMovementTypeSelection(MovementType.Walk); // Sets up _selectedPath
        mech.CanStandup().ShouldBeFalse();
        
        // Act
        _sut.ResumeMovementAfterFall(mech.Id);

        // Assert
        _sut.CurrentMovementStep.ShouldBe(MovementStep.Completed);
        _game.Received().MoveUnit(Arg.Is<MoveUnitCommand>(cmd =>
            cmd.MovementType == MovementType.StandingStill
            && cmd.MovementPath.Count == 1
            && cmd.MovementPath[0].From.Coordinates.Q == 1
            && cmd.MovementPath[0].From.Coordinates.R == 1
            && cmd.MovementPath[0].To.Coordinates.Q == 1
            && cmd.MovementPath[0].To.Coordinates.R == 1));
    }

    [Fact]
    public void ResumeMovementAfterFall_ShouldTransitionToSelectingMovementType_WhenMechCanStandUp()
    {
        // Arrange
        SetPhase(PhaseNames.Movement);
        SetActivePlayer();
        var mech = _unit1 as Mech;
        // Deploy the mech so it has a valid position
        mech!.Deploy(new HexPosition(new HexCoordinates(1, 1), HexDirection.Top), null);
        mech.SetProne();

        // Ensure mech can stand up (it is by default if not shutdown/destroyed/etc and has MPs)
        mech.CanStandup().ShouldBeTrue();

        _sut.HandleUnitSelectionFromList(mech);
        _sut.HandleMovementTypeSelection(MovementType.Walk); // Sets up _selectedPath

        // Act
        _sut.ResumeMovementAfterFall(mech.Id);

        // Assert
        _sut.CurrentMovementStep.ShouldBe(MovementStep.SelectingMovementType);
    }

    [Fact]
    public void ResumeMovementAfterFall_ClearsThePreviewedReachabilityAndHighlights()
    {
        // Arrange
        SetPhase(PhaseNames.Movement);
        SetActivePlayer();
        var mech = _unit1 as Mech;
        mech!.Deploy(new HexPosition(new HexCoordinates(1, 1), HexDirection.Bottom), null);

        _sut.HandleUnitSelectionFromList(mech);
        _sut.Session.Reachability.ShouldNotBeEmpty();
        _sut.HandleMovementTypeSelection(MovementType.Walk);
        mech.SetProne();

        // Act
        _sut.ResumeMovementAfterFall(mech.Id);

        // Assert
        _sut.CurrentMovementStep.ShouldBe(MovementStep.SelectingMovementType);
        _sut.Session.Reachability.ShouldBeEmpty();
        HasAnyMovementHighlight().ShouldBeFalse();
    }

    [Fact]
    public void ResumeMovementAfterFall_ShouldCompleteMovement_WhenMovementTypeWasJump()
    {
        // Arrange
        SetPhase(PhaseNames.Movement);
        SetActivePlayer();
        var mech = _unit1 as Mech;
        // Deploy the mech so it has a valid position
        mech!.Deploy(new HexPosition(new HexCoordinates(1, 1), HexDirection.Top), null);

        _sut.HandleUnitSelectionFromList(mech);
        _sut.HandleMovementTypeSelection(MovementType.Jump);
        // Simulate having taken a Jump movement before falling by setting MovementTaken directly
        var jumpPath = new MovementPath([
            new PathSegment(new HexPosition(new HexCoordinates(1, 1), HexDirection.Top),
                new HexPosition(new HexCoordinates(1, 1), HexDirection.Top), [new JumpMovementCost { Value = 1 }])],
            MovementType.Jump);
        mech.Move(jumpPath, null);

        mech.SetProne(); // Simulate falling
        // Ensure mech cannot stand up because it was jumping when it fell
        mech.CanStandup().ShouldBeFalse();
        
        // Act
        _sut.ResumeMovementAfterFall(mech.Id);

        // Assert - movement should complete in place without allowing standup
        _sut.CurrentMovementStep.ShouldBe(MovementStep.Completed);
        _game.Received().MoveUnit(Arg.Is<MoveUnitCommand>(cmd =>
            cmd.MovementType == MovementType.StandingStill
            && cmd.MovementPath.Count == 1
            && cmd.MovementPath[0].From.Coordinates.Q == 1
            && cmd.MovementPath[0].From.Coordinates.R == 1
            && cmd.MovementPath[0].To.Coordinates.Q == 1
            && cmd.MovementPath[0].To.Coordinates.R == 1));
    }

    [Theory]
    [InlineData(MovementType.Walk)]
    [InlineData(MovementType.Run)]
    public void GetAvailableActions_PostFallProneMech_OnlyShowsLockedMovementTypeStandupOption(MovementType selectedBeforeFall)
    {
        // Arrange
        SetPhase(PhaseNames.Movement);
        SetActivePlayer();
        var mech = _unit1 as Mech;
        mech!.Deploy(new HexPosition(new HexCoordinates(1, 1), HexDirection.Top), null);
        _pilotingSkillCalculator.GetPsrBreakdown(mech, new PilotingSkillRollContext(PilotingSkillRollType.StandupAttempt))
            .Returns(new PsrBreakdown { BasePilotingSkill = 4, Modifiers = [] });

        // Simulate: player selected a movement type before the fall — _selectedPath gets set
        _sut.HandleUnitSelectionFromList(mech);
        _sut.HandleMovementTypeSelection(selectedBeforeFall);

        // Unit falls during movement resolution
        mech.Move(MovementPath.CreateSingleSegmentPath(mech.Position!, selectedBeforeFall), null, false);
        mech.SetProne();

        // Game calls ResumeMovementAfterFall, transitioning back to SelectingMovementTypeStep
        _sut.ResumeMovementAfterFall(mech.Id);
        _sut.CurrentMovementStep.ShouldBe(MovementStep.SelectingMovementType);

        // Act
        var actions = _sut.GetAvailableActions().ToList();

        // Assert — Stay Prone is first, then standup locked to the originally declared movement type, then Change Facing
        actions.Count.ShouldBe(3, "Post-fall should offer Stay Prone, locked standup, and Change Facing");

        actions[0].Label.ShouldBe("Stay Prone");

        var expectedTypeLabel = selectedBeforeFall == MovementType.Run ? "Run" : "Walk";
        actions[1].Label.ShouldContain(expectedTypeLabel);

        var changeFacingAction = actions[2];
        changeFacingAction.Label.ShouldBe("Change Facing | MP: 8");

        var otherTypeLabel = selectedBeforeFall == MovementType.Run ? "Walk" : "Run";
        actions.ShouldNotContain(a => a.Label.Contains(otherTypeLabel));
    }

    [Fact]
    public void
        GetAvailableActions_PostFallProneMech_WithMinimumMovement_ShowsAttemptStandupWithoutMovementType()
    {
        // Arrange
        SetPhase(PhaseNames.Movement);
        SetActivePlayer();
        var mech = _unit1 as Mech;
        mech!.Deploy(new HexPosition(new HexCoordinates(1, 1), HexDirection.Top), null);
        _pilotingSkillCalculator.GetPsrBreakdown(mech,
                new PilotingSkillRollContext(PilotingSkillRollType.StandupAttempt))
            .Returns(new PsrBreakdown { BasePilotingSkill = 4, Modifiers = [] });

        // Destroy a leg to make IsMinimumMovement true (walk MP becomes 1)
        var leg = mech.Parts[PartLocation.LeftLeg];
        leg.ApplyDamage(20, HitDirection.Front);

        // Simulate: player selected a movement type before the fall
        _sut.HandleUnitSelectionFromList(mech);
        _sut.HandleMovementTypeSelection(MovementType.Walk);

        // Unit falls during movement resolution
        mech.Move(MovementPath.CreateSingleSegmentPath(mech.Position!, MovementType.Walk), null, false);
        mech.SetProne();

        // Game calls ResumeMovementAfterFall, transitioning back to SelectingMovementTypeStep
        _sut.ResumeMovementAfterFall(mech.Id);

        // Act
        var actions = _sut.GetAvailableActions().ToList();

        // Assert
        actions.Count.ShouldBe(3,
            "Post-fall with minimum movement should offer Stay Prone, Attempt Standup, and Change Facing");

        actions[0].Label.ShouldBe("Stay Prone");

        // The standup action should NOT contain Walk/Run prefix - just "Attempt Standup (92%)"
        var standupAction = actions[1];
        standupAction.Label.ShouldBe("Attempt Standup (92%)");

        var changeFacingAction = actions[2];
        changeFacingAction.Label.ShouldBe("Change Facing | MP: 1");
    }

    [Fact]
    public void GetAvailableActions_PostFallProneMech_LockedStandupAction_TransitionsToStandingUpDirectionStep()
    {
        // Arrange
        SetPhase(PhaseNames.Movement);
        SetActivePlayer();
        var mech = _unit1 as Mech;
        mech!.Deploy(new HexPosition(new HexCoordinates(1, 1), HexDirection.Top), null);
        _pilotingSkillCalculator.GetPsrBreakdown(mech, new PilotingSkillRollContext(PilotingSkillRollType.StandupAttempt))
            .Returns(new PsrBreakdown { BasePilotingSkill = 4, Modifiers = [] });

        _sut.HandleUnitSelectionFromList(mech);
        _sut.HandleMovementTypeSelection(MovementType.Walk);
        mech.Move(MovementPath.CreateSingleSegmentPath(mech.Position!, MovementType.Walk), null, false);
        mech.SetProne();
        _sut.ResumeMovementAfterFall(mech.Id);

        var actions = _sut.GetAvailableActions().ToList();
        actions.Count.ShouldBe(3);
        actions[0].Label.ShouldBe("Stay Prone");

        // Act — execute the locked standup action (at index 1, after Stay Prone)
        actions[1].OnExecute();

        // Assert — should transition to direction selection for standup
        _sut.CurrentMovementStep.ShouldBe(MovementStep.SelectingStandingUpDirection);
        _battleMapViewModel.IsDirectionSelectorVisible.ShouldBeTrue();
    }

    [Fact]
    public void GetAvailableActions_PostFallProneMech_MinimumMovement_ShowsAttemptStandupLabel()
    {
        // Arrange — mech with a destroyed leg has IsMinimumMovement = true (1 MP walk, prone, no standup attempts yet)
        SetPhase(PhaseNames.Movement);
        SetActivePlayer();
        var mech = _unit1 as Mech;
        mech!.Deploy(new HexPosition(new HexCoordinates(1, 1), HexDirection.Top), null);

        // Destroy one leg to reduce walk MPs to 1
        var leg = mech.Parts[PartLocation.LeftLeg];
        leg.ApplyDamage(20, HitDirection.Front);

        // SetProne before checking IsMinimumMovement — the property requires IsProne == true
        mech.SetProne();
        mech.IsMinimumMovement.ShouldBeTrue();

        _pilotingSkillCalculator.GetPsrBreakdown(mech, new PilotingSkillRollContext(PilotingSkillRollType.StandupAttempt))
            .Returns(new PsrBreakdown { BasePilotingSkill = 4, Modifiers = [] });

        // Simulate fall during movement: select unit, pick Walk (sets _selectedPath), then unit already fell
        _sut.HandleUnitSelectionFromList(mech);
        _sut.HandleMovementTypeSelection(MovementType.Walk); // sets _selectedPath with Walk type
        _sut.ResumeMovementAfterFall(mech.Id);
        _sut.CurrentMovementStep.ShouldBe(MovementStep.SelectingMovementType);

        // Act
        var actions = _sut.GetAvailableActions().ToList();

        // Assert — Stay Prone first, then Attempt Standup, then Change Facing
        actions.Count.ShouldBe(3);
        actions[0].Label.ShouldBe("Stay Prone");
        actions[1].Label.ShouldStartWith("Attempt Standup");
        actions[1].Label.ShouldContain("%"); // probability appended
        actions[1].Label.ShouldNotContain("Walk | MP:");
    }

    [Fact]
    public void GetAvailableActions_PostFallProneMech_StayProneAction_CompletesMovement()
    {
        // Arrange
        SetPhase(PhaseNames.Movement);
        SetActivePlayer();
        var mech = _unit1 as Mech;
        mech!.Deploy(new HexPosition(new HexCoordinates(1, 1), HexDirection.Top), null);
        _pilotingSkillCalculator.GetPsrBreakdown(mech, new PilotingSkillRollContext(PilotingSkillRollType.StandupAttempt))
            .Returns(new PsrBreakdown { BasePilotingSkill = 4, Modifiers = [] });

        _sut.HandleUnitSelectionFromList(mech);
        _sut.HandleMovementTypeSelection(MovementType.Walk);
        mech.SetProne();
        _sut.ResumeMovementAfterFall(mech.Id);

        var actions = _sut.GetAvailableActions().ToList();
        var stayProneAction = actions[0];
        stayProneAction.Label.ShouldBe("Stay Prone");

        // Act
        stayProneAction.OnExecute();

        // Assert
        _sut.CurrentMovementStep.ShouldBe(MovementStep.Completed);
        _game.Received().MoveUnit(Arg.Any<MoveUnitCommand>());
    }

    [Fact]
    public void GetAvailableActions_ProneMech_DoesNotShowChangeFacingAction_WhenNoMP()
    {
        // Arrange
        SetPhase(PhaseNames.Movement);
        SetActivePlayer();
        var mech = _unit1 as Mech;
        mech!.Deploy(new HexPosition(new HexCoordinates(1, 1), HexDirection.Top), null);

        // Destroy both legs so mech has 0 walk MP (but not both arms, so IsImmobile is false)
        var leftLeg = mech.Parts[PartLocation.LeftLeg];
        leftLeg.ApplyDamage(20, HitDirection.Front);
        var rightLeg = mech.Parts[PartLocation.RightLeg];
        rightLeg.ApplyDamage(20, HitDirection.Front);

        _sut.HandleUnitSelectionFromList(mech);
        mech.SetProne();

        // Act
        var actions = _sut.GetAvailableActions().ToList();

        // Assert
        actions.ShouldNotBeEmpty("Prone mech should have at least 'Stay Prone' available");
        actions.ShouldNotContain(a => a.Label.Contains("Change Facing"));
    }

    [Fact]
    public void GetAvailableActions_PostFallProneMech_ChangeFacingAction_TransitionsToSelectingDirectionStep()
    {
        // Arrange
        SetPhase(PhaseNames.Movement);
        SetActivePlayer();
        var mech = _unit1 as Mech;
        mech!.Deploy(new HexPosition(new HexCoordinates(1, 1), HexDirection.Top), null);
        _pilotingSkillCalculator.GetPsrBreakdown(mech, new PilotingSkillRollContext(PilotingSkillRollType.StandupAttempt))
            .Returns(new PsrBreakdown { BasePilotingSkill = 4, Modifiers = [] });

        _sut.HandleUnitSelectionFromList(mech);
        _sut.HandleMovementTypeSelection(MovementType.Walk);
        mech.SetProne();
        _sut.ResumeMovementAfterFall(mech.Id);

        var actions = _sut.GetAvailableActions().ToList();
        var changeFacingAction = actions.FirstOrDefault(a => a.Label.Contains("Change Facing"));
        changeFacingAction.ShouldNotBeNull();

        // Act
        changeFacingAction.OnExecute();

        // Assert
        _sut.CurrentMovementStep.ShouldBe(MovementStep.SelectingDirection);
        _battleMapViewModel.IsDirectionSelectorVisible.ShouldBeTrue();
        _battleMapViewModel.DirectionSelectorPosition.ShouldBe(mech.Position!.Coordinates);
        _battleMapViewModel.AvailableDirections.ShouldNotBeNull();
        _battleMapViewModel.AvailableDirections.ShouldNotBeEmpty();
    }

    [Fact]
    public void HandleFacingSelection_AfterProneRotation_HighlightsNoHexes_AndConfirmsWithPlainLabel()
    {
        // Arrange
        SetPhase(PhaseNames.Movement);
        SetActivePlayer();
        var mech = _unit1 as Mech;
        var position = new HexPosition(new HexCoordinates(1, 2), HexDirection.Bottom);
        mech!.Deploy(position, null);
        _pilotingSkillCalculator.GetPsrBreakdown(mech, new PilotingSkillRollContext(PilotingSkillRollType.StandupAttempt))
            .Returns(new PsrBreakdown { BasePilotingSkill = 4, Modifiers = [] });
        mech.SetProne();
        _sut.HandleUnitSelectionFromList(mech);

        var changeFacingAction = _sut.GetAvailableActions().First(a => a.Label.Contains("Change Facing"));
        changeFacingAction.OnExecute();
        var direction = _battleMapViewModel.AvailableDirections!.First();

        // Act
        _sut.HandleFacingSelection(direction);

        // Assert
        _sut.CurrentMovementStep.ShouldBe(MovementStep.ConfirmMovement);
        _sut.ActionLabel.ShouldBe("Confirm movement");
        HasAnyMovementHighlight().ShouldBeFalse();

        // Act - confirming sends a pure rotation path
        _sut.ExecutePlayerAction();

        _game.Received(1).MoveUnit(Arg.Is<MoveUnitCommand>(cmd =>
            cmd.UnitId == mech.Id
            && cmd.MovementType == MovementType.Walk
            && cmd.MovementPath.Count == 1
            && cmd.MovementPath[0].From.Coordinates == cmd.MovementPath[0].To.Coordinates
            && cmd.MovementPath[0].From.Facing != cmd.MovementPath[0].To.Facing));
    }

    [Fact]
    public void HandleHexSelection_InConfirmStep_AfterProneRotation_DoesNotStartMovementToAnotherHex()
    {
        // Arrange
        SetPhase(PhaseNames.Movement);
        SetActivePlayer();
        var mech = _unit1 as Mech;
        var position = new HexPosition(new HexCoordinates(1, 2), HexDirection.Bottom);
        mech!.Deploy(position, null);
        _pilotingSkillCalculator.GetPsrBreakdown(mech, new PilotingSkillRollContext(PilotingSkillRollType.StandupAttempt))
            .Returns(new PsrBreakdown { BasePilotingSkill = 4, Modifiers = [] });
        mech.SetProne();
        _sut.HandleUnitSelectionFromList(mech);
        _sut.GetAvailableActions().First(a => a.Label.Contains("Change Facing")).OnExecute();
        _sut.HandleFacingSelection(_battleMapViewModel.AvailableDirections!.First());
        _sut.CurrentMovementStep.ShouldBe(MovementStep.ConfirmMovement);
        var pathBefore = _battleMapViewModel.MovementPath;
        var otherHex = _game.BattleMap!.GetHex(new HexCoordinates(1, 3))!;

        // Act
        _sut.HandleHexSelection(otherHex);

        // Assert
        _sut.CurrentMovementStep.ShouldBe(MovementStep.ConfirmMovement);
        _sut.ActionLabel.ShouldBe("Confirm movement");
        _battleMapViewModel.MovementPath.ShouldBe(pathBefore);
        _battleMapViewModel.DirectionSelectorPosition.ShouldBe(position.Coordinates);
        HasAnyMovementHighlight().ShouldBeFalse();
    }

    [Fact]
    public void GetAvailableActions_PostFallProneMech_CannotStandUp_StillShowsChangeFacing()
    {
        // Arrange
        SetPhase(PhaseNames.Movement);
        SetActivePlayer();
        var mech = _unit1 as Mech;
        var position = new HexPosition(new HexCoordinates(1, 1), HexDirection.Top);
        mech!.Deploy(position, null);
        _pilotingSkillCalculator.GetPsrBreakdown(mech, new PilotingSkillRollContext(PilotingSkillRollType.StandupAttempt))
            .Returns(new PsrBreakdown { BasePilotingSkill = 4, Modifiers = [] });
        _sut.HandleUnitSelectionFromList(mech);
        _sut.HandleMovementTypeSelection(MovementType.Walk);
        mech.Move(MovementPath.CreateSingleSegmentPath(position, MovementType.Walk), null, false);
        var gyro = mech.GetAvailableComponents<Gyro>().First();
        gyro.Hit();
        gyro.Hit();
        mech.SetProne();
        mech.CanStandup().ShouldBeFalse();

        // Act
        _sut.ResumeMovementAfterFall(mech.Id);
        var actions = _sut.GetAvailableActions().ToList();

        // Assert
        _sut.CurrentMovementStep.ShouldBe(MovementStep.SelectingMovementType);
        actions.Select(a => a.Label).ShouldContain("Stay Prone");
        actions.ShouldContain(a => a.Label.Contains("Change Facing"));
        actions.ShouldNotContain(a => a.Label.StartsWith("Walk") || a.Label.StartsWith("Run"));
    }

    [Fact]
    public void GetAvailableActions_PostFallProneMech_ChangeFacing_PreservesDeclaredRunMovementType()
    {
        // Arrange
        SetPhase(PhaseNames.Movement);
        SetActivePlayer();
        var mech = _unit1 as Mech;
        var position = new HexPosition(new HexCoordinates(1, 1), HexDirection.Top);
        mech!.Deploy(position, null);
        _pilotingSkillCalculator.GetPsrBreakdown(mech, new PilotingSkillRollContext(PilotingSkillRollType.StandupAttempt))
            .Returns(new PsrBreakdown { BasePilotingSkill = 4, Modifiers = [] });
        _sut.HandleUnitSelectionFromList(mech);
        _sut.HandleMovementTypeSelection(MovementType.Run);
        mech.Move(MovementPath.CreateSingleSegmentPath(position, MovementType.Run), null, false);
        mech.SetProne();
        _sut.ResumeMovementAfterFall(mech.Id);

        var changeFacingAction = _sut.GetAvailableActions().First(a => a.Label.Contains("Change Facing"));
        changeFacingAction.OnExecute();
        _sut.HandleFacingSelection(_battleMapViewModel.AvailableDirections!.First());

        // Act
        _sut.ExecutePlayerAction();

        // Assert
        _game.Received(1).MoveUnit(Arg.Is<MoveUnitCommand>(cmd =>
            cmd.UnitId == mech.Id
            && cmd.MovementType == MovementType.Run
            && cmd.MovementPath.Count == 1
            && cmd.MovementPath[0].From.Coordinates == cmd.MovementPath[0].To.Coordinates));
    }

    [Fact]
    public void GetAvailableActions_ProneMech_WithOneLegDestroyed_OnlyOffersOneHexsideFacingChange()
    {
        // Arrange
        SetPhase(PhaseNames.Movement);
        SetActivePlayer();
        var mech = _unit1 as Mech;
        var position = new HexPosition(new HexCoordinates(1, 1), HexDirection.Top);
        mech!.Deploy(position, null);
        var leg = mech.Parts[PartLocation.LeftLeg];
        leg.ApplyDamage(20, HitDirection.Front);
        mech.GetMovementPoints(MovementType.Walk).ShouldBe(1);
        _pilotingSkillCalculator.GetPsrBreakdown(mech, new PilotingSkillRollContext(PilotingSkillRollType.StandupAttempt))
            .Returns(new PsrBreakdown { BasePilotingSkill = 4, Modifiers = [] });
        mech.SetProne();
        _sut.HandleUnitSelectionFromList(mech);

        // Act
        _sut.GetAvailableActions().First(a => a.Label.Contains("Change Facing")).OnExecute();

        // Assert
        var directions = _battleMapViewModel.AvailableDirections!.ToList();
        directions.Count.ShouldBe(2, "one leg destroyed limits a prone mech to one hexside per turn");
        directions.ShouldContain(HexDirection.TopRight);
        directions.ShouldContain(HexDirection.TopLeft);
        directions.ShouldNotContain(HexDirection.Bottom);
    }

    [Fact]
    public void ResumeMovementAfterFall_Ignores_WhenUnitIdDoesNotMatchSelectedUnit()
    {
        SetPhase(PhaseNames.Movement);
        SetActivePlayer();
        var mech = _unit1 as Mech;
        mech!.Deploy(new HexPosition(new HexCoordinates(1, 1), HexDirection.Top), null);
        _sut.HandleUnitSelectionFromList(mech);
        _sut.HandleMovementTypeSelection(MovementType.Walk);
        var stepBefore = _sut.CurrentMovementStep;
        mech.SetProne();

        _sut.ResumeMovementAfterFall(Guid.NewGuid());

        _sut.CurrentMovementStep.ShouldBe(stepBefore);
        ((IUiState)_sut).CanSelectUnit(_unit2).ShouldBeTrue();
    }

    [Fact]
    public void ResumeMovementAfterFall_FindsUnitFromViewModel_WhenSelectedUnitIsNull()
    {
        SetPhase(PhaseNames.Movement);
        SetActivePlayer();
        var mech = _unit1 as Mech;
        mech!.Deploy(new HexPosition(new HexCoordinates(1, 1), HexDirection.Top), null);
        mech.SetProne();

        _pilotingSkillCalculator.GetPsrBreakdown(mech, new PilotingSkillRollContext(PilotingSkillRollType.StandupAttempt))
            .Returns(new PsrBreakdown { BasePilotingSkill = 4, Modifiers = [] });

        _sut.HandleUnitSelectionFromList(mech);
        _sut.HandleMovementTypeSelection(MovementType.Walk);

        _sut.Session.SelectedUnit = null;

        _sut.ResumeMovementAfterFall(mech.Id);

        _sut.CurrentMovementStep.ShouldBe(MovementStep.SelectingMovementType);
        _battleMapViewModel.SelectedUnit.ShouldBe(mech);
    }

    [Fact]
    public void ResumeMovementAfterFall_LogsWarning_WhenSelectedUnitIsNull_AndUnitNotFound()
    {
        var unitId = Guid.NewGuid();
        var logger = Substitute.For<ILogger>();
        _game.Logger.Returns(logger);

        _sut.ResumeMovementAfterFall(unitId);

        _sut.CurrentMovementStep.ShouldBe(MovementStep.SelectingUnit);
        logger.Received(1).Log(
            LogLevel.Warning,
            Arg.Any<EventId>(),
            Arg.Any<object>(),
            Arg.Any<Exception>(),
            Arg.Any<Func<object, Exception?, string>>());
    }

    [Fact]
    public void CanSelectUnit_BlocksOtherFriendly_WhenDeferredAfterFall()
    {
        SetPhase(PhaseNames.Movement);
        SetActivePlayer();
        var mech1 = _unit1 as Mech;
        mech1!.Deploy(new HexPosition(new HexCoordinates(1, 1), HexDirection.Top), null);
        var mechFactory = new MechFactory(_rulesProvider, _componentProvider, _localizationService);
        var allyData = MechFactoryTests.CreateDummyMechData();
        allyData.Id = Guid.NewGuid();
        var ally = mechFactory.Create(allyData);
        ally.AssignPilot(_pilot);
        _player.AddUnit(ally);
        ally.Deploy(new HexPosition(new HexCoordinates(2, 1), HexDirection.Top), null);

        _pilotingSkillCalculator.GetPsrBreakdown(mech1, new PilotingSkillRollContext(PilotingSkillRollType.StandupAttempt))
            .Returns(new PsrBreakdown { BasePilotingSkill = 4, Modifiers = [] });

        _sut.HandleUnitSelectionFromList(mech1);
        _sut.HandleMovementTypeSelection(MovementType.Walk);
        mech1.SetProne();
        _sut.ResumeMovementAfterFall(mech1.Id);

        _sut.CurrentMovementStep.ShouldBe(MovementStep.SelectingMovementType);

        ((IUiState)_sut).CanSelectUnit(ally).ShouldBeFalse();
        ((IUiState)_sut).CanSelectUnit(mech1).ShouldBeTrue();
    }

    [Fact]
    public void HandleHexSelection_DoesNotChangeSelectedUnit_WhenDeferredBlocksOtherFriendly()
    {
        BindViewModelCurrentStateTo(_sut, _battleMapViewModel);
        SetPhase(PhaseNames.Movement);
        SetActivePlayer();
        var mech1 = _unit1 as Mech;
        mech1!.Deploy(new HexPosition(new HexCoordinates(1, 1), HexDirection.Top), null);
        var mechFactory = new MechFactory(_rulesProvider, _componentProvider, _localizationService);
        var allyData = MechFactoryTests.CreateDummyMechData();
        allyData.Id = Guid.NewGuid();
        var ally = mechFactory.Create(allyData);
        ally.AssignPilot(_pilot);
        _player.AddUnit(ally);
        ally.Deploy(new HexPosition(new HexCoordinates(2, 1), HexDirection.Top), null);

        _pilotingSkillCalculator.GetPsrBreakdown(mech1, new PilotingSkillRollContext(PilotingSkillRollType.StandupAttempt))
            .Returns(new PsrBreakdown { BasePilotingSkill = 4, Modifiers = [] });

        _battleMapViewModel.SelectedUnit = mech1;
        _sut.HandleUnitSelectionFromList(mech1);
        _sut.HandleMovementTypeSelection(MovementType.Walk);
        mech1.SetProne();
        _sut.ResumeMovementAfterFall(mech1.Id);

        var allyHex = _game.BattleMap!.GetHex(ally.Position!.Coordinates)!;
        _sut.HandleHexSelection(allyHex);

        _battleMapViewModel.SelectedUnit.ShouldBe(mech1);
    }

    [Fact]
    public void SelectedUnitSetter_DoesNotChangeSelection_WhenCanSelectUnitFalse()
    {
        BindViewModelCurrentStateTo(_sut, _battleMapViewModel);
        SetPhase(PhaseNames.Movement);
        SetActivePlayer();
        var mech1 = _unit1 as Mech;
        mech1!.Deploy(new HexPosition(new HexCoordinates(1, 1), HexDirection.Top), null);
        var mechFactory = new MechFactory(_rulesProvider, _componentProvider, _localizationService);
        var allyData = MechFactoryTests.CreateDummyMechData();
        allyData.Id = Guid.NewGuid();
        var ally = mechFactory.Create(allyData);
        ally.AssignPilot(_pilot);
        _player.AddUnit(ally);
        ally.Deploy(new HexPosition(new HexCoordinates(2, 1), HexDirection.Top), null);

        _pilotingSkillCalculator.GetPsrBreakdown(mech1, new PilotingSkillRollContext(PilotingSkillRollType.StandupAttempt))
            .Returns(new PsrBreakdown { BasePilotingSkill = 4, Modifiers = [] });

        _battleMapViewModel.SelectedUnit = mech1;
        _sut.HandleUnitSelectionFromList(mech1);
        _sut.HandleMovementTypeSelection(MovementType.Walk);
        mech1.SetProne();
        _sut.ResumeMovementAfterFall(mech1.Id);

        _battleMapViewModel.SelectedUnit = ally;

        _battleMapViewModel.SelectedUnit.ShouldBe(mech1);
    }

    [Fact]
    public void HandleUnitSelection_AllowsDeferredUnit_WhenHasMoved()
    {
        BindViewModelCurrentStateTo(_sut, _battleMapViewModel);
        SetPhase(PhaseNames.Movement);
        SetActivePlayer();
        var mech1 = _unit1 as Mech;
        mech1!.Deploy(new HexPosition(new HexCoordinates(1, 1), HexDirection.Top), null);

        _pilotingSkillCalculator.GetPsrBreakdown(mech1, new PilotingSkillRollContext(PilotingSkillRollType.StandupAttempt))
            .Returns(new PsrBreakdown { BasePilotingSkill = 4, Modifiers = [] });

        _battleMapViewModel.SelectedUnit = mech1;
        _sut.HandleUnitSelectionFromList(mech1);
        _sut.HandleMovementTypeSelection(MovementType.Walk);
        mech1.SetProne();
        _sut.ResumeMovementAfterFall(mech1.Id);

        mech1.Move(MovementPath.CreateSingleSegmentPath(mech1.Position!), null, isCompleted: true);
        mech1.HasMoved.ShouldBeTrue();

        _battleMapViewModel.SelectedUnit = null;
        _battleMapViewModel.SelectedUnit = mech1;

        _battleMapViewModel.SelectedUnit.ShouldBe(mech1);
    }

    [Fact]
    public void SelectedUnitSetter_DoesNotSelectUnit_WhenItHasAlreadyMoved()
    {
        // Arrange - a friendly unit has already completed its move this phase
        BindViewModelCurrentStateTo(_sut, _battleMapViewModel);
        SetPhase(PhaseNames.Movement);
        SetActivePlayer();
        var mech = _unit1 as Mech;
        mech!.Deploy(new HexPosition(new HexCoordinates(1, 1), HexDirection.Top), null);
        mech.Move(MovementPath.CreateSingleSegmentPath(mech.Position!), null, isCompleted: true);
        mech.HasMoved.ShouldBeTrue();

        // Act
        _battleMapViewModel.SelectedUnit = mech;

        // Assert - a unit cannot be selected for a second move in the same phase
        _battleMapViewModel.SelectedUnit.ShouldBeNull();
    }

    [Fact]
    public void SelectedUnitSetter_DoesNotSelectUnit_WhenItIsDestroyed()
    {
        // Arrange - the unit was destroyed while the lobby/unit list still shows it
        BindViewModelCurrentStateTo(_sut, _battleMapViewModel);
        SetPhase(PhaseNames.Movement);
        SetActivePlayer();
        var mech = _unit1 as Mech;
        mech!.Deploy(new HexPosition(new HexCoordinates(1, 1), HexDirection.Top), null);
        mech.MarkDestroyed();

        // Act
        _battleMapViewModel.SelectedUnit = mech;

        // Assert - a destroyed unit cannot be selected for movement
        _battleMapViewModel.SelectedUnit.ShouldBeNull();
    }

    [Fact]
    public void SelectedUnitSetter_DoesNotSelectUnit_WhenPilotIsDead()
    {
        // Arrange - a structurally intact unit with a dead pilot is out of commission
        BindViewModelCurrentStateTo(_sut, _battleMapViewModel);
        SetPhase(PhaseNames.Movement);
        SetActivePlayer();
        var mech = _unit1 as Mech;
        mech!.Deploy(new HexPosition(new HexCoordinates(1, 1), HexDirection.Top), null);
        var pilot = Substitute.For<IPilot>();
        pilot.IsDead.Returns(true);
        mech.AssignPilot(pilot);

        // Act
        _battleMapViewModel.SelectedUnit = mech;

        // Assert
        _battleMapViewModel.SelectedUnit.ShouldBeNull();
    }

    [Fact]
    public void CanSelectUnit_RejectsOutOfCommissionUnit_AndAllowsDeselection()
    {
        _unit1.AssignPilot(CreateDeadPilot());

        _sut.CanSelectUnit(_unit1).ShouldBeFalse();
        _sut.CanSelectUnit(null).ShouldBeTrue();
    }

    [Fact]
    public void SelectedUnitSetter_KeepsCurrentSelection_WhenRequestedUnitIsOutOfCommission()
    {
        SetPhase(PhaseNames.Movement);
        SetActivePlayer();
        var mech = _unit1 as Mech;
        mech!.Deploy(new HexPosition(new HexCoordinates(1, 1), HexDirection.Top), null);
        var ally = CreateFriendlyAlly(new HexPosition(new HexCoordinates(2, 1), HexDirection.Top));
        ally.AssignPilot(CreateDeadPilot());

        _battleMapViewModel.SelectedUnit = mech;
        _battleMapViewModel.SelectedUnit = ally;

        _battleMapViewModel.SelectedUnit.ShouldBe(mech);
    }

    [Fact]
    public void HandleHexSelection_KeepsCurrentSelection_WhenClickingOutOfCommissionUnitHex()
    {
        SetPhase(PhaseNames.Movement);
        SetActivePlayer();
        var mech = _unit1 as Mech;
        mech!.Deploy(new HexPosition(new HexCoordinates(1, 1), HexDirection.Top), null);
        var ally = CreateFriendlyAlly(new HexPosition(new HexCoordinates(2, 1), HexDirection.Top));
        ally.AssignPilot(CreateDeadPilot());

        _battleMapViewModel.SelectedUnit = mech;
        _sut.HandleHexSelection(_game.BattleMap!.GetHex(ally.Position!.Coordinates)!);

        _battleMapViewModel.SelectedUnit.ShouldBe(mech);
    }

    private IPilot CreateDeadPilot()
    {
        var pilot = Substitute.For<IPilot>();
        pilot.IsDead.Returns(true);
        return pilot;
    }

    private Mech CreateFriendlyAlly(HexPosition position)
    {
        var mechFactory = new MechFactory(_rulesProvider, _componentProvider, _localizationService);
        var allyData = MechFactoryTests.CreateDummyMechData();
        allyData.Id = Guid.NewGuid();
        var ally = mechFactory.Create(allyData);
        ally.AssignPilot(_pilot);
        _player.AddUnit(ally);
        ally.Deploy(position, null);
        return ally;
    }

    [Fact]
    public void StandupWithZeroRemainingMp_CompletesMovement_WithCompletedCommand()
    {
        SetPhase(PhaseNames.Movement);
        SetActivePlayer();

        var lowMpEquipment = new List<ComponentData>
        {
            new()
            {
                Type = MakaMekComponent.Engine,
                Assignments =
                [
                    new LocationSlotAssignment(PartLocation.CenterTorso, 0, 3),
                    new LocationSlotAssignment(PartLocation.CenterTorso, 7, 3)
                ],
                SpecificData = new EngineStateData(EngineType.Fusion, 40)
            }
        };
        var unitData = MechFactoryTests.CreateDummyMechData(lowMpEquipment, true);
        var mech = new MechFactory(_rulesProvider, _componentProvider, _localizationService)
            .Create(unitData);
        mech.AssignPilot(_pilot);
        _player.AddUnit(mech);

        var position = new HexPosition(new HexCoordinates(1, 2), HexDirection.Bottom);
        mech.Deploy(position, null);
        mech.SetProne();

        mech.GetMovementPoints(MovementType.Walk).ShouldBe(2);

        _pilotingSkillCalculator.GetPsrBreakdown(mech, new PilotingSkillRollContext(PilotingSkillRollType.StandupAttempt))
            .Returns(new PsrBreakdown { BasePilotingSkill = 4, Modifiers = [] });

        _sut.HandleUnitSelectionFromList(mech);
        _sut.GetAvailableActions().First(a => a.Label.Contains("Walk")).OnExecute();
        _sut.HandleFacingSelection(HexDirection.Bottom);

        mech.RegisterStandupAttempt(MovementType.Walk);
        mech.StandUp(HexDirection.Bottom);

        _sut.ResumeMovementAfterStandup(mech.Id);

        _game.Received(1).MoveUnit(Arg.Is<MoveUnitCommand>(cmd =>
            cmd.IsCompleted && cmd.MovementType == MovementType.Walk));
    }

    [Fact]
    public void ResumeMovementAfterStandup_LogsWarning_WhenSelectedUnitIsNull_AndUnitNotFound()
    {
        var unitId = Guid.NewGuid();
        var logger = Substitute.For<ILogger>();
        _game.Logger.Returns(logger);

        _sut.ResumeMovementAfterStandup(unitId);

        _sut.CurrentMovementStep.ShouldBe(MovementStep.SelectingUnit);
        logger.Received(1).Log(
            LogLevel.Warning,
            Arg.Any<EventId>(),
            Arg.Any<object>(),
            Arg.Any<Exception>(),
            Arg.Any<Func<object, Exception?, string>>());
    }

    [Fact]
    public void ResumeMovementAfterStandup_FindsUnitFromViewModel_WhenSelectedUnitIsNull()
    {
        SetPhase(PhaseNames.Movement);
        SetActivePlayer();
        var mech = _unit1 as Mech;
        mech!.Deploy(new HexPosition(new HexCoordinates(1, 1), HexDirection.Top), null);
        mech.SetProne();

        _pilotingSkillCalculator.GetPsrBreakdown(mech, new PilotingSkillRollContext(PilotingSkillRollType.StandupAttempt))
            .Returns(new PsrBreakdown { BasePilotingSkill = 4, Modifiers = [] });

        _sut.HandleUnitSelectionFromList(mech);
        _sut.GetAvailableActions().First(a => a.Label.StartsWith("Walk")).OnExecute();
        _sut.HandleFacingSelection(HexDirection.Top);

        // The server confirms the stand-up. The selection and the builder lose the unit, so resuming
        // has to adopt both from the view model.
        mech.RegisterStandupAttempt(MovementType.Walk);
        mech.StandUp(HexDirection.Top);
        _sut.Session.SelectedUnit = null;
        _sut.Session.Builder.Reset();

        _sut.ResumeMovementAfterStandup(mech.Id);

        _sut.CurrentMovementStep.ShouldBe(MovementStep.SelectingTargetHex);
        _battleMapViewModel.SelectedUnit.ShouldBe(mech);

        _sut.HandleHexSelection(_game.BattleMap!.GetHex(new HexCoordinates(1, 2))!);
        _sut.HandleFacingSelection(HexDirection.Top);
        _sut.ExecutePlayerAction();

        _game.Received(1).MoveUnit(Arg.Is<MoveUnitCommand>(cmd => cmd.UnitId == mech.Id));
    }

    [Fact]
    public void ResumeMovementAfterStandup_FindsUnitFromViewModel_WhenSelectedUnitIdDoesNotMatch()
    {
        SetPhase(PhaseNames.Movement);
        SetActivePlayer();
        var mech = _unit1 as Mech;
        mech!.Deploy(new HexPosition(new HexCoordinates(1, 1), HexDirection.Top), null);
        mech.SetProne();

        _pilotingSkillCalculator.GetPsrBreakdown(mech, new PilotingSkillRollContext(PilotingSkillRollType.StandupAttempt))
            .Returns(new PsrBreakdown { BasePilotingSkill = 4, Modifiers = [] });

        _sut.HandleUnitSelectionFromList(mech);
        _sut.GetAvailableActions().First(a => a.Label.StartsWith("Walk")).OnExecute();
        _sut.HandleFacingSelection(HexDirection.Top);

        mech.RegisterStandupAttempt(MovementType.Walk);
        mech.StandUp(HexDirection.Top);
        _sut.Session.SelectedUnit = _unit2;
        _sut.Session.Builder.SetUnit(_unit2);

        _sut.ResumeMovementAfterStandup(mech.Id);

        _sut.CurrentMovementStep.ShouldBe(MovementStep.SelectingTargetHex);
        _battleMapViewModel.SelectedUnit.ShouldBe(mech);

        _sut.HandleHexSelection(_game.BattleMap!.GetHex(new HexCoordinates(1, 2))!);
        _sut.HandleFacingSelection(HexDirection.Top);
        _sut.ExecutePlayerAction();

        _game.Received(1).MoveUnit(Arg.Is<MoveUnitCommand>(cmd => cmd.UnitId == mech.Id));
    }

    [Fact]
    public void HandleUnitSelectionFromList_AfterStandup_KeepsThePostStandupUnitAndStep()
    {
        SetPhase(PhaseNames.Movement);
        SetActivePlayer();
        var mech = _unit1 as Mech;
        mech!.Deploy(new HexPosition(new HexCoordinates(1, 1), HexDirection.Top), null);
        mech.SetProne();

        _pilotingSkillCalculator.GetPsrBreakdown(mech, new PilotingSkillRollContext(PilotingSkillRollType.StandupAttempt))
            .Returns(new PsrBreakdown { BasePilotingSkill = 4, Modifiers = [] });

        _sut.HandleUnitSelectionFromList(mech);
        _sut.GetAvailableActions().First(a => a.Label.StartsWith("Walk")).OnExecute();
        _sut.HandleFacingSelection(HexDirection.Top);
        mech.RegisterStandupAttempt(MovementType.Walk);
        mech.StandUp(HexDirection.Top);
        _sut.ResumeMovementAfterStandup(mech.Id);
        _sut.Session.IsPostStandupMovement.ShouldBeTrue();

        // Act: another unit is picked from the list while the stood-up mech still owns the move.
        _sut.HandleUnitSelectionFromList(_unit2);

        // Assert: the switch is refused, so the post-standup movement is not discarded.
        _sut.Session.SelectedUnit.ShouldBe(mech);
        _sut.CurrentMovementStep.ShouldBe(MovementStep.SelectingTargetHex);
        _sut.Session.IsPostStandupMovement.ShouldBeTrue();
        _sut.CanSelectUnit(_unit2).ShouldBeFalse("the squad bar must not offer a unit that Apply refuses");
        _sut.CanSelectUnit(null).ShouldBeTrue("clearing the selection is still allowed");
    }

    [Fact]
    public void BuilderHasUnitIdAfterStandup_AllowsBuildingCommand()
    {
        SetPhase(PhaseNames.Movement);
        SetActivePlayer();

        var position = new HexPosition(new HexCoordinates(1, 1), HexDirection.Bottom);
        var proneMech = _battleMapViewModel.Units.First() as Mech;
        _pilotingSkillCalculator.GetPsrBreakdown(proneMech!, new PilotingSkillRollContext(PilotingSkillRollType.StandupAttempt))
            .Returns(new PsrBreakdown { BasePilotingSkill = 4, Modifiers = [] });
        proneMech!.Deploy(position, null);
        proneMech.AssignPilot(_pilot);
        proneMech.SetProne();

        _sut.HandleUnitSelectionFromList(proneMech);
        _sut.GetAvailableActions().First(a => a.Label.StartsWith("Walk")).OnExecute();
        _sut.HandleFacingSelection(HexDirection.Bottom);
        proneMech.RegisterStandupAttempt(MovementType.Walk);
        proneMech.StandUp(HexDirection.Bottom);
        _sut.ResumeMovementAfterStandup(proneMech.Id);

        var targetHex = _game.BattleMap!.GetHex(new HexCoordinates(1, 2))!;
        _sut.HandleHexSelection(targetHex);
        _sut.HandleFacingSelection(HexDirection.Top);
        _sut.ExecutePlayerAction();

        _game.Received(1).MoveUnit(Arg.Is<MoveUnitCommand>(cmd =>
            cmd.MovementType == MovementType.Walk && cmd.UnitId == proneMech.Id));
    }

    private static MechFallCommand CreateStandupFallCommand(Mech mech) => new()
    {
        GameOriginId = Guid.NewGuid(),
        UnitId = mech.Id,
        LevelsFallen = 0,
        WasJumping = false,
        DamageData = new FallingDamageData(
            HexDirection.Top,
            new HitLocationsData([], 0),
            new DiceResult(1),
            HitDirection.Front),
        FallPilotingSkillRoll = new PilotingSkillRollData
        {
            RollContext = new PilotingSkillRollContext(PilotingSkillRollType.StandupAttempt),
            DiceResults = [2, 3],
            IsSuccessful = false,
            PsrBreakdown = new PsrBreakdown { BasePilotingSkill = 4, Modifiers = [] }
        }
    };

    private void ApplyFailedStandupFall(Mech mech)
    {
        // mirrors BaseGame.OnMechFalling for a failed standup attempt
        mech.RegisterStandupAttempt();
        mech.ApplyFall(CreateStandupFallCommand(mech));
    }

    [Fact]
    public void ResumeMovementAfterFall_FailedStandupSequence_ShouldResumeWithoutThrowing()
    {
        SetPhase(PhaseNames.Movement);
        SetActivePlayer();
        var position = new HexPosition(new HexCoordinates(1, 1), HexDirection.Bottom);
        var mech = _battleMapViewModel.Units.First() as Mech;
        mech!.Deploy(position, null);
        mech.AssignPilot(_pilot);
        mech.SetProne();
        _pilotingSkillCalculator.GetPsrBreakdown(mech, new PilotingSkillRollContext(PilotingSkillRollType.StandupAttempt))
            .Returns(new PsrBreakdown { BasePilotingSkill = 4, Modifiers = [] });

        _sut.HandleUnitSelectionFromList(mech);
        _sut.GetAvailableActions().First(a => a.Label.StartsWith("Walk")).OnExecute();
        _sut.HandleFacingSelection(HexDirection.BottomLeft);
        _game.Received(1).TryStandupUnit(Arg.Any<TryStandupCommand>());

        ApplyFailedStandupFall(mech);

        Should.NotThrow(() => _sut.ResumeMovementAfterFall(mech.Id));
        _sut.CurrentMovementStep.ShouldBe(MovementStep.SelectingMovementType);
        mech.IsProne.ShouldBeTrue();
    }

    [Fact]
    public void ResumeMovementAfterFall_RepeatedFalls_ShouldResumeWithoutThrowing()
    {
        SetPhase(PhaseNames.Movement);
        SetActivePlayer();
        var mech = _unit1 as Mech;
        mech!.Deploy(new HexPosition(new HexCoordinates(1, 1), HexDirection.Top), null);
        mech.AssignPilot(_pilot);
        mech.SetProne();
        _pilotingSkillCalculator.GetPsrBreakdown(mech, new PilotingSkillRollContext(PilotingSkillRollType.StandupAttempt))
            .Returns(new PsrBreakdown { BasePilotingSkill = 4, Modifiers = [] });

        // fall #1 during movement
        _sut.HandleUnitSelectionFromList(mech);
        _sut.HandleMovementTypeSelection(MovementType.Walk);
        _sut.ResumeMovementAfterFall(mech.Id);
        _sut.CurrentMovementStep.ShouldBe(MovementStep.SelectingMovementType);

        // standup attempt fails -> fall #2
        _sut.GetAvailableActions().First(a => a.Label.StartsWith("Walk")).OnExecute();
        _sut.HandleFacingSelection(HexDirection.Bottom);
        _game.Received(1).TryStandupUnit(Arg.Any<TryStandupCommand>());

        ApplyFailedStandupFall(mech);

        Should.NotThrow(() => _sut.ResumeMovementAfterFall(mech.Id));
        _sut.CurrentMovementStep.ShouldBe(MovementStep.SelectingMovementType);
    }

    [Fact]
    public void ResumeMovementAfterFall_ShouldNotThrow_WhenMovementStateWasRecreatedAfterStandup()
    {
        SetPhase(PhaseNames.Movement);
        SetActivePlayer();
        var mech = _battleMapViewModel.Units.First() as Mech;
        mech!.Deploy(new HexPosition(new HexCoordinates(1, 1), HexDirection.Bottom), null);
        mech.AssignPilot(_pilot);
        mech.SetProne();
        _pilotingSkillCalculator.GetPsrBreakdown(mech, new PilotingSkillRollContext(PilotingSkillRollType.StandupAttempt))
            .Returns(new PsrBreakdown { BasePilotingSkill = 4, Modifiers = [] });

        _sut.HandleUnitSelectionFromList(mech);
        _sut.GetAvailableActions().First(a => a.Label.StartsWith("Walk")).OnExecute();
        _sut.HandleFacingSelection(HexDirection.BottomLeft);

        // a phase-step refresh replaced the state: no selected unit, no movement path
        ApplyFailedStandupFall(mech);
        var freshState = new MovementState(MovementSession.Create(_battleMapViewModel, null, new MovementAttackCoordinator(_battleMapViewModel)));
        BindViewModelCurrentStateTo(freshState, _battleMapViewModel);

        Should.NotThrow(() => freshState.ResumeMovementAfterFall(mech.Id));
        freshState.CurrentMovementStep.ShouldBe(MovementStep.SelectingMovementType);
        _battleMapViewModel.SelectedUnit.ShouldBe(mech);
    }

    [Fact]
    public void ResumeMovementAfterFall_ShouldIgnoreFall_WhenUnitBelongsToAnotherPlayer()
    {
        SetPhase(PhaseNames.Movement);
        SetActivePlayer();
        var mechFactory = new MechFactory(_rulesProvider, _componentProvider, _localizationService);
        var allyData = MechFactoryTests.CreateDummyMechData();
        allyData.Id = Guid.NewGuid();
        var foreignMech = mechFactory.Create(allyData);
        foreignMech.Deploy(new HexPosition(new HexCoordinates(1, 1), HexDirection.Bottom), null);
        foreignMech.SetProne();
        var foreignPlayer = new Player(Guid.NewGuid(), "Player2", PlayerControlType.Human);
        foreignPlayer.AddUnit(foreignMech);
        _game.Players.Returns(new List<IPlayer> { _player, foreignPlayer });
        _game.AlivePlayers.Returns(new List<IPlayer> { _player, foreignPlayer });

        var freshState = new MovementState(MovementSession.Create(_battleMapViewModel, null, new MovementAttackCoordinator(_battleMapViewModel)));
        BindViewModelCurrentStateTo(freshState, _battleMapViewModel);

        Should.NotThrow(() => freshState.ResumeMovementAfterFall(foreignMech.Id));
        freshState.CurrentMovementStep.ShouldBe(MovementStep.SelectingUnit);
        ((IUiState)freshState).SelectedUnit.ShouldBe(null);
    }

    [Fact]
    public void ResumeMovementAfterFall_ShouldNotMoveTheUnit_WhenActivePlayerIsLocalBot()
    {
        // Arrange - the bot's mech falls and cannot stand up; the bot, not the UI, finishes its move
        var botMech = MakeActiveOtherPlayersProneMech(PlayerControlType.Bot, isLocal: true);
        botMech.Shutdown(new ShutdownData { Reason = ShutdownReason.Voluntary, Turn = 1 });
        botMech.CanStandup().ShouldBeFalse();

        // Act
        _sut.ResumeMovementAfterFall(botMech.Id);

        // Assert
        _game.DidNotReceive().MoveUnit(Arg.Any<MoveUnitCommand>());
        _sut.CurrentMovementStep.ShouldBe(MovementStep.SelectingUnit);
        ((IUiState)_sut).SelectedUnit.ShouldBeNull();
    }

    [Fact]
    public void ResumeMovementAfterFall_ShouldNotOfferMovementChoices_WhenActivePlayerIsLocalBot()
    {
        // Arrange - the bot's mech falls but can try to stand up again
        var botMech = MakeActiveOtherPlayersProneMech(PlayerControlType.Bot, isLocal: true);
        botMech.CanStandup().ShouldBeTrue();

        // Act
        _sut.ResumeMovementAfterFall(botMech.Id);

        // Assert - the human is not handed the bot's unit
        _sut.CurrentMovementStep.ShouldBe(MovementStep.SelectingUnit);
        ((IUiState)_sut).SelectedUnit.ShouldBeNull();
    }

    [Fact]
    public void ResumeMovementAfterFall_ShouldIgnoreFall_WhenActivePlayerIsRemote()
    {
        // Arrange - on a LAN client the active player is a human playing on another machine
        var remoteMech = MakeActiveOtherPlayersProneMech(PlayerControlType.Human, isLocal: false);

        // Act
        _sut.ResumeMovementAfterFall(remoteMech.Id);

        // Assert
        _game.DidNotReceive().MoveUnit(Arg.Any<MoveUnitCommand>());
        _sut.CurrentMovementStep.ShouldBe(MovementStep.SelectingUnit);
        ((IUiState)_sut).SelectedUnit.ShouldBeNull();
    }

    [Fact]
    public void ResumeMovementAfterStandup_ShouldIgnoreStandup_WhenActivePlayerIsLocalBot()
    {
        // Arrange - the bot's mech stands up; the bot continues its own move
        var botMech = MakeActiveOtherPlayersProneMech(PlayerControlType.Bot, isLocal: true);
        botMech.RegisterStandupAttempt(MovementType.Walk);
        botMech.StandUp(HexDirection.Top);

        // Act
        _sut.ResumeMovementAfterStandup(botMech.Id);

        // Assert
        _game.DidNotReceive().MoveUnit(Arg.Any<MoveUnitCommand>());
        _sut.CurrentMovementStep.ShouldBe(MovementStep.SelectingUnit);
        ((IUiState)_sut).SelectedUnit.ShouldBeNull();
    }

    [Fact]
    public void ResumeMovementAfterFall_ShouldResumeTheHumansOwnFall_WhilePresentationIsCatchingUp()
    {
        // Arrange - the fall can arrive while animations are still playing back
        SetPhase(PhaseNames.Movement);
        SetActivePlayer();
        var mech = (Mech)_unit1;
        mech.Deploy(new HexPosition(new HexCoordinates(1, 1), HexDirection.Top), null);
        mech.SetProne();
        _sut.HandleUnitSelectionFromList(mech);
        _sut.HandleMovementTypeSelection(MovementType.Walk);
        BeginCatchingUp();

        // Act
        _sut.ResumeMovementAfterFall(mech.Id);

        // Assert - the human's own unit is still resumed
        _sut.CurrentMovementStep.ShouldBe(MovementStep.SelectingMovementType);
        ((IUiState)_sut).SelectedUnit.ShouldBe(mech);

        EndCatchingUp();
    }

    /// <summary>
    /// Makes a second player the active one, owning a deployed prone mech, and returns that mech.
    /// </summary>
    private Mech MakeActiveOtherPlayersProneMech(PlayerControlType controlType, bool isLocal)
    {
        var mechFactory = new MechFactory(_rulesProvider, _componentProvider, _localizationService);
        var mechData = MechFactoryTests.CreateDummyMechData();
        mechData.Id = Guid.NewGuid();
        var mech = mechFactory.Create(mechData);
        mech.AssignPilot(_pilot);
        mech.Deploy(new HexPosition(new HexCoordinates(1, 3), HexDirection.Top), null);
        mech.SetProne();

        var otherPlayer = new Player(Guid.NewGuid(), "Other player", controlType);
        otherPlayer.AddUnit(mech);
        _game.Players.Returns(new List<IPlayer> { _player, otherPlayer });
        _game.AlivePlayers.Returns(new List<IPlayer> { _player, otherPlayer });
        _game.LocalPlayers.Returns(isLocal
            ? new List<Guid> { _player.Id, otherPlayer.Id }
            : new List<Guid> { _player.Id });
        _game.TurnPhase.Returns(PhaseNames.Movement);
        _game.PhaseStepState.Returns(new PhaseStepState(PhaseNames.Movement, otherPlayer, 1));
        _game.CanActivePlayerAct.Returns(isLocal);
        return mech;
    }

    [Fact]
    public void ResumeMovementAfterFall_ShouldCompleteMovement_WhenFalledMechIsNotProne()
    {
        SetPhase(PhaseNames.Movement);
        SetActivePlayer();
        var mech = _unit1 as Mech;
        mech!.Deploy(new HexPosition(new HexCoordinates(1, 1), HexDirection.Top), null);

        _sut.HandleUnitSelectionFromList(mech);
        _sut.HandleMovementTypeSelection(MovementType.Walk);

        Should.NotThrow(() => _sut.ResumeMovementAfterFall(mech.Id));
        _sut.CurrentMovementStep.ShouldBe(MovementStep.Completed);
    }

    [Fact]
    public void ResumeMovementAfterFall_ShouldLogAndIgnoreUnit_WhenSelectedUnitIsNotMech()
    {
        // Arrange: a controlled unit that is not a Mech cannot continue a fallen movement.
        var logger = Substitute.For<ILogger>();
        _game.Logger.Returns(logger);
        var nonMech = Substitute.For<IUnit>();
        nonMech.Id.Returns(Guid.NewGuid());
        nonMech.Owner.Returns(_player);
        _sut.Session.SelectedUnit = nonMech;

        // Act
        _sut.ResumeMovementAfterFall(nonMech.Id);

        // Assert
        _sut.CurrentMovementStep.ShouldBe(MovementStep.SelectingUnit);
        logger.Received(1).Log(
            LogLevel.Warning,
            Arg.Any<EventId>(),
            Arg.Any<object>(),
            Arg.Any<Exception>(),
            Arg.Any<Func<object, Exception?, string>>());
    }

    // --- Charge and DFA declarations ---

    private HexPosition DeployChargePair()
    {
        SetPhase(PhaseNames.Movement);
        SetActivePlayer();

        var attackerPosition = new HexPosition(new HexCoordinates(1, 2), HexDirection.Bottom);
        var targetPosition = new HexPosition(new HexCoordinates(1, 4), HexDirection.Top);
        _unit1.Deploy(attackerPosition, null);
        _unit2.Deploy(targetPosition, null);

        // A legal Charge/DFA target must already have completed its movement.
        _unit2.Move(MovementPath.CreateSingleSegmentPath(targetPosition), null);

        return targetPosition;
    }

    private void SelectAttackerAndMovementType(MovementType movementType)
    {
        _sut.HandleUnitSelectionFromList(_unit1);
        _sut.HandleMovementTypeSelection(movementType);
    }

    [Fact]
    public void HandleHexSelection_OpeningCharge_ShowsMovementAttackDeclaration()
    {
        // Arrange
        var targetPosition = DeployChargePair();
        _game.PhysicalAttackCalculator.Returns(new PhysicalAttackCalculator(_rulesProvider));
        SelectAttackerAndMovementType(MovementType.Walk);

        // Act
        _sut.HandleHexSelection(new Hex(targetPosition.Coordinates));

        // Assert
        _battleMapViewModel.Highlights.Has<AttackReachableHighlight>(targetPosition.Coordinates)
            .ShouldBeTrue();
        _sut.CurrentMovementStep.ShouldBe(MovementStep.ConfirmMovementAttack);
        _sut.IsDeclarationOpen.ShouldBeTrue();
        _sut.DeclarationAttacker.ShouldBe(_unit1);
        _sut.DeclarationTarget.ShouldBe(_unit2);
        var option = _sut.DeclarationOptions.ShouldHaveSingleItem();
        option.AttackType.ShouldBe(PhysicalAttackType.Charge);
        option.LimbOptions.ShouldBeEmpty();
        option.IsEnabled.ShouldBeTrue();
        option.TargetNumber.ShouldNotBeNull();
        option.AttackPossibilityDescription.ShouldContain("Hexes moved before entering the target hex");
        _battleMapViewModel.IsPhysicalAttackDeclarationVisible.ShouldBeTrue();
        _battleMapViewModel.PhysicalAttackTarget.ShouldBe(_unit2);
        _battleMapViewModel.PhysicalAttackOptions.ShouldHaveSingleItem();
        _battleMapViewModel.Attacker.ShouldBe(_unit1);
    }

    [Fact]
    public void HandleUnitSelectionFromList_WhileDeclarationPending_KeepsTheDeclarationAndUnit()
    {
        // Arrange
        var targetPosition = DeployChargePair();
        _game.PhysicalAttackCalculator.Returns(new PhysicalAttackCalculator(_rulesProvider));
        SelectAttackerAndMovementType(MovementType.Walk);
        _sut.HandleHexSelection(new Hex(targetPosition.Coordinates));
        _sut.IsDeclarationOpen.ShouldBeTrue();

        // Act: another unit is picked from the list while the Charge is pending.
        _sut.HandleUnitSelectionFromList(_unit2);

        // Assert: the declaration owns the attacker, so the switch is refused.
        _sut.Session.SelectedUnit.ShouldBe(_unit1);
        _sut.CurrentMovementStep.ShouldBe(MovementStep.ConfirmMovementAttack);
        _sut.IsDeclarationOpen.ShouldBeTrue();
        _sut.DeclarationTarget.ShouldBe(_unit2);
    }

    [Fact]
    public void ExecutePlayerAction_ConfirmingCharge_SendsMoveUnitWithChargeDeclaration()
    {
        // Arrange
        var targetPosition = DeployChargePair();
        _game.PhysicalAttackCalculator.Returns(new PhysicalAttackCalculator(_rulesProvider));
        MoveUnitCommand? sent = null;
        _game.MoveUnit(Arg.Do<MoveUnitCommand>(command => sent = command));
        SelectAttackerAndMovementType(MovementType.Walk);
        _sut.HandleHexSelection(new Hex(targetPosition.Coordinates));
        _sut.CanExecutePlayerAction.ShouldBeTrue();
        _sut.PlayerActionLabel.ShouldBe("Declare Charge");

        // Act
        _sut.ExecutePlayerAction();

        // Assert
        sent.ShouldNotBeNull();
        var move = sent.Value;
        move.UnitId.ShouldBe(_unit1.Id);
        move.MovementType.ShouldBe(MovementType.Walk);
        move.MovementPath[^1].To.Coordinates.ShouldBe(new HexCoordinateData(targetPosition.Coordinates.Q,
            targetPosition.Coordinates.R));
        move.Declaration.ShouldNotBeNull();
        var declaration = move.Declaration!;
        declaration.AttackType.ShouldBe(PhysicalAttackType.Charge);
        declaration.TargetId.ShouldBe(_unit2.Id);
        declaration.AttackerLimbs.ShouldBeEmpty();

        _sut.CurrentMovementStep.ShouldBe(MovementStep.Completed);
        _sut.CanExecutePlayerAction.ShouldBeFalse();
        _sut.IsDeclarationOpen.ShouldBeFalse();
    }

    [Fact]
    public void ExecutePlayerAction_ConfirmingDfa_SendsMoveUnitWithDfaDeclaration()
    {
        // Arrange
        var targetPosition = DeployChargePair();
        _game.PhysicalAttackCalculator.Returns(new PhysicalAttackCalculator(_rulesProvider));
        MoveUnitCommand? sent = null;
        _game.MoveUnit(Arg.Do<MoveUnitCommand>(command => sent = command));
        SelectAttackerAndMovementType(MovementType.Jump);
        _sut.HandleHexSelection(new Hex(targetPosition.Coordinates));
        _sut.PlayerActionLabel.ShouldBe("Declare Death From Above");

        // Act
        _sut.ExecutePlayerAction();

        // Assert
        sent.ShouldNotBeNull();
        var move = sent.Value;
        move.MovementType.ShouldBe(MovementType.Jump);
        move.Declaration.ShouldNotBeNull();
        move.Declaration!.AttackType.ShouldBe(PhysicalAttackType.DFA);
        move.Declaration.TargetId.ShouldBe(_unit2.Id);
    }

    [Fact]
    public void HandleHexSelection_WhileDeclarationIsPending_DoesNotContinueMovement()
    {
        // Arrange
        var targetPosition = DeployChargePair();
        _game.PhysicalAttackCalculator.Returns(new PhysicalAttackCalculator(_rulesProvider));
        SelectAttackerAndMovementType(MovementType.Walk);
        _sut.HandleHexSelection(new Hex(targetPosition.Coordinates));
        _sut.CurrentMovementStep.ShouldBe(MovementStep.ConfirmMovementAttack);

        // Act: an ordinary reachable hex must not advance the move while the attack is pending.
        _sut.HandleHexSelection(new Hex(new HexCoordinates(2, 2)));

        // Assert
        _sut.CurrentMovementStep.ShouldBe(MovementStep.ConfirmMovementAttack);
        _sut.DeclarationTarget.ShouldBe(_unit2);
        _battleMapViewModel.SelectedUnit.ShouldBe(_unit1);
    }

    [Fact]
    public void CloseDeclaration_AfterMovementAttack_RestoresTargetSelection()
    {
        // Arrange
        var targetPosition = DeployChargePair();
        _game.PhysicalAttackCalculator.Returns(new PhysicalAttackCalculator(_rulesProvider));
        SelectAttackerAndMovementType(MovementType.Walk);
        _sut.HandleHexSelection(new Hex(targetPosition.Coordinates));
        _sut.IsDeclarationOpen.ShouldBeTrue();

        // Act
        _sut.CloseDeclaration();

        // Assert
        _sut.CurrentMovementStep.ShouldBe(MovementStep.SelectingTargetHex);
        _sut.IsDeclarationOpen.ShouldBeFalse();
        _sut.DeclarationTarget.ShouldBeNull();
        _sut.DeclarationOptions.ShouldBeEmpty();
        _battleMapViewModel.IsPhysicalAttackDeclarationVisible.ShouldBeFalse();
        _battleMapViewModel.SelectedUnit.ShouldBe(_unit1);
        _sut.CanExecutePlayerAction.ShouldBeFalse();
        _battleMapViewModel.Highlights.Has<AttackReachableHighlight>(targetPosition.Coordinates)
            .ShouldBeTrue();
    }

    [Fact]
    public void CloseDeclaration_AfterChargeFromPartialPath_RestoresThePartialMove()
    {
        // Arrange
        var targetPosition = DeployChargePair();
        _game.PhysicalAttackCalculator.Returns(new PhysicalAttackCalculator(_rulesProvider));
        MoveUnitCommand? sent = null;
        _game.MoveUnit(Arg.Do<MoveUnitCommand>(command => sent = command));
        SelectAttackerAndMovementType(MovementType.Walk);

        var waypoint = new Hex(new HexCoordinates(1, 3));
        _sut.HandleHexSelection(waypoint);
        _sut.HandleFacingSelection(HexDirection.Top);
        _sut.CurrentMovementStep.ShouldBe(MovementStep.ConfirmMovement);

        _sut.HandleHexSelection(new Hex(targetPosition.Coordinates));
        _sut.IsDeclarationOpen.ShouldBeTrue();

        // Act
        _sut.CloseDeclaration();

        // Assert: the partial move is still active, so it stays visible and confirmable.
        _sut.CurrentMovementStep.ShouldBe(MovementStep.ConfirmMovement);
        _battleMapViewModel.MovementPath.ShouldNotBeNull();
        _battleMapViewModel.MovementPath.Last().To.Coordinates.ShouldBe(waypoint.Coordinates);
        _battleMapViewModel.IsDirectionSelectorVisible.ShouldBeTrue();
        _battleMapViewModel.AvailableDirections.ShouldNotBeNull();
        _battleMapViewModel.AvailableDirections!.ShouldContain(HexDirection.Top);
        _battleMapViewModel.Highlights.Has<AttackReachableHighlight>(targetPosition.Coordinates)
            .ShouldBeTrue();

        // The confirm action still completes the partial move.
        _sut.ExecutePlayerAction();
        sent.ShouldNotBeNull();
        sent.Value.Declaration.ShouldBeNull();
        sent.Value.MovementPath[^1].To.Coordinates.ShouldBe(
            new HexCoordinateData(waypoint.Coordinates.Q, waypoint.Coordinates.R));
        _sut.CurrentMovementStep.ShouldBe(MovementStep.Completed);
    }

    [Fact]
    public void ConfirmMovement_AfterCancelledChargeFromSelectingDirection_ConfirmsThePartialMove()
    {
        // Arrange
        var targetPosition = DeployChargePair();
        _game.PhysicalAttackCalculator.Returns(new PhysicalAttackCalculator(_rulesProvider));
        MoveUnitCommand? sent = null;
        _game.MoveUnit(Arg.Do<MoveUnitCommand>(command => sent = command));
        SelectAttackerAndMovementType(MovementType.Walk);

        var waypoint = new Hex(new HexCoordinates(1, 3));
        _sut.HandleHexSelection(waypoint);
        _sut.HandleFacingSelection(HexDirection.Top);
        _sut.CurrentMovementStep.ShouldBe(MovementStep.ConfirmMovement);

        // Select another hex without confirming its facing, then open and cancel a charge from
        // there: the restored direction selector belongs to the partial move, not to that hex.
        _sut.HandleHexSelection(new Hex(new HexCoordinates(2, 3)));
        _sut.CurrentMovementStep.ShouldBe(MovementStep.SelectingDirection);
        _sut.HandleHexSelection(new Hex(targetPosition.Coordinates));
        _sut.IsDeclarationOpen.ShouldBeTrue();
        _sut.CloseDeclaration();
        _sut.CurrentMovementStep.ShouldBe(MovementStep.ConfirmMovement);

        // Act
        _sut.ExecutePlayerAction();

        // Assert: the confirmed move is the partial path to the waypoint.
        sent.ShouldNotBeNull();
        sent.Value.Declaration.ShouldBeNull();
        sent.Value.MovementPath[^1].To.Coordinates.ShouldBe(
            new HexCoordinateData(waypoint.Coordinates.Q, waypoint.Coordinates.R));
        _sut.CurrentMovementStep.ShouldBe(MovementStep.Completed);
    }

    [Fact]
    public void HandleFacingSelection_AfterJump_ClearsStaleMovementAttackHighlights()
    {
        // Arrange
        var targetPosition = DeployChargePair();
        _game.PhysicalAttackCalculator.Returns(new PhysicalAttackCalculator(_rulesProvider));
        SelectAttackerAndMovementType(MovementType.Jump);
        _battleMapViewModel.Highlights.Has<AttackReachableHighlight>(targetPosition.Coordinates)
            .ShouldBeTrue();

        // Act: a jump is a single leg, so reachability is not recomputed from the landing hex.
        _sut.HandleHexSelection(new Hex(new HexCoordinates(1, 3)));
        _sut.HandleFacingSelection(HexDirection.Top);

        // Assert
        _sut.CurrentMovementStep.ShouldBe(MovementStep.ConfirmMovement);
        _battleMapViewModel.Highlights.Has<AttackReachableHighlight>(targetPosition.Coordinates)
            .ShouldBeFalse();
        _sut.IsDeclarationOpen.ShouldBeFalse();
    }

    [Fact]
    public void HandleHexSelection_ClickingIneligibleEnemy_DoesNotResetTheMovement()
    {
        // Arrange: the target has not moved yet, so it cannot be charged.
        SetPhase(PhaseNames.Movement);
        SetActivePlayer();
        _unit1.Deploy(new HexPosition(new HexCoordinates(1, 2), HexDirection.Bottom), null);
        var targetPosition = new HexPosition(new HexCoordinates(1, 3), HexDirection.Top);
        _unit2.Deploy(targetPosition, null);
        _game.PhysicalAttackCalculator.Returns(new PhysicalAttackCalculator(_rulesProvider));
        SelectAttackerAndMovementType(MovementType.Walk);

        // Act
        _sut.HandleHexSelection(new Hex(targetPosition.Coordinates));

        // Assert
        _sut.CurrentMovementStep.ShouldBe(MovementStep.SelectingTargetHex);
        _battleMapViewModel.SelectedUnit.ShouldBe(_unit1);
        _sut.IsDeclarationOpen.ShouldBeFalse();
        _battleMapViewModel.Highlights.Has<AttackReachableHighlight>(targetPosition.Coordinates)
            .ShouldBeFalse();
    }

    [Fact]
    public void HandleHexSelection_ClickingAnUnreachableEmptyHex_StillResetsTheMovement()
    {
        // Arrange
        DeployChargePair();
        _game.PhysicalAttackCalculator.Returns(new PhysicalAttackCalculator(_rulesProvider));
        SelectAttackerAndMovementType(MovementType.Walk);

        // Act: a hex far outside the reachable area and with no enemy on it.
        _sut.HandleHexSelection(new Hex(new HexCoordinates(9, 9)));

        // Assert
        _sut.CurrentMovementStep.ShouldBe(MovementStep.SelectingUnit);
        _battleMapViewModel.SelectedUnit.ShouldBeNull();
    }

    [Fact]
    public void ConfirmMovementAttack_RevalidatesAndCancels_WhenTheTargetIsNoLongerLegal()
    {
        // Arrange
        var targetPosition = DeployChargePair();
        _game.PhysicalAttackCalculator.Returns(new PhysicalAttackCalculator(_rulesProvider));
        MoveUnitCommand? sent = null;
        _game.MoveUnit(Arg.Do<MoveUnitCommand>(command => sent = command));
        SelectAttackerAndMovementType(MovementType.Walk);
        _sut.HandleHexSelection(new Hex(targetPosition.Coordinates));

        // The target has not completed its movement any more before the player confirms.
        _unit2.ResetTurnState();

        // Act
        _sut.ExecutePlayerAction();

        // Assert
        sent.ShouldBeNull();
        _sut.CurrentMovementStep.ShouldBe(MovementStep.SelectingTargetHex);
        _sut.IsDeclarationOpen.ShouldBeFalse();
    }

    [Fact]
    public void Declaration_ExposesTheConfirmAction_ThatSubmitsTheCharge()
    {
        // Arrange
        var targetPosition = DeployChargePair();
        _game.PhysicalAttackCalculator.Returns(new PhysicalAttackCalculator(_rulesProvider));
        MoveUnitCommand? sent = null;
        _game.MoveUnit(Arg.Do<MoveUnitCommand>(command => sent = command));
        SelectAttackerAndMovementType(MovementType.Walk);
        _sut.HandleHexSelection(new Hex(targetPosition.Coordinates));
        _sut.CurrentMovementStep.ShouldBe(MovementStep.ConfirmMovementAttack);

        // Assert: the action panel prompts for the pending declaration and offers its confirmation.
        _sut.ActionLabel.ShouldBe("Confirm or cancel the attack declaration");
        var action = _sut.GetAvailableActions().ShouldHaveSingleItem();
        action.Label.ShouldBe("Declare Charge");

        // Act
        action.OnExecute();

        // Assert
        sent.ShouldNotBeNull();
        sent.Value.Declaration.ShouldNotBeNull();
        sent.Value.Declaration!.AttackType.ShouldBe(PhysicalAttackType.Charge);
        sent.Value.Declaration.TargetId.ShouldBe(_unit2.Id);
    }

    [Fact]
    public void HandleHexSelection_ClickingAnotherCandidate_SwitchesThePendingDeclaration()
    {
        // Arrange: place a second legal target right next to the attacker.
        var targetPosition = DeployChargePair();
        var thirdData = MechFactoryTests.CreateDummyMechData();
        thirdData.Id = Guid.NewGuid();
        var thirdEnemy = new MechFactory(_rulesProvider, _componentProvider, _localizationService)
            .Create(thirdData);
        var thirdPosition = new HexPosition(new HexCoordinates(1, 1), HexDirection.Top);
        thirdEnemy.Deploy(thirdPosition, null);
        thirdEnemy.Move(MovementPath.CreateSingleSegmentPath(thirdPosition), null);
        _game.Players[1].ShouldBeOfType<Player>().AddUnit(thirdEnemy);

        _game.PhysicalAttackCalculator.Returns(new PhysicalAttackCalculator(_rulesProvider));
        SelectAttackerAndMovementType(MovementType.Walk);
        _sut.HandleHexSelection(new Hex(targetPosition.Coordinates));
        _sut.DeclarationTarget.ShouldBe(_unit2);

        // Act
        _sut.HandleHexSelection(new Hex(thirdPosition.Coordinates));

        // Assert
        _sut.CurrentMovementStep.ShouldBe(MovementStep.ConfirmMovementAttack);
        _sut.IsDeclarationOpen.ShouldBeTrue();
        _sut.DeclarationTarget.ShouldBe(thirdEnemy);
        _sut.DeclarationOptions.ShouldHaveSingleItem().AttackType.ShouldBe(PhysicalAttackType.Charge);
    }

    [Fact]
    public void MovementAttackCandidates_IncludeATargetWhoseHexIsProhibitedForPathfinding()
    {
        // Arrange: a state created after deployment treats enemy hexes as prohibited for pathfinding.
        var targetPosition = DeployChargePair();
        _game.PhysicalAttackCalculator.Returns(new PhysicalAttackCalculator(_rulesProvider));
        var freshState = new MovementState(MovementSession.Create(_battleMapViewModel, null, new MovementAttackCoordinator(_battleMapViewModel)));
        BindViewModelCurrentStateTo(freshState, _battleMapViewModel);

        // Act
        freshState.HandleUnitSelectionFromList(_unit1);
        freshState.HandleMovementTypeSelection(MovementType.Walk);

        // Assert: the target's own hex is excluded from the prohibited set, so the charge stays legal.
        _battleMapViewModel.Highlights.Has<AttackReachableHighlight>(targetPosition.Coordinates)
            .ShouldBeTrue();
        freshState.HandleHexSelection(new Hex(targetPosition.Coordinates));
        freshState.DeclarationTarget.ShouldBe(_unit2);
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public void FindMovementAttackCandidates_WithoutUnitOrPath_ReturnsNoCandidates(bool nullUnit, bool nullPath)
    {
        // Arrange
        var path = nullPath
            ? null
            : MovementPath.CreateSingleSegmentPath(new HexPosition(new HexCoordinates(1, 1), HexDirection.Top));
        var board = new MovementBoard(new HashSet<HexCoordinates>(), new HashSet<HexCoordinates>());

        // Act
        var candidates = MovementAttackCoordinator.FindCandidates(
            _game, nullUnit ? null : _unit1, path, board, MovementType.Walk, 5);

        // Assert
        candidates.ShouldBeEmpty();
    }

    [Fact]
    public void FindMovementAttackCandidates_ForAMovementWithoutAnAttack_ReturnsNoCandidates()
    {
        // Arrange
        var path = MovementPath.CreateSingleSegmentPath(new HexPosition(new HexCoordinates(1, 1), HexDirection.Top));
        var board = new MovementBoard(new HashSet<HexCoordinates>(), new HashSet<HexCoordinates>());

        // Act
        var candidates = MovementAttackCoordinator.FindCandidates(
            _game, _unit1, path, board, MovementType.StandingStill, 0);

        // Assert
        candidates.ShouldBeEmpty();
    }

    [Fact]
    public void ClearHighlights_RemovesTheAttackHighlightsOfTheCandidates()
    {
        // Arrange
        var coordinates = new HexCoordinates(1, 4);
        var position = new HexPosition(coordinates, HexDirection.Top);
        _unit2.Deploy(position, null);
        _battleMapViewModel.HighlightCoordinates(
            new HashSet<HexCoordinates> { coordinates },
            new AttackReachableHighlight(["Charge"]));
        _battleMapViewModel.Highlights.Has<AttackReachableHighlight>(coordinates).ShouldBeTrue();

        var candidate = new MovementAttackCandidate(
            _unit2,
            MovementPath.CreateSingleSegmentPath(position),
            new PhysicalAttackDeclarationData
            {
                AttackType = PhysicalAttackType.Charge,
                AttackerLimbs = [],
                TargetId = _unit2.Id
            });

        // Act
        new MovementAttackCoordinator(_battleMapViewModel)
            .ClearHighlights(new Dictionary<IUnit, MovementAttackCandidate> { [_unit2] = candidate });

        // Assert
        _battleMapViewModel.Highlights.Has<AttackReachableHighlight>(coordinates).ShouldBeFalse();
    }

    [Fact]
    public void GetActionLabel_WithoutAMovementAttackType_ReturnsTheConfirmLabel()
    {
        // Act
        var label = new MovementAttackCoordinator(_battleMapViewModel).GetActionLabel(null);

        // Assert
        label.ShouldBe("Confirm or cancel the attack declaration");
    }

    [Fact]
    public void UpdateCandidates_WithoutGame_ClearsTheCandidates()
    {
        // Arrange
        _sut.Session.AttackCandidates = new Dictionary<IUnit, MovementAttackCandidate>
        {
            [_unit2] = new MovementAttackCandidate(
                _unit2,
                MovementPath.CreateSingleSegmentPath(new HexPosition(new HexCoordinates(1, 1), HexDirection.Top)),
                new PhysicalAttackDeclarationData
                {
                    AttackType = PhysicalAttackType.Charge,
                    AttackerLimbs = [],
                    TargetId = _unit2.Id
                })
        };
        _battleMapViewModel.Game = null;

        // Act
        MovementDeclarationController.UpdateCandidates(
            _sut.Session,
            new MovementAttackCoordinator(_battleMapViewModel),
            [MovementPath.CreateSingleSegmentPath(
                new HexPosition(new HexCoordinates(1, 1), HexDirection.Top), MovementType.Walk)]);

        // Assert
        _sut.Session.AttackCandidates.ShouldBeEmpty();
    }

    [Fact]
    public void ClearHighlighting_ClearsTheAttackCandidates()
    {
        // Arrange
        _sut.Session.AttackCandidates = new Dictionary<IUnit, MovementAttackCandidate>
        {
            [_unit2] = new MovementAttackCandidate(
                _unit2,
                MovementPath.CreateSingleSegmentPath(new HexPosition(new HexCoordinates(1, 1), HexDirection.Top)),
                new PhysicalAttackDeclarationData
                {
                    AttackType = PhysicalAttackType.Charge,
                    AttackerLimbs = [],
                    TargetId = _unit2.Id
                })
        };

        // Act
        _sut.Session.ClearHighlighting();

        // Assert
        _sut.Session.AttackCandidates.ShouldBeEmpty();
    }

    [Fact]
    public void ConfirmMovementAttack_WithoutPendingDeclaration_RestoresTargetSelection()
    {
        // Arrange
        SetPhase(PhaseNames.Movement);
        SetActivePlayer();
        _unit1.Deploy(new HexPosition(new HexCoordinates(1, 1), HexDirection.Top), null);
        SelectAttackerAndMovementType(MovementType.Walk);
        _sut.CurrentMovementStep.ShouldBe(MovementStep.SelectingTargetHex);

        // Act
        _sut.ConfirmMovementAttack();

        // Assert
        _sut.CurrentMovementStep.ShouldBe(MovementStep.SelectingTargetHex);
        _sut.IsDeclarationOpen.ShouldBeFalse();
        _sut.DeclarationTarget.ShouldBeNull();
    }

    [Fact]
    public void HandleHexSelection_InAttackStepWithoutPendingDeclaration_DoesNothing()
    {
        // Arrange: a stale attack step with no declaration stored must not consume the click.
        _sut.Session.Step = MovementStep.ConfirmMovementAttack;

        // Act
        _sut.HandleHexSelection(new Hex(new HexCoordinates(2, 2)));

        // Assert
        _sut.CurrentMovementStep.ShouldBe(MovementStep.ConfirmMovementAttack);
        _sut.SelectedUnit.ShouldBeNull();
    }

    [Fact]
    public void ConfirmMovement_WithoutADirectionSelector_CompletesThePartialMove()
    {
        // Arrange
        var targetPosition = DeployChargePair();
        _game.PhysicalAttackCalculator.Returns(new PhysicalAttackCalculator(_rulesProvider));
        MoveUnitCommand? sent = null;
        _game.MoveUnit(Arg.Do<MoveUnitCommand>(command => sent = command));
        SelectAttackerAndMovementType(MovementType.Walk);

        var waypoint = new HexCoordinates(1, 3);
        _sut.HandleHexSelection(new Hex(waypoint));
        _sut.HandleFacingSelection(HexDirection.Top);
        _sut.HandleHexSelection(new Hex(targetPosition.Coordinates));
        _sut.CloseDeclaration();
        _sut.CurrentMovementStep.ShouldBe(MovementStep.ConfirmMovement);

        // The confirmation step has no direction to pick: the path built so far is the move.
        _battleMapViewModel.HideDirectionSelector();

        // Act
        _sut.ExecutePlayerAction();

        // Assert
        sent.ShouldNotBeNull();
        sent.Value.Declaration.ShouldBeNull();
        sent.Value.MovementPath[^1].To.Coordinates.ShouldBe(
            new HexCoordinateData(waypoint.Q, waypoint.R));
        _sut.CurrentMovementStep.ShouldBe(MovementStep.Completed);
    }

    [Fact]
    public void CanExecutePlayerAction_IsFalse_WhilePresentationIsCatchingUp()
    {
        // Arrange
        SetPhase(PhaseNames.Movement);
        SetActivePlayer();
        var position = new HexPosition(new HexCoordinates(1, 1), HexDirection.Bottom);
        var unit = _battleMapViewModel.Units.First();
        unit.Deploy(position, null);
        _sut.HandleUnitSelectionFromList(unit);
        _sut.HandleMovementTypeSelection(MovementType.Walk);
        _sut.HandleHexSelection(_game.BattleMap!.GetHex(new HexCoordinates(1, 2))!);
        _sut.HandleFacingSelection(HexDirection.Top);
        _sut.CanExecutePlayerAction.ShouldBeTrue();

        BeginCatchingUp();

        // Act & Assert
        _sut.CanExecutePlayerAction.ShouldBeFalse();
        _sut.GetAvailableActions().ShouldBeEmpty();

        EndCatchingUp();
    }

    [Fact]
    public void ExecutePlayerAction_DoesNothing_WhilePresentationIsCatchingUp()
    {
        // Arrange
        SetPhase(PhaseNames.Movement);
        SetActivePlayer();
        var position = new HexPosition(new HexCoordinates(1, 1), HexDirection.Bottom);
        var unit = _battleMapViewModel.Units.First();
        unit.Deploy(position, null);
        _sut.HandleUnitSelectionFromList(unit);
        _sut.HandleMovementTypeSelection(MovementType.Walk);
        _sut.HandleHexSelection(_game.BattleMap!.GetHex(new HexCoordinates(1, 2))!);
        _sut.HandleFacingSelection(HexDirection.Top);
        _sut.CanExecutePlayerAction.ShouldBeTrue();

        BeginCatchingUp();

        // Act
        _sut.ExecutePlayerAction();

        // Assert - the movement is neither completed nor sent while catching up.
        _sut.CurrentMovementStep.ShouldBe(MovementStep.ConfirmMovement);

        EndCatchingUp();
    }

    [Fact]
    public void CanPlayerAct_IsFalse_WhilePresentationIsCatchingUp()
    {
        BeginCatchingUp();

        _sut.Session.CanPlayerAct.ShouldBeFalse();

        EndCatchingUp();
    }

    [Fact]
    public void CanPlayerAct_IsFalse_WhenTheGameCannotAct()
    {
        _game.CanActivePlayerAct.Returns(false);

        _sut.Session.CanPlayerAct.ShouldBeFalse();
    }

    [Fact]
    public void CloseDeclaration_WithoutAnOpenDeclaration_DoesNothing()
    {
        // Arrange
        _sut.CurrentMovementStep.ShouldBe(MovementStep.SelectingUnit);

        // Act
        _sut.CloseDeclaration();

        // Assert
        _sut.CurrentMovementStep.ShouldBe(MovementStep.SelectingUnit);
    }

    [Fact]
    public void ConfirmDirection_WithoutAnExistingPath_StartsFromTheDirectionPath()
    {
        // Arrange
        _unit1.Deploy(new HexPosition(new HexCoordinates(1, 1), HexDirection.Bottom), null);
        var path = MovementPath.CreateSingleSegmentPath(
            new HexPosition(new HexCoordinates(1, 2), HexDirection.Top));
        _sut.Session.SelectedUnit = _unit1;
        _sut.Session.SelectedPath = null;
        _sut.Session.Step = MovementStep.SelectingDirection;
        _sut.Session.PossibleDirections = new Dictionary<HexDirection, MovementPath>
        {
            [HexDirection.Top] = path
        };

        // Act
        _sut.HandleFacingSelection(HexDirection.Top);

        // Assert
        _sut.Session.SelectedPath.ShouldBe(path);
        _sut.CurrentMovementStep.ShouldBe(MovementStep.ConfirmMovement);
    }

    [Fact]
    public void ConfirmLabel_WithoutAPath_ReturnsThePlainConfirmLabel()
    {
        var label = MovementActionBuilder.ConfirmLabel(null, _unit1, _localizationService, hasReachableContinuation: false);

        label.ShouldBe("Confirm movement");
    }

    [Fact]
    public void CanSelectUnit_WhileDeferred_AllowsClearingTheSelection()
    {
        _sut.Session.DeferredUnitId = Guid.NewGuid();

        _sut.CanSelectUnit(null).ShouldBeTrue();
        _sut.CanSelectUnit(_unit2).ShouldBeFalse();
    }

    [Fact]
    public void FindMovementAttackCandidates_WithoutActivePlayer_ReturnsNoCandidates()
    {
        // Arrange
        _game.PhaseStepState.Returns((PhaseStepState?)null);
        var path = MovementPath.CreateSingleSegmentPath(
            new HexPosition(new HexCoordinates(1, 1), HexDirection.Top));
        var board = new MovementBoard(new HashSet<HexCoordinates>(), new HashSet<HexCoordinates>());

        // Act
        var candidates = MovementAttackCoordinator.FindCandidates(
            _game, _unit1, path, board, MovementType.Walk, 5);

        // Assert
        candidates.ShouldBeEmpty();
    }

    #region Movement type selected by the target hex

    // The unit has 8 walking and 12 running MP, so straight ahead of (1,1) row 9 is the last walking
    // hex and row 10 is the first one only running can reach.
    private static readonly HexCoordinates WalkTarget = new(1, 4);
    private static readonly HexCoordinates LastWalkHex = new(1, 9);
    private static readonly HexCoordinates FirstRunHex = new(1, 10);

    private void SelectUnitForPreview()
    {
        SetPhase(PhaseNames.Movement);
        SetActivePlayer();
        _unit1.Deploy(new HexPosition(new HexCoordinates(1, 1), HexDirection.Bottom), null);
        _sut.HandleUnitSelectionFromList(_unit1);
    }

    private bool IsHighlightedAs(HexCoordinates coordinates, MovementType movementType) =>
        _battleMapViewModel.Highlights.Has(coordinates, new MovementReachableHighlight(movementType));

    private bool HasAnyMovementHighlight() =>
        _game.BattleMap!.GetHexes().Any(hex =>
            _battleMapViewModel.Highlights.Has<MovementReachableHighlight>(hex.Coordinates));

    [Fact]
    public void UnitSelection_HighlightsWalkAndRunOnlyHexes_WithTheirOwnType()
    {
        // Act
        SelectUnitForPreview();

        // Assert
        IsHighlightedAs(LastWalkHex, MovementType.Walk).ShouldBeTrue();
        IsHighlightedAs(LastWalkHex, MovementType.Run).ShouldBeFalse();
        IsHighlightedAs(FirstRunHex, MovementType.Run).ShouldBeTrue();
        IsHighlightedAs(FirstRunHex, MovementType.Walk).ShouldBeFalse();
        _sut.CurrentMovementStep.ShouldBe(MovementStep.SelectingMovementType);
        _sut.ActionLabel.ShouldBe("Select target hex or movement type");
        _sut.GetAvailableActions().Count().ShouldBe(4);
    }

    [Fact]
    public void UnitSelection_HighlightsBackwardOnlyHexesAsWalk()
    {
        // Arrange: the hexes behind the unit are closer in reverse than after turning around.
        SetPhase(PhaseNames.Movement);
        SetActivePlayer();
        _unit1.Deploy(new HexPosition(new HexCoordinates(1, 10), HexDirection.Bottom), null);

        // Act
        _sut.HandleUnitSelectionFromList(_unit1);

        // Assert
        var behind = new HexCoordinates(1, 2);
        var walk = _sut.Session.Reachability[MovementType.Walk];
        walk.IsBackwardReachable(behind).ShouldBeTrue();
        walk.IsForwardReachable(behind).ShouldBeFalse();
        IsHighlightedAs(behind, MovementType.Walk).ShouldBeTrue();
    }

    [Fact]
    public void UnitSelection_DoesNotPreviewRun_WhenTheUnitCannotRun()
    {
        // Arrange
        var leg = _unit1.Parts[PartLocation.LeftLeg];
        leg.ApplyDamage(leg.CurrentArmor + leg.CurrentStructure, HitDirection.Front);
        ((Mech)_unit1).CanRun.ShouldBeFalse();
        _unit1.GetMovementPoints(MovementType.Walk).ShouldBe(1);

        // Act
        SelectUnitForPreview();

        // Assert: only walk is previewed, highlighted and offered in the menu.
        _sut.Session.Reachability.Keys.ShouldBe([MovementType.Walk]);
        _battleMapViewModel.Highlights.GetAll().Values
            .SelectMany(highlights => highlights)
            .OfType<MovementReachableHighlight>()
            .Select(highlight => highlight.MovementType)
            .Distinct()
            .ShouldBe([MovementType.Walk]);
        _sut.GetAvailableActions().ShouldNotContain(action => action.Label.StartsWith("Run"));

        // Act: a hex outside walking range is ignored, a walking hex picks walk.
        _sut.HandleHexSelection(new Hex(FirstRunHex));
        _sut.CurrentMovementStep.ShouldBe(MovementStep.SelectingMovementType);
        _sut.Session.SelectedPath.ShouldBeNull();

        _sut.HandleHexSelection(new Hex(new HexCoordinates(1, 2)));
        _sut.Session.SelectedPath.ShouldNotBeNull().MovementType.ShouldBe(MovementType.Walk);
    }

    [Fact]
    public void UnitSelection_DoesNotPreview_WhenTheUnitIsProne()
    {
        // Arrange
        ((Mech)_unit1).SetProne();

        // Act
        SelectUnitForPreview();
        _sut.HandleHexSelection(new Hex(WalkTarget));

        // Assert
        HasAnyMovementHighlight().ShouldBeFalse();
        _sut.CurrentMovementStep.ShouldBe(MovementStep.SelectingMovementType);
        _sut.ActionLabel.ShouldBe("Select movement type");
    }

    [Theory]
    [InlineData(9, MovementType.Walk)]
    [InlineData(10, MovementType.Run)]
    public void HandleHexSelection_InPreview_SelectsTheCheapestTypeReachingTheHex(int row, MovementType expected)
    {
        // Arrange
        SelectUnitForPreview();

        // Act
        _sut.HandleHexSelection(new Hex(new HexCoordinates(1, row)));

        // Assert
        _sut.Session.SelectedPath.ShouldNotBeNull().MovementType.ShouldBe(expected);
        _sut.CurrentMovementStep.ShouldBeOneOf(MovementStep.SelectingDirection, MovementStep.ConfirmMovement);
        _sut.Session.Reachability.Keys.ShouldBeSubsetOf([expected]);
    }

    [Fact]
    public void HandleHexSelection_InPreview_WalkIsNotUpgradedToRun()
    {
        // Arrange
        SelectUnitForPreview();

        // Act
        _sut.HandleHexSelection(new Hex(WalkTarget));

        // Assert: the run-only region is gone and its hexes are out of reach for the locked walk.
        IsHighlightedAs(FirstRunHex, MovementType.Run).ShouldBeFalse();
        _battleMapViewModel.Highlights.Has<MovementReachableHighlight>(FirstRunHex).ShouldBeFalse();
        _sut.HandleFacingSelection(HexDirection.Bottom);
        _sut.HandleHexSelection(new Hex(FirstRunHex));
        _battleMapViewModel.SelectedUnit.ShouldBeNull();
    }

    [Fact]
    public void HandleHexSelection_InPreview_SubmitsTheSameMoveAsTheMenu()
    {
        // Arrange
        MoveUnitCommand? sent = null;
        _game.MoveUnit(Arg.Do<MoveUnitCommand>(command => sent = command));
        SelectUnitForPreview();

        // Act
        _sut.HandleHexSelection(new Hex(FirstRunHex));
        if (_sut.CurrentMovementStep == MovementStep.SelectingDirection)
            _sut.HandleFacingSelection(HexDirection.Bottom);
        _sut.ExecutePlayerAction();

        // Assert
        sent.ShouldNotBeNull().MovementType.ShouldBe(MovementType.Run);
        HasAnyMovementHighlight().ShouldBeFalse();
    }

    [Theory]
    [InlineData(1, 1)]
    [InlineData(20, 20)]
    public void HandleHexSelection_InPreview_IgnoresTheOwnHexAndUnreachableHexes(int q, int r)
    {
        // Arrange
        SelectUnitForPreview();

        // Act
        _sut.HandleHexSelection(new Hex(new HexCoordinates(q, r)));

        // Assert
        _sut.CurrentMovementStep.ShouldBe(MovementStep.SelectingMovementType);
        _sut.Session.SelectedPath.ShouldBeNull();
        _battleMapViewModel.SelectedUnit.ShouldBe(_unit1);
        IsHighlightedAs(FirstRunHex, MovementType.Run).ShouldBeTrue();
    }

    [Theory]
    [InlineData(MovementType.Walk)]
    [InlineData(MovementType.Run)]
    [InlineData(MovementType.Jump)]
    public void HandleMovementTypeSelection_AfterPreview_LeavesOnlyTheChosenType(MovementType movementType)
    {
        // Arrange
        SelectUnitForPreview();

        // Act
        _sut.HandleMovementTypeSelection(movementType);

        // Assert
        _sut.Session.Reachability.Keys.ShouldBe([movementType]);
        _battleMapViewModel.Highlights.GetAll().Values
            .SelectMany(highlights => highlights)
            .OfType<MovementReachableHighlight>()
            .Select(highlight => highlight.MovementType)
            .Distinct()
            .ShouldBe([movementType]);
    }

    [Fact]
    public void HandleMovementTypeSelection_Run_KeepsRunForAHexWithinWalkingRange()
    {
        // Arrange
        SelectUnitForPreview();
        _sut.HandleMovementTypeSelection(MovementType.Run);

        // Act
        _sut.HandleHexSelection(new Hex(WalkTarget));

        // Assert
        _sut.Session.SelectedPath.ShouldNotBeNull().MovementType.ShouldBe(MovementType.Run);
    }

    [Fact]
    public void HandleUnitSelectionFromList_IgnoresTheUnitThatIsAlreadySelected()
    {
        // Arrange
        SelectUnitForPreview();
        _sut.HandleHexSelection(new Hex(WalkTarget));
        _sut.HandleFacingSelection(HexDirection.Bottom);
        var path = _sut.Session.SelectedPath;

        // Act
        _sut.HandleUnitSelectionFromList(_unit1);

        // Assert
        _sut.CurrentMovementStep.ShouldBe(MovementStep.ConfirmMovement);
        _sut.Session.SelectedPath.ShouldBeSameAs(path);
    }

    [Fact]
    public void CancelAction_ThenReselecting_RestoresThePreview()
    {
        // Arrange
        SelectUnitForPreview();
        _sut.HandleHexSelection(new Hex(WalkTarget));
        _sut.HandleFacingSelection(HexDirection.Bottom);

        // Act
        _sut.CancelAction();

        // Assert
        HasAnyMovementHighlight().ShouldBeFalse();
        _sut.HandleUnitSelectionFromList(_unit1);
        _sut.Session.SelectedPath.ShouldBeNull();
        IsHighlightedAs(FirstRunHex, MovementType.Run).ShouldBeTrue();
    }

    [Fact]
    public void CancellingTheSurfaceSelector_InPreview_KeepsTheSelectedType()
    {
        // Arrange
        var targetHex = _game.BattleMap!.GetHex(new HexCoordinates(1, 7))!;
        targetHex.AddTerrain(new BridgeTerrain(2, 0));
        _game.BattleMap.GetHex(new HexCoordinates(1, 6))!.AddTerrain(new RoadTerrain());
        SelectUnitForPreview();
        _sut.HandleHexSelection(targetHex);
        _sut.CurrentMovementStep.ShouldBe(MovementStep.SelectingSurface);

        // Act
        _battleMapViewModel.SurfaceSelector.ShouldNotBeNull().CancelCommand.Execute(null);

        // Assert
        _sut.CurrentMovementStep.ShouldBe(MovementStep.SelectingTargetHex);
        _sut.Session.SelectedPath.ShouldNotBeNull().MovementType.ShouldBe(MovementType.Walk);
        _sut.Session.Reachability.Keys.ShouldBe([MovementType.Walk]);
    }

    [Theory]
    [InlineData(4, MovementType.Walk)]
    [InlineData(11, MovementType.Run)]
    public void HandleHexSelection_InPreview_ChargesWithTheCheapestTypeAndCancelRestoresThePreview(
        int targetRow, MovementType expected)
    {
        // Arrange
        var target = new HexPosition(new HexCoordinates(1, targetRow), HexDirection.Top);
        _unit2.Deploy(target, null);
        _unit2.Move(MovementPath.CreateSingleSegmentPath(target), null);
        _game.PhysicalAttackCalculator.Returns(new PhysicalAttackCalculator(_rulesProvider));
        SelectUnitForPreview();
        _battleMapViewModel.Highlights.Has<AttackReachableHighlight>(target.Coordinates).ShouldBeTrue();

        // Act
        _sut.HandleHexSelection(new Hex(target.Coordinates));

        // Assert
        _sut.DeclarationTarget.ShouldBe(_unit2);
        _sut.Session.PendingAttack.ShouldNotBeNull().Path.MovementType.ShouldBe(expected);

        // Act
        _sut.CancelAction();

        // Assert
        _sut.CurrentMovementStep.ShouldBe(MovementStep.SelectingMovementType);
        _sut.Session.SelectedPath.ShouldBeNull();
        _sut.Session.Reachability.Keys.ShouldBe([MovementType.Walk, MovementType.Run], ignoreOrder: true);
        _sut.GetAvailableActions().ShouldNotBeEmpty();
    }

    [Fact]
    public void ClearHighlighting_RemovesEveryPreviewedArea()
    {
        // Arrange
        SelectUnitForPreview();

        // Act
        _sut.ClearHighlighting();

        // Assert
        HasAnyMovementHighlight().ShouldBeFalse();
        _sut.Session.Reachability.ShouldBeEmpty();
    }

    [Fact]
    public void MascActivationAction_IsShownWhileAvailable_AndSendsCommand()
    {
        _localizationService.GetString("Action_ActivateMasc").Returns("Activate MASC");
        var mech = _unit1.ShouldBeOfType<Mech>();
        var masc = new Masc();
        mech.Parts[PartLocation.LeftTorso].TryAddComponent(masc, [0]).ShouldBeTrue();
        mech.Deploy(new HexPosition(new HexCoordinates(1, 1), HexDirection.Top), null);
        _sut.HandleUnitSelectionFromList(mech);

        var actions = _sut.GetAvailableActions().ToList();
        var activateAction = actions.FirstOrDefault(action => action.Label == "Activate MASC");
        activateAction.ShouldNotBeNull();

        activateAction.OnExecute();

        _game.Received(1).ActivateMasc(Arg.Is<MascActivationCommand>(command =>
            command.PlayerId == _player.Id &&
            command.UnitId == mech.Id &&
            command.GameOriginId == _game.Id));

        masc.ApplyActivation(0);

        var afterActivation = _sut.GetAvailableActions().ToList();
        afterActivation.ShouldNotContain(action => action.Label == "Activate MASC");
        var walkMp = mech.GetMovementPoints(MovementType.Walk);
        mech.GetMovementPoints(MovementType.Run).ShouldBe(walkMp * 2);
        afterActivation.ShouldContain(action => action.Label == $"Run | MP: {walkMp * 2}");
    }

    #endregion
}
