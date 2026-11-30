using Sanet.MakaMek.Core.Data.Game.Commands;
using Sanet.MakaMek.Core.Data.Game.Commands.Client;
using Sanet.MakaMek.Core.Data.Game.Commands.Server;

namespace Sanet.MakaMek.Presentation.Models.Presentation;

/// <summary>
/// Coordinates presentation animations with the command stream. Combat animations are visual only:
/// the client must show blocking ones completely before it lets a turn, a phase or a game result
/// overtake them. Any animation source (movement, weapon fire, damage smoke, and so on) reports its
/// lifetime through <see cref="Start"/> and <see cref="Complete"/>; ambient animations are tracked
/// but never delay the game.
/// </summary>
/// <remarks>
/// Effect commands (damage, falls, movement, attack resolutions) keep flowing while an animation
/// runs, because they are what the next animation is made of. Only state-advancing commands wait,
/// and only for <see cref="PresentationAnimationKind.Blocking"/> animations. Once one of those has
/// been held back, every later command except another animation-driving command waits too: they
/// belong to a phase the presentation has not shown yet, and replaying them out of order would make
/// the board jump.
/// </remarks>
public sealed class PresentationAnimationGate
{
    private readonly Dictionary<Guid, PresentationAnimationKind> _animations = [];
    private readonly Queue<IGameCommand> _deferredCommands = new();
    private bool _deferEveryCommand;

    /// <summary>True while at least one animation of any kind is running.</summary>
    public bool HasAnyAnimation => _animations.Count > 0;

    /// <summary>True while at least one blocking animation is running.</summary>
    public bool HasBlockingAnimations =>
        _animations.Values.Any(kind => kind == PresentationAnimationKind.Blocking);

    /// <summary>
    /// True once a state-advancing command had to wait for a blocking animation. From this point on
    /// the presentation is behind the game until the queued commands have been replayed.
    /// </summary>
    public bool IsCatchingUp => _deferEveryCommand || _deferredCommands.Count > 0;

    /// <summary>True when the presentation must not apply a new game state yet.</summary>
    public bool ShouldHoldGameState =>
        HasBlockingAnimations || IsCatchingUp || _deferredCommands.Count > 0;

    /// <summary>Number of commands waiting to be replayed.</summary>
    public int DeferredCommandCount => _deferredCommands.Count;

    /// <summary>
    /// Registers an animation that is now running. The id must be unique while the animation runs;
    /// a source that chains several visual steps reports them as one animation (start once, complete
    /// once), while independent animations use independent ids.
    /// </summary>
    public void Start(Guid animationId, PresentationAnimationKind kind)
    {
        _animations[animationId] = kind;
    }

    /// <summary>
    /// Removes an animation. Returns true when it was the last blocking animation, which is the
    /// point at which the deferred commands may be replayed. Ambient animations never trigger a
    /// release by themselves.
    /// </summary>
    public bool Complete(Guid animationId)
    {
        if (!_animations.Remove(animationId, out var kind)) return false;
        return kind == PresentationAnimationKind.Blocking && !HasBlockingAnimations;
    }

    /// <summary>
    /// Returns true when the command has to be queued. A command that advances the turn, phase,
    /// active player or game result is held while a blocking animation runs; after that, every other
    /// command is held until the presentation catches up. Animation-driving commands are the
    /// exception: they start or interrupt a presentation animation, so they run at once even when
    /// the presentation is already behind the game. Ambient animations never hold a command.
    /// </summary>
    public bool ShouldDefer(IGameCommand command)
    {
        if (!HasBlockingAnimations) return false;
        if (IsAnimationCommand(command)) return false;
        if (_deferEveryCommand) return true;
        if (!IsStateAdvancing(command)) return false;

        _deferEveryCommand = true;
        return true;
    }

    /// <summary>Queues a command for later replay.</summary>
    public void Enqueue(IGameCommand command) => _deferredCommands.Enqueue(command);

    /// <summary>Takes the next queued command, if any.</summary>
    public bool TryDequeue(out IGameCommand? command)
    {
        if (_deferredCommands.Count == 0)
        {
            command = null;
            return false;
        }

        command = _deferredCommands.Dequeue();
        return true;
    }

    /// <summary>
    /// Marks the end of the catch-up once the queue is empty. Animations may run again from a clean
    /// state, and a later phase change waits only for those animations.
    /// </summary>
    public void FinishCatchUp() => _deferEveryCommand = false;

    /// <summary>Drops queued commands without touching the running animations.</summary>
    public void ClearDeferred()
    {
        _deferredCommands.Clear();
        _deferEveryCommand = false;
    }

    /// <summary>Drops queued commands and forgets every running animation.</summary>
    public void Reset()
    {
        _animations.Clear();
        ClearDeferred();
    }

    private static bool IsAnimationCommand(IGameCommand command) =>
        command is MoveUnitCommand
            or WeaponAttackResolutionCommand
            or PhysicalAttackResolutionCommand
            or DisplaceUnitCommand
            or DfaLandingCommand
            or MechSkidCommand
            or MechFallCommand
            or MechStandUpCommand;

    private static bool IsStateAdvancing(IGameCommand command) =>
        command is ChangePhaseCommand
            or ChangeActivePlayerCommand
            or StartPhaseCommand
            or TurnEndedCommand
            or TurnIncrementedCommand
            or GameEndedCommand;
}
