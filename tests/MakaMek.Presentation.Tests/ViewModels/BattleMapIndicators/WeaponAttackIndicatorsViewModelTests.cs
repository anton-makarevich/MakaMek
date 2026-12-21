using NSubstitute;
using Sanet.Localization;
using Sanet.MakaMek.Core.Data.Game;
using Sanet.MakaMek.Core.Data.Game.Commands.Client;
using Sanet.MakaMek.Core.Data.Game.Commands.Server;
using Sanet.MakaMek.Core.Data.Units.Components;
using Sanet.MakaMek.Core.Models.Game;
using Sanet.MakaMek.Core.Models.Game.Dice;
using Sanet.MakaMek.Core.Models.Game.Players;
using Sanet.MakaMek.Core.Models.Game.Rules;
using Sanet.MakaMek.Core.Models.Units;
using Sanet.MakaMek.Core.Models.Units.Components.Weapons;
using Sanet.MakaMek.Core.Models.Units.Mechs;
using Sanet.MakaMek.Core.Tests.Utils;
using Sanet.MakaMek.Core.Utils;
using Sanet.MakaMek.Map.Models;
using Sanet.MakaMek.Presentation.ViewModels.BattleMapIndicators;
using Sanet.MakaMek.Presentation.ViewModels.Wrappers;
using Shouldly;

namespace Sanet.MakaMek.Presentation.Tests.ViewModels.BattleMapIndicators;

public class WeaponAttackIndicatorsViewModelTests
{
    private readonly WeaponAttackIndicatorsViewModel _sut = new();
    private readonly Player _attackerPlayer =
        new(Guid.NewGuid(), "Attacker", PlayerControlType.Human, "#FF0000");

    [Fact]
    public void AddDeclaration_CreatesOneIndicatorPerWeaponAssignment()
    {
        // Arrange
        var attacker = CreateMech(weaponLocation: PartLocation.LeftTorso);
        _attackerPlayer.AddUnit(attacker);
        var target = CreateMech();
        var targetPlayer = CreatePlayerWith(target);
        var game = CreateGame(_attackerPlayer, targetPlayer);

        // Act
        _sut.AddDeclaration(game, Declaration(_attackerPlayer.Id, attacker.Id,
            WeaponTarget(target.Id, PartLocation.LeftTorso)));

        // Assert
        var indicator = _sut.Indicators.ShouldHaveSingleItem();
        indicator.AttackerId.ShouldBe(attacker.Id);
        indicator.TargetId.ShouldBe(target.Id);
        indicator.From.ShouldBe(attacker.Position!.Coordinates);
        indicator.To.ShouldBe(target.Position!.Coordinates);
        indicator.AttackerTint.ShouldBe("#FF0000");
        indicator.LineOffset.ShouldBe(5);
        indicator.Weapon.ShouldBe(attacker.GetMountedComponentAtLocation<Weapon>(PartLocation.LeftTorso, 1));
        indicator.Key.ShouldBe(new WeaponAttackIndicatorKey(
            attacker.Id, target.Id, PartLocation.LeftTorso, 1));
    }

    [Fact]
    public void AddDeclaration_AccumulatesAcrossDeclarations()
    {
        // Arrange
        var attacker = CreateMech(weaponLocation: PartLocation.LeftTorso);
        _attackerPlayer.AddUnit(attacker);
        var firstTarget = CreateMech(q: 1, r: 0);
        var secondTarget = CreateMech(q: 0, r: 1);
        var game = CreateGame(_attackerPlayer, CreatePlayerWith(firstTarget), CreatePlayerWith(secondTarget));

        // Act
        _sut.AddDeclaration(game, Declaration(_attackerPlayer.Id, attacker.Id,
            WeaponTarget(firstTarget.Id, PartLocation.LeftTorso)));
        _sut.AddDeclaration(game, Declaration(_attackerPlayer.Id, attacker.Id,
            WeaponTarget(secondTarget.Id, PartLocation.LeftTorso)));

        // Assert
        _sut.Indicators!.Count.ShouldBe(2);
    }

    [Fact]
    public void AddDeclaration_IncrementsTheOffsetPerTarget()
    {
        // Arrange
        var attacker = CreateMech(weaponLocation: PartLocation.LeftTorso);
        _attackerPlayer.AddUnit(attacker);
        var target = CreateMech(q: 1, r: 0);
        var game = CreateGame(_attackerPlayer, CreatePlayerWith(target));

        // Act
        _sut.AddDeclaration(game, Declaration(_attackerPlayer.Id, attacker.Id,
            WeaponTarget(target.Id, PartLocation.LeftTorso),
            WeaponTarget(target.Id, PartLocation.LeftTorso)));

        // Assert
        _sut.Indicators!.Select(indicator => indicator.LineOffset).ShouldBe([5, 10]);
    }

    [Fact]
    public void AddDeclaration_IgnoresAMissingAttacker()
    {
        // Arrange
        var target = CreateMech(q: 1, r: 0);
        var game = CreateGame(_attackerPlayer, CreatePlayerWith(target));

        // Act
        _sut.AddDeclaration(game, Declaration(_attackerPlayer.Id, Guid.NewGuid(),
            WeaponTarget(target.Id, PartLocation.LeftTorso)));

        // Assert
        _sut.Indicators.ShouldBeNull();
    }

    [Fact]
    public void AddDeclaration_IgnoresAnAttackerWithoutAnOwner()
    {
        // Arrange
        var attacker = Substitute.For<IUnit>();
        attacker.Id.Returns(Guid.NewGuid());
        attacker.Position.Returns(new HexPosition(new HexCoordinates(0, 0), HexDirection.Top));
        attacker.Owner.Returns((IPlayer?)null);
        var attackerPlayer = Substitute.For<IPlayer>();
        attackerPlayer.Units.Returns(new List<IUnit> { attacker });
        var target = CreateMech(q: 1, r: 0);
        var game = CreateGame(attackerPlayer, CreatePlayerWith(target));

        // Act
        _sut.AddDeclaration(game, Declaration(_attackerPlayer.Id, attacker.Id,
            WeaponTarget(target.Id, PartLocation.LeftTorso)));

        // Assert
        _sut.Indicators.ShouldBeNull();
    }

    [Fact]
    public void AddDeclaration_ThrowsWhenTheTargetIsMissing()
    {
        // Arrange
        var attacker = CreateMech(weaponLocation: PartLocation.LeftTorso);
        _attackerPlayer.AddUnit(attacker);
        var game = CreateGame(_attackerPlayer);

        // Act & Assert
        Should.Throw<InvalidOperationException>(() => _sut.AddDeclaration(game,
            Declaration(_attackerPlayer.Id, attacker.Id,
                WeaponTarget(Guid.NewGuid(), PartLocation.LeftTorso))));
    }

    [Fact]
    public void AddDeclaration_ThrowsWhenTheTargetIsNotDeployed()
    {
        // Arrange
        var attacker = CreateMech(weaponLocation: PartLocation.LeftTorso);
        _attackerPlayer.AddUnit(attacker);
        var target = CreateMech(q: 1, r: 0, deploy: false);
        var game = CreateGame(_attackerPlayer, CreatePlayerWith(target));

        // Act & Assert
        Should.Throw<InvalidOperationException>(() => _sut.AddDeclaration(game,
            Declaration(_attackerPlayer.Id, attacker.Id,
                WeaponTarget(target.Id, PartLocation.LeftTorso))));
    }

    [Fact]
    public void AddDeclaration_ThrowsWhenTheWeaponIsNotMounted()
    {
        // Arrange
        var attacker = CreateMech();
        _attackerPlayer.AddUnit(attacker);
        var target = CreateMech(q: 1, r: 0);
        var game = CreateGame(_attackerPlayer, CreatePlayerWith(target));

        // Act & Assert
        Should.Throw<InvalidOperationException>(() => _sut.AddDeclaration(game,
            Declaration(_attackerPlayer.Id, attacker.Id,
                WeaponTarget(target.Id, PartLocation.LeftTorso))));
    }

    [Fact]
    public void RemoveResolution_DoesNotNotifyWhenNothingMatches()
    {
        // Arrange
        var attacker = CreateMech(weaponLocation: PartLocation.LeftTorso);
        _attackerPlayer.AddUnit(attacker);
        var target = CreateMech(q: 1, r: 0);
        var game = CreateGame(_attackerPlayer, CreatePlayerWith(target));
        _sut.AddDeclaration(game, Declaration(_attackerPlayer.Id, attacker.Id,
            WeaponTarget(target.Id, PartLocation.LeftTorso)));
        var notifications = 0;
        _sut.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName == nameof(WeaponAttackIndicatorsViewModel.Indicators))
                notifications++;
        };

        // Act
        _sut.RemoveResolution(Resolution(attacker.Id, target.Id, PartLocation.RightTorso));

        // Assert
        _sut.Indicators.ShouldHaveSingleItem();
        notifications.ShouldBe(0);
    }

    [Fact]
    public void RemoveResolution_RemovesOnlyTheMatchingAttackerTargetAndSlot()
    {
        // Arrange
        var attacker = CreateMech(weaponLocation: PartLocation.LeftTorso);
        _attackerPlayer.AddUnit(attacker);
        var otherAttackerPlayer =
            new Player(Guid.NewGuid(), "Other", PlayerControlType.Human, "#00FF00");
        var otherAttacker = CreateMech(weaponLocation: PartLocation.LeftTorso);
        otherAttackerPlayer.AddUnit(otherAttacker);
        var target = CreateMech(q: 1, r: 0);
        var game = CreateGame(_attackerPlayer, otherAttackerPlayer, CreatePlayerWith(target));

        _sut.AddDeclaration(game, Declaration(_attackerPlayer.Id, attacker.Id,
            WeaponTarget(target.Id, PartLocation.LeftTorso)));
        _sut.AddDeclaration(game, Declaration(otherAttackerPlayer.Id, otherAttacker.Id,
            WeaponTarget(target.Id, PartLocation.LeftTorso)));

        // Act
        _sut.RemoveResolution(Resolution(attacker.Id, target.Id, PartLocation.LeftTorso));

        // Assert
        _sut.Indicators.ShouldHaveSingleItem().AttackerId.ShouldBe(otherAttacker.Id);
    }

    [Fact]
    public void RemoveResolution_LeavesIndicatorsForAnotherTarget()
    {
        // Arrange
        var attacker = CreateMech(weaponLocation: PartLocation.LeftTorso);
        _attackerPlayer.AddUnit(attacker);
        var firstTarget = CreateMech(q: 1, r: 0);
        var secondTarget = CreateMech(q: 0, r: 1);
        var game = CreateGame(_attackerPlayer, CreatePlayerWith(firstTarget), CreatePlayerWith(secondTarget));

        _sut.AddDeclaration(game, Declaration(_attackerPlayer.Id, attacker.Id,
            WeaponTarget(firstTarget.Id, PartLocation.LeftTorso)));
        _sut.AddDeclaration(game, Declaration(_attackerPlayer.Id, attacker.Id,
            WeaponTarget(secondTarget.Id, PartLocation.LeftTorso)));

        // Act
        _sut.RemoveResolution(Resolution(attacker.Id, secondTarget.Id, PartLocation.LeftTorso));

        // Assert
        _sut.Indicators.ShouldHaveSingleItem().TargetId.ShouldBe(firstTarget.Id);
    }

    [Fact]
    public void RemoveResolution_IgnoresAnEmptyAssignment()
    {
        // Arrange
        var attacker = CreateMech(weaponLocation: PartLocation.LeftTorso);
        _attackerPlayer.AddUnit(attacker);
        var target = CreateMech(q: 1, r: 0);
        var game = CreateGame(_attackerPlayer, CreatePlayerWith(target));
        _sut.AddDeclaration(game, Declaration(_attackerPlayer.Id, attacker.Id,
            WeaponTarget(target.Id, PartLocation.LeftTorso)));

        // Act
        _sut.RemoveResolution(Resolution(attacker.Id, target.Id, PartLocation.LeftTorso) with
        {
            WeaponData = new ComponentData { Type = MakaMekComponent.MediumLaser, Assignments = [] }
        });

        // Assert
        _sut.Indicators.ShouldHaveSingleItem();
    }

    [Fact]
    public void Clear_RemovesEveryIndicator()
    {
        // Arrange
        var attacker = CreateMech(weaponLocation: PartLocation.LeftTorso);
        _attackerPlayer.AddUnit(attacker);
        var target = CreateMech(q: 1, r: 0);
        var game = CreateGame(_attackerPlayer, CreatePlayerWith(target));
        _sut.AddDeclaration(game, Declaration(_attackerPlayer.Id, attacker.Id,
            WeaponTarget(target.Id, PartLocation.LeftTorso)));

        // Act
        _sut.Clear();

        // Assert
        _sut.Indicators.ShouldBeEmpty();
    }

    private static WeaponTargetData WeaponTarget(Guid targetId, PartLocation location) => new()
    {
        TargetId = targetId,
        IsPrimaryTarget = true,
        Weapon = new ComponentData
        {
            Type = MakaMekComponent.MediumLaser,
            Assignments = [new LocationSlotAssignment(location, 1, 1)]
        }
    };

    private static WeaponAttackDeclarationCommand Declaration(
        Guid playerId,
        Guid attackerId,
        params WeaponTargetData[] targets) => new()
    {
        PlayerId = playerId,
        UnitId = attackerId,
        WeaponTargets = targets.ToList(),
        GameOriginId = Guid.NewGuid()
    };

    private static WeaponAttackResolutionCommand Resolution(
        Guid attackerId,
        Guid targetId,
        PartLocation location) => new()
    {
        ResolutionId = Guid.NewGuid(),
        PlayerId = Guid.NewGuid(),
        AttackerId = attackerId,
        TargetId = targetId,
        WeaponData = new ComponentData
        {
            Type = MakaMekComponent.MediumLaser,
            Assignments = [new LocationSlotAssignment(location, 1, 1)]
        },
        ResolutionData = new AttackResolutionData(
            ToHitNumber: 7,
            AttackRoll: [new DiceResult(6)],
            IsHit: true,
            AttackDirection: HitDirection.Front,
            ExternalHeat: 0),
        GameOriginId = Guid.NewGuid()
    };

    private static IClientGame CreateGame(params IPlayer[] players)
    {
        var game = Substitute.For<IClientGame>();
        game.Players.Returns(players.ToList());
        return game;
    }

    private static Player CreatePlayerWith(IUnit unit, string tint = "#00FF00")
    {
        var player = new Player(Guid.NewGuid(), "Target", PlayerControlType.Human, tint);
        player.AddUnit((Mech)unit);
        return player;
    }

    private static Mech CreateMech(PartLocation? weaponLocation = null, int q = 0, int r = 0,
        bool deploy = true)
    {
        var equipment = weaponLocation is { } location
            ? new List<ComponentData>
            {
                new()
                {
                    Type = MakaMekComponent.MediumLaser,
                    Assignments = [new LocationSlotAssignment(location, 1, 1)]
                }
            }
            : null;
        var mechFactory = new MechFactory(
            new TotalWarfareRulesProvider(),
            new ClassicBattletechComponentProvider(),
            Substitute.For<ILocalizationService>());
        var mech = mechFactory.Create(
            MechFactoryTests.CreateDummyMechData(equipment) with { Id = Guid.NewGuid() });
        if (deploy)
            mech.Deploy(new HexPosition(new HexCoordinates(q, r), HexDirection.Top), null);
        return mech;
    }
}
