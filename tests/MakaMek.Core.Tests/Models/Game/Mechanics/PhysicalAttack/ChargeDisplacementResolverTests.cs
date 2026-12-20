using NSubstitute;
using Sanet.MakaMek.Core.Data.Game.Mechanics;
using Sanet.MakaMek.Core.Data.Game.Mechanics.PhysicalAttacks;
using Sanet.MakaMek.Core.Models.Game;
using Sanet.MakaMek.Core.Models.Game.Dice;
using Sanet.MakaMek.Core.Models.Game.Mechanics.Displacement;
using Sanet.MakaMek.Core.Models.Game.Mechanics.PhysicalAttack;
using Sanet.MakaMek.Core.Models.Game.Rules;
using Sanet.MakaMek.Core.Models.Units;
using Sanet.MakaMek.Core.Models.Units.Mechs;
using Sanet.MakaMek.Core.Models.Units.Pilots;
using Sanet.MakaMek.Core.Tests.Utils;
using Sanet.MakaMek.Core.Utils;
using Sanet.Localization;
using Sanet.MakaMek.Map.Factories;
using Sanet.MakaMek.Map.Generators;
using Sanet.MakaMek.Map.Models;
using Sanet.MakaMek.Map.Models.MovementCosts;
using Sanet.MakaMek.Map.Models.Terrains;
using Shouldly;

namespace Sanet.MakaMek.Core.Tests.Models.Game.Mechanics.PhysicalAttack;

public class ChargeDisplacementResolverTests
{
    private static readonly HexCoordinates AttackerCoordinates = new(5, 5);
    private static readonly HexCoordinates TargetCoordinates =
        AttackerCoordinates.GetNeighbour(HexDirection.Top);
    private static readonly HexDirection ChargeDirection = HexDirection.Top;

    private readonly ChargeDisplacementResolver _sut =
        new(new TotalWarfareRulesProvider(),
            new DominoEffectResolver(Substitute.For<IDiceRoller>()));

    [Fact]
    public void ResolveHit_DisplacesTheTargetInTheChargeDirectionAndAdvancesTheAttacker()
    {
        // Arrange
        var map = CreateMap();
        var attacker = CreateMech(new HexPosition(AttackerCoordinates, ChargeDirection));
        var target = CreateMech(new HexPosition(TargetCoordinates, HexDirection.Bottom));
        MoveToChargeApproach(attacker, target.Position!);

        // Act
        var result = _sut.ResolveHit(attacker, target, map, [attacker, target], Guid.NewGuid());

        // Assert
        result.ShouldNotBeNull();
        result.TargetDestination!.Coordinates.ShouldBe(TargetCoordinates.GetNeighbour(ChargeDirection));
        result.TargetDestination.Facing.ShouldBe(target.Position!.Facing);
        result.AttackerDestination!.Coordinates.ShouldBe(TargetCoordinates);
        result.DominoEffect.ShouldBeNull();
        result.TriggersAutomaticFall.ShouldBeFalse();
    }

    [Fact]
    public void ResolveHit_WhenTheTargetDropsMoreThanTheSafeLimit_ReportsTheFall()
    {
        // Arrange: the hex behind the target is three levels lower. A forced descent is legal,
        // but a drop deeper than two levels also forces a piloting check.
        var map = CreateMap();
        var attacker = CreateMech(new HexPosition(AttackerCoordinates, ChargeDirection));
        var target = CreateMech(new HexPosition(TargetCoordinates, HexDirection.Bottom));
        MoveToChargeApproach(attacker, target.Position!);
        var primaryCoordinates = TargetCoordinates.GetNeighbour(ChargeDirection);
        ((BattleMap)map).AddHex(new Hex(primaryCoordinates, -3));

        // Act
        var result = _sut.ResolveHit(attacker, target, map, [attacker, target], Guid.NewGuid());

        // Assert
        result.ShouldNotBeNull();
        result.TargetDestination!.Coordinates.ShouldBe(primaryCoordinates);
        result.AttackerDestination!.Coordinates.ShouldBe(TargetCoordinates);
        result.LevelsFallen.ShouldBe(3);
        result.TriggersAutomaticFall.ShouldBeTrue();
    }

    [Fact]
    public void ResolveHit_IntoAnOccupiedHex_ResolvesTheDominoChain()
    {
        // Arrange
        var map = CreateMap();
        var attacker = CreateMech(new HexPosition(AttackerCoordinates, ChargeDirection));
        var target = CreateMech(new HexPosition(TargetCoordinates, HexDirection.Bottom));
        var occupant = CreateMech(new HexPosition(
            TargetCoordinates.GetNeighbour(ChargeDirection), HexDirection.Bottom));
        MoveToChargeApproach(attacker, target.Position!);

        // Act
        var result = _sut.ResolveHit(attacker, target, map, [attacker, target, occupant], Guid.NewGuid());

        // Assert
        result.ShouldNotBeNull();
        result.DominoEffect.ShouldNotBeNull().HasDisplacements.ShouldBeTrue();
        result.DominoEffect.Commands.ShouldHaveSingleItem().UnitId.ShouldBe(occupant.Id);
        result.DominoEffect.Commands[0].DisplacementReason.ShouldBe(DisplacementReason.DominoEffect);
        result.TargetDestination!.Coordinates.ShouldBe(TargetCoordinates.GetNeighbour(ChargeDirection));
        result.AttackerDestination!.Coordinates.ShouldBe(TargetCoordinates);
    }

    /// <summary>
    /// A 'Mech airborne for a pending Death From Above is not a ground occupant: the target is
    /// displaced into its hex without a domino and the airborne unit cannot be displaced
    /// (Total Warfare p.149).
    /// </summary>
    [Fact]
    public void ResolveHit_WhenTheDestinationIsHeldOnlyByAnAirborneDfaAttacker_DoesNotDisplaceIt()
    {
        // Arrange
        var map = CreateMap();
        var attacker = CreateMech(new HexPosition(AttackerCoordinates, ChargeDirection));
        var target = CreateMech(new HexPosition(TargetCoordinates, HexDirection.Bottom));
        var dfaAttacker = CreateMech(new HexPosition(
            TargetCoordinates.GetNeighbour(ChargeDirection), HexDirection.Bottom, AirborneLevel: 4));
        dfaAttacker.DeclarePhysicalAttack(new PhysicalAttackDeclarationData
        {
            AttackType = PhysicalAttackType.DFA,
            AttackerLimbs = [],
            TargetId = attacker.Id
        });
        MoveToChargeApproach(attacker, target.Position!);

        // Act
        var result = _sut.ResolveHit(
            attacker, target, map, [attacker, target, dfaAttacker], Guid.NewGuid());

        // Assert
        result.ShouldNotBeNull();
        result.DominoEffect.ShouldBeNull();
        result.TargetDestination!.Coordinates.ShouldBe(TargetCoordinates.GetNeighbour(ChargeDirection));
        result.AttackerDestination!.Coordinates.ShouldBe(TargetCoordinates);
    }

    [Fact]
    public void ResolveHit_WhenBothUnitsAreDestroyed_ReturnsNull()
    {
        // Arrange
        var map = CreateMap();
        var attacker = CreateMech(new HexPosition(AttackerCoordinates, ChargeDirection));
        var target = CreateMech(new HexPosition(TargetCoordinates, HexDirection.Bottom));
        MoveToChargeApproach(attacker, target.Position!);
        Destroy(attacker);
        Destroy(target);

        // Act
        var result = _sut.ResolveHit(attacker, target, map, [attacker, target], Guid.NewGuid());

        // Assert
        result.ShouldBeNull();
    }

    [Fact]
    public void ResolveHit_WhenThePrimaryHexIsProhibitedTerrain_LeavesBothUnitsInPlace()    {
        // Arrange: the hex behind the target is too high to enter, so the target cannot be pushed.
        var map = CreateMap();
        var attacker = CreateMech(new HexPosition(AttackerCoordinates, ChargeDirection));
        var target = CreateMech(new HexPosition(TargetCoordinates, HexDirection.Bottom));
        MoveToChargeApproach(attacker, target.Position!);
        var primaryCoordinates = TargetCoordinates.GetNeighbour(ChargeDirection);
        ((BattleMap)map).AddHex(new Hex(primaryCoordinates, 3));

        // Act
        var result = _sut.ResolveHit(attacker, target, map, [attacker, target], Guid.NewGuid());

        // Assert: neither unit moves; damage and PSRs are resolved by the caller regardless.
        result.ShouldBeNull();
    }

    [Fact]
    public void ResolveHit_WhenThePrimaryHexIsOffTheMap_LeavesBothUnitsInPlace()
    {
        // Arrange: the target stands on the far edge, so one hex beyond it is off the map.
        var map = CreateMap();
        var attackerCoordinates = new HexCoordinates(5, 2);
        var targetCoordinates = new HexCoordinates(5, 1);
        var attacker = CreateMech(new HexPosition(attackerCoordinates, HexDirection.Top));
        var target = CreateMech(new HexPosition(targetCoordinates, HexDirection.Bottom));
        MoveToChargeApproach(attacker, target.Position!);

        // Act
        var result = _sut.ResolveHit(attacker, target, map, [attacker, target], Guid.NewGuid());

        // Assert
        result.ShouldBeNull();
    }

    [Fact]
    public void ResolveHit_WhenTheTargetIsDestroyed_LetsTheAttackerAdvance()
    {
        // Arrange
        var map = CreateMap();
        var attacker = CreateMech(new HexPosition(AttackerCoordinates, ChargeDirection));
        var target = CreateMech(new HexPosition(TargetCoordinates, HexDirection.Bottom));
        MoveToChargeApproach(attacker, target.Position!);
        Destroy(target);

        // Act
        var result = _sut.ResolveHit(attacker, target, map, [attacker, target], Guid.NewGuid());

        // Assert
        result.ShouldNotBeNull();
        result.TargetDestination.ShouldBeNull();
        result.AttackerDestination!.Coordinates.ShouldBe(TargetCoordinates);
    }

    [Fact]
    public void ResolveHit_WhenTheAttackerIsDestroyed_StillDisplacesTheTarget()
    {
        // Arrange
        var map = CreateMap();
        var attacker = CreateMech(new HexPosition(AttackerCoordinates, ChargeDirection));
        var target = CreateMech(new HexPosition(TargetCoordinates, HexDirection.Bottom));
        MoveToChargeApproach(attacker, target.Position!);
        Destroy(attacker);

        // Act
        var result = _sut.ResolveHit(attacker, target, map, [attacker, target], Guid.NewGuid());

        // Assert
        result.ShouldNotBeNull();
        result.TargetDestination!.Coordinates.ShouldBe(TargetCoordinates.GetNeighbour(ChargeDirection));
        result.AttackerDestination.ShouldBeNull();
    }

    [Fact]
    public void ResolveMiss_PlacesTheAttackerInTheRightSideHexFirst()
    {
        // Arrange
        var map = CreateMap();
        var attacker = CreateMech(new HexPosition(AttackerCoordinates, ChargeDirection));

        // Act
        var result = ChargeDisplacementResolver.ResolveMiss(attacker, map, [attacker]);

        // Assert: the right-of-arc hex is one of the two hexes flanking the target hex.
        result.ShouldNotBeNull();
        result.TargetDestination.ShouldBeNull();
        result.AttackerDestination!.Coordinates.ShouldBe(
            AttackerCoordinates.GetNeighbour(ChargeDirection.Rotate(1)));
        result.AttackerDestination.Coordinates.DistanceTo(TargetCoordinates).ShouldBe(1);
    }

    [Fact]
    public void ResolveMiss_WhenTheSideHexIsOneLevelLower_ReportsTheDropWithoutRejectingIt()
    {
        // Arrange: one level down is a legal forced entry, not a deep drop.
        var map = CreateMap();
        var attacker = CreateMech(new HexPosition(AttackerCoordinates, ChargeDirection));
        var rightCoordinates = AttackerCoordinates.GetNeighbour(ChargeDirection.Rotate(1));
        ((BattleMap)map).AddHex(new Hex(rightCoordinates, -1));

        // Act
        var result = ChargeDisplacementResolver.ResolveMiss(attacker, map, [attacker]);

        // Assert
        result.ShouldNotBeNull();
        result.AttackerDestination!.Coordinates.ShouldBe(rightCoordinates);
        result.LevelsFallen.ShouldBe(1);
        result.TriggersAutomaticFall.ShouldBeFalse();
    }

    [Fact]
    public void ResolveMiss_WhenTheRightSideHexIsOccupied_UsesTheLeftSideHex()
    {
        // Arrange
        var map = CreateMap();
        var attacker = CreateMech(new HexPosition(AttackerCoordinates, ChargeDirection));
        var blocker = CreateMech(new HexPosition(
            AttackerCoordinates.GetNeighbour(ChargeDirection.Rotate(1)), HexDirection.Bottom));

        // Act
        var result = ChargeDisplacementResolver.ResolveMiss(attacker, map, [attacker, blocker]);

        // Assert
        result.ShouldNotBeNull();
        result.AttackerDestination!.Coordinates.ShouldBe(
            AttackerCoordinates.GetNeighbour(ChargeDirection.Rotate(-1)));
    }

    [Fact]
    public void ResolveMiss_WhenBothSideHexesOfTheForwardArcAreOccupied_ReturnsNull()
    {
        // Arrange
        var map = CreateMap();
        var attacker = CreateMech(new HexPosition(AttackerCoordinates, ChargeDirection));
        var right = CreateMech(new HexPosition(
            AttackerCoordinates.GetNeighbour(ChargeDirection.Rotate(1)), HexDirection.Bottom));
        var left = CreateMech(new HexPosition(
            AttackerCoordinates.GetNeighbour(ChargeDirection.Rotate(-1)), HexDirection.Bottom));

        // Act
        var result = ChargeDisplacementResolver.ResolveMiss(attacker, map, [attacker, right, left]);

        // Assert: a missed charge never falls back to a rear-side hex.
        result.ShouldBeNull();
    }

    [Fact]
    public void ResolveMiss_WhenTheSideHexIsADeepDrop_RejectsIt()
    {
        // Arrange
        var map = CreateMap();
        var attacker = CreateMech(new HexPosition(AttackerCoordinates, ChargeDirection));
        var rightCoordinates = AttackerCoordinates.GetNeighbour(ChargeDirection.Rotate(1));
        ((BattleMap)map).AddHex(new Hex(rightCoordinates, -3));

        // Act
        var result = ChargeDisplacementResolver.ResolveMiss(attacker, map, [attacker]);

        // Assert
        result.ShouldNotBeNull();
        result.AttackerDestination!.Coordinates.ShouldNotBe(rightCoordinates);
        result.AttackerDestination.Coordinates.ShouldBe(
            AttackerCoordinates.GetNeighbour(ChargeDirection.Rotate(-1)));
    }

    [Fact]
    public void ResolveMiss_WhenTheSideHexIsTooHigh_RejectsIt()
    {
        // Arrange
        var map = CreateMap();
        var attacker = CreateMech(new HexPosition(AttackerCoordinates, ChargeDirection));
        var rightCoordinates = AttackerCoordinates.GetNeighbour(ChargeDirection.Rotate(1));
        ((BattleMap)map).AddHex(new Hex(rightCoordinates, 3));

        // Act
        var result = ChargeDisplacementResolver.ResolveMiss(attacker, map, [attacker]);

        // Assert
        result.ShouldNotBeNull();
        result.AttackerDestination!.Coordinates.ShouldBe(
            AttackerCoordinates.GetNeighbour(ChargeDirection.Rotate(-1)));
    }

    [Fact]
    public void ResolveMiss_WhenTheAttackerIsDestroyed_ReturnsNull()
    {
        // Arrange
        var map = CreateMap();
        var attacker = CreateMech(new HexPosition(AttackerCoordinates, ChargeDirection));
        Destroy(attacker);

        // Act
        var result = ChargeDisplacementResolver.ResolveMiss(attacker, map, [attacker]);

        // Assert
        result.ShouldBeNull();
    }

    [Fact]
    public void ResolveHit_WhenTheOccupiedHexCannotBeDislodged_LeavesBothUnitsInPlace()
    {
        // Arrange: the occupant's own destination is too high, so the domino chain is blocked
        var map = CreateMap();
        var attacker = CreateMech(new HexPosition(AttackerCoordinates, ChargeDirection));
        var target = CreateMech(new HexPosition(TargetCoordinates, HexDirection.Bottom));
        var primaryCoordinates = TargetCoordinates.GetNeighbour(ChargeDirection);
        var occupant = CreateMech(new HexPosition(primaryCoordinates, HexDirection.Bottom));
        MoveToChargeApproach(attacker, target.Position!);
        ((BattleMap)map).AddHex(new Hex(primaryCoordinates.GetNeighbour(ChargeDirection), 3));

        // Act
        var result = _sut.ResolveHit(attacker, target, map, [attacker, target, occupant], Guid.NewGuid());

        // Assert: the target stays put and the attacker does not advance.
        result.ShouldBeNull();
    }

    [Fact]
    public void ResolveHit_WithoutACommittedMovement_ReturnsNull()
    {
        // Arrange
        var map = CreateMap();
        var attacker = CreateMech(new HexPosition(AttackerCoordinates, ChargeDirection));
        var target = CreateMech(new HexPosition(TargetCoordinates, HexDirection.Bottom));

        // Act
        var result = _sut.ResolveHit(attacker, target, map, [attacker, target]);

        // Assert
        result.ShouldBeNull();
    }

    [Fact]
    public void ResolveHit_WhenTheCommittedMovementHasOnlyTurns_ReturnsNull()
    {
        // Arrange: a path without a translation cannot define a charge direction.
        var map = CreateMap();
        var attacker = CreateMech(new HexPosition(AttackerCoordinates, ChargeDirection));
        var target = CreateMech(new HexPosition(TargetCoordinates, HexDirection.Bottom));
        var turnOnlyPath = new MovementPath(
            [new PathSegment(
                attacker.Position!,
                attacker.Position! with { Facing = ChargeDirection.Rotate(1) },
                [])],
            MovementType.Walk);
        attacker.Move(turnOnlyPath, null, true, attacker.Position);

        // Act
        var result = _sut.ResolveHit(attacker, target, map, [attacker, target]);

        // Assert
        result.ShouldBeNull();
    }

    [Fact]
    public void ResolveHit_WhenTheLastTranslationIsNotOneHex_ReturnsNull()
    {
        // Arrange: the committed movement must approach the target from an adjacent hex.
        var map = CreateMap();
        var attacker = CreateMech(new HexPosition(AttackerCoordinates, ChargeDirection));
        var target = CreateMech(new HexPosition(TargetCoordinates, HexDirection.Bottom));
        var farCoordinates = AttackerCoordinates
            .GetNeighbour(ChargeDirection)
            .GetNeighbour(ChargeDirection);
        var nonAdjacentPath = new MovementPath(
            [new PathSegment(
                attacker.Position!,
                new HexPosition(farCoordinates, ChargeDirection),
                [])],
            MovementType.Walk);
        attacker.Move(nonAdjacentPath, null, true, attacker.Position);

        // Act
        var result = _sut.ResolveHit(attacker, target, map, [attacker, target]);

        // Assert
        result.ShouldBeNull();
    }

    [Fact]
    public void ResolveHit_WhenTheTargetHasNoPosition_ReturnsNull()
    {
        // Arrange: an undeployed target has no hex to be displaced from.
        var map = CreateMap();
        var attacker = CreateMech(new HexPosition(AttackerCoordinates, ChargeDirection));
        var target = CreateMechWithoutDeployment();
        MoveToChargeApproach(attacker, new HexPosition(TargetCoordinates, ChargeDirection));

        // Act
        var result = _sut.ResolveHit(attacker, target, map, [attacker, target]);

        // Assert
        result.ShouldBeNull();
    }

    [Fact]
    public void ResolveMiss_WhenTheAttackerHasNoPosition_ReturnsNull()
    {
        // Arrange
        var map = CreateMap();
        var attacker = CreateMechWithoutDeployment();

        // Act
        var result = ChargeDisplacementResolver.ResolveMiss(attacker, map, [attacker]);

        // Assert
        result.ShouldBeNull();
    }

    private static void MoveToChargeApproach(IUnit attacker, HexPosition destination)
    {
        attacker.Move(
            new MovementPath(
                [new PathSegment(
                    attacker.Position!,
                    destination,
                    [new TerrainMovementCost { TerrainId = MakaMekTerrains.Clear, Value = 1 }])],
                MovementType.Walk),
            null,
            true,
            attacker.Position);
    }

    private static void Destroy(IUnit unit) =>
        unit.ApplyDamage(
            [new Sanet.MakaMek.Core.Data.Game.LocationHitData(
                [new Sanet.MakaMek.Core.Data.Game.LocationDamageData(PartLocation.Head, 0, 50, true)],
                [], [3, 4], PartLocation.Head)],
            HitDirection.Front);

    private static IBattleMap CreateMap() =>
        new BattleMapFactory().GenerateMap(10, 10,
            new SingleTerrainGenerator(10, 10, new ClearTerrain()));

    private static Mech CreateMech(HexPosition position)
    {
        var mech = CreateMechWithoutDeployment();
        mech.Deploy(position, null);
        return mech;
    }

    private static Mech CreateMechWithoutDeployment()
    {
        var factory = new MechFactory(
            new TotalWarfareRulesProvider(),
            new ClassicBattletechComponentProvider(),
            Substitute.For<ILocalizationService>());
        var data = MechFactoryTests.CreateDummyMechData();
        data.Id = Guid.NewGuid();
        var mech = factory.Create(data);
        mech.AssignPilot(new MechWarrior("Test", "Pilot", gunnery: 4, piloting: 5));
        return mech;
    }
}
