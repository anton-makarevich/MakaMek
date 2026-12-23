using NSubstitute;
using Sanet.MakaMek.Core.Data.Game.Mechanics.PhysicalAttacks;
using Sanet.MakaMek.Core.Models.Game;
using Sanet.MakaMek.Core.Models.Game.Dice;
using Sanet.MakaMek.Core.Models.Game.Mechanics.Displacement;
using Sanet.MakaMek.Core.Models.Game.Mechanics.PhysicalAttack;
using Sanet.MakaMek.Core.Models.Game.Rules;
using Sanet.MakaMek.Core.Models.Units;
using Sanet.MakaMek.Map.Factories;
using Sanet.MakaMek.Map.Models;
using Sanet.MakaMek.Map.Models.Terrains;
using Shouldly;

namespace Sanet.MakaMek.Core.Tests.Models.Game.Mechanics.PhysicalAttack;

public class PushDisplacementResolverTests
{
    private static readonly HexCoordinates AttackerHex = new(5, 5);
    private static readonly HexCoordinates TargetHex = AttackerHex.GetNeighbour(HexDirection.Top);
    private static readonly HexCoordinates DestinationHex = TargetHex.GetNeighbour(HexDirection.Top);

    private readonly IDiceRoller _diceRoller = Substitute.For<IDiceRoller>();
    private readonly PushDisplacementResolver _sut;

    public PushDisplacementResolverTests()
    {
        _sut = new PushDisplacementResolver(
            new TotalWarfareRulesProvider(), new DominoEffectResolver(_diceRoller));
    }

    [Fact]
    public void Resolve_AllowedPush_MovesTheTargetOneHexAwayAndTheAttackerIntoItsHex()
    {
        // Arrange
        var map = CreateFlatMap();
        var attacker = UnitAt(AttackerHex, HexDirection.Top);
        var target = UnitAt(TargetHex, HexDirection.Bottom);

        // Act
        var result = _sut.Resolve(attacker, target, map, [attacker, target]);

        // Assert
        result.ShouldNotBeNull();
        result.TargetDestination.Coordinates.ShouldBe(DestinationHex);
        result.TargetDestination.Facing.ShouldBe(target.Position!.Facing);
        result.TargetDestination.Surface.ShouldBe(HexSurface.Ground);
        result.AttackerDestination.Coordinates.ShouldBe(TargetHex);
        result.AttackerDestination.Facing.ShouldBe(attacker.Position!.Facing);
        result.LevelsFallen.ShouldBe(0);
        result.TriggersAutomaticFall.ShouldBeFalse();
    }

    [Fact]
    public void Resolve_DestinationOffTheMap_IsBlocked()
    {
        // Arrange: the target stands at the edge, so the destination would be off-map
        var map = (BattleMap)new BattleMapFactory().CreateEmpty(10, 10);
        AddHex(map, new HexCoordinates(5, 2));
        AddHex(map, new HexCoordinates(5, 1));
        var attacker = UnitAt(new HexCoordinates(5, 2), HexDirection.Top);
        var target = UnitAt(new HexCoordinates(5, 1), HexDirection.Bottom);

        // Act
        var result = _sut.Resolve(attacker, target, map, [attacker, target]);

        // Assert
        result.ShouldBeNull();
    }

    [Fact]
    public void Resolve_DestinationOccupiedByAnotherUnit_ResolvesADominoForTheOccupant()
    {
        // Arrange
        var map = CreateFlatMap();
        var attacker = UnitAt(AttackerHex, HexDirection.Top);
        var target = UnitAt(TargetHex, HexDirection.Bottom);
        var occupant = UnitAt(DestinationHex, HexDirection.Top);

        // Act
        var result = _sut.Resolve(attacker, target, map, [attacker, target, occupant]);

        // Assert
        result.ShouldNotBeNull();
        result.TargetDestination.Coordinates.ShouldBe(DestinationHex);
        result.AttackerDestination.Coordinates.ShouldBe(TargetHex);
        result.TriggersAutomaticFall.ShouldBeFalse();
        result.DominoEffect.ShouldNotBeNull();
        result.DominoEffect!.Outcome.ShouldBe(DominoEffectOutcome.Resolved);
        result.DominoEffect.Commands.ShouldHaveSingleItem().UnitId.ShouldBe(occupant.Id);
        result.DominoEffect.PsrCandidates.ShouldContain(target);
    }

    /// <summary>
    /// A 'Mech airborne for a pending Death From Above is not a ground occupant, so the pushed
    /// target enters its hex without a chain and the airborne unit cannot be displaced
    /// (Total Warfare p.149).
    /// </summary>
    [Fact]
    public void Resolve_DestinationHeldOnlyByAnAirborneDfaAttacker_PushesWithoutADomino()
    {
        // Arrange
        var map = CreateFlatMap();
        var attacker = UnitAt(AttackerHex, HexDirection.Top);
        var target = UnitAt(TargetHex, HexDirection.Bottom);
        var dfaAttacker = AirborneDfaUnitAt(DestinationHex, HexDirection.Top);

        // Act
        var result = _sut.Resolve(attacker, target, map, [attacker, target, dfaAttacker]);

        // Assert
        result.ShouldNotBeNull();
        result.TargetDestination.Coordinates.ShouldBe(DestinationHex);
        result.AttackerDestination.Coordinates.ShouldBe(TargetHex);
        result.DominoEffect.ShouldBeNull();
    }

    [Fact]
    public void Resolve_ChainBlockedAtALaterLink_StillMovesTheTargetAndKeepsTheEarlierLinks()
    {
        // Arrange: the chain continues Top; the hex after the second occupant is three levels higher
        var map = CreateFlatMap();
        var firstChainHex = DestinationHex.GetNeighbour(HexDirection.Top);
        var secondChainHex = firstChainHex.GetNeighbour(HexDirection.Top);
        AddHex(map, new Hex(secondChainHex, 3));
        var attacker = UnitAt(AttackerHex, HexDirection.Top);
        var target = UnitAt(TargetHex, HexDirection.Bottom);
        var firstOccupant = UnitAt(DestinationHex, HexDirection.Top);
        var secondOccupant = UnitAt(firstChainHex, HexDirection.Top);

        // Act
        var result = _sut.Resolve(
            attacker, target, map, [attacker, target, firstOccupant, secondOccupant]);

        // Assert: the first occupant is displaced, the second stays put and shares its hex.
        result.ShouldNotBeNull();
        result.TargetDestination.Coordinates.ShouldBe(DestinationHex);
        result.AttackerDestination.Coordinates.ShouldBe(TargetHex);
        result.DominoEffect.ShouldNotBeNull();
        result.DominoEffect!.Outcome.ShouldBe(DominoEffectOutcome.PartiallyResolved);
        result.DominoEffect.Commands.ShouldHaveSingleItem().UnitId.ShouldBe(firstOccupant.Id);
        result.DominoEffect.PsrCandidates.ShouldBe([target, firstOccupant, secondOccupant]);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public void Resolve_AscentWithinTheUnitsLimit_IsAllowedWithoutAFall(int ascent)
    {
        // Arrange: a Mech may be displaced up to two levels in one hex
        var map = CreateFlatMap();
        AddHex(map, new Hex(DestinationHex, ascent));
        var attacker = UnitAt(AttackerHex, HexDirection.Top);
        var target = UnitAt(TargetHex, HexDirection.Bottom);

        // Act
        var result = _sut.Resolve(attacker, target, map, [attacker, target]);

        // Assert
        result.ShouldNotBeNull();
        result.TargetDestination.Coordinates.ShouldBe(DestinationHex);
        result.TargetDestination.Surface.ShouldBe(HexSurface.Ground);
        result.LevelsFallen.ShouldBe(0);
        result.TriggersAutomaticFall.ShouldBeFalse();
        result.AttackerDestination.Coordinates.ShouldBe(TargetHex);
        result.AttackerDestination.Surface.ShouldBe(HexSurface.Ground);
    }

    [Fact]
    public void Resolve_AscentOfThreeLevels_IsBlocked()
    {
        // Arrange
        var map = CreateFlatMap();
        AddHex(map, new Hex(DestinationHex, 3));
        var attacker = UnitAt(AttackerHex, HexDirection.Top);
        var target = UnitAt(TargetHex, HexDirection.Bottom);

        // Act
        var result = _sut.Resolve(attacker, target, map, [attacker, target]);

        // Assert
        result.ShouldBeNull();
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public void Resolve_DropOfOneOrTwoLevels_IsAllowedWithoutAFall(int levelsFallen)
    {
        // Arrange
        var map = CreateFlatMap();
        AddHex(map, new Hex(TargetHex, levelsFallen));
        var attacker = UnitAt(AttackerHex, HexDirection.Top);
        var target = UnitAt(TargetHex, HexDirection.Bottom);

        // Act
        var result = _sut.Resolve(attacker, target, map, [attacker, target]);

        // Assert
        result.ShouldNotBeNull();
        result.LevelsFallen.ShouldBe(levelsFallen);
        result.TriggersAutomaticFall.ShouldBeFalse();
    }

    [Theory]
    [InlineData(3)]
    [InlineData(5)]
    public void Resolve_DropOfMoreThanTwoLevels_TriggersAnAutomaticFall(int drop)
    {
        // Arrange: downward displacement is unrestricted; both units start at the same level
        var map = CreateFlatMap();
        AddHex(map, new Hex(AttackerHex, drop));
        AddHex(map, new Hex(TargetHex, drop));
        var attacker = UnitAt(AttackerHex, HexDirection.Top);
        var target = UnitAt(TargetHex, HexDirection.Bottom);

        // Act
        var result = _sut.Resolve(attacker, target, map, [attacker, target]);

        // Assert
        result.ShouldNotBeNull();
        result.LevelsFallen.ShouldBe(drop);
        result.TriggersAutomaticFall.ShouldBeTrue();
    }

    [Fact]
    public void Resolve_DestinationBridgeDeckAtTheTargetsLevel_KeepsTheBridgeSurface()
    {
        // Arrange: the target is on a bridge deck at level 2, and the destination deck is also level 2
        var map = CreateFlatMap();
        AddHex(map, CreateBridgeHex(TargetHex, level: 0, bridgeHeight: 2));
        AddHex(map, CreateBridgeHex(DestinationHex, level: 0, bridgeHeight: 2));
        var attacker = UnitAt(AttackerHex, HexDirection.Top);
        var target = UnitAt(TargetHex, HexDirection.Bottom, HexSurface.Bridge);

        // Act
        var result = _sut.Resolve(attacker, target, map, [attacker, target]);

        // Assert
        result.ShouldNotBeNull();
        result.TargetDestination.Surface.ShouldBe(HexSurface.Bridge);
        result.LevelsFallen.ShouldBe(0);
    }

    [Fact]
    public void Resolve_DestinationBridgeDeckAtADifferentLevel_UsesTheGroundSurface()
    {
        // Arrange: the target is on a bridge deck at level 2, the destination deck is at level 4
        // and its ground is at level 2
        var map = CreateFlatMap();
        AddHex(map, CreateBridgeHex(TargetHex, level: 0, bridgeHeight: 2));
        AddHex(map, CreateBridgeHex(DestinationHex, level: 2, bridgeHeight: 2));
        var attacker = UnitAt(AttackerHex, HexDirection.Top);
        var target = UnitAt(TargetHex, HexDirection.Bottom, HexSurface.Bridge);

        // Act
        var result = _sut.Resolve(attacker, target, map, [attacker, target]);

        // Assert
        result.ShouldNotBeNull();
        result.TargetDestination.Surface.ShouldBe(HexSurface.Ground);
        result.LevelsFallen.ShouldBe(0);
    }

    [Fact]
    public void Resolve_DestinationBridgeDeckCloserThanTheGround_SelectsTheBridgeSurface()
    {
        // Arrange: the target is on a level-2 deck; the destination ground is at 0 and its deck at 3
        var map = CreateFlatMap();
        AddHex(map, CreateBridgeHex(TargetHex, level: 0, bridgeHeight: 2));
        AddHex(map, CreateBridgeHex(DestinationHex, level: 0, bridgeHeight: 3));
        var attacker = UnitAt(AttackerHex, HexDirection.Top);
        var target = UnitAt(TargetHex, HexDirection.Bottom, HexSurface.Bridge);

        // Act
        var result = _sut.Resolve(attacker, target, map, [attacker, target]);

        // Assert
        result.ShouldNotBeNull();
        result.TargetDestination.Surface.ShouldBe(HexSurface.Bridge);
        result.LevelsFallen.ShouldBe(0);
    }

    [Fact]
    public void Resolve_BridgeDeckAboveTheLimitWithUnusableGround_IsBlocked()
    {
        // Arrange: the destination deck is three levels above the target and the unit does not fit
        // under the bridge, so no surface is legal
        var map = CreateFlatMap();
        AddHex(map, CreateBridgeHex(DestinationHex, level: 0, bridgeHeight: 3));
        var attacker = UnitAt(AttackerHex, HexDirection.Top);
        var target = UnitAt(TargetHex, HexDirection.Bottom, height: 4);

        // Act
        var result = _sut.Resolve(attacker, target, map, [attacker, target]);

        // Assert
        result.ShouldBeNull();
    }

    [Fact]
    public void Resolve_AscentWithinACustomUnitsLimit_IsAllowed()
    {
        // Arrange: a unit with a single-hex climb limit of one
        var map = CreateFlatMap();
        AddHex(map, new Hex(DestinationHex, 1));
        var attacker = UnitAt(AttackerHex, HexDirection.Top);
        var target = UnitAt(TargetHex, HexDirection.Bottom, maxLevelChangeForward: 1);

        // Act
        var result = _sut.Resolve(attacker, target, map, [attacker, target]);

        // Assert
        result.ShouldNotBeNull();
        result.TargetDestination.Coordinates.ShouldBe(DestinationHex);
        result.LevelsFallen.ShouldBe(0);
    }

    [Fact]
    public void Resolve_AscentAboveACustomUnitsLimit_IsBlocked()
    {
        // Arrange: a unit with a single-hex climb limit of one cannot be forced up two levels
        var map = CreateFlatMap();
        AddHex(map, new Hex(DestinationHex, 2));
        var attacker = UnitAt(AttackerHex, HexDirection.Top);
        var target = UnitAt(TargetHex, HexDirection.Bottom, maxLevelChangeForward: 1);

        // Act
        var result = _sut.Resolve(attacker, target, map, [attacker, target]);

        // Assert
        result.ShouldBeNull();
    }

    [Fact]
    public void Resolve_AttackerAdvance_UsesTheVacatedSurface()
    {
        // Arrange: both units stand on bridge decks at level 2
        var map = CreateFlatMap();
        AddHex(map, CreateBridgeHex(AttackerHex, level: 0, bridgeHeight: 2));
        AddHex(map, CreateBridgeHex(TargetHex, level: 0, bridgeHeight: 2));
        AddHex(map, CreateBridgeHex(DestinationHex, level: 0, bridgeHeight: 2));
        var attacker = UnitAt(AttackerHex, HexDirection.Top, HexSurface.Bridge);
        var target = UnitAt(TargetHex, HexDirection.Bottom, HexSurface.Bridge);

        // Act
        var result = _sut.Resolve(attacker, target, map, [attacker, target]);

        // Assert
        result.ShouldNotBeNull();
        result.AttackerDestination.Coordinates.ShouldBe(TargetHex);
        result.AttackerDestination.Surface.ShouldBe(HexSurface.Bridge);
    }

    [Fact]
    public void Resolve_AttackerAdvanceAboveTheAttackersLimit_BlocksTheWholePush()
    {
        // Arrange: the target can be pushed up two levels, but the attacker can only climb one
        var map = CreateFlatMap();
        AddHex(map, new Hex(TargetHex, 2));
        AddHex(map, new Hex(DestinationHex, 2));
        var attacker = UnitAt(AttackerHex, HexDirection.Top, maxLevelChangeForward: 1);
        var target = UnitAt(TargetHex, HexDirection.Bottom);

        // Act
        var result = _sut.Resolve(attacker, target, map, [attacker, target]);

        // Assert
        result.ShouldBeNull();
    }

    [Fact]
    public void Resolve_AttackerDropAboveTheFallThreshold_BlocksTheWholePush()
    {
        // Arrange: the attacker stands three levels above the target and the vacated hex
        var map = CreateFlatMap();
        AddHex(map, new Hex(AttackerHex, 3));
        var attacker = UnitAt(AttackerHex, HexDirection.Top);
        var target = UnitAt(TargetHex, HexDirection.Bottom);

        // Act
        var result = _sut.Resolve(attacker, target, map, [attacker, target]);

        // Assert
        result.ShouldBeNull();
    }

    [Fact]
    public void Resolve_BlockedAttackerAdvanceInTheDominoBranch_BlocksTheWholePush()
    {
        // Arrange: the domino chain resolves, but the attacker can only climb one level into the
        // vacated hex two levels above it
        var map = CreateFlatMap();
        AddHex(map, new Hex(TargetHex, 2));
        AddHex(map, new Hex(DestinationHex, 2));
        AddHex(map, new Hex(DestinationHex.GetNeighbour(HexDirection.Top), 2));
        var attacker = UnitAt(AttackerHex, HexDirection.Top, maxLevelChangeForward: 1);
        var target = UnitAt(TargetHex, HexDirection.Bottom);
        var occupant = UnitAt(DestinationHex, HexDirection.Top);

        // Act
        var result = _sut.Resolve(attacker, target, map, [attacker, target, occupant]);

        // Assert
        result.ShouldBeNull();
    }

    [Fact]
    public void Resolve_TargetNotDirectlyInFront_IsBlocked()
    {
        // Arrange: the target is in a side hex
        var map = CreateFlatMap();
        var attacker = UnitAt(AttackerHex, HexDirection.Top);
        var target = UnitAt(AttackerHex.GetNeighbour(HexDirection.BottomRight), HexDirection.Bottom);

        // Act
        var result = _sut.Resolve(attacker, target, map, [attacker, target]);

        // Assert
        result.ShouldBeNull();
    }

    [Fact]
    public void Resolve_DestroyedTarget_IsBlocked()
    {
        // Arrange
        var map = CreateFlatMap();
        var attacker = UnitAt(AttackerHex, HexDirection.Top);
        var target = UnitAt(TargetHex, HexDirection.Bottom, isDestroyed: true);

        // Act
        var result = _sut.Resolve(attacker, target, map, [attacker, target]);

        // Assert
        result.ShouldBeNull();
    }

    [Fact]
    public void Resolve_DestroyedAttacker_IsBlocked()
    {
        // Arrange
        var map = CreateFlatMap();
        var attacker = UnitAt(AttackerHex, HexDirection.Top, isDestroyed: true);
        var target = UnitAt(TargetHex, HexDirection.Bottom);

        // Act
        var result = _sut.Resolve(attacker, target, map, [attacker, target]);

        // Assert
        result.ShouldBeNull();
    }

    [Fact]
    public void Resolve_UndeployedAttacker_IsBlocked()
    {
        // Arrange
        var map = CreateFlatMap();
        var attacker = UnitAt(AttackerHex, HexDirection.Top, isDeployed: false);
        var target = UnitAt(TargetHex, HexDirection.Bottom);

        // Act
        var result = _sut.Resolve(attacker, target, map, [attacker, target]);

        // Assert
        result.ShouldBeNull();
    }

    [Fact]
    public void Resolve_UndeployedTarget_IsBlocked()
    {
        // Arrange
        var map = CreateFlatMap();
        var attacker = UnitAt(AttackerHex, HexDirection.Top);
        var target = UnitAt(TargetHex, HexDirection.Bottom, isDeployed: false);

        // Act
        var result = _sut.Resolve(attacker, target, map, [attacker, target]);

        // Assert
        result.ShouldBeNull();
    }

    [Fact]
    public void Resolve_DestinationHexMissingFromTheMap_IsBlocked()
    {
        // Arrange: the destination is inside the map bounds but has no hex
        var map = (BattleMap)new BattleMapFactory().CreateEmpty(10, 10);
        AddHex(map, new Hex(AttackerHex));
        AddHex(map, new Hex(TargetHex));
        var attacker = UnitAt(AttackerHex, HexDirection.Top);
        var target = UnitAt(TargetHex, HexDirection.Bottom);

        // Act
        var result = _sut.Resolve(attacker, target, map, [attacker, target]);

        // Assert
        result.ShouldBeNull();
    }

    [Fact]
    public void Resolve_TargetHexMissingFromTheMap_IsBlocked()
    {
        // Arrange: the target's own hex has no terrain data on the map
        var map = (BattleMap)new BattleMapFactory().CreateEmpty(10, 10);
        AddHex(map, new Hex(DestinationHex));
        var attacker = UnitAt(AttackerHex, HexDirection.Top);
        var target = UnitAt(TargetHex, HexDirection.Bottom);

        // Act
        var result = _sut.Resolve(attacker, target, map, [attacker, target]);

        // Assert
        result.ShouldBeNull();
    }

    private static IUnit UnitAt(HexCoordinates coordinates, HexDirection facing,
        HexSurface surface = HexSurface.Ground, bool isDestroyed = false, bool isDeployed = true,
        int height = 0, int maxLevelChangeForward = 2)
    {
        var unit = Substitute.For<IUnit>();
        unit.Id.Returns(Guid.NewGuid());
        if (isDeployed)
            unit.Position.Returns(new HexPosition(coordinates, facing, surface));
        else
            unit.Position.Returns((HexPosition?)null);
        unit.IsDeployed.Returns(isDeployed);
        unit.IsDestroyed.Returns(isDestroyed);
        unit.Height.Returns(height);
        unit.MaxLevelChangeForward.Returns(maxLevelChangeForward);
        return unit;
    }

    /// <summary>
    /// A 'Mech waiting airborne for a pending Death From Above is not a ground occupant.
    /// </summary>
    private static IUnit AirborneDfaUnitAt(HexCoordinates coordinates, HexDirection facing)
    {
        var unit = UnitAt(coordinates, facing);
        unit.Position.Returns(new HexPosition(coordinates, facing, AirborneLevel: 4));
        unit.HasPendingMovementAttack.Returns(true);
        unit.DeclaredPhysicalAttack.Returns(new PhysicalAttackDeclarationData
        {
            AttackType = PhysicalAttackType.DFA,
            AttackerLimbs = [],
            TargetId = Guid.NewGuid()
        });
        return unit;
    }

    private static BattleMap CreateFlatMap()
    {
        var map = (BattleMap)new BattleMapFactory().CreateEmpty(10, 10);
        for (var q = 1; q <= 10; q++)
        for (var r = 1; r <= 10; r++)
            AddHex(map, new HexCoordinates(q, r));
        return map;
    }

    private static Hex CreateBridgeHex(HexCoordinates coordinates, int level, int bridgeHeight)
    {
        var hex = new Hex(coordinates, level);
        hex.AddTerrain(new BridgeTerrain(bridgeHeight, 10));
        return hex;
    }

    private static void AddHex(BattleMap map, HexCoordinates coordinates) => AddHex(map, new Hex(coordinates));

    private static void AddHex(BattleMap map, Hex hex) => map.AddHex(hex);
}
