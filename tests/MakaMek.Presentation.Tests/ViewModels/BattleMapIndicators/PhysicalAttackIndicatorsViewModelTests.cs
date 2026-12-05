using NSubstitute;
using Sanet.MakaMek.Core.Data.Game;
using Sanet.MakaMek.Core.Data.Game.Commands.Server;
using Sanet.MakaMek.Core.Data.Game.Mechanics.PhysicalAttacks;
using Sanet.MakaMek.Core.Models.Game;
using Sanet.MakaMek.Core.Models.Game.Dice;
using Sanet.MakaMek.Core.Models.Game.Players;
using Sanet.MakaMek.Core.Models.Units;
using Sanet.MakaMek.Map.Models;
using Sanet.MakaMek.Presentation.ViewModels.BattleMapIndicators;
using Shouldly;

namespace Sanet.MakaMek.Presentation.Tests.ViewModels.BattleMapIndicators;

public class PhysicalAttackIndicatorsViewModelTests
{
    private readonly PhysicalAttackIndicatorsViewModel _sut = new();

    [Fact]
    public void Upsert_AddsOneBadgePerAttackerAndReplacesARepeatedDeclaration()
    {
        // Arrange
        var attacker = CreateUnit();
        var firstTarget = CreateUnit(q: 1);
        var secondTarget = CreateUnit(q: 0, r: 1);

        // Act
        _sut.Upsert(attacker, firstTarget, Declaration(PhysicalAttackType.Punch, firstTarget,
            PartLocation.LeftArm));
        _sut.Upsert(attacker, secondTarget, Declaration(PhysicalAttackType.Punch, secondTarget,
            PartLocation.RightArm));

        // Assert
        var indicator = _sut.Indicators.ShouldHaveSingleItem();
        indicator.AttackerId.ShouldBe(attacker.Id);
        indicator.TargetId.ShouldBe(secondTarget.Id);
        indicator.PendingLimbs.ShouldBe([PartLocation.RightArm]);
    }

    [Fact]
    public void ApplyResolution_RemovesOneLimbPerResolution()
    {
        // Arrange
        var attacker = CreateUnit();
        var target = CreateUnit(q: 1);
        _sut.Upsert(attacker, target, Declaration(PhysicalAttackType.Punch, target,
            PartLocation.LeftArm, PartLocation.RightArm));

        // Act
        _sut.ApplyResolution(Resolution(attacker, target, PhysicalAttackType.Punch,
            PartLocation.LeftArm));

        // Assert
        _sut.Indicators.ShouldHaveSingleItem().PendingLimbs.ShouldBe([PartLocation.RightArm]);

        // Act
        _sut.ApplyResolution(Resolution(attacker, target, PhysicalAttackType.Punch,
            PartLocation.RightArm));

        // Assert
        _sut.Indicators.ShouldBeEmpty();
    }

    [Fact]
    public void ApplyResolution_RemovesAPairedArmAttackInOneGo()
    {
        // Arrange
        var attacker = CreateUnit();
        var target = CreateUnit(q: 1);
        _sut.Upsert(attacker, target, Declaration(PhysicalAttackType.Push, target,
            PartLocation.LeftArm, PartLocation.RightArm));

        // Act
        _sut.ApplyResolution(Resolution(attacker, target, PhysicalAttackType.Push,
            PartLocation.LeftArm));

        // Assert
        _sut.Indicators.ShouldBeEmpty();
    }

    [Fact]
    public void ApplyResolution_RemovesAChargeInOneGo()
    {
        // Arrange
        var attacker = CreateUnit();
        var target = CreateUnit(q: 1);
        _sut.Upsert(attacker, target, Declaration(PhysicalAttackType.Charge, target));

        // Act
        _sut.ApplyResolution(Resolution(attacker, target, PhysicalAttackType.Charge, null));

        // Assert
        _sut.Indicators.ShouldBeEmpty();
    }

    [Fact]
    public void ApplyResolution_MatchesTheDeclaredTargetOfAReplacementCharge()
    {
        // Arrange
        var attacker = CreateUnit();
        var declaredTarget = CreateUnit(q: 1);
        var replacementTarget = CreateUnit(q: 1);
        _sut.Upsert(attacker, declaredTarget, Declaration(PhysicalAttackType.Charge, declaredTarget));

        // Act
        _sut.ApplyResolution(Resolution(attacker, replacementTarget, PhysicalAttackType.Charge, null,
            originalTargetId: declaredTarget.Id));

        // Assert
        _sut.Indicators.ShouldBeEmpty();
    }

    [Fact]
    public void ApplyResolution_MatchesTheDeclaredTargetOfAReplacementDfa()
    {
        // Arrange
        var attacker = CreateUnit();
        var declaredTarget = CreateUnit(q: 1);
        var replacementTarget = CreateUnit(q: 1);
        _sut.Upsert(attacker, declaredTarget, Declaration(PhysicalAttackType.DFA, declaredTarget));

        // Act
        _sut.ApplyResolution(Resolution(attacker, replacementTarget, PhysicalAttackType.DFA, null,
            originalTargetId: declaredTarget.Id));

        // Assert
        _sut.Indicators.ShouldBeEmpty();
    }

    [Fact]
    public void ApplyResolution_RemovesTheBadgeOnAMiss()
    {
        // Arrange
        var attacker = CreateUnit();
        var target = CreateUnit(q: 1);
        _sut.Upsert(attacker, target, Declaration(PhysicalAttackType.Kick, target,
            PartLocation.LeftLeg));

        // Act
        _sut.ApplyResolution(Resolution(attacker, target, PhysicalAttackType.Kick,
            PartLocation.LeftLeg, isHit: false));

        // Assert
        _sut.Indicators.ShouldBeEmpty();
    }

    [Fact]
    public void ApplyResolution_IgnoresAnAlreadyResolvedLimb()
    {
        // Arrange
        var attacker = CreateUnit();
        var target = CreateUnit(q: 1);
        _sut.Upsert(attacker, target, Declaration(PhysicalAttackType.Punch, target,
            PartLocation.LeftArm, PartLocation.RightArm));
        _sut.ApplyResolution(Resolution(attacker, target, PhysicalAttackType.Punch,
            PartLocation.LeftArm));
        var notifications = 0;
        _sut.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName == nameof(PhysicalAttackIndicatorsViewModel.Indicators))
                notifications++;
        };

        // Act
        _sut.ApplyResolution(Resolution(attacker, target, PhysicalAttackType.Punch,
            PartLocation.LeftArm));

        // Assert
        _sut.Indicators.ShouldHaveSingleItem().PendingLimbs.ShouldBe([PartLocation.RightArm]);
        notifications.ShouldBe(0);
    }

    [Fact]
    public void RemoveVoided_DropsAMovementAttackTheAttackerNoLongerHolds()
    {
        // Arrange
        var attacker = CreateUnit(hasPendingMovementAttack: false);
        var target = CreateUnit(q: 1);
        _sut.Upsert(attacker, target, Declaration(PhysicalAttackType.Charge, target));
        var game = CreateGame(attacker, target);

        // Act
        _sut.RemoveVoided(game);

        // Assert
        _sut.Indicators.ShouldBeEmpty();
    }

    [Fact]
    public void RemoveVoided_KeepsAMovementAttackThatIsStillPending()
    {
        // Arrange
        var attacker = CreateUnit(hasPendingMovementAttack: true);
        var target = CreateUnit(q: 1);
        _sut.Upsert(attacker, target, Declaration(PhysicalAttackType.Charge, target));
        var game = CreateGame(attacker, target);

        // Act
        _sut.RemoveVoided(game);

        // Assert
        _sut.Indicators.ShouldHaveSingleItem();
    }

    [Fact]
    public void RemoveVoided_DropsABadgeWhoseAttackerIsUnknown()
    {
        // Arrange
        var attacker = CreateUnit();
        var target = CreateUnit(q: 1);
        _sut.Upsert(attacker, target, Declaration(PhysicalAttackType.Charge, target));

        // Act
        _sut.RemoveVoided(CreateGame(target));

        // Assert
        _sut.Indicators.ShouldBeEmpty();
    }

    [Fact]
    public void Upsert_IgnoresAnAttackerWithoutAnOwner()
    {
        // Arrange
        var attacker = CreateUnit(hasOwner: false);
        var target = CreateUnit(q: 1);

        // Act
        _sut.Upsert(attacker, target, Declaration(PhysicalAttackType.Punch, target,
            PartLocation.LeftArm));

        // Assert
        _sut.Indicators.ShouldBeNull();
    }

    [Fact]
    public void Upsert_IgnoresAnUndeployedAttacker()
    {
        // Arrange
        var attacker = CreateUnit(isDeployed: false);
        var target = CreateUnit(q: 1);

        // Act
        _sut.Upsert(attacker, target, Declaration(PhysicalAttackType.Punch, target,
            PartLocation.LeftArm));

        // Assert
        _sut.Indicators.ShouldBeNull();
    }

    [Fact]
    public void Upsert_IgnoresAnUndeployedTarget()
    {
        // Arrange
        var attacker = CreateUnit();
        var target = CreateUnit(q: 1, isDeployed: false);

        // Act
        _sut.Upsert(attacker, target, Declaration(PhysicalAttackType.Punch, target,
            PartLocation.LeftArm));

        // Assert
        _sut.Indicators.ShouldBeNull();
    }

    [Fact]
    public void RemoveVoided_KeepsBadgesForNonMovementAttacks()
    {
        // Arrange
        var chargeAttacker = CreateUnit(hasPendingMovementAttack: false);
        var punchAttacker = CreateUnit(hasPendingMovementAttack: false);
        var target = CreateUnit(q: 1);
        _sut.Upsert(chargeAttacker, target, Declaration(PhysicalAttackType.Charge, target));
        _sut.Upsert(punchAttacker, target, Declaration(PhysicalAttackType.Punch, target,
            PartLocation.LeftArm));
        var game = CreateGame(chargeAttacker, punchAttacker, target);

        // Act
        _sut.RemoveVoided(game);

        // Assert
        _sut.Indicators.ShouldHaveSingleItem().AttackerId.ShouldBe(punchAttacker.Id);
    }

    [Fact]
    public void ApplyResolution_FallsBackToLimbRemovalForAnAttackWithoutADefinition()
    {
        // Arrange
        const PhysicalAttackType unsupportedAttack = (PhysicalAttackType)int.MaxValue;
        var attacker = CreateUnit();
        var target = CreateUnit(q: 1);
        _sut.Upsert(attacker, target, Declaration(unsupportedAttack, target,
            PartLocation.LeftArm));

        // Act
        _sut.ApplyResolution(Resolution(attacker, target, unsupportedAttack,
            PartLocation.LeftArm));

        // Assert
        _sut.Indicators.ShouldBeEmpty();
    }

    [Fact]
    public void Clear_DoesNothingWhenThereAreNoIndicators()
    {
        // Act
        _sut.Clear();

        // Assert
        _sut.Indicators.ShouldBeNull();
    }

    [Fact]
    public void Clear_RemovesEveryIndicator()
    {
        // Arrange
        var attacker = CreateUnit();
        var target = CreateUnit(q: 1);
        _sut.Upsert(attacker, target, Declaration(PhysicalAttackType.Punch, target,
            PartLocation.LeftArm));

        // Act
        _sut.Clear();

        // Assert
        _sut.Indicators.ShouldBeEmpty();
    }

    [Fact]
    public void Mutations_RaiseIndicatorsPropertyChanged()
    {
        // Arrange
        var attacker = CreateUnit();
        var target = CreateUnit(q: 1);
        var notifications = 0;
        _sut.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName == nameof(PhysicalAttackIndicatorsViewModel.Indicators))
                notifications++;
        };

        // Act
        _sut.Upsert(attacker, target, Declaration(PhysicalAttackType.Punch, target,
            PartLocation.LeftArm));
        _sut.ApplyResolution(Resolution(attacker, target, PhysicalAttackType.Punch,
            PartLocation.LeftArm));
        _sut.Clear();

        // Assert
        notifications.ShouldBe(2);
    }

    private static PhysicalAttackDeclarationData Declaration(
        PhysicalAttackType attackType,
        IUnit target,
        params PartLocation[] limbs) => new()
    {
        AttackType = attackType,
        AttackerLimbs = limbs,
        TargetId = target.Id
    };

    private static PhysicalAttackResolutionCommand Resolution(
        IUnit attacker,
        IUnit target,
        PhysicalAttackType attackType,
        PartLocation? limb,
        bool isHit = true,
        Guid? originalTargetId = null)
    {
        var resolution = new PhysicalAttackResolutionData(
            attackType,
            limb,
            2,
            new AttackResolutionData(
                ToHitNumber: 7,
                AttackRoll: [new DiceResult(1), new DiceResult(6)],
                IsHit: isHit,
                AttackDirection: HitDirection.Front,
                ExternalHeat: 0),
            []);

        if (attackType == PhysicalAttackType.Charge)
        {
            resolution = resolution with
            {
                Charge = new ChargeResolutionData(
                    ChargeOutcome.Hit,
                    1,
                    originalTargetId is not null,
                    originalTargetId ?? target.Id)
            };
        }
        else if (attackType == PhysicalAttackType.DFA)
        {
            resolution = resolution with
            {
                Dfa = new DfaResolutionData(
                    DfaOutcome.Hit,
                    OriginalTargetId: originalTargetId ?? target.Id,
                    IsReplacementTarget: originalTargetId is not null)
            };
        }

        return new PhysicalAttackResolutionCommand
        {
            ResolutionId = Guid.NewGuid(),
            GameOriginId = Guid.NewGuid(),
            PlayerId = attacker.Owner?.Id ?? Guid.NewGuid(),
            AttackerId = attacker.Id,
            TargetId = target.Id,
            ResolutionData = resolution
        };
    }

    private static IUnit CreateUnit(
        string tint = "#FF0000",
        int q = 0,
        int r = 0,
        bool hasPendingMovementAttack = false,
        bool hasOwner = true,
        bool isDeployed = true)
    {
        var owner = Substitute.For<IPlayer>();
        owner.Tint.Returns(tint);
        var unit = Substitute.For<IUnit>();
        unit.Id.Returns(Guid.NewGuid());
        unit.Position.Returns(isDeployed
            ? new HexPosition(new HexCoordinates(q, r), HexDirection.Top)
            : null);
        unit.Owner.Returns(hasOwner ? owner : null);
        unit.HasPendingMovementAttack.Returns(hasPendingMovementAttack);
        return unit;
    }

    private static IClientGame CreateGame(params IUnit[] units)
    {
        var players = units.Select(unit =>
        {
            var player = Substitute.For<IPlayer>();
            player.Units.Returns(new List<IUnit> { unit });
            return player;
        }).ToList();
        var game = Substitute.For<IClientGame>();
        game.Players.Returns(players);
        return game;
    }
}
