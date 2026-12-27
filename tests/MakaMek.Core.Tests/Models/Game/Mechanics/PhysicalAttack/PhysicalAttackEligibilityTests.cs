using NSubstitute;
using Sanet.Localization;
using Sanet.MakaMek.Core.Data.Game;
using Sanet.MakaMek.Core.Data.Game.Mechanics.PhysicalAttacks;
using Sanet.MakaMek.Core.Data.Units.Components;
using Sanet.MakaMek.Core.Models.Game;
using Sanet.MakaMek.Core.Models.Game.Mechanics.PhysicalAttack;
using Sanet.MakaMek.Core.Models.Game.Players;
using Sanet.MakaMek.Core.Models.Game.Rules;
using Sanet.MakaMek.Core.Models.Units;
using Sanet.MakaMek.Core.Models.Units.Components.Internal.Actuators;
using Sanet.MakaMek.Core.Models.Units.Components.Weapons;
using Sanet.MakaMek.Core.Models.Units.Mechs;
using Sanet.MakaMek.Core.Models.Units.Pilots;
using Sanet.MakaMek.Core.Tests.Utils;
using Sanet.MakaMek.Core.Utils;
using Sanet.MakaMek.Map.Factories;
using Sanet.MakaMek.Map.Models;
using Sanet.MakaMek.Map.Models.MovementCosts;
using Sanet.MakaMek.Map.Models.Terrains;
using Shouldly;

namespace Sanet.MakaMek.Core.Tests.Models.Game.Mechanics.PhysicalAttack;

public class PhysicalAttackEligibilityTests
{
    private static readonly HexCoordinates AttackerHex = new(5, 5);
    private readonly PhysicalAttackEligibility _sut = new();
    private readonly IPlayer _attackingPlayer = CreatePlayer();
    private readonly IPlayer _defendingPlayer = CreatePlayer();
    private readonly BattleMap _map = CreateFlatMap();

    [Fact]
    public void Punch_TargetInTheForwardArc_BothArms()
    {
        // Arrange
        var (attacker, target) = CreatePair(AttackerHex.GetNeighbour(HexDirection.Top));

        // Act
        var arms = _sut.GetEligibleLimbs(attacker, target, PhysicalAttackType.Punch, _map);

        // Assert
        arms.ShouldBe([PartLocation.LeftArm, PartLocation.RightArm], ignoreOrder: true);
    }

    [Theory]
    [InlineData(HexDirection.BottomLeft, PartLocation.LeftArm)]
    [InlineData(HexDirection.BottomRight, PartLocation.RightArm)]
    public void Punch_TargetInASideArc_OnlyTheMatchingArm(HexDirection side, PartLocation arm)
    {
        // Arrange
        var (attacker, target) = CreatePair(AttackerHex.GetNeighbour(side));

        // Act
        var arms = _sut.GetEligibleLimbs(attacker, target, PhysicalAttackType.Punch, _map);

        // Assert
        arms.ShouldBe([arm]);
    }

    [Fact]
    public void Punch_TargetBehind_NoArms()
    {
        // Arrange
        var (attacker, target) = CreatePair(AttackerHex.GetNeighbour(HexDirection.Bottom));

        // Act
        var arms = _sut.GetEligibleLimbs(attacker, target, PhysicalAttackType.Punch, _map);

        // Assert
        arms.ShouldBeEmpty();
    }

    [Fact]
    public void Punch_ArcsFollowTheTorsoTwist()
    {
        // Arrange: the target is in the right side arc of the feet, so untwisted only the right arm
        // reaches it. Turning the torso one hexside right puts it in the forward arc.
        var (attacker, target) = CreatePair(AttackerHex.GetNeighbour(HexDirection.BottomRight));
        _sut.GetEligibleLimbs(attacker, target, PhysicalAttackType.Punch, _map).ShouldBe([PartLocation.RightArm]);
        attacker.RotateTorso(HexDirection.TopRight);

        // Act
        var arms = _sut.GetEligibleLimbs(attacker, target, PhysicalAttackType.Punch, _map);

        // Assert
        arms.ShouldBe([PartLocation.LeftArm, PartLocation.RightArm], ignoreOrder: true);
    }

    [Fact]
    public void Punch_ArmThatFiredAWeapon_CannotPunch()
    {
        // Arrange
        var (attacker, target) = CreatePair(AttackerHex.GetNeighbour(HexDirection.Top));
        FireWeaponIn(attacker, PartLocation.RightArm);

        // Act
        var arms = _sut.GetEligibleLimbs(attacker, target, PhysicalAttackType.Punch, _map);

        // Assert
        arms.ShouldBe([PartLocation.LeftArm]);
    }

    [Fact]
    public void Punch_ArmWithADestroyedShoulder_CannotPunch()
    {
        // Arrange
        var (attacker, target) = CreatePair(AttackerHex.GetNeighbour(HexDirection.Top));
        attacker.Parts[PartLocation.LeftArm].GetComponent<ShoulderActuator>()!.Hit();

        // Act
        var arms = _sut.GetEligibleLimbs(attacker, target, PhysicalAttackType.Punch, _map);

        // Assert
        arms.ShouldBe([PartLocation.RightArm]);
    }

    [Fact]
    public void GetLimbEligibility_PunchInASideArc_KeepsTheOutOfArcArmWithItsReason()
    {
        // Arrange
        var (attacker, target) = CreatePair(AttackerHex.GetNeighbour(HexDirection.BottomRight));

        // Act
        var limbs = _sut.GetLimbEligibility(attacker, target, PhysicalAttackType.Punch, _map);

        // Assert
        limbs.Count.ShouldBe(2);
        var leftArm = limbs.Single(limb => limb.Limb == PartLocation.LeftArm);
        leftArm.IsAvailable.ShouldBeFalse();
        leftArm.Restriction.ShouldBe(PhysicalAttackRestriction.TargetOutsideArc);
        var rightArm = limbs.Single(limb => limb.Limb == PartLocation.RightArm);
        rightArm.IsAvailable.ShouldBeTrue();
        rightArm.Restriction.ShouldBeNull();
    }

    [Fact]
    public void GetLimbEligibility_PunchWithAFiredArm_MarksOnlyThatArm()
    {
        // Arrange
        var (attacker, target) = CreatePair(AttackerHex.GetNeighbour(HexDirection.Top));
        FireWeaponIn(attacker, PartLocation.RightArm);

        // Act
        var limbs = _sut.GetLimbEligibility(attacker, target, PhysicalAttackType.Punch, _map);

        // Assert
        limbs.Single(limb => limb.Limb == PartLocation.LeftArm).IsAvailable.ShouldBeTrue();
        limbs.Single(limb => limb.Limb == PartLocation.RightArm).Restriction
            .ShouldBe(PhysicalAttackRestriction.ArmWeaponFired);
    }

    [Fact]
    public void GetLimbEligibility_KickOutsideTheFeetArc_MarksBothLegs()
    {
        // Arrange
        var (attacker, target) = CreatePair(AttackerHex.GetNeighbour(HexDirection.BottomRight));

        // Act
        var limbs = _sut.GetLimbEligibility(attacker, target, PhysicalAttackType.Kick, _map);

        // Assert
        limbs.Select(limb => limb.Limb).ShouldBe(
            [PartLocation.LeftLeg, PartLocation.RightLeg], ignoreOrder: true);
        limbs.ShouldAllBe(limb => limb.Restriction == PhysicalAttackRestriction.TargetOutsideArc);
    }

    [Fact]
    public void GetLimbEligibility_KickWithALegWeaponFired_MarksOnlyThatLeg()
    {
        // Arrange
        var (attacker, target) = CreatePair(AttackerHex.GetNeighbour(HexDirection.Top));
        FireWeaponIn(attacker, PartLocation.LeftLeg);

        // Act
        var limbs = _sut.GetLimbEligibility(attacker, target, PhysicalAttackType.Kick, _map);

        // Assert
        limbs.Single(limb => limb.Limb == PartLocation.LeftLeg).Restriction
            .ShouldBe(PhysicalAttackRestriction.LegWeaponFired);
        limbs.Single(limb => limb.Limb == PartLocation.RightLeg).IsAvailable.ShouldBeTrue();
    }

    [Fact]
    public void GetLimbEligibility_PushWithAnArmWeaponFired_MarksBothArms()
    {
        // Arrange
        var (attacker, target) = CreatePair(AttackerHex.GetNeighbour(HexDirection.Top));
        FireWeaponIn(attacker, PartLocation.LeftArm);

        // Act
        var limbs = _sut.GetLimbEligibility(attacker, target, PhysicalAttackType.Push, _map);

        // Assert
        limbs.Count.ShouldBe(2);
        limbs.ShouldAllBe(limb => limb.Restriction == PhysicalAttackRestriction.ArmWeaponFired);
    }

    [Theory]
    [InlineData(HexDirection.TopLeft)]
    [InlineData(HexDirection.Top)]
    [InlineData(HexDirection.TopRight)]
    public void Kick_TargetInOneOfTheThreeForwardHexes_BothLegs(HexDirection direction)
    {
        // Arrange
        var (attacker, target) = CreatePair(AttackerHex.GetNeighbour(direction));

        // Act
        var legs = _sut.GetEligibleLimbs(attacker, target, PhysicalAttackType.Kick, _map);

        // Assert
        legs.ShouldBe([PartLocation.LeftLeg, PartLocation.RightLeg], ignoreOrder: true);
    }

    [Fact]
    public void Kick_FollowsTheFeetNotTheTorso()
    {
        // Arrange: a twisted torso faces the target, the feet do not.
        var (attacker, target) = CreatePair(AttackerHex.GetNeighbour(HexDirection.BottomRight));
        attacker.RotateTorso(HexDirection.TopRight);

        // Act
        var legs = _sut.GetEligibleLimbs(attacker, target, PhysicalAttackType.Kick, _map);

        // Assert
        legs.ShouldBeEmpty();
    }

    [Fact]
    public void Kick_LegThatFiredAWeapon_CannotKickButTheOtherCan()
    {
        // Arrange
        var (attacker, target) = CreatePair(AttackerHex.GetNeighbour(HexDirection.Top));
        FireWeaponIn(attacker, PartLocation.RightLeg);

        // Act
        var legs = _sut.GetEligibleLimbs(attacker, target, PhysicalAttackType.Kick, _map);

        // Assert
        legs.ShouldBe([PartLocation.LeftLeg]);
    }

    [Fact]
    public void Kick_EitherHipDestroyed_NoKick()
    {
        // Arrange
        var (attacker, target) = CreatePair(AttackerHex.GetNeighbour(HexDirection.Top));
        attacker.Parts[PartLocation.LeftLeg].GetComponent<HipActuator>()!.Hit();

        // Act
        var legs = _sut.GetEligibleLimbs(attacker, target, PhysicalAttackType.Kick, _map);

        // Assert
        legs.ShouldBeEmpty();
    }

    [Theory]
    [InlineData(PhysicalAttackType.Punch)]
    [InlineData(PhysicalAttackType.Kick)]
    [InlineData(PhysicalAttackType.Push)]
    public void NoAttack_WhenAttackerHasAlreadyDeclared(PhysicalAttackType attackType)
    {
        // Arrange
        var (attacker, target) = CreatePair(AttackerHex.GetNeighbour(HexDirection.Top));
        attacker.DeclarePhysicalAttack(new PhysicalAttackDeclarationData
        {
            AttackType = PhysicalAttackType.Punch,
            AttackerLimbs = [PartLocation.LeftArm],
            TargetId = target.Id
        });

        // Act
        var limbs = _sut.GetEligibleLimbs(attacker, target, attackType, _map);
        var limbEligibility = _sut.GetLimbEligibility(attacker, target, attackType, _map);

        // Assert
        limbs.ShouldBeEmpty();
        limbEligibility.ShouldBeEmpty();
    }

    [Theory]
    [InlineData(PhysicalAttackType.Punch)]
    [InlineData(PhysicalAttackType.Kick)]
    [InlineData(PhysicalAttackType.Push)]
    public void NoAttack_WhenAttackerHasAlreadyDeclaredAMovementAttack(PhysicalAttackType attackType)
    {
        // Arrange - a Charger cannot also punch, kick or push this turn
        var (attacker, target) = CreatePair(AttackerHex.GetNeighbour(HexDirection.Top));
        attacker.DeclarePhysicalAttack(new PhysicalAttackDeclarationData
        {
            AttackType = PhysicalAttackType.Charge,
            AttackerLimbs = [],
            TargetId = target.Id
        });

        // Act
        var limbs = _sut.GetEligibleLimbs(attacker, target, attackType, _map);
        var hasAnyOption = _sut.HasAnyOption(attacker, [target], _map);

        // Assert
        limbs.ShouldBeEmpty();
        hasAnyOption.ShouldBeFalse();
    }

    [Theory]
    [InlineData(PhysicalAttackType.Punch)]
    [InlineData(PhysicalAttackType.Kick)]
    [InlineData(PhysicalAttackType.Push)]
    public void NoAttack_WhenAttackerHasSkippedItsPhysicalAttack(PhysicalAttackType attackType)
    {
        // Arrange - a unit that declared "no attack" has finished its declaration step this turn
        var (attacker, target) = CreatePair(AttackerHex.GetNeighbour(HexDirection.Top));
        attacker.SkipPhysicalAttack();

        // Act
        var limbs = _sut.GetEligibleLimbs(attacker, target, attackType, _map);
        var limbEligibility = _sut.GetLimbEligibility(attacker, target, attackType, _map);
        var hasAnyOption = _sut.HasAnyOption(attacker, [target], _map);

        // Assert
        limbs.ShouldBeEmpty();
        limbEligibility.ShouldBeEmpty();
        hasAnyOption.ShouldBeFalse();
    }

    [Fact]
    public void NoAttack_WhenAttackerIsShutDown()
    {
        // Arrange
        var (attacker, target) = CreatePair(AttackerHex.GetNeighbour(HexDirection.Top));
        attacker.Shutdown(new ShutdownData { Reason = ShutdownReason.Voluntary, Turn = 1 });

        // Act
        var limbs = _sut.GetEligibleLimbs(attacker, target, PhysicalAttackType.Punch, _map);

        // Assert
        limbs.ShouldBeEmpty();
    }

    [Fact]
    public void NoAttack_WhenAttackerIsProne()
    {
        // Arrange
        var (attacker, target) = CreatePair(AttackerHex.GetNeighbour(HexDirection.Top));
        attacker.SetProne();

        // Act
        var limbs = _sut.GetEligibleLimbs(attacker, target, PhysicalAttackType.Punch, _map);

        // Assert
        limbs.ShouldBeEmpty();
    }

    [Fact]
    public void NoAttack_AgainstAUnitOfTheSamePlayer()
    {
        // Arrange
        var (attacker, target) = CreatePair(AttackerHex.GetNeighbour(HexDirection.Top));
        target.Owner = _attackingPlayer;

        // Act
        var limbs = _sut.GetEligibleLimbs(attacker, target, PhysicalAttackType.Punch, _map);

        // Assert
        limbs.ShouldBeEmpty();
    }

    [Fact]
    public void NoAttack_AgainstATargetTwoHexesAway()
    {
        // Arrange
        var (attacker, target) = CreatePair(
            AttackerHex.GetNeighbour(HexDirection.Top).GetNeighbour(HexDirection.Top));

        // Act
        var limbs = _sut.GetEligibleLimbs(attacker, target, PhysicalAttackType.Punch, _map);

        // Assert
        limbs.ShouldBeEmpty();
    }

    [Fact]
    public void Push_TargetInTheFeetFrontHex_BothArms()
    {
        // Arrange
        var (attacker, target) = CreatePair(AttackerHex.GetNeighbour(HexDirection.Top));

        // Act
        var arms = _sut.GetEligibleLimbs(attacker, target, PhysicalAttackType.Push, _map);

        // Assert
        arms.ShouldBe([PartLocation.LeftArm, PartLocation.RightArm], ignoreOrder: true);
    }

    [Fact]
    public void Push_FollowsTheFeetNotTheTorsoTwist()
    {
        // Arrange: a twisted torso faces the target, the feet do not.
        var (attacker, target) = CreatePair(AttackerHex.GetNeighbour(HexDirection.TopRight));
        attacker.RotateTorso(HexDirection.TopRight);
        _sut.GetEligibleLimbs(attacker, target, PhysicalAttackType.Punch, _map).ShouldNotBeEmpty();

        // Act
        var arms = _sut.GetEligibleLimbs(attacker, target, PhysicalAttackType.Push, _map);

        // Assert
        arms.ShouldBeEmpty();
    }

    [Theory]
    [InlineData(0, true)]
    [InlineData(1, false)]
    [InlineData(-1, false)]
    public void Push_AttackerAndTargetMustStandAtTheSameElevation(int targetIsHigherBy, bool canPush)
    {
        // Arrange
        var targetHex = AttackerHex.GetNeighbour(HexDirection.Top);
        var (attacker, target) = CreatePair(targetHex);
        SetLevel(AttackerHex, 2);
        SetLevel(targetHex, 2 + targetIsHigherBy);

        // Act
        var arms = _sut.GetEligibleLimbs(attacker, target, PhysicalAttackType.Push, _map);

        // Assert
        (arms.Count > 0).ShouldBe(canPush);
    }

    [Fact]
    public void Push_BridgeDeckAtTheSameStandingLevel_IsAllowed()
    {
        // Arrange: the attacker is on a bridge deck at level 2, the target on the ground at level 2
        var targetHex = AttackerHex.GetNeighbour(HexDirection.Top);
        var attacker = CreateMech(_attackingPlayer, AttackerHex, HexDirection.Top, HexSurface.Bridge);
        var target = CreateMech(_defendingPlayer, targetHex, HexDirection.Bottom);
        var bridgeHex = new Hex(AttackerHex);
        bridgeHex.AddTerrain(new BridgeTerrain(2, 10));
        ((BattleMap)_map).AddHex(bridgeHex);
        SetLevel(targetHex, 2);

        // Act
        var arms = _sut.GetEligibleLimbs(attacker, target, PhysicalAttackType.Push, _map);

        // Assert
        arms.ShouldBe([PartLocation.LeftArm, PartLocation.RightArm], ignoreOrder: true);
    }

    [Fact]
    public void Push_ProneTarget_IsNotAllowed()
    {
        // Arrange
        var (attacker, target) = CreatePair(AttackerHex.GetNeighbour(HexDirection.Top));
        target.SetProne();

        // Act + Assert
        _sut.GetEligibleLimbs(attacker, target, PhysicalAttackType.Push, _map).ShouldBeEmpty();
        _sut.GetRestriction(attacker, target, PhysicalAttackType.Push, _map)
            .ShouldBe(PhysicalAttackRestriction.TargetNotStandingMech);
    }

    [Fact]
    public void Push_TargetPerformingACharge_IsNotAllowed()
    {
        // Arrange
        var (attacker, target) = CreatePair(AttackerHex.GetNeighbour(HexDirection.Top));
        DeclareCharge(target, attacker);

        // Act + Assert
        _sut.GetEligibleLimbs(attacker, target, PhysicalAttackType.Push, _map).ShouldBeEmpty();
        _sut.GetRestriction(attacker, target, PhysicalAttackType.Push, _map)
            .ShouldBe(PhysicalAttackRestriction.TargetPerformingDisplacementAttack);
    }

    /// <summary>
    /// A 'Mech making a DFA cannot be the target of any physical attack, but it may be the target
    /// of weapon attacks (Total Warfare p.149). The immunity is part of the shared intrinsic path,
    /// so declaration, enrollment, the UI and resolution all see it.
    /// </summary>
    [Theory]
    [InlineData(PhysicalAttackType.Punch)]
    [InlineData(PhysicalAttackType.Kick)]
    [InlineData(PhysicalAttackType.Push)]
    public void NoAttack_AgainstATargetPerformingDeathFromAbove(PhysicalAttackType attackType)
    {
        // Arrange
        var (attacker, target) = CreatePair(AttackerHex.GetNeighbour(HexDirection.Top));
        DeclareDfa(target, attacker);

        // Act
        var limbs = _sut.GetEligibleLimbs(attacker, target, attackType, _map);
        var limbEligibility = _sut.GetLimbEligibility(attacker, target, attackType, _map);

        // Assert
        limbs.ShouldBeEmpty();
        _sut.GetRestriction(attacker, target, attackType, _map)
            .ShouldBe(PhysicalAttackRestriction.TargetPerformingDeathFromAbove);
        limbEligibility.ShouldNotBeEmpty();
        limbEligibility.ShouldAllBe(limb =>
            limb.Restriction == PhysicalAttackRestriction.TargetPerformingDeathFromAbove);
        _sut.HasAnyOption(attacker, [target], _map).ShouldBeFalse();
    }

    /// <summary>
    /// A charging 'Mech is not immune to physical attacks: only another Charge or a DFA is barred
    /// (Total Warfare p.148-149). Punch and Kick stay legal when the reach rules permit them.
    /// </summary>
    [Theory]
    [InlineData(PhysicalAttackType.Punch)]
    [InlineData(PhysicalAttackType.Kick)]
    public void PunchAndKick_AgainstAChargingTarget_AreAllowed(PhysicalAttackType attackType)
    {
        // Arrange
        var (attacker, target) = CreatePair(AttackerHex.GetNeighbour(HexDirection.Top));
        DeclareCharge(target, attacker);

        // Act + Assert
        _sut.GetRestriction(attacker, target, attackType, _map).ShouldBeNull();
        _sut.GetEligibleLimbs(attacker, target, attackType, _map).ShouldNotBeEmpty();
    }

    /// <summary>
    /// An unconscious pilot cannot make a physical attack, exactly as it cannot charge or make a
    /// Death From Above. The eligibility policy owns this check for the whole phase.
    /// </summary>
    [Theory]
    [InlineData(PhysicalAttackType.Punch, PhysicalAttackRestriction.TargetOutOfReach)]
    [InlineData(PhysicalAttackType.Kick, PhysicalAttackRestriction.TargetOutOfReach)]
    [InlineData(PhysicalAttackType.Push, PhysicalAttackRestriction.NoTargetInFront)]
    public void NoAttack_WhenTheAttackerPilotIsUnconscious(PhysicalAttackType attackType,
        PhysicalAttackRestriction expectedRestriction)
    {
        // Arrange
        var (attacker, target) = CreatePair(AttackerHex.GetNeighbour(HexDirection.Top));
        var pilot = new MechWarrior("Test", "Pilot", gunnery: 4, piloting: 5);
        attacker.AssignPilot(pilot);
        pilot.KnockUnconscious(1);

        // Act + Assert
        _sut.GetEligibleLimbs(attacker, target, attackType, _map).ShouldBeEmpty();
        _sut.GetRestriction(attacker, target, attackType, _map).ShouldBe(expectedRestriction);
    }

    /// <summary>
    /// A pending DFA leaves the Mech airborne at its base level (<c>max(...) + 2</c>). Physical
    /// reach uses that level, so a target two levels above is out of reach for Punch and Kick and
    /// at a different elevation for Push (Total Warfare p.149-150).
    /// </summary>
    [Theory]
    [InlineData(PhysicalAttackType.Punch)]
    [InlineData(PhysicalAttackType.Kick)]
    public void Melee_AgainstAnAirborneTargetTwoLevelsAbove_IsOutOfReach(PhysicalAttackType attackType)
    {
        // Arrange
        var attacker = CreateMech(_attackingPlayer, AttackerHex, HexDirection.Top);
        var target = CreateMech(_defendingPlayer, AttackerHex.GetNeighbour(HexDirection.Top),
            HexDirection.Bottom, airborneLevel: 2);

        // Act + Assert
        _sut.GetEligibleLimbs(attacker, target, attackType, _map).ShouldBeEmpty();
        _sut.GetRestriction(attacker, target, attackType, _map)
            .ShouldBe(PhysicalAttackRestriction.LevelDifferenceOutOfRange);
    }

    [Fact]
    public void Push_AgainstAnAirborneTargetTwoLevelsAbove_ReportsElevationMismatch()
    {
        // Arrange
        var attacker = CreateMech(_attackingPlayer, AttackerHex, HexDirection.Top);
        var target = CreateMech(_defendingPlayer, AttackerHex.GetNeighbour(HexDirection.Top),
            HexDirection.Bottom, airborneLevel: 2);

        // Act + Assert
        _sut.GetEligibleLimbs(attacker, target, PhysicalAttackType.Push, _map).ShouldBeEmpty();
        _sut.GetRestriction(attacker, target, PhysicalAttackType.Push, _map)
            .ShouldBe(PhysicalAttackRestriction.ElevationMismatch);
    }

    /// <summary>
    /// The p.149 immunity is independent of the elevation: a DFA performer is immune even when
    /// terrain puts its airborne level within physical reach.
    /// </summary>
    [Fact]
    public void NoAttack_AgainstADfaPerformer_EvenWhenTheAirborneLevelIsInReach()
    {
        // Arrange: the attacker stands at level 2 next to a DFA performer airborne at level 2.
        var attacker = CreateMech(_attackingPlayer, AttackerHex, HexDirection.Top);
        SetLevel(AttackerHex, 2);
        var target = CreateMech(_defendingPlayer, AttackerHex.GetNeighbour(HexDirection.Top),
            HexDirection.Bottom, airborneLevel: 2);
        DeclareDfa(target, attacker);

        // Act + Assert
        _sut.GetEligibleLimbs(attacker, target, PhysicalAttackType.Punch, _map).ShouldBeEmpty();
        _sut.GetRestriction(attacker, target, PhysicalAttackType.Punch, _map)
            .ShouldBe(PhysicalAttackRestriction.TargetPerformingDeathFromAbove);
    }

    [Fact]
    public void Push_MissingArm_IsNotAllowed()
    {
        // Arrange
        var (attacker, target) = CreatePair(AttackerHex.GetNeighbour(HexDirection.Top));
        attacker.Parts[PartLocation.LeftArm].BlowOff();

        // Act + Assert
        _sut.GetEligibleLimbs(attacker, target, PhysicalAttackType.Push, _map).ShouldBeEmpty();
        _sut.GetRestriction(attacker, target, PhysicalAttackType.Push, _map)
            .ShouldBe(PhysicalAttackRestriction.ArmMissing);
    }

    [Fact]
    public void Push_ArmWeaponFired_IsNotAllowed()
    {
        // Arrange
        var (attacker, target) = CreatePair(AttackerHex.GetNeighbour(HexDirection.Top));
        FireWeaponIn(attacker, PartLocation.RightArm);

        // Act + Assert
        _sut.GetEligibleLimbs(attacker, target, PhysicalAttackType.Push, _map).ShouldBeEmpty();
        _sut.GetRestriction(attacker, target, PhysicalAttackType.Push, _map)
            .ShouldBe(PhysicalAttackRestriction.ArmWeaponFired);
    }

    [Fact]
    public void Push_DestroyedShoulder_IsStillAllowed()
    {
        // Arrange
        var (attacker, target) = CreatePair(AttackerHex.GetNeighbour(HexDirection.Top));
        attacker.Parts[PartLocation.LeftArm].GetComponent<ShoulderActuator>()!.Hit();

        // Act + Assert
        _sut.GetEligibleLimbs(attacker, target, PhysicalAttackType.Push, _map)
            .ShouldBe([PartLocation.LeftArm, PartLocation.RightArm], ignoreOrder: true);
        _sut.GetRestriction(attacker, target, PhysicalAttackType.Push, _map).ShouldBeNull();
    }

    [Fact]
    public void Push_ElevationMismatch_ReportsTheReason()
    {
        // Arrange
        var targetHex = AttackerHex.GetNeighbour(HexDirection.Top);
        var (attacker, target) = CreatePair(targetHex);
        SetLevel(AttackerHex, 2);
        SetLevel(targetHex, 3);

        // Act + Assert
        _sut.GetRestriction(attacker, target, PhysicalAttackType.Push, _map)
            .ShouldBe(PhysicalAttackRestriction.ElevationMismatch);
    }

    [Fact]
    public void Push_WithoutAUnitInTheFeetFrontHex_ReportsNoTargetInFront()
    {
        // Arrange: the target is in a side arc
        var (attacker, target) = CreatePair(AttackerHex.GetNeighbour(HexDirection.BottomRight));

        // Act + Assert
        _sut.GetRestriction(attacker, target, PhysicalAttackType.Push, _map)
            .ShouldBe(PhysicalAttackRestriction.NoTargetInFront);
    }

    [Fact]
    public void Push_AttackerThatIsNotAMech_ReportsNoTargetInFront()
    {
        // Arrange
        var target = CreateMech(_defendingPlayer, AttackerHex.GetNeighbour(HexDirection.Top), HexDirection.Bottom);

        // Act + Assert
        _sut.GetRestriction(Substitute.For<IUnit>(), target, PhysicalAttackType.Push, _map)
            .ShouldBe(PhysicalAttackRestriction.NoTargetInFront);
    }

    [Fact]
    public void Push_ProneAttacker_ReportsNoTargetInFront()
    {
        // Arrange
        var (attacker, target) = CreatePair(AttackerHex.GetNeighbour(HexDirection.Top));
        attacker.SetProne();

        // Act + Assert
        _sut.GetRestriction(attacker, target, PhysicalAttackType.Push, _map)
            .ShouldBe(PhysicalAttackRestriction.NoTargetInFront);
    }

    [Fact]
    public void Push_ShutDownAttacker_ReportsNoTargetInFront()
    {
        // Arrange
        var (attacker, target) = CreatePair(AttackerHex.GetNeighbour(HexDirection.Top));
        attacker.Shutdown(new ShutdownData { Reason = ShutdownReason.Voluntary, Turn = 1 });

        // Act + Assert
        _sut.GetRestriction(attacker, target, PhysicalAttackType.Push, _map)
            .ShouldBe(PhysicalAttackRestriction.NoTargetInFront);
    }

    [Fact]
    public void Push_UndeployedAttacker_ReportsNoTargetInFront()
    {
        // Arrange
        var (attacker, target) = CreatePair(AttackerHex.GetNeighbour(HexDirection.Top));
        attacker.RemoveFromBoard();

        // Act + Assert
        _sut.GetRestriction(attacker, target, PhysicalAttackType.Push, _map)
            .ShouldBe(PhysicalAttackRestriction.NoTargetInFront);
    }

    [Fact]
    public void Push_DestroyedTarget_ReportsNoTargetInFront()
    {
        // Arrange
        var (attacker, target) = CreatePair(AttackerHex.GetNeighbour(HexDirection.Top));
        Destroy(target);

        // Act + Assert
        _sut.GetEligibleLimbs(attacker, target, PhysicalAttackType.Push, _map).ShouldBeEmpty();
        _sut.GetRestriction(attacker, target, PhysicalAttackType.Push, _map)
            .ShouldBe(PhysicalAttackRestriction.NoTargetInFront);
    }

    [Fact]
    public void Push_TargetOnTheAttackerSide_ReportsNoTargetInFront()
    {
        // Arrange
        var (attacker, target) = CreatePair(AttackerHex.GetNeighbour(HexDirection.Top));
        target.Owner = _attackingPlayer;

        // Act + Assert
        _sut.GetEligibleLimbs(attacker, target, PhysicalAttackType.Push, _map).ShouldBeEmpty();
        _sut.GetRestriction(attacker, target, PhysicalAttackType.Push, _map)
            .ShouldBe(PhysicalAttackRestriction.NoTargetInFront);
    }

    [Fact]
    public void Push_UndeployedTarget_ReportsNoTargetInFront()
    {
        // Arrange
        var (attacker, target) = CreatePair(AttackerHex.GetNeighbour(HexDirection.Top));
        target.RemoveFromBoard();

        // Act + Assert
        _sut.GetEligibleLimbs(attacker, target, PhysicalAttackType.Push, _map).ShouldBeEmpty();
        _sut.GetRestriction(attacker, target, PhysicalAttackType.Push, _map)
            .ShouldBe(PhysicalAttackRestriction.NoTargetInFront);
    }

    [Fact]
    public void Push_TargetThatIsNotAMech_IsNotAllowed()
    {
        // Arrange
        var (attacker, _) = CreatePair(AttackerHex.GetNeighbour(HexDirection.Top));
        var target = Substitute.For<IUnit>();
        target.Position.Returns(new HexPosition(AttackerHex.GetNeighbour(HexDirection.Top), HexDirection.Bottom));
        target.Owner.Returns(_defendingPlayer);
        target.IsDestroyed.Returns(false);

        // Act + Assert
        _sut.GetEligibleLimbs(attacker, target, PhysicalAttackType.Push, _map).ShouldBeEmpty();
        _sut.GetRestriction(attacker, target, PhysicalAttackType.Push, _map)
            .ShouldBe(PhysicalAttackRestriction.TargetNotStandingMech);
    }

    [Theory]
    [InlineData(PhysicalAttackType.Punch)]
    [InlineData(PhysicalAttackType.Kick)]
    [InlineData(PhysicalAttackType.Push)]
    public void GetRestriction_ForAnAvailableAttack_ReportsNoReason(PhysicalAttackType attackType)
    {
        // Arrange
        var (attacker, target) = CreatePair(AttackerHex.GetNeighbour(HexDirection.Top));

        // Act + Assert
        _sut.GetRestriction(attacker, target, attackType, _map).ShouldBeNull();
        _sut.GetEligibleLimbs(attacker, target, attackType, _map).ShouldNotBeEmpty();
    }

    [Fact]
    public void Punch_TargetInTheRearArc_ReportsTargetOutsideArc()
    {
        // Arrange
        var (attacker, target) = CreatePair(AttackerHex.GetNeighbour(HexDirection.Bottom));

        // Act + Assert
        _sut.GetRestriction(attacker, target, PhysicalAttackType.Punch, _map)
            .ShouldBe(PhysicalAttackRestriction.TargetOutsideArc);
        _sut.GetEligibleLimbs(attacker, target, PhysicalAttackType.Punch, _map).ShouldBeEmpty();
    }

    [Fact]
    public void Kick_TargetInASideArc_ReportsTargetOutsideArc()
    {
        // Arrange
        var (attacker, target) = CreatePair(AttackerHex.GetNeighbour(HexDirection.BottomRight));

        // Act + Assert
        _sut.GetRestriction(attacker, target, PhysicalAttackType.Kick, _map)
            .ShouldBe(PhysicalAttackRestriction.TargetOutsideArc);
    }

    [Theory]
    [InlineData(PhysicalAttackType.Punch, 2)]
    [InlineData(PhysicalAttackType.Kick, 1)]
    public void GetRestriction_ForAnOutOfRangeLevelDifference_ReportsLevelDifferenceOutOfRange(
        PhysicalAttackType attackType, int targetIsHigherBy)
    {
        // Arrange
        var targetHex = AttackerHex.GetNeighbour(HexDirection.Top);
        var (attacker, target) = CreatePair(targetHex);
        SetLevel(AttackerHex, 2);
        SetLevel(targetHex, 2 + targetIsHigherBy);

        // Act + Assert
        _sut.GetRestriction(attacker, target, attackType, _map)
            .ShouldBe(PhysicalAttackRestriction.LevelDifferenceOutOfRange);
    }

    [Theory]
    [InlineData(PhysicalAttackType.Punch, 1)]
    [InlineData(PhysicalAttackType.Kick, 2)]
    public void GetRestriction_WhenOnlyTheProneStateBlocks_ReportsTargetProne(
        PhysicalAttackType attackType, int targetIsLowerBy)
    {
        // Arrange: the prone height shifts the difference, so the level would be allowed for a
        // standing target but not for this prone one.
        var targetHex = AttackerHex.GetNeighbour(HexDirection.Top);
        var (attacker, target) = CreatePair(targetHex);
        target.SetProne();
        SetLevel(AttackerHex, 2);
        SetLevel(targetHex, 2 - targetIsLowerBy);

        // Act + Assert
        _sut.GetRestriction(attacker, target, attackType, _map)
            .ShouldBe(PhysicalAttackRestriction.TargetProne);
        _sut.GetEligibleLimbs(attacker, target, attackType, _map).ShouldBeEmpty();
    }

    [Fact]
    public void Punch_TargetInASideArcWithADestroyedArm_ReportsArmDestroyed()
    {
        // Arrange: the left side arc permits only the left arm, which is destroyed.
        var (attacker, target) = CreatePair(AttackerHex.GetNeighbour(HexDirection.BottomLeft));
        DestroyPart(attacker, PartLocation.LeftArm);

        // Act + Assert
        _sut.GetRestriction(attacker, target, PhysicalAttackType.Punch, _map)
            .ShouldBe(PhysicalAttackRestriction.ArmDestroyed);
    }

    [Fact]
    public void Punch_TargetInASideArcWithADestroyedShoulder_ReportsShoulderActuatorDestroyed()
    {
        // Arrange
        var (attacker, target) = CreatePair(AttackerHex.GetNeighbour(HexDirection.BottomLeft));
        attacker.Parts[PartLocation.LeftArm].GetComponent<ShoulderActuator>()!.Hit();

        // Act + Assert
        _sut.GetRestriction(attacker, target, PhysicalAttackType.Punch, _map)
            .ShouldBe(PhysicalAttackRestriction.ShoulderActuatorDestroyed);
    }

    [Fact]
    public void Punch_WhenOneArmIsDamaged_HasNoRestrictionAndKeepsTheOtherArm()
    {
        // Arrange
        var (attacker, target) = CreatePair(AttackerHex.GetNeighbour(HexDirection.Top));
        attacker.Parts[PartLocation.LeftArm].GetComponent<ShoulderActuator>()!.Hit();

        // Act + Assert
        _sut.GetRestriction(attacker, target, PhysicalAttackType.Punch, _map).ShouldBeNull();
        _sut.GetEligibleLimbs(attacker, target, PhysicalAttackType.Punch, _map)
            .ShouldBe([PartLocation.RightArm]);
    }

    [Fact]
    public void Kick_WithADestroyedLeg_ReportsLegDestroyed()
    {
        // Arrange
        var (attacker, target) = CreatePair(AttackerHex.GetNeighbour(HexDirection.Top));
        DestroyPart(attacker, PartLocation.LeftLeg);

        // Act + Assert
        _sut.GetRestriction(attacker, target, PhysicalAttackType.Kick, _map)
            .ShouldBe(PhysicalAttackRestriction.LegDestroyed);
    }

    [Fact]
    public void Kick_WithADestroyedHip_ReportsHipActuatorDestroyed()
    {
        // Arrange
        var (attacker, target) = CreatePair(AttackerHex.GetNeighbour(HexDirection.Top));
        attacker.Parts[PartLocation.RightLeg].GetComponent<HipActuator>()!.Hit();

        // Act + Assert
        _sut.GetRestriction(attacker, target, PhysicalAttackType.Kick, _map)
            .ShouldBe(PhysicalAttackRestriction.HipActuatorDestroyed);
    }

    [Fact]
    public void Kick_WhenBothLegsFired_ReportsLegWeaponFired()
    {
        // Arrange
        var (attacker, target) = CreatePair(AttackerHex.GetNeighbour(HexDirection.Top));
        FireWeaponIn(attacker, PartLocation.LeftLeg);
        FireWeaponIn(attacker, PartLocation.RightLeg);

        // Act + Assert
        _sut.GetRestriction(attacker, target, PhysicalAttackType.Kick, _map)
            .ShouldBe(PhysicalAttackRestriction.LegWeaponFired);
    }

    [Fact]
    public void Kick_WhenOneLegFired_HasNoRestrictionAndKeepsTheOtherLeg()
    {
        // Arrange
        var (attacker, target) = CreatePair(AttackerHex.GetNeighbour(HexDirection.Top));
        FireWeaponIn(attacker, PartLocation.RightLeg);

        // Act + Assert
        _sut.GetRestriction(attacker, target, PhysicalAttackType.Kick, _map).ShouldBeNull();
        _sut.GetEligibleLimbs(attacker, target, PhysicalAttackType.Kick, _map)
            .ShouldBe([PartLocation.LeftLeg]);
    }

    [Fact]
    public void GetRestriction_ReportsTheFirstFailure()
    {
        // Arrange: the kick is outside the arc and both legs are destroyed and fired.
        var (attacker, target) = CreatePair(AttackerHex.GetNeighbour(HexDirection.BottomRight));
        DestroyPart(attacker, PartLocation.LeftLeg);
        FireWeaponIn(attacker, PartLocation.RightLeg);

        // Act + Assert
        _sut.GetRestriction(attacker, target, PhysicalAttackType.Kick, _map)
            .ShouldBe(PhysicalAttackRestriction.TargetOutsideArc);
    }

    [Fact]
    public void GetRestriction_ReportsWaterBeforeLimbFailures()
    {
        // Arrange: a submerged target from land cannot be kicked even if the legs are also damaged.
        var targetHex = AttackerHex.GetNeighbour(HexDirection.Top);
        var (attacker, target) = CreatePair(targetHex);
        DestroyPart(attacker, PartLocation.LeftLeg);
        SetWaterHex(targetHex, 0, 2);

        // Act + Assert
        _sut.GetRestriction(attacker, target, PhysicalAttackType.Kick, _map)
            .ShouldBe(PhysicalAttackRestriction.TargetSubmerged);
    }

    [Fact]
    public void GetRestriction_AgreesWithTheReachingLimbs()
    {
        // Arrange
        var (attacker, target) = CreatePair(AttackerHex.GetNeighbour(HexDirection.Top));

        // Act + Assert: a null restriction means the attack has at least one reaching limb.
        foreach (var attackType in PhysicalAttackDefinitions.Supported.Select(definition => definition.AttackType))
        {
            _sut.GetRestriction(attacker, target, attackType, _map).ShouldBeNull();
            _sut.GetEligibleLimbs(attacker, target, attackType, _map).ShouldNotBeEmpty();
        }
    }

    [Fact]
    public void GetDeclarationRestriction_ForAReservedPushTarget_ReportsTargetAlreadyDisplaced()
    {
        // Arrange
        var (attacker, target) = CreatePair(AttackerHex.GetNeighbour(HexDirection.Top));
        var reserver = CreateMech(_attackingPlayer, AttackerHex.GetNeighbour(HexDirection.Bottom), HexDirection.Top);
        DeclarePush(reserver, target);
        IUnit[] units = [attacker, target, reserver];

        // Act + Assert
        _sut.GetDeclarationRestriction(attacker, target, PhysicalAttackType.Push, _map, units)
            .ShouldBe(PhysicalAttackRestriction.TargetAlreadyDisplaced);
        _sut.GetRestriction(attacker, target, PhysicalAttackType.Push, _map).ShouldBeNull();
    }

    [Fact]
    public void GetDeclarationRestriction_ReportsAnIntrinsicRestrictionBeforeTheReservation()
    {
        // Arrange: the target is prone, so Push is invalid regardless of the reservation.
        var (attacker, target) = CreatePair(AttackerHex.GetNeighbour(HexDirection.Top));
        target.SetProne();
        var reserver = CreateMech(_attackingPlayer, AttackerHex.GetNeighbour(HexDirection.Bottom), HexDirection.Top);
        DeclarePush(reserver, target);
        IUnit[] units = [attacker, target, reserver];

        // Act + Assert
        _sut.GetDeclarationRestriction(attacker, target, PhysicalAttackType.Push, _map, units)
            .ShouldBe(PhysicalAttackRestriction.TargetNotStandingMech);
    }

    [Theory]
    [InlineData(PhysicalAttackType.Punch)]
    [InlineData(PhysicalAttackType.Kick)]
    public void GetDeclarationRestriction_PunchAndKickIgnoreTheReservation(PhysicalAttackType attackType)
    {
        // Arrange
        var (attacker, target) = CreatePair(AttackerHex.GetNeighbour(HexDirection.Top));
        var reserver = CreateMech(_attackingPlayer, AttackerHex.GetNeighbour(HexDirection.Bottom), HexDirection.Top);
        DeclarePush(reserver, target);
        IUnit[] units = [attacker, target, reserver];

        // Act + Assert
        _sut.GetDeclarationRestriction(attacker, target, attackType, _map, units).ShouldBeNull();
    }

    [Fact]
    public void CanResolve_DeclaredPushAgainstAReservedTarget_IsStillTrue()
    {
        // Arrange: declaring the Push reserves the target; resolution must not apply the budget.
        var (attacker, target) = CreatePair(AttackerHex.GetNeighbour(HexDirection.Top));
        DeclarePush(attacker, target);
        IUnit[] units = [attacker, target];
        PhysicalAttackDisplacementBudget.IsReserved(target.Id, units).ShouldBeTrue();

        // Act + Assert
        _sut.CanResolve(attacker, target, PhysicalAttackType.Push, PartLocation.LeftArm, _map).ShouldBeTrue();
        _sut.GetDeclarationRestriction(attacker, target, PhysicalAttackType.Push, _map, units)
            .ShouldBe(PhysicalAttackRestriction.TargetAlreadyDisplaced);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Push_WhenAHexIsMissingFromTheMap_ReportsNoTargetInFront(bool attackerHexOnMap)
    {
        // Arrange
        var (attacker, target) = CreatePair(AttackerHex.GetNeighbour(HexDirection.Top));
        var map = (BattleMap)new BattleMapFactory().CreateEmpty(10, 10);
        if (attackerHexOnMap) map.AddHex(new Hex(AttackerHex));

        // Act + Assert
        _sut.GetRestriction(attacker, target, PhysicalAttackType.Push, map)
            .ShouldBe(PhysicalAttackRestriction.NoTargetInFront);
    }

    [Fact]
    public void CanResolve_PushTargetThatMovedOutOfTheFrontHex_IsFalse()
    {
        // Arrange
        var (attacker, target) = CreatePair(AttackerHex.GetNeighbour(HexDirection.Top));
        attacker.DeclarePhysicalAttack(new PhysicalAttackDeclarationData
        {
            AttackType = PhysicalAttackType.Push,
            AttackerLimbs = [PartLocation.LeftArm, PartLocation.RightArm],
            TargetId = target.Id
        });
        target.Move(new MovementPath(
        [
            new PathSegment(target.Position!,
                new HexPosition(AttackerHex.GetNeighbour(HexDirection.TopRight), HexDirection.Bottom),
                [new TerrainMovementCost { TerrainId = MakaMekTerrains.Clear, Value = 1 }])
        ], MovementType.Walk), null);

        // Act + Assert
        _sut.CanResolve(attacker, target, PhysicalAttackType.Push, PartLocation.LeftArm, _map).ShouldBeFalse();
    }

    [Fact]
    public void SkiddingAttacker_CanStillAttack()
    {
        // Arrange
        var (attacker, target) = CreatePair(AttackerHex.GetNeighbour(HexDirection.Top));
        var position = attacker.Position!;
        attacker.Move(new MovementPath(
        [
            new PathSegment(position, position,
                [new TerrainMovementCost { TerrainId = MakaMekTerrains.Clear, Value = 1 }],
                Events: [new SegmentEvent(SegmentEventType.Skid)])
        ], MovementType.Walk), null);
        attacker.IsSkidding.ShouldBeTrue();

        // Act
        var limbs = _sut.GetEligibleLimbs(attacker, target, PhysicalAttackType.Punch, _map);

        // Assert
        limbs.ShouldNotBeEmpty();
    }

    [Theory]
    [InlineData(PhysicalAttackType.Punch, 0, true)]
    [InlineData(PhysicalAttackType.Punch, 1, true)]
    [InlineData(PhysicalAttackType.Punch, -1, false)]
    [InlineData(PhysicalAttackType.Punch, 2, false)]
    [InlineData(PhysicalAttackType.Kick, 0, true)]
    [InlineData(PhysicalAttackType.Kick, -1, true)]
    [InlineData(PhysicalAttackType.Kick, 1, false)]
    [InlineData(PhysicalAttackType.Kick, -2, false)]
    public void Elevation_StandingTarget(PhysicalAttackType attackType, int targetIsHigherBy, bool canAttack)
    {
        // Arrange
        var targetHex = AttackerHex.GetNeighbour(HexDirection.Top);
        var (attacker, target) = CreatePair(targetHex);
        SetLevel(AttackerHex, 2);
        SetLevel(targetHex, 2 + targetIsHigherBy);

        // Act
        var limbs = _sut.GetEligibleLimbs(attacker, target, attackType, _map);

        // Assert
        (limbs.Count > 0).ShouldBe(canAttack);
    }

    /// <summary>
    /// A prone Mech rises one level above its hex, so the table is shifted by one (issue #1504).
    /// </summary>
    [Theory]
    [InlineData(PhysicalAttackType.Punch, 1, false)]
    [InlineData(PhysicalAttackType.Punch, 0, true)]
    [InlineData(PhysicalAttackType.Punch, -1, false)]
    [InlineData(PhysicalAttackType.Punch, -2, false)]
    [InlineData(PhysicalAttackType.Kick, 1, false)]
    [InlineData(PhysicalAttackType.Kick, 0, false)]
    [InlineData(PhysicalAttackType.Kick, -1, true)]
    [InlineData(PhysicalAttackType.Kick, -2, false)]
    public void Elevation_ProneTarget(PhysicalAttackType attackType, int targetIsHigherBy, bool canAttack)
    {
        // Arrange
        var targetHex = AttackerHex.GetNeighbour(HexDirection.Top);
        var (attacker, target) = CreatePair(targetHex);
        target.SetProne();
        SetLevel(AttackerHex, 2);
        SetLevel(targetHex, 2 + targetIsHigherBy);

        // Act
        var limbs = _sut.GetEligibleLimbs(attacker, target, attackType, _map);

        // Assert
        (limbs.Count > 0).ShouldBe(canAttack);
    }

    /// <summary>
    /// Water lowers the target's standing level by its depth (TW p.109): a Mech standing in
    /// Depth 1 water stands one level below its hex, so from land only a kick reaches it.
    /// The attacker is on land at level 0; no water rules apply to it (issue #1600).
    /// </summary>
    [Theory]
    [InlineData(0, 0, PhysicalAttackType.Punch, true)]
    [InlineData(0, 0, PhysicalAttackType.Kick, true)]
    [InlineData(1, 0, PhysicalAttackType.Punch, false)]
    [InlineData(1, 0, PhysicalAttackType.Kick, true)]
    [InlineData(1, 1, PhysicalAttackType.Punch, true)]
    [InlineData(1, 1, PhysicalAttackType.Kick, true)]
    public void Elevation_WaterLowersTheTargetStandingLevel(
        int targetWaterDepth, int targetLevelHigher, PhysicalAttackType attackType, bool canAttack)
    {
        // Arrange
        var targetHex = AttackerHex.GetNeighbour(HexDirection.Top);
        var (attacker, target) = CreatePair(targetHex);
        SetWaterHex(targetHex, targetLevelHigher, targetWaterDepth);

        // Act
        var limbs = _sut.GetEligibleLimbs(attacker, target, attackType, _map);

        // Assert
        (limbs.Count > 0).ShouldBe(canAttack);
    }

    /// <summary>
    /// An attacker standing in water stands at the bottom of its hex (TW p.109): Depth 1 lowers
    /// it one level (torso and arms still above the surface), Depth 2+ two levels (fully
    /// submerged). No attack-type restriction applies against surface targets — the
    /// Different-Levels table decides (issue #1600).
    /// </summary>
    [Theory]
    [InlineData(1, 0, PhysicalAttackType.Punch, true)]  // attacker at -1 vs target at 0: +1 → punch
    [InlineData(1, 0, PhysicalAttackType.Kick, false)]
    [InlineData(2, 0, PhysicalAttackType.Punch, false)] // attacker at -2 vs target at 0: +2 → nothing
    [InlineData(2, 0, PhysicalAttackType.Kick, false)]
    [InlineData(2, 1, PhysicalAttackType.Punch, true)]  // attacker at -2 vs target at -1: +1 → punch
    [InlineData(2, 1, PhysicalAttackType.Kick, false)]
    [InlineData(1, 1, PhysicalAttackType.Punch, true)]  // attacker at -1 vs target at -1: 0 → both
    [InlineData(1, 1, PhysicalAttackType.Kick, true)]
    public void Elevation_UsesTheAttackerEffectiveStandingLevelInWater(
        int attackerWaterDepth, int targetLevelLowerBy, PhysicalAttackType attackType, bool canAttack)
    {
        // Arrange: the attacker stands at the bottom of its water hex, the target on land
        var targetHex = AttackerHex.GetNeighbour(HexDirection.Top);
        var (attacker, target) = CreatePair(targetHex);
        SetWaterHex(AttackerHex, 0, attackerWaterDepth);
        SetLevel(targetHex, -targetLevelLowerBy);

        // Act
        var limbs = _sut.GetEligibleLimbs(attacker, target, attackType, _map);

        // Assert
        (limbs.Count > 0).ShouldBe(canAttack);
    }

    /// <summary>
    /// A kick is the only attack that occurs entirely underwater from Depth 1 water (TW p.151).
    /// </summary>
    [Fact]
    public void Water_AttackerInDepth1AgainstSubmergedTarget_KickOnly()
    {
        // Arrange: the target stands in Depth 2 water, so it is fully submerged
        var targetHex = AttackerHex.GetNeighbour(HexDirection.Top);
        var (attacker, target) = CreatePair(targetHex);
        SetWaterHex(AttackerHex, 0, 1);
        SetWaterHex(targetHex, 0, 2);

        // Act + Assert
        _sut.GetEligibleLimbs(attacker, target, PhysicalAttackType.Punch, _map).ShouldBeEmpty();
        _sut.GetEligibleLimbs(attacker, target, PhysicalAttackType.Kick, _map)
            .ShouldBe([PartLocation.LeftLeg, PartLocation.RightLeg], ignoreOrder: true);
    }

    [Fact]
    public void Water_PushAgainstASubmergedTargetFromDepth1_IsNotAllowed()
    {
        // Arrange: the same effective level, but the attacker is only half-submerged
        var targetHex = AttackerHex.GetNeighbour(HexDirection.Top);
        var (attacker, target) = CreatePair(targetHex);
        SetWaterHex(AttackerHex, 0, 1);
        SetWaterHex(targetHex, 1, 2);

        // Act + Assert
        _sut.GetEligibleLimbs(attacker, target, PhysicalAttackType.Push, _map).ShouldBeEmpty();
        _sut.GetRestriction(attacker, target, PhysicalAttackType.Push, _map)
            .ShouldBe(PhysicalAttackRestriction.TargetSubmerged);
    }

    [Theory]
    [InlineData(PhysicalAttackType.Punch)]
    [InlineData(PhysicalAttackType.Kick)]
    public void Water_SubmergedTarget_CannotBeAttackedFromLand(PhysicalAttackType attackType)
    {
        // Arrange: the target stands in Depth 2 water, so it is fully submerged
        var targetHex = AttackerHex.GetNeighbour(HexDirection.Top);
        var (attacker, target) = CreatePair(targetHex);
        SetWaterHex(targetHex, 0, 2);

        // Act
        var limbs = _sut.GetEligibleLimbs(attacker, target, attackType, _map);

        // Assert
        limbs.ShouldBeEmpty();
        _sut.HasAnyOption(attacker, [target], _map).ShouldBeFalse();
    }

    /// <summary>
    /// A prone Mech in Depth 1 water is fully submerged (its height of 1 equals the depth).
    /// </summary>
    [Theory]
    [InlineData(PhysicalAttackType.Punch)]
    [InlineData(PhysicalAttackType.Kick)]
    public void Water_ProneTargetSubmergedInDepth1_CannotBeAttackedFromLand(PhysicalAttackType attackType)
    {
        // Arrange
        var targetHex = AttackerHex.GetNeighbour(HexDirection.Top);
        var (attacker, target) = CreatePair(targetHex);
        target.SetProne();
        SetWaterHex(targetHex, 0, 1);

        // Act
        var limbs = _sut.GetEligibleLimbs(attacker, target, attackType, _map);

        // Assert
        limbs.ShouldBeEmpty();
        _sut.HasAnyOption(attacker, [target], _map).ShouldBeFalse();
    }

    /// <summary>
    /// Depth 1 water does not restrict the attacker: any physical attack against a surface target
    /// is allowed (TW p.151). The lowered standing level only shifts the elevation difference.
    /// </summary>
    [Fact]
    public void Water_AttackerInDepth1AgainstLandTarget_PunchOnly()
    {
        // Arrange: the attacker stands one level lower than its hex, so the target is effectively
        // one level higher: a punch reaches it, a kick does not
        var targetHex = AttackerHex.GetNeighbour(HexDirection.Top);
        var (attacker, target) = CreatePair(targetHex);
        SetWaterHex(AttackerHex, 0, 1);

        // Act + Assert
        _sut.GetEligibleLimbs(attacker, target, PhysicalAttackType.Punch, _map)
            .ShouldBe([PartLocation.LeftArm, PartLocation.RightArm], ignoreOrder: true);
        _sut.GetEligibleLimbs(attacker, target, PhysicalAttackType.Kick, _map).ShouldBeEmpty();
    }

    [Fact]
    public void Water_BothStandingInDepth1_AnyAttack()
    {
        // Arrange: both units stand one level lower, so the difference stays 0
        var targetHex = AttackerHex.GetNeighbour(HexDirection.Top);
        var (attacker, target) = CreatePair(targetHex);
        SetWaterHex(AttackerHex, 0, 1);
        SetWaterHex(targetHex, 0, 1);

        // Act + Assert
        _sut.GetEligibleLimbs(attacker, target, PhysicalAttackType.Punch, _map)
            .ShouldBe([PartLocation.LeftArm, PartLocation.RightArm], ignoreOrder: true);
        _sut.GetEligibleLimbs(attacker, target, PhysicalAttackType.Kick, _map)
            .ShouldBe([PartLocation.LeftLeg, PartLocation.RightLeg], ignoreOrder: true);
    }

    /// <summary>
    /// In Depth 2+ water the whole Mech is underwater, so no target-side water restriction applies:
    /// the Different-Levels table decides (TW p.151).
    /// </summary>
    [Fact]
    public void Water_SubmergedAttackerAgainstLandTargetOneLevelLower_PunchAllowed()
    {
        // Arrange: the attacker stands at -2, the target on land one hex level lower, so the
        // effective difference is +1
        var targetHex = AttackerHex.GetNeighbour(HexDirection.Top);
        var (attacker, target) = CreatePair(targetHex);
        SetWaterHex(AttackerHex, 0, 2);
        SetLevel(targetHex, -1);

        // Act + Assert
        _sut.GetEligibleLimbs(attacker, target, PhysicalAttackType.Punch, _map)
            .ShouldBe([PartLocation.LeftArm, PartLocation.RightArm], ignoreOrder: true);
        _sut.GetEligibleLimbs(attacker, target, PhysicalAttackType.Kick, _map).ShouldBeEmpty();
    }

    [Fact]
    public void Water_SubmergedAttackerAgainstStandingDepth1Target_PunchAllowed()
    {
        // Arrange: the attacker stands at -2, the target (not submerged) at -1
        var targetHex = AttackerHex.GetNeighbour(HexDirection.Top);
        var (attacker, target) = CreatePair(targetHex);
        SetWaterHex(AttackerHex, 0, 2);
        SetWaterHex(targetHex, 0, 1);

        // Act + Assert
        _sut.GetEligibleLimbs(attacker, target, PhysicalAttackType.Punch, _map)
            .ShouldBe([PartLocation.LeftArm, PartLocation.RightArm], ignoreOrder: true);
        _sut.GetEligibleLimbs(attacker, target, PhysicalAttackType.Kick, _map).ShouldBeEmpty();
    }

    [Fact]
    public void Water_BothSubmergedInDepth2_AnyAttack()
    {
        // Arrange
        var targetHex = AttackerHex.GetNeighbour(HexDirection.Top);
        var (attacker, target) = CreatePair(targetHex);
        SetWaterHex(AttackerHex, 0, 2);
        SetWaterHex(targetHex, 0, 2);

        // Act + Assert
        _sut.GetEligibleLimbs(attacker, target, PhysicalAttackType.Punch, _map)
            .ShouldBe([PartLocation.LeftArm, PartLocation.RightArm], ignoreOrder: true);
        _sut.GetEligibleLimbs(attacker, target, PhysicalAttackType.Kick, _map)
            .ShouldBe([PartLocation.LeftLeg, PartLocation.RightLeg], ignoreOrder: true);
    }

    /// <summary>
    /// A Mech on a bridge over water is not submerged and stands at the bridge level (issue #1600).
    /// </summary>
    [Fact]
    public void Water_TargetOnABridgeOverDeepWater_NotSubmerged_BridgeLevel()
    {
        // Arrange: the bridge deck stands at level 2 over a Depth 2 water hex of level 0
        var targetHex = AttackerHex.GetNeighbour(HexDirection.Top);
        var attacker = CreateMech(_attackingPlayer, AttackerHex, HexDirection.Top);
        var target = CreateMech(_defendingPlayer, targetHex, HexDirection.Bottom, HexSurface.Bridge);
        var bridgeHex = new Hex(targetHex);
        bridgeHex.AddTerrain(new WaterTerrain(-2));
        bridgeHex.AddTerrain(new BridgeTerrain(2, 10));
        ((BattleMap)_map).AddHex(bridgeHex);
        SetLevel(AttackerHex, 2);

        // Act + Assert
        _sut.GetEligibleLimbs(attacker, target, PhysicalAttackType.Punch, _map)
            .ShouldBe([PartLocation.LeftArm, PartLocation.RightArm], ignoreOrder: true);
        _sut.GetEligibleLimbs(attacker, target, PhysicalAttackType.Kick, _map)
            .ShouldBe([PartLocation.LeftLeg, PartLocation.RightLeg], ignoreOrder: true);
    }


    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void NoAttack_WhenAHexIsMissingFromTheMap(bool attackerHexOnMap)
    {
        // Arrange
        var (attacker, target) = CreatePair(AttackerHex.GetNeighbour(HexDirection.Top));
        var map = (BattleMap)new BattleMapFactory().CreateEmpty(10, 10);
        if (attackerHexOnMap) map.AddHex(new Hex(AttackerHex));

        // Act
        var limbs = _sut.GetEligibleLimbs(attacker, target, PhysicalAttackType.Punch, map);

        // Assert
        limbs.ShouldBeEmpty();
    }

    [Fact]
    public void HasAnyOption_TrueWhenAnyUnitCanBeAttacked()
    {
        // Arrange
        var (attacker, adjacent) = CreatePair(AttackerHex.GetNeighbour(HexDirection.Top));
        var farAway = CreateMech(_defendingPlayer, new HexCoordinates(1, 1), HexDirection.Top);

        // Act + Assert
        _sut.HasAnyOption(attacker, [farAway, adjacent], _map).ShouldBeTrue();
        _sut.HasAnyOption(attacker, [farAway], _map).ShouldBeFalse();
    }

    [Fact]
    public void CanResolve_DeclaredAttackThatStillReaches_IsTrue()
    {
        // Arrange
        var (attacker, target) = CreatePair(AttackerHex.GetNeighbour(HexDirection.Top));
        DeclarePunch(attacker, target);

        // Act + Assert
        _sut.CanResolve(attacker, target, PhysicalAttackType.Punch, PartLocation.LeftArm, _map).ShouldBeTrue();
    }

    [Fact]
    public void CanResolve_LimbThatDoesNotReach_IsFalse()
    {
        // Arrange: a target in the right side arc can only be punched with the right arm
        var (attacker, target) = CreatePair(AttackerHex.GetNeighbour(HexDirection.BottomRight));
        DeclarePunch(attacker, target);

        // Act + Assert
        _sut.CanResolve(attacker, target, PhysicalAttackType.Punch, PartLocation.LeftArm, _map).ShouldBeFalse();
        _sut.CanResolve(attacker, target, PhysicalAttackType.Punch, PartLocation.RightArm, _map).ShouldBeTrue();
    }

    [Fact]
    public void CanResolve_AttackerThatBecameProne_IsFalse()
    {
        // Arrange
        var (attacker, target) = CreatePair(AttackerHex.GetNeighbour(HexDirection.Top));
        DeclarePunch(attacker, target);
        attacker.SetProne();

        // Act + Assert
        _sut.CanResolve(attacker, target, PhysicalAttackType.Punch, PartLocation.LeftArm, _map).ShouldBeFalse();
    }

    [Fact]
    public void CanResolve_TargetNoLongerAdjacent_IsFalse()
    {
        // Arrange
        var (attacker, target) = CreatePair(new HexCoordinates(5, 3));
        DeclarePunch(attacker, target);

        // Act + Assert
        _sut.CanResolve(attacker, target, PhysicalAttackType.Punch, PartLocation.LeftArm, _map).ShouldBeFalse();
    }

    [Theory]
    [InlineData(PhysicalAttackType.Punch, PartLocation.LeftArm)]
    [InlineData(PhysicalAttackType.Kick, PartLocation.LeftLeg)]
    public void CanResolve_DeclaredAttackAgainstATargetThatDeclaresDfa_IsFalse(
        PhysicalAttackType attackType, PartLocation limb)
    {
        // Arrange: the attack was declared while the target was still a legal target.
        var (attacker, target) = CreatePair(AttackerHex.GetNeighbour(HexDirection.Top));
        attacker.DeclarePhysicalAttack(new PhysicalAttackDeclarationData
        {
            AttackType = attackType,
            AttackerLimbs = [limb],
            TargetId = target.Id
        });
        DeclareDfa(target, attacker);

        // Act + Assert: the declaration must not resolve against a pending DFA performer.
        _sut.CanResolve(attacker, target, attackType, limb, _map).ShouldBeFalse();
    }

    [Fact]
    public void CanResolve_DeclaredPushAgainstATargetThatDeclaresDfa_IsFalse()
    {
        // Arrange
        var (attacker, target) = CreatePair(AttackerHex.GetNeighbour(HexDirection.Top));
        DeclarePush(attacker, target);
        DeclareDfa(target, attacker);

        // Act + Assert
        _sut.CanResolve(attacker, target, PhysicalAttackType.Push, PartLocation.LeftArm, _map).ShouldBeFalse();
    }

    [Fact]
    public void CanResolve_TargetBecomesSubmerged_IsFalse()
    {
        // Arrange
        var targetHex = AttackerHex.GetNeighbour(HexDirection.Top);
        var (attacker, target) = CreatePair(targetHex);
        DeclarePunch(attacker, target);

        // the target's hex floods with deep water, so it becomes fully submerged
        SetWaterHex(targetHex, 0, 2);

        // Act + Assert
        _sut.CanResolve(attacker, target, PhysicalAttackType.Punch, PartLocation.LeftArm, _map).ShouldBeFalse();
    }

    [Fact]
    public void CanResolve_TargetBecomesProneInDepth1Water_IsFalse()
    {
        // Arrange: prone in Depth 1 water the target is fully submerged
        var targetHex = AttackerHex.GetNeighbour(HexDirection.Top);
        var (attacker, target) = CreatePair(targetHex);
        DeclarePunch(attacker, target);
        target.SetProne();
        SetWaterHex(targetHex, 0, 1);

        // Act + Assert
        _sut.CanResolve(attacker, target, PhysicalAttackType.Punch, PartLocation.LeftArm, _map).ShouldBeFalse();
    }

    [Fact]
    public void CanResolve_TargetStandsInShallowDepth1WaterNotSubmerged_KickStillTrue()
    {
        // Arrange
        var targetHex = AttackerHex.GetNeighbour(HexDirection.Top);
        var (attacker, target) = CreatePair(targetHex);
        attacker.DeclarePhysicalAttack(new PhysicalAttackDeclarationData
        {
            AttackType = PhysicalAttackType.Kick,
            AttackerLimbs = [PartLocation.RightLeg],
            TargetId = target.Id
        });

        // the target stands in Depth 1 water: one level lower, the kick still reaches it
        SetWaterHex(targetHex, 0, 1);

        // Act + Assert
        _sut.CanResolve(attacker, target, PhysicalAttackType.Kick, PartLocation.RightLeg, _map).ShouldBeTrue();
    }

    [Theory]
    [InlineData(PhysicalAttackType.Charge)]
    [InlineData(PhysicalAttackType.DFA)]
    public void GetRestriction_ForAnAttackTypeThisPolicyDoesNotImplement_ReportsTargetOutOfReach(
        PhysicalAttackType attackType)
    {
        // Arrange: Charge and DFA are displacement attacks handled outside this policy, so they
        // must never produce a reaching limb here (the UI only iterates the supported definitions).
        var (attacker, target) = CreatePair(AttackerHex.GetNeighbour(HexDirection.Top));

        // Act + Assert
        _sut.GetEligibleLimbs(attacker, target, attackType, _map).ShouldBeEmpty();
        _sut.GetRestriction(attacker, target, attackType, _map)
            .ShouldBe(PhysicalAttackRestriction.TargetOutOfReach);
    }

    private static void DeclarePunch(Mech attacker, Mech target) =>
        attacker.DeclarePhysicalAttack(new PhysicalAttackDeclarationData
        {
            AttackType = PhysicalAttackType.Punch,
            AttackerLimbs = [PartLocation.LeftArm],
            TargetId = target.Id
        });

    private static void DeclareDfa(Mech attacker, Mech target) =>
        attacker.DeclarePhysicalAttack(new PhysicalAttackDeclarationData
        {
            AttackType = PhysicalAttackType.DFA,
            AttackerLimbs = [],
            TargetId = target.Id
        });

    private static void DeclareCharge(Mech attacker, Mech target) =>
        attacker.DeclarePhysicalAttack(new PhysicalAttackDeclarationData
        {
            AttackType = PhysicalAttackType.Charge,
            AttackerLimbs = [],
            TargetId = target.Id
        });

    private (Mech Attacker, Mech Target) CreatePair(HexCoordinates targetHex) =>
        (CreateMech(_attackingPlayer, AttackerHex, HexDirection.Top),
            CreateMech(_defendingPlayer, targetHex, HexDirection.Bottom));

    private static Mech CreateMech(IPlayer owner, HexCoordinates hex, HexDirection facing, HexSurface surface = HexSurface.Ground,
        int? airborneLevel = null)
    {
        PartLocation[] limbs = [PartLocation.LeftArm, PartLocation.RightArm, PartLocation.LeftLeg, PartLocation.RightLeg];
        var lasers = limbs.Select(limb => new ComponentData
        {
            Type = MakaMekComponent.MediumLaser,
            Assignments = [new LocationSlotAssignment(limb, 4, 1)]
        }).ToList();
        var mech = new MechFactory(
                new TotalWarfareRulesProvider(),
                new ClassicBattletechComponentProvider(),
                Substitute.For<ILocalizationService>())
            .Create(MechFactoryTests.CreateDummyMechData(lasers));
        mech.Owner = owner;
        mech.AssignPilot(new MechWarrior("Test", "Pilot", gunnery: 4, piloting: 5));
        mech.Deploy(new HexPosition(hex, facing, surface, airborneLevel), null);
        return mech;
    }

    private void SetLevel(HexCoordinates coordinates, int level)
    {
        var hex = new Hex(coordinates, level);
        hex.AddTerrain(new ClearTerrain());
        ((BattleMap)_map).AddHex(hex);
    }

    private void SetWaterHex(HexCoordinates coordinates, int level, int depth)
    {
        var hex = new Hex(coordinates, level);
        hex.AddTerrain(new WaterTerrain(-depth));
        ((BattleMap)_map).AddHex(hex);
    }

    private static BattleMap CreateFlatMap()
    {
        var map = (BattleMap)new BattleMapFactory().CreateEmpty(10, 10);
        for (var q = 1; q <= 10; q++)
        for (var r = 1; r <= 10; r++)
        {
            var hex = new Hex(new HexCoordinates(q, r));
            hex.AddTerrain(new ClearTerrain());
            map.AddHex(hex);
        }
        return map;
    }

    private static void FireWeaponIn(Mech mech, PartLocation location) =>
        mech.Parts[location].GetComponents<Weapon>().First().MarkAsFired();

    private static void DestroyPart(Mech mech, PartLocation location)
    {
        var part = mech.Parts[location];
        part.ApplyDamage(part.MaxArmor + part.MaxStructure, HitDirection.Front);
        part.IsDestroyed.ShouldBeTrue();
    }

    private static void DeclarePush(Mech attacker, Mech target) =>
        attacker.DeclarePhysicalAttack(new PhysicalAttackDeclarationData
        {
            AttackType = PhysicalAttackType.Push,
            AttackerLimbs = [PartLocation.LeftArm, PartLocation.RightArm],
            TargetId = target.Id
        });

    private static void Destroy(IUnit unit)
    {
        var centerTorso = unit.Parts[PartLocation.CenterTorso];
        centerTorso.ApplyDamage(centerTorso.CurrentArmor + centerTorso.CurrentStructure + 10, HitDirection.Front);
        unit.UpdateDestroyedStatus();
    }

    private static IPlayer CreatePlayer()
    {
        var player = Substitute.For<IPlayer>();
        player.Id.Returns(Guid.NewGuid());
        return player;
    }
}
