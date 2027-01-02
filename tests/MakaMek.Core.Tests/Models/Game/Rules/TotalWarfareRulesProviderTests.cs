using NSubstitute;
using Sanet.MakaMek.Core.Data.Game.Mechanics;
using Sanet.MakaMek.Core.Data.Game.Mechanics.PhysicalAttacks;
using Sanet.MakaMek.Core.Data.Units.Components;
using Sanet.MakaMek.Core.Models.Game;
using Sanet.MakaMek.Core.Models.Game.Rules;
using Sanet.MakaMek.Core.Models.Units;
using Sanet.MakaMek.Core.Models.Units.Components.Weapons;
using Sanet.MakaMek.Map.Models;
using Sanet.MakaMek.Map.Models.Terrains;
using Shouldly;

namespace Sanet.MakaMek.Core.Tests.Models.Game.Rules;

public class TotalWarfareRulesProviderTests
{
    private readonly TotalWarfareRulesProvider _sut = new();

    [Theory]
    [InlineData(20, 3, 6, 5, 5, 3, 3, 4, 4)]
    [InlineData(25, 3, 8, 6, 6, 4, 4, 6, 6)]
    [InlineData(30, 3, 10, 7, 7, 5, 5, 7, 7)]
    [InlineData(35, 3, 11, 8, 8, 6, 6, 8, 8)]
    [InlineData(40, 3, 12, 10, 10, 6, 6, 10, 10)]
    [InlineData(45, 3, 14, 11, 11, 7, 7, 11, 11)]
    [InlineData(50, 3, 16, 12, 12, 8, 8, 12, 12)]
    [InlineData(55, 3, 18, 13, 13, 9, 9, 13, 13)]
    [InlineData(60, 3, 20, 14, 14, 10, 10, 14, 14)]
    [InlineData(65, 3, 21, 15, 15, 10, 10, 15, 15)]
    [InlineData(70, 3, 22, 15, 15, 11, 11, 15, 15)]
    [InlineData(75, 3, 23, 16, 16, 12, 12, 16, 16)]
    [InlineData(80, 3, 25, 17, 17, 13, 13, 17, 17)]
    [InlineData(85, 3, 27, 18, 18, 14, 14, 18, 18)]
    [InlineData(90, 3, 29, 19, 19, 15, 15, 19, 19)]
    [InlineData(95, 3, 30, 20, 20, 16, 16, 20, 20)]
    [InlineData(100, 3, 31, 21, 21, 17, 17, 21, 21)]
    public void GetStructureValues_ValidTonnage_ShouldReturnExpectedValues(int tonnage, int head, int centerTorso,
        int leftTorso, int rightTorso, int leftArm, int rightArm, int leftLeg, int rightLeg)
    {
        // Act
        var result = _sut.GetStructureValues(tonnage);

        // Assert
        result[PartLocation.Head].ShouldBe(head);
        result[PartLocation.CenterTorso].ShouldBe(centerTorso);
        result[PartLocation.LeftTorso].ShouldBe(leftTorso);
        result[PartLocation.RightTorso].ShouldBe(rightTorso);
        result[PartLocation.LeftArm].ShouldBe(leftArm);
        result[PartLocation.RightArm].ShouldBe(rightArm);
        result[PartLocation.LeftLeg].ShouldBe(leftLeg);
        result[PartLocation.RightLeg].ShouldBe(rightLeg);
    }

    [Theory]
    [InlineData(0, 2)]
    [InlineData(1, 4)]
    [InlineData(2, 6)]
    [InlineData(3, 10)]
    [InlineData(4, 12)]
    public void GetMascFailureThreshold_ShouldReturnExpectedThreshold(int tier, int expectedThreshold)
    {
        _sut.GetMascFailureThreshold(tier).ShouldBe(expectedThreshold);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(-10)]
    public void GetMascFailureThreshold_ShouldThrowException_WhenTierIsInvalid(int tier)
    {
        Should.Throw<ArgumentOutOfRangeException>(() => _sut.GetMascFailureThreshold(tier))
            .ParamName.ShouldBe("consecutiveUseTier");
    }

    [Fact]
    public void GetStructureValues_ShouldThrowException_WhenInvalidTonnage()
    {
        // Act & Assert
        Should.Throw<ArgumentOutOfRangeException>(() => _sut.GetStructureValues(150));
    }

    #region Physical Attack Base Modifier Tests

    [Theory]
    [InlineData(PhysicalAttackType.Punch, 0)]
    [InlineData(PhysicalAttackType.Kick, -2)]
    [InlineData(PhysicalAttackType.Push, -1)]
    [InlineData(PhysicalAttackType.Charge, 0)]
    [InlineData(PhysicalAttackType.DFA, 0)]
    public void GetPhysicalAttackBaseModifier_ShouldReturnExpectedValues(PhysicalAttackType attackType, int expectedModifier)
    {
        _sut.GetPhysicalAttackBaseModifier(attackType).ShouldBe(expectedModifier);
    }

    [Fact]
    public void GetPhysicalAttackBaseModifier_UnsupportedAttackType_ThrowsNotSupportedException()
    {
        Should.Throw<NotSupportedException>(() => _sut.GetPhysicalAttackBaseModifier((PhysicalAttackType)999));
    }

    [Fact]
    public void GetPushDamagedShoulderModifier_ReturnsTwoPerShoulder()
    {
        _sut.GetPushDamagedShoulderModifier().ShouldBe(2);
    }

    [Fact]
    public void GetMaxDisplacementDropWithoutAutomaticFall_ReturnsTwo()
    {
        _sut.GetMaxDisplacementDropWithoutAutomaticFall().ShouldBe(2);
    }

    #endregion

    #region Physical Attack Damage Tests

    [Theory]
    [InlineData(20, PhysicalAttackType.Punch, 0, 2)]
    [InlineData(25, PhysicalAttackType.Punch, 0, 3)]
    [InlineData(55, PhysicalAttackType.Punch, 0, 6)]
    [InlineData(70, PhysicalAttackType.Punch, 0, 7)]
    [InlineData(70, PhysicalAttackType.Punch, 1, 3)]
    [InlineData(70, PhysicalAttackType.Punch, 2, 1)]
    [InlineData(20, PhysicalAttackType.Punch, 2, 1)]
    [InlineData(21, PhysicalAttackType.Kick, 0, 5)]
    [InlineData(55, PhysicalAttackType.Kick, 0, 11)]
    [InlineData(55, PhysicalAttackType.Kick, 1, 5)]
    [InlineData(55, PhysicalAttackType.Kick, 2, 2)]
    [InlineData(20, PhysicalAttackType.Push, 0, 0)]
    [InlineData(100, PhysicalAttackType.Push, 2, 0)]
    public void GetPhysicalAttackDamage_ShouldReturnExpectedValues(
        int tonnage,
        PhysicalAttackType attackType,
        int reducingActuators,
        int expectedDamage)
    {
        _sut.GetPhysicalAttackDamage(tonnage, attackType, reducingActuators).ShouldBe(expectedDamage);
    }

    [Theory]
    [InlineData(PhysicalAttackType.Charge)]
    [InlineData(PhysicalAttackType.DFA)]
    public void GetPhysicalAttackDamage_UnsupportedAttackType_ThrowsNotSupportedException(
        PhysicalAttackType attackType)
    {
        Should.Throw<NotSupportedException>(() => _sut.GetPhysicalAttackDamage(50, attackType, 0));
    }

    [Theory]
    [InlineData(55, 3, 17)] // 55 / 10 × 3 = 16.5 → 17
    [InlineData(20, 1, 2)]
    [InlineData(21, 2, 5)] // 21 / 10 × 2 = 4.2 → 5
    [InlineData(100, 0, 0)]
    public void GetChargeDamage_ShouldMultiplyBeforeRoundingUp(
        int attackerTonnage,
        int hexesMoved,
        int expectedDamage)
    {
        _sut.GetChargeDamage(attackerTonnage, hexesMoved).ShouldBe(expectedDamage);
    }

    [Fact]
    public void GetChargeDamage_MatchesTheTotalWarfareJagerMechExample()
    {
        // Total Warfare, p. 148: a 65-ton JagerMech that moved 5 hexes deals 33 damage, because
        // (65 / 10) × 5 = 32.5 is rounded up only after multiplying. Rounding the tonnage factor
        // first would deal 35 (⌈65 / 10⌉ × 5), so this pins the order of operations.
        const int attackerTonnage = 65;
        const int hexesMoved = 5;
        const int preRoundedDamage = (attackerTonnage + 9) / 10 * hexesMoved;

        var damage = _sut.GetChargeDamage(attackerTonnage, hexesMoved);

        damage.ShouldBe(33);
        damage.ShouldNotBe(preRoundedDamage);
    }

    [Theory]
    [InlineData(-1, 3, "attackerTonnage")]
    [InlineData(55, -1, "hexesMoved")]
    public void GetChargeDamage_WithNegativeValues_ThrowsArgumentOutOfRangeException(
        int attackerTonnage,
        int hexesMoved,
        string expectedParamName)
    {
        var exception = Should.Throw<ArgumentOutOfRangeException>(
            () => _sut.GetChargeDamage(attackerTonnage, hexesMoved));

        exception.ParamName.ShouldBe(expectedParamName);
    }

    [Theory]
    [InlineData(20, 2)]
    [InlineData(21, 3)]
    [InlineData(100, 10)]
    public void GetChargeCollisionDamage_ShouldRoundUpTheTargetTonnage(
        int targetTonnage,
        int expectedDamage)
    {
        _sut.GetChargeCollisionDamage(targetTonnage).ShouldBe(expectedDamage);
    }

    [Fact]
    public void GetChargeCollisionDamage_WithNegativeTonnage_ThrowsArgumentOutOfRangeException()
    {
        var exception = Should.Throw<ArgumentOutOfRangeException>(
            () => _sut.GetChargeCollisionDamage(-1));

        exception.ParamName.ShouldBe("targetTonnage");
    }

    [Theory]
    [InlineData(20, 6)]
    [InlineData(21, 7)]
    [InlineData(35, 11)]
    [InlineData(55, 17)]
    [InlineData(100, 30)]
    public void GetDfaDamage_ShouldTripleTheTonnageThenRoundTheResultUp(
        int attackerTonnage,
        int expectedDamage)
    {
        _sut.GetDfaDamage(attackerTonnage).ShouldBe(expectedDamage);
    }

    [Fact]
    public void GetDfaDamage_WithNegativeTonnage_ThrowsArgumentOutOfRangeException()
    {
        var exception = Should.Throw<ArgumentOutOfRangeException>(() => _sut.GetDfaDamage(-1));

        exception.ParamName.ShouldBe("attackerTonnage");
    }

    [Theory]
    [InlineData(20, 4)]
    [InlineData(21, 5)]
    [InlineData(100, 20)]
    public void GetDfaAttackerDamage_ShouldRoundUpOnePointPerFiveTons(
        int attackerTonnage,
        int expectedDamage)
    {
        _sut.GetDfaAttackerDamage(attackerTonnage).ShouldBe(expectedDamage);
    }

    [Fact]
    public void GetDfaAttackerDamage_WithNegativeTonnage_ThrowsArgumentOutOfRangeException()
    {
        var exception = Should.Throw<ArgumentOutOfRangeException>(() => _sut.GetDfaAttackerDamage(-1));

        exception.ParamName.ShouldBe("attackerTonnage");
    }

    [Theory]
    [InlineData(HitDirection.Front)]
    [InlineData(HitDirection.Rear)]
    [InlineData(HitDirection.Left)]
    [InlineData(HitDirection.Right)]
    public void GetPhysicalAttackHitLocation_ForACharge_UsesTheStandardTable(HitDirection direction)
    {
        for (var roll = 2; roll <= 12; roll++)
        {
            _sut.GetPhysicalAttackHitLocation(PhysicalAttackType.Charge, roll, direction)
                .ShouldBe(_sut.GetHitLocation(roll, direction));
        }
    }

    #endregion

    #region Physical Attack Piloting Skill Roll Requirement Tests

    [Fact]
    public void GetPhysicalAttackPsrRequirements_WhenAKickHits_ReturnsTargetKickHitRequirement()
    {
        var requirements = _sut.GetPhysicalAttackPsrRequirements(PhysicalAttackType.Kick, isHit: true);

        requirements.Count.ShouldBe(1);
        requirements[0].ShouldBe(new PhysicalAttackPsrRequirement(
            PhysicalAttackParticipant.Target,
            PilotingSkillRollType.KickHit));
    }

    [Fact]
    public void GetPhysicalAttackPsrRequirements_WhenAKickMisses_ReturnsAttackerKickMissRequirement()
    {
        var requirements = _sut.GetPhysicalAttackPsrRequirements(PhysicalAttackType.Kick, isHit: false);

        requirements.Count.ShouldBe(1);
        requirements[0].ShouldBe(new PhysicalAttackPsrRequirement(
            PhysicalAttackParticipant.Attacker,
            PilotingSkillRollType.KickMiss));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void GetPhysicalAttackPsrRequirements_ForAPunch_ReturnsNoRequirements(bool isHit)
    {
        _sut.GetPhysicalAttackPsrRequirements(PhysicalAttackType.Punch, isHit).ShouldBeEmpty();
    }

    [Fact]
    public void GetPhysicalAttackPsrRequirements_WhenAPushHits_ReturnsTargetPushHitRequirement()
    {
        var requirements = _sut.GetPhysicalAttackPsrRequirements(PhysicalAttackType.Push, isHit: true);

        requirements.Count.ShouldBe(1);
        requirements[0].ShouldBe(new PhysicalAttackPsrRequirement(
            PhysicalAttackParticipant.Target,
            PilotingSkillRollType.PushHit));
    }

    [Fact]
    public void GetPhysicalAttackPsrRequirements_WhenAPushMisses_ReturnsNoRequirement()
    {
        _sut.GetPhysicalAttackPsrRequirements(PhysicalAttackType.Push, isHit: false).ShouldBeEmpty();
    }

    [Theory]
    [InlineData(PhysicalAttackType.DFA)]
    public void GetPhysicalAttackPsrRequirements_WhenADfaHits_RequiresTargetAtTwoAndAttackerAtFour(
        PhysicalAttackType attackType)
    {
        var requirements = _sut.GetPhysicalAttackPsrRequirements(attackType, isHit: true);

        requirements.ShouldBe([
            new PhysicalAttackPsrRequirement(PhysicalAttackParticipant.Target, PilotingSkillRollType.DfaTargetImpact),
            new PhysicalAttackPsrRequirement(PhysicalAttackParticipant.Attacker, PilotingSkillRollType.DfaAttackerImpact)
        ]);
        _sut.GetPilotingSkillRollModifier(PilotingSkillRollType.DfaTargetImpact).ShouldBe(2);
        _sut.GetPilotingSkillRollModifier(PilotingSkillRollType.DfaAttackerImpact).ShouldBe(4);
    }

    [Theory]
    [InlineData(PhysicalAttackType.DFA)]
    public void GetPhysicalAttackPsrRequirements_WhenADfaMisses_ReturnsNoRequirements(
        PhysicalAttackType attackType)
    {
        _sut.GetPhysicalAttackPsrRequirements(attackType, isHit: false).ShouldBeEmpty();
    }

    [Fact]
    public void GetPhysicalAttackPsrRequirements_WhenAChargeHits_RequiresBothUnitsToRoll()
    {
        var requirements = _sut.GetPhysicalAttackPsrRequirements(PhysicalAttackType.Charge, isHit: true);

        requirements.ShouldBe([
            new PhysicalAttackPsrRequirement(PhysicalAttackParticipant.Attacker, PilotingSkillRollType.ChargeImpact),
            new PhysicalAttackPsrRequirement(PhysicalAttackParticipant.Target, PilotingSkillRollType.ChargeImpact)
        ]);
        _sut.GetPilotingSkillRollModifier(PilotingSkillRollType.ChargeImpact).ShouldBe(2);
    }

    [Fact]
    public void GetPhysicalAttackPsrRequirements_WhenAChargeMisses_ReturnsNoRequirements()
    {
        _sut.GetPhysicalAttackPsrRequirements(PhysicalAttackType.Charge, isHit: false).ShouldBeEmpty();
    }

    [Fact]
    public void GetPhysicalAttackPsrRequirements_UnsupportedAttackType_ThrowsNotSupportedException()
    {
        Should.Throw<NotSupportedException>(() =>
            _sut.GetPhysicalAttackPsrRequirements((PhysicalAttackType)999, isHit: true));
    }

    #endregion

    #region Physical Attack Reducing Actuator Tests

    public static IEnumerable<object[]> ReducingActuatorCases()
    {
        yield return
        [
            "punch intact", PhysicalAttackType.Punch,
            Components(
                (MakaMekComponent.UpperArmActuator, false),
                (MakaMekComponent.LowerArmActuator, false)),
            0
        ];
        yield return
        [
            "punch upper arm destroyed", PhysicalAttackType.Punch,
            Components(
                (MakaMekComponent.UpperArmActuator, true),
                (MakaMekComponent.LowerArmActuator, false)),
            1
        ];
        yield return
        [
            "punch lower arm destroyed", PhysicalAttackType.Punch,
            Components(
                (MakaMekComponent.UpperArmActuator, false),
                (MakaMekComponent.LowerArmActuator, true)),
            1
        ];
        yield return
        [
            "punch both destroyed", PhysicalAttackType.Punch,
            Components(
                (MakaMekComponent.UpperArmActuator, true),
                (MakaMekComponent.LowerArmActuator, true)),
            2
        ];
        yield return
        [
            "punch lower arm absent", PhysicalAttackType.Punch,
            Components((MakaMekComponent.UpperArmActuator, false)),
            1
        ];
        yield return
        [
            "punch both absent", PhysicalAttackType.Punch,
            Components(),
            2
        ];
        yield return
        [
            "punch upper arm absent and lower arm destroyed", PhysicalAttackType.Punch,
            Components((MakaMekComponent.LowerArmActuator, true)),
            2
        ];
        yield return
        [
            "punch hand actuator destroyed", PhysicalAttackType.Punch,
            Components(
                (MakaMekComponent.UpperArmActuator, false),
                (MakaMekComponent.LowerArmActuator, false),
                (MakaMekComponent.HandActuator, true)),
            0
        ];
        yield return
        [
            "kick intact", PhysicalAttackType.Kick,
            Components(
                (MakaMekComponent.UpperLegActuator, false),
                (MakaMekComponent.LowerLegActuator, false)),
            0
        ];
        yield return
        [
            "kick upper leg destroyed", PhysicalAttackType.Kick,
            Components(
                (MakaMekComponent.UpperLegActuator, true),
                (MakaMekComponent.LowerLegActuator, false)),
            1
        ];
        yield return
        [
            "kick lower leg destroyed", PhysicalAttackType.Kick,
            Components(
                (MakaMekComponent.UpperLegActuator, false),
                (MakaMekComponent.LowerLegActuator, true)),
            1
        ];
        yield return
        [
            "kick both destroyed", PhysicalAttackType.Kick,
            Components(
                (MakaMekComponent.UpperLegActuator, true),
                (MakaMekComponent.LowerLegActuator, true)),
            2
        ];
        yield return
        [
            "kick leg actuators absent", PhysicalAttackType.Kick,
            Components(),
            0
        ];
        yield return
        [
            "kick foot actuator destroyed", PhysicalAttackType.Kick,
            Components(
                (MakaMekComponent.UpperLegActuator, false),
                (MakaMekComponent.LowerLegActuator, false),
                (MakaMekComponent.FootActuator, true)),
            0
        ];
    }

    [Theory]
    [MemberData(nameof(ReducingActuatorCases))]
    public void GetPhysicalAttackReducingActuators_ShouldReturnExpectedCount(
        string scenario,
        PhysicalAttackType attackType,
        IReadOnlyCollection<LimbComponentState> limbComponents,
        int expectedCount)
    {
        _sut.GetPhysicalAttackReducingActuators(attackType, limbComponents).ShouldBe(expectedCount, scenario);
    }

    [Fact]
    public void GetPhysicalAttackReducingActuators_ForAPush_ReturnsZero()
    {
        _sut.GetPhysicalAttackReducingActuators(PhysicalAttackType.Push,
            Components(
                (MakaMekComponent.UpperArmActuator, true),
                (MakaMekComponent.LowerArmActuator, true))).ShouldBe(0);
    }

    [Theory]
    [InlineData(PhysicalAttackType.Charge)]
    [InlineData(PhysicalAttackType.DFA)]
    public void GetPhysicalAttackReducingActuators_UnsupportedAttackType_ThrowsNotSupportedException(
        PhysicalAttackType attackType)
    {
        Should.Throw<NotSupportedException>(() =>
            _sut.GetPhysicalAttackReducingActuators(attackType, []));
    }

    private static IReadOnlyCollection<LimbComponentState> Components(
        params (MakaMekComponent Type, bool IsDestroyed)[] components) =>
        components.Select(component => new LimbComponentState(component.Type, component.IsDestroyed)).ToList();

    #endregion

    #region Physical Attack Hit Location Dispatch Tests

    [Theory]
    [InlineData(HitDirection.Front)]
    [InlineData(HitDirection.Rear)]
    [InlineData(HitDirection.Left)]
    [InlineData(HitDirection.Right)]
    public void GetPhysicalAttackHitLocation_ForAPunch_UsesThePunchTable(HitDirection direction)
    {
        for (var roll = 1; roll <= 6; roll++)
        {
            _sut.GetPhysicalAttackHitLocation(PhysicalAttackType.Punch, roll, direction)
                .ShouldBe(_sut.GetPunchHitLocation(roll, direction));
        }
    }

    [Theory]
    [InlineData(HitDirection.Front)]
    [InlineData(HitDirection.Rear)]
    [InlineData(HitDirection.Left)]
    [InlineData(HitDirection.Right)]
    public void GetPhysicalAttackHitLocation_ForAKick_UsesTheKickTable(HitDirection direction)
    {
        for (var roll = 1; roll <= 6; roll++)
        {
            _sut.GetPhysicalAttackHitLocation(PhysicalAttackType.Kick, roll, direction)
                .ShouldBe(_sut.GetKickHitLocation(roll, direction));
        }
    }

    [Theory]
    [InlineData(HitDirection.Front)]
    [InlineData(HitDirection.Rear)]
    [InlineData(HitDirection.Left)]
    [InlineData(HitDirection.Right)]
    public void GetPhysicalAttackHitLocation_ForADfa_UsesThePunchTable(HitDirection direction)
    {
        for (var roll = 1; roll <= 6; roll++)
        {
            _sut.GetPhysicalAttackHitLocation(PhysicalAttackType.DFA, roll, direction)
                .ShouldBe(_sut.GetPunchHitLocation(roll, direction));
        }
    }

    [Theory]
    [InlineData(PhysicalAttackType.Push)]
    public void GetPhysicalAttackHitLocation_UnsupportedAttackType_ThrowsNotSupportedException(
        PhysicalAttackType attackType)
    {
        Should.Throw<NotSupportedException>(() =>
            _sut.GetPhysicalAttackHitLocation(attackType, 3, HitDirection.Front));
    }

    #endregion

    [Theory]
    [InlineData(MovementType.StandingStill, 0)]
    [InlineData(MovementType.Walk, 1)]
    [InlineData(MovementType.Run, 2)]
    [InlineData(MovementType.Jump, 3)]
    [InlineData(MovementType.Prone, 2)]
    public void GetAttackerMovementModifier_ShouldReturnExpectedValues(MovementType movementType, int expectedModifier)
    {
        _sut.GetAttackerMovementModifier(movementType).ShouldBe(expectedModifier);
    }

    [Theory]
    [InlineData(0, 0)] // 0-2 hexes: no modifier
    [InlineData(2, 0)]
    [InlineData(3, 1)] // 3-4 hexes: +1
    [InlineData(4, 1)]
    [InlineData(5, 2)] // 5-6 hexes: +2
    [InlineData(6, 2)]
    [InlineData(7, 3)] // 7-9 hexes: +3
    [InlineData(9, 3)]
    [InlineData(10, 4)] // 10-17 hexes: +4
    [InlineData(17, 4)]
    [InlineData(18, 5)] // 18-24 hexes: +5
    [InlineData(24, 5)]
    [InlineData(25, 6)] // 25+ hexes: +6
    [InlineData(30, 6)]
    public void GetTargetMovementModifier_ShouldReturnExpectedValues(int hexesMoved, int expectedModifier)
    {
        _sut.GetTargetMovementModifier(hexesMoved).ShouldBe(expectedModifier);
    }

    [Theory]
    [InlineData(RangeBracket.Minimum, 6, 6, 1)]
    [InlineData(RangeBracket.Minimum, 6, 5, 2)]
    [InlineData(RangeBracket.Short, 1, 1, 0)]
    [InlineData(RangeBracket.Medium, 1, 1, 2)]
    [InlineData(RangeBracket.Long, 1, 1, 4)]
    [InlineData(RangeBracket.OutOfRange, 1, 1, ToHitBreakdown.ImpossibleRoll)]
    public void GetRangeModifier_ShouldReturnExpectedValues(RangeBracket rangeBracket, int rangeValue, int distance,
        int expectedModifier)
    {
        _sut.GetRangeModifier(rangeBracket, rangeValue, distance).ShouldBe(expectedModifier);
    }

    [Theory]
    [InlineData(MakaMekTerrains.LightWoods, 1)]
    [InlineData(MakaMekTerrains.HeavyWoods, 2)]
    [InlineData(MakaMekTerrains.Clear, 0)]
    public void GetTerrainToHitModifier_ShouldReturnExpectedValues(MakaMekTerrains terrainId, int expectedModifier)
    {
        _sut.GetTerrainToHitModifier(terrainId).ShouldBe(expectedModifier);
    }

    [Fact]
    public void GetAttackerMovementModifier_InvalidMovementType_ThrowsArgumentException()
    {
        var invalidType = (MovementType)999;
        Should.Throw<ArgumentException>(() => _sut.GetAttackerMovementModifier(invalidType));
    }

    [Fact]
    public void GetRangeModifier_ShouldThrowArgumentException_WhenInvalidRange()
    {
        var invalidRange = (RangeBracket)999;
        Should.Throw<ArgumentException>(() => _sut.GetRangeModifier(invalidRange, 999, 999));
    }

    [Theory]
    [InlineData(true, 1)] // Front arc: +1 modifier
    [InlineData(false, 2)] // Other arc: +2 modifier
    public void GetSecondaryTargetModifier_ShouldReturnExpectedValues(bool isFrontArc, int expectedModifier)
    {
        _sut.GetSecondaryTargetModifier(isFrontArc).ShouldBe(expectedModifier);
    }

    #region Hit Location Tests

    [Theory]
    [InlineData(2, PartLocation.CenterTorso)] // Critical hit
    [InlineData(3, PartLocation.RightArm)]
    [InlineData(4, PartLocation.RightArm)]
    [InlineData(5, PartLocation.RightLeg)]
    [InlineData(6, PartLocation.RightTorso)]
    [InlineData(7, PartLocation.CenterTorso)]
    [InlineData(8, PartLocation.LeftTorso)]
    [InlineData(9, PartLocation.LeftLeg)]
    [InlineData(10, PartLocation.LeftArm)]
    [InlineData(11, PartLocation.LeftArm)]
    [InlineData(12, PartLocation.Head)]
    public void GetHitLocation_FrontAttack_ShouldReturnCorrectLocation(int diceResult, PartLocation expectedLocation)
    {
        // Act
        var result = _sut.GetHitLocation(diceResult, HitDirection.Front);

        // Assert
        result.ShouldBe(expectedLocation);
    }

    [Theory]
    [InlineData(2, PartLocation.CenterTorso)] // Critical hit
    [InlineData(3, PartLocation.RightArm)]
    [InlineData(4, PartLocation.RightArm)]
    [InlineData(5, PartLocation.RightLeg)]
    [InlineData(6, PartLocation.RightTorso)]
    [InlineData(7, PartLocation.CenterTorso)]
    [InlineData(8, PartLocation.LeftTorso)]
    [InlineData(9, PartLocation.LeftLeg)]
    [InlineData(10, PartLocation.LeftArm)]
    [InlineData(11, PartLocation.LeftArm)]
    [InlineData(12, PartLocation.Head)]
    public void GetHitLocation_RearAttack_ShouldReturnCorrectLocation(int diceResult, PartLocation expectedLocation)
    {
        // Act
        var result = _sut.GetHitLocation(diceResult, HitDirection.Rear);

        // Assert
        result.ShouldBe(expectedLocation);
    }

    [Theory]
    [InlineData(2, PartLocation.LeftTorso)] // Critical hit
    [InlineData(3, PartLocation.LeftLeg)]
    [InlineData(4, PartLocation.LeftArm)]
    [InlineData(5, PartLocation.LeftArm)]
    [InlineData(6, PartLocation.LeftLeg)]
    [InlineData(7, PartLocation.LeftTorso)]
    [InlineData(8, PartLocation.CenterTorso)]
    [InlineData(9, PartLocation.RightTorso)]
    [InlineData(10, PartLocation.RightArm)]
    [InlineData(11, PartLocation.RightLeg)]
    [InlineData(12, PartLocation.Head)]
    public void GetHitLocation_LeftAttack_ShouldReturnCorrectLocation(int diceResult, PartLocation expectedLocation)
    {
        // Act
        var result = _sut.GetHitLocation(diceResult, HitDirection.Left);

        // Assert
        result.ShouldBe(expectedLocation);
    }

    [Theory]
    [InlineData(2, PartLocation.RightTorso)] // Critical hit
    [InlineData(3, PartLocation.RightLeg)]
    [InlineData(4, PartLocation.RightArm)]
    [InlineData(5, PartLocation.RightArm)]
    [InlineData(6, PartLocation.RightLeg)]
    [InlineData(7, PartLocation.RightTorso)]
    [InlineData(8, PartLocation.CenterTorso)]
    [InlineData(9, PartLocation.LeftTorso)]
    [InlineData(10, PartLocation.LeftArm)]
    [InlineData(11, PartLocation.LeftLeg)]
    [InlineData(12, PartLocation.Head)]
    public void GetHitLocation_RightAttack_ShouldReturnCorrectLocation(int diceResult, PartLocation expectedLocation)
    {
        // Act
        var result = _sut.GetHitLocation(diceResult, HitDirection.Right);

        // Assert
        result.ShouldBe(expectedLocation);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(13)]
    [InlineData(20)]
    public void GetHitLocation_ShouldThrowArgumentOutOfRangeException_WhenInvalidDiceResult(int invalidDiceResult)
    {
        // Act & Assert
        Should.Throw<ArgumentOutOfRangeException>(() => _sut.GetHitLocation(invalidDiceResult, HitDirection.Front));
        Should.Throw<ArgumentOutOfRangeException>(() => _sut.GetHitLocation(invalidDiceResult, HitDirection.Left));
        Should.Throw<ArgumentOutOfRangeException>(() => _sut.GetHitLocation(invalidDiceResult, HitDirection.Right));
        Should.Throw<ArgumentOutOfRangeException>(() => _sut.GetHitLocation(invalidDiceResult, HitDirection.Rear));
    }

    [Fact]
    public void GetHitLocation_ShouldThrowArgumentOutOfRangeException_WhenInvalidAttackDirection()
    {
        // Act & Assert
        Should.Throw<ArgumentOutOfRangeException>(() => _sut.GetHitLocation(7, (HitDirection)999));
    }

    #endregion

    #region Physical Hit Location Tests

    [Theory]
    [InlineData(1, PartLocation.LeftArm)]
    [InlineData(2, PartLocation.LeftTorso)]
    [InlineData(3, PartLocation.CenterTorso)]
    [InlineData(4, PartLocation.RightTorso)]
    [InlineData(5, PartLocation.RightArm)]
    [InlineData(6, PartLocation.Head)]
    public void GetPunchHitLocation_FrontAttack_ShouldReturnCorrectLocation(int diceResult, PartLocation expectedLocation)
    {
        // Act
        var result = _sut.GetPunchHitLocation(diceResult, HitDirection.Front);

        // Assert
        result.ShouldBe(expectedLocation);
    }

    [Theory]
    [InlineData(1, PartLocation.LeftArm)]
    [InlineData(2, PartLocation.LeftTorso)]
    [InlineData(3, PartLocation.CenterTorso)]
    [InlineData(4, PartLocation.RightTorso)]
    [InlineData(5, PartLocation.RightArm)]
    [InlineData(6, PartLocation.Head)]
    public void GetPunchHitLocation_RearAttack_ShouldReturnCorrectLocation(int diceResult, PartLocation expectedLocation)
    {
        // Act
        var result = _sut.GetPunchHitLocation(diceResult, HitDirection.Rear);

        // Assert
        result.ShouldBe(expectedLocation);
    }

    [Theory]
    [InlineData(1, PartLocation.LeftTorso)]
    [InlineData(2, PartLocation.LeftTorso)]
    [InlineData(3, PartLocation.CenterTorso)]
    [InlineData(4, PartLocation.LeftArm)]
    [InlineData(5, PartLocation.LeftArm)]
    [InlineData(6, PartLocation.Head)]
    public void GetPunchHitLocation_LeftAttack_ShouldReturnCorrectLocation(int diceResult, PartLocation expectedLocation)
    {
        // Act
        var result = _sut.GetPunchHitLocation(diceResult, HitDirection.Left);

        // Assert
        result.ShouldBe(expectedLocation);
    }

    [Theory]
    [InlineData(1, PartLocation.RightTorso)]
    [InlineData(2, PartLocation.RightTorso)]
    [InlineData(3, PartLocation.CenterTorso)]
    [InlineData(4, PartLocation.RightArm)]
    [InlineData(5, PartLocation.RightArm)]
    [InlineData(6, PartLocation.Head)]
    public void GetPunchHitLocation_RightAttack_ShouldReturnCorrectLocation(int diceResult, PartLocation expectedLocation)
    {
        // Act
        var result = _sut.GetPunchHitLocation(diceResult, HitDirection.Right);

        // Assert
        result.ShouldBe(expectedLocation);
    }

    [Theory]
    [InlineData(1, PartLocation.LeftLeg)]
    [InlineData(2, PartLocation.LeftLeg)]
    [InlineData(3, PartLocation.LeftLeg)]
    [InlineData(4, PartLocation.LeftLeg)]
    [InlineData(5, PartLocation.LeftLeg)]
    [InlineData(6, PartLocation.LeftLeg)]
    public void GetKickHitLocation_LeftAttack_AlwaysHitsTheLeftLeg(int diceResult, PartLocation expectedLocation)
    {
        // Act
        var result = _sut.GetKickHitLocation(diceResult, HitDirection.Left);

        // Assert
        result.ShouldBe(expectedLocation);
    }

    [Theory]
    [InlineData(1, PartLocation.RightLeg)]
    [InlineData(2, PartLocation.RightLeg)]
    [InlineData(3, PartLocation.RightLeg)]
    [InlineData(4, PartLocation.RightLeg)]
    [InlineData(5, PartLocation.RightLeg)]
    [InlineData(6, PartLocation.RightLeg)]
    public void GetKickHitLocation_RightAttack_AlwaysHitsTheRightLeg(int diceResult, PartLocation expectedLocation)
    {
        // Act
        var result = _sut.GetKickHitLocation(diceResult, HitDirection.Right);

        // Assert
        result.ShouldBe(expectedLocation);
    }

    [Theory]
    [InlineData(1, PartLocation.RightLeg)]
    [InlineData(2, PartLocation.RightLeg)]
    [InlineData(3, PartLocation.RightLeg)]
    [InlineData(4, PartLocation.LeftLeg)]
    [InlineData(5, PartLocation.LeftLeg)]
    [InlineData(6, PartLocation.LeftLeg)]
    public void GetKickHitLocation_FrontAttack_ShouldReturnCorrectLocation(int diceResult, PartLocation expectedLocation)
    {
        // Act
        var result = _sut.GetKickHitLocation(diceResult, HitDirection.Front);

        // Assert
        result.ShouldBe(expectedLocation);
    }

    [Theory]
    [InlineData(1, PartLocation.RightLeg)]
    [InlineData(2, PartLocation.RightLeg)]
    [InlineData(3, PartLocation.RightLeg)]
    [InlineData(4, PartLocation.LeftLeg)]
    [InlineData(5, PartLocation.LeftLeg)]
    [InlineData(6, PartLocation.LeftLeg)]
    public void GetKickHitLocation_RearAttack_ShouldReturnCorrectLocation(int diceResult, PartLocation expectedLocation)
    {
        // Act
        var result = _sut.GetKickHitLocation(diceResult, HitDirection.Rear);

        // Assert
        result.ShouldBe(expectedLocation);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(7)]
    [InlineData(-1)]
    public void GetPunchHitLocation_ShouldThrowArgumentOutOfRangeException_WhenInvalidDiceResult(int invalidDiceResult)
    {
        // Act & Assert
        Should.Throw<ArgumentOutOfRangeException>(() => _sut.GetPunchHitLocation(invalidDiceResult, HitDirection.Front));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(7)]
    [InlineData(-1)]
    public void GetKickHitLocation_ShouldThrowArgumentOutOfRangeException_WhenInvalidDiceResult(int invalidDiceResult)
    {
        // Act & Assert
        Should.Throw<ArgumentOutOfRangeException>(() => _sut.GetKickHitLocation(invalidDiceResult, HitDirection.Front));
    }

    #endregion

    #region Cluster Hits Tests

    [Theory]
    // Test for 2-missile weapons (SRM-2)
    [InlineData(2, 2, 1)] // Roll 2 -> 1 hit
    [InlineData(3, 2, 1)] // Roll 3 -> 1 hit
    [InlineData(4, 2, 1)] // Roll 4 -> 1 hit
    [InlineData(5, 2, 1)] // Roll 5 -> 1 hit
    [InlineData(6, 2, 1)] // Roll 6 -> 1 hit
    [InlineData(7, 2, 1)] // Roll 7 -> 1 hit
    [InlineData(8, 2, 2)] // Roll 8 -> 2 hits
    [InlineData(9, 2, 2)] // Roll 9 -> 2 hits
    [InlineData(10, 2, 2)] // Roll 10 -> 2 hits
    [InlineData(11, 2, 2)] // Roll 11 -> 2 hits
    [InlineData(12, 2, 2)] // Roll 12 -> 2 hits
    public void GetClusterHits_SRM2_ShouldReturnCorrectHits(int diceResult, int weaponSize, int expectedHits)
    {
        // Act
        var result = _sut.GetClusterHits(diceResult, weaponSize);

        // Assert
        result.ShouldBe(expectedHits);
    }

    [Theory]
    // Test for 4-missile weapons (SRM-4)
    [InlineData(2, 4, 1)] // Roll 2 -> 1 hit
    [InlineData(3, 4, 2)] // Roll 3 -> 2 hits
    [InlineData(4, 4, 2)] // Roll 4 -> 2 hits
    [InlineData(5, 4, 2)] // Roll 5 -> 2 hits
    [InlineData(6, 4, 2)] // Roll 6 -> 2 hits
    [InlineData(7, 4, 3)] // Roll 7 -> 3 hits
    [InlineData(8, 4, 3)] // Roll 8 -> 3 hits
    [InlineData(9, 4, 3)] // Roll 9 -> 3 hits
    [InlineData(10, 4, 3)] // Roll 10 -> 3 hits
    [InlineData(11, 4, 4)] // Roll 11 -> 4 hits
    [InlineData(12, 4, 4)] // Roll 12 -> 4 hits
    public void GetClusterHits_SRM4_ShouldReturnCorrectHits(int diceResult, int weaponSize, int expectedHits)
    {
        // Act
        var result = _sut.GetClusterHits(diceResult, weaponSize);

        // Assert
        result.ShouldBe(expectedHits);
    }

    [Theory]
    // Test for 5-missile weapons (LRM-5)
    [InlineData(2, 5, 1)] // Roll 2 -> 1 hit
    [InlineData(3, 5, 2)] // Roll 3 -> 2 hits
    [InlineData(4, 5, 2)] // Roll 4 -> 2 hits
    [InlineData(5, 5, 3)] // Roll 5 -> 3 hits
    [InlineData(6, 5, 3)] // Roll 6 -> 3 hits
    [InlineData(7, 5, 3)] // Roll 7 -> 3 hits
    [InlineData(8, 5, 3)] // Roll 8 -> 3 hits
    [InlineData(9, 5, 4)] // Roll 9 -> 4 hits
    [InlineData(10, 5, 4)] // Roll 10 -> 4 hits
    [InlineData(11, 5, 5)] // Roll 11 -> 5 hits
    [InlineData(12, 5, 5)] // Roll 12 -> 5 hits
    public void GetClusterHits_LRM5_ShouldReturnCorrectHits(int diceResult, int weaponSize, int expectedHits)
    {
        // Act
        var result = _sut.GetClusterHits(diceResult, weaponSize);

        // Assert
        result.ShouldBe(expectedHits);
    }

    [Theory]
    // Test for 6-missile weapons (SRM-6)
    [InlineData(2, 6, 2)] // Roll 2 -> 2 hits
    [InlineData(3, 6, 2)] // Roll 3 -> 2 hits
    [InlineData(4, 6, 3)] // Roll 4 -> 3 hits
    [InlineData(5, 6, 3)] // Roll 5 -> 3 hits
    [InlineData(6, 6, 4)] // Roll 6 -> 4 hits
    [InlineData(7, 6, 4)] // Roll 7 -> 4 hits
    [InlineData(8, 6, 4)] // Roll 8 -> 4 hits
    [InlineData(9, 6, 5)] // Roll 9 -> 5 hits
    [InlineData(10, 6, 5)] // Roll 10 -> 5 hits
    [InlineData(11, 6, 6)] // Roll 11 -> 6 hits
    [InlineData(12, 6, 6)] // Roll 12 -> 6 hits
    public void GetClusterHits_SRM6_ShouldReturnCorrectHits(int diceResult, int weaponSize, int expectedHits)
    {
        // Act
        var result = _sut.GetClusterHits(diceResult, weaponSize);

        // Assert
        result.ShouldBe(expectedHits);
    }

    [Theory]
    // Test for 10-missile weapons (LRM-10)
    [InlineData(2, 10, 3)] // Roll 2 -> 3 hits
    [InlineData(3, 10, 3)] // Roll 3 -> 3 hits
    [InlineData(4, 10, 4)] // Roll 4 -> 4 hits
    [InlineData(5, 10, 6)] // Roll 5 -> 6 hits
    [InlineData(6, 10, 6)] // Roll 6 -> 6 hits
    [InlineData(7, 10, 6)] // Roll 7 -> 6 hits
    [InlineData(8, 10, 6)] // Roll 8 -> 6 hits
    [InlineData(9, 10, 8)] // Roll 9 -> 8 hits
    [InlineData(10, 10, 8)] // Roll 10 -> 8 hits
    [InlineData(11, 10, 10)] // Roll 11 -> 10 hits
    [InlineData(12, 10, 10)] // Roll 12 -> 10 hits
    public void GetClusterHits_LRM10_ShouldReturnCorrectHits(int diceResult, int weaponSize, int expectedHits)
    {
        // Act
        var result = _sut.GetClusterHits(diceResult, weaponSize);

        // Assert
        result.ShouldBe(expectedHits);
    }

    [Theory]
    // Test for 15-missile weapons (LRM-15)
    [InlineData(2, 15, 5)] // Roll 2 -> 5 hits
    [InlineData(3, 15, 5)] // Roll 3 -> 5 hits
    [InlineData(4, 15, 6)] // Roll 4 -> 6 hits
    [InlineData(5, 15, 9)] // Roll 5 -> 9 hits
    [InlineData(6, 15, 9)] // Roll 6 -> 9 hits
    [InlineData(7, 15, 9)] // Roll 7 -> 9 hits
    [InlineData(8, 15, 9)] // Roll 8 -> 9 hits
    [InlineData(9, 15, 12)] // Roll 9 -> 12 hits
    [InlineData(10, 15, 12)] // Roll 10 -> 12 hits
    [InlineData(11, 15, 15)] // Roll 11 -> 15 hits
    [InlineData(12, 15, 15)] // Roll 12 -> 15 hits
    public void GetClusterHits_LRM15_ShouldReturnCorrectHits(int diceResult, int weaponSize, int expectedHits)
    {
        // Act
        var result = _sut.GetClusterHits(diceResult, weaponSize);

        // Assert
        result.ShouldBe(expectedHits);
    }

    [Theory]
    // Test for 20-missile weapons (LRM-20)
    [InlineData(2, 20, 6)] // Roll 2 -> 6 hits
    [InlineData(3, 20, 6)] // Roll 3 -> 6 hits
    [InlineData(4, 20, 9)] // Roll 4 -> 9 hits
    [InlineData(5, 20, 12)] // Roll 5 -> 12 hits
    [InlineData(6, 20, 12)] // Roll 6 -> 12 hits
    [InlineData(7, 20, 12)] // Roll 7 -> 12 hits
    [InlineData(8, 20, 12)] // Roll 8 -> 12 hits
    [InlineData(9, 20, 16)] // Roll 9 -> 16 hits
    [InlineData(10, 20, 16)] // Roll 10 -> 16 hits
    [InlineData(11, 20, 20)] // Roll 11 -> 20 hits
    [InlineData(12, 20, 20)] // Roll 12 -> 20 hits
    public void GetClusterHits_LRM20_ShouldReturnCorrectHits(int diceResult, int weaponSize, int expectedHits)
    {
        // Act
        var result = _sut.GetClusterHits(diceResult, weaponSize);

        // Assert
        result.ShouldBe(expectedHits);
    }

    [Theory]
    [InlineData(1, 10)] // Invalid dice roll (too low)
    [InlineData(13, 10)] // Invalid dice roll (too high)
    public void GetClusterHits_InvalidDiceResult_ThrowsArgumentOutOfRangeException(int invalidDiceResult,
        int weaponSize)
    {
        // Act & Assert
        Should.Throw<ArgumentOutOfRangeException>(() => _sut.GetClusterHits(invalidDiceResult, weaponSize));
    }

    [Theory]
    [InlineData(7, 3)] // Unsupported weapon size
    [InlineData(7, 7)] // Unsupported weapon size
    [InlineData(7, 8)] // Unsupported weapon size
    [InlineData(7, 9)] // Unsupported weapon size
    [InlineData(7, 11)] // Unsupported weapon size
    [InlineData(7, 12)] // Unsupported weapon size
    [InlineData(7, 13)] // Unsupported weapon size
    [InlineData(7, 14)] // Unsupported weapon size
    [InlineData(7, 16)] // Unsupported weapon size
    [InlineData(7, 17)] // Unsupported weapon size
    [InlineData(7, 18)] // Unsupported weapon size
    [InlineData(7, 19)] // Unsupported weapon size
    [InlineData(7, 21)] // Unsupported weapon size
    public void GetClusterHits_UnsupportedWeaponSize_ShouldReturnWeaponSize(int diceResult, int weaponSize)
    {
        // For unsupported weapon sizes, we should still get a valid result
        // The implementation should default to the weapon size itself

        // Act
        var result = _sut.GetClusterHits(diceResult, weaponSize);

        // Assert
        result.ShouldBe(weaponSize);
    }

    [Theory]
    [InlineData(0, 2)] // Invalid roll (too low)
    [InlineData(13, 2)] // Invalid roll (too high)
    public void GetClusterHits_InvalidRoll_ThrowsArgumentOutOfRangeException(int diceResult, int invalidWeaponSize)
    {
        // Act & Assert
        Should.Throw<ArgumentOutOfRangeException>(() => _sut.GetClusterHits(diceResult, invalidWeaponSize));
    }

    [Fact]
    public void GetClusterHits_WeaponSizeOne_ShouldReturnOne()
    {
        // For a weapon with size 1 (non-cluster weapon), should always return 1

        // Act
        var result = _sut.GetClusterHits(7, 1);

        // Assert
        result.ShouldBe(1);
    }

    #endregion

    [Theory]
    [InlineData(MovementType.StandingStill, 0, 0)]
    [InlineData(MovementType.Walk, 5, 1)]
    [InlineData(MovementType.Run, 5, 2)]
    [InlineData(MovementType.Jump, 0, 3)]
    [InlineData(MovementType.Jump, 1, 3)]
    [InlineData(MovementType.Jump, 2, 3)]
    [InlineData(MovementType.Jump, 3, 3)]
    [InlineData(MovementType.Jump, 4, 4)]
    [InlineData(MovementType.Jump, 5, 5)]
    public void GetMovementHeatPoints_ShouldReturnExpectedHeatPoints(MovementType movementType, int movementPointsSpent,
        int expectedHeatPoints)
    {
        // Act
        var result = _sut.GetMovementHeatPoints(movementType, movementPointsSpent);

        // Assert
        result.ShouldBe(expectedHeatPoints);
    }

    [Theory]
    [InlineData(PilotingSkillRollType.GyroHit, 3)]
    [InlineData(PilotingSkillRollType.GyroDestroyed, 6)]
    [InlineData(PilotingSkillRollType.LowerLegActuatorHit, 1)]
    [InlineData(PilotingSkillRollType.HeavyDamage, 1)]
    [InlineData(PilotingSkillRollType.HipActuatorHit, 2)]
    [InlineData(PilotingSkillRollType.FootActuatorHit, 1)]
    [InlineData(PilotingSkillRollType.UpperLegActuatorHit, 1)]
    [InlineData(PilotingSkillRollType.LegDestroyed, 5)]
    [InlineData(PilotingSkillRollType.BridgeCollapse, 0)]
    [InlineData(PilotingSkillRollType.RubbleEntry, 0)]
    [InlineData(PilotingSkillRollType.KickHit, 0)]
    [InlineData(PilotingSkillRollType.KickMiss, 0)]
    [InlineData(PilotingSkillRollType.PushHit, 0)]
    [InlineData(PilotingSkillRollType.DominoEffect, 0)]
    public void GetPilotingSkillRollModifier_ValidTypes_ShouldReturnExpectedValues(PilotingSkillRollType rollType,
        int expectedModifier)
    {
        _sut.GetPilotingSkillRollModifier(rollType).ShouldBe(expectedModifier);
    }

    [Fact]
    public void GetPilotingSkillModifier_InvalidType_ThrowsArgumentOutOfRangeException()
    {
        const PilotingSkillRollType
            invalidType = (PilotingSkillRollType)999; // Assuming 999 is not a valid enum value
        Should.Throw<ArgumentOutOfRangeException>(() => _sut.GetPilotingSkillRollModifier(invalidType));
    }

    [Theory]
    [InlineData(PilotingSkillRollType.GyroDestroyed, false)]
    [InlineData(PilotingSkillRollType.LegDestroyed, false)]
    [InlineData(PilotingSkillRollType.BridgeCollapse, false)]
    public void RequiresPilotingSkillRoll_AutoFallTypes_ShouldReturnFalse(PilotingSkillRollType rollType, bool expected)
    {
        // Act
        var result = _sut.RequiresPilotingSkillRoll(rollType);

        // Assert
        result.ShouldBe(expected);
    }

    [Theory]
    [InlineData(PilotingSkillRollType.GyroHit)]
    [InlineData(PilotingSkillRollType.LowerLegActuatorHit)]
    [InlineData(PilotingSkillRollType.HeavyDamage)]
    [InlineData(PilotingSkillRollType.HipActuatorHit)]
    [InlineData(PilotingSkillRollType.FootActuatorHit)]
    [InlineData(PilotingSkillRollType.UpperLegActuatorHit)]
    [InlineData(PilotingSkillRollType.KickHit)]
    [InlineData(PilotingSkillRollType.KickMiss)]
    [InlineData(PilotingSkillRollType.PushHit)]
    [InlineData(PilotingSkillRollType.PilotDamageFromFall)]
    [InlineData(PilotingSkillRollType.StandupAttempt)]
    [InlineData(PilotingSkillRollType.JumpWithDamage)]
    [InlineData(PilotingSkillRollType.WaterEntry)]
    public void RequiresPilotingSkillRoll_NonAutoFallTypes_ShouldReturnTrue(PilotingSkillRollType rollType)
    {
        // Act
        var result = _sut.RequiresPilotingSkillRoll(rollType);

        // Assert
        result.ShouldBeTrue();
    }

    [Theory]
    [InlineData(1, HexDirection.Top, HexDirection.Top)] // Same direction
    [InlineData(2, HexDirection.Top, HexDirection.TopRight)] // 1 hexside right
    [InlineData(3, HexDirection.Top, HexDirection.BottomRight)] // 2 hexsides right
    [InlineData(4, HexDirection.Top, HexDirection.Bottom)] // Opposite direction
    [InlineData(5, HexDirection.Top, HexDirection.BottomLeft)] // 2 hexsides left
    [InlineData(6, HexDirection.Top, HexDirection.TopLeft)] // 1 hexside left
    public void GetFacingAfterFall_FromTop_ShouldReturnCorrectFacing(int roll, HexDirection currentFacing,
        HexDirection expectedFacing)
    {
        // Act
        var result = _sut.GetFacingAfterFall(roll, currentFacing);

        // Assert
        result.ShouldBe(expectedFacing);
    }

    [Theory]
    [InlineData(0, HexDirection.Top)] // Roll too low
    [InlineData(7, HexDirection.Top)] // Roll too high
    public void GetFacingAfterFall_InvalidRoll_ThrowsArgumentOutOfRangeException(int invalidRoll,
        HexDirection currentFacing)
    {
        // Act & Assert
        Should.Throw<ArgumentOutOfRangeException>(() => _sut.GetFacingAfterFall(invalidRoll, currentFacing));
    }

    [Theory]
    [InlineData(1, HitDirection.Front)] // Front
    [InlineData(2, HitDirection.Right)] // Right Side
    [InlineData(3, HitDirection.Right)] // Right Side
    [InlineData(4, HitDirection.Rear)] // Rear
    [InlineData(5, HitDirection.Left)] // Left Side
    [InlineData(6, HitDirection.Left)] // Left Side
    public void GetAttackDirectionAfterFall_ShouldReturnCorrectHitLocation(int roll, HitDirection expectedDirection)
    {
        // Act
        var result = _sut.GetAttackDirectionAfterFall(roll);

        // Assert
        result.ShouldBe(expectedDirection);
    }

    [Theory]
    [InlineData(0)] // Roll too low
    [InlineData(7)] // Roll too high
    public void GetAttackDirectionAfterFall_InvalidRoll_ThrowsArgumentOutOfRangeException(int invalidRoll)
    {
        // Act & Assert
        Should.Throw<ArgumentOutOfRangeException>(() => _sut.GetAttackDirectionAfterFall(invalidRoll));
    }

    [Fact]
    public void GetHeavyDamageThreshold_ShouldReturnExpectedValue()
    {
        // Act
        var result = _sut.GetHeavyDamageThreshold();

        // Assert
        result.ShouldBe(20);
    }

    [Theory]
    [InlineData(PartLocation.Head, 3)]
    [InlineData(PartLocation.CenterTorso, -4)]
    [InlineData(PartLocation.LeftTorso, -4)]
    [InlineData(PartLocation.RightTorso, -4)]
    [InlineData(PartLocation.LeftArm, -4)]
    [InlineData(PartLocation.RightArm, -4)]
    [InlineData(PartLocation.LeftLeg, -4)]
    [InlineData(PartLocation.RightLeg, -4)]
    public void GetAimedShotModifier_ShouldReturnExpectedValues(PartLocation targetLocation, int expectedModifier)
    {
        // Act
        var result = _sut.GetAimedShotModifier(targetLocation);

        // Assert
        result.ShouldBe(expectedModifier);
    }

    [Fact]
    public void GetAimedShotSuccessValues_ShouldReturnExpectedValues()
    {
        // Act
        var result = _sut.GetAimedShotSuccessValues();

        // Assert
        result.ShouldBe([6, 7, 8]);
    }

    [Fact]
    public void GetProneFiringModifier_ShouldReturnExpectedValue()
    {
        // Act
        var result = _sut.GetProneFiringModifier();

        // Assert
        result.ShouldBe(2);
    }
        
    [Theory]
    [InlineData(0, 0)]
    [InlineData(5, 0)]
    [InlineData(13, 0)] // Below 14 - no shutdown check needed
    [InlineData(14, 4)] // 14-17 heat: avoid on 4+
    [InlineData(15, 4)]
    [InlineData(16, 4)]
    [InlineData(17, 4)]
    [InlineData(18, 6)] // 18-21 heat: avoid on 6+
    [InlineData(19, 6)]
    [InlineData(20, 6)]
    [InlineData(21, 6)]
    [InlineData(22, 8)] // 22-25 heat: avoid on 8+
    [InlineData(23, 8)]
    [InlineData(24, 8)]
    [InlineData(25, 8)]
    [InlineData(26, 10)] // 26-29 heat: avoid on 10+
    [InlineData(27, 10)]
    [InlineData(28, 10)]
    [InlineData(29, 10)]
    [InlineData(30, 13)] // 30+ heat: automatic shutdown (impossible roll)
    [InlineData(50, 13)]
    [InlineData(100, 13)]
    public void GetHeatShutdownAvoidNumber_ShouldReturnExpectedValue(int heatLevel, int expectedAvoidNumber)
    {
        // Act
        var result = _sut.GetHeatShutdownAvoidNumber(heatLevel);

        // Assert
        result.ShouldBe(expectedAvoidNumber);
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(5, 0)]
    [InlineData(18, 0)] // Below 19 - no ammo explosion check needed
    [InlineData(19, 4)] // 19-22 heat: avoid on 4+
    [InlineData(20, 4)]
    [InlineData(21, 4)]
    [InlineData(22, 4)]
    [InlineData(23, 6)] // 23-27 heat: avoid on 6+
    [InlineData(24, 6)]
    [InlineData(25, 6)]
    [InlineData(26, 6)]
    [InlineData(27, 6)]
    [InlineData(28, 8)] // 28+ heat: avoid on 8+
    [InlineData(29, 8)]
    [InlineData(30, 8)]
    [InlineData(50, 8)]
    [InlineData(100, 8)]
    public void GetHeatAmmoExplosionAvoidNumber_ShouldReturnExpectedValue(int heatLevel, int expectedAvoidNumber)
    {
        // Act
        var result = _sut.GetHeatAmmoExplosionAvoidNumber(heatLevel);
        // Assert
        result.ShouldBe(expectedAvoidNumber);
    }
        
    [Fact]
    public void GetExternalHeatCap_ShouldReturnExpectedValue()
    {
        // Act
        var result = _sut.GetExternalHeatCap();

        // Assert
        result.ShouldBe(15);
    }
        
    [Fact]
    public void HasPartialCover_ReturnsFalse_WhenNoLineOfSight()
    {
        // Arrange
        var unit = Substitute.For<IUnit>();
        var losResult = LineOfSightResult.Blocked(
            new HexCoordinates(0, 0),
            new HexCoordinates(1, 0),
            new HexCoordinates(0, 1));

        // Act
        var result = _sut.HasPartialCover(unit, losResult);

        // Assert
        result.ShouldBeFalse();
    }

    [Fact]
    public void HasPartialCover_ReturnsFalse_WhenEmptyHexPath()
    {
        // Arrange
        var unit = Substitute.For<IUnit>();
        var losResult = LineOfSightResult.Unblocked(
            new HexCoordinates(0, 0),
            new HexCoordinates(1, 0));

        // Act
        var result = _sut.HasPartialCover(unit, losResult);

        // Assert
        result.ShouldBeFalse();
    }

    [Fact]
    public void HasPartialCover_ReturnsFalse_WhenTargetHexDoesNotMatchUnitPosition()
    {
        // Arrange
        var unit = Substitute.For<IUnit>();
        unit.Position.Returns(new HexPosition(new HexCoordinates(2, 0), HexDirection.Top));
        unit.CanHavePartialCover.Returns(true);

        var targetHex = new Hex(new HexCoordinates(1, 0));
        var hexPath = new List<LineOfSightHexInfo>
        {
            new() { Hex = targetHex, InterpolatedLosHeight = 2, InterveningFactor = 0 },
            new() { Hex = targetHex, InterpolatedLosHeight = 2, InterveningFactor = 0 }
        };

        var losResult = LineOfSightResult.Unblocked(
            new HexCoordinates(0, 0),
            new HexCoordinates(1, 0),
            hexPath: hexPath);

        // Act
        var result = _sut.HasPartialCover(unit, losResult);

        // Assert
        result.ShouldBeFalse();
    }

    [Fact]
    public void HasPartialCover_ReturnsFalse_WhenUnitCannotHavePartialCover()
    {
        // Arrange
        var unit = Substitute.For<IUnit>();
        unit.Position.Returns(new HexPosition(new HexCoordinates(1, 0), HexDirection.Top));
        unit.CanHavePartialCover.Returns(false);

        var targetHex = new Hex(new HexCoordinates(1, 0));
        var hexPath = new List<LineOfSightHexInfo>
        {
            new() { Hex = targetHex, InterpolatedLosHeight = 2, InterveningFactor = 0 },
            new() { Hex = targetHex, InterpolatedLosHeight = 2, InterveningFactor = 0 }
        };

        var losResult = LineOfSightResult.Unblocked(
            new HexCoordinates(0, 0),
            new HexCoordinates(1, 0),
            hexPath: hexPath);

        // Act
        var result = _sut.HasPartialCover(unit, losResult);

        // Assert
        result.ShouldBeFalse();
    }

    [Fact]
    public void HasPartialCover_ReturnsFalse_WhenOnlyOneHexInPath()
    {
        // Arrange
        var unit = Substitute.For<IUnit>();
        unit.Position.Returns(new HexPosition(new HexCoordinates(1, 0), HexDirection.Top));
        unit.CanHavePartialCover.Returns(true);

        var targetHex = new Hex(new HexCoordinates(1, 0));
        var hexPath = new List<LineOfSightHexInfo>
        {
            new() { Hex = targetHex, InterpolatedLosHeight = 2, InterveningFactor = 0 }
        };

        var losResult = LineOfSightResult.Unblocked(
            new HexCoordinates(0, 0),
            new HexCoordinates(1, 0),
            hexPath: hexPath);

        // Act
        var result = _sut.HasPartialCover(unit, losResult);

        // Assert
        result.ShouldBeFalse();
    }

    [Fact]
    public void HasPartialCover_ReturnsFalse_WhenAdjacentHexNotOneLevelHigher()
    {
        // Arrange
        var unit = Substitute.For<IUnit>();
        unit.Position.Returns(new HexPosition(new HexCoordinates(1, 0), HexDirection.Top));
        unit.CanHavePartialCover.Returns(true);

        var adjacentHex = new Hex(new HexCoordinates(0, 0), 1); // Level 1
        var targetHex = new Hex(new HexCoordinates(1, 0), 1);   // Level 1 - the same level, not +1

        var hexPath = new List<LineOfSightHexInfo>
        {
            new() { Hex = adjacentHex, InterpolatedLosHeight = 1.5, InterveningFactor = 0 },
            new() { Hex = targetHex, InterpolatedLosHeight = 2, InterveningFactor = 0 }
        };

        var losResult = LineOfSightResult.Unblocked(
            new HexCoordinates(0, 0),
            new HexCoordinates(1, 0),
            attackerLosLevel: 0,
            hexPath: hexPath);

        // Act
        var result = _sut.HasPartialCover(unit, losResult);

        // Assert
        result.ShouldBeFalse();
    }

    [Fact]
    public void HasPartialCover_ReturnsFalse_WhenTargetLevelLowerThanAttackerHeight()
    {
        // Arrange
        var unit = Substitute.For<IUnit>();
        unit.Position.Returns(new HexPosition(new HexCoordinates(1, 0), HexDirection.Top));
        unit.CanHavePartialCover.Returns(true);

        var adjacentHex = new Hex(new HexCoordinates(0, 0), 2); // Level 2
        var targetHex = new Hex(new HexCoordinates(1, 0), 1);   // Level 1

        var hexPath = new List<LineOfSightHexInfo>
        {
            new() { Hex = adjacentHex, InterpolatedLosHeight = 1.5, InterveningFactor = 0 },
            new() { Hex = targetHex, InterpolatedLosHeight = 2, InterveningFactor = 0 }
        };

        var losResult = LineOfSightResult.Unblocked(
            new HexCoordinates(0, 0),
            new HexCoordinates(1, 0),
            attackerLosLevel: 2, // Attacker height 2, target level 1 - target lower
            targetLosLevel: 1,
            hexPath: hexPath);

        // Act
        var result = _sut.HasPartialCover(unit, losResult);

        // Assert
        result.ShouldBeFalse();
    }

    [Fact]
    public void HasPartialCover_ReturnsTrue_WhenAllConditionsMet()
    {
        // Arrange
        var unit = Substitute.For<IUnit>();
        unit.Position.Returns(new HexPosition(new HexCoordinates(1, 0), HexDirection.Top));
        unit.CanHavePartialCover.Returns(true);

        var adjacentHex = new Hex(new HexCoordinates(0, 0), 2); // Level 2
        var targetHex = new Hex(new HexCoordinates(1, 0), 1);   // Level 1 (adjacent is +1 higher)

        var hexPath = new List<LineOfSightHexInfo>
        {
            new() { Hex = adjacentHex, InterpolatedLosHeight = 1.5, InterveningFactor = 0 },
            new() { Hex = targetHex, InterpolatedLosHeight = 2, InterveningFactor = 0 }
        };

        var losResult = LineOfSightResult.Unblocked(
            new HexCoordinates(0, 0),
            new HexCoordinates(1, 0),
            attackerLosLevel: 2, // Target height (2) = attacker height (2)
            targetLosLevel: 2,
            hexPath: hexPath);

        // Act
        var result = _sut.HasPartialCover(unit, losResult);

        // Assert
        result.ShouldBeTrue();
    }

    [Fact]
    public void HasPartialCover_ReturnsTrue_WhenTargetLevelHigherThanAttackerHeight()
    {
        // Arrange
        var unit = Substitute.For<IUnit>();
        unit.Position.Returns(new HexPosition(new HexCoordinates(1, 0), HexDirection.Top));
        unit.CanHavePartialCover.Returns(true);

        var adjacentHex = new Hex(new HexCoordinates(0, 0), 3); // Level 3
        var targetHex = new Hex(new HexCoordinates(1, 0), 2);   // Level 2 (adjacent is +1 higher)

        var hexPath = new List<LineOfSightHexInfo>
        {
            new() { Hex = adjacentHex, InterpolatedLosHeight = 2.5, InterveningFactor = 0 },
            new() { Hex = targetHex, InterpolatedLosHeight = 3, InterveningFactor = 0 }
        };

        var losResult = LineOfSightResult.Unblocked(
            new HexCoordinates(0, 0),
            new HexCoordinates(1, 0),
            attackerLosLevel: 2, 
            targetLosLevel: 3,
            hexPath: hexPath);

        // Act
        var result = _sut.HasPartialCover(unit, losResult);

        // Assert
        result.ShouldBeTrue();
    }

    [Fact]
    public void PartialCoverModifier_ReturnsExpectedValue()
    {
        var result = _sut.GetPartialCoverModifier();
        result.ShouldBe(1);
    }

    [Fact]
    public void HasPartialCover_ReturnsTrue_WhenUnitInDepth1WaterAndHeightGreaterThan1()
    {
        // Arrange
        var unit = Substitute.For<IUnit>();
        unit.Position.Returns(new HexPosition(new HexCoordinates(1, 0), HexDirection.Top));
        unit.CanHavePartialCover.Returns(true);
        unit.Height.Returns(2); // Height > 1

        var targetHex = new Hex(new HexCoordinates(1, 0), 1);
        // Add water terrain with height -1 (depth 1)
        targetHex.AddTerrain(new WaterTerrain(-1));

        var adjacentHex = new Hex(new HexCoordinates(0, 0), 1);

        var hexPath = new List<LineOfSightHexInfo>
        {
            new() { Hex = adjacentHex, InterpolatedLosHeight = 1.5, InterveningFactor = 0 },
            new() { Hex = targetHex, InterpolatedLosHeight = 2, InterveningFactor = 0 }
        };

        var losResult = LineOfSightResult.Unblocked(
            new HexCoordinates(0, 0),
            new HexCoordinates(1, 0),
            attackerLosLevel: 2,
            targetLosLevel: 2,
            hexPath: hexPath);

        // Act
        var result = _sut.HasPartialCover(unit, losResult);

        // Assert
        result.ShouldBeTrue();
    }

    [Fact]
    public void HasPartialCover_ReturnsFalse_WhenUnitInDepth1WaterAndHeight1OrLess()
    {
        // Arrange
        var unit = Substitute.For<IUnit>();
        unit.Position.Returns(new HexPosition(new HexCoordinates(1, 0), HexDirection.Top));
        unit.CanHavePartialCover.Returns(true);
        unit.Height.Returns(1); // Height <= 1

        var targetHex = new Hex(new HexCoordinates(1, 0), 1);
        // Add water terrain with height -1 (depth 1)
        targetHex.AddTerrain(new WaterTerrain(-1));

        var adjacentHex = new Hex(new HexCoordinates(0, 0), 1);

        var hexPath = new List<LineOfSightHexInfo>
        {
            new() { Hex = adjacentHex, InterpolatedLosHeight = 1.5, InterveningFactor = 0 },
            new() { Hex = targetHex, InterpolatedLosHeight = 1, InterveningFactor = 0 }
        };

        var losResult = LineOfSightResult.Unblocked(
            new HexCoordinates(0, 0),
            new HexCoordinates(1, 0),
            attackerLosLevel: 2,
            targetLosLevel: 1,
            hexPath: hexPath);

        // Act
        var result = _sut.HasPartialCover(unit, losResult);

        // Assert
        result.ShouldBeFalse();
    }

    [Fact]
    public void HasPartialCover_ReturnsFalse_WhenUnitInWaterDepthNotMinus1()
    {
        // Arrange
        var unit = Substitute.For<IUnit>();
        unit.Position.Returns(new HexPosition(new HexCoordinates(1, 0), HexDirection.Top));
        unit.CanHavePartialCover.Returns(true);
        unit.Height.Returns(2);

        var targetHex = new Hex(new HexCoordinates(1, 0), 1);
        // Add water terrain with height 0 (depth 2, not depth 1)
        targetHex.AddTerrain(new WaterTerrain(0));
        
        var adjacentHex = new Hex(new HexCoordinates(0, 0), 1);
        
        var hexPath = new List<LineOfSightHexInfo>
        {
            new() { Hex = adjacentHex, InterpolatedLosHeight = 1.5, InterveningFactor = 0 },
            new() { Hex = targetHex, InterpolatedLosHeight = 2, InterveningFactor = 0 }
        };

        var losResult = LineOfSightResult.Unblocked(
            new HexCoordinates(0, 0),
            new HexCoordinates(1, 0),
            attackerLosLevel: 2,
            targetLosLevel: 2,
            hexPath: hexPath);

        // Act
        var result = _sut.HasPartialCover(unit, losResult);

        // Assert
        result.ShouldBeFalse();
    }
    
    [Theory]
    [InlineData(PartLocation.LeftLeg)]
    [InlineData(PartLocation.RightLeg)]
    public void CanLocationBeCoveredByPartialCover_ReturnsTrue_ForLegLocations(PartLocation location)
    {
        // Act
        var result = _sut.CanPartBeCovered(location);

        // Assert
        result.ShouldBeTrue();
    }

    [Theory]
    [InlineData(PartLocation.Head)]
    [InlineData(PartLocation.CenterTorso)]
    [InlineData(PartLocation.LeftTorso)]
    [InlineData(PartLocation.RightTorso)]
    [InlineData(PartLocation.LeftArm)]
    [InlineData(PartLocation.RightArm)]
    public void CanLocationBeCoveredByPartialCover_ReturnsFalse_ForNonLegLocations(PartLocation location)
    {
        // Act
        var result = _sut.CanPartBeCovered(location);

        // Assert
        result.ShouldBeFalse();
    }

    [Theory]
    [InlineData(1, -1)] // Depth 1: -1 modifier
    [InlineData(2, 0)]  // Depth 2: 0 modifier
    [InlineData(3, 1)]  // Depth 3: +1 modifier
    [InlineData(4, 1)]  // Depth 4: +1 modifier
    [InlineData(5, 1)]  // Depth 5: +1 modifier
    [InlineData(10, 1)] // Depth 10: +1 modifier
    public void GetWaterDepthModifier_ShouldReturnExpectedValues(int waterDepth, int expectedModifier)
    {
        // Act
        var result = _sut.GetWaterDepthModifier(waterDepth);

        // Assert
        result.ShouldBe(expectedModifier);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(0)]
    public void GetWaterDepthModifier_ThrowsException_ForInvalidWaterDepth(int waterDepth)
    {
        Should.Throw<ArgumentOutOfRangeException>(() => 
            _sut.GetWaterDepthModifier(waterDepth));
    }

    [Fact]
    public void CalculateFallingDamageInWater_ThrowsException_ForNegativeLevelsFallen()
    {
        Should.Throw<ArgumentOutOfRangeException>(() =>
            _sut.CalculateFallingDamageInWater(2, -1, 1));
    }

    [Theory]
    // Fall contained in the water column (entry falls, falls in place of a submerged unit):
    // single bottom impact, halved and rounded down
    [InlineData(2, 0, 1, 1)]  // 20-ton in depth 1 water, 0 levels: 2 * 1 / 2 = 1
    [InlineData(5, 0, 1, 2)]  // 50-ton in depth 1 water, 0 levels: 5 * 1 / 2 = 2
    [InlineData(6, 0, 1, 3)]  // 55-ton in depth 1 water, 0 levels: 6 * 1 / 2 = 3
    [InlineData(2, 1, 1, 2)]  // 20-ton, 1 level in depth 1 water: 2 * 2 / 2 = 2
    [InlineData(5, 1, 2, 5)]  // 50-ton, 1 level in depth 2 water: 5 * 2 / 2 = 5
    [InlineData(5, 2, 2, 7)]  // 50-ton, 2 levels in depth 2 water: 5 * 3 / 2 = 7
    [InlineData(5, 0, 3, 2)]  // 50-ton in depth 3 water, 0 levels: 5 * 1 / 2 = 2
    // Fall starting above the water surface: surface impact (halved) + bottom impact (halved)
    [InlineData(5, 3, 2, 12)] // surface: 5 * 2 / 2 = 5, bottom: 5 * 3 / 2 = 7
    [InlineData(5, 4, 1, 15)] // surface: 5 * 4 / 2 = 10, bottom: 5 * 2 / 2 = 5
    [InlineData(5, 4, 3, 15)] // surface: 5 * 2 / 2 = 5, bottom: 5 * 4 / 2 = 10
    public void CalculateFallingDamageInWater_CalculatesTotalDamageCorrectly(
        int perLevelDamage,
        int levelsFallen,
        int waterDepth,
        int expectedDamage)
    {
        // Act
        var result = _sut.CalculateFallingDamageInWater(perLevelDamage, levelsFallen, waterDepth);

        // Assert
        result.ShouldBe(expectedDamage);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(0)]
    public void CalculateFallingDamageInWater_ThrowsException_ForInvalidWaterDepth(int waterDepth)
    {
        Should.Throw<ArgumentOutOfRangeException>(() =>
                _sut.CalculateFallingDamageInWater(2, 1, waterDepth));
    }

    [Theory]
    [InlineData(0, -1)]   // 0-2 hexes: -1
    [InlineData(1, -1)]
    [InlineData(2, -1)]
    [InlineData(3, 0)]    // 3-4 hexes: 0
    [InlineData(4, 0)]
    [InlineData(5, 1)]    // 5-7 hexes: +1
    [InlineData(6, 1)]
    [InlineData(7, 1)]
    [InlineData(8, 2)]    // 8-10 hexes: +2
    [InlineData(9, 2)]
    [InlineData(10, 2)]
    [InlineData(11, 4)]   // 11-17 hexes: +4
    [InlineData(14, 4)]
    [InlineData(17, 4)]
    [InlineData(18, 5)]   // 18-24 hexes: +5
    [InlineData(20, 5)]
    [InlineData(24, 5)]
    [InlineData(25, 6)]   // 25+ hexes: +6
    [InlineData(30, 6)]
    [InlineData(50, 6)]
    public void GetSkidModifier_ShouldReturnExpectedValues(int hexesMoved, int expectedModifier)
    {
        var result = _sut.GetSkidModifier(hexesMoved);

        result.ShouldBe(expectedModifier);
    }

    [Theory]
    [InlineData(1, -2)]   // adjacent hex: -2
    [InlineData(2, 1)]    // all other hexes: +1
    [InlineData(3, 1)]
    [InlineData(10, 1)]
    public void GetProneTargetModifier_ShouldReturnExpectedValues(int distance, int expectedModifier)
    {
        var result = _sut.GetProneTargetModifier(distance);

        result.ShouldBe(expectedModifier);
    }

    [Fact]
    public void GetDfaFallConstants_ShouldMatchTotalWarfare()
    {
        _sut.GetDfaFallLevels().ShouldBe(2);
        _sut.GetDfaFallFacingRoll().ShouldBe(4);
        _sut.GetAttackDirectionAfterFall(4).ShouldBe(HitDirection.Rear);
        _sut.RequiresPilotingSkillRoll(PilotingSkillRollType.DfaFall).ShouldBeFalse();
    }

    [Fact]
    public void GetDfaReplacementTargetModifier_ReturnsOne()
    {
        _sut.GetDfaReplacementTargetModifier().ShouldBe(1);
    }

    [Fact]
    public void DfaPsrModifiers_ShouldBePlusTwoAndPlusFour()
    {
        _sut.GetPilotingSkillRollModifier(PilotingSkillRollType.DfaTargetImpact).ShouldBe(2);
        _sut.GetPilotingSkillRollModifier(PilotingSkillRollType.DfaAttackerImpact).ShouldBe(4);
    }

    [Fact]
    public void GetPhysicalAttackPsrRequirements_ForADfaMiss_ShouldBeEmpty()
    {
        _sut.GetPhysicalAttackPsrRequirements(PhysicalAttackType.DFA, false).ShouldBeEmpty();
    }

    [Fact]
    public void GetPhysicalAttackPsrRequirements_ForADfaHit_ShouldRequireBothRolls()
    {
        _sut.GetPhysicalAttackPsrRequirements(PhysicalAttackType.DFA, true).ShouldBe(
        [
            new PhysicalAttackPsrRequirement(
                PhysicalAttackParticipant.Target,
                PilotingSkillRollType.DfaTargetImpact),
            new PhysicalAttackPsrRequirement(
                PhysicalAttackParticipant.Attacker,
                PilotingSkillRollType.DfaAttackerImpact)
        ]);
    }
}