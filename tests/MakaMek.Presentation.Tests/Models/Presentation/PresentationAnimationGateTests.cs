using Sanet.MakaMek.Core.Data.Game.Commands.Client;
using Sanet.MakaMek.Core.Data.Game.Commands.Server;
using Sanet.MakaMek.Core.Models.Game.Phases;
using Sanet.MakaMek.Map.Data;
using Sanet.MakaMek.Map.Models;
using Sanet.MakaMek.Presentation.Models.Presentation;
using Shouldly;

namespace Sanet.MakaMek.Presentation.Tests.Models.Presentation;

public class PresentationAnimationGateTests
{
    private readonly PresentationAnimationGate _sut = new();

    [Fact]
    public void StateAdvancingCommand_IsDeferredWhileABlockingAnimationRuns()
    {
        _sut.Start(Guid.NewGuid(), PresentationAnimationKind.Blocking);

        _sut.ShouldDefer(PhaseChange(PhaseNames.Movement)).ShouldBeTrue();

        _sut.IsCatchingUp.ShouldBeTrue();
    }

    [Fact]
    public void EffectCommand_IsNotDeferredWhileABlockingAnimationRuns()
    {
        _sut.Start(Guid.NewGuid(), PresentationAnimationKind.Blocking);

        _sut.ShouldDefer(Move()).ShouldBeFalse();

        _sut.IsCatchingUp.ShouldBeFalse();
    }

    [Fact]
    public void AmbientAnimation_DoesNotDeferStateCommands()
    {
        _sut.Start(Guid.NewGuid(), PresentationAnimationKind.Ambient);

        _sut.ShouldDefer(PhaseChange(PhaseNames.Movement)).ShouldBeFalse();
        _sut.IsCatchingUp.ShouldBeFalse();
    }

    [Fact]
    public void AfterAStateAdvancingCommandIsDeferred_EveryOtherCommandWaits()
    {
        _sut.Start(Guid.NewGuid(), PresentationAnimationKind.Blocking);

        _sut.ShouldDefer(ActivePlayerChange()).ShouldBeTrue();
        _sut.ShouldDefer(BridgeCollapse()).ShouldBeTrue();
    }

    [Fact]
    public void InterruptCommands_AreNeverDeferredEvenAfterAStateCommandWasHeld()
    {
        _sut.Start(Guid.NewGuid(), PresentationAnimationKind.Blocking);
        _sut.ShouldDefer(PhaseChange(PhaseNames.Movement)).ShouldBeTrue();

        _sut.ShouldDefer(Move()).ShouldBeFalse();
        _sut.ShouldDefer(Fall()).ShouldBeFalse();
    }

    [Fact]
    public void Complete_ReturnsTrueOnlyWhenNoBlockingAnimationRemains()
    {
        var first = Guid.NewGuid();
        var second = Guid.NewGuid();
        _sut.Start(first, PresentationAnimationKind.Blocking);
        _sut.Start(second, PresentationAnimationKind.Blocking);

        _sut.Complete(first).ShouldBeFalse();
        _sut.Complete(second).ShouldBeTrue();
    }

    [Fact]
    public void AmbientAnimation_DoesNotDelayTheReleaseOfBlockingAnimations()
    {
        var blocking = Guid.NewGuid();
        var ambient = Guid.NewGuid();
        _sut.Start(blocking, PresentationAnimationKind.Blocking);
        _sut.Start(ambient, PresentationAnimationKind.Ambient);
        _sut.ShouldDefer(PhaseChange(PhaseNames.Movement)).ShouldBeTrue();

        _sut.Complete(blocking).ShouldBeTrue("ambient motion does not hold the phase");

        _sut.HasAnyAnimation.ShouldBeTrue();
        _sut.Complete(ambient).ShouldBeFalse();
    }

    [Fact]
    public void FinishCatchUp_AllowsEffectsAgainButStateCommandsWaitForNewAnimations()
    {
        var first = Guid.NewGuid();
        var second = Guid.NewGuid();
        _sut.Start(first, PresentationAnimationKind.Blocking);
        _sut.ShouldDefer(PhaseChange(PhaseNames.Movement)).ShouldBeTrue();
        _sut.Complete(first).ShouldBeTrue();
        _sut.FinishCatchUp();
        _sut.IsCatchingUp.ShouldBeFalse();

        _sut.ShouldDefer(Move()).ShouldBeFalse();

        _sut.Start(second, PresentationAnimationKind.Blocking);
        _sut.ShouldDefer(PhaseChange(PhaseNames.WeaponsAttack)).ShouldBeTrue();
    }

    [Fact]
    public void Reset_DropsAnimationsAndQueuedCommands()
    {
        _sut.Start(Guid.NewGuid(), PresentationAnimationKind.Blocking);
        _sut.Start(Guid.NewGuid(), PresentationAnimationKind.Ambient);
        _sut.ShouldDefer(PhaseChange(PhaseNames.Movement)).ShouldBeTrue();
        _sut.Enqueue(PhaseChange(PhaseNames.Movement));

        _sut.Reset();

        _sut.HasAnyAnimation.ShouldBeFalse();
        _sut.HasBlockingAnimations.ShouldBeFalse();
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

    private static BridgeCollapsedCommand BridgeCollapse() => new()
    {
        GameOriginId = Guid.NewGuid(),
        Coordinates = new HexCoordinateData(0, 0),
        TriggeringUnitId = Guid.NewGuid()
    };
}
