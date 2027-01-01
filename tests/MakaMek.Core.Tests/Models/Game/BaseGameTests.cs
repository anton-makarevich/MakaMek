using System.Reflection;
using Microsoft.Extensions.Logging;
using NSubstitute;
using Sanet.Localization;
using Sanet.MakaMek.Core.Data.Game;
using Sanet.MakaMek.Core.Data.Game.Commands;
using Sanet.MakaMek.Core.Data.Game.Commands.Client;
using Sanet.MakaMek.Core.Data.Game.Commands.Server;
using Sanet.MakaMek.Core.Data.Game.Mechanics;
using Sanet.MakaMek.Core.Data.Game.Mechanics.PhysicalAttacks;
using Sanet.MakaMek.Core.Data.Game.Mechanics.PilotingSkillRollContexts;
using Sanet.MakaMek.Core.Data.Units;
using Sanet.MakaMek.Core.Data.Units.Components;
using Sanet.MakaMek.Core.Models.Game;
using Sanet.MakaMek.Core.Models.Game.Dice;
using Sanet.MakaMek.Core.Models.Game.Mechanics;
using Sanet.MakaMek.Core.Models.Game.Mechanics.BattleValue;
using Sanet.MakaMek.Core.Models.Game.Mechanics.Mechs.Falling;
using Sanet.MakaMek.Core.Models.Game.Mechanics.PhysicalAttack;
using Sanet.MakaMek.Core.Models.Game.Phases;
using Sanet.MakaMek.Core.Models.Game.Players;
using Sanet.MakaMek.Core.Models.Game.Rules;
using Sanet.MakaMek.Core.Models.Units;
using Sanet.MakaMek.Core.Models.Units.Components.Internal;
using Sanet.MakaMek.Core.Models.Units.Components.Weapons;
using Sanet.MakaMek.Core.Models.Units.Components.Weapons.Energy;
using Sanet.MakaMek.Core.Models.Units.Mechs;
using Sanet.MakaMek.Core.Models.Units.Pilots;
using Sanet.MakaMek.Core.Services.Transport;
using Sanet.MakaMek.Core.Tests.Utils;
using Sanet.MakaMek.Core.Utils;
using Sanet.MakaMek.Map.Data;
using Sanet.MakaMek.Map.Factories;
using Sanet.MakaMek.Map.Generators;
using Sanet.MakaMek.Map.Models;
using Sanet.MakaMek.Map.Models.MovementCosts;
using Sanet.MakaMek.Map.Models.Terrains;
using Shouldly;

namespace Sanet.MakaMek.Core.Tests.Models.Game;

public sealed class BaseGameTests : BaseGame
{
    private static readonly IRulesProvider RulesProviderInstance = new TotalWarfareRulesProvider();
    private static readonly IComponentProvider ComponentProviderInstance = new ClassicBattletechComponentProvider();
    private static readonly IBattleMapFactory BattleMapFactory = new BattleMapFactory();
    private readonly ICommandPublisher _commandPublisher;
    public BaseGameTests() : base(RulesProviderInstance,
        new MechFactory(
            RulesProviderInstance,
            ComponentProviderInstance,
            Substitute.For<ILocalizationService>()),
        Substitute.For<ICommandPublisher>(),
        Substitute.For<IToHitCalculator>(),
        Substitute.For<IPilotingSkillCalculator>(),
        Substitute.For<IConsciousnessCalculator>(),
        Substitute.For<IHeatEffectsCalculator>(),
        Substitute.For<IBattleValueCalculator>(),
        new PhysicalAttackEligibility(),
        Substitute.For<IPhysicalAttackCalculator>(),
        Substitute.For<IMovementAttackValidator>(),
        Substitute.For<ILogger<BaseGame>>())
    {
        _commandPublisher = CommandPublisher;
        SetBattleMap(
            BattleMapFactory.GenerateMap(5, 5, new SingleTerrainGenerator(5, 5, new ClearTerrain())));
    }
    
    public bool IsDisposed => false;
    
    private static LocationHitData CreateHitDataForLocation(PartLocation partLocation,
        int damage,
        int[]? aimedShotRoll = null,
        int[]? locationRoll = null)
    {
        return new LocationHitData(
        [
            new LocationDamageData(partLocation,
                damage,
                0,
                false)
        ], aimedShotRoll??[], locationRoll??[], partLocation);
    }

    [Fact]
    public void AddPlayer_ShouldAddPlayer_WhenJoinGameCommandIsReceived()
    {
        // Arrange
        var joinCommand = new JoinGameCommand
        {
            PlayerId = Guid.NewGuid(),
            PlayerName = "Player1",
            GameOriginId = Guid.NewGuid(),
            Units =
            [
            ],
            Tint = "#FF0000",
            PilotAssignments = []
        };

        // Act
        OnPlayerJoined(joinCommand);

        // Assert
        Players.Count.ShouldBe(1);
        Players[0].ControlType.ShouldBe(PlayerControlType.Remote);
    }

    [Fact]
    public void New_ShouldHaveCorrectTurnAndPhase()
    {
        Turn.ShouldBe(1);
        TurnPhase.ShouldBe(PhaseNames.Start);
    }

    [Fact]
    public void TurnPhase_ShouldResetPhaseState_ForOutOfCommissionUnits()
    {
        var mechData = MechFactoryTests.CreateDummyMechData();
        mechData.Id = Guid.NewGuid();
        var joinCommand = new JoinGameCommand
        {
            PlayerId = Guid.NewGuid(),
            PlayerName = "Player1",
            GameOriginId = Guid.NewGuid(),
            Units = [mechData],
            Tint = "#FF0000",
            PilotAssignments = []
        };
        OnPlayerJoined(joinCommand).ShouldBeTrue();
        var unit = Players[0].Units[0];
        unit.AssignPilot(new MechWarrior("John", "Doe"));
        unit.Pilot!.Kill();
        unit.IsOutOfCommission.ShouldBeTrue();
        unit.ApplyDamage([CreateHitDataForLocation(PartLocation.CenterTorso, 1)], HitDirection.Front);
        unit.TotalPhaseDamage.ShouldBeGreaterThan(0);

        TurnPhase = PhaseNames.Movement;

        unit.TotalPhaseDamage.ShouldBe(0);
    }

    [Fact]
    public void SetBattleMap_AllowsRepeatedUpdates_WhileInStartPhase()
    {
        // Arrange
        var map1 = BattleMapFactory.GenerateMap(5, 5, new SingleTerrainGenerator(5, 5, new ClearTerrain()));
        var map2 = BattleMapFactory.GenerateMap(6, 6, new SingleTerrainGenerator(6, 6, new ClearTerrain()));

        // Act
        SetBattleMap(map1);
        SetBattleMap(map2);

        // Assert - the latest map wins while the game is still in the lobby
        BattleMap.ShouldBe(map2);
    }

    [Fact]
    public void SetBattleMap_IgnoresUpdates_AfterLeavingStartPhase()
    {
        // Arrange
        var map1 = BattleMapFactory.GenerateMap(5, 5, new SingleTerrainGenerator(5, 5, new ClearTerrain()));
        var map2 = BattleMapFactory.GenerateMap(6, 6, new SingleTerrainGenerator(6, 6, new ClearTerrain()));
        SetBattleMap(map1);

        // Act - the game has started, so late map updates must be rejected
        TurnPhase = PhaseNames.Deployment;
        SetBattleMap(map2);

        // Assert
        BattleMap.ShouldBe(map1);
    }

    [Fact]
    public void OnWeaponConfiguration_DoesNothing_WhenPlayerNotFound()
    {
        // Arrange
        var command = new WeaponConfigurationCommand
        {
            GameOriginId = Id,
            PlayerId = Guid.NewGuid(),
            UnitId = Guid.NewGuid(),
            Configuration = new WeaponConfiguration
            {
                Type = WeaponConfigurationType.TorsoRotation,
                Value = (int)HexDirection.Bottom
            }
        };

        // Act
        OnWeaponConfiguration(command);

        // Assert
        // No exception should be thrown
    }

    [Fact]
    public void OnWeaponConfiguration_DoesNothing_WhenUnitNotFound()
    {
        // Arrange
        var joinCommand = new JoinGameCommand
        {
            PlayerId = Guid.NewGuid(),
            PlayerName = "Player1",
            GameOriginId = Guid.NewGuid(),
            Units = [],
            Tint = "#FF0000",
            PilotAssignments = []
        };
        OnPlayerJoined(joinCommand);
        var player = Players.First();
        var command = new WeaponConfigurationCommand
        {
            GameOriginId = Id,
            PlayerId = player.Id,
            UnitId = Guid.NewGuid(),
            Configuration = new WeaponConfiguration
            {
                Type = WeaponConfigurationType.TorsoRotation,
                Value = (int)HexDirection.Bottom
            }
        };

        // Act
        OnWeaponConfiguration(command);

        // Assert
        // No exception should be thrown
    }

    [Fact]
    public void OnMechFalling_DoesNothing_WhenNoDamageData()
    {
        // Arrange
        var joinCommand = new JoinGameCommand
        {
            PlayerId = Guid.NewGuid(),
            PlayerName = "Player1",
            GameOriginId = Guid.NewGuid(),
            Units = [MechFactoryTests.CreateDummyMechData()],
            Tint = "#FF0000",
            PilotAssignments = []
        };
        OnPlayerJoined(joinCommand);
        var command = new MechFallCommand
        {
            GameOriginId = Id,
            UnitId = Guid.NewGuid(),
            DamageData = null
        };

        // Act
        OnMechFalling(command);

        // Assert
        // No exception should be thrown
    }

    [Fact]
    public void OnWeaponConfiguration_RotatesTorso_WhenConfigurationIsTorsoRotation()
    {
        // Arrange
        var joinCommand = new JoinGameCommand
        {
            PlayerId = Guid.NewGuid(),
            PlayerName = "Player1",
            GameOriginId = Guid.NewGuid(),
            Units = [MechFactoryTests.CreateDummyMechData()],
            Tint = "#FF0000",
            PilotAssignments = []
        };
        OnPlayerJoined(joinCommand);
        var player = Players.First();
        var mech = player.Units.First() as Mech;
        mech?.Deploy(new HexPosition(new HexCoordinates(3, 3), HexDirection.BottomLeft), null);

        var command = new WeaponConfigurationCommand
        {
            GameOriginId = Id,
            PlayerId = player.Id,
            UnitId = mech!.Id,
            Configuration = new WeaponConfiguration
            {
                Type = WeaponConfigurationType.TorsoRotation,
                Value = (int)HexDirection.Bottom
            }
        };

        // Act
        OnWeaponConfiguration(command);

        // Assert
        mech.TorsoDirection.ShouldBe(HexDirection.Bottom);
    }

    [Fact]
    public void OnWeaponsAttack_DoesNothing_WhenPlayerNotFound()
    {
        // Arrange
        var command = new WeaponAttackDeclarationCommand
        {
            GameOriginId = Id,
            PlayerId = Guid.NewGuid(),
            UnitId = Guid.NewGuid(),
            WeaponTargets = []
        };

        // Act
        OnWeaponsAttack(command);

        // Assert
        // No exception should be thrown
    }

    [Fact]
    public void OnWeaponsAttack_DoesNothing_WhenAttackerNotFound()
    {
        // Arrange
        var joinCommand = new JoinGameCommand
        {
            PlayerId = Guid.NewGuid(),
            PlayerName = "Player1",
            GameOriginId = Guid.NewGuid(),
            Units = [],
            Tint = "#FF0000",
            PilotAssignments = []
        };
        OnPlayerJoined(joinCommand);
        var player = Players.First();

        var command = new WeaponAttackDeclarationCommand
        {
            GameOriginId = Id,
            PlayerId = player.Id,
            UnitId = Guid.NewGuid(),
            WeaponTargets = []
        };

        // Act
        OnWeaponsAttack(command);

        // Assert
        // No exception should be thrown
    }

    [Fact]
    public void OnWeaponsAttack_ShouldPreserveFirstDeclaration_WhenCalledAgain()
    {
        // Arrange
        // Add attacker player and unit
        var attackerPlayerId = Guid.NewGuid();
        var attackerUnitData = MechFactoryTests.CreateDummyMechData();
        attackerUnitData.Id = Guid.NewGuid();
        var attackerJoinCommand = new JoinGameCommand
        {
            PlayerId = attackerPlayerId,
            PlayerName = "Attacker",
            GameOriginId = Guid.NewGuid(),
            Units = [attackerUnitData],
            Tint = "#FF0000",
            PilotAssignments = []
        };
        OnPlayerJoined(attackerJoinCommand);
        var attackerPlayer = Players.First(p => p.Id == attackerPlayerId);
        var attackerMech = attackerPlayer.Units[0] as Mech;
        attackerMech!.Parts[PartLocation.RightArm].TryAddComponent(new MediumLaser()).ShouldBeTrue();
        attackerMech.AssignPilot(new MechWarrior("John", "Doe"));
        attackerMech.Deploy(new HexPosition(new HexCoordinates(1, 1), HexDirection.Bottom), null);

        // Add a target player and unit
        var targetPlayerId = Guid.NewGuid();
        var targetUnitData = MechFactoryTests.CreateDummyMechData();
        targetUnitData.Id = Guid.NewGuid();
        var targetJoinCommand = new JoinGameCommand
        {
            PlayerId = targetPlayerId,
            PlayerName = "Target",
            GameOriginId = Guid.NewGuid(),
            Units = [targetUnitData],
            Tint = "#00FF00",
            PilotAssignments = []
        };
        OnPlayerJoined(targetJoinCommand);
        var targetPlayer = Players.First(p => p.Id == targetPlayerId);
        var targetMech = targetPlayer.Units.First() as Mech;
        targetMech!.Deploy(new HexPosition(new HexCoordinates(1, 2), HexDirection.Top), null);

        // Get a weapon from the attacker mech
        var weapon = attackerMech.GetComponentsAtLocation<Weapon>(PartLocation.RightArm).FirstOrDefault();
        weapon.ShouldNotBeNull();

        // Create the attack command
        var command = new WeaponAttackDeclarationCommand
        {
            GameOriginId = Id,
            PlayerId = attackerPlayerId,
            UnitId = attackerMech.Id,
            WeaponTargets =
            [
                new WeaponTargetData
                {
                    Weapon = weapon.ToData(),
                    TargetId = targetMech.Id,
                    IsPrimaryTarget = true
                }
            ]
        };

        // Act
        OnWeaponsAttack(command);
        OnWeaponsAttack(command with { WeaponTargets = [] });

        // Assert
        attackerMech.HasDeclaredWeaponAttack.ShouldBeTrue();
        attackerMech.DeclaredWeaponTargets.ShouldNotBeNull();
        attackerMech.DeclaredWeaponTargets.Count.ShouldBe(1);
        attackerMech.DeclaredWeaponTargets[0].TargetId.ShouldBe(targetMech.Id);
    }

    [Fact]
    public void OnPhysicalAttackResolution_WithARearDamageDirection_AppliesDamageToRearArmor()
    {
        // Arrange: a prone target hit by a DFA from the front still takes rear-column damage.
        var attackerPlayerId = Guid.NewGuid();
        var attackerUnitData = MechFactoryTests.CreateDummyMechData();
        attackerUnitData.Id = Guid.NewGuid();
        OnPlayerJoined(new JoinGameCommand
        {
            PlayerId = attackerPlayerId,
            PlayerName = "Attacker",
            GameOriginId = Guid.NewGuid(),
            Units = [attackerUnitData],
            Tint = "#FF0000",
            PilotAssignments = []
        });
        var attackerMech = Players.First(p => p.Id == attackerPlayerId).Units[0];

        var targetPlayerId = Guid.NewGuid();
        var targetUnitData = MechFactoryTests.CreateDummyMechData();
        targetUnitData.Id = Guid.NewGuid();
        OnPlayerJoined(new JoinGameCommand
        {
            PlayerId = targetPlayerId,
            PlayerName = "Target",
            GameOriginId = Guid.NewGuid(),
            Units = [targetUnitData],
            Tint = "#00FF00",
            PilotAssignments = []
        });
        var targetMech = (Mech)Players.First(p => p.Id == targetPlayerId).Units[0];
        targetMech.SetProne(HexDirection.Top);
        var torso = (Torso)targetMech.Parts[PartLocation.CenterTorso];
        var frontBefore = torso.CurrentArmor;
        var rearBefore = torso.CurrentRearArmor;

        var command = new PhysicalAttackResolutionCommand
        {
            ResolutionId = Guid.NewGuid(),
            GameOriginId = Id,
            PlayerId = attackerPlayerId,
            AttackerId = attackerMech.Id,
            TargetId = targetMech.Id,
            ResolutionData = new PhysicalAttackResolutionData(
                PhysicalAttackType.DFA,
                null,
                5,
                new AttackResolutionData(
                    7,
                    [new DiceResult(3), new DiceResult(4)],
                    true,
                    HitDirection.Front,
                    0,
                    new AttackHitLocationsData(
                        [CreateHitDataForLocation(PartLocation.CenterTorso, 5)], 5, [], 0),
                    DamageDirection: HitDirection.Rear),
                [],
                Dfa: new DfaResolutionData(DfaOutcome.Hit, OriginalTargetId: targetMech.Id))
        };

        // Act
        OnPhysicalAttackResolution(command);

        // Assert
        torso.CurrentRearArmor.ShouldBe(rearBefore - 5);
        torso.CurrentArmor.ShouldBe(frontBefore);
    }

    [Fact]
    public void OnPhysicalAttackResolution_WhenTheResolutionDestroysTheTarget_MarksTheTargetDestroyed()
    {
        // Arrange: a DFA whose target cannot be displaced is destroyed by the server and the
        // destruction travels on the resolution metadata, without damage hit locations.
        var attackerPlayerId = Guid.NewGuid();
        var attackerUnitData = MechFactoryTests.CreateDummyMechData();
        attackerUnitData.Id = Guid.NewGuid();
        OnPlayerJoined(new JoinGameCommand
        {
            PlayerId = attackerPlayerId,
            PlayerName = "Attacker",
            GameOriginId = Guid.NewGuid(),
            Units = [attackerUnitData],
            Tint = "#FF0000",
            PilotAssignments = []
        });
        var attackerMech = Players.First(p => p.Id == attackerPlayerId).Units[0];

        var targetPlayerId = Guid.NewGuid();
        var targetUnitData = MechFactoryTests.CreateDummyMechData();
        targetUnitData.Id = Guid.NewGuid();
        OnPlayerJoined(new JoinGameCommand
        {
            PlayerId = targetPlayerId,
            PlayerName = "Target",
            GameOriginId = Guid.NewGuid(),
            Units = [targetUnitData],
            Tint = "#00FF00",
            PilotAssignments = []
        });
        var targetMech = Players.First(p => p.Id == targetPlayerId).Units[0];

        var command = new PhysicalAttackResolutionCommand
        {
            ResolutionId = Guid.NewGuid(),
            GameOriginId = Id,
            PlayerId = attackerPlayerId,
            AttackerId = attackerMech.Id,
            TargetId = targetMech.Id,
            ResolutionData = new PhysicalAttackResolutionData(
                PhysicalAttackType.DFA,
                null,
                5,
                new AttackResolutionData(
                    7,
                    [new DiceResult(3), new DiceResult(4)],
                    true,
                    HitDirection.Front,
                    0,
                    UnitDestroyed: true),
                [],
                Dfa: new DfaResolutionData(DfaOutcome.Hit, OriginalTargetId: targetMech.Id))
        };

        // Act
        OnPhysicalAttackResolution(command);

        // Assert
        targetMech.IsDestroyed.ShouldBeTrue();
    }

    [Fact]
    public void OnWeaponsAttack_ShouldHandleMultipleTargets()
    {
        // Arrange
        // Add attacker player and unit
        var attackerPlayerId = Guid.NewGuid();
        var attackerUnitData = MechFactoryTests.CreateDummyMechData();
        attackerUnitData.Id = Guid.NewGuid();
        var attackerJoinCommand = new JoinGameCommand
        {
            PlayerId = attackerPlayerId,
            PlayerName = "Attacker",
            GameOriginId = Guid.NewGuid(),
            Units = [attackerUnitData],
            Tint = "#FF0000",
            PilotAssignments = []
        };
        OnPlayerJoined(attackerJoinCommand);
        var attackerPlayer = Players.First(p => p.Id == attackerPlayerId);
        var attackerMech = attackerPlayer.Units.First() as Mech;
        attackerMech!.Parts[PartLocation.RightArm].TryAddComponent(new MediumLaser()).ShouldBeTrue();
        attackerMech.Parts[PartLocation.LeftArm].TryAddComponent(new MediumLaser()).ShouldBeTrue();
        attackerMech.AssignPilot(new MechWarrior("John", "Doe"));
        attackerMech.Deploy(new HexPosition(new HexCoordinates(1, 1), HexDirection.Bottom), null);

        // Add first target player and unit
        var targetPlayerId1 = Guid.NewGuid();
        var targetUnitData1 = MechFactoryTests.CreateDummyMechData();
        targetUnitData1.Id = Guid.NewGuid();
        var targetUnitData2 = MechFactoryTests.CreateDummyMechData();
        targetUnitData2.Id = Guid.NewGuid();
        var targetJoinCommand1 = new JoinGameCommand
        {
            PlayerId = targetPlayerId1,
            PlayerName = "Target1",
            GameOriginId = Guid.NewGuid(),
            Units = [targetUnitData1, targetUnitData2],
            Tint = "#00FF00",
            PilotAssignments = []
        };
        OnPlayerJoined(targetJoinCommand1);
        var targetPlayer = Players.First(p => p.Id == targetPlayerId1);
        var targetMech1 = targetPlayer.Units[0] as Mech;
        targetMech1!.Deploy(new HexPosition(new HexCoordinates(1, 2), HexDirection.Top), null);
        var targetMech2 = targetPlayer.Units[1] as Mech;
        targetMech2!.Deploy(new HexPosition(new HexCoordinates(1, 3), HexDirection.Top), null);

        // Get weapons from the attacker mech
        var rightArmWeapon = attackerMech.GetComponentsAtLocation<Weapon>(PartLocation.RightArm).FirstOrDefault();
        var leftArmWeapon = attackerMech.GetComponentsAtLocation<Weapon>(PartLocation.LeftArm).FirstOrDefault();
        rightArmWeapon.ShouldNotBeNull();
        leftArmWeapon.ShouldNotBeNull();

        // Create the attack command
        var command = new WeaponAttackDeclarationCommand
        {
            GameOriginId = Id,
            PlayerId = attackerPlayerId,
            UnitId = attackerMech.Id,
            WeaponTargets =
            [
                new WeaponTargetData
                {
                    Weapon = rightArmWeapon.ToData(),
                    TargetId = targetMech1.Id,
                    IsPrimaryTarget = true
                },
                new WeaponTargetData
                {
                    Weapon = leftArmWeapon.ToData(),
                    TargetId = targetMech2.Id,
                    IsPrimaryTarget = true
                }
            ]
        };

        // Act
        OnWeaponsAttack(command);

        // Assert
        attackerMech.HasDeclaredWeaponAttack.ShouldBeTrue();
        attackerMech.DeclaredWeaponTargets.ShouldNotBeNull();
        attackerMech.DeclaredWeaponTargets.Count.ShouldBe(2);
    }

    [Fact]
    public void OnWeaponsAttackResolution_DoesNothing_WhenTargetNotFound()
    {
        // Arrange
        var command = new WeaponAttackResolutionCommand
        {
            ResolutionId = Guid.NewGuid(),
            GameOriginId = Id,
            PlayerId = Guid.NewGuid(),
            AttackerId = Guid.NewGuid(),
            TargetId = Guid.NewGuid(),
            WeaponData = new ComponentData
            {
                Name = "Test Weapon",
                Type = MakaMekComponent.MachineGun,
                Assignments = [new LocationSlotAssignment(PartLocation.RightArm, 0, 2)]
            },
            ResolutionData = new AttackResolutionData(
                10,
                [],
                true,
                HitDirection.Front,
                0,
                new AttackHitLocationsData([], 0, [], 0))
        };

        // Act & Assert
        // No exception should be thrown
        var action = () => OnWeaponsAttackResolution(command);
        action.ShouldNotThrow();
    }

    [Fact]
    public void OnWeaponsAttackResolution_DoesNotApplyDamage_WhenAttackMissed()
    {
        // Arrange
        // Add target player and unit
        var targetPlayerId = Guid.NewGuid();
        var targetUnitData = MechFactoryTests.CreateDummyMechData();
        targetUnitData.Id = Guid.NewGuid();
        var targetJoinCommand = new JoinGameCommand
        {
            PlayerId = targetPlayerId,
            PlayerName = "Target",
            GameOriginId = Guid.NewGuid(),
            Units = [targetUnitData],
            Tint = "#00FF00",
            PilotAssignments = []
        };
        OnPlayerJoined(targetJoinCommand);
        var targetPlayer = Players.First(p => p.Id == targetPlayerId);
        var targetMech = targetPlayer.Units[0] as Mech;
        targetMech!.Deploy(new HexPosition(new HexCoordinates(1, 2), HexDirection.Top), null);

        // Create hit locations data
        var hitLocations = new List<LocationHitData>
        {
            CreateHitDataForLocation(PartLocation.CenterTorso, 5, [],[]),
            CreateHitDataForLocation(PartLocation.LeftArm, 3, [],[])
        };

        // Create the attack resolution command with IsHit = false
        var command = new WeaponAttackResolutionCommand
        {
            ResolutionId = Guid.NewGuid(),
            GameOriginId = Id,
            PlayerId = Guid.NewGuid(),
            AttackerId = Guid.NewGuid(),
            TargetId = targetMech.Id,
            WeaponData = new ComponentData
            {
                Name = "Test Weapon",
                Type = MakaMekComponent.MachineGun,
                Assignments = [new LocationSlotAssignment(PartLocation.RightArm, 0, 2)]
            },
            ResolutionData = new AttackResolutionData(
                10,
                [],
                false, // Attack missed
                HitDirection.Front,
                0,
                new AttackHitLocationsData(hitLocations, 8, [], 0))
        };

        // Get initial armor values for verification
        var centerTorsoPart = targetMech.Parts[PartLocation.CenterTorso];
        var leftArmPart = targetMech.Parts[PartLocation.LeftArm];
        var initialCenterTorsoArmor = centerTorsoPart.CurrentArmor;
        var initialLeftArmArmor = leftArmPart.CurrentArmor;

        // Act
        OnWeaponsAttackResolution(command);

        // Assert
        // Verify that armor was not reduced
        centerTorsoPart.CurrentArmor.ShouldBe(initialCenterTorsoArmor);
        leftArmPart.CurrentArmor.ShouldBe(initialLeftArmArmor);
    }

    [Fact]
    public void OnWeaponsAttackResolution_DoesNothing_WhenAttackerNotFound()
    {
        // Arrange
        // Add target player and unit
        var targetPlayerId = Guid.NewGuid();
        var targetUnitData = MechFactoryTests.CreateDummyMechData();
        targetUnitData.Id = Guid.NewGuid();
        var targetJoinCommand = new JoinGameCommand
        {
            PlayerId = targetPlayerId,
            PlayerName = "Target",
            GameOriginId = Guid.NewGuid(),
            Units = [targetUnitData],
            Tint = "#00FF00",
            PilotAssignments = []
        };
        OnPlayerJoined(targetJoinCommand);
        var targetPlayer = Players.First(p => p.Id == targetPlayerId);
        var targetMech = targetPlayer.Units.First() as Mech;
        targetMech!.Deploy(new HexPosition(new HexCoordinates(1, 2), HexDirection.Top), null);

        // Create the attack resolution command with a non-existent attacker ID
        var command = new WeaponAttackResolutionCommand
        {
            ResolutionId = Guid.NewGuid(),
            GameOriginId = Id,
            PlayerId = Guid.NewGuid(),
            AttackerId = Guid.NewGuid(), // Non-existent attacker
            TargetId = targetMech.Id,
            WeaponData = new ComponentData
            {
                Name = "Test Weapon",
                Type = MakaMekComponent.MachineGun,
                Assignments = [new LocationSlotAssignment(PartLocation.RightArm, 0, 2)]
            },
            ResolutionData = new AttackResolutionData(
                10,
                [],
                true,
                HitDirection.Front,
                0,
                new AttackHitLocationsData([], 0, [], 0))
        };

        // Act & Assert
        // No exception should be thrown
        var action = () => OnWeaponsAttackResolution(command);
        action.ShouldNotThrow();
    }

    [Fact]
    public void OnWeaponsAttackResolution_ShouldFireWeaponAndApplyDamageAndExternalHeat()
    {
        // Arrange
        // Add attacker player and unit
        var attackerPlayerId = Guid.NewGuid();
        var attackerUnitData = MechFactoryTests.CreateDummyMechData();
        attackerUnitData.Id = Guid.NewGuid();
        var attackerJoinCommand = new JoinGameCommand
        {
            PlayerId = attackerPlayerId,
            PlayerName = "Attacker",
            GameOriginId = Guid.NewGuid(),
            Units = [attackerUnitData],
            Tint = "#FF0000",
            PilotAssignments = []
        };
        OnPlayerJoined(attackerJoinCommand);
        var attackerPlayer = Players.First(p => p.Id == attackerPlayerId);
        var attackerMech = attackerPlayer.Units.First() as Mech;
        attackerMech!.Deploy(new HexPosition(new HexCoordinates(1, 1), HexDirection.Bottom), null);
        attackerMech.Parts[PartLocation.RightArm].TryAddComponent(new MediumLaser()).ShouldBeTrue();

        // Add a target player and unit
        var targetPlayerId = Guid.NewGuid();
        var targetUnitData = MechFactoryTests.CreateDummyMechData();
        targetUnitData.Id = Guid.NewGuid();
        var targetJoinCommand = new JoinGameCommand
        {
            PlayerId = targetPlayerId,
            PlayerName = "Target",
            GameOriginId = Guid.NewGuid(),
            Units = [targetUnitData],
            Tint = "#00FF00",
            PilotAssignments = []
        };
        OnPlayerJoined(targetJoinCommand);
        var targetPlayer = Players.First(p => p.Id == targetPlayerId);
        var targetMech = targetPlayer.Units.First() as Mech;
        targetMech!.Deploy(new HexPosition(new HexCoordinates(1, 2), HexDirection.Top), null);

        // Get a weapon from the attacker mech
        var weapon = attackerMech.GetComponentsAtLocation<Weapon>(PartLocation.RightArm).FirstOrDefault();
        weapon.ShouldNotBeNull();

        // Create hit locations data
        var hitLocations = new List<LocationHitData>
        {
            CreateHitDataForLocation(PartLocation.CenterTorso, 5, [],[]),
            CreateHitDataForLocation(PartLocation.LeftArm, 3, [],[])
        };

        // Get initial values for verification
        var centerTorsoPart = targetMech.Parts[PartLocation.CenterTorso];
        var leftArmPart = targetMech.Parts[PartLocation.LeftArm];
        var initialCenterTorsoArmor = centerTorsoPart.CurrentArmor;
        var initialLeftArmArmor = leftArmPart.CurrentArmor;

        // Create the attack resolution command
        var command = new WeaponAttackResolutionCommand
        {
            ResolutionId = Guid.NewGuid(),
            GameOriginId = Id,
            PlayerId = attackerPlayerId,
            AttackerId = attackerMech.Id,
            TargetId = targetMech.Id,
            WeaponData =weapon.ToData(),
            ResolutionData = new AttackResolutionData(
                10,
                [],
                true,
                HitDirection.Front,
                2,
                new AttackHitLocationsData(hitLocations, 8, [], 0))
        };

        // Act
        OnWeaponsAttackResolution(command);

        // Assert
        // Verify that damage was applied to the target
        centerTorsoPart.CurrentArmor.ShouldBe(initialCenterTorsoArmor - 5);
        leftArmPart.CurrentArmor.ShouldBe(initialLeftArmArmor - 3);
        targetMech.GetHeatData(RulesProviderInstance).ExternalHeatPoints.ShouldBe(2);
    }

    [Fact]
    public void AlivePlayers_ShouldReturnOnlyReadyPlayersWithAliveUnits()
    {
        var mechFactory = new MechFactory(
            RulesProviderInstance,
            ComponentProviderInstance,
            Substitute.For<ILocalizationService>());
        // Create alive and destroyed mechs
        var aliveMech = mechFactory.Create(MechFactoryTests.CreateDummyMechData());
        var destroyedMech = mechFactory.Create(MechFactoryTests.CreateDummyMechData());
        destroyedMech.ApplyDamage([CreateHitDataForLocation(PartLocation.Head, 100)], HitDirection.Front);

        // Player 1: Ready, has alive unit
        var player1 = new Player(Guid.NewGuid(), "Player1", PlayerControlType.Human)
        {
            Status = PlayerStatus.Ready
        };
        player1.AddUnit(aliveMech);

        // Player 2: Ready, only destroyed unit
        var player2 = new Player(Guid.NewGuid(), "Player2", PlayerControlType.Human)
        {
            Status = PlayerStatus.Ready
        };
        player2.AddUnit(destroyedMech);


        // Use reflection to add players to the protected _players list
        var playersField = typeof(BaseGame).GetField("_players",
            BindingFlags.NonPublic | BindingFlags.Instance);
        var playersList = (List<IPlayer>)playersField!.GetValue(this)!;
        playersList.Add(player1);
        playersList.Add(player2);

        AlivePlayers.ShouldBe([player1]);
    }

    [Fact]
    public void OnWeaponsAttack_ShouldProcessAttack_WhenSensorsAreIntact()
    {
        // Arrange
        var joinCommand = new JoinGameCommand
        {
            PlayerId = Guid.NewGuid(),
            PlayerName = "Player1",
            GameOriginId = Guid.NewGuid(),
            Units = [MechFactoryTests.CreateDummyMechData()],
            Tint = "#FF0000",
            PilotAssignments = []
        };
        OnPlayerJoined(joinCommand);
        var player = Players.First();
        var mech = player.Units.First() as Mech;
        mech!.AssignPilot(new MechWarrior("John", "Doe"));
        mech.Deploy(new HexPosition(new HexCoordinates(3, 3), HexDirection.BottomLeft), null);

        var command = new WeaponAttackDeclarationCommand
        {
            GameOriginId = Guid.NewGuid(),
            PlayerId = player.Id,
            UnitId = mech.Id,
            WeaponTargets = []
        };

        // Act & Assert - Should not throw or return early
        Should.NotThrow(() => OnWeaponsAttack(command));
        mech.HasDeclaredWeaponAttack.ShouldBeTrue();
    }

    [Fact]
    public void PhysicalAttackDeclaration_SurvivesPhaseTransitions_AndIsClearedOnTurnEnd()
    {
        // Arrange - a unit declares a physical attack during the Movement phase
        var joinCommand = new JoinGameCommand
        {
            PlayerId = Guid.NewGuid(),
            PlayerName = "Player1",
            GameOriginId = Guid.NewGuid(),
            Units = [MechFactoryTests.CreateDummyMechData()],
            Tint = "#FF0000",
            PilotAssignments = []
        };
        OnPlayerJoined(joinCommand);
        var player = Players.First();
        var mech = player.Units.First();
        mech.AssignPilot(new MechWarrior("John", "Doe"));
        mech.Deploy(new HexPosition(new HexCoordinates(3, 3), HexDirection.BottomLeft), null);
        TurnPhase = PhaseNames.Movement;
        mech.DeclarePhysicalAttack(new PhysicalAttackDeclarationData
        {
            AttackType = PhysicalAttackType.Charge,
            AttackerLimbs = [],
            TargetId = Guid.NewGuid()
        });

        // Act - every phase change resets the phase state of all units
        TurnPhase = PhaseNames.WeaponsAttack;
        mech.HasDeclaredPhysicalAttack.ShouldBeTrue();
        TurnPhase = PhaseNames.WeaponAttackResolution;

        // Assert - the declaration is still there after the phase transitions
        mech.HasDeclaredPhysicalAttack.ShouldBeTrue();
        mech.DeclaredPhysicalAttack.ShouldNotBeNull();

        // Act - only the turn-level reset clears it
        OnTurnEnded(player.Id);

        // Assert
        mech.HasDeclaredPhysicalAttack.ShouldBeFalse();
        mech.DeclaredPhysicalAttack.ShouldBeNull();
    }

    [Fact]
    public void OnMoveUnit_ShouldStoreTheChargeDeclaration_AndKeepItThroughTheLaterPhases()
    {
        // Arrange - a charge is declared as part of a completed move
        var joinCommand = new JoinGameCommand
        {
            PlayerId = Guid.NewGuid(),
            PlayerName = "Player1",
            GameOriginId = Guid.NewGuid(),
            Units = [MechFactoryTests.CreateDummyMechData()],
            Tint = "#FF0000",
            PilotAssignments = []
        };
        OnPlayerJoined(joinCommand);
        var player = Players.First();
        var mech = player.Units.First();
        mech.AssignPilot(new MechWarrior("John", "Doe"));
        mech.Deploy(new HexPosition(new HexCoordinates(3, 3), HexDirection.BottomLeft), null);
        TurnPhase = PhaseNames.Movement;
        var targetId = Guid.NewGuid();
        var moveCommand = new MoveUnitCommand
        {
            GameOriginId = Guid.NewGuid(),
            PlayerId = player.Id,
            UnitId = mech.Id,
            MovementType = MovementType.Walk,
            IsCompleted = true,
            MovementPath =
            [
                new PathSegment(new HexPosition(new HexCoordinates(3, 3), HexDirection.BottomLeft),
                    new HexPosition(new HexCoordinates(3, 2), HexDirection.BottomLeft),
                    [new TerrainMovementCost { TerrainId = MakaMekTerrains.Clear, Value = 1 }]).ToData()
            ],
            Declaration = new PhysicalAttackDeclarationData
            {
                AttackType = PhysicalAttackType.Charge,
                AttackerLimbs = [],
                TargetId = targetId,
                HexesMoved = 2
            }
        };

        // Act
        OnMoveUnit(moveCommand);

        // Assert - the declaration is stored with the distance from the command
        mech.HasPendingMovementAttack.ShouldBeTrue();
        mech.DeclaredPhysicalAttack!.HexesMoved.ShouldBe(2);
        mech.Position!.Coordinates.ShouldBe(new HexCoordinates(3, 3),
            "the attacker waits in the approach hex until the charge resolves");

        // Act - every phase change resets the phase state, never the declaration
        TurnPhase = PhaseNames.WeaponsAttack;
        TurnPhase = PhaseNames.WeaponAttackResolution;

        // Assert
        mech.HasPendingMovementAttack.ShouldBeTrue();

        // Act - only the turn-level reset clears it
        OnTurnEnded(player.Id);

        // Assert
        mech.HasDeclaredPhysicalAttack.ShouldBeFalse();
    }

    [Fact]
    public void OnMoveUnit_MultiHexDfa_DerivesTheApproachWaypointInsteadOfTrustingTheSubmittedValue()
    {
        // Arrange
        var joinCommand = new JoinGameCommand
        {
            PlayerId = Guid.NewGuid(),
            PlayerName = "Player1",
            GameOriginId = Guid.NewGuid(),
            Units = [MechFactoryTests.CreateDummyMechData()],
            Tint = "#FF0000",
            PilotAssignments = []
        };
        OnPlayerJoined(joinCommand);
        var player = Players.First();
        var mech = player.Units.First();
        mech.AssignPilot(new MechWarrior("John", "Doe"));
        var start = new HexPosition(new HexCoordinates(3, 3), HexDirection.BottomLeft);
        mech.Deploy(start, null);
        TurnPhase = PhaseNames.Movement;

        // The approach hex is higher than the target hex. The submitted waypoint says 3, which is
        // forged; the map-derived value is max(2, 0) = 2.
        BattleMap!.GetHex(new HexCoordinates(3, 4))!.WithLevel(2);
        var approach = new HexPosition(new HexCoordinates(3, 4), HexDirection.BottomLeft,
            AirborneLevel: 3);
        var target = new HexPosition(new HexCoordinates(3, 5), HexDirection.BottomLeft);
        var moveCommand = new MoveUnitCommand
        {
            GameOriginId = Guid.NewGuid(),
            PlayerId = player.Id,
            UnitId = mech.Id,
            MovementType = MovementType.Jump,
            IsCompleted = true,
            MovementPath =
            [
                new PathSegment(start, approach, [new JumpMovementCost { Value = 1 }]).ToData(),
                new PathSegment(approach, target, [new JumpMovementCost { Value = 1 }]).ToData()
            ],
            Declaration = new PhysicalAttackDeclarationData
            {
                AttackType = PhysicalAttackType.DFA,
                AttackerLimbs = [],
                TargetId = Guid.NewGuid()
            }
        };

        // Act
        OnMoveUnit(moveCommand);

        // Assert
        mech.Position!.Coordinates.ShouldBe(approach.Coordinates,
            "the DFA attacker waits in the approach hex");
        mech.Position.AirborneLevel.ShouldBe(4,
            "the airborne base is derived from the map, not taken from the submitted waypoint");
        mech.MovementTaken!.Segments[0].To.AirborneLevel.ShouldBe(3,
            "the serialized jump path is left exactly as submitted");
        mech.MovementTaken.Destination.Coordinates.ShouldBe(target.Coordinates);
        mech.MovementTaken.HexesTraveled.ShouldBe(2);
    }

    [Fact]
    public void OnMoveUnit_AdjacentDfa_DerivesTheLevelFromTheTargetHex()
    {
        // Arrange
        var joinCommand = new JoinGameCommand
        {
            PlayerId = Guid.NewGuid(),
            PlayerName = "Player1",
            GameOriginId = Guid.NewGuid(),
            Units = [MechFactoryTests.CreateDummyMechData()],
            Tint = "#FF0000",
            PilotAssignments = []
        };
        OnPlayerJoined(joinCommand);
        var player = Players.First();
        var mech = player.Units.First();
        mech.AssignPilot(new MechWarrior("John", "Doe"));
        // The submitted start waypoint is forged (4); the target hex is level 2, so max(0, 2) + 2 = 4.
        var start = new HexPosition(new HexCoordinates(3, 3), HexDirection.BottomLeft,
            AirborneLevel: 4);
        BattleMap!.GetHex(new HexCoordinates(3, 4))!.WithLevel(2);
        mech.Deploy(start, null);
        TurnPhase = PhaseNames.Movement;

        var target = new HexPosition(new HexCoordinates(3, 4), HexDirection.BottomLeft);
        var moveCommand = new MoveUnitCommand
        {
            GameOriginId = Guid.NewGuid(),
            PlayerId = player.Id,
            UnitId = mech.Id,
            MovementType = MovementType.Jump,
            IsCompleted = true,
            MovementPath =
            [
                new PathSegment(start, target, [new JumpMovementCost { Value = 1 }]).ToData()
            ],
            Declaration = new PhysicalAttackDeclarationData
            {
                AttackType = PhysicalAttackType.DFA,
                AttackerLimbs = [],
                TargetId = Guid.NewGuid()
            }
        };

        // Act
        OnMoveUnit(moveCommand);

        // Assert
        mech.Position!.Coordinates.ShouldBe(start.Coordinates);
        mech.Position.AirborneLevel.ShouldBe(4,
            "an adjacent DFA uses max(approach reference level, target reference level)");
    }

    [Fact]
    public void OnMoveUnit_DfaWithMissingWaypointLevel_DerivesTheAirborneLevel()
    {
        // Arrange
        var joinCommand = new JoinGameCommand
        {
            PlayerId = Guid.NewGuid(),
            PlayerName = "Player1",
            GameOriginId = Guid.NewGuid(),
            Units = [MechFactoryTests.CreateDummyMechData()],
            Tint = "#FF0000",
            PilotAssignments = []
        };
        OnPlayerJoined(joinCommand);
        var player = Players.First();
        var mech = player.Units.First();
        mech.AssignPilot(new MechWarrior("John", "Doe"));
        var start = new HexPosition(new HexCoordinates(3, 3), HexDirection.BottomLeft);
        mech.Deploy(start, null);
        TurnPhase = PhaseNames.Movement;

        // Legacy payload: no airborne level anywhere and a level-1 target hex (max(0, 1) + 2 = 3).
        BattleMap!.GetHex(new HexCoordinates(3, 4))!.WithLevel(1);
        var approach = new HexPosition(new HexCoordinates(3, 4), HexDirection.BottomLeft);
        var target = new HexPosition(new HexCoordinates(3, 5), HexDirection.BottomLeft);
        var moveCommand = new MoveUnitCommand
        {
            GameOriginId = Guid.NewGuid(),
            PlayerId = player.Id,
            UnitId = mech.Id,
            MovementType = MovementType.Jump,
            IsCompleted = true,
            MovementPath =
            [
                new PathSegment(start, approach, [new JumpMovementCost { Value = 1 }]).ToData(),
                new PathSegment(approach, target, [new JumpMovementCost { Value = 1 }]).ToData()
            ],
            Declaration = new PhysicalAttackDeclarationData
            {
                AttackType = PhysicalAttackType.DFA,
                AttackerLimbs = [],
                TargetId = Guid.NewGuid()
            }
        };

        // Act
        OnMoveUnit(moveCommand);

        // Assert
        mech.Position!.AirborneLevel.ShouldBe(3);
    }

    [Fact]
    public void OnMoveUnit_ChargeStopPosition_StaysGrounded()
    {
        // Arrange
        var joinCommand = new JoinGameCommand
        {
            PlayerId = Guid.NewGuid(),
            PlayerName = "Player1",
            GameOriginId = Guid.NewGuid(),
            Units = [MechFactoryTests.CreateDummyMechData()],
            Tint = "#FF0000",
            PilotAssignments = []
        };
        OnPlayerJoined(joinCommand);
        var player = Players.First();
        var mech = player.Units.First();
        mech.AssignPilot(new MechWarrior("John", "Doe"));
        var start = new HexPosition(new HexCoordinates(3, 3), HexDirection.BottomLeft);
        mech.Deploy(start, null);
        TurnPhase = PhaseNames.Movement;

        var approach = new HexPosition(new HexCoordinates(3, 4), HexDirection.BottomLeft,
            AirborneLevel: 4);
        var target = new HexPosition(new HexCoordinates(3, 5), HexDirection.BottomLeft);
        var moveCommand = new MoveUnitCommand
        {
            GameOriginId = Guid.NewGuid(),
            PlayerId = player.Id,
            UnitId = mech.Id,
            MovementType = MovementType.Walk,
            IsCompleted = true,
            MovementPath =
            [
                new PathSegment(start, approach, [new TerrainMovementCost
                    { TerrainId = MakaMekTerrains.Clear, Value = 1 }]).ToData(),
                new PathSegment(approach, target, [new TerrainMovementCost
                    { TerrainId = MakaMekTerrains.Clear, Value = 1 }]).ToData()
            ],
            Declaration = new PhysicalAttackDeclarationData
            {
                AttackType = PhysicalAttackType.Charge,
                AttackerLimbs = [],
                TargetId = Guid.NewGuid()
            }
        };

        // Act
        OnMoveUnit(moveCommand);

        // Assert
        mech.Position!.Coordinates.ShouldBe(approach.Coordinates);
        mech.Position.AirborneLevel.ShouldBeNull("only a pending DFA attacker is airborne");
    }

    [Fact]
    public void OnWeaponsAttack_ShouldRecordANoAttackDeclaration_WhenTheUnitCannotFire()
    {
        // Arrange
        var joinCommand = new JoinGameCommand
        {
            PlayerId = Guid.NewGuid(),
            PlayerName = "Player1",
            GameOriginId = Guid.NewGuid(),
            Units =
            [
                MechFactoryTests.CreateDummyMechData(
                    [
                        new ComponentData
                        {
                            Type = MakaMekComponent.LRM10,
                            Assignments =
                            [
                                new LocationSlotAssignment(PartLocation.RightArm, 1, 1)
                            ]
                        }
                    ])
            ],
            Tint = "#FF0000",
            PilotAssignments = []
        };
        OnPlayerJoined(joinCommand);
        var player = Players.First();
        var mech = player.Units.First() as Mech;
        mech?.Deploy(new HexPosition(new HexCoordinates(3, 3), HexDirection.BottomLeft), null);
        var sensors = mech!.GetAllComponents<Sensors>().First();
        sensors.Hit(); // First hit
        sensors.Hit(); // Second hit - destroys sensors

        var weapon = mech.GetAllComponents<Weapon>().First();
        var command = new WeaponAttackDeclarationCommand
        {
            GameOriginId = Guid.NewGuid(),
            PlayerId = player.Id,
            UnitId = mech.Id,
            WeaponTargets =
            [
                new WeaponTargetData { Weapon = weapon.ToData(), TargetId = Guid.NewGuid(), IsPrimaryTarget = true }
            ]
        };

        // Act
        OnWeaponsAttack(command);

        // Assert - the unit has finished its weapons step, but cannot fire, so nothing is targeted
        mech.CanFireWeapons.ShouldBeFalse();
        mech.HasDeclaredWeaponAttack.ShouldBeTrue();
        mech.DeclaredWeaponTargets.ShouldNotBeNull();
        mech.DeclaredWeaponTargets.ShouldBeEmpty();
    }

    [Fact]
    public void OnPilotConsciousnessRoll_DoesNothing_WhenPilotNotFound()
    {
        // Arrange
        var command = new PilotConsciousnessRollCommand
        {
            GameOriginId = Id,
            PilotId = Guid.NewGuid(),
            UnitId = Guid.NewGuid(),
            IsRecoveryAttempt = false,
            ConsciousnessNumber = 4,
            DiceResults = [2, 3],
            IsSuccessful = false
        };

        // Act & Assert - Should not throw
        Should.NotThrow(() => OnPilotConsciousnessRoll(command));
    }

    [Fact]
    public void OnPilotConsciousnessRoll_KnocksPilotUnconscious_WhenConsciousnessCheckFails()
    {
        // Arrange
        var mechData = MechFactoryTests.CreateDummyMechData();
        var unitId = Guid.NewGuid();
        mechData.Id = unitId;
        var pilotId = Guid.NewGuid();

        var joinCommand = new JoinGameCommand
        {
            PlayerId = Guid.NewGuid(),
            PlayerName = "Player1",
            GameOriginId = Guid.NewGuid(),
            Units = [mechData],
            Tint = "#FF0000",
            PilotAssignments =
            [
                new PilotAssignmentData
                {
                    UnitId = unitId,
                    PilotData = new PilotData { Id = pilotId, IsConscious = true, Health = 6 }
                }
            ]
        };

        OnPlayerJoined(joinCommand);
        var mech = Players.SelectMany(p => p.Units).First() as Mech;
        var pilot = mech?.Pilot;
        pilot!.Id.ShouldBe(pilotId);

        var command = new PilotConsciousnessRollCommand
        {
            GameOriginId = Guid.NewGuid(),
            PilotId = pilotId,
            UnitId = unitId,
            IsRecoveryAttempt = false,
            ConsciousnessNumber = 4,
            DiceResults = [1, 2],
            IsSuccessful = false // This should trigger KnockUnconscious
        };

        // Act
        OnPilotConsciousnessRoll(command);

        // Assert
        pilot.IsConscious.ShouldBeFalse();
    }

    [Fact]
    public void OnPilotConsciousnessRoll_DoesNotKnockPilotUnconscious_WhenConsciousnessCheckSucceeds()
    {
        // Arrange
        var mechData = MechFactoryTests.CreateDummyMechData();
        var unitId = Guid.NewGuid();
        mechData.Id = unitId;
        var pilotId = Guid.NewGuid();

        var joinCommand = new JoinGameCommand
        {
            PlayerId = Guid.NewGuid(),
            PlayerName = "Player1",
            GameOriginId = Guid.NewGuid(),
            Units = [mechData],
            Tint = "#FF0000",
            PilotAssignments =
            [
                new PilotAssignmentData
                {
                    UnitId = unitId,
                    PilotData = new PilotData { Id = pilotId, IsConscious = true, Health = 6 }
                }
            ]
        };

        OnPlayerJoined(joinCommand);
        var mech = Players.SelectMany(p => p.Units).First() as Mech;
        var pilot = mech?.Pilot;

        var command = new PilotConsciousnessRollCommand
        {
            GameOriginId = Guid.NewGuid(),
            PilotId = pilotId,
            UnitId = unitId,
            IsRecoveryAttempt = false,
            ConsciousnessNumber = 4,
            DiceResults = [2, 2],
            IsSuccessful = true // This should not trigger KnockUnconscious
        };

        // Act
        OnPilotConsciousnessRoll(command);

        // Assert
        pilot.ShouldNotBeNull();
        pilot.IsConscious.ShouldBeTrue();
    }

    [Fact]
    public void OnPilotConsciousnessRoll_RecoversPilot_WhenRecoveryAttemptSucceeds()
    {
        // Arrange
        var mechData = MechFactoryTests.CreateDummyMechData();
        var unitId = Guid.NewGuid();
        mechData.Id = unitId;
        var pilotId = Guid.NewGuid();

        var joinCommand = new JoinGameCommand
        {
            PlayerId = Guid.NewGuid(),
            PlayerName = "Player1",
            GameOriginId = Guid.NewGuid(),
            Units = [mechData],
            Tint = "#FF0000",
            PilotAssignments =
            [
                new PilotAssignmentData
                {
                    UnitId = unitId,
                    PilotData = new PilotData { Id = pilotId, IsConscious = false, Health = 6 }
                }
            ]
        };

        OnPlayerJoined(joinCommand);
        var mech = Players.SelectMany(p => p.Units).First() as Mech;
        var pilot = mech?.Pilot;

        pilot?.KnockUnconscious(1); // Make sure the pilot is unconscious
        pilot?.IsConscious.ShouldBeFalse();

        var command = new PilotConsciousnessRollCommand
        {
            GameOriginId = Guid.NewGuid(),
            PilotId = pilotId,
            UnitId = unitId,
            IsRecoveryAttempt = true,
            ConsciousnessNumber = 4,
            DiceResults = [2, 2],
            IsSuccessful = true // This should trigger recovery
        };

        // Act
        OnPilotConsciousnessRoll(command);

        // Assert - pilot should be conscious
        pilot.ShouldNotBeNull();
        pilot.IsConscious.ShouldBeTrue();
    }

    [Fact]
    public void OnPilotConsciousnessRoll_DoesNotRecoverPilot_WhenRecoveryAttemptFails()
    {
        // Arrange
        var mechData = MechFactoryTests.CreateDummyMechData();
        var unitId = Guid.NewGuid();
        mechData.Id = unitId;
        var pilotId = Guid.NewGuid();

        var joinCommand = new JoinGameCommand
        {
            PlayerId = Guid.NewGuid(),
            PlayerName = "Player1",
            GameOriginId = Guid.NewGuid(),
            Units = [mechData],
            Tint = "#FF0000",
            PilotAssignments =
            [
                new PilotAssignmentData
                {
                    UnitId = unitId,
                    PilotData = new PilotData { Id = pilotId, IsConscious = false, Health = 6 }
                }
            ]
        };

        OnPlayerJoined(joinCommand);
        var mech = Players.SelectMany(p => p.Units).First() as Mech;
        var pilot = mech?.Pilot;

        pilot?.KnockUnconscious(1); // Make sure the pilot is unconscious
        pilot?.IsConscious.ShouldBeFalse();

        var command = new PilotConsciousnessRollCommand
        {
            GameOriginId = Guid.NewGuid(),
            PilotId = pilotId,
            UnitId = unitId,
            IsRecoveryAttempt = true,
            ConsciousnessNumber = 4,
            DiceResults = [1, 2],
            IsSuccessful = false // This should not trigger recovery
        };

        // Act
        OnPilotConsciousnessRoll(command);

        // Assert - pilot should remain unconscious
        pilot.ShouldNotBeNull();
        pilot.IsConscious.ShouldBeFalse();
    }

    [Fact]
    public void ValidateCommand_ShouldAutoValidatePilotConsciousnessRollCommand()
    {
        // Arrange
        var command = new PilotConsciousnessRollCommand
        {
            GameOriginId = Guid.NewGuid(),
            PilotId = Guid.NewGuid(),
            UnitId = Guid.NewGuid(),
            IsRecoveryAttempt = true,
            ConsciousnessNumber = 4,
            DiceResults = [1, 2],
            IsSuccessful = false
        };

        // Act
        var result = ValidateCommand(command);

        // Assert
        result.IsValid.ShouldBeTrue();
    }

    [Fact]
    public void ValidateCommand_ShouldPassPhysicalAttackCommandToThePhase()
    {
        // Arrange
        var command = new PhysicalAttackCommand
        {
            GameOriginId = Guid.NewGuid(),
            UnitId = Guid.NewGuid()
        };

        // Act
        var result = ValidateCommand(command);

        // Assert
        result.IsValid.ShouldBeTrue();
    }

    [Fact]
    public void ValidateCommand_ShouldAcceptInHexRotationForProneMech()
    {
        // Arrange
        var joinCommand = new JoinGameCommand
        {
            PlayerId = Guid.NewGuid(),
            PlayerName = "Player1",
            GameOriginId = Guid.NewGuid(),
            Units = [MechFactoryTests.CreateDummyMechData()],
            Tint = "#FF0000",
            PilotAssignments = []
        };
        OnPlayerJoined(joinCommand);
        var player = Players.First();
        var mech = (Mech)player.Units.First();
        var position = new HexPosition(new HexCoordinates(3, 3), HexDirection.Top);
        mech.Deploy(position, null);
        mech.SetProne();
        var command = new MoveUnitCommand
        {
            GameOriginId = Guid.NewGuid(),
            PlayerId = player.Id,
            UnitId = mech.Id,
            MovementType = MovementType.Walk,
            IsCompleted = true,
            MovementPath =
            [
                new PathSegment(position, position with { Facing = HexDirection.TopRight }, []).ToData()
            ]
        };

        // Act
        var result = ValidateCommand(command);

        // Assert
        result.IsValid.ShouldBeTrue();
    }

    [Fact]
    public void ValidateCommand_ShouldRejectTranslationForProneMech()
    {
        // Arrange
        var joinCommand = new JoinGameCommand
        {
            PlayerId = Guid.NewGuid(),
            PlayerName = "Player1",
            GameOriginId = Guid.NewGuid(),
            Units = [MechFactoryTests.CreateDummyMechData()],
            Tint = "#FF0000",
            PilotAssignments = []
        };
        OnPlayerJoined(joinCommand);
        var player = Players.First();
        var mech = (Mech)player.Units.First();
        var position = new HexPosition(new HexCoordinates(3, 3), HexDirection.Top);
        mech.Deploy(position, null);
        mech.SetProne();
        var command = new MoveUnitCommand
        {
            GameOriginId = Guid.NewGuid(),
            PlayerId = player.Id,
            UnitId = mech.Id,
            MovementType = MovementType.Walk,
            IsCompleted = true,
            MovementPath =
            [
                new PathSegment(
                    position,
                    position with { Coordinates = new HexCoordinates(3, 4) },
                    [new TerrainMovementCost { TerrainId = MakaMekTerrains.Clear, Value = 1 }]).ToData()
            ]
        };

        // Act
        var result = ValidateCommand(command);

        // Assert
        result.IsValid.ShouldBeFalse();
        result.ErrorCode.ShouldBe(ErrorCode.ValidationFailed);
    }

    [Fact]
    public void ValidateCommand_ShouldRejectJumpForProneMech()
    {
        // Arrange
        var joinCommand = new JoinGameCommand
        {
            PlayerId = Guid.NewGuid(),
            PlayerName = "Player1",
            GameOriginId = Guid.NewGuid(),
            Units = [MechFactoryTests.CreateDummyMechData()],
            Tint = "#FF0000",
            PilotAssignments = []
        };
        OnPlayerJoined(joinCommand);
        var player = Players.First();
        var mech = (Mech)player.Units.First();
        var position = new HexPosition(new HexCoordinates(3, 3), HexDirection.Top);
        mech.Deploy(position, null);
        mech.SetProne();
        var command = new MoveUnitCommand
        {
            GameOriginId = Guid.NewGuid(),
            PlayerId = player.Id,
            UnitId = mech.Id,
            MovementType = MovementType.Jump,
            IsCompleted = true,
            MovementPath =
            [
                new PathSegment(position, position with { Facing = HexDirection.TopRight }, []).ToData()
            ]
        };

        // Act
        var result = ValidateCommand(command);

        // Assert
        result.IsValid.ShouldBeFalse();
        result.ErrorCode.ShouldBe(ErrorCode.ValidationFailed);
    }

    [Fact]
    public void ValidateCommand_ShouldAcceptTranslationForNonProneMech()
    {
        // Arrange
        var joinCommand = new JoinGameCommand
        {
            PlayerId = Guid.NewGuid(),
            PlayerName = "Player1",
            GameOriginId = Guid.NewGuid(),
            Units = [MechFactoryTests.CreateDummyMechData()],
            Tint = "#FF0000",
            PilotAssignments = []
        };
        OnPlayerJoined(joinCommand);
        var player = Players.First();
        var mech = player.Units.First();
        var position = new HexPosition(new HexCoordinates(3, 3), HexDirection.Top);
        mech.Deploy(position, null);
        var command = new MoveUnitCommand
        {
            GameOriginId = Guid.NewGuid(),
            PlayerId = player.Id,
            UnitId = mech.Id,
            MovementType = MovementType.Walk,
            IsCompleted = true,
            MovementPath =
            [
                new PathSegment(
                    position,
                    position with { Coordinates = new HexCoordinates(3, 4) },
                    [new TerrainMovementCost { TerrainId = MakaMekTerrains.Clear, Value = 1 }]).ToData()
            ]
        };

        // Act
        var result = ValidateCommand(command);

        // Assert
        result.IsValid.ShouldBeTrue();
    }

    [Fact]
    public void ValidateCommand_ShouldAutoValidatePhysicalAttackResolutionCommand()
    {
        // Arrange
        var command = new PhysicalAttackResolutionCommand
        {
            GameOriginId = Guid.NewGuid(),
            ResolutionId = Guid.NewGuid(),
            PlayerId = Guid.NewGuid(),
            AttackerId = Guid.NewGuid(),
            TargetId = Guid.NewGuid(),
            ResolutionData = new PhysicalAttackResolutionData(
                PhysicalAttackType.Punch,
                PartLocation.LeftArm,
                2,
                new AttackResolutionData(
                    ToHitNumber: 7,
                    AttackRoll: [new DiceResult(1), new DiceResult(2)],
                    IsHit: false,
                    AttackDirection: HitDirection.Front,
                    ExternalHeat: 0),
                [])
        };

        // Act
        var result = ValidateCommand(command);

        // Assert
        result.IsValid.ShouldBeTrue();
    }

    [Fact]
    public void ValidateCommand_ShouldAutoValidateUnitShutdownCommand()
    {
        // Arrange
        var command = new UnitShutdownCommand
        {
            GameOriginId = Guid.NewGuid(),
            UnitId = Guid.NewGuid(),
            ShutdownData = new ShutdownData { Reason = ShutdownReason.Heat, Turn = 1 },
            IsAutomaticShutdown = true,
            Timestamp = DateTime.UtcNow
        };

        // Act
        var result = ValidateCommand(command);

        // Assert
        result.IsValid.ShouldBeTrue();
    }

    [Fact]
    public void ValidateCommand_ShouldAutoValidateUnitStartupCommand()
    {
        // Arrange
        var command = new UnitStartupCommand
        {
            GameOriginId = Guid.NewGuid(),
            UnitId = Guid.NewGuid(),
            IsAutomaticRestart = false,
            IsRestartPossible = true,
            Timestamp = DateTime.UtcNow
        };

        // Act
        var result = ValidateCommand(command);

        // Assert
        result.IsValid.ShouldBeTrue();
    }
    
    [Fact]
    public void ValidateCommand_ShouldAutoValidateShutdownUnitCommand()
    {
        // Arrange
        var command = new ShutdownUnitCommand
        {
            GameOriginId = Guid.NewGuid(),
            UnitId = Guid.NewGuid(),
            PlayerId = Guid.NewGuid(),
            Timestamp = DateTime.UtcNow
        };

        // Act
        var result = ValidateCommand(command);

        // Assert
        result.IsValid.ShouldBeTrue();
    }
    
    [Fact]
    public void ValidateCommand_ShouldAutoValidateStartupUnitCommand()
    {
        // Arrange
        var command = new StartupUnitCommand
        {
            GameOriginId = Guid.NewGuid(),
            UnitId = Guid.NewGuid(),
            PlayerId = Guid.NewGuid(),
            Timestamp = DateTime.UtcNow
        };

        // Act
        var result = ValidateCommand(command);

        // Assert
        result.IsValid.ShouldBeTrue();
    }

    [Fact]
    public void ValidateCommand_ShouldAutoValidateAmmoExplosionCommand()
    {
        // Arrange
        var command = new AmmoExplosionCommand
        {
            GameOriginId = Guid.NewGuid(),
            UnitId = Guid.NewGuid(),
            CriticalHits = [],
            AvoidExplosionRoll = new AvoidAmmoExplosionRollData
            {
                HeatLevel = 25,
                DiceResults = [2, 3],
                AvoidNumber = 6,
                IsSuccessful = false
            }
        };

        // Act
        var result = ValidateCommand(command);

        // Assert
        result.IsValid.ShouldBeTrue();
    }
    
    [Fact]
    public void ValidateCommand_ShouldAutoValidateMascActivationResolvedCommand()
    {
        var command = new MascActivationResolvedCommand
        {
            GameOriginId = Guid.NewGuid(),
            Timestamp = DateTime.UtcNow,
            UnitId = Guid.NewGuid(),
            Roll = 8,
            Threshold = 2,
            ConsecutiveUseTier = 0,
            IsSuccessful = true,
            WasAutomaticFailure = false
        };

        var result = ValidateCommand(command);

        result.IsValid.ShouldBeTrue();
    }

    [Fact]
    public void ValidateCommand_ShouldAutoValidateCriticalHitsResolutionCommand()
    {
        // Arrange
        var command = new CriticalHitsResolutionCommand
        {
            GameOriginId = Guid.NewGuid(),
            Timestamp = DateTime.UtcNow,
            TargetId = Guid.NewGuid(),
            CriticalHits = []
        };

        // Act
        var result = ValidateCommand(command);

        // Assert
        result.IsValid.ShouldBeTrue();
    }

    [Fact]
    public void OnCriticalHitsResolution_AppliesCriticalHitsToAuthoritativeUnit()
    {
        var player = new Player(Guid.NewGuid(), "Player1", PlayerControlType.Human);
        var unitData = MechFactoryTests.CreateDummyMechData();
        unitData.Id = Guid.NewGuid();
        OnPlayerJoined(new JoinGameCommand
        {
            PlayerId = player.Id,
            PlayerName = player.Name,
            GameOriginId = Id,
            Tint = player.Tint,
            Units = [unitData],
            PilotAssignments = []
        });

        var command = new CriticalHitsResolutionCommand
        {
            GameOriginId = Id,
            TargetId = unitData.Id!.Value,
            CriticalHits =
            [
                new LocationCriticalHitsData(
                    PartLocation.CenterTorso,
                    [4, 5],
                    1,
                    [new ComponentHitData { Type = MakaMekComponent.Engine, Slot = 1 }],
                    false)
            ]
        };

        OnCriticalHitsResolution(command);

        var unit = Players.SelectMany(p => p.Units).Single(u => u.Id == unitData.Id.Value);
        unit.Parts[PartLocation.CenterTorso].HitSlots.ShouldContain(1);
    }
    
    [Fact]
    public void ValidateCommand_ShouldReturnTrue_WhenGameEndedCommand()
    {
        // Arrange
        var command = new GameEndedCommand
        {
            GameOriginId = Guid.NewGuid(),
            Reason = GameEndReason.PlayersLeft,
            Timestamp = DateTime.UtcNow
        };

        // Act
        var result = ValidateCommand(command);

        // Assert
        result.IsValid.ShouldBeTrue();
    }
    
    [Fact]
    public void ValidateCommand_ShouldReturnTrue_WhenPlayerLeftCommand()
    {
        // Arrange
        var command = new PlayerLeftCommand
        {
            GameOriginId = Guid.NewGuid(),
            PlayerId = Guid.NewGuid(),
            Timestamp = DateTime.UtcNow
        };

        // Act
        var result = ValidateCommand(command);

        // Assert
        result.IsValid.ShouldBeTrue();
    }
    
    [Fact]
    public void ValidateCommand_ShouldAutoValidateBridgeCollapsedCommand()
    {
        // Arrange
        var command = new BridgeCollapsedCommand
        {
            GameOriginId = Guid.NewGuid(),
            Coordinates = new HexCoordinateData(1, 2),
            TriggeringUnitId = Guid.NewGuid()
        };

        // Act
        var result = ValidateCommand(command);

        // Assert
        result.IsValid.ShouldBeTrue();
    }
    
    [Fact]
    public void OnBridgeCollapsed_ShouldRemoveBridgeAndAddRubble()
    {
        var coordinates = new HexCoordinates(3, 3);
        var hex = BattleMap!.GetHex(coordinates)!;
        hex.AddTerrain(new BridgeTerrain());
        hex.HasTerrain(MakaMekTerrains.Bridge).ShouldBeTrue();

        var command = new BridgeCollapsedCommand
        {
            GameOriginId = Guid.NewGuid(),
            Coordinates = coordinates.ToData(),
            TriggeringUnitId = Guid.NewGuid()
        };

        OnBridgeCollapsed(command);

        hex.HasTerrain(MakaMekTerrains.Bridge).ShouldBeFalse();
        hex.HasTerrain(MakaMekTerrains.Rubble).ShouldBeTrue();
    }

    [Fact]
    public void ValidateCommand_ShouldAutoValidateDisplaceUnitCommand()
    {
        // Arrange
        var command = new DisplaceUnitCommand
        {
            GameOriginId = Guid.NewGuid(),
            UnitId = Guid.NewGuid(),
            FromCoordinates = new HexCoordinateData(1, 1),
            ToCoordinates = new HexCoordinateData(1, 2),
            NewFacing = (int)HexDirection.Bottom,
            DisplacementReason = DisplacementReason.DominoEffect
        };

        // Act
        var result = ValidateCommand(command);

        // Assert
        result.IsValid.ShouldBeTrue();
    }
    
    [Fact]
    public void ValidateCommand_ShouldAutoValidateDfaLandingCommand()
    {
        // Arrange
        var command = new DfaLandingCommand
        {
            GameOriginId = Guid.NewGuid(),
            UnitId = Guid.NewGuid(),
            LandingKind = DfaLandingKind.AttackerLanding
        };

        // Act
        var result = ValidateCommand(command);

        // Assert
        result.IsValid.ShouldBeTrue();
    }

    [Fact]
    public void ValidateCommand_ShouldAutoValidateMechFallCommand()
    {
        // Arrange
        var command = new MechFallCommand
        {
            GameOriginId = Guid.NewGuid(),
            UnitId = Guid.NewGuid(),
            DamageData = null
        };

        // Act
        var result = ValidateCommand(command);

        // Assert
        result.IsValid.ShouldBeTrue();
    }

    [Fact]
    public void ValidateCommand_ShouldAutoValidateMechSkidCommand()
    {
        // Arrange
        var command = new MechSkidCommand
        {
            GameOriginId = Guid.NewGuid(),
            UnitId = Guid.NewGuid(),
            SkidDistance = 1,
            DamageData = null
        };

        // Act
        var result = ValidateCommand(command);

        // Assert
        result.IsValid.ShouldBeTrue();
    }

    [Fact]
    public void ValidateCommand_ShouldAutoValidateMechStandUpCommand()
    {
        // Arrange
        var command = new MechStandUpCommand
        {
            GameOriginId = Guid.NewGuid(),
            UnitId = Guid.NewGuid(),
            PilotingSkillRoll = new PilotingSkillRollData
            {
                RollContext = new PilotingSkillRollContext(PilotingSkillRollType.StandupAttempt),
                DiceResults = [2, 2],
                IsSuccessful = true,
                PsrBreakdown = new PsrBreakdown
                {
                    BasePilotingSkill = 0,
                    Modifiers = []
                }
            },
            NewFacing = HexDirection.Bottom,
            MovementTypeAfterStandup = MovementType.Walk
        };

        // Act
        var result = ValidateCommand(command);

        // Assert
        result.IsValid.ShouldBeTrue();
    }

    [Fact]
    public void OnUnitShutdown_DoesNothing_WhenUnitNotFound()
    {
        // Arrange
        var command = new UnitShutdownCommand
        {
            GameOriginId = Guid.NewGuid(),
            UnitId = Guid.NewGuid(),
            ShutdownData = new ShutdownData { Reason = ShutdownReason.Heat, Turn = 1 },
            IsAutomaticShutdown = true,
            Timestamp = DateTime.UtcNow
        };

        // Act & Assert - Should not throw
        Should.NotThrow(() => OnUnitShutdown(command));
    }

    [Fact]
    public void OnUnitShutdown_ShutsDownUnit_WhenAutomaticShutdown()
    {
        // Arrange
        var mechData = MechFactoryTests.CreateDummyMechData();
        var unitId = Guid.NewGuid();
        mechData.Id = unitId;

        var joinCommand = new JoinGameCommand
        {
            PlayerId = Guid.NewGuid(),
            PlayerName = "Player1",
            GameOriginId = Guid.NewGuid(),
            Units = [mechData],
            Tint = "#FF0000",
            PilotAssignments = []
        };

        OnPlayerJoined(joinCommand);
        var unit = Players.SelectMany(p => p.Units).First(u => u.Id == unitId);
        unit.IsShutdown.ShouldBeFalse();

        var command = new UnitShutdownCommand
        {
            GameOriginId = Guid.NewGuid(),
            UnitId = unitId,
            ShutdownData = new ShutdownData { Reason = ShutdownReason.Heat, Turn = 1 },
            IsAutomaticShutdown = true,
            Timestamp = DateTime.UtcNow
        };

        // Act
        OnUnitShutdown(command);

        // Assert
        unit.IsShutdown.ShouldBeTrue();
    }

    [Fact]
    public void OnUnitShutdown_ShutsDownUnit_WhenAvoidShutdownRollFails()
    {
        // Arrange
        var mechData = MechFactoryTests.CreateDummyMechData();
        var unitId = Guid.NewGuid();
        mechData.Id = unitId;

        var joinCommand = new JoinGameCommand
        {
            PlayerId = Guid.NewGuid(),
            PlayerName = "Player1",
            GameOriginId = Guid.NewGuid(),
            Units = [mechData],
            Tint = "#FF0000",
            PilotAssignments = []
        };

        OnPlayerJoined(joinCommand);
        var unit = Players.SelectMany(p => p.Units).First(u => u.Id == unitId);

        var command = new UnitShutdownCommand
        {
            GameOriginId = Guid.NewGuid(),
            UnitId = unitId,
            ShutdownData = new ShutdownData { Reason = ShutdownReason.Heat, Turn = 1 },
            AvoidShutdownRoll = new AvoidShutdownRollData
            {
                HeatLevel = 20,
                DiceResults = [2, 3],
                AvoidNumber = 10,
                IsSuccessful = false
            },
            IsAutomaticShutdown = false,
            Timestamp = DateTime.UtcNow
        };

        // Act
        OnUnitShutdown(command);

        // Assert
        unit.IsShutdown.ShouldBeTrue();
    }

    [Fact]
    public void OnUnitShutdown_DoesNotShutDownUnit_WhenAvoidShutdownRollSucceeds()
    {
        // Arrange
        var mechData = MechFactoryTests.CreateDummyMechData();
        var unitId = Guid.NewGuid();
        mechData.Id = unitId;

        var joinCommand = new JoinGameCommand
        {
            PlayerId = Guid.NewGuid(),
            PlayerName = "Player1",
            GameOriginId = Guid.NewGuid(),
            Units = [mechData],
            Tint = "#FF0000",
            PilotAssignments = []
        };

        OnPlayerJoined(joinCommand);
        var unit = Players.SelectMany(p => p.Units).First(u => u.Id == unitId);

        var command = new UnitShutdownCommand
        {
            GameOriginId = Guid.NewGuid(),
            UnitId = unitId,
            ShutdownData = new ShutdownData { Reason = ShutdownReason.Heat, Turn = 1 },
            AvoidShutdownRoll = new AvoidShutdownRollData
            {
                HeatLevel = 15,
                DiceResults = [5, 6],
                AvoidNumber = 8,
                IsSuccessful = true
            },
            IsAutomaticShutdown = false,
            Timestamp = DateTime.UtcNow
        };

        // Act
        OnUnitShutdown(command);

        // Assert
        unit.IsShutdown.ShouldBeFalse();
        unit.IsShutdown.ShouldBeFalse();
    }

    [Fact]
    public void OnMechRestart_DoesNothing_WhenUnitNotFound()
    {
        // Arrange
        var command = new UnitStartupCommand
        {
            GameOriginId = Guid.NewGuid(),
            UnitId = Guid.NewGuid(),
            IsAutomaticRestart = false,
            IsRestartPossible = true,
            Timestamp = DateTime.UtcNow
        };

        // Act & Assert - Should not throw
        Should.NotThrow(() => OnMechRestart(command));
    }

    [Fact]
    public void OnMechRestart_StartsUpUnit_WhenRestartRollSucceeds()
    {
        // Arrange
        var mechData = MechFactoryTests.CreateDummyMechData();
        var unitId = Guid.NewGuid();
        mechData.Id = unitId;

        var joinCommand = new JoinGameCommand
        {
            PlayerId = Guid.NewGuid(),
            PlayerName = "Player1",
            GameOriginId = Guid.NewGuid(),
            Units = [mechData],
            Tint = "#FF0000",
            PilotAssignments = []
        };

        OnPlayerJoined(joinCommand);
        var unit = Players.SelectMany(p => p.Units).First(u => u.Id == unitId);

        // First shut down the unit
        unit.Shutdown(new ShutdownData { Reason = ShutdownReason.Heat, Turn = 1 });
        unit.IsShutdown.ShouldBeTrue();

        var command = new UnitStartupCommand
        {
            GameOriginId = Guid.NewGuid(),
            UnitId = unitId,
            IsAutomaticRestart = false,
            IsRestartPossible = true,
            AvoidShutdownRoll = new AvoidShutdownRollData
            {
                HeatLevel = 10,
                DiceResults = [4, 5],
                AvoidNumber = 8,
                IsSuccessful = true
            },
            Timestamp = DateTime.UtcNow
        };

        // Act
        OnMechRestart(command);

        // Assert
        unit.IsShutdown.ShouldBeFalse();
        unit.IsShutdown.ShouldBeFalse();
    }
    
    [Fact]
    public void OnMechRestart_StartsUpUnit_WhenAutomaticRestart()
    {
        // Arrange
        var mechData = MechFactoryTests.CreateDummyMechData();
        var unitId = Guid.NewGuid();
        mechData.Id = unitId;

        var joinCommand = new JoinGameCommand
        {
            PlayerId = Guid.NewGuid(),
            PlayerName = "Player1",
            GameOriginId = Guid.NewGuid(),
            Units = [mechData],
            Tint = "#FF0000",
            PilotAssignments = []
        };

        OnPlayerJoined(joinCommand);
        var unit = Players.SelectMany(p => p.Units).First(u => u.Id == unitId);

        // First shut down the unit
        unit.Shutdown(new ShutdownData { Reason = ShutdownReason.Heat, Turn = 1 });
        unit.IsShutdown.ShouldBeTrue();

        var command = new UnitStartupCommand
        {
            GameOriginId = Guid.NewGuid(),
            UnitId = unitId,
            IsAutomaticRestart = true,
            IsRestartPossible = true,
            AvoidShutdownRoll = null,
            Timestamp = DateTime.UtcNow
        };

        // Act
        OnMechRestart(command);

        // Assert
        unit.IsShutdown.ShouldBeFalse();
        unit.IsShutdown.ShouldBeFalse();
    }

    [Fact]
    public void OnMechRestart_DoesNotStartUpUnit_WhenRestartIsImpossible()
    {
        // Arrange (same setup as above)
        var mechData = MechFactoryTests.CreateDummyMechData();
        var unitId = Guid.NewGuid();
        mechData.Id = unitId;
        OnPlayerJoined(new JoinGameCommand
        {
            PlayerId = Guid.NewGuid(),
            PlayerName = "Player1",
            GameOriginId = Guid.NewGuid(),
            Units = [mechData],
            Tint = "#FF0000",
            PilotAssignments = []
        });
        var unit = Players.SelectMany(p => p.Units).First(u => u.Id == unitId);
        unit.Shutdown(new ShutdownData { Reason = ShutdownReason.Heat, Turn = 1 });

        var command = new UnitStartupCommand
        {
            GameOriginId = Guid.NewGuid(),
            UnitId = unitId,
            IsAutomaticRestart = true,
            IsRestartPossible = false,
            AvoidShutdownRoll = null,
            Timestamp = DateTime.UtcNow
        };

        // Act
        OnMechRestart(command);

        // Assert
        unit.IsShutdown.ShouldBeTrue();
    }

    [Fact]
    public void OnMechRestart_DoesNotStartUpUnit_WhenRestartRollFails()
    {
        // Arrange
        var mechData = MechFactoryTests.CreateDummyMechData();
        var unitId = Guid.NewGuid();
        mechData.Id = unitId;

        var joinCommand = new JoinGameCommand
        {
            PlayerId = Guid.NewGuid(),
            PlayerName = "Player1",
            GameOriginId = Guid.NewGuid(),
            Units = [mechData],
            Tint = "#FF0000",
            PilotAssignments = []
        };

        OnPlayerJoined(joinCommand);
        var unit = Players.SelectMany(p => p.Units).First(u => u.Id == unitId);

        // First shut down the unit
        unit.Shutdown(new ShutdownData { Reason = ShutdownReason.Heat, Turn = 1 });
        unit.IsShutdown.ShouldBeTrue();

        var command = new UnitStartupCommand
        {
            GameOriginId = Guid.NewGuid(),
            UnitId = unitId,
            IsAutomaticRestart = false,
            IsRestartPossible = true,
            AvoidShutdownRoll = new AvoidShutdownRollData
            {
                HeatLevel = 15,
                DiceResults = [2, 3],
                AvoidNumber = 10,
                IsSuccessful = false
            },
            Timestamp = DateTime.UtcNow
        };

        // Act
        OnMechRestart(command);

        // Assert
        unit.IsShutdown.ShouldBeTrue();
    }
    
    [Fact]
    public void TurnChanges_ShouldNotBeNull()
    {
        // Assert 
        TurnChanges.ShouldNotBeNull();
    }

    [Fact]
    public void PhaseChanges_ShouldNotBeNull()
    {
        // Assert 
        PhaseChanges.ShouldNotBeNull();
    }

    [Fact]
    public void PhaseStepChanges_ShouldNotBeNull()
    {
        // Assert 
        PhaseStepChanges.ShouldNotBeNull();
    }

    [Fact]
    public void PilotingSkillCalculator_ShouldNotBeNull()
    {
        // Assert
        PilotingSkillCalculator.ShouldNotBeNull();
    }

    [Fact]
    public void OnMechFalling_ShouldCallAttemptStandup_WhenRollTypeIsStandupAttempt()
    {
        // Arrange
        var joinCommand = new JoinGameCommand
        {
            PlayerId = Guid.NewGuid(),
            PlayerName = "Player1",
            GameOriginId = Guid.NewGuid(),
            Units = [MechFactoryTests.CreateDummyMechData()],
            Tint = "#FF0000",
            PilotAssignments = []
        };
        OnPlayerJoined(joinCommand);
        var mech = Players.SelectMany(p => p.Units).First() as Mech;
        mech!.Deploy(new HexPosition(new HexCoordinates(1, 1), HexDirection.Bottom), null);
        mech.SetProne(HexDirection.Bottom);
        mech.StandupAttempts.ShouldBe(0);
        
        var command = new MechFallCommand
        {
            GameOriginId = Id,
            UnitId = mech.Id,
            FallPilotingSkillRoll = new PilotingSkillRollData
            {
                RollContext = new PilotingSkillRollContext(PilotingSkillRollType.StandupAttempt),
                DiceResults = [2,2],
                IsSuccessful = false,
                PsrBreakdown = new PsrBreakdown
                {
                    BasePilotingSkill = 0,
                    Modifiers = []
                }
            },
            DamageData = null
        };

        // Act
        OnMechFalling(command);

        // Assert - AttemptStandup was invoked: standup attempts counter incremented
        mech.StandupAttempts.ShouldBe(1);
    }

    [Fact]
    public void OnMechFalling_ShouldNotCallAttemptStandup_WhenRollTypeIsNotStandupAttempt()
    {
        // Arrange
        var joinCommand = new JoinGameCommand
        {
            PlayerId = Guid.NewGuid(),
            PlayerName = "Player1",
            GameOriginId = Guid.NewGuid(),
            Units = [MechFactoryTests.CreateDummyMechData()],
            Tint = "#FF0000",
            PilotAssignments = []
        };
        OnPlayerJoined(joinCommand);
        var mech = Players.SelectMany(p => p.Units).First() as Mech;
        mech!.Deploy(new HexPosition(new HexCoordinates(1, 1), HexDirection.Bottom), null);
        mech.SetProne(HexDirection.Bottom);
        mech.StandupAttempts.ShouldBe(0);
        
        var command = new MechFallCommand
        {
            GameOriginId = Id,
            UnitId = mech.Id,
            FallPilotingSkillRoll = new PilotingSkillRollData
            {
                RollContext = new PilotingSkillRollContext(PilotingSkillRollType.HeavyDamage),
                DiceResults = [2,2],
                IsSuccessful = false,
                PsrBreakdown = new PsrBreakdown
                {
                    BasePilotingSkill = 0,
                    Modifiers = []
                }
            },
            DamageData = null
        };

        // Act
        OnMechFalling(command);

        // Assert - AttemptStandup was NOT invoked: standup attempts counter remains 0
        mech.StandupAttempts.ShouldBe(0);
    }

    [Fact]
    public void OnMechSkidding_DoesNothing_WhenUnitNotFound()
    {
        // Arrange
        var command = new MechSkidCommand
        {
            GameOriginId = Id,
            UnitId = Guid.NewGuid(),
            SkidDistance = 1,
            DamageData = null
        };

        // Act & Assert - Should not throw
        Should.NotThrow(() => OnMechSkidding(command));
    }

    [Fact]
    public void OnMechSkidding_DoesNothing_WhenNoDamageData()
    {
        // Arrange
        var joinCommand = new JoinGameCommand
        {
            PlayerId = Guid.NewGuid(),
            PlayerName = "Player1",
            GameOriginId = Guid.NewGuid(),
            Units = [MechFactoryTests.CreateDummyMechData()],
            Tint = "#FF0000",
            PilotAssignments = []
        };
        OnPlayerJoined(joinCommand);
        var mech = Players.SelectMany(p => p.Units).First() as Mech;

        var command = new MechSkidCommand
        {
            GameOriginId = Id,
            UnitId = mech!.Id,
            SkidDistance = 1,
            DamageData = null
        };

        // Act & Assert - Should not throw
        Should.NotThrow(() => OnMechSkidding(command));
    }

    [Fact]
    public void OnMechSkidding_AppliesDamage_WhenDamageDataProvided()
    {
        // Arrange
        var joinCommand = new JoinGameCommand
        {
            PlayerId = Guid.NewGuid(),
            PlayerName = "Player1",
            GameOriginId = Guid.NewGuid(),
            Units = [MechFactoryTests.CreateDummyMechData()],
            Tint = "#FF0000",
            PilotAssignments = []
        };
        OnPlayerJoined(joinCommand);
        var mech = Players.SelectMany(p => p.Units).First() as Mech;
        mech!.Deploy(new HexPosition(new HexCoordinates(1, 1), HexDirection.Bottom), null);

        var hitLocations = new List<LocationHitData>
        {
            CreateHitDataForLocation(PartLocation.CenterTorso, 5, [], [])
        };
        var centerTorsoPart = mech.Parts[PartLocation.CenterTorso];
        var initialArmor = centerTorsoPart.CurrentArmor;

        var command = new MechSkidCommand
        {
            GameOriginId = Id,
            UnitId = mech.Id,
            SkidDistance = 2,
            DamageData = new FallingDamageData(
                HexDirection.Bottom,
                new HitLocationsData(hitLocations, 5),
                new DiceResult(3),
                HitDirection.Front)
        };

        // Act
        OnMechSkidding(command);

        // Assert
        centerTorsoPart.CurrentArmor.ShouldBe(initialArmor - 5);
    }

    [Fact]
    public void ValidateCommand_ShouldAutoValidateHullBreachCommand()
    {
        // Arrange
        var command = new HullBreachCommand
        {
            GameOriginId = Guid.NewGuid(),
            UnitId = Guid.NewGuid(),
            BreachedLocations = []
        };

        // Act
        var result = ValidateCommand(command);

        // Assert
        result.IsValid.ShouldBeTrue();
    }

    [Fact]
    public void ValidateCommand_ShouldAutoValidateTurnIncrementedCommand()
    {
        // Arrange
        var command = new TurnIncrementedCommand
        {
            GameOriginId = Guid.NewGuid(),
            TurnNumber = Turn + 1
        };

        // Act
        var result = ValidateCommand(command);

        // Assert
        result.IsValid.ShouldBeTrue();
    }

    [Fact]
    public void ValidateCommand_ShouldAutoValidateSetBattleMapCommand()
    {
        // Arrange
        var command = new SetBattleMapCommand
        {
            GameOriginId = Guid.NewGuid(),
            MapData = new BattleMapData { HexData = [] }
        };

        // Act
        var result = ValidateCommand(command);

        // Assert
        result.IsValid.ShouldBeTrue();
    }

    [Fact]
    public void ValidateCommand_ShouldAutoValidateWeaponAttackResolutionCommand()
    {
        // Arrange
        var command = new WeaponAttackResolutionCommand
        {
            ResolutionId = Guid.NewGuid(),
            GameOriginId = Guid.NewGuid(),
            PlayerId = Guid.NewGuid(),
            AttackerId = Guid.NewGuid(),
            TargetId = Guid.NewGuid(),
            WeaponData = new ComponentData
            {
                Name = "Test Weapon",
                Type = MakaMekComponent.MachineGun,
                Assignments = [new LocationSlotAssignment(PartLocation.RightArm, 0, 2)]
            },
            ResolutionData = new AttackResolutionData(10, [], false, HitDirection.Front, 0)
        };

        // Act
        var result = ValidateCommand(command);

        // Assert
        result.IsValid.ShouldBeTrue();
    }

    [Fact]
    public void ValidateCommand_ShouldAcceptWeaponAttackDeclarationWithNoTargets()
    {
        // Arrange: declaring no targets is how a unit says it will not attack.
        var command = new WeaponAttackDeclarationCommand
        {
            GameOriginId = Guid.NewGuid(),
            PlayerId = Guid.NewGuid(),
            UnitId = Guid.NewGuid(),
            WeaponTargets = []
        };

        // Act
        var result = ValidateCommand(command);

        // Assert
        result.IsValid.ShouldBeTrue();
    }

    [Fact]
    public void ValidateCommand_ShouldAcceptWeaponAttackDeclarationWithNullTargets()
    {
        // Arrange: a payload deserialized without the field at all.
        var command = new WeaponAttackDeclarationCommand
        {
            GameOriginId = Guid.NewGuid(),
            PlayerId = Guid.NewGuid(),
            UnitId = Guid.NewGuid(),
            WeaponTargets = null!
        };

        // Act
        var result = ValidateCommand(command);

        // Assert
        result.IsValid.ShouldBeTrue();
    }

    [Fact]
    public void ValidateCommand_ShouldAcceptWellFormedWeaponAttackDeclaration()
    {
        // Arrange: the ordinary case - a real weapon, mounted, aimed at something.
        var command = new WeaponAttackDeclarationCommand
        {
            GameOriginId = Guid.NewGuid(),
            PlayerId = Guid.NewGuid(),
            UnitId = Guid.NewGuid(),
            WeaponTargets =
            [
                new WeaponTargetData
                {
                    TargetId = Guid.NewGuid(),
                    IsPrimaryTarget = true,
                    Weapon = new ComponentData
                    {
                        Name = "Test Weapon",
                        Type = MakaMekComponent.MachineGun,
                        Assignments = [new LocationSlotAssignment(PartLocation.RightArm, 0, 2)]
                    }
                }
            ]
        };

        // Act
        var result = ValidateCommand(command);

        // Assert
        result.IsValid.ShouldBeTrue();
    }

    [Fact]
    public void ValidateCommand_ShouldRejectWeaponAttackDeclarationWithNullAssignments()
    {
        // Arrange: the other half of "no usable slot assignment" - absent rather than empty.
        var command = new WeaponAttackDeclarationCommand
        {
            GameOriginId = Guid.NewGuid(),
            PlayerId = Guid.NewGuid(),
            UnitId = Guid.NewGuid(),
            WeaponTargets =
            [
                new WeaponTargetData
                {
                    TargetId = Guid.NewGuid(),
                    IsPrimaryTarget = true,
                    Weapon = new ComponentData
                    {
                        Name = "Test Weapon",
                        Type = MakaMekComponent.MachineGun,
                        Assignments = null!
                    }
                }
            ]
        };

        // Act
        var result = ValidateCommand(command);

        // Assert
        result.IsValid.ShouldBeFalse();
        result.ErrorCode.ShouldBe(ErrorCode.ValidationFailed);
    }

    [Fact]
    public void ValidateCommand_ShouldRejectWeaponAttackDeclarationWithNullTarget()
    {
        // Arrange
        var command = new WeaponAttackDeclarationCommand
        {
            GameOriginId = Guid.NewGuid(),
            PlayerId = Guid.NewGuid(),
            UnitId = Guid.NewGuid(),
            WeaponTargets = [null!]
        };

        // Act
        var result = ValidateCommand(command);

        // Assert
        result.IsValid.ShouldBeFalse();
        result.ErrorCode.ShouldBe(ErrorCode.ValidationFailed);
    }

    [Fact]
    public void ValidateCommand_ShouldRejectWeaponAttackDeclarationWithNullWeapon()
    {
        // Arrange
        var command = new WeaponAttackDeclarationCommand
        {
            GameOriginId = Guid.NewGuid(),
            PlayerId = Guid.NewGuid(),
            UnitId = Guid.NewGuid(),
            WeaponTargets =
            [
                new WeaponTargetData
                {
                    TargetId = Guid.NewGuid(),
                    IsPrimaryTarget = true,
                    Weapon = null!
                }
            ]
        };

        // Act
        var result = ValidateCommand(command);

        // Assert
        result.IsValid.ShouldBeFalse();
        result.ErrorCode.ShouldBe(ErrorCode.ValidationFailed);
    }

    [Fact]
    public void ValidateCommand_ShouldRejectWeaponAttackDeclarationWithEmptyAssignments()
    {
        // Arrange
        var command = new WeaponAttackDeclarationCommand
        {
            GameOriginId = Guid.NewGuid(),
            PlayerId = Guid.NewGuid(),
            UnitId = Guid.NewGuid(),
            WeaponTargets =
            [
                new WeaponTargetData
                {
                    TargetId = Guid.NewGuid(),
                    IsPrimaryTarget = true,
                    Weapon = new ComponentData
                    {
                        Name = "Test Weapon",
                        Type = MakaMekComponent.MachineGun,
                        Assignments = []
                    }
                }
            ]
        };

        // Act
        var result = ValidateCommand(command);

        // Assert
        result.IsValid.ShouldBeFalse();
        result.ErrorCode.ShouldBe(ErrorCode.ValidationFailed);
    }

    [Fact]
    public void ValidateCommand_ShouldAutoValidateHeatUpdatedCommand()
    {
        // Arrange
        var command = new HeatUpdatedCommand
        {
            GameOriginId = Guid.NewGuid(),
            UnitId = Guid.NewGuid(),
            PreviousHeat = 0,
            HeatData = new HeatData
            {
                MovementHeatSources = [],
                WeaponHeatSources = [],
                ExternalHeatSources = [],
                DissipationData = new HeatDissipationData
                {
                    HeatSinks = 10,
                    EngineHeatSinks = 10,
                    DissipationPoints = 20,
                    WaterDissipationBonus = 0
                }
            }
        };

        // Act
        var result = ValidateCommand(command);

        // Assert
        result.IsValid.ShouldBeTrue();
    }

    [Fact]
    public void ValidateCommand_ShouldRejectUnknownCommand()
    {
        // Arrange
        var command = new StartPhaseCommand
        {
            GameOriginId = Guid.NewGuid(),
            Phase = PhaseNames.Start
        };

        // Act
        var result = ValidateCommand(command);

        // Assert
        result.IsValid.ShouldBeFalse();
    }

    [Fact]
    public void OnHullBreach_DoesNothing_WhenUnitNotFound()
    {
        // Arrange
        var command = new HullBreachCommand
        {
            GameOriginId = Guid.NewGuid(),
            UnitId = Guid.NewGuid(),
            BreachedLocations = []
        };

        // Act & Assert - Should not throw
        Should.NotThrow(() => OnHullBreach(command));
    }

    [Fact]
    public void OnHullBreach_ShouldApplyBreachToLocation()
    {
        // Arrange
        var joinCommand = new JoinGameCommand
        {
            PlayerId = Guid.NewGuid(),
            PlayerName = "Player1",
            GameOriginId = Guid.NewGuid(),
            Units = [MechFactoryTests.CreateDummyMechData()],
            Tint = "#FF0000",
            PilotAssignments = []
        };
        OnPlayerJoined(joinCommand);
        var mech = Players.SelectMany(p => p.Units).First() as Mech;

        var command = new HullBreachCommand
        {
            GameOriginId = Id,
            UnitId = mech!.Id,
            BreachedLocations =
            [
                new LocationHullBreachData(PartLocation.CenterTorso, true, null, null, 0)
            ]
        };

        // Act
        OnHullBreach(command);

        // Assert
        mech.Parts[PartLocation.CenterTorso].IsBreached.ShouldBeTrue();
    }

    [Fact]
    public void OnHullBreach_ShouldApplyBreachToAllLocations()
    {
        // Arrange
        var joinCommand = new JoinGameCommand
        {
            PlayerId = Guid.NewGuid(),
            PlayerName = "Player1",
            GameOriginId = Guid.NewGuid(),
            Units = [MechFactoryTests.CreateDummyMechData()],
            Tint = "#FF0000",
            PilotAssignments = []
        };
        OnPlayerJoined(joinCommand);
        var mech = Players.SelectMany(p => p.Units).First() as Mech;

        var command = new HullBreachCommand
        {
            GameOriginId = Id,
            UnitId = mech!.Id,
            BreachedLocations =
            [
                new LocationHullBreachData(PartLocation.CenterTorso, true, null, null, 0),
                new LocationHullBreachData(PartLocation.LeftArm, true, null, null, 0)
            ]
        };

        // Act
        OnHullBreach(command);

        // Assert
        mech.Parts[PartLocation.CenterTorso].IsBreached.ShouldBeTrue();
        mech.Parts[PartLocation.LeftArm].IsBreached.ShouldBeTrue();
    }

    [Fact]
    public void OnHullBreach_ShouldNotThrow_WhenLocationDoesNotExist()
    {
        // Arrange
        var joinCommand = new JoinGameCommand
        {
            PlayerId = Guid.NewGuid(),
            PlayerName = "Player1",
            GameOriginId = Guid.NewGuid(),
            Units = [MechFactoryTests.CreateDummyMechData()],
            Tint = "#FF0000",
            PilotAssignments = []
        };
        OnPlayerJoined(joinCommand);
        var mech = Players.SelectMany(p => p.Units).First() as Mech;

        var command = new HullBreachCommand
        {
            GameOriginId = Id,
            UnitId = mech!.Id,
            BreachedLocations =
            [
                new LocationHullBreachData((PartLocation)99, true, null, null, 0)
            ]
        };

        // Act & Assert - Should not throw for invalid location
        Should.NotThrow(() => OnHullBreach(command));
    }

    [Fact]
    public void SubscribeToCommands_ShouldSubscribeOnlyOnce_WhenCalledRepeatedly()
    {
        // Act
        SubscribeToTransport();
        SubscribeToTransport();

        // Assert
        _commandPublisher.Received(1).Subscribe(Arg.Any<Action<IGameCommand>>());
    }

    [Fact]
    public void UnsubscribeFromCommands_ShouldUnsubscribeOnlyOnce_WhenCalledRepeatedly()
    {
        // Arrange
        SubscribeToTransport();

        // Act
        UnsubscribeFromTransport();
        UnsubscribeFromTransport();

        // Assert
        _commandPublisher.Received(1).Unsubscribe(Arg.Any<Action<IGameCommand>>());
    }

    [Fact]
    public void UnsubscribeFromCommands_ShouldDoNothing_WhenNeverSubscribed()
    {
        // Act
        UnsubscribeFromTransport();

        // Assert
        _commandPublisher.DidNotReceive().Unsubscribe(Arg.Any<Action<IGameCommand>>());
    }

    [Fact]
    public void DisposeCommandResources_ShouldReleaseTheSubscription()
    {
        // Arrange
        SubscribeToTransport();

        // Act
        DisposeCommandResourcesForTests();

        // Assert
        _commandPublisher.Received(1).Unsubscribe(Arg.Any<Action<IGameCommand>>());
    }

    [Fact]
    public void DisposeCommandResources_WhenCalledTwice_CompletesCommandStreamOnce()
    {
        // Arrange - a derived game may release the command resources before the base Dispose
        SubscribeToTransport();
        var completions = 0;
        Commands.Subscribe(_ => { }, () => completions++);

        // Act & Assert - the second call must be a no-op instead of completing a disposed subject
        Should.NotThrow(DisposeCommandResourcesForTests);
        Should.NotThrow(DisposeCommandResourcesForTests);
        completions.ShouldBe(1);
        _commandPublisher.Received(1).Unsubscribe(Arg.Any<Action<IGameCommand>>());
    }

    [Fact]
    public void Dispose_WhenCalledTwice_CompletesStreamsOnceAndDoesNotThrow()
    {
        // Arrange
        var turnCompletions = 0;
        TurnChanges.Subscribe(_ => { }, () => turnCompletions++);

        // Act & Assert - explicit disposal followed by container disposal must stay a no-op
        Should.NotThrow(Dispose);
        Should.NotThrow(Dispose);
        turnCompletions.ShouldBe(1);
    }

    [Fact]
    public void Dispose_WithDisposingFalse_DoesNotReleaseManagedResources()
    {
        // Arrange - a derived type without managed cleanup still reaches the base through this path
        var turnCompletions = 0;
        TurnChanges.Subscribe(_ => { }, () => turnCompletions++);

        // Act
        Dispose(false);

        // Assert - owned Rx subjects stay alive for a later managed disposal
        turnCompletions.ShouldBe(0);
        Should.NotThrow(Dispose);
        turnCompletions.ShouldBe(1);
    }

    private void SubscribeToTransport() => SubscribeToCommands();

    private void UnsubscribeFromTransport() => UnsubscribeFromCommands();

    private void DisposeCommandResourcesForTests() => DisposeCommandResources();

    public override void HandleCommand(IGameCommand command)
    {
        // No-op for tests unless mocked
    }

    protected override PlayerControlType? GetLocalPlayerControlType(Guid playerId)
    {
        return null;
    }
}
