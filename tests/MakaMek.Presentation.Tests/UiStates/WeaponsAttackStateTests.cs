using Microsoft.Extensions.Logging;
using NSubstitute;
using Sanet.MakaMek.Assets.Services;
using Sanet.MakaMek.Core.Data.Game;
using Sanet.MakaMek.Core.Data.Game.Commands.Client;
using Sanet.MakaMek.Core.Data.Game.Commands.Server;
using Sanet.MakaMek.Core.Data.Game.Mechanics;
using Sanet.MakaMek.Core.Data.Game.Mechanics.PhysicalAttacks;
using Sanet.MakaMek.Core.Data.Units;
using Sanet.MakaMek.Core.Data.Units.Components;
using Sanet.MakaMek.Core.Models.Game;
using Sanet.MakaMek.Core.Models.Game.Mechanics;
using Sanet.MakaMek.Core.Models.Game.Mechanics.Mechs.Falling;
using Sanet.MakaMek.Core.Models.Game.Mechanics.Modifiers.Attack;
using Sanet.MakaMek.Core.Models.Game.Phases;
using Sanet.MakaMek.Core.Models.Game.Players;
using Sanet.MakaMek.Core.Models.Game.Rules;
using Sanet.MakaMek.Core.Models.Units;
using Sanet.MakaMek.Core.Models.Units.Components.Internal;
using Sanet.MakaMek.Core.Models.Units.Components.Weapons;
using Sanet.MakaMek.Core.Models.Units.Components.Weapons.Energy;
using Sanet.MakaMek.Core.Models.Units.Components.Weapons.Missile;
using Sanet.MakaMek.Core.Models.Units.Mechs;
using Sanet.MakaMek.Core.Models.Units.Pilots;
using Sanet.MakaMek.Core.Services.Cryptography;
using Sanet.MakaMek.Core.Services.Transport;
using Sanet.MakaMek.Core.Tests.Utils;
using Sanet.MakaMek.Core.Utils;
using Sanet.Localization;
using Sanet.MakaMek.Map.Factories;
using Sanet.MakaMek.Map.Generators;
using Sanet.MakaMek.Map.Models;
using Sanet.MakaMek.Map.Models.Terrains;
using Sanet.MakaMek.Presentation.Models.Highlights;
using Sanet.MakaMek.Presentation.UiStates;
using Sanet.MakaMek.Presentation.ViewModels;
using Sanet.MakaMek.Services;
using Shouldly;
using Sanet.MakaMek.Core.Models.Game.Mechanics.PhysicalAttack;
using Sanet.MakaMek.Core.Models.Game.Mechanics.BattleValue;

namespace Sanet.MakaMek.Presentation.Tests.UiStates;

public class WeaponsAttackStateTests
{
    private readonly WeaponsAttackState _sut;
    private readonly ClientGame _game;
    private readonly UnitData _unitData;
    private readonly Unit _unit1;
    private readonly Unit _unit2;
    private readonly Player _player;
    private readonly BattleMapViewModel _battleMapViewModel;
    private readonly IToHitCalculator _toHitCalculator = Substitute.For<IToHitCalculator>();
    private readonly ICommandPublisher _commandPublisher = Substitute.For<ICommandPublisher>(); 
    private readonly ILocalizationService _localizationService = Substitute.For<ILocalizationService>();
    private readonly IPlatformService _platformService = Substitute.For<IPlatformService>();
    private readonly MechFactory _mechFactory;
    private readonly IPilot _pilot = Substitute.For<IPilot>();
    private readonly IHashService _hashService = Substitute.For<IHashService>();
    private static readonly IBattleMapFactory BattleMapFactory = new BattleMapFactory();

    private static void BindViewModelCurrentStateTo(WeaponsAttackState state, BattleMapViewModel viewModel)
    {
        typeof(BattleMapViewModel).GetProperty(nameof(BattleMapViewModel.CurrentState))!
            .GetSetMethod(true)!.Invoke(viewModel, [state]);
    }

    public WeaponsAttackStateTests()
    {
        var imageService = Substitute.For<IImageService>();
        
        // Mock localization service responses
        _localizationService.GetString("Action_SelectUnitToFire").Returns("Select unit to fire weapons");
        _localizationService.GetString("Action_SelectAction").Returns("Select action");
        _localizationService.GetString("Action_ConfigureWeapons").Returns("Configure weapons");
        _localizationService.GetString("Action_SelectTarget").Returns("Select Target");
        _localizationService.GetString("Action_TurnTorso").Returns("Turn Torso");
        _localizationService.GetString("Action_SkipAttack").Returns("Skip Attack");
        _localizationService.GetString("Action_DeclareAttack").Returns("Declare Attack");
        
        _battleMapViewModel = TestHelpers.BattleMapViewModelTestFactory.Create(imageService,
            Substitute.For<ITerrainAssetService>(),
            _localizationService,
            Substitute.For<IDispatcherService>(),
            Substitute.For<IRulesProvider>(),
            _platformService,
            TestCombatUiStateFactory.Create(_localizationService),
            Substitute.For<ICommandPublisher>(),
            Substitute.For<ILogger<BattleMapViewModel>>());
        var playerId = Guid.NewGuid();

        var rules = new TotalWarfareRulesProvider();
        _mechFactory = new MechFactory(
            rules,
            new ClassicBattletechComponentProvider(),
            _localizationService);
        
        _unitData = MechFactoryTests.CreateDummyMechData();
        _unit1 = _mechFactory.Create(_unitData);
        _unit2 = _mechFactory.Create(_unitData);
        
        _pilot.IsConscious.Returns(true);
        _unit1.AssignPilot(_pilot);
        
        var idempotencyKey = Guid.NewGuid();
        _hashService.ComputeCommandIdempotencyKey(
            Arg.Any<Guid>(),
            Arg.Any<Guid>(),
            Arg.Any<Type>(),
            Arg.Any<int>(),
            Arg.Any<string>(),
            Arg.Any<Guid?>(),
            Arg.Any<int>(),
            Arg.Any<string?>())
            .Returns(idempotencyKey);
        
        var battleMap = BattleMapFactory.GenerateMap(
            11, 11,
            new SingleTerrainGenerator(11, 11, new ClearTerrain()));
        _player = new Player(playerId, "Player1", PlayerControlType.Human);
        _game = new ClientGame(rules,
            _mechFactory,
            _commandPublisher,
            _toHitCalculator,
            Substitute.For<IPilotingSkillCalculator>(),
            Substitute.For<IConsciousnessCalculator>(),
            Substitute.For<IHeatEffectsCalculator>(),
            Substitute.For<IBattleValueCalculator>(),
            new PhysicalAttackEligibility(),
            Substitute.For<IPhysicalAttackCalculator>(),
            Substitute.For<IMovementAttackValidator>(),
            Substitute.For<IBattleMapFactory>(),
            _hashService,
            Substitute.For<ILogger<ClientGame>>());
        _game.JoinGameWithUnits(_player,[],[]);
        _game.SetBattleMap(battleMap);

        var expectedModifiers = new ToHitBreakdown
        {
            GunneryBase = new GunneryRollModifier { Value = 4 },
            AttackerMovement = new AttackerMovementModifier { Value = 0, MovementType = MovementType.StandingStill },
            TargetMovement = new TargetMovementModifier { Value = 0, HexesMoved = 1 },
            OtherModifiers = [],
            RangeModifier = new RangeRollModifier
                { Value = 0, Range = RangeBracket.Medium, Distance = 5, WeaponName = "Test" },
            TerrainModifiers = [],
            HasLineOfSight = true,
            FiringArc = FiringArc.Front
        };
        
        _toHitCalculator.GetModifierBreakdown(
                Arg.Any<Unit>(), 
                Arg.Any<Unit>(), 
                Arg.Any<Weapon>(), 
                Arg.Any<BattleMap>(),
                Arg.Any<bool>())
            .Returns(expectedModifiers);
        
        _battleMapViewModel.Game = _game;
        AddPlayerUnits(idempotencyKey);
        SetActivePlayer();
        // Ensure test units have owners set
        _player.AddUnit(_unit1);
        _player.AddUnit(_unit2);
        _sut = CreateState();
        BindViewModelCurrentStateTo(_sut, _battleMapViewModel);
    }

    private WeaponsAttackState CreateState() =>
        new(_battleMapViewModel,
            new WeaponRangeHighlighter(_battleMapViewModel),
            new WeaponSelectionPresenter(_battleMapViewModel, _game),
            new WeaponsConfigurationController(_battleMapViewModel, _game));

    private void AddPlayerUnits(Guid joinCommandIdempotencyKey)
    {
        var playerId2 = Guid.NewGuid();
        _game.HandleCommand(new JoinGameCommand
        {
            PlayerName = "Player1",
            Units = [_unitData, _unitData],
            Tint = "#FF0000",
            GameOriginId = Guid.NewGuid(),
            PlayerId = _player.Id,
            PilotAssignments = [],
            IdempotencyKey = joinCommandIdempotencyKey
        });
        _game.HandleCommand(new JoinGameCommand
        {
            PlayerName = "Player2",
            Units = [_unitData,_unitData],
            Tint = "#FFFF00",
            GameOriginId = Guid.NewGuid(),
            PlayerId = playerId2,
            PilotAssignments = []
        });
        _game.HandleCommand(new UpdatePlayerStatusCommand
        {
            PlayerStatus = PlayerStatus.Ready,
            GameOriginId = Guid.NewGuid(),
            PlayerId = _player.Id
        });
        _game.HandleCommand(new UpdatePlayerStatusCommand
        {
            PlayerStatus = PlayerStatus.Ready,
            GameOriginId = Guid.NewGuid(),
            PlayerId = playerId2
        });
    }

    private void SetActivePlayer()
    {
        _game.HandleCommand(new ChangeActivePlayerCommand
        {
            GameOriginId = Guid.NewGuid(),
            PlayerId = _player.Id,
            UnitsToPlay = 1
        });
    }

    private void SetPhase(PhaseNames phase)
    {
        _game.HandleCommand(new ChangePhaseCommand
        {
            GameOriginId = Guid.NewGuid(),
            Phase = phase,
        });
    }

    [Fact]
    public void InitialState_HasSelectUnitAction()
    {
        // Assert
        _sut.ActionLabel.ShouldBe("Select unit to fire weapons");
        _sut.IsActionRequired.ShouldBeTrue();
    }

    [Fact]
    public void Constructor_WhenThereIsNoActivePlayer_Throws()
    {
        // Arrange - clearing the active player leaves the state without a unit to act for
        _game.HandleCommand(new ChangeActivePlayerCommand
        {
            GameOriginId = Guid.NewGuid(),
            PlayerId = Guid.NewGuid(),
            UnitsToPlay = 1
        });
        _game.PhaseStepState.ShouldBeNull();

        // Act & Assert
        Should.Throw<InvalidOperationException>(() => CreateState());
    }

    [Fact]
    public void HandleUnitSelection_TransitionsToActionSelection()
    {
        // Act
        _sut.HandleUnitSelectionFromList(_unit1);

        // Assert
        _sut.ActionLabel.ShouldBe("Select action");
        _sut.CurrentStep.ShouldBe(WeaponsAttackStep.ActionSelection);
    }

    [Fact]
    public void HandleHexSelection_SelectsUnit_WhenUnitIsOnHex()
    {
        // Arrange
        SetPhase(PhaseNames.WeaponsAttack);
        SetActivePlayer();
        var position = new HexPosition(new HexCoordinates(1, 1), HexDirection.Bottom);
        var unit = _battleMapViewModel.Units.First(u => u.Owner!.Id == _player.Id);
        unit.Deploy(position, null);
        var hex = new Hex(position.Coordinates);

        // Act
        _sut.HandleHexSelection(hex);

        // Assert
        _battleMapViewModel.SelectedUnit.ShouldBe(unit);
    }

    [Fact]
    public void GetAvailableActions_WhenTheUnitHasAPendingMovementAttack_AllowsOnlySkipAndTorsoTwist()
    {
        // Arrange - a charging unit cannot fire, but it may still twist its torso this turn
        SetPhase(PhaseNames.WeaponsAttack);
        SetActivePlayer();
        var attacker = _battleMapViewModel.Units.First(u => u.Owner!.Id == _player.Id);
        attacker.Deploy(new HexPosition(new HexCoordinates(1, 1), HexDirection.Bottom), null);
        attacker.AssignPilot(_pilot);
        attacker.DeclarePhysicalAttack(new PhysicalAttackDeclarationData
        {
            AttackType = PhysicalAttackType.Charge,
            AttackerLimbs = [],
            TargetId = Guid.NewGuid()
        });

        // Act
        _sut.HandleUnitSelectionFromList(attacker);

        // Assert - no target selection, but the torso twist remains available
        _sut.GetAvailableActions().Select(action => action.Label)
            .ShouldBe(["Skip Attack", "Turn Torso"]);
    }

    [Fact]
    public void GetAvailableActions_WhenTheUnitHasAPendingMovementAttack_TorsoTwistOpensConfiguration()
    {
        // Arrange
        SetPhase(PhaseNames.WeaponsAttack);
        SetActivePlayer();
        var attacker = _battleMapViewModel.Units.First(u => u.Owner!.Id == _player.Id);
        attacker.Deploy(new HexPosition(new HexCoordinates(1, 1), HexDirection.Bottom), null);
        attacker.AssignPilot(_pilot);
        attacker.DeclarePhysicalAttack(new PhysicalAttackDeclarationData
        {
            AttackType = PhysicalAttackType.Charge,
            AttackerLimbs = [],
            TargetId = Guid.NewGuid()
        });
        _sut.HandleUnitSelectionFromList(attacker);

        // Act
        _sut.GetAvailableActions().First(a => a.Label == "Turn Torso").OnExecute();

        // Assert
        _sut.CurrentStep.ShouldBe(WeaponsAttackStep.WeaponsConfiguration);
    }

    [Fact]
    public void HandleHexSelection_WhenAFriendlyUnitSharesTheTargetHex_SelectsTheEnemy()
    {
        // Arrange - two units can share a hex after a blocked domino; clicking it must pick the
        // enemy, not the friendly that happens to be enumerated first
        SetPhase(PhaseNames.WeaponsAttack);
        SetActivePlayer();
        var ownedUnits = _battleMapViewModel.Units
            .Where(u => u.Owner!.Id == _player.Id)
            .ToList();
        var attacker = ownedUnits[0];
        attacker.Deploy(new HexPosition(new HexCoordinates(1, 1), HexDirection.Bottom), null);
        attacker.AssignPilot(_pilot);
        attacker.Parts[PartLocation.RightArm].TryAddComponent(new MediumLaser(), [4]).ShouldBeTrue();
        var friendly = ownedUnits[1];
        var enemy = _battleMapViewModel.Units.First(u => u.Owner!.Id != _player.Id);
        var targetHex = new HexPosition(new HexCoordinates(1, 3), HexDirection.Top);
        friendly.Deploy(targetHex, null);
        enemy.Deploy(targetHex, null);
        _sut.HandleUnitSelectionFromList(attacker);
        _sut.GetAvailableActions().First(a => a.Label == "Select Target").OnExecute();

        // Act
        _sut.HandleHexSelection(new Hex(targetHex.Coordinates));

        // Assert
        _sut.CurrentStep.ShouldBe(WeaponsAttackStep.TargetSelection);
        _sut.SelectedTarget.ShouldBe(enemy);
    }

    [Fact]
    public void HandleHexSelection_SelectsUnit_WhenUnitIsOnHex_AndOtherUnitIsSelected()
    {
        // Arrange
        SetPhase(PhaseNames.WeaponsAttack);
        SetActivePlayer();
        var position = new HexPosition(new HexCoordinates(1, 1), HexDirection.Bottom);
        var unit = _battleMapViewModel.Units.First();
        unit.Deploy(position, null);
        var hex = new Hex(position.Coordinates);
        _battleMapViewModel.SelectedUnit = _unit2;

        // Act
        _sut.HandleHexSelection(hex);

        // Assert
        _battleMapViewModel.SelectedUnit.ShouldBe(unit);
    }

    [Fact]
    public void HandleHexSelection_DoesNotSelectUnit_WhenUnitHasFiredWeapons()
    {
        // Arrange
        SetPhase(PhaseNames.WeaponsAttack);
        SetActivePlayer();
        var state = _battleMapViewModel.CurrentState;
        var position = new HexPosition(new HexCoordinates(1, 1), HexDirection.Bottom);
        var unit = _battleMapViewModel.Units.First();
        unit.Deploy(position, null);
        unit.DeclareWeaponAttack([]);
        var hex = new Hex(position.Coordinates);

        // Act
        state.HandleHexSelection(hex);

        // Assert
        _battleMapViewModel.SelectedUnit.ShouldBeNull();
    }

    [Fact]
    public void HandleHexSelection_WhenEnemyInRangeInActionSelection_SelectsTargetDirectly()
    {
        // Arrange
        SetPhase(PhaseNames.WeaponsAttack);
        SetActivePlayer();
        
        // Set up attacker (player's unit)
        var attackerPosition = new HexPosition(new HexCoordinates(1, 1), HexDirection.Bottom);
        var attacker = _battleMapViewModel.Units.First(u => u.Owner!.Id == _player.Id);
        attacker.Deploy(attackerPosition, null);
        attacker.Parts[PartLocation.LeftTorso].TryAddComponent(new MediumLaser(),[1]).ShouldBeTrue();
        attacker.AssignPilot(_pilot);
        _sut.HandleUnitSelectionFromList(attacker);
        
        // Setup target (enemy unit)
        var targetPosition = new HexPosition(new HexCoordinates(2, 1), HexDirection.Bottom);
        var target = _battleMapViewModel.Units.First(u => u.Owner!.Id != _player.Id);
        target.Deploy(targetPosition, null);
        
        // Activate target selection
        
        // Create hex with an enemy unit
        var targetHex = new Hex(targetPosition.Coordinates);

        // Act
        _sut.HandleHexSelection(targetHex);

        // Assert
        _sut.CurrentStep.ShouldBe(WeaponsAttackStep.TargetSelection);
        _battleMapViewModel.SelectedUnit.ShouldBe(target);
        _sut.Attacker.ShouldBe(attacker);
        _sut.SelectedTarget.ShouldBe(target);
        _sut.WeaponSelectionItems.ShouldNotBeEmpty();
        _battleMapViewModel.IsWeaponSelectionVisible.ShouldBeTrue();
    }

    [Fact]
    public void HandleHexSelection_WhenEnemyIsInActionSelection_OutOfRangeClickDoesNotSelectAndKeepsHighlights()
    {
        // Arrange
        SetPhase(PhaseNames.WeaponsAttack);
        SetActivePlayer();
        var attacker = _battleMapViewModel.Units.First(u => u.Owner!.Id == _player.Id);
        attacker.Deploy(new HexPosition(new HexCoordinates(1, 1), HexDirection.Bottom), null);
        attacker.Parts[PartLocation.LeftTorso].TryAddComponent(new MediumLaser(), [1]).ShouldBeTrue();
        attacker.AssignPilot(_pilot);
        var enemy = _battleMapViewModel.Units.First(u => u.Owner!.Id != _player.Id);
        enemy.Deploy(new HexPosition(new HexCoordinates(10, 10), HexDirection.Bottom), null);
        _sut.HandleUnitSelectionFromList(attacker);
        var weaponsInRangeBefore = _sut.GetWeaponsInRange(new HexCoordinates(2, 1)).ToList();
        weaponsInRangeBefore.ShouldNotBeEmpty();

        // Act
        _sut.HandleHexSelection(new Hex(enemy.Position!.Coordinates));

        // Assert
        _sut.CurrentStep.ShouldBe(WeaponsAttackStep.ActionSelection);
        _sut.SelectedTarget.ShouldBeNull();
        _sut.Attacker.ShouldBe(attacker);
        _battleMapViewModel.SelectedUnit.ShouldBe(attacker);
        _sut.GetWeaponsInRange(new HexCoordinates(2, 1)).ShouldBe(weaponsInRangeBefore);
    }

    [Fact]
    public void HandleHexSelection_WhenEnemyIsDestroyedInActionSelection_DoesNotSelectTarget()
    {
        // Arrange
        SetPhase(PhaseNames.WeaponsAttack);
        SetActivePlayer();
        var attacker = _battleMapViewModel.Units.First(u => u.Owner!.Id == _player.Id);
        attacker.Deploy(new HexPosition(new HexCoordinates(1, 1), HexDirection.Bottom), null);
        attacker.Parts[PartLocation.LeftTorso].TryAddComponent(new MediumLaser(), [1]).ShouldBeTrue();
        attacker.AssignPilot(_pilot);
        var enemy = _battleMapViewModel.Units.OfType<Unit>().First(u => u.Owner!.Id != _player.Id);
        enemy.Deploy(new HexPosition(new HexCoordinates(2, 1), HexDirection.Bottom), null);
        enemy.MarkDestroyed();
        _sut.HandleUnitSelectionFromList(attacker);

        // Act
        _sut.HandleHexSelection(new Hex(enemy.Position!.Coordinates));

        // Assert
        _sut.CurrentStep.ShouldBe(WeaponsAttackStep.ActionSelection);
        _sut.SelectedTarget.ShouldBeNull();
        _sut.Attacker.ShouldBe(attacker);
        _battleMapViewModel.IsWeaponSelectionVisible.ShouldBeFalse();
    }

    [Fact]
    public void HandleHexSelection_WhenEmptyHexClickedInActionSelection_KeepsSelectionAndHighlights()
    {
        // Arrange
        SetPhase(PhaseNames.WeaponsAttack);
        SetActivePlayer();
        var attacker = _battleMapViewModel.Units.First(u => u.Owner!.Id == _player.Id);
        attacker.Deploy(new HexPosition(new HexCoordinates(1, 1), HexDirection.Bottom), null);
        attacker.Parts[PartLocation.LeftTorso].TryAddComponent(new MediumLaser(), [1]).ShouldBeTrue();
        attacker.AssignPilot(_pilot);
        var enemy = _battleMapViewModel.Units.First(u => u.Owner!.Id != _player.Id);
        enemy.Deploy(new HexPosition(new HexCoordinates(2, 1), HexDirection.Bottom), null);
        _sut.HandleUnitSelectionFromList(attacker);
        var weaponsInRangeBefore = _sut.GetWeaponsInRange(new HexCoordinates(2, 1)).ToList();

        // Act
        _sut.HandleHexSelection(new Hex(new HexCoordinates(6, 6)));

        // Assert
        _sut.CurrentStep.ShouldBe(WeaponsAttackStep.ActionSelection);
        _sut.SelectedTarget.ShouldBeNull();
        _sut.Attacker.ShouldBe(attacker);
        _sut.GetWeaponsInRange(new HexCoordinates(2, 1)).ShouldBe(weaponsInRangeBefore);
    }

    [Fact]
    public void HandleHexSelection_DoesNotSelectUnit_WhenANonFiringUnitHasSkippedItsAttack()
    {
        // Arrange - a unit with destroyed sensors skips its weapons step and the server echoes it
        SetPhase(PhaseNames.WeaponsAttack);
        SetActivePlayer();
        var position = new HexPosition(new HexCoordinates(1, 1), HexDirection.Bottom);
        var unit = _battleMapViewModel.Units.First(u => u.Owner!.Id == _player.Id);
        unit.Deploy(position, null);
        unit.AssignPilot(_pilot);
        var sensors = unit.GetAllComponents<Sensors>().First();
        sensors.Hit();
        sensors.Hit();
        unit.CanFireWeapons.ShouldBeFalse();
        _game.HandleCommand(new WeaponAttackDeclarationCommand
        {
            GameOriginId = Guid.NewGuid(),
            PlayerId = _player.Id,
            UnitId = unit.Id,
            WeaponTargets = []
        });

        // Act
        _sut.HandleHexSelection(new Hex(position.Coordinates));

        // Assert - the unit has finished its weapons step
        _battleMapViewModel.SelectedUnit.ShouldBeNull();
    }

    [Fact]
    public void HandleHexSelection_WhenAttackerCannotFireInActionSelection_DoesNotSelectTarget()
    {
        // Arrange
        SetPhase(PhaseNames.WeaponsAttack);
        SetActivePlayer();
        var attacker = _battleMapViewModel.Units.First(u => u.Owner!.Id == _player.Id);
        attacker.Deploy(new HexPosition(new HexCoordinates(1, 1), HexDirection.Bottom), null);
        attacker.Parts[PartLocation.LeftTorso].TryAddComponent(new MediumLaser(), [1]).ShouldBeTrue();
        attacker.AssignPilot(_pilot);
        var sensors = attacker.GetAllComponents<Sensors>().First();
        sensors.Hit();
        sensors.Hit();
        var enemy = _battleMapViewModel.Units.First(u => u.Owner!.Id != _player.Id);
        enemy.Deploy(new HexPosition(new HexCoordinates(2, 1), HexDirection.Bottom), null);
        _sut.HandleUnitSelectionFromList(attacker);

        // Act
        _sut.HandleUnitSelectionFromList(enemy);

        // Assert
        _sut.CurrentStep.ShouldBe(WeaponsAttackStep.ActionSelection);
        _sut.SelectedTarget.ShouldBeNull();
        _sut.Attacker.ShouldBe(attacker);
        _battleMapViewModel.IsWeaponSelectionVisible.ShouldBeFalse();
    }

    [Fact]
    public void HandleHexSelection_WhenAttackerIsImmobileInActionSelection_DoesNotSelectTarget()
    {
        // Arrange
        SetPhase(PhaseNames.WeaponsAttack);
        SetActivePlayer();
        var attacker = _battleMapViewModel.Units.First(u => u.Owner!.Id == _player.Id);
        attacker.Deploy(new HexPosition(new HexCoordinates(1, 1), HexDirection.Bottom), null);
        attacker.Parts[PartLocation.LeftTorso].TryAddComponent(new MediumLaser(), [1]).ShouldBeTrue();
        attacker.AssignPilot(_pilot);
        attacker.Shutdown(new ShutdownData { Reason = ShutdownReason.Voluntary, Turn = 1 });
        var enemy = _battleMapViewModel.Units.First(u => u.Owner!.Id != _player.Id);
        enemy.Deploy(new HexPosition(new HexCoordinates(2, 1), HexDirection.Bottom), null);
        _sut.HandleUnitSelectionFromList(attacker);

        // Act
        _sut.HandleHexSelection(new Hex(enemy.Position!.Coordinates));

        // Assert
        _sut.CurrentStep.ShouldBe(WeaponsAttackStep.ActionSelection);
        _sut.SelectedTarget.ShouldBeNull();
        _sut.Attacker.ShouldBe(attacker);
    }

    [Fact]
    public void HandleHexSelection_DoesNotSelectFriendlyUnit_WhenInTargetSelectionStep()
    {
        // Arrange
        SetPhase(PhaseNames.WeaponsAttack);
        SetActivePlayer();

        // Set up the attacker (player's unit) with a weapon
        var attackerPosition = new HexPosition(new HexCoordinates(1, 1), HexDirection.Bottom);
        var attacker = _battleMapViewModel.Units.First(u => u.Owner!.Id == _player.Id);
        attacker.Deploy(attackerPosition, null);
        attacker.Parts[PartLocation.LeftTorso].TryAddComponent(new MediumLaser(),[1]).ShouldBeTrue();
        attacker.AssignPilot(_pilot);
        _sut.HandleUnitSelectionFromList(attacker);

        // Set up an enemy in range so target selection can be entered directly
        var enemyPosition = new HexPosition(new HexCoordinates(2, 1), HexDirection.Bottom);
        var enemy = _battleMapViewModel.Units.First(u => u.Owner!.Id != _player.Id);
        enemy.Deploy(enemyPosition, null);

        // Set up another friendly unit within weapon rangeBracket
        var friendlyPosition = new HexPosition(new HexCoordinates(1, 2), HexDirection.Bottom);
        var friendlyUnit = _battleMapViewModel.Units.First(u => u.Owner!.Id == _player.Id && u != attacker);
        friendlyUnit.Deploy(friendlyPosition, null);

        _sut.HandleHexSelection(new Hex(enemyPosition.Coordinates));
        _sut.CurrentStep.ShouldBe(WeaponsAttackStep.TargetSelection);
        _sut.SelectedTarget.ShouldBe(enemy);

        // Create hex with a friendly unit (within weapon rangeBracket, so it's highlighted)
        var friendlyHex = new Hex(friendlyPosition.Coordinates);

        // Act
        _sut.HandleHexSelection(friendlyHex);

        // Assert - should stay in target selection but not switch to the friendly unit
        _sut.CurrentStep.ShouldBe(WeaponsAttackStep.TargetSelection);
        _battleMapViewModel.SelectedUnit.ShouldBe(enemy);
        _sut.Attacker.ShouldBe(attacker);
        _sut.SelectedTarget.ShouldBe(enemy);
    }

    [Fact]
    public void HandleHexSelection_DoesNotSelectEnemyUnit_WhenNotInTargetSelectionStep()
    {
        // Arrange
        SetPhase(PhaseNames.WeaponsAttack);
        SetActivePlayer();
        
        // Set up an enemy unit
        var enemyPosition = new HexPosition(new HexCoordinates(2, 1), HexDirection.Bottom);
        var enemyUnit = _battleMapViewModel.Units.First(u => u.Owner!.Id != _player.Id);
        enemyUnit.Deploy(enemyPosition, null);
        
        // Create hex with an enemy unit
        var enemyHex = new Hex(enemyPosition.Coordinates);

        // Act
        _sut.HandleHexSelection(enemyHex);

        // Assert
        _sut.CurrentStep.ShouldBe(WeaponsAttackStep.SelectingUnit);
        _battleMapViewModel.SelectedUnit.ShouldBeNull();
        _sut.SelectedTarget.ShouldBeNull();
    }

    [Fact]
    public void HandleHexSelection_DoesNotSelectOutOfRangeEnemy_WhenInActionSelection()
    {
        // Arrange
        SetPhase(PhaseNames.WeaponsAttack);
        SetActivePlayer();

        // Set up attacker (player's unit)
        var attackerPosition = new HexPosition(new HexCoordinates(1, 1), HexDirection.Bottom);
        var attacker = _battleMapViewModel.Units.First(u => u.Owner!.Id == _player.Id);
        attacker.Deploy(attackerPosition, null);
        attacker.AssignPilot(_pilot);
        _sut.HandleUnitSelectionFromList(attacker);

        // Set up an enemy unit far away (out of weapon rangeBracket)
        var enemyPosition = new HexPosition(new HexCoordinates(10, 10), HexDirection.Bottom);
        var enemyUnit = _battleMapViewModel.Units.First(u => u.Owner!.Id != _player.Id);
        enemyUnit.Deploy(enemyPosition, null);

        // Activate target selection

        // Create hex with an enemy unit
        var enemyHex = new Hex(enemyPosition.Coordinates);

        // Act
        _sut.HandleHexSelection(enemyHex);

        // Assert - should cancel target selection when clicking outside weapon rangeBracket
        _sut.CurrentStep.ShouldBe(WeaponsAttackStep.ActionSelection);
        _battleMapViewModel.SelectedUnit.ShouldBe(attacker);
        _sut.Attacker.ShouldBe(attacker);
        _sut.SelectedTarget.ShouldBeNull();
    }

    [Fact]
    public void CancelAction_DeselectsAttacker_WithoutSubmittingACommand_WhenInActionSelection()
    {
        // Arrange
        SetPhase(PhaseNames.WeaponsAttack);
        SetActivePlayer();
        var attacker = _battleMapViewModel.Units.First(u => u.Owner!.Id == _player.Id);
        attacker.Deploy(new HexPosition(new HexCoordinates(1, 1), HexDirection.Bottom), null);
        attacker.Parts[PartLocation.LeftTorso].TryAddComponent(new MediumLaser(), [1]).ShouldBeTrue();
        attacker.AssignPilot(_pilot);
        _sut.HandleUnitSelectionFromList(attacker);
        _sut.CurrentStep.ShouldBe(WeaponsAttackStep.ActionSelection);
        _sut.CanCancelAction.ShouldBeTrue();

        // Act
        _sut.CancelAction();

        // Assert
        _sut.CurrentStep.ShouldBe(WeaponsAttackStep.SelectingUnit);
        _sut.Attacker.ShouldBeNull();
        _commandPublisher.DidNotReceive().PublishCommand(Arg.Any<WeaponAttackDeclarationCommand>());
    }

    [Fact]
    public void CancelAction_ReturnsToActionSelection_AndClearsTargets_WhenInTargetSelection()
    {
        // Arrange
        SetPhase(PhaseNames.WeaponsAttack);
        SetActivePlayer();
        var attacker = _battleMapViewModel.Units.First(u => u.Owner!.Id == _player.Id);
        attacker.Deploy(new HexPosition(new HexCoordinates(1, 1), HexDirection.Bottom), null);
        attacker.Parts[PartLocation.LeftTorso].TryAddComponent(new MediumLaser(), [1]).ShouldBeTrue();
        attacker.AssignPilot(_pilot);
        var target = _battleMapViewModel.Units.First(u => u.Owner!.Id != _player.Id);
        var targetPosition = new HexPosition(new HexCoordinates(2, 1), HexDirection.Bottom);
        target.Deploy(targetPosition, null);

        _sut.HandleUnitSelectionFromList(attacker);
        _sut.HandleHexSelection(new Hex(targetPosition.Coordinates));
        _sut.CurrentStep.ShouldBe(WeaponsAttackStep.TargetSelection);
        _sut.CanCancelAction.ShouldBeTrue();

        // Act
        _sut.CancelAction();

        // Assert
        _sut.CurrentStep.ShouldBe(WeaponsAttackStep.ActionSelection);
        _sut.Attacker.ShouldBe(attacker);
        _sut.SelectedTarget.ShouldBeNull();
        _battleMapViewModel.IsWeaponSelectionVisible.ShouldBeFalse();
        _commandPublisher.DidNotReceive().PublishCommand(Arg.Any<WeaponAttackDeclarationCommand>());
    }

    [Fact]
    public void CancelAction_ClearsAimedShot_WhenTargetSelectionIsCancelled()
    {
        // Arrange
        var attackingPlayer = _game.Players[0];
        var targetPlayer = _game.Players[1];
        var attacker = _battleMapViewModel.Units.First(u => u.Owner!.Id == attackingPlayer.Id);
        var target = _battleMapViewModel.Units.First(u => u.Owner!.Id == targetPlayer.Id);

        var attackerPosition = new HexPosition(new HexCoordinates(5, 5), HexDirection.Top);
        var targetPosition = new HexPosition(new HexCoordinates(5, 4), HexDirection.Bottom);
        attacker.Deploy(attackerPosition, null);
        attacker.AssignPilot(_pilot);
        attacker.Parts[PartLocation.LeftTorso].TryAddComponent(new MediumLaser(), [1]).ShouldBeTrue();
        target.Deploy(targetPosition, null);

        _game.HandleCommand(new ChangeActivePlayerCommand
        {
            GameOriginId = Guid.NewGuid(),
            PlayerId = attackingPlayer.Id,
            UnitsToPlay = 1
        });

        _sut.HandleHexSelection(_game.BattleMap!.GetHexes().First(h => h.Coordinates == attackerPosition.Coordinates));
        _sut.HandleHexSelection(_game.BattleMap.GetHexes().First(h => h.Coordinates == targetPosition.Coordinates));

        var weapon = attacker.Parts.Values.SelectMany(p => p.GetComponents<Weapon>()).First();
        var weaponSelection = _sut.WeaponSelectionItems.First(ws => ws.Weapon == weapon);
        weaponSelection.IsSelected = true;
        weaponSelection.AimedShotTarget = PartLocation.Head;

        // Act
        _sut.CancelAction();

        // Re-enter target selection and select the same weapon again
        _sut.HandleHexSelection(_game.BattleMap.GetHexes().First(h => h.Coordinates == targetPosition.Coordinates));
        weaponSelection = _sut.WeaponSelectionItems.First(ws => ws.Weapon == weapon);
        weaponSelection.IsSelected = true;

        // Assert
        _sut.Attacker.ShouldBe(attacker);
        weaponSelection.AimedShotTarget.ShouldBeNull();
        weaponSelection.IsAimedShot.ShouldBeFalse();
    }

    [Fact]
    public void CancelAction_HidesAimedShotSelector_WhenTargetSelectionIsCancelled()
    {
        // Arrange
        SetPhase(PhaseNames.WeaponsAttack);
        SetActivePlayer();

        var attackerPosition = new HexPosition(new HexCoordinates(5, 5), HexDirection.Top);
        var targetPosition = new HexPosition(new HexCoordinates(5, 4), HexDirection.Bottom);

        var attacker = _battleMapViewModel.Units.First(u => u.Owner!.Id == _player.Id);
        var target = _battleMapViewModel.Units.First(u => u.Owner!.Id != _player.Id);

        attacker.Deploy(attackerPosition, null);
        attacker.Parts[PartLocation.LeftTorso].TryAddComponent(new MediumLaser(), [1]).ShouldBeTrue();
        attacker.AssignPilot(_pilot);
        target.Deploy(targetPosition, null);

        var headBreakdown = CreateAimedShotBreakdown();
        var otherBreakdown = CreateAimedShotBreakdown();
        _toHitCalculator.AddAimedShotModifier(Arg.Any<ToHitBreakdown>(), PartLocation.Head).Returns(headBreakdown);
        _toHitCalculator.AddAimedShotModifier(Arg.Any<ToHitBreakdown>(), PartLocation.CenterTorso).Returns(otherBreakdown);

        _sut.HandleUnitSelectionFromList(attacker);
        _sut.HandleHexSelection(new Hex(targetPosition.Coordinates));

        var weapon = attacker.Parts.Values.SelectMany(p => p.GetComponents<Weapon>()).First();
        var weaponVm = _sut.WeaponSelectionItems.First(w => w.Weapon == weapon);
        weaponVm.IsSelected = true;
        weaponVm.ShowAimedShotSelector();
        _battleMapViewModel.IsUnitPartSelectorVisible.ShouldBeTrue();

        // Act
        _sut.CancelAction();

        // Assert
        _sut.CurrentStep.ShouldBe(WeaponsAttackStep.ActionSelection);
        _battleMapViewModel.IsUnitPartSelectorVisible.ShouldBeFalse();
        _battleMapViewModel.UnitPartSelector.ShouldBeNull();
    }

    private static ToHitBreakdown CreateAimedShotBreakdown() => new()
    {
        GunneryBase = new GunneryRollModifier { Value = 4 },
        AttackerMovement = new AttackerMovementModifier { Value = 0, MovementType = MovementType.StandingStill },
        TargetMovement = new TargetMovementModifier { Value = 0, HexesMoved = 1 },
        OtherModifiers = [],
        RangeModifier = new RangeRollModifier
        {
            Value = 0,
            Range = RangeBracket.Medium,
            Distance = 5,
            WeaponName = "Medium Laser"
        },
        TerrainModifiers = [],
        HasLineOfSight = true,
        FiringArc = FiringArc.Front
    };

    [Fact]
    public void CanCancelAction_IsFalse_WhileSelectingAUnitOrConfiguringWeapons()
    {
        SetPhase(PhaseNames.WeaponsAttack);
        SetActivePlayer();
        _sut.CanCancelAction.ShouldBeFalse();

        var attacker = _battleMapViewModel.Units.First(u => u.Owner!.Id == _player.Id);
        attacker.Deploy(new HexPosition(new HexCoordinates(1, 1), HexDirection.Bottom), null);
        attacker.AssignPilot(_pilot);
        _sut.HandleHexSelection(_game.BattleMap!.GetHexes()
            .First(h => h.Coordinates == attacker.Position!.Coordinates));
        _sut.GetAvailableActions().First(a => a.Label == "Turn Torso").OnExecute();
        _sut.CurrentStep.ShouldBe(WeaponsAttackStep.WeaponsConfiguration);

        _sut.CanCancelAction.ShouldBeFalse();
    }

    [Fact]
    public void GetAvailableActions_NoSelectedUnit_ReturnsEmpty()
    {
        // Act
        var actions = _sut.GetAvailableActions();

        // Assert
        actions.ShouldBeEmpty();
    }

    [Fact]
    public void GetAvailableActions_NotInActionSelectionStep_ReturnsEmpty()
    {
        // Arrange
        _unit1.Deploy(new HexPosition(1, 1, HexDirection.Bottom), null);
        _sut.HandleUnitSelectionFromList(_unit1);
        IEnumerable<StateAction> actions = _sut.GetAvailableActions().ToList();
        var torsoAction = actions.First(a => a.Label == "Turn Torso");
        torsoAction.OnExecute(); // This puts us in the WeaponsConfiguration step

        // Act
        actions = _sut.GetAvailableActions();

        // Assert
        actions.ShouldBeEmpty();
    }

    [Fact]
    public void GetAvailableActions_InActionSelection_ReturnsTorsoAndTargetOptions()
    {
        // Arrange
        _unit1.Deploy(new HexPosition(1, 1, HexDirection.Bottom), null);
        _sut.HandleUnitSelectionFromList(_unit1);

        // Act
        var actions = _sut.GetAvailableActions().ToList();

        // Assert
        actions.Count.ShouldBe(3); // Skip Attack, Turn Torso, Select Target
        actions[0].Label.ShouldBe("Skip Attack");
        actions[1].Label.ShouldBe("Turn Torso");
        actions[2].Label.ShouldBe("Select Target");
    }
    
    [Fact]
    public void GetAvailableActions_InActionSelection_ReturnsSkipOnly_WhenUnitIsImmobile()
    {
        // Arrange
        _sut.HandleUnitSelectionFromList(_unit1);
        var shutdownData = new ShutdownData { Reason = ShutdownReason.Voluntary, Turn = 1 };
        _unit1.Shutdown(shutdownData);

        // Act
        var actions = _sut.GetAvailableActions().ToList();

        // Assert
        actions.Count.ShouldBe(1); // Skip Attack only
        actions[0].Label.ShouldBe("Skip Attack");
    }
    
    [Fact]
    public void GetAvailableActions_InActionSelection_DoesNotIncludeSelectTarget_WhenSensorsAreDestroyed()
    {
        // Arrange
        _unit1.Deploy(new HexPosition(1, 1, HexDirection.Bottom), null);
        _sut.HandleUnitSelectionFromList(_unit1);
        // Destroy sensors
        var sensors = _unit1.GetAllComponents<Sensors>().First();
        sensors.Hit(); 
        sensors.Hit();

        // Act
        var actions = _sut.GetAvailableActions().ToList();

        // Assert
        actions.Select(a => a.Label).ShouldBe(["Skip Attack", "Turn Torso"]);
    }

    [Fact]
    public void GetAvailableActions_TorsoRotationAction_TransitionsToWeaponsConfiguration()
    {
        // Arrange
        _unit1.Deploy(new HexPosition(1, 1, HexDirection.Bottom), null);
        _sut.HandleUnitSelectionFromList(_unit1);
        var actions = _sut.GetAvailableActions().ToList();
        var torsoAction = actions.First(a => a.Label == "Turn Torso");

        // Act
        torsoAction.OnExecute();

        // Assert
        _sut.CurrentStep.ShouldBe(WeaponsAttackStep.WeaponsConfiguration);
        _sut.ActionLabel.ShouldBe("Configure weapons");
    }

    [Fact]
    public void HandleUnitSelectionFromList_WhenEnemyInRangeInActionSelection_SelectsTargetDirectly()
    {
        // Arrange
        SetPhase(PhaseNames.WeaponsAttack);
        SetActivePlayer();
        var attacker = _battleMapViewModel.Units.First(u => u.Owner!.Id == _player.Id);
        attacker.Deploy(new HexPosition(new HexCoordinates(1, 1), HexDirection.Bottom), null);
        attacker.Parts[PartLocation.LeftTorso].TryAddComponent(new MediumLaser(), [1]).ShouldBeTrue();
        attacker.AssignPilot(_pilot);
        var target = _battleMapViewModel.Units.First(u => u.Owner!.Id != _player.Id);
        target.Deploy(new HexPosition(new HexCoordinates(2, 1), HexDirection.Bottom), null);
        _sut.HandleUnitSelectionFromList(attacker);
        _sut.CurrentStep.ShouldBe(WeaponsAttackStep.ActionSelection);

        // Act
        _sut.HandleUnitSelectionFromList(target);

        // Assert
        _sut.CurrentStep.ShouldBe(WeaponsAttackStep.TargetSelection);
        _sut.ActionLabel.ShouldBe("Select Target");
        _sut.SelectedTarget.ShouldBe(target);
        _sut.Attacker.ShouldBe(attacker);
        _sut.WeaponSelectionItems.ShouldNotBeEmpty();
        _battleMapViewModel.IsWeaponSelectionVisible.ShouldBeTrue();
    }

    [Fact]
    public void GetAvailableActions_SelectTargetAction_StillTransitionsToTargetSelection()
    {
        // Arrange - the explicit action remains as an alternative entry point
        _unit1.Deploy(new HexPosition(1, 1, HexDirection.Bottom), null);
        _sut.HandleUnitSelectionFromList(_unit1);
        var actions = _sut.GetAvailableActions().ToList();
        var selectTargetAction = actions.First(a => a.Label == "Select Target");

        // Act
        selectTargetAction.OnExecute();

        // Assert
        _sut.CurrentStep.ShouldBe(WeaponsAttackStep.TargetSelection);
        _sut.ActionLabel.ShouldBe("Select Target");
        _sut.SelectedTarget.ShouldBeNull();
    }

    [Fact]
    public void HandleFacingSelection_HidesDirectionSelector()
    {
        // Arrange
        _unit1.Deploy(new HexPosition(1, 1, HexDirection.Bottom), null);
        _sut.HandleUnitSelectionFromList(_unit1);
        var actions = _sut.GetAvailableActions().ToList();
        var torsoAction = actions.First(a => a.Label == "Turn Torso");
        torsoAction.OnExecute();

        // Act
        _sut.HandleFacingSelection(HexDirection.BottomLeft);

        // Assert
        _battleMapViewModel.IsDirectionSelectorVisible.ShouldBeFalse();
        _sut.ActionLabel.ShouldBe("Select action");
    }

    [Fact]
    public void HandleUnitSelection_HighlightsWeaponRanges_WhenUnitIsSelected()
    {
        // Arrange
        var position = new HexPosition(new HexCoordinates(1, 1), HexDirection.Bottom);
        _unit1.Deploy(position, null);
        _unit1.Parts[PartLocation.LeftTorso].TryAddComponent(new MediumLaser(),[1]).ShouldBeTrue();
        
        // Act
        _sut.HandleUnitSelectionFromList(_unit1);

        // Assert
        var highlightedHexes = _game.BattleMap!.GetHexes().Where(h => _battleMapViewModel.Highlights.Has<AttackReachableHighlight>(h.Coordinates)).ToList();
        highlightedHexes.ShouldNotBeEmpty();
    }

    [Fact]
    public void HandleUnitSelection_AttackReachableHighlight_WeaponNamesMatchGetWeaponsInRange_PerHex()
    {
        // Arrange
        var position = new HexPosition(new HexCoordinates(1, 1), HexDirection.Bottom);
        _unit1.Deploy(position, null);
        _unit1.Parts[PartLocation.LeftTorso].TryAddComponent(new MediumLaser(), [1]).ShouldBeTrue();

        // Act
        _sut.HandleUnitSelectionFromList(_unit1);

        // Assert — reverse hex → weapon list must match the same rangeBracket data exposed by GetWeaponsInRange
        var highlightedHexes = _game.BattleMap!.GetHexes().Where(h => _battleMapViewModel.Highlights.Has<AttackReachableHighlight>(h.Coordinates)).ToList();
        highlightedHexes.ShouldNotBeEmpty();

        foreach (var hex in highlightedHexes)
        {
            var highlight = _battleMapViewModel.Highlights.Get(hex.Coordinates).OfType<AttackReachableHighlight>().Single();
            var expectedNames = _sut.GetWeaponsInRange(hex.Coordinates).Select(w => w.Name).OrderBy(n => n, StringComparer.InvariantCulture).ToList();
            highlight.WeaponNames.OrderBy(n => n, StringComparer.InvariantCulture).ToList().ShouldBe(expectedNames);
        }
    }
    
    [Fact]
    public void HandleUnitSelection_ShouldNotHighlightHexes_WhenUnitIsImmobile()
    {
        // Arrange
        var position = new HexPosition(new HexCoordinates(1, 1), HexDirection.Bottom);
        _unit1.Deploy(position, null);
        _unit1.Shutdown(new ShutdownData{Reason = ShutdownReason.Voluntary, Turn = 0}); // Make the unit immobile
        
        // Act
        _sut.HandleUnitSelectionFromList(_unit1);

        // Assert
        var highlightedHexes = _game.BattleMap!.GetHexes().Where(h => _battleMapViewModel.Highlights.Has<AttackReachableHighlight>(h.Coordinates)).ToList();
        highlightedHexes.ShouldBeEmpty("No hexes should be highlighted for an immobile unit");
    }

    [Fact]
    public void HandleUnitSelection_ClearsPreviousHighlights_WhenSelectingNewUnit()
    {
        // Arrange
        var position1 = new HexPosition(new HexCoordinates(1, 1), HexDirection.Bottom);
        var position2 = new HexPosition(new HexCoordinates(2, 2), HexDirection.Bottom);
        var unit1= _battleMapViewModel.Units.First(u => u.Owner!.Id == _player.Id);
        var unit2 = _battleMapViewModel.Units.Last(u => u.Owner!.Id == _player.Id);
        unit1.Deploy(position1, null);
        unit1.Parts[PartLocation.LeftTorso].TryAddComponent(new MediumLaser(),[1]).ShouldBeTrue();
        unit2.AssignPilot(_pilot);
        unit2.Parts[PartLocation.LeftTorso].TryAddComponent(new MediumLaser(),[1]).ShouldBeTrue();
        unit2.Deploy(position2, null);
        _sut.HandleHexSelection(_game.BattleMap!.GetHexes().First(h=>h.Coordinates==position1.Coordinates));
        _sut.HandleUnitSelectionFromList(unit1);
        var firstHighlightedHexes = _game.BattleMap.GetHexes().Where(h => _battleMapViewModel.Highlights.Has<AttackReachableHighlight>(h.Coordinates)).ToList();

        // Act
        _sut.HandleHexSelection(_game.BattleMap.GetHexes().First(h=>h.Coordinates==position2.Coordinates));
        _sut.HandleUnitSelectionFromList(unit2);

        // Assert
        var secondHighlightedHexes = _game.BattleMap.GetHexes().Where(h => _battleMapViewModel.Highlights.Has<AttackReachableHighlight>(h.Coordinates)).ToList();
        secondHighlightedHexes.ShouldNotBeEmpty();
        // Check that at least some hexes are different (since units are in different positions)
        secondHighlightedHexes.ShouldNotBe(firstHighlightedHexes);
    }

    [Fact]
    public void HandleUnitSelection_ShouldNotHighlightRangesForUnavailableWeapons()
    {
        // Arrange
        var position = new HexPosition(new HexCoordinates(1, 1), HexDirection.Bottom);
        _unit1.Deploy(position, null);
        var weapon1 = new MediumLaser();
        var weapon2 = new MediumLaser();
        _unit1.Parts[PartLocation.LeftArm].TryAddComponent(weapon1, [1]).ShouldBeTrue();
        _unit1.Parts[PartLocation.RightArm].TryAddComponent(weapon2, [1]).ShouldBeTrue();
        _unit1.AssignPilot(_pilot);

        // Get the weapon ranges when both weapons are available
        _sut.HandleUnitSelectionFromList(_unit1);
        var highlightedHexesWithBothWeapons = _game.BattleMap!.GetHexes()
            .Where(h => _battleMapViewModel.Highlights.Has<AttackReachableHighlight>(h.Coordinates))
            .ToHashSet();

        // Reset selection
        _sut.HandleUnitSelectionFromList(_unit2);
        _battleMapViewModel.ClearHighlights();
        
        // Destroy one weapon to make it unavailable
        weapon1.Hit();
        weapon1.IsDestroyed.ShouldBeTrue();

        // Act
        _sut.HandleUnitSelectionFromList(_unit1);

        // Assert
        var highlightedHexesWithOneWeapon = _game.BattleMap!.GetHexes()
            .Where(h => _battleMapViewModel.Highlights.Has<AttackReachableHighlight>(h.Coordinates))
            .ToHashSet();

        // The destroyed weapon should not contribute to highlighted hexes
        highlightedHexesWithOneWeapon.Count.ShouldBeLessThan(highlightedHexesWithBothWeapons.Count);
        
        // Verify that only the available weapon is in the ranges
        var weaponsInRange = _sut.GetWeaponsInRange(highlightedHexesWithOneWeapon.First().Coordinates);
        weaponsInRange.ShouldNotBeEmpty();
        weaponsInRange.ShouldAllBe(w => w.IsAvailableForAttack());
    }

    [Fact]
    public void ResetUnitSelection_ClearsWeaponRangeHighlights()
    {
        // Arrange
        var position1 = new HexPosition(new HexCoordinates(1, 1), HexDirection.Bottom);
        var position2 = new HexPosition(new HexCoordinates(2, 2), HexDirection.Bottom);
        _unit1.Deploy(position1, null);
        _unit1.Parts[PartLocation.LeftTorso].TryAddComponent(new MediumLaser(),[1]).ShouldBeTrue();
        _unit2.Deploy(position2, null);
        _unit2.Parts[PartLocation.LeftTorso].TryAddComponent(new MediumLaser(),[1]).ShouldBeTrue();
        _unit1.AssignPilot(_pilot);
        _unit2.AssignPilot(new MechWarrior("Test", "Pilot"));
        
        // Act
        _sut.HandleUnitSelectionFromList(_unit1);
        var firstUnitHighlightedHexes = _game.BattleMap!.GetHexes().Where(h => _battleMapViewModel.Highlights.Has<AttackReachableHighlight>(h.Coordinates)).ToList();
        _sut.HandleUnitSelectionFromList(_unit2);
        var secondUnitHighlightedHexes = _game.BattleMap.GetHexes().Where(h => _battleMapViewModel.Highlights.Has<AttackReachableHighlight>(h.Coordinates)).ToList();

        // Assert
        firstUnitHighlightedHexes.ShouldNotBeEmpty();
        secondUnitHighlightedHexes.ShouldNotBeEmpty();
        secondUnitHighlightedHexes.ShouldNotBe(firstUnitHighlightedHexes);
    }

    [Fact]
    public void HandleTorsoRotation_UpdatesWeaponRangeHighlights()
    {
        // Arrange
        var position = new HexPosition(new HexCoordinates(1, 1), HexDirection.Bottom);
        _unit1.Deploy(position, null);
        _unit1.Parts[PartLocation.LeftTorso].TryAddComponent(new MediumLaser(),[1]).ShouldBeTrue();
        _sut.HandleUnitSelectionFromList(_unit1);
        var firstHighlightedHexes = _game.BattleMap!.GetHexes().Where(h => _battleMapViewModel.Highlights.Has<AttackReachableHighlight>(h.Coordinates)).ToList();
        
        // Act
        ((Mech)_unit1).RotateTorso(HexDirection.BottomLeft);
        _sut.HandleTorsoRotation(_unit1.Id);
        var secondHighlightedHexes = _game.BattleMap.GetHexes().Where(h => _battleMapViewModel.Highlights.Has<AttackReachableHighlight>(h.Coordinates)).ToList();

        // Assert
        firstHighlightedHexes.ShouldNotBeEmpty();
        secondHighlightedHexes.ShouldNotBeEmpty();
        // Since we rotated the torso, the highlighted hexes should be different
        secondHighlightedHexes.ShouldNotBe(firstHighlightedHexes);
    }

    [Fact]
    public void HandleTorsoRotation_DoesNotUpdateHighlights_WhenDifferentUnit()
    {
        // Arrange
        var position = new HexPosition(new HexCoordinates(1, 1), HexDirection.Bottom);
        _unit1.Deploy(position, null);
        _unit1.Parts[PartLocation.LeftTorso].TryAddComponent(new MediumLaser(),[1]).ShouldBeTrue();
        _sut.HandleUnitSelectionFromList(_unit1);
        var firstHighlightedHexes = _game.BattleMap!.GetHexes().Where(h => _battleMapViewModel.Highlights.Has<AttackReachableHighlight>(h.Coordinates)).ToList();
        
        // Act
        ((Mech)_unit1).RotateTorso(HexDirection.BottomLeft);
        _sut.HandleTorsoRotation(Guid.NewGuid()); // Different unit ID
        var secondHighlightedHexes = _game.BattleMap.GetHexes().Where(h => _battleMapViewModel.Highlights.Has<AttackReachableHighlight>(h.Coordinates)).ToList();

        // Assert
        firstHighlightedHexes.ShouldNotBeEmpty();
        secondHighlightedHexes.ShouldNotBeEmpty();
        // Since we tried to rotate a different unit's torso, the highlighted hexes should remain the same
        secondHighlightedHexes.ShouldBe(firstHighlightedHexes);
    }

    [Fact]
    public void HandleUnitSelection_DoesNotHighlightRanges_WhenUnitHasNoWeapons()
    {
        // Arrange
        var position = new HexPosition(new HexCoordinates(1, 1), HexDirection.Bottom);
        var unitDataNoWeapons = MechFactoryTests.CreateDummyMechData();
        // Remove all weapons from the unit
        unitDataNoWeapons = unitDataNoWeapons with
        {
           Equipment = []
        };
        var unitNoWeapons = _mechFactory.Create(unitDataNoWeapons);
        _player.AddUnit(unitNoWeapons);
        unitNoWeapons.Deploy(position, null);

        // Act
        _sut.HandleUnitSelectionFromList(unitNoWeapons);

        // Assert
        var highlightedHexes = _game.BattleMap!.GetHexes().Where(h => _battleMapViewModel.Highlights.Has<AttackReachableHighlight>(h.Coordinates)).ToList();
        highlightedHexes.ShouldBeEmpty();
    }

    [Fact]
    public void HandleUnitSelection_HighlightsWeaponRanges_FromDifferentLocations()
    {
        // Arrange
        var position = new HexPosition(new HexCoordinates(1, 1), HexDirection.Bottom);
        // Overwrite unit data with weapons in different locations
        var unitData = MechFactoryTests.CreateDummyMechData() with
        {
            Equipment = [
                new ComponentData
                {
                    Type = MakaMekComponent.LRM5,
                    Assignments = [new LocationSlotAssignment(PartLocation.LeftTorso, 1, 1)]
                },
                new ComponentData
                {
                    Type = MakaMekComponent.MediumLaser,
                    Assignments = [new LocationSlotAssignment(PartLocation.RightTorso, 1, 1)]
                },
                new ComponentData
                {
                    Type = MakaMekComponent.MediumLaser,
                    Assignments = [new LocationSlotAssignment(PartLocation.CenterTorso, 1, 1)]
                },
                new ComponentData
                {
                    Type = MakaMekComponent.MediumLaser,
                    Assignments = [new LocationSlotAssignment(PartLocation.LeftLeg, 1, 1)]
                },
                new ComponentData
                {
                    Type = MakaMekComponent.MediumLaser,
                    Assignments = [new LocationSlotAssignment(PartLocation.RightLeg, 1, 1)]
                }
            ]
        };

        var unit = _mechFactory.Create(unitData);
        _player.AddUnit(unit);
        unit.AssignPilot(_pilot);
        unit.Deploy(position, null);

        // Act
        _sut.HandleUnitSelectionFromList(unit);

        // Assert
        var highlightedHexes = _game.BattleMap!.GetHexes().Where(h => _battleMapViewModel.Highlights.Has<AttackReachableHighlight>(h.Coordinates)).ToList();
        highlightedHexes.ShouldNotBeEmpty();
    }

    [Fact]
    public void HighlightWeaponRanges_DoesNotHighlightBlockingHex_OnlyBlockedTargetHex()
    {
        // Arrange - use the actual game map and configure hexes for LOS blocking
        var attackerCoords = new HexCoordinates(1, 1);
        var blockedTargetCoords = new HexCoordinates(1, 4);
        var blockingHexCoords = new HexCoordinates(1, 3);

        // Get the actual map from the game
        var map = _game.BattleMap!;
        
        var blockedTargetHex = map.GetHex(blockedTargetCoords);
        
        // Add blocking level
        var blockingHex = new Hex(blockingHexCoords,5);
        ((BattleMap)map).AddHex(blockingHex);

        var attacker = _battleMapViewModel.Units.First(u => u.Owner!.Id == _player.Id);
        attacker.Deploy(new HexPosition(attackerCoords, HexDirection.Bottom), null);
        attacker.Parts[PartLocation.LeftTorso].TryAddComponent(new MediumLaser(), [1]).ShouldBeTrue();
        attacker.AssignPilot(_pilot);

        // Act
        _sut.HandleUnitSelectionFromList(attacker);

        // Assert — blocked target hex is highlighted, but the blocking hex itself is not
        _battleMapViewModel.Highlights.Has<LosBlockingHighlight>(blockedTargetHex!.Coordinates).ShouldBeTrue();
        _battleMapViewModel.Highlights.Has<LosBlockingHighlight>(blockingHex.Coordinates).ShouldBeFalse();
        var blockingLosHighlight = _battleMapViewModel.Highlights.Get(blockedTargetHex.Coordinates).First(h=>h is LosBlockingHighlight) as LosBlockingHighlight;
        blockingLosHighlight!.BlockingHex.ShouldBe(blockingHexCoords);
        blockingLosHighlight.Reason.ShouldBe(LineOfSightBlockReason.Elevation);
    }

    [Fact]
    public void HighlightWeaponRanges_AirborneDfaBehindAHill_IsReachableWhileAGroundedUnitIsBlocked()
    {
        // Arrange - a non-adjacent level-5 hill sits between the attacker and the target hex
        SetPhase(PhaseNames.WeaponsAttack);
        SetActivePlayer();
        var attackerPosition = new HexPosition(new HexCoordinates(2, 2), HexDirection.Bottom);
        var targetPosition = new HexPosition(new HexCoordinates(2, 6), HexDirection.Bottom);
        _game.BattleMap!.GetHex(new HexCoordinates(2, 4))!.WithLevel(5);

        var attacker = _battleMapViewModel.Units.First(u => u.Owner!.Id == _player.Id);
        attacker.Deploy(attackerPosition, null);
        attacker.AssignPilot(_pilot);
        attacker.Parts[PartLocation.RightArm].TryAddComponent(new MediumLaser(), [1]).ShouldBeTrue();

        var target = _battleMapViewModel.Units.First(u => u.Owner!.Id != _player.Id);
        var airborneTarget = _battleMapViewModel.Units
            .Last(u => u.Owner!.Id != _player.Id);

        // Act - the grounded unit is blocked
        target.Deploy(targetPosition, null);
        _sut.HandleUnitSelectionFromList(attacker);
        var groundedHex = _game.BattleMap.GetHex(targetPosition.Coordinates)!;
        _battleMapViewModel.Highlights.Has<LosBlockingHighlight>(groundedHex.Coordinates).ShouldBeTrue(
            "the grounded unit is below the hill");
        _sut.GetWeaponsInRange(targetPosition.Coordinates).ShouldBeEmpty();

        // Act - a co-located DFA attacker is airborne and therefore clears the hill
        airborneTarget.Deploy(targetPosition with { AirborneLevel = 7 }, null);
        _battleMapViewModel.ClearHighlights();
        _sut.HandleUnitSelectionFromList(attacker);
        _battleMapViewModel.Highlights.Has<LosBlockingHighlight>(groundedHex.Coordinates).ShouldBeFalse(
            "an airborne occupant makes the hex reachable");
        _sut.GetWeaponsInRange(targetPosition.Coordinates).ShouldNotBeEmpty();
    }

    [Fact]
    public void SelectedTarget_GatesWeaponsByThatUnitsOwnLos_WhenGroundedAndAirborneShareAHex()
    {
        // Arrange - two enemies share one hex; only one of them is an airborne DFA attacker
        SetPhase(PhaseNames.WeaponsAttack);
        SetActivePlayer();
        var attackerPosition = new HexPosition(new HexCoordinates(2, 2), HexDirection.Bottom);
        var targetPosition = new HexPosition(new HexCoordinates(2, 6), HexDirection.Bottom);
        _game.BattleMap!.GetHex(new HexCoordinates(2, 4))!.WithLevel(5);

        var attacker = _battleMapViewModel.Units.First(u => u.Owner!.Id == _player.Id);
        attacker.Deploy(attackerPosition, null);
        attacker.AssignPilot(_pilot);
        attacker.Parts[PartLocation.RightArm].TryAddComponent(new MediumLaser(), [1]).ShouldBeTrue();

        var enemies = _battleMapViewModel.Units
            .Where(u => u.Owner!.Id != _player.Id)
            .Take(2)
            .ToList();
        var airborne = enemies[0];
        var grounded = enemies[1];
        airborne.Deploy(targetPosition with { AirborneLevel = 7 }, null);
        grounded.Deploy(targetPosition, null);

        _sut.HandleUnitSelectionFromList(attacker);

        // Act - select the grounded unit first
        _sut.HandleUnitSelectionFromList(grounded);

        // Assert - the hex is highlighted (an occupant is visible), but the grounded unit's own
        // LOS blocks every weapon
        _sut.SelectedTarget.ShouldBe(grounded);
        _sut.WeaponSelectionItems.Any(vm => vm.IsInRange).ShouldBeFalse(
            "the grounded target is still below the hill");

        // Act - select the airborne unit
        _sut.HandleUnitSelectionFromList(airborne);

        // Assert - the same hex is now reachable through the airborne unit's own LOS
        _sut.SelectedTarget.ShouldBe(airborne);
        _sut.WeaponSelectionItems.Any(vm => vm.IsInRange).ShouldBeTrue(
            "the airborne target clears the hill");
    }

    [Fact]
    public void ConfirmWeaponSelections_UsesTheSelectedCoLocatedTargetId()
    {
        // Arrange
        SetPhase(PhaseNames.WeaponsAttack);
        SetActivePlayer();
        var attackerPosition = new HexPosition(new HexCoordinates(2, 2), HexDirection.Bottom);
        var targetPosition = new HexPosition(new HexCoordinates(2, 6), HexDirection.Bottom);
        _game.BattleMap!.GetHex(new HexCoordinates(2, 4))!.WithLevel(5);

        var attacker = _battleMapViewModel.Units.First(u => u.Owner!.Id == _player.Id);
        attacker.Deploy(attackerPosition, null);
        attacker.AssignPilot(_pilot);
        attacker.Parts[PartLocation.RightArm].TryAddComponent(new MediumLaser(), [1]).ShouldBeTrue();

        var enemies = _battleMapViewModel.Units
            .Where(u => u.Owner!.Id != _player.Id)
            .Take(2)
            .ToList();
        enemies[0].Deploy(targetPosition with { AirborneLevel = 7 }, null);
        enemies[1].Deploy(targetPosition, null);

        _sut.HandleUnitSelectionFromList(attacker);
        _sut.HandleUnitSelectionFromList(enemies[0]);

        var weapon = attacker.Parts.Values
            .SelectMany(p => p.GetComponents<Weapon>())
            .First(w => _sut.WeaponSelectionItems.Any(vm => vm.Weapon == w && vm.IsInRange));
        _sut.WeaponSelectionItems.First(vm => vm.Weapon == weapon).IsSelected = true;

        // Act
        _sut.ConfirmWeaponSelections();

        // Assert
        _commandPublisher.Received(1).PublishCommand(Arg.Is<WeaponAttackDeclarationCommand>(cmd =>
            cmd.WeaponTargets.Count == 1
            && cmd.WeaponTargets[0].TargetId == enemies[0].Id));
    }

    [Fact]
    public void GetWeaponsInRange_ReturnsEmptyList_WhenNoUnitSelected()
    {
        // Arrange
        var targetCoordinates = new HexCoordinates(2, 2);

        // Act
        var weapons = _sut.GetWeaponsInRange(targetCoordinates);

        // Assert
        weapons.ShouldBeEmpty();
    }

    [Fact]
    public void GetWeaponsInRange_ReturnsWeaponsInRange_WhenTargetInForwardArc()
    {
        // Arrange
        var position = new HexPosition(new HexCoordinates(1, 1), HexDirection.Bottom);
        _unit1.Deploy(position, null);
        _unit1.Parts[PartLocation.LeftTorso].TryAddComponent(new MediumLaser(),[1]).ShouldBeTrue();
        _sut.HandleUnitSelectionFromList(_unit1);
        var targetCoordinates = new HexCoordinates(1, 3); // Two hexes directly in front

        // Act
        var weapons = _sut.GetWeaponsInRange(targetCoordinates);

        // Assert
        weapons.ShouldNotBeEmpty();
        // All weapons from torso and arms should be able to fire forward
        weapons.Count.ShouldBe(_unit1.Parts
            .Where(p => p.Value.Location 
                is PartLocation.LeftArm 
                or PartLocation.RightArm 
                or PartLocation.LeftTorso 
                or PartLocation.RightTorso
                or PartLocation.CenterTorso)
            .SelectMany(p => p.Value.GetComponents<Weapon>())
            .Count());
    }

    [Fact]
    public void GetWeaponsInRange_ReturnsNoWeapons_WhenTargetOutOfRange()
    {
        // Arrange
        var position = new HexPosition(new HexCoordinates(1, 1), HexDirection.Bottom);
        _unit1.Deploy(position, null);
        _unit1.Parts[PartLocation.LeftTorso].TryAddComponent(new MediumLaser(),[1]).ShouldBeTrue();
        _sut.HandleUnitSelectionFromList(_unit1);
        // Get maximum weapon rangeBracket
        var maxRange = _unit1.Parts.Values
            .SelectMany(p => p.GetComponents<Weapon>())
            .Max(w => w.Range!.LongRange);
        var targetCoordinates = new HexCoordinates(1, maxRange + 2); // Beyond maximum rangeBracket

        // Act
        var weapons = _sut.GetWeaponsInRange(targetCoordinates);

        // Assert
        weapons.ShouldBeEmpty();
    }

    [Fact]
    public void HandleUnitSelection_UpdatesWeaponViewModels_AndRestrictsLegWeapons_WhenAttackerHasPartialCover()
    {
        // Arrange
        SetPhase(PhaseNames.WeaponsAttack);
        SetActivePlayer();

        // Target at (1, 3)
        var targetPosition = new HexPosition(new HexCoordinates(1, 3), HexDirection.Top);
        var target = _battleMapViewModel.Units.First(u => u.Owner!.Id != _player.Id);
        target.Deploy(targetPosition, null);

        // Attacker at (1, 1)
        var attackerPosition = new HexPosition(new HexCoordinates(1, 1), HexDirection.Bottom);
        var attacker = _battleMapViewModel.Units.First(u => u.Owner!.Id == _player.Id);
        attacker.Deploy(attackerPosition, null);
        attacker.AssignPilot(_pilot);

        // Add an arm weapon so the target can still be selected, then the leg weapon whose
        // restriction is under test.
        attacker.Parts[PartLocation.RightArm].TryAddComponent(new MediumLaser(), [1]).ShouldBeTrue();
        attacker.Parts[PartLocation.RightLeg].TryAddComponent(new MediumLaser(), [4]).ShouldBeTrue();
        
        // Create partial cover from target to attacker by setting (1, 2) to level 1
        var hillHex = _game.BattleMap!.GetHexes().First(h => h.Coordinates == new HexCoordinates(1, 2));
        var levelProperty = typeof(Hex).GetProperty(nameof(Hex.Level));
        levelProperty!.SetValue(hillHex, 1);
        
        _localizationService.GetString("WeaponRestriction_PartialCoverLegs").Returns("Partial cover legs restriction");

        // Act
        // 1. Select attacker
        _sut.HandleUnitSelectionFromList(attacker);
        // 2. Transition to target selection
        // 3. Select target
        _sut.HandleHexSelection(new Hex(targetPosition.Coordinates));

        // Assert
        var legWeaponVm = _sut.WeaponSelectionItems.First(vm => vm.Weapon.FirstMountPart?.Location == PartLocation.RightLeg);
        legWeaponVm.IsEnabled.ShouldBeFalse();
        legWeaponVm.RestrictionReason.ShouldBe("Partial cover legs restriction");
    }

    [Fact]
    public void HandleUnitSelection_UpdatesWeaponViewModels_AndLeavesNonLegWeaponsEnabled_WhenAttackerHasPartialCover()
    {
        // Arrange
        SetPhase(PhaseNames.WeaponsAttack);
        SetActivePlayer();

        var targetPosition = new HexPosition(new HexCoordinates(1, 3), HexDirection.Top);
        var target = _battleMapViewModel.Units.First(u => u.Owner!.Id != _player.Id);
        target.Deploy(targetPosition, null);

        var attackerPosition = new HexPosition(new HexCoordinates(1, 1), HexDirection.Bottom);
        var attacker = _battleMapViewModel.Units.First(u => u.Owner!.Id == _player.Id);
        attacker.Deploy(attackerPosition, null);
        attacker.AssignPilot(_pilot);

        // Add an arm weapon at slot 4
        attacker.Parts[PartLocation.RightArm].TryAddComponent(new MediumLaser(), [4]).ShouldBeTrue();
        
        // Create partial cover
        var hillHex = _game.BattleMap!.GetHexes().First(h => h.Coordinates == new HexCoordinates(1, 2));
        typeof(Hex).GetProperty(nameof(Hex.Level))!.SetValue(hillHex, 1);

        // Act
        _sut.HandleUnitSelectionFromList(attacker);
        _sut.HandleHexSelection(new Hex(targetPosition.Coordinates));

        // Assert
        var armWeaponVm = _sut.WeaponSelectionItems.First(vm => vm.Weapon.FirstMountPart?.Location == PartLocation.RightArm);
        armWeaponVm.IsEnabled.ShouldBeTrue(); 
        armWeaponVm.RestrictionReason.ShouldBeNull();
    }

    [Fact]
    public void HandleUnitSelection_UpdatesWeaponViewModels_AndLegWeaponsRemainEnabled_WhenNoPartialCover()
    {
        // Arrange
        SetPhase(PhaseNames.WeaponsAttack);
        SetActivePlayer();

        var targetPosition = new HexPosition(new HexCoordinates(1, 3), HexDirection.Top);
        var target = _battleMapViewModel.Units.First(u => u.Owner!.Id != _player.Id);
        target.Deploy(targetPosition, null);

        var attackerPosition = new HexPosition(new HexCoordinates(1, 1), HexDirection.Bottom);
        var attacker = _battleMapViewModel.Units.First(u => u.Owner!.Id == _player.Id);
        attacker.Deploy(attackerPosition, null);
        attacker.AssignPilot(_pilot);

        attacker.Parts[PartLocation.RightLeg].TryAddComponent(new MediumLaser(), [4]).ShouldBeTrue();
        
        // No hill between them (level is 0)

        // Act
        _sut.HandleUnitSelectionFromList(attacker);
        _sut.HandleHexSelection(new Hex(targetPosition.Coordinates));
        _sut.HandleUnitSelectionFromList(target);

        // Assert
        var legWeaponVm = _sut.WeaponSelectionItems.First(vm => vm.Weapon.FirstMountPart?.Location == PartLocation.RightLeg);
        legWeaponVm.RestrictionReason.ShouldBeNull();
        legWeaponVm.IsEnabled.ShouldBeTrue();
    }

    [Fact]
    public void GetWeaponSelectionItems_WhenNoAttackerOrTarget_ReturnsEmptyList()
    {
        // Act
        var items = _sut.WeaponSelectionItems;

        // Assert
        items.ShouldBeEmpty();
    }

    [Fact]
    public void GetWeaponSelectionItems_WhenAttackerSelected_CreatesViewModelsForAllWeapons()
    {
        // Arrange
        var unit = _battleMapViewModel.Units.First(u => u.Owner!.Id == _player.Id);
        unit.Parts[PartLocation.LeftTorso].TryAddComponent(new MediumLaser(),[1]).ShouldBeTrue();
        var position = new HexPosition(new HexCoordinates(1, 1), HexDirection.Bottom);
        unit.Deploy(position, null);
        
        _sut.HandleHexSelection(_game.BattleMap!.GetHexes().First(h=>h.Coordinates==position.Coordinates));
        _sut.HandleUnitSelectionFromList(unit);

        // Act
        var items = _sut.WeaponSelectionItems.ToList();

        // Assert
        items.ShouldNotBeEmpty();
        items.Count.ShouldBe(unit.Parts.Values.Sum(p => p.GetComponents<Weapon>().Count()));
        items.All(i => !i.IsEnabled).ShouldBeTrue();
        items.All(i => !i.IsSelected).ShouldBeTrue();
        items.All(i => i.Target == null).ShouldBeTrue();
    }
    
    [Fact]
    public void GetWeaponSelectionItems_WhenTargetIsNotSelected_UpdatesAvailabilityBasedOnRange()
    {
        // Arrange
        var attacker = _battleMapViewModel.Units.First(u => u.Owner!.Id == _player.Id);
        
        // Place units next to each other
        var attackerPosition = new HexPosition(new HexCoordinates(1, 1), HexDirection.Bottom);
        attacker.Deploy(attackerPosition, null);
        attacker.Parts[PartLocation.LeftTorso].TryAddComponent(new MediumLaser(),[1]).ShouldBeTrue();
        
        _sut.HandleHexSelection(_game.BattleMap!.GetHexes().First(h=>h.Coordinates==attackerPosition.Coordinates));
        _sut.HandleUnitSelectionFromList(attacker);

        // Act
        var item = _sut.WeaponSelectionItems.First();
        item.IsSelected = true;

        // Assert
        item.IsSelected.ShouldBeFalse();
        item.Target.ShouldBeNull();
    }

    [Fact]
    public void GetWeaponSelectionItems_WhenTargetSelected_UpdatesAvailabilityBasedOnRange()
    {
        // Arrange
        var attacker = _battleMapViewModel.Units.First(u => u.Owner!.Id == _player.Id);
        var target = _battleMapViewModel.Units.First(u => u.Owner!.Id != _player.Id);
        
        // Place units next to each other
        var attackerPosition = new HexPosition(new HexCoordinates(1, 1), HexDirection.Bottom);
        attacker.Deploy(attackerPosition, null);
        attacker.Parts[PartLocation.LeftTorso].TryAddComponent(new MediumLaser(),[1]).ShouldBeTrue();
        attacker.AssignPilot(_pilot);
        var targetPosition = new HexPosition(new HexCoordinates(1, 2), HexDirection.Bottom);
        target.Deploy(targetPosition, null);
        _sut.HandleHexSelection(_game.BattleMap!.GetHexes().First(h=>h.Coordinates==attackerPosition.Coordinates));

        _sut.HandleHexSelection(_game.BattleMap.GetHexes().First(h=>h.Coordinates==targetPosition.Coordinates));

        // Act
        var items = _sut.WeaponSelectionItems.ToList();

        // Assert
        items.ShouldNotBeEmpty();
        items.Any(i => i.IsEnabled).ShouldBeTrue(); // At least one weapon should be in rangeBracket
        items.All(i => i.IsSelected == false).ShouldBeTrue();
        items.All(i => i.Target == null).ShouldBeTrue();
    }

    [Fact]
    public void HandleWeaponSelection_WhenWeaponSelected_AssignsTargetAndUpdatesViewModel()
    {
        // Arrange
        var attacker = _battleMapViewModel.Units.First(u => u.Owner!.Id == _player.Id);
        var target = _battleMapViewModel.Units.First(u => u.Owner!.Id != _player.Id);
        
        // Place units next to each other
        var attackerPosition = new HexPosition(new HexCoordinates(1, 1), HexDirection.Bottom);
        attacker.Deploy(attackerPosition, null);
        attacker.Parts[PartLocation.LeftTorso].TryAddComponent(new MediumLaser(),[1]).ShouldBeTrue();
        attacker.AssignPilot(_pilot);
        var targetPosition = new HexPosition(new HexCoordinates(1, 2), HexDirection.Bottom);
        target.Deploy(targetPosition, null);
        
        _sut.HandleHexSelection(_game.BattleMap!.GetHexes().First(h=>h.Coordinates==attackerPosition.Coordinates));
        _sut.HandleHexSelection(_game.BattleMap.GetHexes().First(h=>h.Coordinates==targetPosition.Coordinates));

        var weapon = attacker.Parts.Values
            .SelectMany(p => p.GetComponents<Weapon>())
            .First();
        var weaponSelection = _sut.WeaponSelectionItems.First(ws => ws.Weapon == weapon);

        // Act
        weaponSelection.IsSelected = true;

        // Assert
        weaponSelection.IsSelected.ShouldBeTrue();
        weaponSelection.Target.ShouldBe(target);
    }

    [Fact]
    public void HandleWeaponSelection_WhenWeaponDeselected_RemovesTargetAndUpdatesViewModel()
    {
        // Arrange
        var attacker = _battleMapViewModel.Units.First(u => u.Owner!.Id == _player.Id);
        var target = _battleMapViewModel.Units.First(u => u.Owner!.Id != _player.Id);
        
        // Place units next to each other
        var attackerPosition = new HexPosition(new HexCoordinates(1, 1), HexDirection.Bottom);
        attacker.Deploy(attackerPosition, null);
        attacker.Parts[PartLocation.LeftTorso].TryAddComponent(new MediumLaser(),[1]).ShouldBeTrue();
        attacker.AssignPilot(_pilot);
        var targetPosition = new HexPosition(new HexCoordinates(1, 2), HexDirection.Bottom);
        target.Deploy(targetPosition, null);
        
        _sut.HandleHexSelection(_game.BattleMap!.GetHexes().First(h=>h.Coordinates==attackerPosition.Coordinates));
        _sut.HandleHexSelection(_game.BattleMap.GetHexes().First(h=>h.Coordinates==targetPosition.Coordinates));

        var weapon = attacker.Parts.Values
            .SelectMany(p => p.GetComponents<Weapon>())
            .First();
        var weaponSelection = _sut.WeaponSelectionItems.First(i => i.Weapon == weapon);

        // Select a weapon first
        weaponSelection.IsSelected=true;

        // Act
        weaponSelection.IsSelected=false;

        // Assert
        weaponSelection.IsSelected.ShouldBeFalse();
        weaponSelection.Target.ShouldBeNull();
    }

    [Fact]
    public void HandleWeaponSelection_WhenWeaponSelectedForDifferentTarget_DisablesWeaponForCurrentTarget()
    {
        // Arrange
        var attacker = _battleMapViewModel.Units.First(u => u.Owner!.Id == _player.Id);
        var target1 = _battleMapViewModel.Units.First(u => u.Owner!.Id != _player.Id);
        var target2 = _battleMapViewModel.Units.Last(u => u.Owner!.Id != _player.Id);
        
        // Place units in a triangle
        var attackerPosition = new HexPosition(new HexCoordinates(1, 1), HexDirection.Bottom);
        attacker.Deploy(attackerPosition, null);
        attacker.Parts[PartLocation.LeftTorso].TryAddComponent(new MediumLaser(),[1]).ShouldBeTrue();
        attacker.AssignPilot(_pilot);
        var target1Position = new HexPosition(new HexCoordinates(1, 2), HexDirection.Bottom);
        target1.Deploy(target1Position, null);
        var target2Position = new HexPosition(new HexCoordinates(1, 3), HexDirection.Bottom);
        target2.Deploy(target2Position, null);
        
        _sut.HandleHexSelection(_game.BattleMap!.GetHexes().First(h=>h.Coordinates==attackerPosition.Coordinates));
        _sut.HandleHexSelection(_game.BattleMap.GetHexes().First(h=>h.Coordinates==target1Position.Coordinates));

        var weapon = attacker.Parts.Values
            .SelectMany(p => p.GetComponents<Weapon>())
            .First();

        // Select a weapon for the first target
        var weaponSelection = _sut.WeaponSelectionItems.First(ws => ws.Weapon == weapon);
        weaponSelection.IsSelected = true;

        // Act - select a second target
        _sut.HandleHexSelection(_game.BattleMap.GetHexes().First(h=>h.Coordinates==target2Position.Coordinates));

        // Assert
        weaponSelection.IsEnabled.ShouldBeFalse(); // Should be disabled because it's targeting target1
        weaponSelection.Target.ShouldBe(target1);
    }

    [Fact]
    public void UpdateWeaponViewModels_CalculatesHitProbability_ForWeaponsInRange()
    {
        // Arrange
        // Set up attacker and target units
        var attacker = _battleMapViewModel.Units.First(u => u.Owner!.Id == _player.Id);
        attacker.Parts[PartLocation.LeftTorso].TryAddComponent(new MediumLaser(),[1]).ShouldBeTrue();
        var target = _battleMapViewModel.Units.First(u => u.Owner!.Id != _player.Id);
        
        // Position units on the map
        var attackerPosition = new HexPosition(new HexCoordinates(1, 1), HexDirection.Bottom);
        var targetPosition = new HexPosition(new HexCoordinates(1, 2), HexDirection.Top);
        attacker.Deploy(attackerPosition, null);
        attacker.AssignPilot(_pilot);
        target.Deploy(targetPosition, null);
        
        // Select attacker and target
        _sut.HandleHexSelection(_game.BattleMap!.GetHexes().First(h => h.Coordinates == attackerPosition.Coordinates));
        _sut.HandleUnitSelectionFromList(attacker);
        _sut.HandleHexSelection(_game.BattleMap.GetHexes().First(h => h.Coordinates == targetPosition.Coordinates));
        _sut.HandleUnitSelectionFromList(target);
        
        // Act
        var weaponItems = _sut.WeaponSelectionItems.ToList();
        
        // Assert
        weaponItems.ShouldNotBeEmpty();
        foreach (var item in weaponItems.Where(i => i.IsInRange))
        {
            // The expected probability for target number 4 is 92%
            var expectedProbability = DiceUtils.Calculate2d6Probability(item.ModifiersBreakdown!.Total);
            item.HitProbability.ShouldBeEquivalentTo(expectedProbability);
            item.HitProbabilityText.ShouldBe($"{expectedProbability:F0}%");
        }
    }
    
    [Fact]
    public void HandleHexSelection_CancelsSelection_WhenTargetOutOfRange()
    {
        // Arrange
        // Set up attacker and target units
        var attacker = _battleMapViewModel.Units.First(u => u.Owner!.Id == _player.Id);
        attacker.Parts[PartLocation.LeftTorso].TryAddComponent(new MediumLaser(),[1]).ShouldBeTrue();
        var target = _battleMapViewModel.Units.First(u => u.Owner!.Id != _player.Id);

        // Position units on the map - far apart to ensure weapons are out of rangeBracket
        var attackerPosition = new HexPosition(new HexCoordinates(1, 1), HexDirection.Bottom);
        var targetPosition = new HexPosition(new HexCoordinates(10, 10), HexDirection.Top);
        attacker.Deploy(attackerPosition, null);
        attacker.AssignPilot(_pilot);
        target.Deploy(targetPosition, null);

        // Select attacker and target
        _sut.HandleHexSelection(_game.BattleMap!.GetHexes().First(h => h.Coordinates == attackerPosition.Coordinates));
        _sut.HandleUnitSelectionFromList(attacker);

        // Act - try to select a target out of rangeBracket
        _sut.HandleHexSelection(_game.BattleMap.GetHexes().First(h => h.Coordinates == targetPosition.Coordinates));

        // Assert - selection should be canceled when clicking outside weapon rangeBracket
        _sut.CurrentStep.ShouldBe(WeaponsAttackStep.ActionSelection);
        _sut.SelectedTarget.ShouldBeNull();
        _sut.Attacker.ShouldBe(attacker);
    }
    
    [Fact]
    public void UpdateWeaponViewModels_AppliesCorrectModifiersForPrimaryAndSecondaryTargets()
    {
        // Arrange
        var attacker = _battleMapViewModel.Units.First(u => u.Owner!.Id == _player.Id);
        var primaryTarget = _battleMapViewModel.Units.First(u => u.Owner!.Id != _player.Id);
        var secondaryTarget = _battleMapViewModel.Units.Last(u => u.Owner!.Id != _player.Id);
        
        // Position units on the map
        var attackerPosition = new HexPosition(new HexCoordinates(5, 5), HexDirection.Top);
        var primaryTargetPosition = new HexPosition(new HexCoordinates(5, 4), HexDirection.Bottom);
        var secondaryTargetPosition = new HexPosition(new HexCoordinates(7, 4), HexDirection.Bottom);
        
        attacker.Deploy(attackerPosition, null);
        attacker.Parts[PartLocation.LeftTorso].TryAddComponent(new MediumLaser(),[1]).ShouldBeTrue();
        attacker.Parts[PartLocation.RightTorso].TryAddComponent(new MediumLaser(),[1]).ShouldBeTrue();
        attacker.AssignPilot(_pilot);
        primaryTarget.Deploy(primaryTargetPosition, null);
        secondaryTarget.Deploy(secondaryTargetPosition, null);
        
        // Set up the calculator mock to return different breakdowns based on parameters
        var primaryBreakdown = new ToHitBreakdown
        {
            GunneryBase = new GunneryRollModifier
            {
                Value = 4
            },
            OtherModifiers = [],
            HasLineOfSight = true,
            FiringArc = FiringArc.Front,
            AttackerMovement = new AttackerMovementModifier{MovementType = MovementType.Walk, Value = 1},
            TargetMovement = new TargetMovementModifier{HexesMoved = 3, Value = 1},
            RangeModifier = new RangeRollModifier
                { Value = 0, Range = RangeBracket.Medium, Distance = 5, WeaponName = "Test" },
            TerrainModifiers = []
        };
        
        var secondaryBreakdown = new ToHitBreakdown
        {
            GunneryBase = new GunneryRollModifier { Value = 4 },
            OtherModifiers = [new SecondaryTargetModifier { Value = 2, IsInFrontArc = false }],
            HasLineOfSight = true,
            FiringArc = FiringArc.Front,
            AttackerMovement = new AttackerMovementModifier{MovementType = MovementType.Walk, Value = 1},
            TargetMovement = new TargetMovementModifier{HexesMoved = 3, Value = 1},
            RangeModifier = new RangeRollModifier
                { Value = 0, Range = RangeBracket.Medium, Distance = 5, WeaponName = "Test" },
            TerrainModifiers = []
        };
        
        _toHitCalculator.GetModifierBreakdown(
                Arg.Any<Unit>(), 
                Arg.Is<Unit>(t => t == primaryTarget), 
                Arg.Any<Weapon>(), 
                Arg.Any<BattleMap>(),
                Arg.Is<bool>(isPrimary => isPrimary))
            .Returns(primaryBreakdown);
            
        _toHitCalculator.GetModifierBreakdown(
                Arg.Any<Unit>(), 
                Arg.Is<Unit>(t => t == secondaryTarget), 
                Arg.Any<Weapon>(), 
                Arg.Any<BattleMap>(),
                Arg.Is<bool>(isPrimary => !isPrimary))
            .Returns(secondaryBreakdown);
        
        // Set up the state
        _sut.HandleHexSelection(_game.BattleMap!.GetHexes().First(h => h.Coordinates == attackerPosition.Coordinates));
        
        // Get two different weapons to target different enemies
        var weapons = attacker.Parts.Values.SelectMany(p => p.GetComponents<Weapon>()).Take(2).ToList();
        
        // Select the primary target and first weapon
        _sut.HandleHexSelection(_game.BattleMap.GetHexes().First(h => h.Coordinates == primaryTargetPosition.Coordinates));
        var weaponSelection1 = _sut.WeaponSelectionItems.First(ws => ws.Weapon == weapons[0]);
        weaponSelection1.IsSelected = true;
        // Assert
        var primaryWeaponBreakdown = weaponSelection1.ModifiersBreakdown;
        primaryWeaponBreakdown.ShouldNotBeNull();
        // A primary target should NOT have a secondary target modifier
        primaryWeaponBreakdown.AllModifiers.Any(m => m is SecondaryTargetModifier).ShouldBeFalse();
        
        // Select a secondary target and second weapon
        _sut.HandleHexSelection(_game.BattleMap.GetHexes().First(h => h.Coordinates == secondaryTargetPosition.Coordinates));
        var weaponSelection2 = _sut.WeaponSelectionItems.First(ws => ws.Weapon == weapons[1]);
        weaponSelection2.IsSelected = true;
        
        var secondaryWeaponBreakdown = weaponSelection2.ModifiersBreakdown;
        secondaryWeaponBreakdown.ShouldNotBeNull();
        
        // Secondary target SHOULD have a secondary target modifier
        var secondaryModifier = secondaryWeaponBreakdown.AllModifiers.FirstOrDefault(m => m is SecondaryTargetModifier);
        secondaryModifier.ShouldNotBeNull();
        secondaryModifier.Value.ShouldBe(2);
    }
    
    [Fact]
    public void ConfirmWeaponSelections_PublishesWeaponAttackDeclarationCommand_WhenWeaponsAreSelected()
    {
        // Arrange
        var attackingPlayer = _game.Players[0];
        var targetPlayer = _game.Players[1];
        var attacker = _battleMapViewModel.Units.First(u => u.Owner!.Id == attackingPlayer.Id);
        var target = _battleMapViewModel.Units.First(u => u.Owner!.Id == targetPlayer.Id);
        
        // Deploy units
        var attackerPosition = new HexPosition(new HexCoordinates(5, 5), HexDirection.Top);
        var targetPosition = new HexPosition(new HexCoordinates(5, 4), HexDirection.Bottom);
        attacker.Deploy(attackerPosition, null);
        attacker.AssignPilot(_pilot);
        attacker.Parts[PartLocation.LeftTorso].TryAddComponent(new MediumLaser(),[1]).ShouldBeTrue();
        target.Deploy(targetPosition, null);
        
        // Set active player
        _game.HandleCommand(new ChangeActivePlayerCommand
        {
            GameOriginId = Guid.NewGuid(),
            PlayerId = attackingPlayer.Id,
            UnitsToPlay = 1
        });
        
        // Select attacker
        _sut.HandleHexSelection(_game.BattleMap!.GetHexes().First(h => h.Coordinates == attackerPosition.Coordinates));
        
        // Select target
        _sut.HandleHexSelection(_game.BattleMap.GetHexes().First(h => h.Coordinates == targetPosition.Coordinates));
        
        // Select a weapon
        var weapon = attacker.Parts.Values.SelectMany(p => p.GetComponents<Weapon>()).First();
        var weaponSelection = _sut.WeaponSelectionItems.First(ws => ws.Weapon == weapon);
        weaponSelection.IsSelected = true;
        
        // Act
        _sut.ConfirmWeaponSelections();
        
        // Assert
        _commandPublisher.Received(1).PublishCommand(Arg.Is<WeaponAttackDeclarationCommand>(cmd =>
            cmd.PlayerId == attackingPlayer.Id &&
            cmd.UnitId == attacker.Id &&
            cmd.WeaponTargets.Count == 1 &&
            cmd.WeaponTargets[0].TargetId == target.Id &&
            cmd.WeaponTargets[0].IsPrimaryTarget == true &&
            cmd.WeaponTargets[0].Weapon.Name == weapon.Name
        ));
    }

    [Fact]
    public void ConfirmWeaponSelections_IncludesAimedShotTarget_WhenAimedShotSelected()
    {
        // Arrange
        var attackingPlayer = _game.Players[0];
        var targetPlayer = _game.Players[1];
        var attacker = _battleMapViewModel.Units.First(u => u.Owner!.Id == attackingPlayer.Id);
        var target = _battleMapViewModel.Units.First(u => u.Owner!.Id == targetPlayer.Id);
        
        // Deploy units
        var attackerPosition = new HexPosition(new HexCoordinates(5, 5), HexDirection.Top);
        var targetPosition = new HexPosition(new HexCoordinates(5, 4), HexDirection.Bottom);
        attacker.Deploy(attackerPosition, null);
        attacker.AssignPilot(_pilot);
        attacker.Parts[PartLocation.LeftTorso].TryAddComponent(new MediumLaser(),[1]).ShouldBeTrue();
        target.Deploy(targetPosition, null);

        // Set active player
        _game.HandleCommand(new ChangeActivePlayerCommand
        {
            GameOriginId = Guid.NewGuid(),
            PlayerId = attackingPlayer.Id,
            UnitsToPlay = 1
        });

        // Select attacker and target
        _sut.HandleHexSelection(_game.BattleMap!.GetHexes().First(h => h.Coordinates == attackerPosition.Coordinates));
        _sut.HandleHexSelection(_game.BattleMap.GetHexes().First(h => h.Coordinates == targetPosition.Coordinates));

        // Select a weapon and set aimed shot
        var weapon = attacker.Parts.Values.SelectMany(p => p.GetComponents<Weapon>()).First();
        var weaponSelection = _sut.WeaponSelectionItems.First(ws => ws.Weapon == weapon);
        weaponSelection.IsSelected = true;
        weaponSelection.AimedShotTarget = PartLocation.Head;

        // Act
        _sut.ConfirmWeaponSelections();

        // Assert
        _commandPublisher.Received(1).PublishCommand(Arg.Is<WeaponAttackDeclarationCommand>(cmd =>
            cmd.WeaponTargets.Count == 1 &&
            cmd.WeaponTargets[0].AimedShotTarget == PartLocation.Head
        ));
    }

    [Fact]
    public void ConfirmWeaponSelections_DoesNotIncludeAimedShotTarget_WhenNormalShotSelected()
    {
        // Arrange
        var attackingPlayer = _game.Players[0];
        var targetPlayer = _game.Players[1];
        var attacker = _battleMapViewModel.Units.First(u => u.Owner!.Id == attackingPlayer.Id);
        var target = _battleMapViewModel.Units.First(u => u.Owner!.Id == targetPlayer.Id);
        
        // Deploy units
        var attackerPosition = new HexPosition(new HexCoordinates(5, 5), HexDirection.Top);
        var targetPosition = new HexPosition(new HexCoordinates(5, 4), HexDirection.Bottom);
        attacker.Deploy(attackerPosition, null);
        attacker.Parts[PartLocation.LeftTorso].TryAddComponent(new MediumLaser(),[1]).ShouldBeTrue();
        attacker.AssignPilot(_pilot);
        target.Deploy(targetPosition, null);

        // Set active player
        _game.HandleCommand(new ChangeActivePlayerCommand
        {
            GameOriginId = Guid.NewGuid(),
            PlayerId = attackingPlayer.Id,
            UnitsToPlay = 1
        });

        // Select attacker and target
        _sut.HandleHexSelection(_game.BattleMap!.GetHexes().First(h => h.Coordinates == attackerPosition.Coordinates));
        _sut.HandleHexSelection(_game.BattleMap.GetHexes().First(h => h.Coordinates == targetPosition.Coordinates));

        // Select a weapon without aimed shot
        var weapon = attacker.Parts.Values.SelectMany(p => p.GetComponents<Weapon>()).First();
        var weaponSelection = _sut.WeaponSelectionItems.First(ws => ws.Weapon == weapon);
        weaponSelection.IsSelected = true;
        // Don't set AimedShotTarget

        // Act
        _sut.ConfirmWeaponSelections();

        // Assert
        _commandPublisher.Received(1).PublishCommand(Arg.Is<WeaponAttackDeclarationCommand>(cmd =>
            cmd.WeaponTargets.Count == 1 &&
            cmd.WeaponTargets[0].AimedShotTarget == null
        ));
    }

    [Fact]
    public void GetAvailableActions_IncludesConfirmWeaponSelectionsAction_WhenWeaponsAreSelected()
    {
        // Arrange
        var attackingPlayer = _game.Players[0];
        var targetPlayer = _game.Players[1];
        var attacker = _battleMapViewModel.Units.First(u => u.Owner!.Id == attackingPlayer.Id);
        var target = _battleMapViewModel.Units.First(u => u.Owner!.Id == targetPlayer.Id);
        
        // Position units on the map
        var attackerPosition = new HexPosition(new HexCoordinates(5, 5), HexDirection.Top);
        var targetPosition = new HexPosition(new HexCoordinates(5, 4), HexDirection.Bottom);
        
        attacker.Deploy(attackerPosition, null);
        attacker.AssignPilot(_pilot);
        attacker.Parts[PartLocation.LeftTorso].TryAddComponent(new MediumLaser(),[1]).ShouldBeTrue();
        target.Deploy(targetPosition, null);
        
        // Set up the state
        _sut.HandleHexSelection(_game.BattleMap!.GetHexes().First(h => h.Coordinates == attackerPosition.Coordinates));
        
        // Select target
        _sut.HandleHexSelection(_game.BattleMap.GetHexes().First(h => h.Coordinates == targetPosition.Coordinates));
        
        // Select a weapon
        var weapon = attacker.Parts.Values.SelectMany(p => p.GetComponents<Weapon>()).First();
        var weaponSelection = _sut.WeaponSelectionItems.First(ws => ws.Weapon == weapon);
        weaponSelection.IsSelected = true;
        
        // Act
        var actions = _sut.GetAvailableActions().ToList();
        
        // Assert
        actions.ShouldContain(a => a.Label == "Declare Attack");
    }
    
    [Fact]
    public void GetAvailableActions_DoesNotIncludeConfirmWeaponSelectionsAction_WhenNoWeaponsSelected()
    {
        // Arrange
        var attackingPlayer = _game.Players[0];
        var targetPlayer = _game.Players[1];
        var attacker = _battleMapViewModel.Units.First(u => u.Owner!.Id == attackingPlayer.Id);
        var target = _battleMapViewModel.Units.First(u => u.Owner!.Id == targetPlayer.Id);
        
        // Position units on the map
        var attackerPosition = new HexPosition(new HexCoordinates(5, 5), HexDirection.Top);
        var targetPosition = new HexPosition(new HexCoordinates(5, 4), HexDirection.Bottom);
        
        attacker.Deploy(attackerPosition, null);
        attacker.AssignPilot(_pilot);
        target.Deploy(targetPosition, null);
        
        // Set up the state
        _sut.HandleHexSelection(_game.BattleMap!.GetHexes().First(h => h.Coordinates == attackerPosition.Coordinates));
        
        // Select target but don't select any weapons
        _sut.HandleHexSelection(_game.BattleMap.GetHexes().First(h => h.Coordinates == targetPosition.Coordinates));
        
        // Act
        var actions = _sut.GetAvailableActions().ToList();
        
        // Assert
        actions.ShouldNotContain(a => a.Label == "Declare Attack");
    }

    [Fact]
    public void GetAvailableActions_InActionSelection_IncludesSkipAttackOption()
    {
        // Arrange
        _unit1.Deploy(new HexPosition(1, 1, HexDirection.Bottom), null);
        _sut.HandleUnitSelectionFromList(_unit1);

        // Act
        var actions = _sut.GetAvailableActions().ToList();

        // Assert
        actions.Select(a => a.Label).ShouldBe(["Skip Attack", "Turn Torso", "Select Target"]);
    }

    [Fact]
    public void ConfirmWeaponSelections_WhenNoAttackerIsSelected_DoesNotPublishACommand()
    {
        // Act - no unit has been selected yet, so there is nothing to declare
        _sut.ConfirmWeaponSelections();

        // Assert
        _commandPublisher.DidNotReceive().PublishCommand(Arg.Any<WeaponAttackDeclarationCommand>());
    }

    [Fact]
    public void ConfirmWeaponSelections_PublishesEmptyWeaponAttackDeclarationCommand_WhenSkippingAttack()
    {
        // Arrange
        var attackingPlayer = _game.Players[0];
        var attacker = _battleMapViewModel.Units.First(u => u.Owner!.Id == attackingPlayer.Id);
        
        // Deploy unit
        var attackerPosition = new HexPosition(new HexCoordinates(5, 5), HexDirection.Top);
        attacker.Deploy(attackerPosition, null);
        
        // Set active player
        _game.HandleCommand(new ChangeActivePlayerCommand
        {
            GameOriginId = Guid.NewGuid(),
            PlayerId = attackingPlayer.Id,
            UnitsToPlay = 1
        });
        
        // Select attacker
        _sut.HandleHexSelection(_game.BattleMap!.GetHexes().First(h => h.Coordinates == attackerPosition.Coordinates));
        _sut.HandleUnitSelectionFromList(attacker);
        
        // Get the Skip Attack action
        var skipAttackAction = _sut.GetAvailableActions().First(a => a.Label == "Skip Attack");
        
        // Act
        skipAttackAction.OnExecute();
        
        // Assert
        _commandPublisher.Received(1).PublishCommand(Arg.Is<WeaponAttackDeclarationCommand>(cmd => 
            cmd.PlayerId == attackingPlayer.Id &&
            cmd.UnitId == attacker.Id &&
            cmd.WeaponTargets.Count == 0
        ));
    }

    [Fact]
    public void PlayerActionLabel_ReturnsSkipAttack_WhenInActionSelectionStep()
    {
        // Arrange 
        var attacker = _battleMapViewModel.Units.First(u => u.Owner!.Id == _player.Id);
        var attackerPosition = new HexPosition(new HexCoordinates(1, 1), HexDirection.Bottom);
        attacker.Deploy(attackerPosition, null);
        _sut.HandleHexSelection(_game.BattleMap!.GetHexes().First(h=>h.Coordinates==attackerPosition.Coordinates));
        _sut.HandleUnitSelectionFromList(attacker);
        
        // Act
        var result = _sut.PlayerActionLabel;
        
        // Assert
        result.ShouldBe("Skip Attack");
    }
    
    [Fact]
    public void PlayerActionLabel_ReturnsDeclareAttack_WhenInTargetSelectionStepWithWeaponTargets()
    {
        // Arrange
        var attacker = _battleMapViewModel.Units.First(u => u.Owner!.Id == _player.Id);
        var target = _battleMapViewModel.Units.First(u => u.Owner!.Id != _player.Id);
        
        // Place units next to each other
        var attackerPosition = new HexPosition(new HexCoordinates(1, 1), HexDirection.Bottom);
        attacker.Deploy(attackerPosition, null);
        attacker.Parts[PartLocation.LeftTorso].TryAddComponent(new MediumLaser(),[1]).ShouldBeTrue();
        attacker.AssignPilot(_pilot);
        var targetPosition = new HexPosition(new HexCoordinates(1, 2), HexDirection.Bottom);
        target.Deploy(targetPosition, null);
        
        _sut.HandleHexSelection(_game.BattleMap!.GetHexes().First(h=>h.Coordinates==attackerPosition.Coordinates));
        _sut.HandleHexSelection(_game.BattleMap.GetHexes().First(h=>h.Coordinates==targetPosition.Coordinates));

        var weapon = attacker.Parts.Values
            .SelectMany(p => p.GetComponents<Weapon>())
            .First();
        var weaponSelection = _sut.WeaponSelectionItems.First(ws => ws.Weapon == weapon);
        weaponSelection.IsSelected = true;
        
        // Act
        var result = _sut.PlayerActionLabel;
        
        // Assert
        result.ShouldBe("Declare Attack");
    }
    
    [Fact]
    public void PlayerActionLabel_ReturnsSkipAttack_WhenInTargetSelectionStepWithoutWeaponTargets()
    {
        // Arrange
        var attacker = _battleMapViewModel.Units.First(u => u.Owner!.Id == _player.Id);
        var target = _battleMapViewModel.Units.First(u => u.Owner!.Id != _player.Id);
        
        // Place units next to each other
        var attackerPosition = new HexPosition(new HexCoordinates(1, 1), HexDirection.Bottom);
        attacker.Deploy(attackerPosition, null);
        attacker.Parts[PartLocation.LeftTorso].TryAddComponent(new MediumLaser(), [1]).ShouldBeTrue();
        attacker.AssignPilot(_pilot);
        var targetPosition = new HexPosition(new HexCoordinates(1, 2), HexDirection.Bottom);
        target.Deploy(targetPosition, null);
        
        _sut.HandleHexSelection(_game.BattleMap!.GetHexes().First(h=>h.Coordinates==attackerPosition.Coordinates));
        _sut.HandleHexSelection(_game.BattleMap.GetHexes().First(h=>h.Coordinates==targetPosition.Coordinates));
        _sut.CurrentStep.ShouldBe(WeaponsAttackStep.TargetSelection);
        
        // Act
        var result = _sut.PlayerActionLabel;
        
        // Assert
        result.ShouldBe("Skip Attack");
    }
    
    [Fact]
    public void PlayerActionLabel_ReturnsEmptyString_WhenInWeaponsConfigurationStep()
    {
        // Arrange
        var attacker = _battleMapViewModel.Units.First(u => u.Owner!.Id == _player.Id);
        
        // Place unit
        var attackerPosition = new HexPosition(new HexCoordinates(1, 1), HexDirection.Bottom);
        attacker.Deploy(attackerPosition, null);
        attacker.AssignPilot(_pilot);
        
        _sut.HandleHexSelection(_game.BattleMap!.GetHexes().First(h=>h.Coordinates==attackerPosition.Coordinates));
        var torsoRotationAction = _sut.GetAvailableActions().First(a => a.Label == "Turn Torso");
        torsoRotationAction.OnExecute();
        
        // Act
        var result = _sut.PlayerActionLabel;
        
        // Assert
        result.ShouldBe(string.Empty);
    }

    [Fact]
    public void UpdateWeaponViewModels_SkipsUnavailableWeapons_ForToHitCalculation()
    {
        // Arrange
        var attacker = _battleMapViewModel.Units.First(u => u.Owner!.Id == _player.Id);
        attacker.Parts[PartLocation.LeftTorso].TryAddComponent(new MediumLaser(),[1]).ShouldBeTrue();
        attacker.Parts[PartLocation.RightTorso].TryAddComponent(new MediumLaser(),[1]).ShouldBeTrue();
        var target = _battleMapViewModel.Units.First(u => u.Owner!.Id != _player.Id);

        // Position units on the map
        var attackerPosition = new HexPosition(new HexCoordinates(5, 5), HexDirection.Top);
        var targetPosition = new HexPosition(new HexCoordinates(5, 4), HexDirection.Bottom);
        attacker.Deploy(attackerPosition, null);
        attacker.AssignPilot(_pilot);
        target.Deploy(targetPosition, null);

        // Set up the state (mirroring the reference test)
        _sut.HandleHexSelection(_game.BattleMap!.GetHexes().First(h => h.Coordinates == attackerPosition.Coordinates));
        
        // Get two different weapons
        var weapons = attacker.Parts.Values.SelectMany(p => p.GetComponents<Weapon>()).Take(2).ToList();
        // Make one weapon unavailable
        weapons[1].Hit(); 

        // Select target and both weapons
        _sut.HandleHexSelection(_game.BattleMap.GetHexes().First(h => h.Coordinates == targetPosition.Coordinates));
        var weaponSelection1 = _sut.WeaponSelectionItems.First(ws => ws.Weapon == weapons[0]);
        var weaponSelection2 = _sut.WeaponSelectionItems.First(ws => ws.Weapon == weapons[1]);
        weaponSelection1.IsSelected = true;
        weaponSelection2.IsSelected = true;

        // Assert
        weaponSelection1.Weapon.IsAvailable.ShouldBeTrue();
        weaponSelection1.ModifiersBreakdown.ShouldNotBeNull();

        weaponSelection2.Weapon.IsAvailable.ShouldBeFalse();
        weaponSelection2.ModifiersBreakdown.ShouldBeNull();
    }

    [Fact]
    public void ClearWeaponRangeHighlights_DoesNotCrash_WhenAttackerHasNoWeapons()
    {
        // Arrange
        SetPhase(PhaseNames.WeaponsAttack);
        SetActivePlayer();
        
        // Create a unit with no weapons
        var unitWithNoWeapons = _battleMapViewModel.Units.First(u => u.Owner!.Id == _player.Id);
        var weapons = unitWithNoWeapons.Parts.Values.SelectMany(p => p.GetComponents<Weapon>()).ToList();
        foreach (var weapon in weapons)
        {
            weapon.FirstMountPart?.RemoveComponent(weapon);
        }
        
        var position = new HexPosition(new HexCoordinates(1, 1), HexDirection.Bottom);
        unitWithNoWeapons.Deploy(position, null);

        // Set the unit as the attacker in the state
        _sut.HandleUnitSelectionFromList(unitWithNoWeapons);
        _sut.HandleHexSelection(_game.BattleMap!.GetHexes().First(h=>h.Coordinates==position.Coordinates));
    }

    [Fact]
    public void HandleHexSelection_CancelsTorsoRotation_WhenInWeaponsConfigurationStep()
    {
        // Arrange
        SetPhase(PhaseNames.WeaponsAttack);
        SetActivePlayer();
        var position = new HexPosition(new HexCoordinates(1, 1), HexDirection.Bottom);
        var attacker = _battleMapViewModel.Units.First(u => u.Owner!.Id == _player.Id);
        attacker.Deploy(position, null);
        attacker.AssignPilot(_pilot);

        // Select a unit and start torso rotation
        _sut.HandleUnitSelectionFromList(attacker);
        var actions = _sut.GetAvailableActions().ToList();
        var torsoAction = actions.First(a => a.Label == "Turn Torso");
        torsoAction.OnExecute();

        // Verify we're in WeaponsConfiguration step
        _sut.CurrentStep.ShouldBe(WeaponsAttackStep.WeaponsConfiguration);
        _battleMapViewModel.IsDirectionSelectorVisible.ShouldBeTrue();

        // Act - click on a hex (outside direction selector)
        var hex = new Hex(new HexCoordinates(5, 5));
        _sut.HandleHexSelection(hex);

        // Assert
        _sut.CurrentStep.ShouldBe(WeaponsAttackStep.ActionSelection);
        _battleMapViewModel.IsDirectionSelectorVisible.ShouldBeFalse();
        _sut.Attacker.ShouldBe(attacker); // Attacker should still be selected
    }

    [Fact]
    public void HandleHexSelection_WhenEnemyClickedDuringTorsoRotation_OnlyCancelsTorsoSelector()
    {
        // Arrange
        SetPhase(PhaseNames.WeaponsAttack);
        SetActivePlayer();
        var attacker = _battleMapViewModel.Units.First(u => u.Owner!.Id == _player.Id);
        attacker.Deploy(new HexPosition(new HexCoordinates(1, 1), HexDirection.Bottom), null);
        attacker.Parts[PartLocation.LeftTorso].TryAddComponent(new MediumLaser(), [1]).ShouldBeTrue();
        attacker.AssignPilot(_pilot);
        var enemy = _battleMapViewModel.Units.First(u => u.Owner!.Id != _player.Id);
        enemy.Deploy(new HexPosition(new HexCoordinates(2, 1), HexDirection.Bottom), null);
        _sut.HandleUnitSelectionFromList(attacker);
        _sut.GetAvailableActions().First(a => a.Label == "Turn Torso").OnExecute();
        _sut.CurrentStep.ShouldBe(WeaponsAttackStep.WeaponsConfiguration);
        _battleMapViewModel.IsDirectionSelectorVisible.ShouldBeTrue();

        // Act
        _sut.HandleHexSelection(new Hex(enemy.Position!.Coordinates));

        // Assert
        _sut.CurrentStep.ShouldBe(WeaponsAttackStep.ActionSelection);
        _battleMapViewModel.IsDirectionSelectorVisible.ShouldBeFalse();
        _sut.Attacker.ShouldBe(attacker);
        _sut.SelectedTarget.ShouldBeNull();
        _battleMapViewModel.IsWeaponSelectionVisible.ShouldBeFalse();
    }

    [Fact]
    public void HandleHexSelection_AfterOutOfRangeCancel_SelectsTargetDirectlyAgain()
    {
        // Arrange
        SetPhase(PhaseNames.WeaponsAttack);
        SetActivePlayer();
        var attacker = _battleMapViewModel.Units.First(u => u.Owner!.Id == _player.Id);
        attacker.Deploy(new HexPosition(new HexCoordinates(1, 1), HexDirection.Bottom), null);
        attacker.Parts[PartLocation.LeftTorso].TryAddComponent(new MediumLaser(), [1]).ShouldBeTrue();
        attacker.AssignPilot(_pilot);
        var enemy = _battleMapViewModel.Units.First(u => u.Owner!.Id != _player.Id);
        enemy.Deploy(new HexPosition(new HexCoordinates(2, 1), HexDirection.Bottom), null);
        _sut.HandleUnitSelectionFromList(attacker);
        _sut.HandleHexSelection(new Hex(enemy.Position!.Coordinates));
        _sut.CurrentStep.ShouldBe(WeaponsAttackStep.TargetSelection);
        _sut.SelectedTarget.ShouldBe(enemy);

        // Act - cancel with an out-of-range click, then direct-click the enemy again
        _sut.HandleHexSelection(new Hex(new HexCoordinates(10, 10)));
        _sut.CurrentStep.ShouldBe(WeaponsAttackStep.ActionSelection);
        _sut.SelectedTarget.ShouldBeNull();
        _sut.Attacker.ShouldBe(attacker);
        _battleMapViewModel.IsWeaponSelectionVisible.ShouldBeFalse();

        _sut.HandleHexSelection(new Hex(enemy.Position!.Coordinates));

        // Assert
        _sut.CurrentStep.ShouldBe(WeaponsAttackStep.TargetSelection);
        _sut.SelectedTarget.ShouldBe(enemy);
        _sut.Attacker.ShouldBe(attacker);
        _battleMapViewModel.IsWeaponSelectionVisible.ShouldBeTrue();
    }

    [Fact]
    public void ConfirmWeaponSelections_WhenSwitchingTargetsDirectly_IncludesBothTargetAssignments()
    {
        // Arrange
        SetPhase(PhaseNames.WeaponsAttack);
        SetActivePlayer();
        var attacker = _battleMapViewModel.Units.First(u => u.Owner!.Id == _player.Id);
        attacker.Deploy(new HexPosition(new HexCoordinates(1, 1), HexDirection.Bottom), null);
        attacker.Parts[PartLocation.LeftTorso].TryAddComponent(new MediumLaser(), [1]).ShouldBeTrue();
        attacker.Parts[PartLocation.RightTorso].TryAddComponent(new MediumLaser(), [1]).ShouldBeTrue();
        attacker.AssignPilot(_pilot);
        var enemies = _battleMapViewModel.Units
            .Where(u => u.Owner!.Id != _player.Id)
            .Take(2)
            .ToList();
        var target1 = enemies[0];
        var target2 = enemies[1];
        target1.Deploy(new HexPosition(new HexCoordinates(1, 2), HexDirection.Bottom), null);
        target2.Deploy(new HexPosition(new HexCoordinates(1, 3), HexDirection.Bottom), null);
        var weapons = attacker.Parts.Values.SelectMany(p => p.GetComponents<Weapon>()).Take(2).ToList();
        _sut.HandleUnitSelectionFromList(attacker);

        // Act - assign the first weapon to target 1, switch to target 2 and assign the second
        _sut.HandleUnitSelectionFromList(target1);
        var weaponSelection1 = _sut.WeaponSelectionItems.First(ws => ws.Weapon == weapons[0]);
        weaponSelection1.IsSelected = true;
        _sut.HandleUnitSelectionFromList(target2);
        weaponSelection1.Target.ShouldBe(target1);
        var weaponSelection2 = _sut.WeaponSelectionItems.First(ws => ws.Weapon == weapons[1]);
        weaponSelection2.IsSelected = true;
        _sut.ConfirmWeaponSelections();

        // Assert
        _commandPublisher.Received(1).PublishCommand(Arg.Is<WeaponAttackDeclarationCommand>(cmd =>
            cmd.UnitId == attacker.Id &&
            cmd.WeaponTargets.Count == 2 &&
            cmd.WeaponTargets.Any(t => t.TargetId == target1.Id) &&
            cmd.WeaponTargets.Any(t => t.TargetId == target2.Id)));
    }

    [Fact]
    public void HandleHexSelection_CancelsTargetSelection_WhenClickingOutsideWeaponRange()
    {
        // Arrange
        SetPhase(PhaseNames.WeaponsAttack);
        SetActivePlayer();

        var attackerPosition = new HexPosition(new HexCoordinates(1, 1), HexDirection.Bottom);
        var attacker = _battleMapViewModel.Units.First(u => u.Owner!.Id == _player.Id);
        attacker.Deploy(attackerPosition, null);
        attacker.Parts[PartLocation.LeftTorso].TryAddComponent(new MediumLaser(),[1]).ShouldBeTrue();
        attacker.AssignPilot(_pilot);

        var targetPosition = new HexPosition(new HexCoordinates(2, 1), HexDirection.Bottom);
        var target = _battleMapViewModel.Units.First(u => u.Owner!.Id != _player.Id);
        target.Deploy(targetPosition, null);

        // Select the attacker and enter target selection
        _sut.HandleUnitSelectionFromList(attacker);

        // Select a target
        _sut.HandleHexSelection(new Hex(targetPosition.Coordinates));

        // Verify we're in target selection with a target
        _sut.CurrentStep.ShouldBe(WeaponsAttackStep.TargetSelection);
        _sut.SelectedTarget.ShouldBe(target);

        // Act - click on a hex outside weapon rangeBracket
        var farAwayHex = new Hex(new HexCoordinates(10, 10));
        _sut.HandleHexSelection(farAwayHex);

        // Assert
        _sut.CurrentStep.ShouldBe(WeaponsAttackStep.ActionSelection);
        _sut.SelectedTarget.ShouldBeNull();
        _sut.Attacker.ShouldBe(attacker); // Attacker should still be selected
        attacker.WeaponAttackState.WeaponTargets.ShouldBeEmpty();
        _battleMapViewModel.IsWeaponSelectionVisible.ShouldBeFalse();
    }

    [Fact]
    public void HandleHexSelection_DoesNotCancelTargetSelection_WhenClickingOnValidTarget()
    {
        // Arrange
        SetPhase(PhaseNames.WeaponsAttack);
        SetActivePlayer();

        var attackerPosition = new HexPosition(new HexCoordinates(1, 1), HexDirection.Bottom);
        var attacker = _battleMapViewModel.Units.First(u => u.Owner!.Id == _player.Id);
        attacker.Deploy(attackerPosition, null);
        attacker.Parts[PartLocation.LeftTorso].TryAddComponent(new MediumLaser(),[1]).ShouldBeTrue();
        attacker.AssignPilot(_pilot);

        var target1Position = new HexPosition(new HexCoordinates(2, 1), HexDirection.Bottom);
        var target1 = _battleMapViewModel.Units.First(u => u.Owner!.Id != _player.Id);
        target1.Deploy(target1Position, null);

        var target2Position = new HexPosition(new HexCoordinates(1, 2), HexDirection.Bottom);
        var target2 = _battleMapViewModel.Units.Last(u => u.Owner!.Id != _player.Id);
        target2.Deploy(target2Position, null);

        // Select the attacker and enter target selection
        _sut.HandleUnitSelectionFromList(attacker);

        // Select the first target
        _sut.HandleHexSelection(new Hex(target1Position.Coordinates));

        // Act - click on a different valid target
        _sut.HandleHexSelection(new Hex(target2Position.Coordinates));

        // Assert - should switch to the new target, not cancel
        _sut.CurrentStep.ShouldBe(WeaponsAttackStep.TargetSelection);
        _sut.SelectedTarget.ShouldBe(target2);
        _sut.Attacker.ShouldBe(attacker);
    }
    
    [Fact]
    public void HandleSetPrimaryTarget_SetsPrimaryTarget_WhenSetAsPrimaryCommandExecuted()
    {
        // Arrange
        var attackingPlayer = _game.Players[0];
        var targetPlayer = _game.Players[1];
        var attacker = _battleMapViewModel.Units.First(u => u.Owner!.Id == attackingPlayer.Id);
        var target = _battleMapViewModel.Units.First(u => u.Owner!.Id == targetPlayer.Id);

        // Deploy units close to each other
        var attackerPosition = new HexPosition(new HexCoordinates(5, 5), HexDirection.Top);
        var targetPosition = new HexPosition(new HexCoordinates(5, 4), HexDirection.Bottom);

        attacker.Deploy(attackerPosition, null);
        attacker.AssignPilot(_pilot);
        attacker.Parts[PartLocation.LeftTorso].TryAddComponent(new MediumLaser(),[1]).ShouldBeTrue();
        target.Deploy(targetPosition, null);

        // Set active player
        _game.HandleCommand(new ChangeActivePlayerCommand
        {
            GameOriginId = Guid.NewGuid(),
            PlayerId = attackingPlayer.Id,
            UnitsToPlay = 1
        });

        // Select the attacker and enter target selection
        _sut.HandleHexSelection(_game.BattleMap!.GetHexes().First(h => h.Coordinates == attackerPosition.Coordinates));

        // Select target
        _sut.HandleHexSelection(_game.BattleMap.GetHexes().First(h => h.Coordinates == targetPosition.Coordinates));
        // Select a weapon for the target (initially this target is not primary)
        var weapon = attacker.Parts.Values.SelectMany(p => p.GetComponents<Weapon>()).First();
        var weaponSelection = _sut.WeaponSelectionItems.First(ws => ws.Weapon == weapon);
        weaponSelection.IsSelected = true;

        // Ensure the target is not primary initially
        attacker.WeaponAttackState.SetPrimaryTarget(null);
        _sut.PrimaryTarget.ShouldBeNull();

        // Act - Invoke the private method via the command callback
        _battleMapViewModel.SelectedTarget?.SetAsPrimary.Execute(null);

        // Assert
        _sut.PrimaryTarget.ShouldBe(target);
        attacker.WeaponAttackState.PrimaryTarget.ShouldBe(target);
    }
    
    [Fact]
    public void CanExecutePlayerAction_ReturnsFalse_WhenInSelectingUnitStep()
    {
        // Arrange - initial state is SelectingUnit
        
        // Act
        var result = _sut.CanExecutePlayerAction;
        
        // Assert
        _sut.CurrentStep.ShouldBe(WeaponsAttackStep.SelectingUnit);
        result.ShouldBeFalse();
    }

    [Fact]
    public void CanExecutePlayerAction_ReturnsTrue_WhenInActionSelectionStep()
    {
        // Arrange
        var attacker = _battleMapViewModel.Units.First(u => u.Owner!.Id == _player.Id);
        var attackerPosition = new HexPosition(new HexCoordinates(1, 1), HexDirection.Bottom);
        attacker.Deploy(attackerPosition, null);
        
        // Act
        _sut.HandleUnitSelectionFromList(attacker);
        var result = _sut.CanExecutePlayerAction;
        
        // Assert
        _sut.CurrentStep.ShouldBe(WeaponsAttackStep.ActionSelection);
        result.ShouldBeTrue();
    }

    [Fact]
    public void CanExecutePlayerAction_ReturnsTrue_WhenInTargetSelectionStep()
    {
        // Arrange
        var attacker = _battleMapViewModel.Units.First(u => u.Owner!.Id == _player.Id);
        var attackerPosition = new HexPosition(new HexCoordinates(1, 1), HexDirection.Bottom);
        attacker.Deploy(attackerPosition, null);
        attacker.Parts[PartLocation.LeftTorso].TryAddComponent(new MediumLaser(),[1]).ShouldBeTrue();
        attacker.AssignPilot(_pilot);
        var target = _battleMapViewModel.Units.First(u => u.Owner!.Id != _player.Id);
        target.Deploy(new HexPosition(new HexCoordinates(2, 1), HexDirection.Bottom), null);
        
        _sut.HandleUnitSelectionFromList(attacker);
        _sut.HandleUnitSelectionFromList(target);
        
        // Act
        var result = _sut.CanExecutePlayerAction;
        
        // Assert
        _sut.CurrentStep.ShouldBe(WeaponsAttackStep.TargetSelection);
        result.ShouldBeTrue();
    }

    [Fact]
    public void CanExecutePlayerAction_ReturnsFalse_WhenActivePlayerCannotAct()
    {
        // Arrange
        var attacker = _battleMapViewModel.Units.First(u => u.Owner!.Id == _player.Id);
        var attackerPosition = new HexPosition(new HexCoordinates(1, 1), HexDirection.Bottom);
        attacker.Deploy(attackerPosition, null);

        _sut.HandleUnitSelectionFromList(attacker);
        _sut.CurrentStep.ShouldBe(WeaponsAttackStep.ActionSelection);
        _sut.CanExecutePlayerAction.ShouldBeTrue();

        var otherPlayer = _game.Players.First(p => p.Id != _player.Id);
        _game.HandleCommand(new ChangeActivePlayerCommand
        {
            GameOriginId = Guid.NewGuid(),
            PlayerId = otherPlayer.Id,
            UnitsToPlay = 1
        });

        // Act & Assert
        _game.CanActivePlayerAct.ShouldBeFalse();
        _sut.CanExecutePlayerAction.ShouldBeFalse();
        _sut.PlayerActionLabel.ShouldBeEmpty();
        _sut.CanCancelAction.ShouldBeFalse();
    }

    [Fact]
    public void CanExecutePlayerAction_ReturnsFalse_WhenInWeaponsConfigurationStep()
    {
        // Arrange
        var attacker = _battleMapViewModel.Units.First(u => u.Owner!.Id == _player.Id);
        var attackerPosition = new HexPosition(new HexCoordinates(1, 1), HexDirection.Bottom);
        attacker.Deploy(attackerPosition, null);
        attacker.AssignPilot(_pilot);
        
        _sut.HandleUnitSelectionFromList(attacker);
        var torsoRotationAction = _sut.GetAvailableActions().First(a => a.Label == "Turn Torso");
        torsoRotationAction.OnExecute();
        
        // Act
        var result = _sut.CanExecutePlayerAction;
        
        // Assert
        _sut.CurrentStep.ShouldBe(WeaponsAttackStep.WeaponsConfiguration);
        result.ShouldBeFalse();
    }
    
    [Fact]
    public void CanExecutePlayerAction_ReturnsTrue_WhenActionsMenuOffMap()
    {
        // Arrange
        var attacker = _battleMapViewModel.Units.First(u => u.Owner!.Id == _player.Id);
        var attackerPosition = new HexPosition(new HexCoordinates(1, 1), HexDirection.Bottom);
        attacker.Deploy(attackerPosition, null);
        
        _platformService.IsMobile.Returns(true); // The paired action button is rendered off map
        
        // Act
        _sut.HandleUnitSelectionFromList(attacker);
        var result = _sut.CanExecutePlayerAction;
        
        // Assert
        _sut.CurrentStep.ShouldBe(WeaponsAttackStep.ActionSelection);
        result.ShouldBeTrue();
    }

    [Fact]
    public void CanExecutePlayerAction_ReturnsTrue_WhenInTargetSelection_AndActionsMenuOffMap()
    {
        // Arrange
        var attacker = _battleMapViewModel.Units.First(u => u.Owner!.Id == _player.Id);
        var target = _battleMapViewModel.Units.First(u => u.Owner!.Id != _player.Id);
        attacker.Deploy(new HexPosition(new HexCoordinates(1, 1), HexDirection.Bottom), null);
        attacker.Parts[PartLocation.LeftTorso].TryAddComponent(new MediumLaser(), [1]).ShouldBeTrue();
        attacker.AssignPilot(_pilot);
        target.Deploy(new HexPosition(new HexCoordinates(1, 2), HexDirection.Bottom), null);
        _platformService.IsMobile.Returns(true);

        _sut.HandleUnitSelectionFromList(attacker);
        _sut.HandleHexSelection(new Hex(target.Position!.Coordinates));

        // Act
        var result = _sut.CanExecutePlayerAction;

        // Assert
        _sut.CurrentStep.ShouldBe(WeaponsAttackStep.TargetSelection);
        result.ShouldBeTrue();
    }

    [Fact]
    public void ExecutePlayerAction_CallsConfirmWeaponSelections_WhenInActionSelectionStepAndPlayerIsHuman()
    {
        // Arrange
        var attacker = _battleMapViewModel.Units.First(u => u.Owner!.Id == _player.Id);
        var attackerPosition = new HexPosition(new HexCoordinates(1, 1), HexDirection.Bottom);
        attacker.Deploy(attackerPosition, null);
        
        _sut.HandleUnitSelectionFromList(attacker);
        _sut.CurrentStep.ShouldBe(WeaponsAttackStep.ActionSelection);
        _game.PhaseStepState?.ActivePlayer.ControlType.ShouldBe(PlayerControlType.Human);
        
        // Act
        _sut.ExecutePlayerAction();
        
        // Assert - ConfirmWeaponSelections should publish a command
        _commandPublisher.Received(1).PublishCommand(Arg.Is<WeaponAttackDeclarationCommand>(cmd =>
            cmd.PlayerId == _player.Id &&
            cmd.UnitId == attacker.Id &&
            cmd.WeaponTargets.Count == 0 // Skip attack since no weapons selected
        ));
    }

    [Fact]
    public void ExecutePlayerAction_CallsConfirmWeaponSelections_WhenInTargetSelectionStepAndPlayerIsHuman()
    {
        // Arrange
        var attacker = _battleMapViewModel.Units.First(u => u.Owner!.Id == _player.Id);
        var target = _battleMapViewModel.Units.First(u => u.Owner!.Id != _player.Id);
        
        var attackerPosition = new HexPosition(new HexCoordinates(1, 1), HexDirection.Bottom);
        attacker.Deploy(attackerPosition, null);
        attacker.Parts[PartLocation.LeftTorso].TryAddComponent(new MediumLaser(),[1]).ShouldBeTrue();
        attacker.AssignPilot(_pilot);
        
        var targetPosition = new HexPosition(new HexCoordinates(1, 2), HexDirection.Bottom);
        target.Deploy(targetPosition, null);
        
        _sut.HandleUnitSelectionFromList(attacker);
        _sut.HandleHexSelection(_game.BattleMap!.GetHexes().First(h => h.Coordinates == targetPosition.Coordinates));
        
        _sut.CurrentStep.ShouldBe(WeaponsAttackStep.TargetSelection);
        _game.PhaseStepState?.ActivePlayer.ControlType.ShouldBe(PlayerControlType.Human);
        
        // Act
        _sut.ExecutePlayerAction();
        
        // Assert - ConfirmWeaponSelections should publish a command
        _commandPublisher.Received(1).PublishCommand(Arg.Is<WeaponAttackDeclarationCommand>(cmd =>
            cmd.PlayerId == _player.Id &&
            cmd.UnitId == attacker.Id
        ));
    }

    [Fact]
    public void ExecutePlayerAction_DoesNothing_WhenInSelectingUnitStep()
    {
        // Arrange - initial state is SelectingUnit
        _sut.CurrentStep.ShouldBe(WeaponsAttackStep.SelectingUnit);
        
        // Act
        _sut.ExecutePlayerAction();
        
        // Assert - no command should be published
        _commandPublisher.DidNotReceive().PublishCommand(Arg.Any<WeaponAttackDeclarationCommand>());
    }

    [Fact]
    public void ExecutePlayerAction_DoesNothing_WhenInWeaponsConfigurationStep()
    {
        // Arrange
        var attacker = _battleMapViewModel.Units.First(u => u.Owner!.Id == _player.Id);
        var attackerPosition = new HexPosition(new HexCoordinates(1, 1), HexDirection.Bottom);
        attacker.Deploy(attackerPosition, null);
        attacker.AssignPilot(_pilot);
        
        _sut.HandleUnitSelectionFromList(attacker);
        var torsoRotationAction = _sut.GetAvailableActions().First(a => a.Label == "Turn Torso");
        torsoRotationAction.OnExecute();
        
        _sut.CurrentStep.ShouldBe(WeaponsAttackStep.WeaponsConfiguration);
        
        // Act
        _sut.ExecutePlayerAction();
        
        // Assert - no command should be published
        _commandPublisher.Received(1).PublishCommand(Arg.Any<IClientCommand>()); // join command only
    }

    [Fact]
    public void ExecutePlayerAction_DoesNothing_WhenCanActivePlayerActIsFalse()
    {
        // Arrange
        var attacker = _battleMapViewModel.Units.First(u => u.Owner!.Id == _player.Id);
        var attackerPosition = new HexPosition(new HexCoordinates(1, 1), HexDirection.Bottom);
        attacker.Deploy(attackerPosition, null);
        
        _sut.HandleUnitSelectionFromList(attacker);
        _sut.CurrentStep.ShouldBe(WeaponsAttackStep.ActionSelection);
        
        // Change active player to make CanActivePlayerAct false
        var otherPlayer = _game.Players.First(p => p.Id != _player.Id);
        _game.HandleCommand(new ChangeActivePlayerCommand
        {
            GameOriginId = Guid.NewGuid(),
            PlayerId = otherPlayer.Id,
            UnitsToPlay = 1
        });
        
        _game.CanActivePlayerAct.ShouldBeFalse();
        
        // Act
        _sut.ExecutePlayerAction();
        
        // Assert - no command should be published
        _commandPublisher.Received(1).PublishCommand(Arg.Any<IClientCommand>()); // join command only
    }

    [Fact]
    public void ExecutePlayerAction_ExecutesSkipAttack_WhenNoWeaponsSelectedInActionSelection()
    {
        // Arrange
        var attacker = _battleMapViewModel.Units.First(u => u.Owner!.Id == _player.Id);
        var attackerPosition = new HexPosition(new HexCoordinates(1, 1), HexDirection.Bottom);
        attacker.Deploy(attackerPosition, null);
        
        _sut.HandleUnitSelectionFromList(attacker);
        _sut.CurrentStep.ShouldBe(WeaponsAttackStep.ActionSelection);
        _game.PhaseStepState?.ActivePlayer.ControlType.ShouldBe(PlayerControlType.Human);
        
        // Act
        _sut.ExecutePlayerAction();
        
        // Assert - should publish command with empty weapon targets (skip attack)
        _commandPublisher.Received(1).PublishCommand(Arg.Is<WeaponAttackDeclarationCommand>(cmd =>
            cmd.PlayerId == _player.Id &&
            cmd.UnitId == attacker.Id &&
            cmd.WeaponTargets.Count == 0
        ));
    }

    [Fact]
    public void ExecutePlayerAction_ExecutesAttackDeclaration_WhenWeaponsSelectedInTargetSelection()
    {
        // Arrange
        var attacker = _battleMapViewModel.Units.First(u => u.Owner!.Id == _player.Id);
        var target = _battleMapViewModel.Units.First(u => u.Owner!.Id != _player.Id);
        
        var attackerPosition = new HexPosition(new HexCoordinates(1, 1), HexDirection.Bottom);
        attacker.Deploy(attackerPosition, null);
        attacker.Parts[PartLocation.LeftTorso].TryAddComponent(new MediumLaser(),[1]).ShouldBeTrue();
        attacker.AssignPilot(_pilot);
        
        var targetPosition = new HexPosition(new HexCoordinates(1, 2), HexDirection.Bottom);
        target.Deploy(targetPosition, null);
        
        _sut.HandleUnitSelectionFromList(attacker);
        _sut.HandleHexSelection(_game.BattleMap!.GetHexes().First(h => h.Coordinates == targetPosition.Coordinates));
        
        // Select a weapon
        var weapon = attacker.Parts.Values.SelectMany(p => p.GetComponents<Weapon>()).First();
        var weaponSelection = _sut.WeaponSelectionItems.First(ws => ws.Weapon == weapon);
        weaponSelection.IsSelected = true;
        
        _sut.CurrentStep.ShouldBe(WeaponsAttackStep.TargetSelection);
        _game.PhaseStepState?.ActivePlayer.ControlType.ShouldBe(PlayerControlType.Human);
        
        // Act
        _sut.ExecutePlayerAction();
        
        // Assert - should publish command with weapon targets
        _commandPublisher.Received(1).PublishCommand(Arg.Is<WeaponAttackDeclarationCommand>(cmd =>
            cmd.PlayerId == _player.Id &&
            cmd.UnitId == attacker.Id &&
            cmd.WeaponTargets.Count == 1 &&
            cmd.WeaponTargets[0].TargetId == target.Id
        ));
    }

    [Fact]
    public void CanSelectUnit_UsesDefaultInterfaceImplementation()
    {
        var unit = Substitute.For<IUnit>();
        ((IUiState)_sut).CanSelectUnit(unit).ShouldBeTrue();
    }

    [Fact]
    public void HandleAimedShotRequest_ShowsLocationSelector_WhenAllConditionsMet()
    {
        // Arrange
        SetPhase(PhaseNames.WeaponsAttack);
        SetActivePlayer();

        var attackerPosition = new HexPosition(new HexCoordinates(5, 5), HexDirection.Top);
        var targetPosition = new HexPosition(new HexCoordinates(5, 4), HexDirection.Bottom);

        var attacker = _battleMapViewModel.Units.First(u => u.Owner!.Id == _player.Id);
        var target = _battleMapViewModel.Units.First(u => u.Owner!.Id != _player.Id);

        attacker.Deploy(attackerPosition, null);
        attacker.Parts[PartLocation.LeftTorso].TryAddComponent(new MediumLaser(), [1]).ShouldBeTrue();
        attacker.AssignPilot(_pilot);
        target.Deploy(targetPosition, null);

        // Mock AddAimedShotModifier to return non-null breakdowns
        var headBreakdown = new ToHitBreakdown
        {
            GunneryBase = new GunneryRollModifier { Value = 4 },
            AttackerMovement = new AttackerMovementModifier { Value = 0, MovementType = MovementType.StandingStill },
            TargetMovement = new TargetMovementModifier { Value = 0, HexesMoved = 1 },
            OtherModifiers = [],
            RangeModifier = new RangeRollModifier { Value = 0, Range = RangeBracket.Medium, Distance = 5, WeaponName = "Medium Laser" },
            TerrainModifiers = [],
            HasLineOfSight = true,
            FiringArc = FiringArc.Front
        };
        var otherBreakdown = new ToHitBreakdown
        {
            GunneryBase = new GunneryRollModifier { Value = 4 },
            AttackerMovement = new AttackerMovementModifier { Value = 0, MovementType = MovementType.StandingStill },
            TargetMovement = new TargetMovementModifier { Value = 0, HexesMoved = 1 },
            OtherModifiers = [],
            RangeModifier = new RangeRollModifier { Value = 0, Range = RangeBracket.Medium, Distance = 5, WeaponName = "Medium Laser" },
            TerrainModifiers = [],
            HasLineOfSight = true,
            FiringArc = FiringArc.Front
        };

        _toHitCalculator.AddAimedShotModifier(Arg.Any<ToHitBreakdown>(), PartLocation.Head).Returns(headBreakdown);
        _toHitCalculator.AddAimedShotModifier(Arg.Any<ToHitBreakdown>(), PartLocation.CenterTorso).Returns(otherBreakdown);

        // Select unit and go to target selection
        _sut.HandleUnitSelectionFromList(attacker);
        _sut.HandleHexSelection(new Hex(targetPosition.Coordinates));

        var weapon = attacker.Parts.Values.SelectMany(p => p.GetComponents<Weapon>()).First();
        var weaponVm = _sut.WeaponSelectionItems.First(w => w.Weapon == weapon);

        // Select the weapon so that Target and Aimed breakdowns are set on the VM
        weaponVm.IsSelected = true;

        weaponVm.Target.ShouldNotBeNull();
        weaponVm.IsAimedShotAvailable.ShouldBeTrue();
        weaponVm.AimedHeadModifiersBreakdown.ShouldNotBeNull();
        weaponVm.AimedOtherModifiersBreakdown.ShouldNotBeNull();

        // Act
        weaponVm.ShowAimedShotSelector();

        // Assert
        _battleMapViewModel.UnitPartSelector.ShouldNotBeNull();
        _battleMapViewModel.IsUnitPartSelectorVisible.ShouldBeTrue();
    }

    [Fact]
    public void HandleAimedShotRequest_AppliesAimedShotResult_WhenLocationSelectedViaCallback()
    {
        // Arrange
        SetPhase(PhaseNames.WeaponsAttack);
        SetActivePlayer();

        var attackerPosition = new HexPosition(new HexCoordinates(5, 5), HexDirection.Top);
        var targetPosition = new HexPosition(new HexCoordinates(5, 4), HexDirection.Bottom);

        var attacker = _battleMapViewModel.Units.First(u => u.Owner!.Id == _player.Id);
        var target = _battleMapViewModel.Units.First(u => u.Owner!.Id != _player.Id);

        attacker.Deploy(attackerPosition, null);
        attacker.Parts[PartLocation.LeftTorso].TryAddComponent(new MediumLaser(), [1]).ShouldBeTrue();
        attacker.AssignPilot(_pilot);
        target.Deploy(targetPosition, null);

        var headBreakdown = new ToHitBreakdown
        {
            GunneryBase = new GunneryRollModifier { Value = 4 },
            AttackerMovement = new AttackerMovementModifier { Value = 0, MovementType = MovementType.StandingStill },
            TargetMovement = new TargetMovementModifier { Value = 0, HexesMoved = 1 },
            OtherModifiers = [],
            RangeModifier = new RangeRollModifier { Value = 0, Range = RangeBracket.Medium, Distance = 5, WeaponName = "Medium Laser" },
            TerrainModifiers = [],
            HasLineOfSight = true,
            FiringArc = FiringArc.Front
        };
        var otherBreakdown = new ToHitBreakdown
        {
            GunneryBase = new GunneryRollModifier { Value = 4 },
            AttackerMovement = new AttackerMovementModifier { Value = 0, MovementType = MovementType.StandingStill },
            TargetMovement = new TargetMovementModifier { Value = 0, HexesMoved = 1 },
            OtherModifiers = [],
            RangeModifier = new RangeRollModifier { Value = 0, Range = RangeBracket.Medium, Distance = 5, WeaponName = "Medium Laser" },
            TerrainModifiers = [],
            HasLineOfSight = true,
            FiringArc = FiringArc.Front
        };

        _toHitCalculator.AddAimedShotModifier(Arg.Any<ToHitBreakdown>(), PartLocation.Head).Returns(headBreakdown);
        _toHitCalculator.AddAimedShotModifier(Arg.Any<ToHitBreakdown>(), PartLocation.CenterTorso).Returns(otherBreakdown);

        // Set up weapon VMs and select weapon
        _sut.HandleUnitSelectionFromList(attacker);
        _sut.HandleHexSelection(new Hex(targetPosition.Coordinates));

        var weapon = attacker.Parts.Values.SelectMany(p => p.GetComponents<Weapon>()).First();
        var weaponVm = _sut.WeaponSelectionItems.First(w => w.Weapon == weapon);
        weaponVm.IsSelected = true;

        // Show the selector
        weaponVm.ShowAimedShotSelector();
        var selectorVm = _battleMapViewModel.UnitPartSelector;
        selectorVm.ShouldNotBeNull();

        // Act - select a body part via the selector's command
        selectorVm.SelectPartCommand.Execute(PartLocation.Head);

        // Assert
        weaponVm.AimedShotTarget.ShouldBe(PartLocation.Head);
        _battleMapViewModel.IsUnitPartSelectorVisible.ShouldBeFalse();
        _battleMapViewModel.UnitPartSelector.ShouldBeNull();
    }

    [Fact]
    public void UpdateWeaponViewModels_UsesEachWeaponsOwnRange_WhenTargetIsOnlyReachableBySomeWeapons()
    {
        // Arrange - a long-range LRM can hit the target, while the medium laser cannot reach it
        SetPhase(PhaseNames.WeaponsAttack);
        SetActivePlayer();

        var attackerPosition = new HexPosition(new HexCoordinates(1, 1), HexDirection.Bottom);
        var targetPosition = new HexPosition(new HexCoordinates(1, 11), HexDirection.Bottom);

        var attacker = _battleMapViewModel.Units.First(u => u.Owner!.Id == _player.Id);
        attacker.Deploy(attackerPosition, null);
        attacker.AssignPilot(_pilot);
        attacker.Parts[PartLocation.LeftTorso].TryAddComponent(new Lrm5(), [1]).ShouldBeTrue();
        attacker.Parts[PartLocation.RightTorso].TryAddComponent(new MediumLaser(), [1]).ShouldBeTrue();

        var target = _battleMapViewModel.Units.First(u => u.Owner!.Id != _player.Id);
        target.Deploy(targetPosition, null);

        _sut.HandleUnitSelectionFromList(attacker);

        // Act - the hex is highlighted because the LRM reaches it
        _sut.HandleHexSelection(new Hex(targetPosition.Coordinates));

        // Assert - range is evaluated per weapon, not per hex
        _sut.SelectedTarget.ShouldBe(target);
        var lrmVm = _sut.WeaponSelectionItems.First(vm => vm.Weapon is Lrm5);
        var laserVm = _sut.WeaponSelectionItems.First(vm => vm.Weapon is MediumLaser);
        lrmVm.IsInRange.ShouldBeTrue("the LRM-5 reaches the distant target");
        laserVm.IsInRange.ShouldBeFalse("the medium laser's long range is shorter than the distance");
    }

    [Fact]
    public void HandleWeaponSelection_AfterTargetSelectionIsCancelled_DoesNotAssignAWeaponTarget()
    {
        // Arrange - select a target and arm a weapon so its view model stays enabled
        SetPhase(PhaseNames.WeaponsAttack);
        SetActivePlayer();

        var attackerPosition = new HexPosition(new HexCoordinates(1, 1), HexDirection.Bottom);
        var targetPosition = new HexPosition(new HexCoordinates(1, 2), HexDirection.Bottom);

        var attacker = _battleMapViewModel.Units.First(u => u.Owner!.Id == _player.Id);
        attacker.Deploy(attackerPosition, null);
        attacker.AssignPilot(_pilot);
        attacker.Parts[PartLocation.LeftTorso].TryAddComponent(new MediumLaser(), [1]).ShouldBeTrue();

        var target = _battleMapViewModel.Units.First(u => u.Owner!.Id != _player.Id);
        target.Deploy(targetPosition, null);

        _sut.HandleUnitSelectionFromList(attacker);
        _sut.HandleHexSelection(new Hex(targetPosition.Coordinates));

        var weaponVm = _sut.WeaponSelectionItems.First(vm => vm.Weapon is MediumLaser);
        weaponVm.IsSelected = true;
        attacker.WeaponAttackState.WeaponTargets.ShouldNotBeEmpty();

        // Cancel target selection by clicking a hex outside the weapon range
        _sut.HandleHexSelection(new Hex(new HexCoordinates(10, 10)));
        _sut.SelectedTarget.ShouldBeNull();
        attacker.WeaponAttackState.WeaponTargets.ShouldBeEmpty();

        // Act - a stale view model must not resurrect the cancelled target
        weaponVm.IsSelected = false;

        // Assert
        _sut.SelectedTarget.ShouldBeNull();
        attacker.WeaponAttackState.WeaponTargets.ShouldBeEmpty();
    }

    [Fact]
    public void ExecutePlayerAction_DoesNotSubmit_WhenTheActivePlayerCannotAct()
    {
        // Arrange
        SetPhase(PhaseNames.WeaponsAttack);
        SetActivePlayer();

        var attackerPosition = new HexPosition(new HexCoordinates(1, 1), HexDirection.Bottom);
        var targetPosition = new HexPosition(new HexCoordinates(1, 2), HexDirection.Bottom);

        var attacker = _battleMapViewModel.Units.First(u => u.Owner!.Id == _player.Id);
        attacker.Deploy(attackerPosition, null);
        attacker.AssignPilot(_pilot);
        attacker.Parts[PartLocation.LeftTorso].TryAddComponent(new MediumLaser(), [1]).ShouldBeTrue();

        var target = _battleMapViewModel.Units.First(u => u.Owner!.Id != _player.Id);
        target.Deploy(targetPosition, null);

        _sut.HandleUnitSelectionFromList(attacker);
        _sut.HandleHexSelection(new Hex(targetPosition.Coordinates));

        var weaponVm = _sut.WeaponSelectionItems.First(vm => vm.Weapon is MediumLaser);
        weaponVm.IsSelected = true;

        _game.HandleCommand(new ChangeActivePlayerCommand
        {
            GameOriginId = Guid.NewGuid(),
            PlayerId = _game.Players.First(p => p.Id != _player.Id).Id,
            UnitsToPlay = 1
        });
        _sut.CanExecutePlayerAction.ShouldBeFalse();
        _commandPublisher.ClearReceivedCalls();

        // Act
        _sut.ExecutePlayerAction();

        // Assert
        _commandPublisher.DidNotReceive().PublishCommand(Arg.Any<WeaponAttackDeclarationCommand>());
        _sut.SelectedTarget.ShouldBe(target);
        _sut.CurrentStep.ShouldBe(WeaponsAttackStep.TargetSelection);
    }
}
