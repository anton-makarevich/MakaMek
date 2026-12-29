using NSubstitute;
using Sanet.MakaMek.Bots.Data;
using Sanet.MakaMek.Bots.Exceptions;
using Sanet.MakaMek.Bots.Models;
using Sanet.MakaMek.Bots.Models.DecisionEngines;
using Sanet.MakaMek.Bots.Models.Evaluation;
using Sanet.MakaMek.Core.Data.Game.Commands.Client;
using Sanet.MakaMek.Core.Data.Units.Components;
using Sanet.MakaMek.Core.Models.Game;
using Sanet.MakaMek.Core.Models.Game.Players;
using Sanet.MakaMek.Core.Models.Units;
using Sanet.MakaMek.Core.Models.Units.Components.Weapons;
using Sanet.MakaMek.Map.Models;
using Shouldly;

namespace Sanet.MakaMek.Bots.Tests.Models.DecisionEngines;

public class WeaponsEngineTests
{
    private readonly IClientGame _clientGame = Substitute.For<IClientGame>();
    private readonly ITacticalEvaluator _tacticalEvaluator = Substitute.For<ITacticalEvaluator>();
    private readonly IPlayer _player = Substitute.For<IPlayer>();
    private readonly ITurnState _turnState = Substitute.For<ITurnState>();
    private readonly WeaponsEngine _sut;

    public WeaponsEngineTests()
    {
        _clientGame.Id.Returns(Guid.NewGuid());
        _player.Id.Returns(Guid.NewGuid());
        _player.Name.Returns("Test Player");

        _sut = new WeaponsEngine(_clientGame, _tacticalEvaluator);
    }

    [Fact]
    public async Task MakeDecision_NoUnitCanFire_ShouldSkipTurnAndDeclareEmptyAttack()
    {
        var unit = CreateMockUnit(canFireWeapons: false, hasDeclaredWeaponAttack: false, position: null);
        _player.AliveUnits.Returns([unit]);

        WeaponAttackDeclarationCommand capturedCommand = default;
        var commandCaptured = false;
        await _clientGame.DeclareWeaponAttack(Arg.Do<WeaponAttackDeclarationCommand>(cmd =>
        {
            capturedCommand = cmd;
            commandCaptured = true;
        }));

        await _sut.MakeDecision(_player, _turnState);

        commandCaptured.ShouldBeTrue();
        capturedCommand.GameOriginId.ShouldBe(_clientGame.Id);
        capturedCommand.PlayerId.ShouldBe(_player.Id);
        capturedCommand.UnitId.ShouldBe(unit.Id);
        capturedCommand.WeaponTargets.Count.ShouldBe(0);
    }

    [Fact]
    public async Task MakeDecision_WhenAttackerHasNoPosition_ShouldSkipTurnAndDeclareEmptyAttack()
    {
        var unit = CreateMockUnit(canFireWeapons: true, hasDeclaredWeaponAttack: false, position: null);
        _player.AliveUnits.Returns([unit]);

        WeaponAttackDeclarationCommand capturedCommand = default;
        var commandCaptured = false;
        await _clientGame.DeclareWeaponAttack(Arg.Do<WeaponAttackDeclarationCommand>(cmd =>
        {
            capturedCommand = cmd;
            commandCaptured = true;
        }));

        await _sut.MakeDecision(_player, _turnState);

        commandCaptured.ShouldBeTrue();
        capturedCommand.UnitId.ShouldBe(unit.Id);
        capturedCommand.WeaponTargets.Count.ShouldBe(0);
    }

    [Fact]
    public async Task MakeDecision_WhenNoValidTargets_ShouldDeclareEmptyAttackWithAttacker()
    {
        var attacker = CreateMockUnit(canFireWeapons: true, hasDeclaredWeaponAttack: false,
            position: new HexPosition(new HexCoordinates(1, 1), HexDirection.Top));
        _player.AliveUnits.Returns([attacker]);

        _clientGame.Players.Returns([_player]);
        _tacticalEvaluator.EvaluateTargets(attacker, Arg.Any<MovementPath>(), Arg.Any<IReadOnlyList<IUnit>>())
            .Returns([]);

        WeaponAttackDeclarationCommand capturedCommand = default;
        var commandCaptured = false;
        await _clientGame.DeclareWeaponAttack(Arg.Do<WeaponAttackDeclarationCommand>(cmd =>
        {
            capturedCommand = cmd;
            commandCaptured = true;
        }));

        await _sut.MakeDecision(_player, _turnState);

        commandCaptured.ShouldBeTrue();
        capturedCommand.UnitId.ShouldBe(attacker.Id);
        capturedCommand.WeaponTargets.Count.ShouldBe(0);
    }

    [Fact]
    public async Task MakeDecision_WhenBestTargetNotFoundInEnemies_ShouldDeclareEmptyAttack()
    {
        var attacker = CreateMockUnit(canFireWeapons: true, hasDeclaredWeaponAttack: false,
            position: new HexPosition(new HexCoordinates(1, 1), HexDirection.Top));
        _player.AliveUnits.Returns([attacker]);

        var enemy = CreateMockUnit(canFireWeapons: true, hasDeclaredWeaponAttack: false,
            position: new HexPosition(new HexCoordinates(1, 4), HexDirection.Top),
            isDeployed: true,
            name: "Enemy");
        var enemyPlayer = Substitute.For<IPlayer>();
        enemyPlayer.Id.Returns(Guid.NewGuid());
        enemyPlayer.AliveUnits.Returns([enemy]);

        _clientGame.Players.Returns([_player, enemyPlayer]);

        _tacticalEvaluator.EvaluateTargets(attacker, Arg.Any<MovementPath>(),
                Arg.Any<IReadOnlyList<IUnit>>(), Arg.Any<ITurnState>())
            .Returns([
                new TargetEvaluationData
                {
                    TargetId = Guid.NewGuid(),
                    ConfigurationScores =
                    [
                        new WeaponConfigurationEvaluationData
                        {
                            Configuration = new WeaponConfiguration { Type = WeaponConfigurationType.None, Value = 0 },
                            Score = 10,
                            ViableWeapons = []
                        }
                    ]
                }
            ]);

        WeaponAttackDeclarationCommand capturedCommand = default;
        var commandCaptured = false;
        await _clientGame.DeclareWeaponAttack(Arg.Do<WeaponAttackDeclarationCommand>(cmd =>
        {
            capturedCommand = cmd;
            commandCaptured = true;
        }));

        await _sut.MakeDecision(_player, _turnState);

        commandCaptured.ShouldBeTrue();
        capturedCommand.UnitId.ShouldBe(attacker.Id);
        capturedCommand.WeaponTargets.Count.ShouldBe(0);
    }

    [Fact]
    public async Task MakeDecision_WhenBestConfigurationScoreIsZero_ShouldDeclareEmptyAttack()
    {
        var attacker = CreateMockUnit(canFireWeapons: true, hasDeclaredWeaponAttack: false,
            position: new HexPosition(new HexCoordinates(1, 1), HexDirection.Top));
        attacker.GetProjectedHeatValue(_clientGame.RulesProvider).Returns(0);
        attacker.HeatDissipation.Returns(0);
        _player.AliveUnits.Returns([attacker]);

        var enemy = CreateMockUnit(canFireWeapons: true, hasDeclaredWeaponAttack: false,
            position: new HexPosition(new HexCoordinates(1, 4), HexDirection.Top),
            isDeployed: true,
            name: "Enemy");
        var enemyPlayer = Substitute.For<IPlayer>();
        enemyPlayer.Id.Returns(Guid.NewGuid());
        enemyPlayer.AliveUnits.Returns([enemy]);

        _clientGame.Players.Returns([_player, enemyPlayer]);

        var enemyId = enemy.Id;

        var weapon = new TestWeapon(new WeaponDefinition("TestLaser", 5, 1, new WeaponRange(0, 3, 6, 9), WeaponType.Energy, 100));

        _tacticalEvaluator.EvaluateTargets(attacker, Arg.Any<MovementPath>(),
                Arg.Any<IReadOnlyList<IUnit>>(), Arg.Any<ITurnState>())
            .Returns([
                new TargetEvaluationData
                {
                    TargetId = enemyId,
                    ConfigurationScores =
                    [
                        new WeaponConfigurationEvaluationData
                        {
                            Configuration = new WeaponConfiguration { Type = WeaponConfigurationType.None, Value = 0 },
                            Score = 0,
                            ViableWeapons = [new WeaponEvaluationData { Weapon = weapon, HitProbability = 0 }]
                        }
                    ]
                }
            ]);

        WeaponAttackDeclarationCommand capturedCommand = default;
        var commandCaptured = false;
        await _clientGame.DeclareWeaponAttack(Arg.Do<WeaponAttackDeclarationCommand>(cmd =>
        {
            capturedCommand = cmd;
            commandCaptured = true;
        }));

        await _sut.MakeDecision(_player, _turnState);

        commandCaptured.ShouldBeTrue();
        capturedCommand.UnitId.ShouldBe(attacker.Id);
        capturedCommand.WeaponTargets.Count.ShouldBe(0);
    }

    [Fact]
    public async Task MakeDecision_WhenNoWeaponHasAPositiveHitProbability_ShouldDeclareEmptyAttack()
    {
        var attacker = CreateMockUnit(canFireWeapons: true, hasDeclaredWeaponAttack: false,
            position: new HexPosition(new HexCoordinates(1, 1), HexDirection.Top));
        attacker.GetProjectedHeatValue(_clientGame.RulesProvider).Returns(0);
        attacker.HeatDissipation.Returns(0);
        _player.AliveUnits.Returns([attacker]);

        var enemy = CreateMockUnit(canFireWeapons: true, hasDeclaredWeaponAttack: false,
            position: new HexPosition(new HexCoordinates(1, 4), HexDirection.Top),
            isDeployed: true,
            name: "Enemy");
        var enemyPlayer = Substitute.For<IPlayer>();
        enemyPlayer.Id.Returns(Guid.NewGuid());
        enemyPlayer.AliveUnits.Returns([enemy]);

        _clientGame.Players.Returns([_player, enemyPlayer]);

        var weapon = new TestWeapon(new WeaponDefinition("ZeroProb", 5, 0, new WeaponRange(0, 3, 6, 9),
            WeaponType.Energy, 100));
        var enemyId = enemy.Id;

        _tacticalEvaluator.EvaluateTargets(attacker, Arg.Any<MovementPath>(),
                Arg.Any<IReadOnlyList<IUnit>>(), Arg.Any<ITurnState>())
            .Returns([
                new TargetEvaluationData
                {
                    TargetId = enemyId,
                    ConfigurationScores =
                    [
                        new WeaponConfigurationEvaluationData
                        {
                            Configuration = new WeaponConfiguration { Type = WeaponConfigurationType.None, Value = 0 },
                            Score = 10,
                            ViableWeapons = [new WeaponEvaluationData { Weapon = weapon, HitProbability = 0 }]
                        }
                    ]
                }
            ]);

        WeaponAttackDeclarationCommand capturedCommand = default;
        var commandCaptured = false;
        await _clientGame.DeclareWeaponAttack(Arg.Do<WeaponAttackDeclarationCommand>(cmd =>
        {
            capturedCommand = cmd;
            commandCaptured = true;
        }));

        await _sut.MakeDecision(_player, _turnState);

        commandCaptured.ShouldBeTrue();
        capturedCommand.UnitId.ShouldBe(attacker.Id);
        capturedCommand.WeaponTargets.ShouldBeEmpty();
    }

    [Fact]
    public async Task MakeDecision_WhenAmmoWeaponHasNoShotsLeft_ShouldDeclareEmptyAttack()
    {
        var attacker = CreateMockUnit(canFireWeapons: true, hasDeclaredWeaponAttack: false,
            position: new HexPosition(new HexCoordinates(1, 1), HexDirection.Top));
        attacker.GetProjectedHeatValue(_clientGame.RulesProvider).Returns(0);
        attacker.HeatDissipation.Returns(0);
        _player.AliveUnits.Returns([attacker]);

        var enemy = CreateMockUnit(canFireWeapons: true, hasDeclaredWeaponAttack: false,
            position: new HexPosition(new HexCoordinates(1, 4), HexDirection.Top),
            isDeployed: true,
            name: "Enemy");
        var enemyPlayer = Substitute.For<IPlayer>();
        enemyPlayer.Id.Returns(Guid.NewGuid());
        enemyPlayer.AliveUnits.Returns([enemy]);

        _clientGame.Players.Returns([_player, enemyPlayer]);

        var ammoWeapon = new TestWeapon(new WeaponDefinition(
            "AmmoWeapon",
            10,
            0,
            new WeaponRange(0, 3, 6, 9),
            WeaponType.Ballistic,
            100,
            WeaponComponentType: MakaMekComponent.AC5,
            AmmoComponentType: MakaMekComponent.ISAmmoAC5));

        attacker.GetRemainingAmmoShots(ammoWeapon).Returns(0);
        var enemyId = enemy.Id;

        _tacticalEvaluator.EvaluateTargets(attacker, Arg.Any<MovementPath>(),
                Arg.Any<IReadOnlyList<IUnit>>(), Arg.Any<ITurnState>())
            .Returns([
                new TargetEvaluationData
                {
                    TargetId = enemyId,
                    ConfigurationScores =
                    [
                        new WeaponConfigurationEvaluationData
                        {
                            Configuration = new WeaponConfiguration { Type = WeaponConfigurationType.None, Value = 0 },
                            Score = 10,
                            ViableWeapons = [new WeaponEvaluationData { Weapon = ammoWeapon, HitProbability = 0.9 }]
                        }
                    ]
                }
            ]);

        WeaponAttackDeclarationCommand capturedCommand = default;
        var commandCaptured = false;
        await _clientGame.DeclareWeaponAttack(Arg.Do<WeaponAttackDeclarationCommand>(cmd =>
        {
            capturedCommand = cmd;
            commandCaptured = true;
        }));

        await _sut.MakeDecision(_player, _turnState);

        commandCaptured.ShouldBeTrue();
        capturedCommand.UnitId.ShouldBe(attacker.Id);
        capturedCommand.WeaponTargets.ShouldBeEmpty();
    }

    [Fact]
    public async Task MakeDecision_WhenWeaponsFitHeatBudget_ShouldSelectWeaponsSortedByProbabilityThenDamage()
    {
        var attacker = CreateMockUnit(canFireWeapons: true, hasDeclaredWeaponAttack: false,
            position: new HexPosition(new HexCoordinates(1, 1), HexDirection.Top));
        attacker.GetProjectedHeatValue(_clientGame.RulesProvider).Returns(0);
        attacker.HeatDissipation.Returns(0);
        _player.AliveUnits.Returns([attacker]);

        var enemy = CreateMockUnit(canFireWeapons: true, hasDeclaredWeaponAttack: false,
            position: new HexPosition(new HexCoordinates(1, 4), HexDirection.Top),
            isDeployed: true,
            name: "Enemy");
        var enemyPlayer = Substitute.For<IPlayer>();
        enemyPlayer.Id.Returns(Guid.NewGuid());
        enemyPlayer.AliveUnits.Returns([enemy]);

        _clientGame.Players.Returns([_player, enemyPlayer]);

        var enemyId = enemy.Id;

        var highProbHighDamage = new TestWeapon(new WeaponDefinition("HighProbHighDamage", 10, 1, new WeaponRange(0, 3, 6, 9), WeaponType.Energy, 100));
        var highProbLowDamage = new TestWeapon(new WeaponDefinition("HighProbLowDamage", 5, 1, new WeaponRange(0, 3, 6, 9), WeaponType.Energy, 100));
        var midProb = new TestWeapon(new WeaponDefinition("MidProb", 20, 1, new WeaponRange(0, 3, 6, 9), WeaponType.Energy, 100));
        var zeroProb = new TestWeapon(new WeaponDefinition("ZeroProb", 999, 1, new WeaponRange(0, 3, 6, 9), WeaponType.Energy, 100));

        _tacticalEvaluator.EvaluateTargets(attacker, Arg.Any<MovementPath>(), 
                Arg.Any<IReadOnlyList<IUnit>>(),
                Arg.Any<ITurnState>())
            .Returns([
                new TargetEvaluationData
                {
                    TargetId = enemyId,
                    ConfigurationScores =
                    [
                        new WeaponConfigurationEvaluationData
                        {
                            Configuration = new WeaponConfiguration { Type = WeaponConfigurationType.None, Value = 0 },
                            Score = 10,
                            ViableWeapons =
                            [
                                new WeaponEvaluationData { Weapon = midProb, HitProbability = 0.6},
                                new WeaponEvaluationData { Weapon = highProbLowDamage, HitProbability = 0.9},
                                new WeaponEvaluationData { Weapon = zeroProb, HitProbability = 0 },
                                new WeaponEvaluationData { Weapon = highProbHighDamage, HitProbability = 0.9 },
                            ]
                        }
                    ]
                }
            ]);

        WeaponAttackDeclarationCommand capturedCommand = default;
        var commandCaptured = false;
        await _clientGame.DeclareWeaponAttack(Arg.Do<WeaponAttackDeclarationCommand>(cmd =>
        {
            capturedCommand = cmd;
            commandCaptured = true;
        }));

        await _sut.MakeDecision(_player, _turnState);

        commandCaptured.ShouldBeTrue();
        capturedCommand.UnitId.ShouldBe(attacker.Id);
        capturedCommand.WeaponTargets.Count.ShouldBe(3);
        capturedCommand.WeaponTargets.All(wt => wt.TargetId == enemy.Id).ShouldBeTrue();
        capturedCommand.WeaponTargets.All(wt => wt.IsPrimaryTarget).ShouldBeTrue();
        capturedCommand.WeaponTargets.Select(wt => wt.Weapon.Name).ShouldBe(["HighProbHighDamage", "HighProbLowDamage", "MidProb"]);
    }

    [Fact]
    public async Task MakeDecision_WhenSomeWeaponsExceedHeatBudget_ShouldSelectOnlyWeaponsWithinBudget()
    {
        var attacker = CreateMockUnit(canFireWeapons: true, hasDeclaredWeaponAttack: false,
            position: new HexPosition(new HexCoordinates(1, 1), HexDirection.Top));
        attacker.GetProjectedHeatValue(_clientGame.RulesProvider).Returns(3);
        attacker.HeatDissipation.Returns(1);
        _player.AliveUnits.Returns([attacker]);

        var enemy = CreateMockUnit(canFireWeapons: true, hasDeclaredWeaponAttack: false,
            position: new HexPosition(new HexCoordinates(1, 4), HexDirection.Top),
            isDeployed: true,
            name: "Enemy");
        var enemyPlayer = Substitute.For<IPlayer>();
        enemyPlayer.Id.Returns(Guid.NewGuid());
        enemyPlayer.AliveUnits.Returns([enemy]);

        _clientGame.Players.Returns([_player, enemyPlayer]);

        var enemyId = enemy.Id;

        var lowHeat = new TestWeapon(new WeaponDefinition("LowHeat", 5, 1, new WeaponRange(0, 3, 6, 9), WeaponType.Energy, 100));
        var someHeat = new TestWeapon(new WeaponDefinition("SomeHeat", 5, 2, new WeaponRange(0, 3, 6, 9), WeaponType.Energy, 100));
        var tooMuchHeat = new TestWeapon(new WeaponDefinition("TooMuchHeat", 5, 10, new WeaponRange(0, 3, 6, 9), WeaponType.Energy, 100));

        _tacticalEvaluator.EvaluateTargets(attacker, Arg.Any<MovementPath>(),
                Arg.Any<IReadOnlyList<IUnit>>(),
                Arg.Any<ITurnState>())
            .Returns([
                new TargetEvaluationData
                {
                    TargetId = enemyId,
                    ConfigurationScores =
                    [
                        new WeaponConfigurationEvaluationData
                        {
                            Configuration = new WeaponConfiguration { Type = WeaponConfigurationType.None, Value = 0 },
                            Score = 10,
                            ViableWeapons =
                            [
                                new WeaponEvaluationData { Weapon = tooMuchHeat, HitProbability = 0.9 },
                                new WeaponEvaluationData { Weapon = lowHeat, HitProbability = 0.8 },
                                new WeaponEvaluationData { Weapon = someHeat, HitProbability = 0.7 },
                            ]
                        }
                    ]
                }
            ]);

        WeaponAttackDeclarationCommand capturedCommand = default;
        var commandCaptured = false;
        await _clientGame.DeclareWeaponAttack(Arg.Do<WeaponAttackDeclarationCommand>(cmd =>
        {
            capturedCommand = cmd;
            commandCaptured = true;
        }));

        await _sut.MakeDecision(_player, _turnState);

        commandCaptured.ShouldBeTrue();
        capturedCommand.UnitId.ShouldBe(attacker.Id);
        capturedCommand.WeaponTargets.Count.ShouldBe(2);
        capturedCommand.WeaponTargets.Select(wt => wt.Weapon.Name).ShouldBe(["LowHeat","SomeHeat"]);
    }

    [Fact]
    public async Task MakeDecision_WhenAmmoIsLowAndHitProbabilityNotEnough_ShouldSkipAmmoWeapon()
    {
        var attacker = CreateMockUnit(canFireWeapons: true, hasDeclaredWeaponAttack: false,
            position: new HexPosition(new HexCoordinates(1, 1), HexDirection.Top));
        attacker.GetProjectedHeatValue(_clientGame.RulesProvider).Returns(0);
        attacker.HeatDissipation.Returns(0);
        _player.AliveUnits.Returns([attacker]);

        var enemy = CreateMockUnit(canFireWeapons: true, hasDeclaredWeaponAttack: false,
            position: new HexPosition(new HexCoordinates(1, 4), HexDirection.Top),
            isDeployed: true,
            name: "Enemy");
        var enemyPlayer = Substitute.For<IPlayer>();
        enemyPlayer.Id.Returns(Guid.NewGuid());
        enemyPlayer.AliveUnits.Returns([enemy]);

        _clientGame.Players.Returns([_player, enemyPlayer]);

        var enemyId = enemy.Id;

        var ammoWeapon = new TestWeapon(new WeaponDefinition(
            "AmmoWeapon",
            10,
            0,
            new WeaponRange(0, 3, 6, 9),
            WeaponType.Ballistic,
            100,
            WeaponComponentType: MakaMekComponent.AC5,
            AmmoComponentType: MakaMekComponent.ISAmmoAC5));

        var energyWeapon = new TestWeapon(new WeaponDefinition(
            "EnergyWeapon",
            5,
            0,
            new WeaponRange(0, 3, 6, 9),
            WeaponType.Energy,
            100,
            WeaponComponentType: MakaMekComponent.MediumLaser));

        attacker.GetRemainingAmmoShots(ammoWeapon).Returns(1);

        _tacticalEvaluator.EvaluateTargets(attacker, Arg.Any<MovementPath>(),
                Arg.Any<IReadOnlyList<IUnit>>(),
                Arg.Any<ITurnState>())
            .Returns([
                new TargetEvaluationData
                {
                    TargetId = enemyId,
                    ConfigurationScores =
                    [
                        new WeaponConfigurationEvaluationData
                        {
                            Configuration = new WeaponConfiguration { Type = WeaponConfigurationType.None, Value = 0 },
                            Score = 10,
                            ViableWeapons =
                            [
                                new WeaponEvaluationData { Weapon = ammoWeapon, HitProbability = 0.7 },
                                new WeaponEvaluationData { Weapon = energyWeapon, HitProbability = 0.6 },
                            ]
                        }
                    ]
                }
            ]);

        WeaponAttackDeclarationCommand capturedCommand = default;
        var commandCaptured = false;
        await _clientGame.DeclareWeaponAttack(Arg.Do<WeaponAttackDeclarationCommand>(cmd =>
        {
            capturedCommand = cmd;
            commandCaptured = true;
        }));

        await _sut.MakeDecision(_player, _turnState);

        commandCaptured.ShouldBeTrue();
        capturedCommand.UnitId.ShouldBe(attacker.Id);
        capturedCommand.WeaponTargets.Count.ShouldBe(1);
        capturedCommand.WeaponTargets.Select(wt => wt.Weapon.Name).ShouldBe(["EnergyWeapon"]);
    }

    [Fact]
    public async Task MakeDecision_WhenAmmoIsLowButHitProbabilityHigh_ShouldIncludeAmmoWeapon()
    {
        var attacker = CreateMockUnit(canFireWeapons: true, hasDeclaredWeaponAttack: false,
            position: new HexPosition(new HexCoordinates(1, 1), HexDirection.Top));
        attacker.GetProjectedHeatValue(_clientGame.RulesProvider).Returns(0);
        attacker.HeatDissipation.Returns(0);
        _player.AliveUnits.Returns([attacker]);

        var enemy = CreateMockUnit(canFireWeapons: true, hasDeclaredWeaponAttack: false,
            position: new HexPosition(new HexCoordinates(1, 4), HexDirection.Top),
            isDeployed: true,
            name: "Enemy");
        var enemyPlayer = Substitute.For<IPlayer>();
        enemyPlayer.Id.Returns(Guid.NewGuid());
        enemyPlayer.AliveUnits.Returns([enemy]);

        _clientGame.Players.Returns([_player, enemyPlayer]);

        var enemyId = enemy.Id;

        var ammoWeapon = new TestWeapon(new WeaponDefinition(
            "AmmoWeapon",
            10,
            0,
            new WeaponRange(0, 3, 6, 9),
            WeaponType.Ballistic,
            100,
            WeaponComponentType: MakaMekComponent.AC5,
            AmmoComponentType: MakaMekComponent.ISAmmoAC5));

        var energyWeapon = new TestWeapon(new WeaponDefinition(
            "EnergyWeapon",
            5,
            0,
            new WeaponRange(0, 3, 6, 9),
            WeaponType.Energy,
            100,
            WeaponComponentType: MakaMekComponent.MediumLaser));

        attacker.GetRemainingAmmoShots(ammoWeapon).Returns(1);

        _tacticalEvaluator.EvaluateTargets(attacker, Arg.Any<MovementPath>(),
                Arg.Any<IReadOnlyList<IUnit>>(),
                Arg.Any<ITurnState>())
            .Returns([
                new TargetEvaluationData
                {
                    TargetId = enemyId,
                    ConfigurationScores =
                    [
                        new WeaponConfigurationEvaluationData
                        {
                            Configuration = new WeaponConfiguration { Type = WeaponConfigurationType.None, Value = 0 },
                            Score = 10,
                            ViableWeapons =
                            [
                                new WeaponEvaluationData { Weapon = ammoWeapon, HitProbability = 0.8 },
                                new WeaponEvaluationData { Weapon = energyWeapon, HitProbability = 0.6 },
                            ]
                        }
                    ]
                }
            ]);

        WeaponAttackDeclarationCommand capturedCommand = default;
        var commandCaptured = false;
        await _clientGame.DeclareWeaponAttack(Arg.Do<WeaponAttackDeclarationCommand>(cmd =>
        {
            capturedCommand = cmd;
            commandCaptured = true;
        }));

        await _sut.MakeDecision(_player, _turnState);

        commandCaptured.ShouldBeTrue();
        capturedCommand.UnitId.ShouldBe(attacker.Id);
        capturedCommand.WeaponTargets.Count.ShouldBe(2);
        capturedCommand.WeaponTargets.Select(wt => wt.Weapon.Name).ShouldBe(["AmmoWeapon", "EnergyWeapon"]);
    }

    [Fact]
    public async Task MakeDecision_WhenHitProbabilitySame_ShouldPreferAmmoWeaponWithMoreRemainingShots()
    {
        var attacker = CreateMockUnit(canFireWeapons: true, hasDeclaredWeaponAttack: false,
            position: new HexPosition(new HexCoordinates(1, 1), HexDirection.Top));
        attacker.GetProjectedHeatValue(_clientGame.RulesProvider).Returns(0);
        attacker.HeatDissipation.Returns(0);
        _player.AliveUnits.Returns([attacker]);

        var enemy = CreateMockUnit(canFireWeapons: true, hasDeclaredWeaponAttack: false,
            position: new HexPosition(new HexCoordinates(1, 4), HexDirection.Top),
            isDeployed: true,
            name: "Enemy");
        var enemyPlayer = Substitute.For<IPlayer>();
        enemyPlayer.Id.Returns(Guid.NewGuid());
        enemyPlayer.AliveUnits.Returns([enemy]);

        _clientGame.Players.Returns([_player, enemyPlayer]);

        var enemyId = enemy.Id;

        var lowAmmoWeapon = new TestWeapon(new WeaponDefinition(
            "LowAmmoWeapon",
            10,
            0,
            new WeaponRange(0, 3, 6, 9),
            WeaponType.Ballistic,
            100,
            WeaponComponentType: MakaMekComponent.AC5,
            AmmoComponentType: MakaMekComponent.ISAmmoAC5));

        var highAmmoWeapon = new TestWeapon(new WeaponDefinition(
            "HighAmmoWeapon",
            10,
            0,
            new WeaponRange(0, 3, 6, 9),
            WeaponType.Ballistic,
            100,
            WeaponComponentType: MakaMekComponent.AC5,
            AmmoComponentType: MakaMekComponent.ISAmmoAC5));

        attacker.GetRemainingAmmoShots(lowAmmoWeapon).Returns(1);
        attacker.GetRemainingAmmoShots(highAmmoWeapon).Returns(20);

        _tacticalEvaluator.EvaluateTargets(attacker, Arg.Any<MovementPath>(),
                Arg.Any<IReadOnlyList<IUnit>>(),
                Arg.Any<ITurnState>())
            .Returns([
                new TargetEvaluationData
                {
                    TargetId = enemyId,
                    ConfigurationScores =
                    [
                        new WeaponConfigurationEvaluationData
                        {
                            Configuration = new WeaponConfiguration { Type = WeaponConfigurationType.None, Value = 0 },
                            Score = 10,
                            ViableWeapons =
                            [
                                new WeaponEvaluationData { Weapon = lowAmmoWeapon, HitProbability = 0.3 },
                                new WeaponEvaluationData { Weapon = highAmmoWeapon, HitProbability = 0.3 },
                            ]
                        }
                    ]
                }
            ]);

        WeaponAttackDeclarationCommand capturedCommand = default;
        var commandCaptured = false;
        await _clientGame.DeclareWeaponAttack(Arg.Do<WeaponAttackDeclarationCommand>(cmd =>
        {
            capturedCommand = cmd;
            commandCaptured = true;
        }));

        await _sut.MakeDecision(_player, _turnState);

        commandCaptured.ShouldBeTrue();
        capturedCommand.UnitId.ShouldBe(attacker.Id);
        capturedCommand.WeaponTargets.Count.ShouldBe(1);
        capturedCommand.WeaponTargets.Select(wt => wt.Weapon.Name).ShouldBe(["HighAmmoWeapon"]);
    }

    [Fact]
    public async Task MakeDecision_WhenSkipTurnHasNoUnits_ShouldRethrowBotDecisionException()
    {
        _player.AliveUnits.Returns([]);
        _clientGame.Players.Returns([_player]);

        var exception = await Should.ThrowAsync<BotDecisionException>(async () =>
        {
            await _sut.MakeDecision(_player, _turnState);
        });

        exception.DecisionEngineType.ShouldBe(nameof(WeaponsEngine));
        exception.PlayerId.ShouldBe(_player.Id);
    }

    [Fact]
    public async Task MakeDecision_WhenUnexpectedException_ShouldSkipTurn()
    {
        var attacker = CreateMockUnit(canFireWeapons: true, hasDeclaredWeaponAttack: false,
            position: new HexPosition(new HexCoordinates(1, 1), HexDirection.Top));
        _player.AliveUnits.Returns([attacker]);

        _clientGame.Players.Returns([_player]);

        _tacticalEvaluator.EvaluateTargets(attacker, Arg.Any<MovementPath>(),
                Arg.Any<IReadOnlyList<IUnit>>(), Arg.Any<ITurnState>())
            .Returns(_ => throw new InvalidOperationException("Unexpected"));

        WeaponAttackDeclarationCommand capturedCommand = default;
        var commandCaptured = false;
        await _clientGame.DeclareWeaponAttack(Arg.Do<WeaponAttackDeclarationCommand>(cmd =>
        {
            capturedCommand = cmd;
            commandCaptured = true;
        }));

        await _sut.MakeDecision(_player, _turnState);

        commandCaptured.ShouldBeTrue();
        capturedCommand.UnitId.ShouldBe(attacker.Id);
        capturedCommand.WeaponTargets.Count.ShouldBe(0);
    }
    
    [Fact]
    public async Task MakeDecision_WhenAttackerHasMovementPath_ShouldUseActualPath()
    {
        var position = new HexPosition(new HexCoordinates(1, 1), HexDirection.Top);
        var pathPosition = new HexPosition(new HexCoordinates(1, 2), HexDirection.Top);
        var movementPath = MovementPath.CreateSingleSegmentPath(pathPosition); 
        var attacker = CreateMockUnit(canFireWeapons: true, hasDeclaredWeaponAttack: false, position: position);
        attacker.MovementTaken.Returns(movementPath);
    
        _player.AliveUnits.Returns([attacker]);
        _clientGame.Players.Returns([_player]);
        _tacticalEvaluator.EvaluateTargets(attacker, Arg.Any<MovementPath>(), 
                Arg.Any<IReadOnlyList<IUnit>>(),
                Arg.Any<ITurnState>())
            .Returns([]);
    
        await _sut.MakeDecision(_player, _turnState);

        _tacticalEvaluator.Received(1).EvaluateTargets(
            attacker,
            Arg.Is<MovementPath>(p => p == movementPath),
            Arg.Any<IReadOnlyList<IUnit>>(),
            Arg.Any<ITurnState>());
    }

    [Fact]
    public async Task MakeDecision_WhenTorsoConfigurationNeeded_ShouldSendConfigurationCommand()
    {
        var attacker = CreateMockUnit(canFireWeapons: true, hasDeclaredWeaponAttack: false,
            position: new HexPosition(new HexCoordinates(1, 1), HexDirection.Top));
        _player.AliveUnits.Returns([attacker]);

        var enemy = CreateMockUnit(canFireWeapons: true, hasDeclaredWeaponAttack: false,
            position: new HexPosition(new HexCoordinates(1, 4), HexDirection.Top),
            isDeployed: true,
            name: "Enemy");
        var enemyPlayer = Substitute.For<IPlayer>();
        enemyPlayer.Id.Returns(Guid.NewGuid());
        enemyPlayer.AliveUnits.Returns([enemy]);

        _clientGame.Players.Returns([_player, enemyPlayer]);

        var enemyId = enemy.Id;
        var torsoConfig = new WeaponConfiguration { Type = WeaponConfigurationType.TorsoRotation, Value = 1 };

        _tacticalEvaluator.EvaluateTargets(attacker, Arg.Any<MovementPath>(),
                Arg.Any<IReadOnlyList<IUnit>>(),
                Arg.Any<ITurnState>())
            .Returns([
                new TargetEvaluationData
                {
                    TargetId = enemyId,
                    ConfigurationScores =
                    [
                        new WeaponConfigurationEvaluationData
                        {
                            Configuration = torsoConfig,
                            Score = 15.5,
                            ViableWeapons = []
                        }
                    ]
                }
            ]);

        attacker.IsWeaponConfigurationApplied(torsoConfig).Returns(false);

        WeaponConfigurationCommand capturedCommand = default;
        var commandCaptured = false;
        await _clientGame.ConfigureUnitWeapons(Arg.Do<WeaponConfigurationCommand>(cmd =>
        {
            capturedCommand = cmd;
            commandCaptured = true;
        }));

        await _sut.MakeDecision(_player, _turnState);

        commandCaptured.ShouldBeTrue();
        capturedCommand.GameOriginId.ShouldBe(_clientGame.Id);
        capturedCommand.PlayerId.ShouldBe(_player.Id);
        capturedCommand.UnitId.ShouldBe(attacker.Id);
        capturedCommand.Configuration.ShouldBe(torsoConfig);

        await _clientGame.DidNotReceive().DeclareWeaponAttack(Arg.Any<WeaponAttackDeclarationCommand>());
    }
    
    [Fact]
    public async Task MakeDecision_WhenTorsoConfigurationApplied_ShouldSendWeaponDeclarationCommand()
    {
        var attacker = CreateMockUnit(canFireWeapons: true, hasDeclaredWeaponAttack: false,
            position: new HexPosition(new HexCoordinates(1, 1), HexDirection.Top));
        _player.AliveUnits.Returns([attacker]);

        var enemy = CreateMockUnit(canFireWeapons: true, hasDeclaredWeaponAttack: false,
            position: new HexPosition(new HexCoordinates(1, 4), HexDirection.Top),
            isDeployed: true,
            name: "Enemy");
        var enemyPlayer = Substitute.For<IPlayer>();
        enemyPlayer.Id.Returns(Guid.NewGuid());
        enemyPlayer.AliveUnits.Returns([enemy]);

        _clientGame.Players.Returns([_player, enemyPlayer]);

        var enemyId = enemy.Id;
        var torsoConfig = new WeaponConfiguration { Type = WeaponConfigurationType.TorsoRotation, Value = 1 };

        _tacticalEvaluator.EvaluateTargets(attacker, Arg.Any<MovementPath>(),
                Arg.Any<IReadOnlyList<IUnit>>(), Arg.Any<ITurnState>())
            .Returns([
                new TargetEvaluationData
                {
                    TargetId = enemyId,
                    ConfigurationScores =
                    [
                        new WeaponConfigurationEvaluationData
                        {
                            Configuration = torsoConfig,
                            Score = 15.5,
                            ViableWeapons = []
                        }
                    ]
                }
            ]);

        attacker.IsWeaponConfigurationApplied(torsoConfig).Returns(true);

        WeaponAttackDeclarationCommand capturedCommand = default;
        var commandCaptured = false;
        await _clientGame.DeclareWeaponAttack(Arg.Do<WeaponAttackDeclarationCommand>(cmd =>
        {
            capturedCommand = cmd;
            commandCaptured = true;
        }));

        await _sut.MakeDecision(_player, _turnState);

        commandCaptured.ShouldBeTrue();
        capturedCommand.UnitId.ShouldBe(attacker.Id);
        capturedCommand.WeaponTargets.Count.ShouldBe(0);
    }

    private static IUnit CreateMockUnit(
        bool canFireWeapons,
        bool hasDeclaredWeaponAttack,
        HexPosition? position,
        bool isDeployed = true,
        Guid? id = null,
        string? name = null,
        bool hasPendingMovementAttack = false)
    {
        var unit = Substitute.For<IUnit>();
        unit.Id.Returns(id ?? Guid.NewGuid());
        unit.Name.Returns(name ?? "Unit");
        unit.CanFireWeapons.Returns(canFireWeapons);
        unit.HasDeclaredWeaponAttack.Returns(hasDeclaredWeaponAttack);
        unit.HasPendingMovementAttack.Returns(hasPendingMovementAttack);
        unit.IsDeployed.Returns(isDeployed);
        unit.Position.Returns(position);
        unit.MovementTaken.Returns((MovementPath?)null);
        return unit;
    }

    [Fact]
    public async Task MakeDecision_WhenTheUnitHasAPendingMovementAttack_DeclaresAnEmptyAttack()
    {
        // Arrange - a charging unit cannot fire, so the bot skips its weapons step
        var attacker = CreateMockUnit(canFireWeapons: true, hasDeclaredWeaponAttack: false,
            position: new HexPosition(new HexCoordinates(1, 1), HexDirection.Top),
            hasPendingMovementAttack: true);
        _player.AliveUnits.Returns([attacker]);
        _clientGame.Players.Returns([_player]);
        WeaponAttackDeclarationCommand capturedCommand = default;
        var commandCaptured = false;
        await _clientGame.DeclareWeaponAttack(Arg.Do<WeaponAttackDeclarationCommand>(cmd =>
        {
            capturedCommand = cmd;
            commandCaptured = true;
        }));

        // Act
        await _sut.MakeDecision(_player, _turnState);

        // Assert
        commandCaptured.ShouldBeTrue();
        capturedCommand.UnitId.ShouldBe(attacker.Id);
        capturedCommand.WeaponTargets.ShouldBeEmpty();
        _tacticalEvaluator.DidNotReceive().EvaluateTargets(
            Arg.Any<IUnit>(), Arg.Any<MovementPath>(), Arg.Any<IReadOnlyList<IUnit>>(), Arg.Any<ITurnState>());
    }

    [Fact]
    public async Task MakeDecision_OnEachTurnStep_SkipsEveryNonFiringUnitExactlyOnce()
    {
        // Arrange - replay of the weapons-phase stall: the bot is activated once per unit, and every
        // accepted "no attack" comes back from the server and marks the unit as declared
        var position = new HexPosition(new HexCoordinates(1, 1), HexDirection.Top);
        var first = CreateMockUnit(canFireWeapons: false, hasDeclaredWeaponAttack: false, position: position);
        var second = CreateMockUnit(canFireWeapons: false, hasDeclaredWeaponAttack: false, position: position);
        _player.AliveUnits.Returns([first, second]);
        _clientGame.DeclareWeaponAttack(Arg.Any<WeaponAttackDeclarationCommand>()).Returns(call =>
        {
            var unitId = call.Arg<WeaponAttackDeclarationCommand>().UnitId;
            new[] { first, second }.Single(unit => unit.Id == unitId).HasDeclaredWeaponAttack.Returns(true);
            return true;
        });

        // Act - one decision per turn step
        await _sut.MakeDecision(_player, _turnState);
        await _sut.MakeDecision(_player, _turnState);

        // Assert - no duplicate: each unit skips once, with no targets
        await _clientGame.Received(2).DeclareWeaponAttack(Arg.Any<WeaponAttackDeclarationCommand>());
        await _clientGame.Received(1).DeclareWeaponAttack(Arg.Is<WeaponAttackDeclarationCommand>(cmd =>
            cmd.UnitId == first.Id && cmd.WeaponTargets.Count == 0));
        await _clientGame.Received(1).DeclareWeaponAttack(Arg.Is<WeaponAttackDeclarationCommand>(cmd =>
            cmd.UnitId == second.Id && cmd.WeaponTargets.Count == 0));
    }

    [Fact]
    public async Task MakeDecision_WhenPhaseActiveUnitIdSet_ShouldSelectThatUnit()
    {
        // 1. Setup multiple units
        // Normally the first unit is selected
        var unit1 = CreateMockUnit(canFireWeapons: true, hasDeclaredWeaponAttack: false,
            position: new HexPosition(new HexCoordinates(1, 1), HexDirection.Top), id: Guid.NewGuid(), name: "Unit1");
        var unit2 = CreateMockUnit(canFireWeapons: true, hasDeclaredWeaponAttack: false,
            position: new HexPosition(new HexCoordinates(1, 2), HexDirection.Top), id: Guid.NewGuid(), name: "Unit2");
            
        _player.AliveUnits.Returns([unit1, unit2]);
        _clientGame.Players.Returns([_player]);

        // 2. Set turn state with PhaseActiveUnitId pointing to Unit2
        var turnState = new TurnState(_clientGame.Id, _clientGame.Turn)
        {
            PhaseActiveUnitId = unit2.Id
        };

        // 3. Mock evaluation to return something valid for Unit2 so it doesn't skip
        _tacticalEvaluator.EvaluateTargets(unit2, Arg.Any<MovementPath>(), 
                Arg.Any<IReadOnlyList<IUnit>>(),
                Arg.Any<ITurnState>())
            .Returns([]); // Return empty list -> declares empty attack (sufficient to verify selection)

        WeaponAttackDeclarationCommand capturedCommand = default;
        var commandCaptured = false;
        await _clientGame.DeclareWeaponAttack(Arg.Do<WeaponAttackDeclarationCommand>(cmd =>
        {
            capturedCommand = cmd;
            commandCaptured = true;
        }));

        // Act
        await _sut.MakeDecision(_player, turnState);

        // Assert
        commandCaptured.ShouldBeTrue();
        capturedCommand.UnitId.ShouldBe(unit2.Id);
    }

    private class TestWeapon(WeaponDefinition definition) : Weapon(definition);
}
