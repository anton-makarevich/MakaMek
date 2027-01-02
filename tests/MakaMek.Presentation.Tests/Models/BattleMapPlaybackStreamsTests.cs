using System.Reactive.Concurrency;
using Microsoft.Extensions.Logging;
using NSubstitute;
using Sanet.MakaMek.Core.Data.Game;
using Sanet.MakaMek.Core.Data.Game.Commands;
using Sanet.MakaMek.Core.Data.Game.Commands.Client;
using Sanet.MakaMek.Core.Data.Game.Commands.Server;
using Sanet.MakaMek.Core.Data.Game.Mechanics;
using Sanet.MakaMek.Core.Data.Game.Mechanics.PilotingSkillRollContexts;
using Sanet.MakaMek.Core.Models.Game.Dice;
using Sanet.MakaMek.Core.Models.Units;
using Sanet.MakaMek.Map.Data;
using Sanet.MakaMek.Map.Models;
using Sanet.MakaMek.Presentation.Models.Movement;
using Sanet.MakaMek.Presentation.Models;
using Sanet.MakaMek.Presentation.Models.Settings;
using Sanet.MakaMek.Presentation.ViewModels.Settings;
using Sanet.MakaMek.Services;
using Shouldly;

namespace Sanet.MakaMek.Presentation.Tests.Models;

public class BattleMapPlaybackStreamsTests : IDisposable
{
    private readonly GamePresentationService _gamePresentation =
        new(Substitute.For<IFileCachingService>(),
            Substitute.For<ILogger<GamePresentationService>>());

    public void Dispose()
    {
        _gamePresentation.SetUnitAnimationEnabled(false);
        GC.SuppressFinalize(this);
    }

    [Fact]
    public void Publish_WithANonEmptyWalkPathAndAnimationsEnabled_PublishesTheMove()
    {
        // Arrange
        _gamePresentation.SetUnitAnimationEnabled(true);
        var streams = new BattleMapPlaybackStreams(_gamePresentation);
        MoveUnitCommand? received = null;
        using var subscription = streams.UnitMoveCommands.Subscribe(command => received = command);
        var command = Move(MovementType.Walk, [PathSegment()]);

        // Act
        streams.Publish(command);

        // Assert
        received.ShouldNotBeNull();
        received!.Value.UnitId.ShouldBe(command.UnitId);
    }

    [Fact]
    public void Publish_WithAnEmptyPath_DoesNotPublishTheMove()
    {
        // Arrange
        _gamePresentation.SetUnitAnimationEnabled(true);
        var streams = new BattleMapPlaybackStreams(_gamePresentation);
        MoveUnitCommand? received = null;
        using var subscription = streams.UnitMoveCommands.Subscribe(command => received = command);

        // Act
        streams.Publish(Move(MovementType.Walk, []));

        // Assert
        received.ShouldBeNull();
    }

    [Fact]
    public void Publish_StandingStill_DoesNotPublishTheMove()
    {
        // Arrange
        _gamePresentation.SetUnitAnimationEnabled(true);
        var streams = new BattleMapPlaybackStreams(_gamePresentation);
        MoveUnitCommand? received = null;
        using var subscription = streams.UnitMoveCommands.Subscribe(command => received = command);

        // Act
        streams.Publish(Move(MovementType.StandingStill, [PathSegment()]));

        // Assert
        received.ShouldBeNull();
    }

    [Fact]
    public void Publish_WithAnimationsDisabled_DoesNotPublishTheMove()
    {
        // Arrange
        _gamePresentation.SetUnitAnimationEnabled(false);
        var streams = new BattleMapPlaybackStreams(_gamePresentation);
        MoveUnitCommand? received = null;
        using var subscription = streams.UnitMoveCommands.Subscribe(command => received = command);

        // Act
        streams.Publish(Move(MovementType.Walk, [PathSegment()]));

        // Assert
        received.ShouldBeNull();
    }

    [Fact]
    public void Publish_WithoutAPresentationService_DoesNotPublishTheMove()
    {
        // Arrange
        var streams = new BattleMapPlaybackStreams();
        MoveUnitCommand? received = null;
        using var subscription = streams.UnitMoveCommands.Subscribe(command => received = command);

        // Act
        streams.Publish(Move(MovementType.Walk, [PathSegment()]));

        // Assert
        received.ShouldBeNull();
    }

    [Theory]
    [MemberData(nameof(InterruptingCommands))]
    public void Publish_PlacementChangingCommands_PublishTheUnitInterruption(
        IGameCommand command,
        Guid unitId)
    {
        // Arrange
        var streams = new BattleMapPlaybackStreams(_gamePresentation);
        UnitPlaybackInterruption? received = null;
        using var subscription = streams.UnitPlaybackInterruptions.Subscribe(item => received = item);

        // Act
        streams.Publish(command);

        // Assert
        received.ShouldNotBeNull();
        received!.Value.UnitId.ShouldBe(unitId);
    }

    [Fact]
    public void Publish_AFallThatThePsrPrevented_DoesNotInterruptPlayback()
    {
        // Arrange
        var streams = new BattleMapPlaybackStreams(_gamePresentation);
        UnitPlaybackInterruption? received = null;
        using var subscription = streams.UnitPlaybackInterruptions.Subscribe(item => received = item);

        // Act
        streams.Publish(Fall(damageData: null));

        // Assert
        received.ShouldBeNull();
    }

    [Fact]
    public void Reset_PublishesResetAllAndStopsPublishing()
    {
        // Arrange
        _gamePresentation.SetUnitAnimationEnabled(true);
        var streams = new BattleMapPlaybackStreams(_gamePresentation);
        var interruptions = new List<UnitPlaybackInterruption>();
        var moves = 0;
        using var interruptionSubscription =
            streams.UnitPlaybackInterruptions.Subscribe(interruptions.Add);
        using var moveSubscription = streams.UnitMoveCommands.Subscribe(_ => moves++);

        // Act
        streams.Reset();
        streams.Dispose();
        streams.Publish(Move(MovementType.Walk, [PathSegment()]));
        streams.Publish(Displace(Guid.NewGuid()));

        // Assert
        interruptions.ShouldHaveSingleItem().IsResetAll.ShouldBeTrue();
        moves.ShouldBe(0);
    }

    [Fact]
    public void Dispose_CompletesEveryStream()
    {
        // Arrange
        var streams = new BattleMapPlaybackStreams(_gamePresentation);
        var moveCompleted = false;
        var interruptionCompleted = false;
        var visualCompleted = false;
        streams.UnitMoveCommands.Subscribe(_ => { }, () => moveCompleted = true);
        streams.UnitPlaybackInterruptions.Subscribe(_ => { }, () => interruptionCompleted = true);
        streams.WeaponAttackVisuals.Subscribe(_ => { }, () => visualCompleted = true);

        // Act
        streams.Dispose();

        // Assert
        moveCompleted.ShouldBeTrue();
        interruptionCompleted.ShouldBeTrue();
        visualCompleted.ShouldBeTrue();
    }

    [Fact]
    public void UnitAnimationDuration_FallsBackToTheDefaultWithoutAService()
    {
        // Arrange
        var streams = new BattleMapPlaybackStreams();

        // Assert
        streams.UnitAnimationDuration.ShouldBe(UnitAnimationSettings.Default.Duration);
    }

    [Fact]
    public void UnitAnimationDuration_UsesTheConfiguredDuration()
    {
        // Arrange
        var streams = new BattleMapPlaybackStreams(_gamePresentation);

        // Assert
        streams.UnitAnimationDuration.ShouldBe(_gamePresentation.UnitAnimation.Duration);
    }

    [Fact]
    public void UnitStates_WithoutPublisher_ThrowsInvalidOperationException()
    {
        // Arrange
        var streams = new BattleMapPlaybackStreams(_gamePresentation);

        // Assert
        Should.Throw<InvalidOperationException>(() => streams.UnitStates);
    }

    [Fact]
    public void UnitStates_PartialWiring_ThrowsArgumentException()
    {
        var dispatcher = Substitute.For<IDispatcherService>();

        Should.Throw<ArgumentException>(
            () => new BattleMapPlaybackStreams(_gamePresentation, dispatcher));
        Should.Throw<ArgumentException>(
            () => new BattleMapPlaybackStreams(_gamePresentation, null, () => []));
    }

    [Fact]
    public void UnitStates_PublishesSnapshotsBuiltByTheProvidedProvider()
    {
        // Arrange
        var dispatcher = Substitute.For<IDispatcherService>();
        dispatcher.Scheduler.Returns(Scheduler.Immediate);
        var state = new UnitState { UnitId = Guid.NewGuid() };
        var builds = 0;
        using var streams = new BattleMapPlaybackStreams(
            _gamePresentation,
            dispatcher,
            () =>
            {
                builds++;
                return [state];
            });
        UnitState? received = null;
        using var subscription = streams.UnitStates.Subscribe(item => received = item);

        // Act
        streams.InvalidateUnitStates();

        // Assert
        builds.ShouldBe(1);
        received.ShouldBeSameAs(state);
    }

    public static IEnumerable<object[]> InterruptingCommands()
    {
        var displaceId = Guid.NewGuid();
        yield return [Displace(displaceId), displaceId];

        var landingId = Guid.NewGuid();
        yield return [Landing(landingId), landingId];

        var skidId = Guid.NewGuid();
        yield return [Skid(skidId), skidId];

        var fallId = Guid.NewGuid();
        yield return [Fall(FallingDamage(), fallId), fallId];

        var standUpId = Guid.NewGuid();
        yield return [StandUp(standUpId), standUpId];
    }

    private static MoveUnitCommand Move(MovementType movementType, List<PathSegmentData> path) => new()
    {
        GameOriginId = Guid.NewGuid(),
        UnitId = Guid.NewGuid(),
        MovementType = movementType,
        MovementPath = path
    };

    private static PathSegmentData PathSegment() => new()
    {
        From = new HexPositionData
        {
            Coordinates = new HexCoordinateData(0, 0),
            Facing = (int)HexDirection.Top
        },
        To = new HexPositionData
        {
            Coordinates = new HexCoordinateData(1, 0),
            Facing = (int)HexDirection.Top
        },
        Costs = []
    };

    private static DisplaceUnitCommand Displace(Guid unitId) => new()
    {
        GameOriginId = Guid.NewGuid(),
        UnitId = unitId,
        FromCoordinates = new HexCoordinateData(0, 0),
        ToCoordinates = new HexCoordinateData(1, 0)
    };

    private static DfaLandingCommand Landing(Guid unitId) => new()
    {
        GameOriginId = Guid.NewGuid(),
        UnitId = unitId,
        LandingKind = DfaLandingKind.AttackerLanding
    };

    private static MechSkidCommand Skid(Guid unitId) => new()
    {
        GameOriginId = Guid.NewGuid(),
        UnitId = unitId,
        SkidDistance = 1,
        DamageData = null
    };

    private static MechFallCommand Fall(FallingDamageData? damageData, Guid? unitId = null) => new()
    {
        GameOriginId = Guid.NewGuid(),
        UnitId = unitId ?? Guid.NewGuid(),
        LevelsFallen = 1,
        WasJumping = false,
        DamageData = damageData
    };

    private static MechStandUpCommand StandUp(Guid unitId) => new()
    {
        GameOriginId = Guid.NewGuid(),
        UnitId = unitId,
        PilotingSkillRoll = new PilotingSkillRollData
        {
            RollContext = new PilotingSkillRollContext(PilotingSkillRollType.StandupAttempt),
            DiceResults = [3, 4],
            IsSuccessful = true,
            PsrBreakdown = new PsrBreakdown
            {
                BasePilotingSkill = 4,
                Modifiers = []
            }
        }
    };

    private static FallingDamageData FallingDamage() => new(
        HexDirection.Bottom,
        new HitLocationsData([], 0),
        new DiceResult(2),
        HitDirection.Front);
}
