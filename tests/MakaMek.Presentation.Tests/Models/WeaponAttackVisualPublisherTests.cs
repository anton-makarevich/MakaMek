using Microsoft.Extensions.Logging;
using NSubstitute;
using Sanet.Localization;
using Sanet.MakaMek.Core.Data.Game;
using Sanet.MakaMek.Core.Data.Game.Commands.Server;
using Sanet.MakaMek.Core.Data.Units.Components;
using Sanet.MakaMek.Core.Models.Game;
using Sanet.MakaMek.Core.Models.Game.Dice;
using Sanet.MakaMek.Core.Models.Game.Players;
using Sanet.MakaMek.Core.Models.Game.Rules;
using Sanet.MakaMek.Core.Models.Units;
using Sanet.MakaMek.Core.Models.Units.Mechs;
using Sanet.MakaMek.Core.Tests.Utils;
using Sanet.MakaMek.Core.Utils;
using Sanet.MakaMek.Map.Models;
using Sanet.MakaMek.Presentation.Models.Combat;
using Sanet.MakaMek.Presentation.Models;
using Sanet.MakaMek.Presentation.ViewModels.Settings;
using Sanet.MakaMek.Services;
using Shouldly;

namespace Sanet.MakaMek.Presentation.Tests.Models;

public class WeaponAttackVisualPublisherTests : IDisposable
{
    private readonly GamePresentationService _gamePresentation =
        new(Substitute.For<IFileCachingService>(),
            Substitute.For<ILogger<GamePresentationService>>());
    private readonly IClientGame _game = Substitute.For<IClientGame>();

    public WeaponAttackVisualPublisherTests()
    {
        _game.Players.Returns(new List<IPlayer>());
    }

    public void Dispose()
    {
        _gamePresentation.SetUnitAnimationEnabled(false);
        GC.SuppressFinalize(this);
    }

    [Fact]
    public void CreateRequest_BuildsTheVisualFromTheResolution()
    {
        // Arrange
        _gamePresentation.SetUnitAnimationEnabled(true);
        var (attacker, target) = CreateUnits(MakaMekComponent.MediumLaser, PartLocation.LeftTorso);
        var publisher = new WeaponAttackVisualPublisher(_gamePresentation);

        // Act
        var request = publisher.CreateRequest(_game, Command(attacker, target,
            MakaMekComponent.MediumLaser, PartLocation.LeftTorso));

        // Assert
        request.ShouldNotBeNull();
        request.AttackerId.ShouldBe(attacker.Id);
        request.TargetId.ShouldBe(target.Id);
        request.WeaponComponent.ShouldBe(MakaMekComponent.MediumLaser);
        request.MountedPart.ShouldBe(PartLocation.LeftTorso);
        request.TargetPart.ShouldBe(PartLocation.CenterTorso);
        request.IsHit.ShouldBeTrue();
        request.AttackerTint.ShouldBe("#FF0000");
        request.Style.Kind.ShouldBe(WeaponAttackVisualKind.Laser);
        request.ClusterSize.ShouldBe(1);
        request.ClusterCount.ShouldBe(1);
    }

    [Fact]
    public void CreateRequest_WithAnimationsDisabled_ReturnsNull()
    {
        // Arrange
        _gamePresentation.SetUnitAnimationEnabled(false);
        var (attacker, target) = CreateUnits(MakaMekComponent.MediumLaser, PartLocation.LeftTorso);
        var publisher = new WeaponAttackVisualPublisher(_gamePresentation);

        // Act
        var request = publisher.CreateRequest(_game, Command(attacker, target,
            MakaMekComponent.MediumLaser, PartLocation.LeftTorso));

        // Assert
        request.ShouldBeNull();
    }

    [Fact]
    public void CreateRequest_WithoutAGame_ReturnsNull()
    {
        // Arrange
        _gamePresentation.SetUnitAnimationEnabled(true);
        var (attacker, target) = CreateUnits(MakaMekComponent.MediumLaser, PartLocation.LeftTorso);
        var publisher = new WeaponAttackVisualPublisher(_gamePresentation);

        // Act
        var request = publisher.CreateRequest(null, Command(attacker, target,
            MakaMekComponent.MediumLaser, PartLocation.LeftTorso));

        // Assert
        request.ShouldBeNull();
    }

    [Fact]
    public void CreateRequest_WithoutAPresentationService_ReturnsNull()
    {
        // Arrange
        var (attacker, target) = CreateUnits(MakaMekComponent.MediumLaser, PartLocation.LeftTorso);
        var publisher = new WeaponAttackVisualPublisher(null);

        // Act
        var request = publisher.CreateRequest(_game, Command(attacker, target,
            MakaMekComponent.MediumLaser, PartLocation.LeftTorso));

        // Assert
        request.ShouldBeNull();
    }

    [Fact]
    public void CreateRequest_WhenTheAttackerIsMissing_ReturnsNull()
    {
        // Arrange
        _gamePresentation.SetUnitAnimationEnabled(true);
        var (attacker, target) = CreateUnits(MakaMekComponent.MediumLaser, PartLocation.LeftTorso);
        var publisher = new WeaponAttackVisualPublisher(_gamePresentation);

        // Act
        var request = publisher.CreateRequest(_game, Command(attacker, target,
            MakaMekComponent.MediumLaser, PartLocation.LeftTorso) with
        {
            AttackerId = Guid.NewGuid()
        });

        // Assert
        request.ShouldBeNull();
    }

    [Fact]
    public void CreateRequest_WhenTheAttackerHasNoOwner_UsesTheDefaultTint()
    {
        // Arrange
        _gamePresentation.SetUnitAnimationEnabled(true);
        var (attacker, target) = CreateUnits(MakaMekComponent.MediumLaser, PartLocation.LeftTorso);
        var ownerlessAttacker = Substitute.For<IUnit>();
        ownerlessAttacker.Id.Returns(attacker.Id);
        ownerlessAttacker.Owner.Returns((IPlayer?)null);
        var player = Substitute.For<IPlayer>();
        player.Units.Returns(new List<IUnit> { ownerlessAttacker, target });
        _game.Players.Returns(new List<IPlayer> { player });
        var publisher = new WeaponAttackVisualPublisher(_gamePresentation);

        // Act
        var request = publisher.CreateRequest(_game, Command(attacker, target,
            MakaMekComponent.MediumLaser, PartLocation.LeftTorso));

        // Assert
        request.ShouldNotBeNull();
        request.AttackerTint.ShouldBe("#FFFFFF");
    }

    [Fact]
    public void CreateRequest_WithoutAssignments_ReturnsNull()
    {
        // Arrange
        _gamePresentation.SetUnitAnimationEnabled(true);
        var (attacker, target) = CreateUnits(MakaMekComponent.MediumLaser, PartLocation.LeftTorso);
        var publisher = new WeaponAttackVisualPublisher(_gamePresentation);
        var command = Command(attacker, target, MakaMekComponent.MediumLaser,
            PartLocation.LeftTorso) with
        {
            WeaponData = new ComponentData { Type = MakaMekComponent.MediumLaser, Assignments = [] }
        };

        // Act
        var request = publisher.CreateRequest(_game, command);

        // Assert
        request.ShouldBeNull();
    }

    [Fact]
    public void CreateRequest_WithoutAResolvableStyle_ReturnsNull()
    {
        // Arrange
        _gamePresentation.SetUnitAnimationEnabled(true);
        var (attacker, target) = CreateUnits(MakaMekComponent.MediumLaser, PartLocation.LeftTorso);
        var publisher = new WeaponAttackVisualPublisher(_gamePresentation);

        // Act
        var request = publisher.CreateRequest(_game, Command(attacker, target,
            MakaMekComponent.Engine, PartLocation.LeftTorso));

        // Assert
        request.ShouldBeNull();
    }

    [Fact]
    public void CreateRequest_WhenAUnitIsMissing_ReturnsNull()
    {
        // Arrange
        _gamePresentation.SetUnitAnimationEnabled(true);
        var (attacker, target) = CreateUnits(MakaMekComponent.MediumLaser, PartLocation.LeftTorso);
        var publisher = new WeaponAttackVisualPublisher(_gamePresentation);

        // Act
        var request = publisher.CreateRequest(_game, Command(attacker, target,
            MakaMekComponent.MediumLaser, PartLocation.LeftTorso) with
        {
            TargetId = Guid.NewGuid()
        });

        // Assert
        request.ShouldBeNull();
    }

    [Fact]
    public void CreateRequest_DedupesByResolutionId()
    {
        // Arrange
        _gamePresentation.SetUnitAnimationEnabled(true);
        var (attacker, target) = CreateUnits(MakaMekComponent.MediumLaser, PartLocation.LeftTorso);
        var publisher = new WeaponAttackVisualPublisher(_gamePresentation);
        var command = Command(attacker, target, MakaMekComponent.MediumLaser,
            PartLocation.LeftTorso, resolutionId: Guid.NewGuid());

        // Act
        var first = publisher.CreateRequest(_game, command);
        var second = publisher.CreateRequest(_game, command);

        // Assert
        first.ShouldNotBeNull();
        second.ShouldBeNull();
    }

    [Fact]
    public void CreateRequest_UsesTheDamagedLocationBeforeTheInitialLocation()
    {
        // Arrange
        _gamePresentation.SetUnitAnimationEnabled(true);
        var (attacker, target) = CreateUnits(MakaMekComponent.MediumLaser, PartLocation.LeftTorso);
        var publisher = new WeaponAttackVisualPublisher(_gamePresentation);
        var hitLocations = new AttackHitLocationsData(
            [
                new LocationHitData(
                    [new LocationDamageData(PartLocation.LeftArm, 5, 0, false)],
                    [],
                    [],
                    PartLocation.CenterTorso)
            ],
            5,
            [],
            1);
        var resolution = new AttackResolutionData(
            ToHitNumber: 7,
            AttackRoll: [new DiceResult(6)],
            IsHit: true,
            AttackDirection: HitDirection.Front,
            ExternalHeat: 0,
            HitLocationsData: hitLocations);

        // Act
        var request = publisher.CreateRequest(_game, Command(attacker, target,
            MakaMekComponent.MediumLaser, PartLocation.LeftTorso, resolutionData: resolution));

        // Assert
        request.ShouldNotBeNull();
        request.TargetPart.ShouldBe(PartLocation.LeftArm);
    }

    [Fact]
    public void CreateRequest_UsesTheInitialLocationWhenTheHitLocationHasNoDamage()
    {
        // Arrange
        _gamePresentation.SetUnitAnimationEnabled(true);
        var (attacker, target) = CreateUnits(MakaMekComponent.MediumLaser, PartLocation.LeftTorso);
        var publisher = new WeaponAttackVisualPublisher(_gamePresentation);
        var hitLocations = new AttackHitLocationsData(
            [new LocationHitData([], [], [], PartLocation.RightTorso)],
            0,
            [],
            0);
        var resolution = new AttackResolutionData(
            ToHitNumber: 7,
            AttackRoll: [new DiceResult(6)],
            IsHit: true,
            AttackDirection: HitDirection.Front,
            ExternalHeat: 0,
            HitLocationsData: hitLocations);

        // Act
        var request = publisher.CreateRequest(_game, Command(attacker, target,
            MakaMekComponent.MediumLaser, PartLocation.LeftTorso, resolutionData: resolution));

        // Assert
        request.ShouldNotBeNull();
        request.TargetPart.ShouldBe(PartLocation.RightTorso);
    }

    [Fact]
    public void CreateRequest_CarriesTheSalvoCountAndClusters()
    {
        // Arrange
        _gamePresentation.SetUnitAnimationEnabled(true);
        var (attacker, target) = CreateUnits(MakaMekComponent.LRM10, PartLocation.RightArm);
        var publisher = new WeaponAttackVisualPublisher(_gamePresentation);
        var resolution = new AttackResolutionData(
            ToHitNumber: 7,
            AttackRoll: [new DiceResult(6)],
            IsHit: true,
            AttackDirection: HitDirection.Front,
            ExternalHeat: 0,
            HitLocationsData: new AttackHitLocationsData([], 10, [], 10));

        // Act
        var request = publisher.CreateRequest(_game, Command(attacker, target,
            MakaMekComponent.LRM10, PartLocation.RightArm, resolutionData: resolution));

        // Assert
        request.ShouldNotBeNull();
        request.ClusterSize.ShouldBe(5);
        request.ClusterCount.ShouldBe(2);
        request.SalvoCount.ShouldBe(10);
    }

    [Fact]
    public void Reset_AllowsTheSameResolutionToPublishAgain()
    {
        // Arrange
        _gamePresentation.SetUnitAnimationEnabled(true);
        var (attacker, target) = CreateUnits(MakaMekComponent.MediumLaser, PartLocation.LeftTorso);
        var publisher = new WeaponAttackVisualPublisher(_gamePresentation);
        var command = Command(attacker, target, MakaMekComponent.MediumLaser,
            PartLocation.LeftTorso, resolutionId: Guid.NewGuid());
        publisher.CreateRequest(_game, command).ShouldNotBeNull();

        // Act
        publisher.Reset();
        var request = publisher.CreateRequest(_game, command);

        // Assert
        request.ShouldNotBeNull();
    }

    private (IUnit Attacker, IUnit Target) CreateUnits(
        MakaMekComponent weaponType,
        PartLocation weaponLocation)
    {
        var attackerPlayer = new Player(Guid.NewGuid(), "Attacker", PlayerControlType.Human,
            "#FF0000");
        var targetPlayer = new Player(Guid.NewGuid(), "Target", PlayerControlType.Human,
            "#00FF00");
        var attacker = CreateMech(weaponType, weaponLocation);
        var target = CreateMech();
        attackerPlayer.AddUnit(attacker);
        targetPlayer.AddUnit(target);
        _game.Players.Returns(new List<IPlayer> { attackerPlayer, targetPlayer });
        return (attacker, target);
    }

    private static WeaponAttackResolutionCommand Command(
        IUnit attacker,
        IUnit target,
        MakaMekComponent weaponType,
        PartLocation location,
        Guid? resolutionId = null,
        AttackResolutionData? resolutionData = null) => new()
    {
        ResolutionId = resolutionId ?? Guid.NewGuid(),
        PlayerId = attacker.Owner?.Id ?? Guid.NewGuid(),
        AttackerId = attacker.Id,
        TargetId = target.Id,
        WeaponData = new ComponentData
        {
            Type = weaponType,
            Assignments = [new LocationSlotAssignment(location, 1, 1)]
        },
        ResolutionData = resolutionData ?? new AttackResolutionData(
            ToHitNumber: 7,
            AttackRoll: [new DiceResult(6)],
            IsHit: true,
            AttackDirection: HitDirection.Front,
            ExternalHeat: 0),
        GameOriginId = Guid.NewGuid()
    };

    private static Mech CreateMech(
        MakaMekComponent? weaponType = null,
        PartLocation location = PartLocation.CenterTorso)
    {
        var equipment = weaponType is { } type
            ? new List<ComponentData>
            {
                new()
                {
                    Type = type,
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
        mech.Deploy(new HexPosition(new HexCoordinates(1, 0), HexDirection.Top), null);
        return mech;
    }
}
