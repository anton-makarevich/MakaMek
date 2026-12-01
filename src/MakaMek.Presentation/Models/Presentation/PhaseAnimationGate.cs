using Sanet.MakaMek.Core.Data.Game.Commands;
using Sanet.MakaMek.Core.Data.Game.Commands.Client;
using Sanet.MakaMek.Core.Data.Game.Commands.Server;

namespace Sanet.MakaMek.Presentation.Models.Presentation;

/// <summary>
/// Holds the presentation back until a phase animation has had its configured time to play, then
/// replays the commands that arrived meanwhile. There is no per-animation bookkeeping and no
/// completion callback: one monotonic deadline is enough because every phase animation uses the
/// same configured duration. A missed or broken animation can therefore delay the game by at most
/// that duration; it can never block it forever.
/// </summary>
public sealed class PhaseAnimationGate
{
    private readonly Queue<IGameCommand> _deferredCommands = new();
    private long? _blockedUntilMilliseconds;
    private bool _deferEveryCommand;

    /// <summary>True while the phase animation deadline is still in the future.</summary>
    public bool IsActive(long nowMilliseconds) =>
        _blockedUntilMilliseconds is { } until && nowMilliseconds < until;

    /// <summary>
    /// True once a state-advancing command had to wait. From this point on the presentation is
    /// behind the game until the queued commands have been replayed.
    /// </summary>
    public bool IsCatchingUp => _deferEveryCommand || _deferredCommands.Count > 0;

    /// <summary>True when the presentation must not apply a new game state yet.</summary>
    public bool ShouldHoldGameState(long nowMilliseconds) => IsActive(nowMilliseconds) || IsCatchingUp;

    /// <summary>Number of commands waiting to be replayed.</summary>
    public int DeferredCommandCount => _deferredCommands.Count;

    /// <summary>
    /// Pushes the deadline to at least <paramref name="duration"/> from now. Overlapping animations
    /// naturally extend the same deadline; a shorter value never shortens an existing wait.
    /// </summary>
    public void Arm(long nowMilliseconds, TimeSpan duration)
    {
        if (duration <= TimeSpan.Zero) return;

        var until = nowMilliseconds + (long)Math.Ceiling(duration.TotalMilliseconds);
        _blockedUntilMilliseconds = _blockedUntilMilliseconds is { } current && current > until
            ? current
            : until;
    }

    /// <summary>True when no deadline is set or the deadline has already passed.</summary>
    public bool IsDue(long nowMilliseconds) =>
        _blockedUntilMilliseconds is not { } until || nowMilliseconds >= until;

    /// <summary>The time left before the deadline, or null when no deadline is set.</summary>
    public TimeSpan? Remaining(long nowMilliseconds) =>
        _blockedUntilMilliseconds is { } until
            ? TimeSpan.FromMilliseconds(Math.Max(0, until - nowMilliseconds))
            : null;

    /// <summary>Forgets the deadline once it has been reached.</summary>
    public void ClearDeadline() => _blockedUntilMilliseconds = null;

    /// <summary>
    /// Returns true when the command has to be queued. A command that advances the turn, phase,
    /// active player or game result is held while the deadline is active; after that, every other
    /// command is held until the presentation catches up. Commands that start or interrupt a
    /// playback are the exception: they run at once so the animation can start or stop. Attack
    /// resolutions are not exceptions: once a declaration waits, its resolution must wait behind it
    /// so the board never shows a resolved attack whose indicator does not exist yet.
    /// </summary>
    public bool ShouldDefer(IGameCommand command, long nowMilliseconds)
    {
        if (!IsActive(nowMilliseconds)) return false;
        if (IsPlaybackCommand(command)) return false;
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

    /// <summary>Marks the end of the catch-up once the queue is empty.</summary>
    public void FinishCatchUp() => _deferEveryCommand = false;

    /// <summary>Drops the deadline, the queued commands and the catch-up flag.</summary>
    public void Reset()
    {
        _blockedUntilMilliseconds = null;
        _deferredCommands.Clear();
        _deferEveryCommand = false;
    }

    private static bool IsPlaybackCommand(IGameCommand command) =>
        command is MoveUnitCommand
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
