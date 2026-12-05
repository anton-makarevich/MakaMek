using Sanet.MakaMek.Core.Data.Game;
using Sanet.MakaMek.Core.Data.Game.Commands;
using Sanet.MakaMek.Core.Data.Game.Commands.Client;
using Sanet.MakaMek.Core.Data.Game.Commands.Server;
using Sanet.MakaMek.Core.Data.Game.Mechanics;
using Sanet.MakaMek.Core.Data.Game.Mechanics.PilotingSkillRollContexts;
using Sanet.MakaMek.Core.Models.Game.Dice;
using Sanet.MakaMek.Core.Models.Game.Phases;
using Sanet.MakaMek.Core.Models.Units;
using Sanet.MakaMek.Map.Data;
using Sanet.MakaMek.Map.Models;
using Sanet.MakaMek.Presentation.Models.Presentation;
using Shouldly;

namespace Sanet.MakaMek.Presentation.Tests.Models.Presentation;

public class GameCommandPresentationExtensionsTests
{
    [Theory]
    [MemberData(nameof(PlaybackCommands))]
    public void PlaybackCommands_AreClassifiedAsPlayback(IGameCommand command)
    {
        command.IsPlaybackCommand().ShouldBeTrue();
    }

    [Theory]
    [MemberData(nameof(InterruptingCommands))]
    public void PlacementChangingCommands_MapToTheUnitInterruption(
        IGameCommand command,
        Guid unitId)
    {
        command.TryGetPlaybackInterruption(out var interruption).ShouldBeTrue();
        interruption.UnitId.ShouldBe(unitId);
        interruption.IsResetAll.ShouldBeFalse();
    }

    [Fact]
    public void SuccessfulPsrFallCommand_DoesNotInterruptPlayback()
    {
        var command = Fall(damageData: null);

        command.IsPlaybackCommand().ShouldBeTrue();
        command.TryGetPlaybackInterruption(out _).ShouldBeFalse();
    }

    [Fact]
    public void MoveCommand_IsPlaybackButDoesNotInterruptPlayback()
    {
        var command = Move();

        command.IsPlaybackCommand().ShouldBeTrue();
        command.TryGetPlaybackInterruption(out _).ShouldBeFalse();
    }

    [Fact]
    public void NonPlaybackCommand_IsNotClassifiedAsPlaybackAndHasNoInterruption()
    {
        var command = new ChangePhaseCommand
        {
            GameOriginId = Guid.NewGuid(),
            Phase = PhaseNames.Movement
        };

        command.IsPlaybackCommand().ShouldBeFalse();
        command.TryGetPlaybackInterruption(out _).ShouldBeFalse();
    }

    public static IEnumerable<object[]> PlaybackCommands()
    {
        yield return [Move()];
        yield return [Displace(Guid.NewGuid())];
        yield return [Landing(Guid.NewGuid())];
        yield return [Skid(Guid.NewGuid())];
        yield return [Fall(damageData: FallingDamage())];
        yield return [StandUp(Guid.NewGuid())];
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

    private static MoveUnitCommand Move() => new()
    {
        GameOriginId = Guid.NewGuid(),
        UnitId = Guid.NewGuid(),
        MovementType = MovementType.Walk,
        MovementPath = []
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
