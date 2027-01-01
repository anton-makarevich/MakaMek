using NSubstitute;
using Sanet.Localization;
using Sanet.MakaMek.Core.Data.Game;
using Sanet.MakaMek.Core.Data.Game.Commands.Server;
using Sanet.MakaMek.Core.Data.Game.Mechanics;
using Sanet.MakaMek.Core.Data.Game.Mechanics.PhysicalAttacks;
using Sanet.MakaMek.Core.Data.Units;
using Sanet.MakaMek.Core.Data.Units.Components;
using Sanet.MakaMek.Core.Events;
using Sanet.MakaMek.Core.Models.Game;
using Sanet.MakaMek.Core.Models.Game.Dice;
using Sanet.MakaMek.Core.Models.Game.Mechanics;
using Sanet.MakaMek.Core.Models.Game.Mechanics.Modifiers.Attack;
using Sanet.MakaMek.Core.Models.Game.Mechanics.Modifiers.Penalties.MovementPenalties;
using Sanet.MakaMek.Core.Models.Game.Rules;
using Sanet.MakaMek.Core.Models.Units;
using Sanet.MakaMek.Core.Models.Units.Components;
using Sanet.MakaMek.Core.Models.Units.Components.Engines;
using Sanet.MakaMek.Core.Models.Units.Components.Internal;
using Sanet.MakaMek.Core.Models.Units.Components.Internal.Actuators;
using Sanet.MakaMek.Core.Models.Units.Components.Weapons.Energy;
using Sanet.MakaMek.Core.Models.Units.Mechs;
using Sanet.MakaMek.Core.Models.Units.Pilots;
using Sanet.MakaMek.Core.Tests.Utils;
using Sanet.MakaMek.Core.Utils;
using Sanet.MakaMek.Map.Models;
using Sanet.MakaMek.Map.Models.MovementCosts;
using Sanet.MakaMek.Map.Models.Terrains;
using Shouldly;
using Shouldly.ShouldlyExtensionMethods;

namespace Sanet.MakaMek.Core.Tests.Models.Units.Mechs;

public class MechTests
{
    private readonly IDiceRoller _diceRoller = Substitute.For<IDiceRoller>();
    private readonly IDamageTransferCalculator _damageTransferCalculator = Substitute.For<IDamageTransferCalculator>();

    public MechTests()
    {
        _damageTransferCalculator
            .CalculateExplosionDamage(Arg.Any<Unit>(), Arg.Any<PartLocation>(), Arg.Any<int>())
            .Returns([]);
    }

    private static List<UnitPart> CreateBasicPartsData(int engineRating = 100)
    {
        var engineData = new ComponentData
        {
            Type = MakaMekComponent.Engine,
            Assignments =
            [
                new LocationSlotAssignment(PartLocation.CenterTorso, 0, 3),
                new LocationSlotAssignment(PartLocation.CenterTorso, 7, 3)
            ],
            SpecificData = new EngineStateData(EngineType.Fusion, engineRating)
        };
        var centerTorso = new CenterTorso("CenterTorso", 31, 10, 6);
        centerTorso.TryAddComponent(new Engine(engineData), [0, 1, 2, 7, 8, 9]).ShouldBeTrue();
        return
        [
            new Head("Head", 9, 3),
            centerTorso,
            new SideTorso("LeftTorso", PartLocation.LeftTorso, 25, 8, 6),
            new SideTorso("RightTorso", PartLocation.RightTorso, 25, 8, 6),
            new Arm("RightArm", PartLocation.RightArm, 17, 6),
            new Arm("LeftArm", PartLocation.LeftArm, 17, 6),
            new Leg("RightLeg", PartLocation.RightLeg, 25, 8),
            new Leg("LeftLeg", PartLocation.LeftLeg, 25, 8)
        ];
    }

    private static Mech CreateDeployedMechWithPilot()
    {
        var mech = new Mech("Test", "TST-1A", 50, CreateBasicPartsData());
        mech.AssignPilot(new MechWarrior("John", "Doe"));
        mech.Deploy(new HexPosition(new HexCoordinates(1, 1), HexDirection.Top), null);
        return mech;
    }
    
    private static LocationHitData CreateHitDataForLocation(PartLocation partLocation,
        int damage,
        int[]? aimedShotRoll = null,
        int[]? locationRoll = null)
    {
        return new LocationHitData(
        [
            new LocationDamageData(partLocation,
                damage-1,
                1,
                false)
        ], aimedShotRoll??[], locationRoll??[], partLocation);
    }

    [Fact]
    public void Mech_CanWalkBackwards_ButCannotRun()
    {
        // Arrange & Act
        var sut = new Mech("Test", "TST-1A", 50, CreateBasicPartsData());

        // Assert
        sut.CanMoveBackward(MovementType.Walk).ShouldBeTrue();
        sut.CanMoveBackward(MovementType.Run).ShouldBeFalse();
    }

    private static (Mech Mech, Masc Masc) CreateDeployedMascMech(int engineRating = 200)
    {
        var mech = new Mech("Test", "TST-1A", 50, CreateBasicPartsData(engineRating));
        mech.AssignPilot(new MechWarrior("Test", "Pilot"));
        mech.Deploy(new HexPosition(new HexCoordinates(1, 1), HexDirection.Top), null);
        var masc = new Masc();
        mech.Parts[PartLocation.LeftTorso].TryAddComponent(masc, [0]).ShouldBeTrue();
        return (mech, masc);
    }

    [Fact]
    public void RunModifier_UsesMascRate_WhenMascIsActive()
    {
        var (mech, masc) = CreateDeployedMascMech();

        mech.HasFunctionalMasc.ShouldBeTrue();
        mech.HasActiveMasc.ShouldBeFalse();
        mech.CanActivateMasc.ShouldBeTrue();
        mech.RunModifier.ShouldBe(1.5m);
        mech.GetMovementPoints(MovementType.Run).ShouldBe(6);

        masc.ApplyActivation(0);

        mech.HasActiveMasc.ShouldBeTrue();
        mech.CanActivateMasc.ShouldBeFalse();
        mech.RunModifier.ShouldBe(2m);
        mech.GetMovementPoints(MovementType.Run).ShouldBe(8);
    }

    [Fact]
    public void GetMovementPoints_Run_DoublesReducedWalkingMp_WhenMascIsActive()
    {
        var (mech, masc) = CreateDeployedMascMech();
        mech.GetAllComponents<UpperLegActuator>().First().Hit();
        mech.GetMovementPoints(MovementType.Walk).ShouldBe(3);
        mech.GetMovementPoints(MovementType.Run).ShouldBe(5);

        masc.ApplyActivation(0);

        mech.GetMovementPoints(MovementType.Run).ShouldBe(6);
    }

    [Fact]
    public void GetMovementPoints_Run_DropsBackToNormal_WhenMascIsDestroyed()
    {
        var (mech, masc) = CreateDeployedMascMech();
        masc.ApplyActivation(0);
        mech.GetMovementPoints(MovementType.Run).ShouldBe(8);

        masc.Hit();

        mech.HasFunctionalMasc.ShouldBeFalse();
        mech.HasActiveMasc.ShouldBeFalse();
        mech.RunModifier.ShouldBe(1.5m);
        mech.GetMovementPoints(MovementType.Run).ShouldBe(6);
    }

    [Fact]
    public void CanActivateMasc_IsFalse_WhenProneOrAlreadyMoved()
    {
        var (mech, _) = CreateDeployedMascMech();
        mech.SetProne();
        mech.CanActivateMasc.ShouldBeFalse();

        var (movedMech, _) = CreateDeployedMascMech();
        movedMech.Move(MovementPath.CreateSingleSegmentPath(movedMech.Position!), null, true);
        movedMech.CanActivateMasc.ShouldBeFalse();
    }

    [Fact]
    public void ResetTurnState_CompletesMascTurn()
    {
        var (mech, masc) = CreateDeployedMascMech();
        masc.ApplyActivation(1);

        mech.ResetTurnState();

        masc.WasUsedLastTurn.ShouldBeTrue();
        masc.IsActive.ShouldBeFalse();
        masc.ConsecutiveUseTier.ShouldBe(1);
    }

    [Fact]
    public void Height_Returns2_WhenStanding()
    {
        // Arrange & Act
        var sut = new Mech("Test", "TST-1A", 50, CreateBasicPartsData());

        // Assert
        sut.Height.ShouldBe(2, "standing mech should have height 2");
    }

    [Fact]
    public void Height_Returns1_WhenProne()
    {
        // Arrange
        var sut = new Mech("Test", "TST-1A", 50, CreateBasicPartsData());
        sut.SetProne();

        // Act & Assert
        sut.Height.ShouldBe(1, "prone mech should have height 1");
    }

    [Fact]
    public void Height_ReturnsStandingHeight_WhenProneButAirborne()
    {
        // Arrange - a pending DFA attacker that fell stays airborne until the attack resolves;
        // the rule's "two levels" is the standing height, so it must not drop to 1.
        var sut = new Mech("Test", "TST-1A", 50, CreateBasicPartsData());
        sut.Deploy(new HexPosition(new HexCoordinates(1, 0), HexDirection.Top, AirborneLevel: 3), null);
        sut.SetProne();

        // Act & Assert
        sut.Height.ShouldBe(2, "an airborne mech keeps the standing height even when prone");
    }

    [Fact]
    public void CloneUnit_DoesNotRestoreThePendingDfaAirborneState()
    {
        // Arrange
        var factory = new MechFactory(new TotalWarfareRulesProvider(),
            new ClassicBattletechComponentProvider(), Substitute.For<ILocalizationService>());
        var sut = factory.Create(MechFactoryTests.CreateDummyMechData());
        var start = new HexPosition(new HexCoordinates(1, 1), HexDirection.Bottom);
        sut.Deploy(start, null);
        sut.Move(MovementPath.CreateSingleSegmentPath(start, MovementType.Jump), null,
            isCompleted: true, stopAt: start with { AirborneLevel = 4 });
        sut.DeclarePhysicalAttack(new PhysicalAttackDeclarationData
        {
            AttackType = PhysicalAttackType.DFA,
            AttackerLimbs = [],
            TargetId = Guid.NewGuid()
        });

        // Act
        var data = sut.ToData();
        var clone = sut.CloneUnit(factory);

        // Assert - the position snapshot carries the level, but the declaration is not exported
        data.State!.Value.Position!.AirborneLevel.ShouldBe(4);
        clone.HasDeclaredPhysicalAttack.ShouldBeFalse();
        clone.Position.ShouldBeNull("the factory does not restore a position");
    }

    [Fact]
    public void CanHavePartialCover_ReturnsTrue_WhenStanding()
    {
        // Arrange & Act
        var sut = new Mech("Test", "TST-1A", 50, CreateBasicPartsData());

        // Assert
        sut.CanHavePartialCover.ShouldBeTrue("standing mech can have partial cover");
    }

    [Fact]
    public void CanHavePartialCover_ReturnsFalse_WhenProne()
    {
        // Arrange
        var sut = new Mech("Test", "TST-1A", 50, CreateBasicPartsData());
        sut.SetProne();

        // Act & Assert
        sut.CanHavePartialCover.ShouldBeFalse("prone mech cannot have partial cover");
    }

    [Fact]
    public void CanHavePartialCover_ReturnsFalse_WhenAirborne()
    {
        // Arrange
        var sut = new Mech("Test", "TST-1A", 50, CreateBasicPartsData());
        sut.Deploy(new HexPosition(new HexCoordinates(1, 0), HexDirection.Top, AirborneLevel: 3), null);

        // Act & Assert
        sut.CanHavePartialCover.ShouldBeFalse("an airborne mech cannot have partial cover");
    }

    [Fact]
    public void Constructor_InitializesAllParts()
    {
        // Arrange & Act
        var sut = new Mech("Test", "TST-1A", 50, CreateBasicPartsData());

        // Assert
        sut.Parts.Count.ShouldBe(8, "all mech locations should be initialized");
        sut.Parts.ShouldContainKey(PartLocation.Head);
        sut.Parts.ShouldContainKey(PartLocation.CenterTorso);
        sut.Parts.ShouldContainKey(PartLocation.LeftTorso);
        sut.Parts.ShouldContainKey(PartLocation.RightTorso);
        sut.Parts.ShouldContainKey(PartLocation.LeftArm);
        sut.Parts.ShouldContainKey(PartLocation.RightArm);
        sut.Parts.ShouldContainKey(PartLocation.LeftLeg);
        sut.Parts.ShouldContainKey(PartLocation.RightLeg);
        
        sut.Class.ShouldBe(WeightClass.Medium);
    }

    [Theory]
    [InlineData(PartLocation.LeftArm, PartLocation.LeftTorso)]
    [InlineData(PartLocation.RightArm, PartLocation.RightTorso)]
    [InlineData(PartLocation.LeftLeg, PartLocation.LeftTorso)]
    [InlineData(PartLocation.RightLeg, PartLocation.RightTorso)]
    [InlineData(PartLocation.LeftTorso, PartLocation.CenterTorso)]
    [InlineData(PartLocation.RightTorso, PartLocation.CenterTorso)]
    public void GetTransferLocation_ReturnsCorrectLocation(PartLocation from, PartLocation expected)
    {
        // Arrange
        var mech = new Mech("Test", "TST-1A", 50, CreateBasicPartsData());

        // Act
        var transferLocation = mech.GetTransferLocation(from);

        // Assert
        transferLocation.ShouldBe(expected);
    }

    [Fact]
    public void Move_ShouldUpdatePosition_AndTrackMovement()
    {
        // Arrange
        var mech = new Mech("Test", "TST-1A", 50, CreateBasicPartsData());
        var deployPosition = new HexPosition(new HexCoordinates(1, 1), HexDirection.Bottom);
        var newCoordinates = new HexPosition(new HexCoordinates(1, 2), HexDirection.BottomLeft);
        var path = new MovementPath([new PathSegment(deployPosition, newCoordinates, [new TerrainMovementCost { TerrainId = MakaMekTerrains.Clear, Value = 1 }])], MovementType.Walk);
        mech.Deploy(deployPosition, null);

        // Act
        mech.Move(path, null);

        // Assert
        mech.Position.ShouldBe(newCoordinates);
        mech.HasMoved.ShouldBeTrue();
        mech.MovementTaken.ShouldBe(path);
        mech.MovementPointsSpent.ShouldBe(path.TotalCost);
    }

    [Fact]
    public void Move_ShouldThrowException_WhenNotDeployed()
    {
        // Arrange
        var mech = new Mech("Test", "TST-1A", 50, CreateBasicPartsData());
        var newCoordinates = new HexPosition(new HexCoordinates(1, 2), HexDirection.BottomLeft);
    
        // Act
        var act = () => mech.Move(new MovementPath([
            new PathSegment(new HexPosition(1, 1, HexDirection.Bottom), newCoordinates, [new TerrainMovementCost { TerrainId = MakaMekTerrains.Clear, Value = 1 }])],
            MovementType.Walk), null);
    
        // Assert
        var ex = Should.Throw<InvalidOperationException>(act);
        ex.Message.ShouldBe("Unit is not deployed.");
    }

    [Fact]
    public void Move_WhenCalledTwice_ShouldAppendPaths()
    {
        // Arrange
        var mech = new Mech("Test", "TST-1A", 50, CreateBasicPartsData());
        var deployPosition = new HexPosition(new HexCoordinates(1, 1), HexDirection.Bottom);
        mech.Deploy(deployPosition, null);

        var firstPath = new MovementPath([
            new PathSegment(deployPosition, new HexPosition(new HexCoordinates(2, 1), HexDirection.Bottom), [new TerrainMovementCost { TerrainId = MakaMekTerrains.Clear, Value = 1 }])
        ], MovementType.Walk);
        var secondPath = new MovementPath([
            new PathSegment(new HexPosition(new HexCoordinates(2, 1), HexDirection.Bottom), new HexPosition(new HexCoordinates(3, 1), HexDirection.Bottom), [new TerrainMovementCost { TerrainId = MakaMekTerrains.Clear, Value = 1 }])
        ], MovementType.Walk);

        // Act
        mech.Move(firstPath, null, false);
        mech.Move(secondPath, null);

        // Assert
        mech.MovementTaken.ShouldNotBeNull();
        mech.MovementTaken.Segments.Count.ShouldBe(2);
        mech.MovementPointsSpent.ShouldBe(2);
    }

    [Fact]
    public void Move_WhenCalledTwice_ShouldAccumulateHexesTraveled()
    {
        // Arrange
        var mech = new Mech("Test", "TST-1A", 50, CreateBasicPartsData());
        var deployPosition = new HexPosition(new HexCoordinates(1, 1), HexDirection.Bottom);
        mech.Deploy(deployPosition, null);

        var firstPath = new MovementPath([
            new PathSegment(deployPosition, new HexPosition(new HexCoordinates(2, 1), HexDirection.Bottom), [new TerrainMovementCost { TerrainId = MakaMekTerrains.Clear, Value = 1 }])
        ], MovementType.Walk);
        var secondPath = new MovementPath([
            new PathSegment(new HexPosition(new HexCoordinates(2, 1), HexDirection.Bottom), new HexPosition(new HexCoordinates(3, 1), HexDirection.Bottom), [new TerrainMovementCost { TerrainId = MakaMekTerrains.Clear, Value = 1 }])
        ], MovementType.Walk);

        // Act
        mech.Move(firstPath, null, false);
        mech.Move(secondPath, null);

        // Assert - HexesTraveled counts both since both legs are in the same direction
        mech.MovementTaken!.HexesTraveled.ShouldBe(2);
    }

    [Fact]
    public void Move_WhenCalledTwiceWithNonContinuousCoordinates_ShouldReplacePath()
    {
        // Arrange
        var mech = new Mech("Test", "TST-1A", 50, CreateBasicPartsData());
        var deployPosition = new HexPosition(new HexCoordinates(1, 1), HexDirection.Bottom);
        mech.Deploy(deployPosition, null);

        var firstPath = new MovementPath([
            new PathSegment(deployPosition, new HexPosition(new HexCoordinates(2, 1), HexDirection.Bottom), [new TerrainMovementCost { TerrainId = MakaMekTerrains.Clear, Value = 1 }])
        ], MovementType.Walk);
        var secondPath = new MovementPath([
            new PathSegment(new HexPosition(new HexCoordinates(5, 5), HexDirection.Top), new HexPosition(new HexCoordinates(6, 5), HexDirection.Top), [new TerrainMovementCost { TerrainId = MakaMekTerrains.Clear, Value = 1 }])
        ], MovementType.Walk);

        // Act
        mech.Move(firstPath, null, false);
        mech.Move(secondPath, null);

        // Assert - second path should replace, not append
        mech.MovementTaken.ShouldNotBeNull();
        mech.MovementTaken.Segments.Count.ShouldBe(1);
        mech.MovementTaken.ShouldBe(secondPath);
    }

    [Fact]
    public void ResetTurnState_ShouldResetMovementTracking()
    {
        // Arrange
        var mech = new Mech("Test", "TST-1A", 50, CreateBasicPartsData());
        var deployPosition = new HexPosition(new HexCoordinates(1, 1), HexDirection.Bottom);
        var newCoordinates = new HexPosition(new HexCoordinates(1, 2), HexDirection.BottomLeft);
        mech.Deploy(deployPosition, null);
        mech.Move(new MovementPath([new PathSegment(deployPosition, newCoordinates, [new TerrainMovementCost { TerrainId = MakaMekTerrains.Clear, Value = 1 }])], MovementType.Walk), null);

        // Act
        mech.ResetTurnState();

        // Assert
        mech.Position.ShouldBe(newCoordinates);
        mech.HasMoved.ShouldBeFalse();
        mech.MovementTaken.ShouldBeNull();
        mech.MovementPointsSpent.ShouldBe(0);
    }

    [Fact]
    public void HeatDissipation_CalculatedBasedOnHeatSinks()
    {
        // Arrange
        var parts = CreateBasicPartsData();
        var centerTorso = parts.Single(p => p.Location == PartLocation.CenterTorso);
        centerTorso.TryAddComponent(new HeatSink()).ShouldBeTrue();
        centerTorso.TryAddComponent(new HeatSink()).ShouldBeTrue();
        var mech = new Mech("Test", "TST-1A", 50, parts);

        // Act
        var dissipation = mech.HeatDissipation;

        // Assert
        dissipation.ShouldBe(6, "2 heat sinks + 4 engine HS");
    }

    [Fact]
    public void DesignHeatDissipation_IgnoresDestroyedHeatSinks()
    {
        // Arrange
        var parts = CreateBasicPartsData();
        var centerTorso = parts.Single(p => p.Location == PartLocation.CenterTorso);
        centerTorso.TryAddComponent(new HeatSink()).ShouldBeTrue();
        centerTorso.TryAddComponent(new HeatSink()).ShouldBeTrue();
        var mech = new Mech("Test", "TST-1A", 50, parts);
        var sink = mech.GetAllComponents<HeatSink>().First();
        sink.Hit();

        // Assert
        mech.DesignHeatDissipation.ShouldBe(6, "2 mounted sinks + 4 engine sinks");
        mech.HeatDissipation.ShouldBe(5, "only available sinks count for gameplay");
    }

    [Fact]
    public void Status_StartsNotDeployed()
    {
        // Arrange & Act
        var sut = new Mech("Test", "TST-1A", 50, CreateBasicPartsData());

        // Assert
        sut.Status.ShouldBe(UnitStatus.NotDeployed);
    }

    [Fact]
    public void Status_IsNotDeployed_WhenUnitHasNoPosition_EvenWithoutPilot()
    {
        // Regression for #1979: a lobby unit shows only NotDeployed, never Active/Immobile.
        var sut = new Mech("Test", "TST-1A", 50, CreateBasicPartsData());

        sut.IsDeployed.ShouldBeFalse();
        sut.IsImmobile.ShouldBeTrue();
        sut.Status.ShouldBe(UnitStatus.NotDeployed);
    }

    [Fact]
    public void Status_IsNotDeployed_EvenWithConsciousPilot_WhenUnitHasNoPosition()
    {
        var sut = new Mech("Test", "TST-1A", 50, CreateBasicPartsData());
        var pilot = Substitute.For<IPilot>();
        pilot.IsConscious.Returns(true);
        sut.AssignPilot(pilot);

        sut.Status.ShouldBe(UnitStatus.NotDeployed);
    }

    [Fact]
    public void Status_IsActive_WhenDeployedWithConsciousPilot()
    {
        var sut = CreateDeployedMechWithPilot();

        sut.Status.ShouldBe(UnitStatus.Active);
    }

    [Fact]
    public void Shutdown_ChangesStatusToShutdown()
    {
        // Arrange
        var mech = CreateDeployedMechWithPilot();
        var shutdownData = new ShutdownData { Reason = ShutdownReason.Voluntary, Turn = 1 };

        // Act
        mech.Shutdown(shutdownData);

        // Assert
        mech.Status.ShouldHaveFlag(UnitStatus.Shutdown);
    }

    [Fact]
    public void Shutdown_Startup_RoundTrip_ClearsShutdownData()
    {
        var sut = CreateDeployedMechWithPilot();
        var shutdownData = new ShutdownData { Reason = ShutdownReason.Heat, Turn = 3 };

        sut.Shutdown(shutdownData);
        sut.IsShutdown.ShouldBeTrue();
        sut.CurrentShutdownData.ShouldBe(shutdownData);
        sut.Status.ShouldHaveFlag(UnitStatus.Shutdown);

        sut.Startup();

        sut.IsShutdown.ShouldBeFalse();
        sut.CurrentShutdownData.ShouldBeNull();
        sut.Status.ShouldBe(UnitStatus.Active);
    }

    [Fact]
    public void Shutdown_IsIgnored_WhenAlreadyShutdown()
    {
        var sut = CreateDeployedMechWithPilot();
        var first = new ShutdownData { Reason = ShutdownReason.Voluntary, Turn = 1 };
        var second = new ShutdownData { Reason = ShutdownReason.Heat, Turn = 2 };
        sut.Shutdown(first);

        sut.Shutdown(second);

        sut.CurrentShutdownData.ShouldBe(first);
    }

    [Fact]
    public void Startup_ChangesStatusToActive()
    {
        // Arrange
        var sut = CreateDeployedMechWithPilot();
        var shutdownData = new ShutdownData { Reason = ShutdownReason.Voluntary, Turn = 1 };
        sut.Shutdown(shutdownData);

        // Act
        sut.Startup();

        // Assert
        sut.Status.ShouldBe(UnitStatus.Active);
    }

    [Fact]
    public void SetProne_AddsProneStatus()
    {
        // Arrange
        var mech = CreateDeployedMechWithPilot();

        // Act
        mech.SetProne();

        // Assert
        (mech.Status & UnitStatus.Prone).ShouldBe(UnitStatus.Prone);
        mech.IsProne.ShouldBeTrue();
    }

    [Fact]
    public void Status_IncludesProneAndShutdown_WhenBothFactsHold()
    {
        var mech = CreateDeployedMechWithPilot();
        mech.SetProne();
        mech.Shutdown(new ShutdownData { Reason = ShutdownReason.Heat, Turn = 1 });

        mech.Status.ShouldBe(UnitStatus.Shutdown | UnitStatus.Prone | UnitStatus.Immobile);
    }

    [Fact]
    public void Status_IsDestroyed_Exclusively_RegardlessOfOtherFacts()
    {
        var mech = CreateDeployedMechWithPilot();
        mech.SetProne();
        mech.Shutdown(new ShutdownData { Reason = ShutdownReason.Heat, Turn = 1 });
        mech.MarkDestroyed();

        mech.Status.ShouldBe(UnitStatus.Destroyed);
    }

    [Fact]
    public void Status_IsDestroyed_WhenHeadIsDestroyed()
    {
        var mech = CreateDeployedMechWithPilot();
        var head = mech.Parts[PartLocation.Head];
        head.ApplyDamage(head.MaxArmor + head.MaxStructure, HitDirection.Front);

        mech.Status.ShouldBe(UnitStatus.Destroyed);
    }

    [Fact]
    public void Status_IsDestroyed_WhenCenterTorsoIsDestroyed()
    {
        var mech = CreateDeployedMechWithPilot();
        var centerTorso = mech.Parts[PartLocation.CenterTorso];
        centerTorso.ApplyDamage(centerTorso.MaxArmor + centerTorso.MaxStructure, HitDirection.Front);

        mech.Status.ShouldBe(UnitStatus.Destroyed);
    }

    [Fact]
    public void IsProne_StaysTrue_WhenProneMechIsDestroyed()
    {
        var mech = CreateDeployedMechWithPilot();
        mech.SetProne();
        mech.MarkDestroyed();

        mech.IsProne.ShouldBeTrue();
        mech.Height.ShouldBe(1);
    }

    [Fact]
    public void Startup_OnDestroyedUnit_KeepsStatusDestroyed()
    {
        var mech = CreateDeployedMechWithPilot();
        mech.Shutdown(new ShutdownData { Reason = ShutdownReason.Voluntary, Turn = 1 });
        mech.MarkDestroyed();

        mech.Startup();

        mech.Status.ShouldBe(UnitStatus.Destroyed);
        mech.IsDestroyed.ShouldBeTrue();
    }

    [Fact]
    public void Shutdown_OnDestroyedUnit_IsNoOp()
    {
        var mech = CreateDeployedMechWithPilot();
        mech.MarkDestroyed();

        mech.Shutdown(new ShutdownData { Reason = ShutdownReason.Voluntary, Turn = 1 });

        mech.IsShutdown.ShouldBeFalse();
        mech.Status.ShouldBe(UnitStatus.Destroyed);
    }

    [Fact]
    public void IsOutOfCommission_BecomesTrue_WhenPilotIsKilledOutsideDamageFlow()
    {
        var mech = CreateDeployedMechWithPilot();
        var pilot = (MechWarrior)mech.Pilot!;
        mech.DeclarePhysicalAttack(new PhysicalAttackDeclarationData
        {
            AttackType = PhysicalAttackType.Charge,
            AttackerLimbs = [],
            TargetId = Guid.NewGuid()
        });

        pilot.Kill();

        mech.IsDestroyed.ShouldBeFalse();
        mech.IsOutOfCommission.ShouldBeTrue();
        mech.Status.ShouldBe(UnitStatus.OutOfCommission);
        mech.HasDeclaredPhysicalAttack.ShouldBeFalse();
        mech.Events.Count(e => e.Type == UiEventType.UnitDestroyed).ShouldBe(0);
    }

    [Fact]
    public void IsOutOfCommission_KeepsPendingDfa_WhenPilotIsKilledOutsideDamageFlow()
    {
        var mech = CreateDeployedMechWithPilot();
        var start = mech.Position!;
        var dfaStop = start with { AirborneLevel = 4 };
        mech.Move(MovementPath.CreateSingleSegmentPath(start, MovementType.Jump), null,
            isCompleted: true, stopAt: dfaStop);
        mech.DeclarePhysicalAttack(new PhysicalAttackDeclarationData
        {
            AttackType = PhysicalAttackType.DFA,
            AttackerLimbs = [],
            TargetId = Guid.NewGuid()
        });
        var pilot = (MechWarrior)mech.Pilot!;

        pilot.Kill();

        mech.IsDestroyed.ShouldBeFalse();
        mech.IsOutOfCommission.ShouldBeTrue();
        mech.HasDeclaredPhysicalAttack.ShouldBeTrue();
        mech.DeclaredPhysicalAttack!.AttackType.ShouldBe(PhysicalAttackType.DFA);
        mech.Position!.AirborneLevel.ShouldBe(4);
        mech.Events.Count(e => e.Type == UiEventType.UnitDestroyed).ShouldBe(0);
    }

    [Fact]
    public void IsOutOfCommission_BecomesTrue_WhenPilotDiesFromLethalHitOutsideDamageFlow()
    {
        var mech = CreateDeployedMechWithPilot();
        var pilot = (MechWarrior)mech.Pilot!;

        pilot.Hit(MechWarrior.DefaultHealth);

        mech.IsDestroyed.ShouldBeFalse();
        mech.IsOutOfCommission.ShouldBeTrue();
        mech.Status.ShouldBe(UnitStatus.OutOfCommission);
        mech.Events.Count(e => e.Type == UiEventType.UnitDestroyed).ShouldBe(0);
    }

    [Fact]
    public void AssignPilot_WithHealthyPilot_RestoresOperationalUnitAfterPilotLoss()
    {
        var mech = CreateDeployedMechWithPilot();
        var pilot = (MechWarrior)mech.Pilot!;
        pilot.Kill();
        mech.IsOutOfCommission.ShouldBeTrue();

        mech.AssignPilot(new MechWarrior("Jane", "Roe"));

        mech.IsDestroyed.ShouldBeFalse();
        mech.IsOutOfCommission.ShouldBeFalse();
        mech.Status.ShouldBe(UnitStatus.Active);
    }

    [Fact]
    public void AssignPilot_WithHealthyPilot_DoesNotReviveStructurallyDestroyedMech()
    {
        var mech = CreateDeployedMechWithPilot();
        mech.MarkDestroyed();

        mech.AssignPilot(new MechWarrior("Jane", "Roe"));

        mech.IsDestroyed.ShouldBeTrue();
        mech.IsOutOfCommission.ShouldBeTrue();
        mech.Status.ShouldBe(UnitStatus.Destroyed);
    }

    [Fact]
    public void IsDestroyed_BecomesFalse_WhenCriticalPartIsRestored()
    {
        var mech = CreateDeployedMechWithPilot();
        var head = mech.Parts[PartLocation.Head];
        head.ApplyDamage(head.MaxArmor + head.MaxStructure, HitDirection.Front);
        mech.IsDestroyed.ShouldBeTrue();

        head.RestoreState(head.MaxArmor, head.MaxStructure, false);
        mech.UpdateDestroyedStatus();

        mech.IsDestroyed.ShouldBeFalse();
        mech.Status.ShouldNotBe(UnitStatus.Destroyed);
    }

    [Fact]
    public void IsDestroyed_BecomesFalse_WhenCriticalPartIsRestoredAfterPilotReassignment()
    {
        var mech = CreateDeployedMechWithPilot();
        var head = mech.Parts[PartLocation.Head];
        head.ApplyDamage(head.MaxArmor + head.MaxStructure, HitDirection.Front);
        mech.IsDestroyed.ShouldBeTrue();

        mech.AssignPilot(new MechWarrior("Jane", "Roe"));
        mech.IsDestroyed.ShouldBeTrue();

        head.RestoreState(head.MaxArmor, head.MaxStructure, false);
        mech.UpdateDestroyedStatus();

        mech.IsDestroyed.ShouldBeFalse();
        mech.IsOutOfCommission.ShouldBeFalse();
        mech.Status.ShouldBe(UnitStatus.Active);
    }

    [Fact]
    public void MarkDestroyed_EmitsUnitDestroyedEventOnce()
    {
        var mech = CreateDeployedMechWithPilot();

        mech.MarkDestroyed();
        mech.MarkDestroyed();
        mech.UpdateDestroyedStatus();

        mech.Events.Count(e => e.Type == UiEventType.UnitDestroyed).ShouldBe(1);
    }

    [Fact]
    public void DestructionSideEffects_FireOnlyOnTransition()
    {
        var mech = CreateDeployedMechWithPilot();
        mech.DeclarePhysicalAttack(new PhysicalAttackDeclarationData
        {
            AttackType = PhysicalAttackType.Charge,
            AttackerLimbs = [],
            TargetId = Guid.NewGuid()
        });
        var centerTorso = mech.Parts[PartLocation.CenterTorso];
        var lethalHit = new List<LocationHitData>
        {
            new(
                [
                    new LocationDamageData(
                        PartLocation.CenterTorso,
                        centerTorso.CurrentArmor + centerTorso.CurrentStructure + 10,
                        0,
                        false)
                ],
                [],
                [],
                PartLocation.CenterTorso)
        };

        mech.ApplyDamage(lethalHit, HitDirection.Front);
        mech.ApplyDamage(lethalHit, HitDirection.Front);
        mech.MarkDestroyed();

        mech.IsDestroyed.ShouldBeTrue();
        mech.DeclaredPhysicalAttack.ShouldBeNull();
        mech.Events.Count(e => e.Type == UiEventType.UnitDestroyed).ShouldBe(1);
    }
    
    [Fact]
    public void SetProne_ChangesFacing_WhenProvidedAndDeployed()
    {
        // Arrange
        var mech = new Mech("Test", "TST-1A", 50, CreateBasicPartsData());
        mech.Deploy(new HexPosition(new HexCoordinates(0, 0), HexDirection.Top), null);

        // Act
        mech.SetProne(HexDirection.Bottom);

        // Assert
        mech.Position!.Facing.ShouldBe(HexDirection.Bottom);
    }

    [Fact]
    public void StandUp_RemovesProneStatus()
    {
        // Arrange
        var sut = new Mech("Test", "TST-1A", 50, CreateBasicPartsData());
        sut.Deploy(new HexPosition(new HexCoordinates(0, 0), HexDirection.Top), null);
        sut.SetProne();

        // Act
        sut.StandUp(HexDirection.Bottom);

        // Assert
        (sut.Status & UnitStatus.Prone).ShouldNotBe(UnitStatus.Prone);
        sut.IsProne.ShouldBeFalse();
        sut.Position!.Facing.ShouldBe(HexDirection.Bottom);
    }

    [Fact]
    public void CanStandup_ReturnsFalse_WhenMovementCompleted()
    {
        // Arrange
        var sut = new Mech("Test", "TST-1A", 50, CreateBasicPartsData());
        
        var pilot = Substitute.For<IPilot>();
        pilot.IsConscious.Returns(true);
        sut.AssignPilot(pilot);
        var deployPosition = new HexPosition(new HexCoordinates(0, 0), HexDirection.Top);
        sut.Deploy(deployPosition, null);
        sut.SetProne();

        sut.CanStandup().ShouldBeTrue();
        
        // Act
        sut.Move(MovementPath.CreateSingleSegmentPath(deployPosition), null, isCompleted: true);

        // Assert
        sut.HasMoved.ShouldBeTrue();
        sut.CanStandup().ShouldBeFalse();
    }

    [Theory]
    [InlineData(0, HexDirection.Top, HexDirection.TopRight, false)] // No rotation allowed
    [InlineData(1, HexDirection.Top, HexDirection.TopRight, true)] // 60 degrees allowed, within limit
    [InlineData(1, HexDirection.Top, HexDirection.Bottom, false)] // 60 degrees allowed, beyond the limit
    [InlineData(2, HexDirection.Top, HexDirection.BottomRight, true)] // 120 degrees allowed, within limit
    [InlineData(3, HexDirection.Top, HexDirection.Bottom, true)] // 180 degrees allowed, within limit
    public void RotateTorso_ShouldRespectPossibleTorsoRotation(
        int possibleRotation,
        HexDirection unitFacing,
        HexDirection targetFacing,
        bool shouldRotate)
    {
        // Arrange
        var parts = CreateBasicPartsData();
        var torsos = parts.OfType<Torso>().ToList();
        var sut = new Mech("Test", "TST-1A", 50, parts, possibleRotation);
        sut.Deploy(new HexPosition(new HexCoordinates(0, 0), unitFacing), null);

        // Act
        sut.RotateTorso(targetFacing);

        // Assert
        foreach (var torso in torsos)
        {
            torso.Facing.ShouldBe(shouldRotate ? targetFacing : unitFacing);
        }
    }

    [Fact]
    public void ApplyWeaponConfiguration_WhenTorsoRotationIsValid_ShouldRotateTorso()
    {
        var parts = CreateBasicPartsData();
        var torsos = parts.OfType<Torso>().ToList();
        var sut = new Mech("Test", "TST-1A", 50, parts, possibleTorsoRotation: 1);
        sut.Deploy(new HexPosition(new HexCoordinates(0, 0), HexDirection.Top), null);

        var configuration = new WeaponConfiguration
            {
                Type = WeaponConfigurationType.TorsoRotation,
                Value = (int)HexDirection.TopRight
            };

        sut.ApplyWeaponConfiguration(configuration);

        foreach (var torso in torsos)
        {
            torso.Facing.ShouldBe(HexDirection.TopRight);
        }
    }

    [Fact]
    public void ApplyWeaponConfiguration_WhenTorsoRotationIsInvalid_ShouldNotRotateTorso()
    {
        var parts = CreateBasicPartsData();
        var torsos = parts.OfType<Torso>().ToList();
        var sut = new Mech("Test", "TST-1A", 50, parts, possibleTorsoRotation: 1);
        sut.Deploy(new HexPosition(new HexCoordinates(0, 0), HexDirection.Top), null);

        var configuration = new WeaponConfiguration
            {
                Type = WeaponConfigurationType.TorsoRotation,
                Value = (int)HexDirection.Bottom
            };

        sut.ApplyWeaponConfiguration(configuration);

        foreach (var torso in torsos)
        {
            torso.Facing.ShouldBe(HexDirection.Top);
        }
    }

    [Fact]
    public void ApplyWeaponConfiguration_WhenArmsFlipIsNoop_ShouldLeaveStateUnchanged()
    {
        var parts = CreateBasicPartsData();
        var sut = new Mech("Test", "TST-1A", 50, parts);
        sut.Deploy(new HexPosition(new HexCoordinates(0, 0), HexDirection.Top), null);

        var configuration = new WeaponConfiguration
        {
            Type = WeaponConfigurationType.ArmsFlip,
            Value = (int)HexDirection.Top
        };

        // Act
        sut.ApplyWeaponConfiguration(configuration);

        // Assert
        sut.Position!.Facing.ShouldBe(HexDirection.Top);
    }

    [Fact]
    public void HasUsedTorsoTwist_WhenTorsosAlignedWithUnit_ShouldBeFalse()
    {
        // Arrange
        var parts = CreateBasicPartsData();
        var sut = new Mech("Test", "TST-1A", 50, parts);
        sut.Deploy(new HexPosition(new HexCoordinates(0, 0), HexDirection.Top), null);

        // Assert
        sut.HasUsedTorsoTwist.ShouldBeFalse();
    }

    [Fact]
    public void HasUsedTorsoTwist_WhenTorsosRotated_ShouldBeTrue()
    {
        // Arrange
        var parts = CreateBasicPartsData();
        var sut = new Mech("Test", "TST-1A", 50, parts);
        sut.Deploy(new HexPosition(new HexCoordinates(0, 0), HexDirection.Top), null);

        // Act
        sut.RotateTorso(HexDirection.TopRight);

        // Assert
        sut.HasUsedTorsoTwist.ShouldBeTrue();
    }

    [Theory]
    [InlineData(0, false)] // No rotation possible
    [InlineData(1, true)] // Normal rotation
    [InlineData(2, true)] // Extended rotation
    public void CanRotateTorso_ShouldRespectPossibleTorsoRotation(int possibleRotation, bool expected)
    {
        // Arrange
        var parts = CreateBasicPartsData();
        var sut = new Mech("Test", "TST-1A", 50, parts, possibleRotation);
        sut.Deploy(new HexPosition(new HexCoordinates(0, 0), HexDirection.Top), null);

        // Act & Assert
        sut.CanRotateTorso.ShouldBe(expected);
    }

    [Fact]
    public void CanRotateTorso_WhenTorsoAlreadyRotated_ShouldBeFalse()
    {
        // Arrange
        var parts = CreateBasicPartsData();
        var sut = new Mech("Test", "TST-1A", 50, parts);
        sut.Deploy(new HexPosition(new HexCoordinates(0, 0), HexDirection.Top), null);

        // Act
        sut.RotateTorso(HexDirection.TopRight);

        // Assert
        sut.CanRotateTorso.ShouldBeFalse();
    }

    [Fact]
    public void Constructor_ShouldSetDefaultPossibleTorsoRotation()
    {
        // Arrange & Act
        var sut = new Mech("Test", "TST-1A", 50, CreateBasicPartsData());

        // Assert
        sut.PossibleTorsoRotation.ShouldBe(1);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void Constructor_ShouldSetSpecifiedPossibleTorsoRotation(int rotation)
    {
        // Arrange & Act
        var sut = new Mech("Test", "TST-1A", 50, CreateBasicPartsData(), rotation);

        // Assert
        sut.PossibleTorsoRotation.ShouldBe(rotation);
    }

    [Fact]
    public void Constructor_DoesNotAssignPilot()
    {
        // Arrange & Act
        var sut = new Mech("Test", "TST-1A", 50, CreateBasicPartsData());

        // Assert
        sut.Pilot.ShouldBeNull();
    }

    [Fact]
    public void AssignPilot_WithValidPilot_AssignsPilotSuccessfully()
    {
        // Arrange
        var sut = new Mech("Test", "TST-1A", 50, CreateBasicPartsData());
        var pilot = new MechWarrior("John", "Doe");

        // Act
        sut.AssignPilot(pilot);

        // Assert
        sut.Pilot.ShouldBe(pilot);
    }

    [Fact]
    public void AssignPilot_WithValidPilot_SetsBidirectionalRelationship()
    {
        // Arrange
        var sut = new Mech("Test", "TST-1A", 50, CreateBasicPartsData());
        var pilot = new MechWarrior("John", "Doe");

        // Act
        sut.AssignPilot(pilot);

        // Assert
        sut.Pilot.ShouldBe(pilot);
        pilot.AssignedTo.ShouldBe(sut);
    }

    [Fact]
    public void AssignPilot_WhenPilotAlreadyAssignedToAnotherUnit_ReassignsPilot()
    {
        // Arrange
        var mech1 = new Mech("Test1", "TST-1A", 50, CreateBasicPartsData());
        var mech2 = new Mech("Test2", "TST-2A", 60, CreateBasicPartsData());
        var pilot = new MechWarrior("John", "Doe");

        // Initially assign pilot to mech1
        mech1.AssignPilot(pilot);

        // Act - reassign pilot to mech2
        mech2.AssignPilot(pilot);

        // Assert
        mech1.Pilot.ShouldBeNull();
        mech2.Pilot.ShouldBe(pilot);
        pilot.AssignedTo.ShouldBe(mech2);
    }

    [Fact]
    public void AssignPilot_WhenUnitAlreadyHasPilot_UnassignsPreviousPilot()
    {
        // Arrange
        var sut = new Mech("Test", "TST-1A", 50, CreateBasicPartsData());
        var pilot1 = new MechWarrior("John", "Doe");
        var pilot2 = new MechWarrior("Jane", "Smith");

        // Initially assign pilot1
        sut.AssignPilot(pilot1);

        // Act - assign pilot2
        sut.AssignPilot(pilot2);

        // Assert
        sut.Pilot.ShouldBe(pilot2);
        pilot1.AssignedTo.ShouldBeNull();
        pilot2.AssignedTo.ShouldBe(sut);
    }

    [Fact]
    public void UnassignPilot_WithAssignedPilot_RemovesBidirectionalRelationship()
    {
        // Arrange
        var sut = new Mech("Test", "TST-1A", 50, CreateBasicPartsData());
        var pilot = new MechWarrior("John", "Doe");
        sut.AssignPilot(pilot);

        // Act
        sut.UnassignPilot();

        // Assert
        sut.Pilot.ShouldBeNull();
        pilot.AssignedTo.ShouldBeNull();
    }

    [Fact]
    public void UnassignPilot_WithNoPilot_DoesNotThrow()
    {
        // Arrange
        var sut = new Mech("Test", "TST-1A", 50, CreateBasicPartsData());

        // Act & Assert - should not throw
        sut.UnassignPilot();
        sut.Pilot.ShouldBeNull();
    }

    [Fact]
    public void ResetTurnState_ShouldResetTorsoRotation()
    {
        // Arrange
        var parts = CreateBasicPartsData();
        var torsos = parts.OfType<Torso>().ToList();
        var mech = new Mech("Test", "TST-1A", 50, parts);
        mech.Deploy(new HexPosition(new HexCoordinates(1, 1), HexDirection.BottomRight), null);

        // Rotate torsos in a different direction
        mech.RotateTorso(HexDirection.Bottom);

        // Verify torsos are rotated
        foreach (var torso in torsos)
        {
            torso.Facing.ShouldBe(HexDirection.Bottom, "Torso should be rotated before reset");
        }

        // Act
        mech.ResetTurnState();

        // Assert
        foreach (var torso in torsos)
        {
            torso.Facing.ShouldBe(HexDirection.BottomRight, "Torso should be reset to match unit facing");
        }
    }

    [Fact]
    public void ResetTurnState_ShouldResetWeaponTargets()
    {
        // Arrange
        var sut = new Mech("Test", "TST-1A", 50, CreateBasicPartsData());
        var weapon = new MediumLaser();
        // Attach a weapon to a part (e.g., right arm)
        var rightArm = sut.Parts[PartLocation.RightArm];
        rightArm.TryAddComponent(weapon).ShouldBeTrue();
        sut.Deploy(new HexPosition(new HexCoordinates(1, 1), HexDirection.BottomRight), null);
        // Set a dummy target
        var dummyTarget = new Mech("Dummy", "DMY-1A", 50, CreateBasicPartsData());
        sut.DeclareWeaponAttack([
            new WeaponTargetData
            {
                Weapon = weapon.ToData(),
                TargetId = dummyTarget.Id,
                IsPrimaryTarget = true
            }
        ]);
        sut.HasDeclaredWeaponAttack.ShouldBeTrue();
        sut.DeclaredWeaponTargets.ShouldNotBeNull();
        sut.DeclaredWeaponTargets.ShouldNotBeEmpty();

        // Act
        sut.ResetTurnState();

        // Assert
        sut.HasDeclaredWeaponAttack.ShouldBeFalse();
        sut.DeclaredWeaponTargets.ShouldBeNull();
    }

    [Fact]
    public void ResetTurnState_ShouldResetPhysicalAttackDeclaration()
    {
        // Arrange
        var sut = new Mech("Test", "TST-1A", 50, CreateBasicPartsData());
        sut.Deploy(new HexPosition(new HexCoordinates(1, 1), HexDirection.BottomRight), null);
        var dummyTarget = new Mech("Dummy", "DMY-1A", 50, CreateBasicPartsData());
        sut.DeclarePhysicalAttack(new PhysicalAttackDeclarationData
        {
            AttackType = PhysicalAttackType.Kick,
            AttackerLimbs = [PartLocation.LeftLeg],
            TargetId = dummyTarget.Id
        });
        sut.HasDeclaredPhysicalAttack.ShouldBeTrue();
        sut.DeclaredPhysicalAttack.ShouldNotBeNull();

        // Act
        sut.ResetTurnState();

        // Assert
        sut.HasDeclaredPhysicalAttack.ShouldBeFalse();
        sut.DeclaredPhysicalAttack.ShouldBeNull();
    }

    [Fact]
    public void DestroyingTheMech_ShouldClearAMovementAttackDeclaration()
    {
        // Arrange
        var sut = new Mech("Test", "TST-1A", 50, CreateBasicPartsData());
        sut.Deploy(new HexPosition(new HexCoordinates(1, 1), HexDirection.BottomRight), null);
        sut.DeclarePhysicalAttack(new PhysicalAttackDeclarationData
        {
            AttackType = PhysicalAttackType.DFA,
            AttackerLimbs = [],
            TargetId = Guid.NewGuid()
        });

        // Act - a blown-off head destroys the Mech
        sut.ApplyCriticalHits([
            new LocationCriticalHitsData(PartLocation.Head, [6, 6], 0, null, true)
        ]);

        // Assert
        sut.IsDestroyed.ShouldBeTrue();
        sut.HasDeclaredPhysicalAttack.ShouldBeFalse();
    }

    [Fact]
    public void DestroyingTheMech_ShouldNotClearAKickDeclaration()
    {
        // Arrange
        var sut = new Mech("Test", "TST-1A", 50, CreateBasicPartsData());
        sut.Deploy(new HexPosition(new HexCoordinates(1, 1), HexDirection.BottomRight), null);
        sut.DeclarePhysicalAttack(new PhysicalAttackDeclarationData
        {
            AttackType = PhysicalAttackType.Kick,
            AttackerLimbs = [PartLocation.LeftLeg],
            TargetId = Guid.NewGuid()
        });

        // Act
        sut.ApplyCriticalHits([
            new LocationCriticalHitsData(PartLocation.Head, [6, 6], 0, null, true)
        ]);

        // Assert
        sut.IsDestroyed.ShouldBeTrue();
        sut.DeclaredPhysicalAttack.ShouldNotBeNull();
    }


    [Theory]
    [InlineData(5, 8, 2)]
    [InlineData(4, 6, 0)]
    [InlineData(3, 5, 2)]
    public void GetMovement_ReturnsCorrectMPs(int walkMp, int runMp, int jumpMp)
    {
        // Arrange
        var parts = CreateBasicPartsData(walkMp*50);
        if (jumpMp > 0)
        {
            var centerTorso = parts.Single(p => p.Location == PartLocation.CenterTorso);
            centerTorso.TryAddComponent(new JumpJets()).ShouldBeTrue();
            centerTorso.TryAddComponent(new JumpJets()).ShouldBeTrue();
        }

        var mech = new Mech("Test", "TST-1A", 50, parts);

        // Act
        var walkingMp = mech.GetMovementPoints(MovementType.Walk);
        var runningMp = mech.GetMovementPoints(MovementType.Run);
        var jumpingMp = mech.GetMovementPoints(MovementType.Jump);

        // Assert
        walkingMp.ShouldBe(walkMp, "walking MP should match the base movement");
        runningMp.ShouldBe(runMp, "running MP should be 1.5x walking");
        jumpingMp.ShouldBe(jumpMp, "jumping MP should match the number of jump jets");
        
        mech.AvailableWalkingPoints.ShouldBe(walkingMp);
        mech.AvailableRunningPoints.ShouldBe(runningMp);
        mech.AvailableJumpingPoints.ShouldBe(jumpingMp);
    }

    [Theory]
    [InlineData(7, 6, 1, 5)] // walk 7, run 11, spent 6 → remaining walk 1, run 5
    [InlineData(7, 2, 5, 9)] // walk 7, run 11, spent 2 → remaining walk 5, run 9
    [InlineData(5, 0, 5, 8)] // no movement spent
    [InlineData(5, 5, 0, 3)] // walk 5, run 8, spent all 5 → remaining walk 0, run 3
    public void GetMovement_ReturnsCorrectMPs_WhenSomeMPsAreSpent(int walkMp, int spentMp, int expectedWalk, int expectedRun)
    {
        // Arrange
        var parts = CreateBasicPartsData(walkMp * 50);
        var mech = new Mech("Test", "TST-1A", 50, parts);
        mech.Deploy(new HexPosition(new HexCoordinates(0, 0), HexDirection.Top), null);
        var start = mech.Position!;

        // Act - spend MPs by moving
        if (spentMp > 0)
        {
            mech.Move(new MovementPath([
                new PathSegment(start, new HexPosition(new HexCoordinates(spentMp, 0), HexDirection.Top), [new TerrainMovementCost { TerrainId = MakaMekTerrains.Clear, Value = spentMp }])
            ], MovementType.Walk), null);
        }

        // Assert
        mech.GetMovementPoints(MovementType.Walk).ShouldBe(expectedWalk);
        mech.GetMovementPoints(MovementType.Run).ShouldBe(expectedRun);
    }

    [Fact]
    public void GetMovement_ReturnsCorrectRunMP_WhenSpentWhileRunning()
    {
        // The core bug: spent MPs were subtracted from walk base before the 1.5x run multiplier
        // Walk 7 → Run 11. Spend 6 while running. Remaining run MP should be 5, not 2.
        // Arrange
        var parts = CreateBasicPartsData(350); // engine 350 / 50 tons = 7 walk MP
        var mech = new Mech("Test", "TST-1A", 50, parts);
        mech.Deploy(new HexPosition(new HexCoordinates(0, 0), HexDirection.Top), null);
        var start = mech.Position!;

        // Act - spend 6 MPs running (each hex costs 1)
        mech.Move(new MovementPath([
            new PathSegment(start, new HexPosition(new HexCoordinates(6, 0), HexDirection.Top), [new TerrainMovementCost { TerrainId = MakaMekTerrains.Clear, Value = 6 }])
        ], MovementType.Run), null);

        // Assert - remaining should be total run MP minus spent
        mech.GetMovementPoints(MovementType.Walk).ShouldBe(1);  // 7 - 6
        mech.GetMovementPoints(MovementType.Run).ShouldBe(5);   // 11 - 6 (was incorrectly 2 before fix)
    }

    [Theory]
    // 2–7: 0, 8–9: 1, 10–11: 2, 12: 3 (torso), 1 (head/limb blown off)
    [InlineData(2, 0)]
    [InlineData(7, 0)]
    [InlineData(8, 1)]
    [InlineData(9, 1)]
    [InlineData(10, 2)]
    [InlineData(11, 2)]
    [InlineData(12, 3)]
    [InlineData(13, 0)]
    public void GetNumCriticalHits_ReturnsExpected(int roll, int expected)
    {
        MechCriticalHitExtensions.GetNumCriticalHits(roll).ShouldBe(expected);
    }

    [Fact]
    public void DetermineCriticalHits_ShouldReturnCountAndRollWithoutSelectingSlots()
    {
        // Arrange
        var part = new Leg("TestLeg", PartLocation.RightLeg, 0, 10);
        var mech = new Mech("TestChassis", "TestModel", 50, [part]);
        _diceRoller.Roll2D6().Returns([new DiceResult(4), new DiceResult(4)]);

        // Act
        var result = mech.DetermineCriticalHits(PartLocation.RightLeg, _diceRoller);

        // Assert
        result.ShouldNotBeNull();
        result.Roll.ShouldBe([4, 4]);
        result.NumCriticalHits.ShouldBe(1);
        result.HitComponents.ShouldBeNull();
        result.IsBlownOff.ShouldBeFalse();
        _diceRoller.DidNotReceive().RollD6();
    }

    [Fact]
    public void ResolveCriticalHitSlots_ShouldSelectSlotsForKnownCountWithoutDeterminingRoll()
    {
        // Arrange
        var part = new Leg("TestLeg", PartLocation.RightLeg, 0, 10);
        var mech = new Mech("TestChassis", "TestModel", 50, [part]);
        _diceRoller.RollD6().Returns(new DiceResult(1), new DiceResult(2));

        // Act
        var result = mech.ResolveCriticalHitSlots(
            PartLocation.RightLeg, 2, _diceRoller, _damageTransferCalculator);

        // Assert
        result.ShouldNotBeNull();
        result.Roll.ShouldBeEmpty();
        result.NumCriticalHits.ShouldBe(2);
        result.HitComponents.ShouldNotBeNull();
        result.HitComponents.Select(hit => hit.Slot).ShouldBe([0, 1]);
        _diceRoller.DidNotReceive().Roll2D6();
    }

    [Fact]
    public void CalculateCriticalHitsData_ShouldSetCriticalHits_WhenDamageExceedsArmorAndCritsRolled()
    {
        // Arrange
        var part = new Arm("TestArm", PartLocation.RightArm, 0, 10);
        var mech = new Mech("TestChassis", "TestModel", 50, [part]);
        for (var i = 1; i < part.TotalSlots; i++)
            part.TryAddComponent(new TestComponent()).ShouldBeTrue();
        
        _diceRoller.Roll2D6().Returns(
            [new DiceResult(5), new DiceResult(5)] // 10 total for crit roll
        );
        _diceRoller.RollD6().Returns(new DiceResult(2),
            new DiceResult(3),
            new DiceResult(4),
            new DiceResult(5));

        // Act
        var critsData = mech.CalculateCriticalHitsData(PartLocation.RightArm, _diceRoller, _damageTransferCalculator);

        // Assert
        critsData.ShouldNotBeNull();
        critsData.HitComponents.ShouldNotBeNull();
        critsData.HitComponents.Length.ShouldBe(2);
        critsData.HitComponents.FirstOrDefault(c => c.Slot == 2).ShouldNotBeNull();
        critsData.Roll.ShouldBe([5, 5]);
        critsData.NumCriticalHits.ShouldBe(2);
    }

    private class TestComponent() : Component(new EquipmentDefinition(
        "Test Component",
        MakaMekComponent.Masc));

    [Fact]
    public void CalculateCriticalHitsData_ShouldReturnOnlyAvailableInSecondGroup()
    {
        // Arrange
        var part = new Arm("TestArm", PartLocation.RightArm, 0, 10);
        var mech = new Mech("TestChassis", "TestModel", 50, [part]);
        for (var i = 1; i < 7; i++)
            part.TryAddComponent(new TestComponent()).ShouldBeTrue();

        _diceRoller.Roll2D6().Returns(
            [new DiceResult(5), new DiceResult(5)] // 10 total for crit roll
        );
        _diceRoller.RollD6().Returns(
            new DiceResult(4), // Second group of six slots
            new DiceResult(1), // Slot 6
            new DiceResult(2), // First group of six slots
            new DiceResult(2)); // Slot 1

        // Act
        var critsData = mech.CalculateCriticalHitsData(PartLocation.RightArm, _diceRoller, _damageTransferCalculator);

        // Assert
        critsData.ShouldNotBeNull();
        critsData.HitComponents.ShouldNotBeNull();
        critsData.HitComponents.Length.ShouldBe(2);
        critsData.HitComponents.FirstOrDefault(c => c.Slot == 6).ShouldNotBeNull();
    }

    [Fact]
    public void CalculateCriticalHitsData_ShouldSetCriticalHits_InSmallPart_WhenDamageExceedsArmorAndCritsRolled()
    {
        // Arrange
        var part = new Leg("TestLeg", PartLocation.RightLeg, 0, 10);
        var mech = new Mech("TestChassis", "TestModel", 50, [part]);

        _diceRoller.Roll2D6().Returns(
            [new DiceResult(5), new DiceResult(5)] // 10 total for crit roll
        );
        _diceRoller.RollD6().Returns(new DiceResult(2), new DiceResult(3), new DiceResult(4), new DiceResult(5));

        // Act
        var critsData = mech.CalculateCriticalHitsData(PartLocation.RightLeg, _diceRoller, _damageTransferCalculator);

        // Assert
        critsData.ShouldNotBeNull();
        critsData.HitComponents.ShouldNotBeNull();
        critsData.HitComponents.Length.ShouldBe(2);
        critsData.HitComponents.FirstOrDefault(c => c.Slot == 1).ShouldNotBeNull();
        critsData.HitComponents.FirstOrDefault(c => c.Slot == 2).ShouldNotBeNull();
    }

    [Fact]
    public void CalculateCriticalHitsData_ShouldNotSetCriticalHits_WhenNoCritsRolled()
    {
        // Arrange
        var part = new Arm("TestArm", PartLocation.RightArm, 0, 10);
        var mech = new Mech("TestChassis", "TestModel", 50, [part]);
        for (var i = 1; i < part.TotalSlots; i++)
            part.TryAddComponent(new TestComponent()).ShouldBeTrue();

        _diceRoller.Roll2D6().Returns(
            [new(3), new(3)] // 6 total for crit roll (no crits)
        );

        // Act
        var critsData = mech.CalculateCriticalHitsData(PartLocation.RightArm, _diceRoller, _damageTransferCalculator);

        // Assert
        critsData.ShouldNotBeNull();
        critsData.Roll.ShouldBe([3, 3]);
        critsData.NumCriticalHits.ShouldBe(0);
        critsData.HitComponents.ShouldBeNull();
    }

    [Theory]
    [InlineData(PartLocation.LeftArm)]
    [InlineData(PartLocation.RightLeg)]
    public void CalculateCriticalHitsData_ShouldAutoPickOnlyAvailableSlot(PartLocation location)
    {
        // Arrange
        UnitPart part = (location == PartLocation.LeftArm)
            ? new Arm("TestArm", location, 0, 10)
            : new Leg("TestLeg", location, 0, 10);

        foreach (var component in part.Components)
        {
            if (component.MountedAtFirstLocationSlots[0] != 1)
                component.Hit(); // destroy all components but first
        }

        var mech = new Mech("TestChassis", "TestModel", 50, [part]);

        _diceRoller.Roll2D6().Returns(
            [new DiceResult(4), new DiceResult(5)] // 9 total for crit roll
        );
        _diceRoller.RollD6().Returns(new DiceResult(1));

        // Act
        var critsData = mech.CalculateCriticalHitsData(location, _diceRoller, _damageTransferCalculator);

        // Assert
        critsData.ShouldNotBeNull();
        critsData.HitComponents.ShouldNotBeNull();
        critsData.HitComponents.Length.ShouldBe(1);
        critsData.HitComponents[0].Slot.ShouldBe(0);
    }

    [Fact]
    public void CalculateCriticalHitsData_ShouldReturnNull_WhenNoSlotsAvailable()
    {
        // Arrange
        var part = new Arm("TestArm", PartLocation.RightArm, 0, 10);
        part.CriticalHit(0); // destroy shoulder
        var mech = new Mech("TestChassis", "TestModel", 50, [part]);

        _diceRoller.Roll2D6().Returns(
            [new DiceResult(4), new DiceResult(5)] // 9 total for crit roll
        );

        // Act
        var critsData = mech.CalculateCriticalHitsData(PartLocation.RightArm, _diceRoller, _damageTransferCalculator);

        // Assert
        critsData?.HitComponents.ShouldBeNull();
    }

    [Fact]
    public void CalculateCriticalHitsData_ShouldSetIsBlownOff_WhenCriticalRollIs12AndLocationCanBeBlownOff()
    {
        // Arrange
        var part = new Arm("TestArm", PartLocation.RightArm, 0, 10);
        var mech = new Mech("TestChassis", "TestModel", 50, [part]);

        _diceRoller.Roll2D6().Returns(
            [new DiceResult(6), new DiceResult(6)] // 12 total for crit roll
        );

        // Act
        var critsData = mech.CalculateCriticalHitsData(PartLocation.RightArm, _diceRoller, _damageTransferCalculator);

        // Assert
        critsData.ShouldNotBeNull();
        critsData.IsBlownOff.ShouldBeTrue();
        critsData.NumCriticalHits.ShouldBe(0);
        critsData.HitComponents.ShouldBeNull();
    }

    [Fact]
    public void CalculateCriticalHitsData_ShouldNotSetIsBlownOff_WhenCriticalRollIs12AndLocationCannotBeBlownOff()
    {
        // Arrange
        var part = new CenterTorso("TestTorso", 0, 10, 6);
        var mech = new Mech("TestChassis", "TestModel", 50, [part]);

        _diceRoller.Roll2D6().Returns(
            [new DiceResult(6), new DiceResult(6)] // 12 total for crit roll
        );
        _diceRoller.RollD6().Returns(
            new DiceResult(4),
            new DiceResult(5),
            new DiceResult(6));

        // Act
        var critsData = mech.CalculateCriticalHitsData(PartLocation.CenterTorso, _diceRoller, _damageTransferCalculator);

        // Assert
        critsData.ShouldNotBeNull();
        critsData.IsBlownOff.ShouldBeFalse();
        critsData.NumCriticalHits.ShouldBe(3);
        critsData.HitComponents.ShouldNotBeNull();
    }

    [Fact]
    public void CalculateCriticalHitsData_ShouldAllowHittingMultiSlotComponent_AfterOneSlotIsHit()
    {
        // Arrange
        var mech = new Mech("Test", "TST-1A", 50, CreateBasicPartsData());
        var centerTorso = mech.Parts[PartLocation.CenterTorso];

        // Gyro is in slots 3-6 of center torso
        // First, hit slot 3
        centerTorso.CriticalHit(3);

        // Set up dice roller to return values that would hit slot 1
        _diceRoller.Roll2D6().Returns(
            [new DiceResult(5), new DiceResult(4)] // Total 9 for crit roll (1 crit)
        );
        _diceRoller.RollD6()
            .Returns(new DiceResult(4)); //that should go to the second group where only one slot is available (6) 

        // Act
        var critData = mech.CalculateCriticalHitsData(PartLocation.CenterTorso, _diceRoller, _damageTransferCalculator);

        // Assert
        critData.ShouldNotBeNull();
        critData.HitComponents.ShouldNotBeNull();

        // Verify that slot 3 is already marked as hit
        centerTorso.HitSlots.ShouldContain(3);
    }

    [Fact]
    public void CalculateCriticalHitsData_ShouldNotHang_WhenOnlySlotsAboveFiveRemain()
    {
        // Arrange: a 12-slot location where only the second group of six slots is available
        var part = new SideTorso("TestTorso", PartLocation.LeftTorso, 25, 8, 6);
        foreach (var slot in new[] { 6, 7, 8 })
            part.TryAddComponent(new TestComponent(), [slot]).ShouldBeTrue();
        var mech = new Mech("TestChassis", "TestModel", 50, [part]);

        _diceRoller.Roll2D6().Returns([new DiceResult(5), new DiceResult(5)]); // 2 critical hits
        _diceRoller.RollD6().Returns(new DiceResult(1)); // Always selects the empty first group

        // Act
        var critsData = mech.CalculateCriticalHitsData(PartLocation.LeftTorso, _diceRoller, _damageTransferCalculator);

        // Assert
        critsData.ShouldNotBeNull();
        critsData.HitComponents.ShouldNotBeNull();
        critsData.HitComponents.Length.ShouldBe(2);
        critsData.HitComponents.All(hit => hit.Slot is >= 6 and <= 8).ShouldBeTrue();
    }

    [Fact]
    public void CalculateCriticalHitsData_ShouldNotHang_WhenDieRepeatedlyHitsAnUnavailableSlot()
    {
        // Arrange: 10 of the 12 slots are filled and the die always selects empty slot 11
        var part = new Arm("TestArm", PartLocation.RightArm, 17, 6);
        for (var slot = 1; slot <= 9; slot++)
            part.TryAddComponent(new TestComponent(), [slot]).ShouldBeTrue();
        var mech = new Mech("TestChassis", "TestModel", 50, [part]);

        _diceRoller.Roll2D6().Returns([new DiceResult(4), new DiceResult(5)]); // 1 critical hit
        _diceRoller.RollD6().Returns(new DiceResult(6)); // Second group, slot 11

        // Act
        var critsData = mech.CalculateCriticalHitsData(PartLocation.RightArm, _diceRoller, _damageTransferCalculator);

        // Assert
        critsData.ShouldNotBeNull();
        critsData.HitComponents.ShouldNotBeNull();
        critsData.HitComponents.Length.ShouldBe(1);
        critsData.HitComponents[0].Slot.ShouldBeInRange(0, 9);
    }

    [Theory]
    [InlineData(1, 6)]
    [InlineData(6, 7)]
    public void CalculateCriticalHitsData_ShouldPickUniformFallback_WhenDiceNeverSelectAnAvailableSlot(
        int die, int expectedSlot)
    {
        // Arrange: a 12-slot location where only slots 6 and 7 hold components, and the
        // die always selects an empty slot (group 1 for a 1, slot 11 for a 6). The fallback
        // must not always return the first available slot.
        var part = new SideTorso("TestTorso", PartLocation.LeftTorso, 25, 8, 6);
        foreach (var slot in new[] { 6, 7 })
            part.TryAddComponent(new TestComponent(), [slot]).ShouldBeTrue();
        var mech = new Mech("TestChassis", "TestModel", 50, [part]);

        _diceRoller.Roll2D6().Returns([new DiceResult(4), new DiceResult(5)]); // 1 critical hit
        _diceRoller.RollD6().Returns(new DiceResult(die));

        // Act
        var critsData = mech.CalculateCriticalHitsData(PartLocation.LeftTorso, _diceRoller, _damageTransferCalculator);

        // Assert
        critsData.ShouldNotBeNull();
        critsData.HitComponents.ShouldNotBeNull();
        critsData.HitComponents.Length.ShouldBe(1);
        critsData.HitComponents[0].Slot.ShouldBe(expectedSlot);
    }

    [Fact]
    public void CalculateCriticalHitsData_ShouldUseTwelveSlotProcedure_WhenFewerThanSevenSlotsRemain()
    {
        // Arrange: a 12-slot location with only 3 available slots, all in the second group
        var part = new SideTorso("TestTorso", PartLocation.LeftTorso, 25, 8, 6);
        foreach (var slot in new[] { 6, 7, 8 })
            part.TryAddComponent(new TestComponent(), [slot]).ShouldBeTrue();
        var mech = new Mech("TestChassis", "TestModel", 50, [part]);

        _diceRoller.Roll2D6().Returns([new DiceResult(4), new DiceResult(5)]); // 1 critical hit
        _diceRoller.RollD6().Returns(new DiceResult(5), new DiceResult(1)); // Second group, slot 6

        // Act
        var critsData = mech.CalculateCriticalHitsData(PartLocation.LeftTorso, _diceRoller, _damageTransferCalculator);

        // Assert
        critsData.ShouldNotBeNull();
        critsData.HitComponents.ShouldNotBeNull();
        critsData.HitComponents.Length.ShouldBe(1);
        critsData.HitComponents[0].Slot.ShouldBe(6);
    }

    [Theory]
    [InlineData(1, 0)]
    [InlineData(2, 1)]
    [InlineData(3, 2)]
    [InlineData(4, 3)]
    [InlineData(5, 4)]
    [InlineData(6, 5)]
    public void CalculateCriticalHitsData_ShouldUseSingleDie_ForSixSlotLocation(int die, int expectedSlot)
    {
        // Arrange
        var part = new Leg("TestLeg", PartLocation.RightLeg, 25, 8);
        part.TryAddComponent(new TestComponent(), [4]).ShouldBeTrue();
        part.TryAddComponent(new TestComponent(), [5]).ShouldBeTrue();
        var mech = new Mech("TestChassis", "TestModel", 50, [part]);

        _diceRoller.Roll2D6().Returns([new DiceResult(4), new DiceResult(5)]); // 1 critical hit
        _diceRoller.RollD6().Returns(new DiceResult(die));

        // Act
        var critsData = mech.CalculateCriticalHitsData(PartLocation.RightLeg, _diceRoller, _damageTransferCalculator);

        // Assert
        critsData.ShouldNotBeNull();
        critsData.HitComponents.ShouldNotBeNull();
        critsData.HitComponents.Length.ShouldBe(1);
        critsData.HitComponents[0].Slot.ShouldBe(expectedSlot);
    }

    [Theory]
    [InlineData(1, 1, 0)]
    [InlineData(2, 6, 5)]
    [InlineData(3, 3, 2)]
    [InlineData(4, 1, 6)]
    [InlineData(5, 6, 11)]
    [InlineData(6, 4, 9)]
    public void CalculateCriticalHitsData_ShouldMapTwoDiceToTwelveSlots(int groupDie, int slotDie, int expectedSlot)
    {
        // Arrange: all 12 slots are available
        var part = new SideTorso("TestTorso", PartLocation.LeftTorso, 25, 8, 6);
        for (var slot = 0; slot < part.TotalSlots; slot++)
            part.TryAddComponent(new TestComponent(), [slot]).ShouldBeTrue();
        var mech = new Mech("TestChassis", "TestModel", 50, [part]);

        _diceRoller.Roll2D6().Returns([new DiceResult(4), new DiceResult(5)]); // 1 critical hit
        _diceRoller.RollD6().Returns(new DiceResult(groupDie), new DiceResult(slotDie));

        // Act
        var critsData = mech.CalculateCriticalHitsData(PartLocation.LeftTorso, _diceRoller, _damageTransferCalculator);

        // Assert
        critsData.ShouldNotBeNull();
        critsData.HitComponents.ShouldNotBeNull();
        critsData.HitComponents.Length.ShouldBe(1);
        critsData.HitComponents[0].Slot.ShouldBe(expectedSlot);
    }

    [Fact]
    public void CalculateCriticalHitsData_ShouldLoseExcessCriticalHits_WhenFewerSlotsThanCrits()
    {
        // Arrange: only 2 slots are available but the roll grants 3 critical hits
        var part = new SideTorso("TestTorso", PartLocation.LeftTorso, 25, 8, 6);
        part.TryAddComponent(new TestComponent(), [0]).ShouldBeTrue();
        part.TryAddComponent(new TestComponent(), [1]).ShouldBeTrue();
        var mech = new Mech("TestChassis", "TestModel", 50, [part]);

        _diceRoller.Roll2D6().Returns([new DiceResult(6), new DiceResult(6)]); // 3 critical hits
        _diceRoller.RollD6().Returns(new DiceResult(1));

        // Act
        var critsData = mech.CalculateCriticalHitsData(PartLocation.LeftTorso, _diceRoller, _damageTransferCalculator);

        // Assert
        critsData.ShouldNotBeNull();
        critsData.NumCriticalHits.ShouldBe(3);
        critsData.HitComponents.ShouldNotBeNull();
        critsData.HitComponents.Length.ShouldBe(2);
    }

    [Fact]
    public void CalculateCriticalHitsData_ShouldGiveEveryRemainingSlotAnEqualChance()
    {
        // Arrange: 4 available slots spread across both groups. Because an invalid
        // slot forces a reroll of both dice, every remaining slot must have an equal chance.
        var part = new SideTorso("TestTorso", PartLocation.LeftTorso, 25, 8, 6);
        foreach (var slot in new[] { 0, 7, 8, 9 })
            part.TryAddComponent(new TestComponent(), [slot]).ShouldBeTrue();
        var mech = new Mech("TestChassis", "TestModel", 50, [part]);

        var roller = new CyclingDiceRoller();
        var counts = new Dictionary<int, int> { [0] = 0, [7] = 0, [8] = 0, [9] = 0 };

        // The 36 two-dice outcomes contain exactly 12 valid ones: 3 for each slot
        for (var i = 0; i < 12; i++)
        {
            var critsData = mech.CalculateCriticalHitsData(
                PartLocation.LeftTorso, roller, _damageTransferCalculator);

            critsData.ShouldNotBeNull();
            critsData.HitComponents.ShouldNotBeNull();
            critsData.HitComponents.Length.ShouldBe(1);
            var slot = critsData.HitComponents[0].Slot;
            counts.ShouldContainKey(slot);
            counts[slot]++;
        }

        counts[0].ShouldBe(3);
        counts[7].ShouldBe(3);
        counts[8].ShouldBe(3);
        counts[9].ShouldBe(3);
    }

    private sealed class CyclingDiceRoller : IDiceRoller
    {
        private static readonly (int Group, int Slot)[] Pairs =
            Enumerable.Range(1, 6)
                .SelectMany(group => Enumerable.Range(1, 6).Select(slot => (group, slot)))
                .ToArray();

        private int _rollIndex;

        public DiceResult RollD6()
        {
            var pair = Pairs[(_rollIndex / 2) % Pairs.Length];
            var value = _rollIndex % 2 == 0 ? pair.Group : pair.Slot;
            _rollIndex++;
            return new DiceResult(value);
        }

        public List<DiceResult> Roll2D6() => [new DiceResult(5), new DiceResult(4)];
    }


    [Theory]
    [InlineData(0, 5, 5, 8)] // No heat, no penalty
    [InlineData(4, 5, 5, 8)] // Below the first threshold, no penalty
    [InlineData(5, 5, 4, 6)] // 5 heat, -1 MP
    [InlineData(9, 5, 4, 6)] // Top of the first tier, still -1 MP
    [InlineData(10, 5, 3, 5)] // 10 heat, -2 MP
    [InlineData(15, 5, 2, 3)] // 15 heat, -3 MP
    [InlineData(20, 5, 1, 2)] // 20 heat, -4 MP
    [InlineData(25, 5, 0, 0)] // 25 heat, -5 MP (reduced to 0)
    [InlineData(30, 5, 0, 0)] // 30+ heat, -5 MP and shutdown
    public void HeatShouldAffectMovementPoints(int heat, int baseMovement, int expectedWalkMp, int expectedRunMp)
    {
        // Arrange
        var sut = new Mech("Test", "TST-1A", 50, CreateBasicPartsData(baseMovement*50));

        // Act
        // Set heat and apply effects
        var heatData = new HeatData
        {
            MovementHeatSources = [],
            WeaponHeatSources =
            [
                new WeaponHeatData
                {
                    WeaponName = "TestWeapon",
                    HeatPoints = heat
                }
            ],
            ExternalHeatSources = [],
            DissipationData = default
        };

        // Apply heat effects
        sut.ApplyHeat(heatData);

        // Assert
        sut.GetMovementPoints(MovementType.Walk).ShouldBe(expectedWalkMp);
        sut.GetMovementPoints(MovementType.Run).ShouldBe(expectedRunMp);
        sut.MovementHeatPenalty?.Value.ShouldBe(baseMovement - expectedWalkMp);

        // Jumping MP should not be affected by heat
        var jumpJets = new JumpJets();
        var leftLeg = sut.Parts[PartLocation.LeftLeg];
        leftLeg.TryAddComponent(jumpJets).ShouldBeTrue();

        var originalJumpMp = jumpJets.JumpMp;
        sut.GetMovementPoints(MovementType.Jump).ShouldBe(originalJumpMp, "Jump MP should not be affected by heat");
    }
    
    [Fact]
    public void GetProjectedHeatValue_IncludesEngineHeat_WhenEngineIsDamaged()
    {
        // Arrange
        var sut = new Mech("Test", "TST-1A", 50, CreateBasicPartsData());
        var engine = sut.GetAllComponents<Engine>().First();
        engine.Hit();
    
        sut.GetProjectedHeatValue(Substitute.For<IRulesProvider>()).ShouldBe(5);
    }
    
    [Fact]
    public void GetProjectedHeatValue_CombinesAllHeatSources_WhenMultipleSourcesPresent()
    {
        // Arrange
        var sut = new Mech("Test", "TST-1A", 50, CreateBasicPartsData());
        sut.ApplyHeat(new HeatData
        {
            MovementHeatSources = [],
            WeaponHeatSources = [new WeaponHeatData { WeaponName = "Test", HeatPoints = 5 }],
            DissipationData = new HeatDissipationData
            {
                HeatSinks = 0,
                EngineHeatSinks = 0,
                DissipationPoints = 0,
                WaterDissipationBonus = 0
            },
            ExternalHeatSources = []
        });
        sut.ResetTurnState();
    
        var weapon = new MediumLaser();
        var leftArm = sut.Parts[PartLocation.LeftArm];
        leftArm.TryAddComponent(weapon).ShouldBeTrue();
        sut.WeaponAttackState.SetWeaponTarget(weapon, Substitute.For<IUnit>(), sut);
    
        var engine = sut.GetAllComponents<Engine>().First();
        engine.Hit();
    
        sut.GetProjectedHeatValue(Substitute.For<IRulesProvider>()).ShouldBe(13);
    }

    [Fact]
    public void CanJump_WhenMechIsProne_ShouldReturnFalse()
    {
        // Arrange
        var parts = CreateBasicPartsData();
        var leftLeg = parts.Single(p => p.Location == PartLocation.LeftLeg);
        leftLeg.TryAddComponent(new JumpJets()).ShouldBeTrue();

        var sut = new Mech("Test", "TST-1A", 50, parts);
        sut.SetProne();

        // Act & Assert
        sut.CanJump.ShouldBeFalse("Prone mechs should not be able to jump");
    }

    [Fact]
    public void CanJump_WhenMechStoodUpThisPhase_ShouldReturnFalse()
    {
        // Arrange
        var parts = CreateBasicPartsData();
        var leftLeg = parts.Single(p => p.Location == PartLocation.LeftLeg);
        leftLeg.TryAddComponent(new JumpJets()).ShouldBeTrue();

        var sut = new Mech("Test", "TST-1A", 50, parts);
        sut.RegisterStandupAttempt(MovementType.Walk); // This increments StandupAttempts

        // Act & Assert
        sut.CanJump.ShouldBeFalse("Mechs that stood up this phase should not be able to jump");
    }

    [Fact]
    public void CanJump_WhenNoJumpJetsAvailable_ShouldReturnFalse()
    {
        // Arrange
        var parts = CreateBasicPartsData();
        var sut = new Mech("Test", "TST-1A", 50, parts);

        // Act & Assert
        sut.CanJump.ShouldBeFalse("Mechs without jump jets should not be able to jump");
    }

    [Fact]
    public void CanJump_WhenJumpJetsDestroyed_ShouldReturnFalse()
    {
        // Arrange
        var parts = CreateBasicPartsData();
        var leftLeg = parts.Single(p => p.Location == PartLocation.LeftLeg);
        var jumpJets = new JumpJets();
        leftLeg.TryAddComponent(jumpJets).ShouldBeTrue();

        var sut = new Mech("Test", "TST-1A", 50, parts);

        // Destroy the jump jets
        jumpJets.Hit();

        // Act & Assert
        sut.CanJump.ShouldBeFalse("Mechs with destroyed jump jets should not be able to jump");
    }

    [Fact]
    public void CanJump_WhenAllConditionsMet_ShouldReturnTrue()
    {
        // Arrange
        var parts = CreateBasicPartsData();
        var leftLeg = parts.Single(p => p.Location == PartLocation.LeftLeg);
        leftLeg.TryAddComponent(new JumpJets()).ShouldBeTrue();

        var sut = new Mech("Test", "TST-1A", 50, parts);

        // Act & Assert
        sut.CanJump.ShouldBeTrue(
            "Mechs with functional jump jets that are not prone and haven't stood up should be able to jump");
    }

    [Fact]
    public void CanJump_AfterResetTurnState_ShouldReturnTrue()
    {
        // Arrange
        var parts = CreateBasicPartsData();
        var leftLeg = parts.Single(p => p.Location == PartLocation.LeftLeg);
        leftLeg.TryAddComponent(new JumpJets()).ShouldBeTrue();
        var rightLeg = parts.Single(p => p.Location == PartLocation.RightLeg);
        rightLeg.BlowOff(); // Should still be able to jump with just one leg
        rightLeg.IsBlownOff.ShouldBeTrue();

        var sut = new Mech("Test", "TST-1A", 50, parts);
        sut.RegisterStandupAttempt(MovementType.Walk); // This increments StandupAttempts
        sut.CanJump.ShouldBeFalse("Mech that attempted standup this phase should not be able to jump");

        // Reset turn state (this should reset StandupAttempts to 0)
        sut.ResetTurnState();

        // Act & Assert
        sut.CanJump.ShouldBeTrue("Mech should be able to jump after standing up and resetting turn state");
    }

    [Fact]
    public void GetMovementPoints_Jump_ShouldReturnZero_WhenInDepth2Water()
    {
        // Arrange
        var parts = CreateBasicPartsData();
        var leftLeg = parts.Single(p => p.Location == PartLocation.LeftLeg);
        leftLeg.TryAddComponent(new JumpJets()).ShouldBeTrue();
        var centerTorso = parts.Single(p => p.Location == PartLocation.CenterTorso);
        centerTorso.TryAddComponent(new JumpJets()).ShouldBeTrue();

        var sut = new Mech("Test", "TST-1A", 50, parts);
        var hex = new Hex(new HexCoordinates(1, 1));
        hex.AddTerrain(new WaterTerrain(-2));
        sut.Deploy(new HexPosition(new HexCoordinates(1, 1), HexDirection.Top), hex);

        // Act & Assert
        sut.GetMovementPoints(MovementType.Jump).ShouldBe(0,
            "Mech submerged in depth 2+ water cannot fire jump jets");
    }

    [Fact]
    public void GetMovementPoints_Jump_ShouldExcludeLegJumpJets_WhenInDepth1Water()
    {
        // Arrange - 1 JJ in each leg + 3 in torsos = 5 total, but only 3 usable in depth 1 water
        var parts = CreateBasicPartsData();
        var leftLeg = parts.Single(p => p.Location == PartLocation.LeftLeg);
        leftLeg.TryAddComponent(new JumpJets()).ShouldBeTrue();
        var rightLeg = parts.Single(p => p.Location == PartLocation.RightLeg);
        rightLeg.TryAddComponent(new JumpJets()).ShouldBeTrue();
        var centerTorso = parts.Single(p => p.Location == PartLocation.CenterTorso);
        centerTorso.TryAddComponent(new JumpJets()).ShouldBeTrue();
        var leftTorso = parts.Single(p => p.Location == PartLocation.LeftTorso);
        leftTorso.TryAddComponent(new JumpJets()).ShouldBeTrue();
        var rightTorso = parts.Single(p => p.Location == PartLocation.RightTorso);
        rightTorso.TryAddComponent(new JumpJets()).ShouldBeTrue();

        var sut = new Mech("Test", "TST-1A", 50, parts);
        var hex = new Hex(new HexCoordinates(1, 1));
        hex.AddTerrain(new WaterTerrain(-1));
        sut.Deploy(new HexPosition(new HexCoordinates(1, 1), HexDirection.Top), hex);

        // Act & Assert
        sut.GetMovementPoints(MovementType.Jump).ShouldBe(3,
            "Mech in depth 1 water can only use non-leg jump jets");
    }

    [Fact]
    public void GetMovementPoints_Jump_ShouldReturnAllJumpJets_WhenInDepth0Water()
    {
        // Arrange
        var parts = CreateBasicPartsData();
        var leftLeg = parts.Single(p => p.Location == PartLocation.LeftLeg);
        leftLeg.TryAddComponent(new JumpJets()).ShouldBeTrue();
        var centerTorso = parts.Single(p => p.Location == PartLocation.CenterTorso);
        centerTorso.TryAddComponent(new JumpJets()).ShouldBeTrue();

        var sut = new Mech("Test", "TST-1A", 50, parts);
        var hex = new Hex(new HexCoordinates(1, 1));
        hex.AddTerrain(new WaterTerrain(0));
        sut.Deploy(new HexPosition(new HexCoordinates(1, 1), HexDirection.Top), hex);

        // Act & Assert
        sut.GetMovementPoints(MovementType.Jump).ShouldBe(2,
            "Mech in depth 0 (shallow) water should use all available jump jets");
    }

    [Fact]
    public void CanJump_ShouldReturnFalse_WhenInDepth2Water()
    {
        // Arrange
        var parts = CreateBasicPartsData();
        var centerTorso = parts.Single(p => p.Location == PartLocation.CenterTorso);
        centerTorso.TryAddComponent(new JumpJets()).ShouldBeTrue();

        var sut = new Mech("Test", "TST-1A", 50, parts);
        var hex = new Hex(new HexCoordinates(1, 1));
        hex.AddTerrain(new WaterTerrain(-2));
        sut.Deploy(new HexPosition(new HexCoordinates(1, 1), HexDirection.Top), hex);

        // Act & Assert
        sut.CanJump.ShouldBeFalse("Mech submerged in depth 2+ water cannot jump");
    }

    [Fact]
    public void CanJump_ShouldReturnTrue_WhenInDepth1WaterWithTorsoJumpJets()
    {
        // Arrange
        var parts = CreateBasicPartsData();
        var centerTorso = parts.Single(p => p.Location == PartLocation.CenterTorso);
        centerTorso.TryAddComponent(new JumpJets()).ShouldBeTrue();

        var sut = new Mech("Test", "TST-1A", 50, parts);
        var hex = new Hex(new HexCoordinates(1, 1));
        hex.AddTerrain(new WaterTerrain(-1));
        sut.Deploy(new HexPosition(new HexCoordinates(1, 1), HexDirection.Top), hex);

        // Act & Assert
        sut.CanJump.ShouldBeTrue(
            "Mech in depth 1 water with torso jump jets should be able to jump");
    }

    [Fact]
    public void CanJump_ShouldReturnFalse_WhenInDepth1WaterWithOnlyLegJumpJets()
    {
        // Arrange
        var parts = CreateBasicPartsData();
        var leftLeg = parts.Single(p => p.Location == PartLocation.LeftLeg);
        leftLeg.TryAddComponent(new JumpJets()).ShouldBeTrue();

        var sut = new Mech("Test", "TST-1A", 50, parts);
        var hex = new Hex(new HexCoordinates(1, 1));
        hex.AddTerrain(new WaterTerrain(-1));
        sut.Deploy(new HexPosition(new HexCoordinates(1, 1), HexDirection.Top), hex);

        // Act & Assert
        sut.CanJump.ShouldBeFalse(
            "Mech in depth 1 water with only leg jump jets cannot jump");
    }

    [Fact]
    public void CanRun_ShouldReturnTrue_ForNewMech()
    {
        // Arrange
        var sut = new Mech("Test", "TST-1A", 50, CreateBasicPartsData());

        // Act & Assert
        sut.CanRun.ShouldBeTrue();
    }

    [Fact]
    public void CanRun_WhenMechIsProne_ShouldReturnTrue()
    {
        // Arrange
        var sut = new Mech("Test", "TST-1A", 50, CreateBasicPartsData());
        sut.SetProne();

        // Act & Assert
        sut.CanRun.ShouldBeTrue();
    }

    [Fact]
    public void CanRun_ShouldReturnFalse_WhenLegIsBlownOff()
    {
        // Arrange
        var sut = new Mech("Test", "TST-1A", 50, CreateBasicPartsData());
        var leg = sut.Parts[PartLocation.LeftLeg];
        leg.BlowOff();

        // Act & Assert
        sut.CanRun.ShouldBeFalse();
    }

    [Fact]
    public void CanRun_ShouldReturnFalse_WhenLegIsDestroyed()
    {
        // Arrange
        var sut = new Mech("Test", "TST-1A", 50, CreateBasicPartsData());
        var leg = sut.Parts[PartLocation.LeftLeg];
        leg.ApplyDamage(100, HitDirection.Front);
        leg.IsDestroyed.ShouldBeTrue();

        // Act & Assert
        sut.CanRun.ShouldBeFalse();
    }

    [Fact]
    public void IsPsrForJumpRequired_WithUndamagedGyro_ReturnsFalse()
    {
        // Arrange
        var sut = new Mech("Test", "TST-1A", 50, CreateBasicPartsData());

        var gyro = sut.GetAllComponents<Gyro>().First();

        // Act
        var result = sut.IsPsrForJumpRequired();

        // Assert
        result.ShouldBeFalse();
        gyro.Hits.ShouldBe(0);
    }

    [Fact]
    public void IsPsrForJumpRequired_WithDamagedGyro_ReturnsTrue()
    {
        // Arrange
        var sut = new Mech("Test", "TST-1A", 50, CreateBasicPartsData());
        var gyro = sut.GetAllComponents<Gyro>().First();
        gyro.Hit(); // Damage to the gyro (1 hit)

        // Act
        var result = sut.IsPsrForJumpRequired();

        // Assert
        result.ShouldBeTrue();
        gyro.Hits.ShouldBe(1);
        gyro.IsDestroyed.ShouldBeFalse();
    }

    [Fact]
    public void IsPsrForJumpRequired_WithDestroyedGyro_ReturnsFalse()
    {
        // Arrange
        var sut = new Mech("Test", "TST-1A", 50, CreateBasicPartsData());
        var gyro = sut.GetAllComponents<Gyro>().First();
        gyro.Hit(); // First hit
        gyro.Hit(); // Second hit - destroys the gyro

        // Act
        var result = sut.IsPsrForJumpRequired();

        // Assert
        result.ShouldBeFalse();
        gyro.Hits.ShouldBe(2);
        gyro.IsDestroyed.ShouldBeTrue();
    }

    [Fact]
    public void IsPsrForJumpRequired_WithOneDestroyedFootActuator_ReturnsTrue()
    {
        // Arrange
        var sut = new Mech("Test", "TST-1A", 50, CreateBasicPartsData());
        var footActuator = sut.GetAllComponents<FootActuator>().First();
        footActuator.Hit(); // Destroy the foot actuator

        // Act
        var result = sut.IsPsrForJumpRequired();

        // Assert
        result.ShouldBeTrue();
        footActuator.IsDestroyed.ShouldBeTrue();
    }

    [Fact]
    public void IsPsrForJumpRequired_WithMultipleDestroyedFootActuators_ReturnsTrue()
    {
        // Arrange
        var sut = new Mech("Test", "TST-1A", 50, CreateBasicPartsData());
        var footActuators = sut.GetAllComponents<FootActuator>().ToList();

        // Destroy all foot actuators
        foreach (var actuator in footActuators)
        {
            actuator.Hit();
        }

        // Act
        var result = sut.IsPsrForJumpRequired();

        // Assert
        result.ShouldBeTrue();
        footActuators.ShouldAllBe(actuator => actuator.IsDestroyed);
    }

    [Fact]
    public void IsPsrForJumpRequired_WithOneDestroyedHipActuator_ReturnsTrue()
    {
        // Arrange
        var sut = new Mech("Test", "TST-1A", 50, CreateBasicPartsData());
        var hipActuator = sut.GetAllComponents<HipActuator>().First();
        hipActuator.Hit(); // Destroy the hip actuator

        // Act
        var result = sut.IsPsrForJumpRequired();

        // Assert
        result.ShouldBeTrue();
        hipActuator.IsDestroyed.ShouldBeTrue();
    }

    [Fact]
    public void IsPsrForJumpRequired_WithMultipleDestroyedHipActuators_ReturnsTrue()
    {
        // Arrange
        var sut = new Mech("Test", "TST-1A", 50, CreateBasicPartsData());
        var hipActuators = sut.GetAllComponents<HipActuator>().ToList();

        // Destroy all hip actuators
        foreach (var actuator in hipActuators)
        {
            actuator.Hit();
        }

        // Act
        var result = sut.IsPsrForJumpRequired();

        // Assert
        result.ShouldBeTrue();
        hipActuators.ShouldAllBe(actuator => actuator.IsDestroyed);
    }

    [Fact]
    public void IsPsrForJumpRequired_WithOneDestroyedLowerLegActuator_ReturnsTrue()
    {
        // Arrange
        var sut = new Mech("Test", "TST-1A", 50, CreateBasicPartsData());
        var lowerLegActuator = sut.GetAllComponents<LowerLegActuator>().First();
        lowerLegActuator.Hit(); // Destroy the lower leg actuator

        // Act
        var result = sut.IsPsrForJumpRequired();

        // Assert
        result.ShouldBeTrue();
        lowerLegActuator.IsDestroyed.ShouldBeTrue();
    }

    [Fact]
    public void IsPsrForJumpRequired_WithMultipleDestroyedLowerLegActuators_ReturnsTrue()
    {
        // Arrange
        var sut = new Mech("Test", "TST-1A", 50, CreateBasicPartsData());
        var lowerLegActuators = sut.GetAllComponents<LowerLegActuator>().ToList();

        // Destroy all lower leg actuators
        foreach (var actuator in lowerLegActuators)
        {
            actuator.Hit();
        }

        // Act
        var result = sut.IsPsrForJumpRequired();

        // Assert
        result.ShouldBeTrue();
        lowerLegActuators.ShouldAllBe(actuator => actuator.IsDestroyed);
    }

    [Fact]
    public void IsPsrForJumpRequired_WithOneDestroyedUpperLegActuator_ReturnsTrue()
    {
        // Arrange
        var sut = new Mech("Test", "TST-1A", 50, CreateBasicPartsData());
        var upperLegActuator = sut.GetAllComponents<UpperLegActuator>().First();
        upperLegActuator.Hit(); // Destroy the upper leg actuator

        // Act
        var result = sut.IsPsrForJumpRequired();

        // Assert
        result.ShouldBeTrue();
        upperLegActuator.IsDestroyed.ShouldBeTrue();
    }

    [Fact]
    public void IsPsrForJumpRequired_WithMultipleDestroyedUpperLegActuators_ReturnsTrue()
    {
        // Arrange
        var sut = new Mech("Test", "TST-1A", 50, CreateBasicPartsData());
        var upperLegActuators = sut.GetAllComponents<UpperLegActuator>().ToList();

        // Destroy all upper leg actuators
        foreach (var actuator in upperLegActuators)
        {
            actuator.Hit();
        }

        // Act
        var result = sut.IsPsrForJumpRequired();

        // Assert
        result.ShouldBeTrue();
        upperLegActuators.ShouldAllBe(actuator => actuator.IsDestroyed);
    }

    [Fact]
    public void HeatDissipation_ShouldReduceHeatAndRestoreMovement()
    {
        // Arrange
        var sut = new Mech("Test", "TST-1A", 20, CreateBasicPartsData());

        // Set the initial heat to 15 (3 MP penalty)
        sut.ApplyHeat(new HeatData
        {
            MovementHeatSources = [],
            WeaponHeatSources =
            [
                new WeaponHeatData
                {
                    WeaponName = "TestWeapon",
                    HeatPoints = 15
                }
            ],
            ExternalHeatSources = [],
            DissipationData = default
        });

        // Verify initial state
        sut.GetMovementPoints(MovementType.Walk).ShouldBe(2, "Initial walking MP should be reduced by 3");

        // Act - apply heat with dissipation that reduces heat to 3
        sut.ApplyHeat(new HeatData
        {
            MovementHeatSources = [],
            WeaponHeatSources = [],
            ExternalHeatSources = [],
            DissipationData = new HeatDissipationData
            {
                DissipationPoints = 12,
                HeatSinks = 0,
                EngineHeatSinks = 0,
                WaterDissipationBonus = 0
            }
        });

        // Assert
        sut.CurrentHeat.ShouldBe(3, "Heat should be reduced by dissipation");
        sut.GetMovementPoints(MovementType.Walk).ShouldBe(5, "Walking MP should be fully restored");
        sut.GetMovementPoints(MovementType.Run).ShouldBe(8, "Running MP should be fully restored");
    }

    [Theory]
    [InlineData(0, 0)] // No heat, no penalty
    [InlineData(7, 0)] // Below the first threshold, no penalty
    [InlineData(8, 1)] // At the first threshold, +1 penalty
    [InlineData(12, 1)] // Between the first and second threshold, +1 penalty
    [InlineData(13, 2)] // At the second threshold, +2 penalty
    [InlineData(16, 2)] // Between the second and third threshold, +2 penalty
    [InlineData(17, 3)] // At the third threshold, +3 penalty
    [InlineData(23, 3)] // Between the third and fourth threshold, +3 penalty
    [InlineData(24, 4)] // At the fourth threshold, +4 penalty
    [InlineData(30, 4)] // Above the fourth threshold, +4 penalty
    public void AttackHeatPenalty_ShouldReturnCorrectPenalty(int heat, int expectedPenalty)
    {
        // Arrange
        var sut = new Mech("Test", "TST-1A", 50, CreateBasicPartsData());

        // Act
        // Set heat and apply effects
        var heatData = new HeatData
        {
            MovementHeatSources = [],
            WeaponHeatSources =
            [
                new WeaponHeatData
                {
                    WeaponName = "TestWeapon",
                    HeatPoints = heat
                }
            ],
            ExternalHeatSources = [],
            DissipationData = default
        };

        // Apply heat effects
        sut.ApplyHeat(heatData);

        // Assert
        sut.AttackHeatPenalty?.Value.ShouldBe(expectedPenalty,
            $"Heat level {heat} should result in attack penalty of {expectedPenalty}");
    }

    [Fact]
    public void HeatDissipation_ShouldReduceHeatAndRestoreAttackPenalty()
    {
        // Arrange
        var sut = new Mech("Test", "TST-1A", 50, CreateBasicPartsData());

        // Set initial heat to 17 (attack penalty +3)
        sut.ApplyHeat(new HeatData
        {
            MovementHeatSources = [],
            WeaponHeatSources =
            [
                new WeaponHeatData
                {
                    WeaponName = "TestWeapon",
                    HeatPoints = 17
                }
            ],
            ExternalHeatSources = [],
            DissipationData = default
        });

        // Verify initial state
        sut.AttackHeatPenalty?.Value.ShouldBe(3, "Initial attack penalty should be +3");

        // Act - apply heat with dissipation that reduces heat to 7
        sut.ApplyHeat(new HeatData
        {
            MovementHeatSources = [],
            WeaponHeatSources = [],
            ExternalHeatSources = [],
            DissipationData = new HeatDissipationData
            {
                DissipationPoints = 10,
                HeatSinks = 0,
                EngineHeatSinks = 0,
                WaterDissipationBonus = 0
            }
        });

        // Assert
        sut.CurrentHeat.ShouldBe(7, "Heat should be reduced by dissipation");
        sut.AttackHeatPenalty.ShouldBeNull();
    }

    [Fact]
    public void EngineHeatPenalty_ReturnsCorrectValue_WhenEngineHasHits()
    {
        // Arrange
        var parts = CreateBasicPartsData();
        var centerTorso = parts.Single(p => p.Location == PartLocation.CenterTorso);
        var engine = centerTorso.GetComponent<Engine>()!;
        var mech = new Mech("Test", "TST-1A", 50, parts);

        // Apply one hit to the engine
        engine.Hit();

        // Act
        var engineHeatPenalty = mech.EngineHeatPenalty;

        // Assert
        engineHeatPenalty?.Value.ShouldBe(5, "Engine with one hit should have +5 heat penalty");
    }
    
    [Theory]
    [InlineData(2, 0)]
    [InlineData(15, 1)]
    [InlineData(26, 2)]
    [InlineData(30, 2)]
    [InlineData(15, 0, false)]
    [InlineData(26, 0, false)]
    [InlineData(30, 0, false)]
    public void ApplyHeat_ShouldDamagePilot_WhenHeatIsHigh_AndLifeSupportIsDestroyed(int heatPoints, int injuriesExpected, bool destroyLifeSupport = true)
    {
        // Arrange
        var sut = new Mech("Test", "TST-1A", 50, CreateBasicPartsData());
        sut.AssignPilot(new MechWarrior("John", "Doe"));
        if (destroyLifeSupport)
        {
            var lifeSupport = sut.GetAllComponents<LifeSupport>().First();
            lifeSupport.Hit();
        }

        // Act
        sut.ApplyHeat(new HeatData
        {
            MovementHeatSources = [],
            WeaponHeatSources =
            [
                new WeaponHeatData
                {
                    WeaponName = "TestWeapon",
                    HeatPoints = heatPoints
                }
            ],
            ExternalHeatSources = [],
            DissipationData = default
        });

        // Assert
        sut.Pilot?.Injuries.ShouldBe(injuriesExpected);
        if (injuriesExpected <= 0) return;
        var uiEvent = sut.DequeueNotification();
        uiEvent.ShouldNotBeNull();
        uiEvent.Type.ShouldBe(UiEventType.PilotDamage);
        uiEvent.Parameters.Length.ShouldBe(2);
        uiEvent.Parameters[0].ShouldBe("John");
        uiEvent.Parameters[1].ShouldBe(injuriesExpected);
    }

    [Fact]
    public void GetHeatData_IncludesEngineHeatInTotalHeatPoints()
    {
        // Arrange
        var parts = CreateBasicPartsData();
        var centerTorso = parts.Single(p => p.Location == PartLocation.CenterTorso);
        var engine = centerTorso.GetComponent<Engine>()!;
        var mech = new Mech("Test", "TST-1A", 50, parts);

        // Apply one hit to the engine
        engine.Hit();

        // Act
        var heatData = mech.GetHeatData(Substitute.For<IRulesProvider>());

        // Assert
        heatData.TotalHeatPoints.ShouldBe(5, "Total heat should include engine heat penalty");
        heatData.EngineHeatSource.ShouldNotBeNull();
        heatData.EngineHeatSource.EngineHits.ShouldBe(1);
        heatData.EngineHeatSource.Value.ShouldBe(5);
    }

    [Fact]
    public void CanStandup_ShouldReturnTrue_WhenHasMovementPointsAndPilotConscious()
    {
        // Arrange
        var parts = CreateBasicPartsData();
        var sut = new Mech("Test", "TST-1A", 50, parts);
        sut.AssignPilot(new MechWarrior("John", "Doe"));
        sut.SetProne();

        // Act
        var canStandup = sut.CanStandup();

        // Assert
        canStandup.ShouldBeTrue("Mech should be able to stand up when it has movement points and pilot is conscious");
    }

    [Theory]
    [InlineData(0, false)] // No movement points, unconscious pilot
    [InlineData(0, true)] // No movement points, conscious pilot 
    [InlineData(4, true)] // Has movement points, unconscious pilot
    public void CanStandup_ShouldReturnFalse_WhenPilotUnconscious(int walkMp, bool pilotUnconscious)
    {
        // Arrange
        var parts = CreateBasicPartsData(50*walkMp);
        var sut = new Mech("Test", "TST-1A", 50, parts);
        sut.SetProne();

        // Mock pilot with a specified consciousness state
        var pilot = Substitute.For<IPilot>();
        pilot.IsConscious.Returns(!pilotUnconscious);
        sut.AssignPilot(pilot);

        // Act
        var canStandup = sut.CanStandup();

        // Assert
        canStandup.ShouldBe(false,
            $"Mech should not stand up with walkMP={walkMp} and pilotUnconscious={pilotUnconscious}");
    }
    
    [Fact]
    public void CanStandup_ShouldReturnTrue_WhenMinimumMovement()
    {
        // Arrange
        var parts = CreateBasicPartsData(50);
        var sut = new Mech("Test", "TST-1A", 50, parts);
        sut.SetProne();
        sut.AssignPilot(new MechWarrior("John", "Doe"));
        
        // Act
        var canStandup = sut.CanStandup();

        // Assert
        canStandup.ShouldBeTrue("Mech should be able to stand up when it has minimum movement");
    }

    [Theory]
    [InlineData(false, 0, 2)] // Not minimum movement, no standup attempts yet
    [InlineData(false, 1, 2)] // Not minimum movement, standup already attempted
    [InlineData(true, 0, 1)]  // Minimum movement, first standup gets the 1 MP exception
    [InlineData(true, 1, 2)]  // Minimum movement, but exception applies only to the first attempt
    public void EffectiveStandupCost_ReturnsExpectedCost(bool isMinimumMovement, int standupAttempts, int expectedCost)
    {
        // Arrange
        var parts = isMinimumMovement ? CreateBasicPartsData(50) : CreateBasicPartsData();
        var sut = new Mech("Test", "TST-1A", 50, parts);
        sut.Deploy(new HexPosition(new HexCoordinates(0, 0), HexDirection.Top), null);
        sut.SetProne();

        sut.IsMinimumMovement.ShouldBe(isMinimumMovement);

        for (var i = 0; i < standupAttempts; i++)
        {
            sut.RegisterStandupAttempt(MovementType.Walk);
        }

        // Act
        var cost = sut.EffectiveStandupCost;

        // Assert
        cost.ShouldBe(expectedCost);
    }

    [Fact]
    public void EffectiveStandupCost_AppliesOneMpExceptionOnlyOnFirstAttempt()
    {
        // Arrange
        var sut = new Mech("Test", "TST-1A", 50, CreateBasicPartsData(50)); // walk 1 MP
        sut.Deploy(new HexPosition(new HexCoordinates(0, 0), HexDirection.Top), null);
        sut.SetProne();

        // Act & Assert
        sut.EffectiveStandupCost.ShouldBe(1, "first standup attempt with minimum movement costs 1 MP");
        sut.RegisterStandupAttempt(MovementType.Walk);
        sut.EffectiveStandupCost.ShouldBe(2, "subsequent standup attempts cost the full 2 MP even with minimum movement");
    }

    [Fact]
    public void RegisterStandupAttempt_AfterRealMultiHexMove_AddsStandupCostOnTopOfMoveCost()
    {
        // Arrange
        var mech = new Mech("Test", "TST-1A", 50, CreateBasicPartsData(350)); // walk 7 / run 11
        mech.Deploy(new HexPosition(new HexCoordinates(0, 0), HexDirection.Top), null);
        var start = mech.Position!;

        // Real multi-hex move with non-zero segment costs (unlike a same-hex zero-cost segment)
        mech.Move(new MovementPath(
            [
                new PathSegment(start, new HexPosition(new HexCoordinates(1, 0), HexDirection.Top),
                    [new TerrainMovementCost { TerrainId = MakaMekTerrains.Clear, Value = 2 }]),
                new PathSegment(new HexPosition(new HexCoordinates(1, 0), HexDirection.Top),
                    new HexPosition(new HexCoordinates(2, 0), HexDirection.Top),
                    [new TerrainMovementCost { TerrainId = MakaMekTerrains.Clear, Value = 2 }])
            ], MovementType.Run), null);

        mech.GetMovementPoints(MovementType.Walk).ShouldBe(3, "Remaining walk MP after the move");
        mech.GetMovementPoints(MovementType.Run).ShouldBe(7, "Remaining run MP after the move");

        // Act
        mech.RegisterStandupAttempt(MovementType.Run);

        // Assert — standup cost (2) is added on top of the move cost (4)
        mech.MovementPointsSpent.ShouldBe(6, "Combined cost: 4 move + 2 standup");
        mech.GetMovementPoints(MovementType.Walk).ShouldBe(1, "7 - 4 - 2");
        mech.GetMovementPoints(MovementType.Run).ShouldBe(5, "11 - 4 - 2");
        mech.MovementTaken!.TotalCost.ShouldBe(6);
        mech.MovementTaken.Segments[^1].Costs.OfType<StandUpAttemptMovementCost>()
            .Single().Value.ShouldBe(2, "Standup should always cost its full 2 MP");
    }

    [Fact]
    public void RegisterStandupAttempt_AfterRunMove_WithLowRemainingWalkMp_ChargesFullStandupCost()
    {
        // Reproduces the ticket scenario: mech runs into water (cost 6), leaving only 1 walk MP
        // but still 5 run MP. The standup cost must not be capped by the low remaining walk MP.
        // Arrange
        var mech = new Mech("Test", "TST-1A", 50, CreateBasicPartsData(350)); // walk 7 / run 11
        mech.Deploy(new HexPosition(new HexCoordinates(0, 0), HexDirection.Top), null);
        var start = mech.Position!;

        mech.Move(new MovementPath(
            [
                new PathSegment(start, new HexPosition(new HexCoordinates(1, 0), HexDirection.Top),
                    [new TerrainMovementCost { TerrainId = MakaMekTerrains.Clear, Value = 3 }]),
                new PathSegment(new HexPosition(new HexCoordinates(1, 0), HexDirection.Top),
                    new HexPosition(new HexCoordinates(2, 0), HexDirection.Top),
                    [new TerrainMovementCost { TerrainId = MakaMekTerrains.Clear, Value = 3 }])
            ], MovementType.Run), null);

        mech.GetMovementPoints(MovementType.Walk).ShouldBe(1, "Low remaining walk MP after running into water");
        mech.GetMovementPoints(MovementType.Run).ShouldBe(5, "Run MP remaining is still high");

        // Act
        mech.RegisterStandupAttempt(MovementType.Run);

        // Assert — the full 2 MP standup cost must be deducted from the run pool
        mech.MovementPointsSpent.ShouldBe(8, "Combined cost: 6 move + 2 standup");
        mech.GetMovementPoints(MovementType.Walk).ShouldBe(0, "7 - 6 - 2");
        mech.GetMovementPoints(MovementType.Run).ShouldBe(3, "11 - 6 - 2");
        mech.MovementTaken!.TotalCost.ShouldBe(8);
        mech.MovementTaken.Segments[^1].Costs.OfType<StandUpAttemptMovementCost>()
            .Single().Value.ShouldBe(2, "Standup should always cost its full 2 MP");
    }

    [Fact]
    public void AttemptStandup_WhenCalledMultipleTimes_ShouldIncrementCounterCorrectly()
    {
        // Arrange
        var mech = new Mech("Test", "TST-1A", 25, CreateBasicPartsData());
        var position = new HexPosition(new HexCoordinates(1, 1), HexDirection.Top);
        mech.Deploy(position, null);
        var path = new MovementPath([new PathSegment(position, position, [new TerrainMovementCost { TerrainId = MakaMekTerrains.Clear, Value = 0 }])], MovementType.Walk);
        mech.Move(path, null);

        // Act
        mech.RegisterStandupAttempt(MovementType.Walk);
        mech.RegisterStandupAttempt(MovementType.Walk);
        // Assert
        mech.StandupAttempts.ShouldBe(2);
        mech.MovementPointsSpent.ShouldBe(2); // 0 path cost + 2 event cost (duplicate events prevented)
        mech.GetMovementPoints(MovementType.Walk).ShouldBe(2); // 4 initial - 2 spent
        mech.MovementTaken.ShouldNotBeNull();
        mech.MovementTaken.MovementType.ShouldBe(MovementType.Walk);
    }

    [Theory]
    [InlineData(1, 1)] // Less movement than standup cost, Minimum movement case
    [InlineData(2, 2)] // Exactly standup cost  
    [InlineData(4, 2)] // More movement than standup cost
    public void AttemptStandup_ShouldSpendCorrectMovementPoints(int initialMovement, int expectedSpent)
    {
        // Arrange
        var mech = new Mech("Test", "TST-1A", 50, CreateBasicPartsData(50*initialMovement));
        var position = new HexPosition(new HexCoordinates(1, 1), HexDirection.Top);
        mech.Deploy(position, null);
        var path = new MovementPath([new PathSegment(position, position, [new TerrainMovementCost { TerrainId = MakaMekTerrains.Clear, Value = 0 }])], MovementType.Walk);
        mech.Move(path, null);

        // Act
        mech.RegisterStandupAttempt(MovementType.Walk);
        // Assert
        mech.StandupAttempts.ShouldBe(1);
        mech.MovementPointsSpent.ShouldBe(expectedSpent);
        mech.GetMovementPoints(MovementType.Walk).ShouldBe(Math.Max(0, initialMovement - expectedSpent));
        mech.MovementTaken.ShouldNotBeNull();
        mech.MovementTaken.MovementType.ShouldBe(MovementType.Walk);
    }

    [Fact]
    public void CanStandup_ShouldReturnFalse_WhenHasMovementPointsAndPilotConsciousAndShutdown()
    {
        // Arrange
        var parts = CreateBasicPartsData();
        var sut = new Mech("Test", "TST-1A"  , 50, parts);
        sut.AssignPilot(new MechWarrior("John", "Doe"));
        sut.SetProne();
        var shutdownData = new ShutdownData { Reason = ShutdownReason.Voluntary, Turn = 1 };
        sut.Shutdown(shutdownData);

        // Act
        var canStandup = sut.CanStandup();

        // Assert
        canStandup.ShouldBeFalse(
            "Mech should not be able to stand up when it has movement points and pilot is conscious but shutdown");
    }

    [Fact]
    public void CanStandup_ShouldReturnFalse_WhenBothLegsDestroyed()
    {
        // Arrange
        var parts = CreateBasicPartsData();
        var sut = new Mech("Test", "TST-1A", 50, parts);
        sut.SetProne();

        var leftLeg = sut.Parts[PartLocation.LeftLeg];
        leftLeg.ApplyDamage(100, HitDirection.Front);
        leftLeg.IsDestroyed.ShouldBeTrue();
        var rightLeg = sut.Parts[PartLocation.RightLeg];
        rightLeg.ApplyDamage(100, HitDirection.Front);
        rightLeg.IsDestroyed.ShouldBeTrue();

        // Act
        var canStandup = sut.CanStandup();

        // Assert
        canStandup.ShouldBeFalse("Mech should not be able to stand up when both legs are destroyed");
    }

    [Fact]
    public void CanStandup_ShouldReturnFalse_WhenBothLegsBlownOff()
    {
        // Arrange
        var parts = CreateBasicPartsData();
        var sut = new Mech("Test", "TST-1A", 50, parts);
        sut.SetProne();

        var leftLeg = sut.Parts[PartLocation.LeftLeg];
        leftLeg.BlowOff();
        leftLeg.IsBlownOff.ShouldBeTrue();
        var rightLeg = sut.Parts[PartLocation.RightLeg];
        rightLeg.BlowOff();
        rightLeg.IsBlownOff.ShouldBeTrue();

        // Act
        var canStandup = sut.CanStandup();

        // Assert
        canStandup.ShouldBeFalse("Mech should not be able to stand up when both legs are blown off");
    }

    [Fact]
    public void CanStandup_ShouldReturnFalse_WhenOneLegIsBlownOffAndAnotherIsDestroyed()
    {
        // Arrange
        var parts = CreateBasicPartsData();
        var sut = new Mech("Test", "TST-1A", 50, parts);
        sut.SetProne();

        var leftLeg = sut.Parts[PartLocation.LeftLeg];
        leftLeg.BlowOff();
        leftLeg.IsBlownOff.ShouldBeTrue();
        var rightLeg = sut.Parts[PartLocation.RightLeg];
        rightLeg.ApplyDamage(100, HitDirection.Front);
        rightLeg.IsDestroyed.ShouldBeTrue();

        // Act
        var canStandup = sut.CanStandup();

        // Assert
        canStandup.ShouldBeFalse("Mech should not be able to stand up when both legs are not available");
    }

    [Fact]
    public void CanStandup_ShouldReturnFalse_WhenGyroIsDestroyed()
    {
        // Arrange
        var parts = CreateBasicPartsData();
        var sut = new Mech("Test", "TST-1A", 50, parts);
        sut.SetProne();
        var gyro = sut.GetAvailableComponents<Gyro>().FirstOrDefault();
        gyro.ShouldNotBeNull();
        gyro.Hit();
        gyro.Hit();
        gyro.IsDestroyed.ShouldBeTrue();

        // Act
        var canStandup = sut.CanStandup();

        // Assert
        canStandup.ShouldBeFalse("Mech should not be able to stand up when gyro is destroyed");
    }

    [Fact]
    public void CanStandup_ShouldReturnFalse_WhenMovementTakenWasJump()
    {
        // Arrange
        var parts = CreateBasicPartsData();
        var sut = new Mech("Test", "TST-1A", 50, parts);
        sut.AssignPilot(new MechWarrior("John", "Doe"));
        sut.Deploy(new HexPosition(new HexCoordinates(1, 1), HexDirection.Top), null);
        sut.Move(new MovementPath([
            new PathSegment(new HexPosition(new HexCoordinates(1, 1), HexDirection.Top),
                new HexPosition(new HexCoordinates(1, 1), HexDirection.Top), [new TerrainMovementCost { TerrainId = MakaMekTerrains.Clear, Value = 0 }])],
            MovementType.Jump), null);
        sut.SetProne();

        // Act
        var canStandup = sut.CanStandup();

        // Assert
        canStandup.ShouldBeFalse("Mech should not be able to stand up in the same turn after falling during a jump");
    }

    [Fact]
    public void CanStandup_ShouldReturnFalse_WhenSkidding()
    {
        // Arrange
        var parts = CreateBasicPartsData();
        var sut = new Mech("Test", "TST-1A", 50, parts);
        sut.AssignPilot(new MechWarrior("John", "Doe"));
        sut.Deploy(new HexPosition(new HexCoordinates(1, 1), HexDirection.Top), null);
        sut.Move(new MovementPath([
            new PathSegment(new HexPosition(new HexCoordinates(1, 1), HexDirection.Top),
                new HexPosition(new HexCoordinates(2, 1), HexDirection.Top),
                [new TerrainMovementCost { TerrainId = MakaMekTerrains.Clear, Value = 1 }],
                Events: [new SegmentEvent(SegmentEventType.Skid)])],
            MovementType.Walk), null, isCompleted: false);
        sut.SetProne();

        // Act
        var canStandup = sut.CanStandup();

        // Assert
        canStandup.ShouldBeFalse("Mech should not be able to stand up after skidding");
    }

    [Fact]
    public void CanChangeFacingWhileProne_WhenMechIsNotProne_ShouldReturnFalse()
    {
        // Arrange
        var sut = new Mech("Test", "TST-1A", 50, CreateBasicPartsData());

        // Act & Assert
        sut.CanChangeFacingWhileProne()
            .ShouldBeFalse("Non-prone mechs should not be able to change facing while prone");
    }

    [Fact]
    public void CanChangeFacingWhileProne_WhenMechIsProneAndHasMovementPoints_ShouldReturnTrue()
    {
        // Arrange
        var sut = new Mech("Test", "TST-1A", 50, CreateBasicPartsData());
        sut.SetProne();

        // Act & Assert
        sut.CanChangeFacingWhileProne()
            .ShouldBeTrue("Prone mechs with movement points should be able to change facing");
    }

    [Fact]
    public void CanChangeFacingWhileProne_WhenMechIsProneButShutdown_ShouldReturnFalse()
    {
        // Arrange
        var sut = new Mech("Test", "TST-1A", 50, CreateBasicPartsData());
        sut.SetProne();
        var shutdownData = new ShutdownData { Reason = ShutdownReason.Voluntary, Turn = 1 };
        sut.Shutdown(shutdownData);

        // Act & Assert
        sut.CanChangeFacingWhileProne().ShouldBeFalse("Shutdown mechs should not be able to change facing");
    }

    [Fact]
    public void CanChangeFacingWhileProne_WhenMechIsProneButNoMovementPoints_ShouldReturnFalse()
    {
        // Arrange
        var sut = new Mech("Test", "TST-1A", 50, CreateBasicPartsData(25));
        sut.SetProne();

        // Act & Assert
        sut.CanChangeFacingWhileProne()
            .ShouldBeFalse("Mechs without movement points should not be able to change facing");
    }

    [Fact]
    public void CanFireWeapons_ShouldReturnFalse_WhenUnitIsDestroyed()
    {
        // Arrange
        var sut = new Mech("Test", "TST-1A", 50, CreateBasicPartsData());
        sut.ApplyDamage([CreateHitDataForLocation(PartLocation.Head, 100)], HitDirection.Front);

        // Act
        var result = sut.CanFireWeapons;

        // Assert
        result.ShouldBeFalse();
    }
    
    [Fact]
    public void CanFireWeapons_ShouldReturnFalse_WhenUnitIsImmobile()
    {
        // Arrange
        var sut = new Mech("Test", "TST-1A", 50, CreateBasicPartsData());
        sut.AssignPilot(new MechWarrior("John", "Doe"));
        sut.Shutdown(new ShutdownData { Reason = ShutdownReason.Voluntary, Turn = 1 });

        // Act
        var result = sut.CanFireWeapons;

        // Assert
        result.ShouldBeFalse();
    }
    
    [Fact]
    public void CanFireWeapons_ShouldReturnTrue_WhenSensorsAreIntact()
    {
        // Arrange
        var sut = new Mech("Test", "TST-1A", 50, CreateBasicPartsData());
        sut.AssignPilot(new MechWarrior("John", "Doe"));

        // Act
        var result = sut.CanFireWeapons;

        // Assert
        result.ShouldBeTrue();
    }

    [Fact]
    public void CanFireWeapons_ShouldReturnTrue_WhenSensorsHaveOneHit()
    {
        // Arrange
        var sut = new Mech("Test", "TST-1A", 50, CreateBasicPartsData());
        sut.AssignPilot(new MechWarrior("John", "Doe"));
        var sensors = sut.GetAllComponents<Sensors>().First();
        sensors.Hit();

        // Act
        var result = sut.CanFireWeapons;

        // Assert
        result.ShouldBeTrue();
        sensors.Hits.ShouldBe(1);
        sensors.IsDestroyed.ShouldBeFalse();
    }

    [Fact]
    public void CanFireWeapons_ShouldReturnFalse_WhenSensorsAreDestroyed()
    {
        // Arrange
        var sut = new Mech("Test", "TST-1A", 50, CreateBasicPartsData());
        sut.AssignPilot(new MechWarrior("John", "Doe"));
        var sensors = sut.GetAllComponents<Sensors>().First();
        sensors.Hit(); // First hit
        sensors.Hit(); // Second hit - destroys sensors

        // Act
        var result = sut.CanFireWeapons;

        // Assert
        result.ShouldBeFalse();
        sensors.Hits.ShouldBe(2);
        sensors.IsDestroyed.ShouldBeTrue();
    }

    [Fact]
    public void GetMovementPoints_WithDestroyedHipActuator_ShouldHalveWalkingMP()
    {
        // Arrange
        var sut = new Mech("Test", "TST-1A", 50, CreateBasicPartsData(300));
        var hipActuator = sut.GetAllComponents<HipActuator>().First();

        // Act
        hipActuator.Hit(); // Destroy hip actuator

        // Assert
        sut.GetMovementPoints(MovementType.Walk).ShouldBe(3, "Hip actuator damage should halve walking MP (6/2=3)");
        sut.GetMovementPoints(MovementType.Run)
            .ShouldBe(5, "Running MP should be 1.5 times walking MP rounded up (3*1.5=4.5→5)");
        hipActuator.IsDestroyed.ShouldBeTrue();
    }

    [Fact]
    public void GetMovementPoints_WithTwoDestroyedHipActuators_ShouldReduceWalkingMPToZero()
    {
        // Arrange
        var sut = new Mech("Test", "TST-1A", 50, CreateBasicPartsData());
        var hipActuators = sut.GetAllComponents<HipActuator>().ToList();

        // Act
        foreach (var actuator in hipActuators)
        {
            actuator.Hit(); // Destroy both hip actuators
        }

        // Assert
        sut.GetMovementPoints(MovementType.Walk)
            .ShouldBe(0, "Two destroyed hip actuators should reduce walking MP to 0");
        sut.GetMovementPoints(MovementType.Run).ShouldBe(0, "Running MP should also be 0");
        hipActuators.ShouldAllBe(actuator => actuator.IsDestroyed);
    }

    [Fact]
    public void GetMovementPoints_WithDestroyedFootActuator_ShouldReduceWalkingMPByOne()
    {
        // Arrange
        var sut = new Mech("Test", "TST-1A", 50, CreateBasicPartsData(300));
        var footActuator = sut.GetAllComponents<FootActuator>().First();

        // Act
        footActuator.Hit(); // Destroy foot actuator

        // Assert
        sut.GetMovementPoints(MovementType.Walk)
            .ShouldBe(5, "Destroyed foot actuator should reduce walking MP by 1 (6-1=5)");
        sut.GetMovementPoints(MovementType.Run)
            .ShouldBe(8, "Running MP should be 1.5 times walking MP rounded up (5*1.5=7.5→8)");
        footActuator.IsDestroyed.ShouldBeTrue();
    }

    [Fact]
    public void GetMovementPoints_WithDestroyedLowerLegActuator_ShouldReduceWalkingMPByOne()
    {
        // Arrange
        var sut = new Mech("Test", "TST-1A", 50, CreateBasicPartsData(300));
        var lowerLegActuator = sut.GetAllComponents<LowerLegActuator>().First();

        // Act
        lowerLegActuator.Hit(); // Destroy the lower leg actuator

        // Assert
        sut.GetMovementPoints(MovementType.Walk)
            .ShouldBe(5, "Destroyed lower leg actuator should reduce walking MP by 1 (6-1=5)");
        sut.GetMovementPoints(MovementType.Run)
            .ShouldBe(8, "Running MP should be 1.5 times walking MP rounded up (5*1.5=7.5→8)");
        lowerLegActuator.IsDestroyed.ShouldBeTrue();
    }

    [Fact]
    public void GetMovementPoints_WithDestroyedUpperLegActuator_ShouldReduceWalkingMPByOne()
    {
        // Arrange
        var sut = new Mech("Test", "TST-1A", 50, CreateBasicPartsData(300));
        var upperLegActuator = sut.GetAllComponents<UpperLegActuator>().First();

        // Act
        upperLegActuator.Hit(); // Destroy upper leg actuator

        // Assert
        sut.GetMovementPoints(MovementType.Walk)
            .ShouldBe(5, "Destroyed upper leg actuator should reduce walking MP by 1 (6-1=5)");
        sut.GetMovementPoints(MovementType.Run)
            .ShouldBe(8, "Running MP should be 1.5 times walking MP rounded up (5*1.5=7.5→8)");
        upperLegActuator.IsDestroyed.ShouldBeTrue();
    }

    [Fact]
    public void GetMovementPoints_WithMultipleDestroyedActuators_ShouldStackPenalties()
    {
        // Arrange
        var sut = new Mech("Test", "TST-1A", 50, CreateBasicPartsData(300));
        var footActuator = sut.GetAllComponents<FootActuator>().First();
        var lowerLegActuator = sut.GetAllComponents<LowerLegActuator>().First();
        var upperLegActuator = sut.GetAllComponents<UpperLegActuator>().First();

        // Act
        footActuator.Hit(); // -1 MP
        lowerLegActuator.Hit(); // -1 MP
        upperLegActuator.Hit(); // -1 MP

        // Assert
        sut.GetMovementPoints(MovementType.Walk)
            .ShouldBe(3, "Three destroyed actuators should reduce walking MP by 3 (6-3=3)");
        sut.GetMovementPoints(MovementType.Run)
            .ShouldBe(5, "Running MP should be 1.5 times walking MP rounded up (3*1.5=4.5→5)");
    }

    [Fact]
    public void GetMovementPoints_WithBlownOffLeg_ShouldSetWalkingMPToOne()
    {
        // Arrange
        var sut = new Mech("Test", "TST-1A", 50, CreateBasicPartsData());
        var leftLeg = sut.Parts[PartLocation.LeftLeg];

        // Act
        leftLeg.BlowOff();

        // Assert
        sut.GetMovementPoints(MovementType.Walk).ShouldBe(1, "Blown off leg should set walking MP to 1");
        sut.CanRun.ShouldBeFalse();
        leftLeg.IsBlownOff.ShouldBeTrue();
    }

    [Theory]
    [InlineData(6, 3, 2, 1, 2)] // Base 6 MP: Hip halves to 3, foot -1 = 2, heat -1 = 1, run = 2
    [InlineData(4, 2, 1, 0, 0)] // Base 4 MP: Hip halves to 2, foot -1 = 1, heat -1 = 0, run = 0
    [InlineData(8, 4, 3, 2, 3)] // Base 8 MP: Hip halves to 4, foot -1 = 3, heat -1 = 2, run = 3
    public void GetMovementPoints_ScenarioTest_HipFootAndHeatDamage(int baseMp, int afterHip, int afterFoot,
        int expectedWalk, int expectedRun)
    {
        // Arrange - Scenario: Destroyed Hip, Destroyed Foot, Heat Level 6 Points
        var sut = new Mech("Test", "TST-1A", 50, CreateBasicPartsData(baseMp*50));

        // Step 1: Apply Hip Actuator Critical Hit (halves walking MP, rounded up)
        var hipActuator = sut.GetAllComponents<HipActuator>().First();
        hipActuator.Hit();
        sut.GetMovementPoints(MovementType.Walk).ShouldBe(afterHip, $"After hip damage: {baseMp}/2 = {afterHip}");

        // Step 2: Apply Foot Actuator Critical Hit (reduce by 1)
        var footActuator = sut.GetAllComponents<FootActuator>().First();
        footActuator.Hit();
        sut.GetMovementPoints(MovementType.Walk).ShouldBe(afterFoot, $"After foot damage: {afterHip}-1 = {afterFoot}");

        // Step 3: Apply Heat Level Penalty (6 heat points = -1 MP)
        var heatData = new HeatData
        {
            MovementHeatSources = [],
            WeaponHeatSources =
            [
                new WeaponHeatData
                {
                    WeaponName = "TestWeapon",
                    HeatPoints = 6
                }
            ],
            ExternalHeatSources = [],
            DissipationData = default
        };
        sut.ApplyHeat(heatData);

        // Final assertions
        sut.GetMovementPoints(MovementType.Walk)
            .ShouldBe(expectedWalk, $"Final walking MP after all penalties: {expectedWalk}");
        sut.GetMovementPoints(MovementType.Run)
            .ShouldBe(expectedRun, $"Final running MP: {expectedWalk} * 1.5 = {expectedRun}");
    }

    [Fact]
    public void GetMovementPoints_ForUnknownMovement_ShouldReturnZero()
    {
        // Arrange
        var sut = new Mech("Test", "TST-1A", 50, CreateBasicPartsData());

        // Act
        var result = sut.GetMovementPoints((MovementType)233);

        // Assert
        result.ShouldBe(0);
    }
    
    [Fact]
    public void IsImmobile_ShouldReturnTrue_WhenPilotIsNotAssigned()
    {
        // Arrange
        var sut = new Mech("Test", "TST-1A", 50, CreateBasicPartsData());

        // Act & Assert
        sut.IsImmobile.ShouldBeTrue("A mech without a pilot should be immobile");
    }

    [Fact]
    public void IsImmobile_ShouldReturnTrue_WhenPilotIsUnconscious()
    {
        // Arrange
        var sut = new Mech("Test", "TST-1A", 50, CreateBasicPartsData());
        var pilot = Substitute.For<IPilot>();
        pilot.IsConscious.Returns(false);
        sut.AssignPilot(pilot);

        // Act & Assert
        sut.IsImmobile.ShouldBeTrue("A mech with unconscious pilot should be immobile");
    }

    [Fact]
    public void Status_ShouldBeImmobile_WhenIsImmobileIsTrue()
    {
        // Arrange
        var sut = new Mech("Test", "TST-1A", 50, CreateBasicPartsData());
        var pilot = Substitute.For<IPilot>();
        pilot.IsConscious.Returns(false);
        sut.AssignPilot(pilot);
        sut.Deploy(new HexPosition(new HexCoordinates(1, 1), HexDirection.Top), null);

        // Act
        sut.Status.ShouldHaveFlag(UnitStatus.Immobile);
    }

    [Fact]
    public void IsImmobile_WhenPilotIsConscious_ShouldReturnFalse()
    {
        // Arrange
        var sut = new Mech("Test", "TST-1A", 50, CreateBasicPartsData());
        var pilot = Substitute.For<IPilot>();
        pilot.IsConscious.Returns(true);
        sut.AssignPilot(pilot);

        // Act & Assert
        sut.IsImmobile.ShouldBeFalse("A mech with conscious pilot should not be immobile");
    }

    [Fact]
    public void IsImmobile_WhenMechIsShutdown_ShouldReturnTrue()
    {
        // Arrange
        var sut = new Mech("Test", "TST-1A", 50, CreateBasicPartsData());
        var shutdownData = new ShutdownData { Reason = ShutdownReason.Voluntary, Turn = 1 };
        sut.Shutdown(shutdownData);

        // Act & Assert
        sut.IsImmobile.ShouldBeTrue("A shutdown mech should be immobile");
    }

    [Fact]
    public void IsImmobile_WhenBothLegsAndBothArmsDestroyed_ShouldReturnTrue()
    {
        // Arrange
        var sut = new Mech("Test", "TST-1A", 50, CreateBasicPartsData());
        var pilot = Substitute.For<IPilot>();
        pilot.IsConscious.Returns(true);
        sut.AssignPilot(pilot);

        // Destroy both legs
        var leftLeg = sut.Parts[PartLocation.LeftLeg];
        leftLeg.ApplyDamage(33, HitDirection.Front);
        var rightLeg = sut.Parts[PartLocation.RightLeg];
        rightLeg.ApplyDamage(33, HitDirection.Front);

        // Destroy both arms
        var leftArm = sut.Parts[PartLocation.LeftArm];
        leftArm.ApplyDamage(23, HitDirection.Front);
        var rightArm = sut.Parts[PartLocation.RightArm];
        rightArm.ApplyDamage(23, HitDirection.Front);

        // Act & Assert
        sut.IsImmobile.ShouldBeTrue("A mech with both legs and both arms destroyed should be immobile");
    }

    [Fact]
    public void IsImmobile_WhenBothLegsButOnlyOneArmDestroyed_ShouldReturnFalse()
    {
        // Arrange
        var sut = new Mech("Test", "TST-1A", 50, CreateBasicPartsData());
        var pilot = Substitute.For<IPilot>();
        pilot.IsConscious.Returns(true);
        sut.AssignPilot(pilot);

        // Destroy both legs
        var leftLeg = sut.Parts[PartLocation.LeftLeg];
        leftLeg.ApplyDamage(33, HitDirection.Front);
        var rightLeg = sut.Parts[PartLocation.RightLeg];
        rightLeg.ApplyDamage(33, HitDirection.Front);

        // Destroy one arm
        var leftArm = sut.Parts[PartLocation.LeftArm];
        leftArm.ApplyDamage(23, HitDirection.Front);

        // Act & Assert
        sut.IsImmobile.ShouldBeFalse("A mech with both legs but only one arm destroyed should not be immobile");
    }

    [Fact]
    public void IsImmobile_WhenOnlyLegsDestroyed_ShouldReturnFalse()
    {
        // Arrange
        var sut = new Mech("Test", "TST-1A", 50, CreateBasicPartsData());
        var pilot = Substitute.For<IPilot>();
        pilot.IsConscious.Returns(true);
        sut.AssignPilot(pilot);

        // Destroy both legs
        var leftLeg = sut.Parts[PartLocation.LeftLeg];
        leftLeg.ApplyDamage(33, HitDirection.Front);
        var rightLeg = sut.Parts[PartLocation.RightLeg];
        rightLeg.ApplyDamage(33, HitDirection.Front);

        // Act & Assert
        sut.IsImmobile.ShouldBeFalse("A mech with only legs destroyed should not be immobile");
    }

    [Fact]
    public void IsImmobile_WhenOnlyArmsDestroyed_ShouldReturnFalse()
    {
        // Arrange
        var sut = new Mech("Test", "TST-1A", 50, CreateBasicPartsData());
        var pilot = Substitute.For<IPilot>();
        pilot.IsConscious.Returns(true);
        sut.AssignPilot(pilot);

        // Destroy both arms
        var leftArm = sut.Parts[PartLocation.LeftArm];
        leftArm.ApplyDamage(23, HitDirection.Front);
        var rightArm = sut.Parts[PartLocation.RightArm];
        rightArm.ApplyDamage(23, HitDirection.Front);

        // Act & Assert
        sut.IsImmobile.ShouldBeFalse("A mech with only arms destroyed should not be immobile");
    }

    [Fact]
    public void IsImmobile_WithMixOfBlownOffAndDestroyedParts_ShouldReturnTrue()
    {
        // Arrange
        var sut = new Mech("Test", "TST-1A", 50, CreateBasicPartsData());
        var pilot = Substitute.For<IPilot>();
        pilot.IsConscious.Returns(true);
        sut.AssignPilot(pilot);

        // Destroy one leg, blow off another
        var leftLeg = sut.Parts[PartLocation.LeftLeg];
        leftLeg.ApplyDamage(33, HitDirection.Front);
        var rightLeg = sut.Parts[PartLocation.RightLeg];
        rightLeg.BlowOff();

        // Destroy one arm, blow off another
        var leftArm = sut.Parts[PartLocation.LeftArm];
        leftArm.ApplyDamage(23, HitDirection.Front);
        var rightArm = sut.Parts[PartLocation.RightArm];
        rightArm.BlowOff();

        // Act & Assert
        sut.IsImmobile.ShouldBeTrue("A mech with both legs and arms lost (mix of destroyed/blown off) should be immobile");
    }

    [Fact]
    public void MovementModifiers_ShouldIncludeDestroyedLeg()
    {
        // Arrange
        var sut = new Mech("Test", "TST-1A", 50, CreateBasicPartsData());
        var leg = sut.Parts[PartLocation.LeftLeg];

        // Act
        leg.BlowOff();

        // Assert
        sut.MovementModifiers.ShouldContain(m => m is LegDestroyedPenalty);
    }

    [Fact]
    public void GetAttackModifiers_ReturnsNoModifiers_WhenArmIsDestroyed()
    {
        // Arrange
        var sut = new Mech("Test", "TST-1A", 50, CreateBasicPartsData());
        var leftArm = sut.Parts[PartLocation.LeftArm];
        leftArm.BlowOff();

        // Act
        var modifiers = sut.GetAttackModifiers(PartLocation.LeftArm);

        // Assert
        modifiers.ShouldBeEmpty();
    }

    [Fact]
    public void GetAttackModifiers_ReturnsOnlyShoulderModifier_WhenShoulderIsDestroyed()
    {
        // Arrange
        var sut = new Mech("Test", "TST-1A", 50, CreateBasicPartsData());
        var leftArm = sut.Parts[PartLocation.LeftArm];
        var shoulderActuator = leftArm.GetComponent<ShoulderActuator>();
        shoulderActuator!.Hit();
    
        // Act
        var modifiers = sut.GetAttackModifiers(PartLocation.LeftArm);
    
        // Assert
        modifiers.ShouldHaveSingleItem().ShouldBeOfType<ShoulderActuatorHitModifier>();
        var modifier = (ShoulderActuatorHitModifier)modifiers[0];
        modifier.ArmLocation.ShouldBe(PartLocation.LeftArm);
        modifier.Value.ShouldBe(4);
    }
    
    [Fact]
    public void GetAttackModifiers_ReturnsBothUpperAndLowerArmModifiers_WhenActuatorsAreDestroyed()
    {
        // Arrange
        var sut = new Mech("Test", "TST-1A", 50, CreateBasicPartsData());
        var leftArm = sut.Parts[PartLocation.LeftArm];
        var upperArmActuator = new UpperArmActuator();
        leftArm.TryAddComponent(upperArmActuator).ShouldBeTrue();
        var lowerArmActuator = new LowerArmActuator();
        leftArm.TryAddComponent(lowerArmActuator).ShouldBeTrue();
        upperArmActuator.Hit();
        lowerArmActuator.Hit();
    
        // Act
        var modifiers = sut.GetAttackModifiers(PartLocation.LeftArm);
    
        // Assert
        modifiers.Count.ShouldBe(2);
    
        var upperArmModifier = modifiers.OfType<UpperArmActuatorHitModifier>().Single();
        upperArmModifier.ArmLocation.ShouldBe(PartLocation.LeftArm);
        upperArmModifier.Value.ShouldBe(1);
    
        var lowerArmModifier = modifiers.OfType<LowerArmActuatorHitModifier>().Single();
        lowerArmModifier.ArmLocation.ShouldBe(PartLocation.LeftArm);
        lowerArmModifier.Value.ShouldBe(1);
    }
    
    [Fact]
    public void GetAttackModifiers_ReturnsNoModifiers_ForNonArmLocation()
    {
        // Act
        var sut = new Mech("Test", "TST-1A", 50, CreateBasicPartsData());
        var modifiers = sut.GetAttackModifiers(PartLocation.CenterTorso);
    
        // Assert
        modifiers.ShouldBeEmpty();
    }
    
    [Fact]
    public void GetAttackModifiers_ReturnsShoulderModifier_WhenAllActuatorsAreDestroyed()
    {
        // Arrange - destroy all actuators, but shoulder should take precedence
        var sut = new Mech("Test", "TST-1A", 50, CreateBasicPartsData());
        var leftArm = sut.Parts[PartLocation.LeftArm];
        var upperArmActuator = new UpperArmActuator();
        leftArm.TryAddComponent(upperArmActuator).ShouldBeTrue();
        var lowerArmActuator = new LowerArmActuator();
        leftArm.TryAddComponent(lowerArmActuator).ShouldBeTrue();
        var shoulderActuator = leftArm.GetComponent<ShoulderActuator>();
        shoulderActuator!.Hit();
        upperArmActuator.Hit();
        lowerArmActuator.Hit();
    
        // Act
        var modifiers = sut.GetAttackModifiers(PartLocation.LeftArm);
    
        // Assert - Should only return shoulder modifier
        var modifier = modifiers.ShouldHaveSingleItem().ShouldBeOfType<ShoulderActuatorHitModifier>();
        modifier.ArmLocation.ShouldBe(PartLocation.LeftArm);
        modifier.Value.ShouldBe(4);
    }
    
    [Fact]
    public void GetAttackModifiers_WithProneMech_ShouldIncludeProneModifier()
    {
        // Arrange
        var sut = new Mech("Test", "TST-1A", 50, CreateBasicPartsData());
        
        // Make the attacker prone
        sut.SetProne();

        // Act
        var result = sut.GetAttackModifiers(PartLocation.CenterTorso);

        // Assert
        var proneModifier = result.OfType<ProneAttackerModifier>().ShouldHaveSingleItem();
        proneModifier.Value.ShouldBe(2);
    }

    [Fact]
    public void GetAttackModifiers_WithNonProneMech_ShouldNotIncludeProneModifier()
    {
        // Arrange
        var sut = new Mech("Test", "TST-1A", 50, CreateBasicPartsData());
        // Act
        var result = sut.GetAttackModifiers(PartLocation.CenterTorso);

        // Assert
        result.OfType<ProneAttackerModifier>().ShouldBeEmpty();
    }

    [Fact]
    public void GetAttackModifiers_WithSkiddingMech_ShouldIncludeSkiddingModifier()
    {
        // Arrange
        var sut = new Mech("Test", "TST-1A", 50, CreateBasicPartsData());
        sut.Deploy(new HexPosition(new HexCoordinates(0, 0), HexDirection.Top), null);
        sut.Move(new MovementPath([
            new PathSegment(
                new HexPosition(new HexCoordinates(0, 0), HexDirection.Top),
                new HexPosition(new HexCoordinates(0, 0), HexDirection.Top),
                [new TerrainMovementCost { TerrainId = MakaMekTerrains.Clear, Value = 1 }],
                Events: [new SegmentEvent(SegmentEventType.Skid)])
        ], MovementType.Run), null);

        // Act
        var result = sut.GetAttackModifiers(PartLocation.CenterTorso);

        // Assert
        result.OfType<SkiddingAttackerModifier>().ShouldHaveSingleItem();
        result.OfType<ProneAttackerModifier>().ShouldBeEmpty();
    }

    [Fact]
    public void GetAttackModifiers_WithProneAndSkiddingMech_ShouldIncludeBothModifiers()
    {
        // Arrange — a skid starts with a fall, so a skidding 'Mech is prone (TW p. 62/63);
        // attacker movement modifiers are cumulative
        var sut = new Mech("Test", "TST-1A", 50, CreateBasicPartsData());
        sut.Deploy(new HexPosition(new HexCoordinates(0, 0), HexDirection.Top), null);
        sut.Move(new MovementPath([
            new PathSegment(
                new HexPosition(new HexCoordinates(0, 0), HexDirection.Top),
                new HexPosition(new HexCoordinates(0, 0), HexDirection.Top),
                [new TerrainMovementCost { TerrainId = MakaMekTerrains.Clear, Value = 1 }],
                Events: [new SegmentEvent(SegmentEventType.Skid)])
        ], MovementType.Run), null);
        sut.SetProne();

        // Act
        var result = sut.GetAttackModifiers(PartLocation.CenterTorso);

        // Assert
        result.OfType<ProneAttackerModifier>().ShouldHaveSingleItem();
        result.OfType<SkiddingAttackerModifier>().ShouldHaveSingleItem();
    }

    
    [Fact]
    public void IsMinimumMovement_ShouldReturnFalse_ByDefault()
    {
        // Arrange
        var sut = new Mech("Test", "TST-1A", 50, CreateBasicPartsData());
        
        // Act
        var result = sut.IsMinimumMovement;
        
        // Assert
        result.ShouldBeFalse();
    }
    
    [Fact]
    public void IsMinimumMovement_ShouldReturnTrue_WhenProneAndOneMovementPointAndNoStandupAttempts()
    {
        // Arrange
        var sut = new Mech("Test", "TST-1A", 100, CreateBasicPartsData());
        sut.SetProne();
        
        // Act
        var result = sut.IsMinimumMovement;
        
        // Assert
        result.ShouldBeTrue();
    }
    
    [Fact]
    public void IsMinimumMovement_ShouldReturnTrue_WhenProneAndOneLegIsDestroyed()
    {
        // Arrange
        var sut = new Mech("Test", "TST-1A", 50, CreateBasicPartsData());
        sut.SetProne();
        var leg = sut.Parts[PartLocation.LeftLeg];
        leg.ApplyDamage(100, HitDirection.Front);
        
        // Act
        var result = sut.IsMinimumMovement;
        
        // Assert
        result.ShouldBeTrue();
    }

    [Fact]
    public void IsMinimumMovement_ShouldReturnFalse_WhenOneMpRemainsAfterMoving()
    {
        // The minimum movement exception applies only to a mech with 1 MP available
        // at the BEGINNING of its turn. A mech that had more MP but spent most of them
        // (e.g. ran into water and fell) must not qualify for it.
        // Arrange
        var sut = new Mech("Test", "TST-1A", 50, CreateBasicPartsData()); // walk 2
        sut.SetProne();
        sut.Deploy(new HexPosition(new HexCoordinates(1, 1), HexDirection.Top), null);
        var start = sut.Position!;
        sut.Move(new MovementPath(
            [
                new PathSegment(start, new HexPosition(new HexCoordinates(2, 1), HexDirection.Top),
                    [new TerrainMovementCost { TerrainId = MakaMekTerrains.Clear, Value = 1 }])
            ], MovementType.Walk), null);

        sut.GetMovementPoints(MovementType.Walk).ShouldBe(1, "Only 1 MP remains after the move");

        // Act
        var result = sut.IsMinimumMovement;

        // Assert
        result.ShouldBeFalse(
            "Minimum movement must not apply to a mech that merely has 1 MP left after spending its movement");
    }

    [Fact]
    public void CalculateCriticalHitsData_ShouldReturnNull_WhenPartHasNoStructure()
    {
        // Arrange - This tests lines 579-580 (null check for part with no structure)
        var sut = new Mech("Test", "TST-1A", 50, CreateBasicPartsData());
        var leftArm = sut.Parts[PartLocation.LeftArm];

        // Destroy the left arm by reducing structure to 0
        leftArm.ApplyDamage(leftArm.CurrentArmor + leftArm.CurrentStructure, HitDirection.Front);
        
        // Act
        var result = sut.CalculateCriticalHitsData(PartLocation.LeftArm,
            _diceRoller,
            _damageTransferCalculator);

        // Assert
        result.ShouldBeNull(); // Should return null for the destroyed part
        _diceRoller.DidNotReceive().Roll2D6(); // Should not roll dice for the destroyed part
    }

    [Fact]
    public void CalculateCriticalHitsData_ShouldReturnNull_WhenPartNotFound()
    {
        // Arrange - This tests lines 579-580 (null check when part is not found)
        var sut = new Mech("Test", "TST-1A", 50, CreateBasicPartsData());

        // Act
        var result = sut.CalculateCriticalHitsData((PartLocation)999,
            _diceRoller,
            _damageTransferCalculator); // Invalid location

        // Assert
        result.ShouldBeNull(); // Should return null for a non-existent part
        _diceRoller.DidNotReceive().Roll2D6(); // Should not roll dice for a non-existent part
    }

    [Fact]
    public void CalculateCriticalHitsData_ShouldProceed_WhenPartHasStructure()
    {
        // Arrange 
        var sut = new Mech("Test", "TST-1A", 50, CreateBasicPartsData());

        // Set up the dice roller to return valid critical hit roll
        _diceRoller.Roll2D6().Returns([new DiceResult(4), new DiceResult(4)]); // Roll of 8
        _diceRoller.RollD6().Returns(new DiceResult(3)); // Slot roll

        // Act
        var result = sut.CalculateCriticalHitsData(PartLocation.CenterTorso,
            _diceRoller,
            _damageTransferCalculator);

        // Assert
        result.ShouldNotBeNull(); // Should return valid data for part with structure
        _diceRoller.Received(1).Roll2D6(); // Should roll dice for a valid part
    }

    [Fact]
    public void CalculateCriticalHitsData_ShouldReturnNull_WhenPartStructureIsZero()
    {
        // Arrange - This specifically tests the CurrentStructure > 0 condition in lines 579-580
        var sut = new Mech("Test", "TST-1A", 50, CreateBasicPartsData());
        var centerTorso = sut.Parts[PartLocation.CenterTorso];

        // Destroy the center torso by applying enough damage to reduce structure to 0
        centerTorso.ApplyDamage(centerTorso.CurrentArmor + centerTorso.CurrentStructure, HitDirection.Front);
        
        // Act
        var result = sut.CalculateCriticalHitsData(PartLocation.CenterTorso,
            _diceRoller,
            _damageTransferCalculator);

        // Assert
        result.ShouldBeNull(); // Should return null when the structure is exactly 0
        _diceRoller.DidNotReceive().Roll2D6(); // Should not roll dice when structure is 0
    }
    
    [Fact]
    public void Facing_ShouldMatchTorsoFacing_WhenTorsoIsRotated()
    {
        // Arrange
        var parts = CreateBasicPartsData();
        var sut = new Mech("Test", "TST-1A", 50, parts);
        sut.Deploy(new HexPosition(new HexCoordinates(0, 0), HexDirection.Top), null);

        // Act
        sut.RotateTorso(HexDirection.TopRight);

        // Assert
        sut.Facing.ShouldBe(HexDirection.TopRight);
    }
    
    [Fact]
    public void Facing_ShouldMatchPositionFacing_WhenTorsoNotRotated()
    {
        // Arrange
        var parts = CreateBasicPartsData();
        var sut = new Mech("Test", "TST-1A", 50, parts);
        var position = new HexPosition(new HexCoordinates(0, 0), HexDirection.Top);
        sut.Deploy(position, null);

        // Assert
        sut.Facing.ShouldBe(position.Facing);
    }
    
    [Fact]
    public void Facing_ShouldBeNull_WhenNotDeployed()
    {
        // Arrange
        var parts = CreateBasicPartsData();
        var sut = new Mech("Test", "TST-1A", 50, parts);

        // Assert
        sut.Facing.ShouldBeNull();
    }
    
    [Fact]
    public void ApplyWeaponConfiguration_ShouldNotRotateTorso_WhenMechNotDeployed()
    {
        // Arrange
        var parts = CreateBasicPartsData();
        var sut = new Mech("Test", "TST-1A", 50, parts);

        var configuration = new WeaponConfiguration
            {
                Type = WeaponConfigurationType.TorsoRotation,
                Value = (int)HexDirection.TopRight
            };

        // Act
        sut.ApplyWeaponConfiguration(configuration);

        // Assert
        sut.TorsoDirection.ShouldBeNull();
    }
    
    [Fact]
    public void IsWeaponConfigurationApplied_ShouldReturnTrue_WhenTorsoRotationIsApplied()
    {
        // Arrange
        var parts = CreateBasicPartsData();
        var sut = new Mech("Test", "TST-1A", 50, parts);
        sut.Deploy(new HexPosition(new HexCoordinates(0, 0), HexDirection.Top), null);

        var configuration = new WeaponConfiguration
            {
                Type = WeaponConfigurationType.TorsoRotation,
                Value = (int)HexDirection.TopRight
            };

        // Act
        sut.ApplyWeaponConfiguration(configuration);

        // Assert
        sut.IsWeaponConfigurationApplied(configuration).ShouldBeTrue();
    }
    
    [Fact]
    public void IsWeaponConfigurationApplied_ShouldReturnFalse_WhenTorsoRotationIsNotApplied()
    {
        // Arrange
        var parts = CreateBasicPartsData();
        var sut = new Mech("Test", "TST-1A", 50, parts);
        sut.Deploy(new HexPosition(new HexCoordinates(0, 0), HexDirection.Top), null);

        var configuration = new WeaponConfiguration
            {
                Type = WeaponConfigurationType.TorsoRotation,
                Value = (int)HexDirection.TopRight
            };

        // Assert
        sut.IsWeaponConfigurationApplied(configuration).ShouldBeFalse();
    }
    
    [Fact]
    public void IsWeaponConfigurationApplied_ShouldReturnFalse_WhenTypeIsNone()
    {
        // Arrange
        var parts = CreateBasicPartsData();
        var sut = new Mech("Test", "TST-1A", 50, parts);
        sut.Deploy(new HexPosition(new HexCoordinates(0, 0), HexDirection.Top), null);
        
        var configuration = new WeaponConfiguration
            {
                Type = WeaponConfigurationType.None,
                Value = 0
            };

        // Assert
        sut.IsWeaponConfigurationApplied(configuration).ShouldBeFalse();
    }
    
    [Fact]
    public void GetAvailableMovementTypes_ShouldReturnWalkAndRun_WhenCanRun()
    {
        // Arrange
        var parts = CreateBasicPartsData();
        var sut = new Mech("Test", "TST-1A", 50, parts);

        // Act
        var result = sut.GetAvailableMovementTypes();

        // Assert
        result.ShouldContain(MovementType.Walk);
        result.ShouldContain(MovementType.Run);
    }
    
    [Fact]
    public void GetAvailableMovementTypes_ShouldIncludeJump_WhenCanJump()
    {
        // Arrange
        var parts = CreateBasicPartsData();
        var leftLeg = parts.Single(p => p.Location == PartLocation.LeftLeg);
        leftLeg.TryAddComponent(new JumpJets()).ShouldBeTrue();
        var rightLeg = parts.Single(p => p.Location == PartLocation.RightLeg);
        rightLeg.TryAddComponent(new JumpJets()).ShouldBeTrue();
        var sut = new Mech("Test", "TST-1A", 50, parts);

        // Act
        var result = sut.GetAvailableMovementTypes();

        // Assert
        result.ShouldContain(MovementType.Walk);
        result.ShouldContain(MovementType.Jump);
    }

    [Fact]
    public void PilotDeath_PutsUnitOutOfCommission_Immediately()
    {
        var parts = CreateBasicPartsData();
        var mech = new Mech("Test", "TST-1A", 50, parts);
        var pilot = new MechWarrior("John", "Doe");
        mech.AssignPilot(pilot);

        pilot.Kill();

        mech.IsOutOfCommission.ShouldBeTrue();
        mech.IsDestroyed.ShouldBeFalse();
    }

    [Theory]
    [InlineData(PartLocation.LeftTorso, PartLocation.LeftArm)]
    [InlineData(PartLocation.RightTorso, PartLocation.RightArm)]
    public void UpdateDestroyedStatus_ShouldBlowOffArm_WhenSideTorsoDestroyed(
        PartLocation torsoLocation, PartLocation armLocation)
    {
        // Arrange
        var parts = CreateBasicPartsData();
        var mech = new Mech("Test", "TST-1A", 50, parts);
        var torso = mech.Parts[torsoLocation];
        var arm = mech.Parts[armLocation];

        // Destroy side torso (armor 25 + structure 8 = 33)
        torso.ApplyDamage(33, HitDirection.Front);
        torso.IsDestroyed.ShouldBeTrue();

        // Act
        mech.UpdateDestroyedStatus();

        // Assert
        arm.IsBlownOff.ShouldBeTrue();
    }

    [Fact]
    public void UpdateDestroyedStatus_ShouldNotBlowOffArm_WhenTorsoHasStructure()
    {
        // Arrange
        var parts = CreateBasicPartsData();
        var mech = new Mech("Test", "TST-1A", 50, parts);
        var leftArm = mech.Parts[PartLocation.LeftArm];

        // Damage left torso but don't destroy it
        mech.Parts[PartLocation.LeftTorso].ApplyDamage(10, HitDirection.Front);

        // Act
        mech.UpdateDestroyedStatus();

        // Assert
        leftArm.IsBlownOff.ShouldBeFalse();
    }

    [Fact]
    public void UpdateDestroyedStatus_ShouldNotReBlowOffArm_WhenAlreadyBlownOff()
    {
        // Arrange
        var parts = CreateBasicPartsData();
        var mech = new Mech("Test", "TST-1A", 50, parts);
        var leftTorso = mech.Parts[PartLocation.LeftTorso];
        var leftArm = mech.Parts[PartLocation.LeftArm];

        // Blow off arm first, then destroy torso
        leftArm.BlowOff();
        leftArm.IsBlownOff.ShouldBeTrue();
        leftTorso.ApplyDamage(33, HitDirection.Front);

        // Act - should not throw or re-blow-off
        mech.UpdateDestroyedStatus();

        // Assert
        leftArm.IsBlownOff.ShouldBeTrue();
    }

    [Fact]
    public void UpdateDestroyedStatus_ShouldBlowOffArm_EvenWhenArmHasFullStructure()
    {
        // Arrange
        var parts = CreateBasicPartsData();
        var mech = new Mech("Test", "TST-1A", 50, parts);
        var leftTorso = mech.Parts[PartLocation.LeftTorso];
        var leftArm = mech.Parts[PartLocation.LeftArm];

        // Verify arm is pristine
        leftArm.CurrentArmor.ShouldBe(leftArm.MaxArmor);
        leftArm.CurrentStructure.ShouldBe(leftArm.MaxStructure);

        // Destroy left torso
        leftTorso.ApplyDamage(33, HitDirection.Front);

        // Act
        mech.UpdateDestroyedStatus();

        // Assert
        leftArm.IsBlownOff.ShouldBeTrue();
    }

    [Theory]
    [InlineData(PartLocation.LeftTorso, PartLocation.LeftArm, PartLocation.LeftLeg)]
    [InlineData(PartLocation.RightTorso, PartLocation.RightArm, PartLocation.RightLeg)]
    public void ApplyDamage_WhenSideTorsoDestroyed_ShouldBlowOffArmButNotDestroyLeg(
        PartLocation torsoLocation, PartLocation armLocation, PartLocation legLocation)
    {
        // Arrange
        var parts = CreateBasicPartsData();
        var mech = new Mech("Test", "TST-1A", 50, parts);
        var torso = mech.Parts[torsoLocation];
        var arm = mech.Parts[armLocation];
        var leg = mech.Parts[legLocation];

        // Act - apply enough damage to destroy the side torso via the ApplyDamage flow
        // Side torso has armor 25 + structure 8 = 33
        var hitData = CreateHitDataForLocation(torsoLocation, 33);
        mech.ApplyDamage([hitData], HitDirection.Front);

        // Assert
        torso.IsDestroyed.ShouldBeTrue();
        arm.IsBlownOff.ShouldBeTrue("arm should be blown off when side torso is destroyed");
         leg.IsDestroyed.ShouldBeFalse("leg should NOT be destroyed just because side torso is destroyed");
     }

     [Fact]
     public void GetWaterHeatDissipationBonus_WithSixPlusSubmergedHeatSinks_UsesEarlyReturn()
     {
         var rulesProvider = new TotalWarfareRulesProvider();
         var parts = new List<UnitPart>
         {
             new Leg("Left Leg", PartLocation.LeftLeg, 10, 5),
             new SideTorso("Center Torso", PartLocation.CenterTorso, 15, 2, 10),
             new SideTorso("Left Torso", PartLocation.LeftTorso, 10, 2, 6),
             new SideTorso("Right Torso", PartLocation.RightTorso, 10, 2, 6)
         };
         var mech = new Mech("Test", "Mech", 50, parts);
         
         var leftLeg = mech.Parts[PartLocation.LeftLeg];
         leftLeg.TryAddComponent(new HeatSink(), [4]).ShouldBeTrue();
         leftLeg.TryAddComponent(new HeatSink(), [5]).ShouldBeTrue();
         
         var leftTorso = mech.Parts[PartLocation.LeftTorso];
         leftTorso.TryAddComponent(new HeatSink(), [0]).ShouldBeTrue();
         leftTorso.TryAddComponent(new HeatSink(), [1]).ShouldBeTrue();
         leftTorso.TryAddComponent(new HeatSink(), [2]).ShouldBeTrue();
         
         var rightTorso = mech.Parts[PartLocation.RightTorso];
         rightTorso.TryAddComponent(new HeatSink(), [0]).ShouldBeTrue();
         rightTorso.TryAddComponent(new HeatSink(), [1]).ShouldBeTrue();
         
         var centerTorso = mech.Parts[PartLocation.CenterTorso];
         const int engineRating = 10 * 25;
         var engineData = new ComponentData
         {
             Type = MakaMekComponent.Engine,
             Assignments = [new LocationSlotAssignment(PartLocation.CenterTorso, 0, 6)],
             SpecificData = new EngineStateData(EngineType.Fusion, engineRating)
         };
         centerTorso.TryAddComponent(new Engine(engineData), [0, 1, 2, 3, 4, 5]).ShouldBeTrue();
         
         var position = new HexPosition(new HexCoordinates(1, 1), HexDirection.Top);
         var hex = new Hex(position.Coordinates);
         hex.AddTerrain(new WaterTerrain(-2));
         mech.Deploy(position, hex);

         var heatData = mech.GetHeatData(rulesProvider);

         heatData.DissipationData.WaterDissipationBonus.ShouldBe(6, "cap should be reached from 2+5=7 heat sinks before engine is considered");
     }

     [Fact]
     public void MaxLevelChangeForward_ReturnsTwo()
     {
         var mech = new Mech("Test", "Mech", 50, CreateBasicPartsData());

         mech.MaxLevelChangeForward.ShouldBe(2);
     }

    [Fact]
    public void MaxLevelChangeBackward_ReturnsZero()
    {
        var mech = new Mech("Test", "Mech", 50, CreateBasicPartsData());

        mech.MaxLevelChangeBackward.ShouldBe(0);
    }

    [Fact]
    public void ApplySkid_ShouldNotApplyDamage_WhenDamageDataIsNull()
    {
        var sut = new Mech("Test", "TST-1A", 50, CreateBasicPartsData());
        sut.Deploy(new HexPosition(new HexCoordinates(0, 0), HexDirection.Top), null);
        var initialArmor = sut.Parts[PartLocation.LeftArm].CurrentArmor;

        var command = new MechSkidCommand
        {
            UnitId = Guid.NewGuid(),
            SkidDistance = 1,
            DamageData = null,
            GameOriginId = Guid.NewGuid()
        };

        sut.ApplySkid(command);

        sut.Parts[PartLocation.LeftArm].CurrentArmor.ShouldBe(initialArmor);
    }

    [Fact]
    public void ApplySkid_ShouldApplyDamage_WhenDamageDataHasValidHitLocations()
    {
        var sut = new Mech("Test", "TST-1A", 50, CreateBasicPartsData());
        sut.Deploy(new HexPosition(new HexCoordinates(0, 0), HexDirection.Top), null);
        var initialArmor = sut.Parts[PartLocation.LeftArm].CurrentArmor;

        var hitData = new LocationHitData(
            [new LocationDamageData(PartLocation.LeftArm, 5, 0, false)],
            [],
            [],
            PartLocation.LeftArm);
        var damageData = new FallingDamageData(
            HexDirection.Top,
            new HitLocationsData([hitData], 5),
            new DiceResult(3),
            HitDirection.Front);
        var command = new MechSkidCommand
        {
            UnitId = Guid.NewGuid(),
            SkidDistance = 1,
            DamageData = damageData,
            GameOriginId = Guid.NewGuid()
        };

        sut.ApplySkid(command);

        sut.Parts[PartLocation.LeftArm].CurrentArmor.ShouldBe(initialArmor - 5);
    }

    [Fact]
    public void ApplySkid_ShouldNotSetProne()
    {
        var sut = new Mech("Test", "TST-1A", 50, CreateBasicPartsData());
        sut.Deploy(new HexPosition(new HexCoordinates(0, 0), HexDirection.Top), null);

        var hitData = new LocationHitData(
            [new LocationDamageData(PartLocation.LeftArm, 0, 1, false)],
            [],
            [],
            PartLocation.LeftArm);
        var damageData = new FallingDamageData(
            HexDirection.Top,
            new HitLocationsData([hitData], 1),
            new DiceResult(3),
            HitDirection.Front);
        var command = new MechSkidCommand
        {
            UnitId = Guid.NewGuid(),
            SkidDistance = 1,
            DamageData = damageData,
            GameOriginId = Guid.NewGuid()
        };

        sut.ApplySkid(command);

        sut.IsProne.ShouldBeFalse();
    }

    [Fact]
    public void ApplySkid_ShouldNotDamagePilot()
    {
        var sut = new Mech("Test", "TST-1A", 50, CreateBasicPartsData());
        sut.AssignPilot(new MechWarrior("John", "Doe"));
        sut.Deploy(new HexPosition(new HexCoordinates(0, 0), HexDirection.Top), null);

        var hitData = new LocationHitData(
            [new LocationDamageData(PartLocation.LeftArm, 0, 1, false)],
            [],
            [],
            PartLocation.LeftArm);
        var damageData = new FallingDamageData(
            HexDirection.Top,
            new HitLocationsData([hitData], 1),
            new DiceResult(3),
            HitDirection.Front);
        var command = new MechSkidCommand
        {
            UnitId = Guid.NewGuid(),
            SkidDistance = 1,
            DamageData = damageData,
            GameOriginId = Guid.NewGuid()
        };

        sut.ApplySkid(command);

        sut.Pilot.ShouldNotBeNull();
        sut.Pilot.Injuries.ShouldBe(0);
    }

    [Fact]
    public void IsSubmerged_ReturnsFalse_WhenNotDeployed()
    {
        var sut = new Mech("Test", "TST-1A", 50, CreateBasicPartsData());

        sut.IsSubmerged.ShouldBeFalse();
    }

    [Fact]
    public void IsSubmerged_ReturnsFalse_WhenNoWater()
    {
        var sut = new Mech("Test", "TST-1A", 50, CreateBasicPartsData());
        var hex = new Hex(new HexCoordinates(1, 1));
        sut.Deploy(new HexPosition(new HexCoordinates(1, 1), HexDirection.Top), hex);

        sut.IsSubmerged.ShouldBeFalse();
    }

    [Theory]
    [InlineData(0, false)]  // Depth 0, standing height 2 → not submerged
    [InlineData(1, false)]  // Depth 1, standing height 2 → not submerged
    [InlineData(2, true)]   // Depth 2, standing height 2 → submerged
    [InlineData(3, true)]   // Depth 3, standing height 2 → submerged
    public void IsSubmerged_StandingMech(int depth, bool expected)
    {
        var sut = new Mech("Test", "TST-1A", 50, CreateBasicPartsData());
        var hex = new Hex(new HexCoordinates(1, 1));
        hex.AddTerrain(new WaterTerrain(-depth));
        sut.Deploy(new HexPosition(new HexCoordinates(1, 1), HexDirection.Top), hex);

        sut.IsSubmerged.ShouldBe(expected);
    }

    [Theory]
    [InlineData(0, false)]  // Depth 0, prone height 1 → not submerged
    [InlineData(1, true)]   // Depth 1, prone height 1 → submerged
    [InlineData(2, true)]   // Depth 2, prone height 1 → submerged
    public void IsSubmerged_ProneMech(int depth, bool expected)
    {
        var sut = new Mech("Test", "TST-1A", 50, CreateBasicPartsData());
        var hex = new Hex(new HexCoordinates(1, 1));
        hex.AddTerrain(new WaterTerrain(-depth));
        sut.Deploy(new HexPosition(new HexCoordinates(1, 1), HexDirection.Top), hex);
        sut.SetProne();

        sut.IsSubmerged.ShouldBe(expected);
    }
}
