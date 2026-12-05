using Sanet.MakaMek.Core.Data.Game.Commands;
using Sanet.MakaMek.Core.Data.Game.Commands.Client;
using Sanet.MakaMek.Core.Data.Game.Commands.Server;
using Sanet.MakaMek.Core.Data.Game.Mechanics;
using Sanet.MakaMek.Core.Data.Game.Mechanics.PilotingSkillRollContexts;
using Sanet.MakaMek.Core.Models.Game;
using Sanet.MakaMek.Core.Models.Game.Phases;
using Sanet.MakaMek.Map.Data;
using Sanet.MakaMek.Map.Models;
using Sanet.MakaMek.Presentation.Models.Presentation;
using Shouldly;

namespace Sanet.MakaMek.Presentation.Tests.Models.Presentation;

public class PhaseAnimationGateTests
{
    private const long Now = 10_000;
    private readonly PhaseAnimationGate _sut = new();

    [Fact]
    public void StateAdvancingCommand_IsDeferredWhileDeadlineIsActive()
    {
        _sut.Arm(Now, TimeSpan.FromSeconds(5));

        _sut.ShouldDefer(PhaseChange(PhaseNames.Movement), Now + 1000).ShouldBeTrue();

        _sut.IsCatchingUp.ShouldBeTrue();
    }

    [Fact]
    public void StateAdvancingCommand_IsNotDeferredWithoutADeadline()
    {
        _sut.ShouldDefer(PhaseChange(PhaseNames.Movement), Now).ShouldBeFalse();

        _sut.IsCatchingUp.ShouldBeFalse();
    }

    [Fact]
    public void EffectCommand_IsNotDeferredWhileDeadlineIsActive()
    {
        _sut.Arm(Now, TimeSpan.FromSeconds(5));

        _sut.ShouldDefer(Move(), Now + 1000).ShouldBeFalse();

        _sut.IsCatchingUp.ShouldBeFalse();
    }

    [Fact]
    public void NonAnimationCommandThatDoesNotAdvanceState_IsNotDeferredWhileDeadlineIsActive()
    {
        _sut.Arm(Now, TimeSpan.FromSeconds(5));

        _sut.ShouldDefer(BridgeCollapse(), Now + 1000).ShouldBeFalse();

        _sut.IsCatchingUp.ShouldBeFalse();
    }

    [Theory]
    [MemberData(nameof(StateAdvancingCommands))]
    public void EveryStateAdvancingCommand_IsDeferredWhileDeadlineIsActive(IGameCommand command)
    {
        _sut.Arm(Now, TimeSpan.FromSeconds(5));

        _sut.ShouldDefer(command, Now + 1000).ShouldBeTrue();

        _sut.IsCatchingUp.ShouldBeTrue();
    }

    public static IEnumerable<object[]> StateAdvancingCommands()
    {
        yield return [PhaseChange(PhaseNames.Movement)];
        yield return [ActivePlayerChange()];
        yield return [new StartPhaseCommand { GameOriginId = Guid.NewGuid(), Phase = PhaseNames.Movement }];
        yield return [new TurnEndedCommand { GameOriginId = Guid.NewGuid(), PlayerId = Guid.NewGuid() }];
        yield return [new TurnIncrementedCommand { GameOriginId = Guid.NewGuid(), TurnNumber = 2 }];
        yield return [new GameEndedCommand { GameOriginId = Guid.NewGuid(), Reason = GameEndReason.Victory }];
    }

    [Fact]
    public void AfterAStateAdvancingCommandIsDeferred_EveryOtherCommandWaits()
    {
        _sut.Arm(Now, TimeSpan.FromSeconds(5));

        _sut.ShouldDefer(ActivePlayerChange(), Now + 1000).ShouldBeTrue();
        _sut.ShouldDefer(BridgeCollapse(), Now + 1000).ShouldBeTrue();
    }

    [Fact]
    public void PlaybackCommands_AreNeverDeferredEvenAfterAStateCommandWasHeld()
    {
        _sut.Arm(Now, TimeSpan.FromSeconds(5));
        _sut.ShouldDefer(PhaseChange(PhaseNames.Movement), Now + 1000).ShouldBeTrue();

        _sut.ShouldDefer(Move(), Now + 1000).ShouldBeFalse();
        _sut.ShouldDefer(Fall(), Now + 1000).ShouldBeFalse();
    }

    [Theory]
    [MemberData(nameof(PlaybackCommands))]
    public void EveryPlaybackCommand_IsNotDeferredWhileDeadlineIsActive(IGameCommand command)
    {
        _sut.Arm(Now, TimeSpan.FromSeconds(5));

        _sut.ShouldDefer(command, Now + 1000).ShouldBeFalse();
    }

    public static IEnumerable<object[]> PlaybackCommands()
    {
        yield return [Move()];
        yield return [Displace()];
        yield return [Landing()];
        yield return [Skid()];
        yield return [Fall()];
        yield return [StandUp()];
    }

    [Fact]
    public void AttackResolutionIsNotDeferred_WhileOnlyTheDeadlineIsActive()
    {
        _sut.Arm(Now, TimeSpan.FromSeconds(5));

        _sut.ShouldDefer(WeaponResolution(), Now + 1000).ShouldBeFalse();
        _sut.ShouldDefer(PhysicalResolution(), Now + 1000).ShouldBeFalse();
    }

    [Fact]
    public void AttackResolution_WaitsBehindItsDeclaration_OnceTheCatchUpStarted()
    {
        _sut.Arm(Now, TimeSpan.FromSeconds(5));
        _sut.ShouldDefer(PhaseChange(PhaseNames.WeaponsAttack), Now + 1000).ShouldBeTrue();
        _sut.ShouldDefer(WeaponDeclaration(), Now + 1000).ShouldBeTrue();

        _sut.ShouldDefer(WeaponResolution(), Now + 1000)
            .ShouldBeTrue("a resolution must not overtake the declaration waiting in the queue");
        _sut.ShouldDefer(PhysicalResolution(), Now + 1000)
            .ShouldBeTrue("physical resolutions follow the same declaration/resolution order");
    }

    [Fact]
    public void Arm_ExtendsButNeverShortensTheDeadline()
    {
        _sut.Arm(Now, TimeSpan.FromSeconds(5));
        _sut.Arm(Now + 1000, TimeSpan.FromSeconds(2));

        _sut.Remaining(Now + 1000).ShouldBe(TimeSpan.FromSeconds(4));
    }

    [Fact]
    public void Arm_ReplacesTheDeadline_WhenTheNewDurationEndsLater()
    {
        _sut.Arm(Now, TimeSpan.FromSeconds(2));
        _sut.Arm(Now, TimeSpan.FromSeconds(5));

        _sut.Remaining(Now).ShouldBe(TimeSpan.FromSeconds(5));
    }

    [Fact]
    public void Arm_WithNoDurationDoesNotStartAWait()
    {
        _sut.Arm(Now, TimeSpan.Zero);

        _sut.IsActive(Now).ShouldBeFalse();
        _sut.Remaining(Now).ShouldBeNull();
    }

    [Fact]
    public void IsDue_BecomesTrueAtTheDeadline()
    {
        _sut.Arm(Now, TimeSpan.FromSeconds(5));

        _sut.IsDue(Now + 4999).ShouldBeFalse();
        _sut.IsActive(Now + 4999).ShouldBeTrue();
        _sut.IsDue(Now + 5000).ShouldBeTrue();
        _sut.IsActive(Now + 5000).ShouldBeFalse();
    }

    [Fact]
    public void Reset_DropsDeadlineAndQueuedCommands()
    {
        _sut.Arm(Now, TimeSpan.FromSeconds(5));
        _sut.ShouldDefer(PhaseChange(PhaseNames.Movement), Now + 1000).ShouldBeTrue();
        _sut.Enqueue(PhaseChange(PhaseNames.Movement));

        _sut.Reset();

        _sut.IsActive(Now + 1000).ShouldBeFalse();
        _sut.IsCatchingUp.ShouldBeFalse();
        _sut.DeferredCommandCount.ShouldBe(0);
    }

    private static ChangePhaseCommand PhaseChange(PhaseNames phase) => new()
    {
        GameOriginId = Guid.NewGuid(),
        Phase = phase
    };

    private static ChangeActivePlayerCommand ActivePlayerChange() => new()
    {
        GameOriginId = Guid.NewGuid(),
        PlayerId = Guid.NewGuid(),
        UnitsToPlay = 0
    };

    private static MoveUnitCommand Move() => new()
    {
        GameOriginId = Guid.NewGuid(),
        UnitId = Guid.NewGuid(),
        MovementType = MovementType.Walk,
        MovementPath = []
    };

    private static MechFallCommand Fall() => new()
    {
        GameOriginId = Guid.NewGuid(),
        UnitId = Guid.NewGuid(),
        DamageData = null
    };

    private static DisplaceUnitCommand Displace() => new()
    {
        GameOriginId = Guid.NewGuid(),
        UnitId = Guid.NewGuid(),
        FromCoordinates = new HexCoordinateData(0, 0),
        ToCoordinates = new HexCoordinateData(1, 0)
    };

    private static DfaLandingCommand Landing() => new()
    {
        GameOriginId = Guid.NewGuid(),
        UnitId = Guid.NewGuid(),
        LandingKind = DfaLandingKind.AttackerLanding
    };

    private static MechSkidCommand Skid() => new()
    {
        GameOriginId = Guid.NewGuid(),
        UnitId = Guid.NewGuid(),
        SkidDistance = 1,
        DamageData = null
    };

    private static MechStandUpCommand StandUp() => new()
    {
        GameOriginId = Guid.NewGuid(),
        UnitId = Guid.NewGuid(),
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

    private static BridgeCollapsedCommand BridgeCollapse() => new()
    {
        GameOriginId = Guid.NewGuid(),
        Coordinates = new HexCoordinateData(0, 0),
        TriggeringUnitId = Guid.NewGuid()
    };

    // The gate only inspects the command type, so default instances are enough here.
    private static WeaponAttackDeclarationCommand WeaponDeclaration() => default;

    private static WeaponAttackResolutionCommand WeaponResolution() => default;

    private static PhysicalAttackResolutionCommand PhysicalResolution() => default;
}
