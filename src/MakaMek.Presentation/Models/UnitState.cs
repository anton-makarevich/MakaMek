using Sanet.MakaMek.Core.Events;
using Sanet.MakaMek.Core.Models.Units;
using Sanet.MakaMek.Map.Models;
using Sanet.MakaMek.Presentation.UiStates;

namespace Sanet.MakaMek.Presentation.Models;

/// <summary>
/// Immutable presentation snapshot of one unit, emitted by the battle map at state-change
/// boundaries instead of being rebuilt on a timer. Every field has an explicit invalidation trigger:
/// command processing, presented phase/turn/step snapshots, selection changes, pending-command
/// availability changes, presentation catch-up transitions and game replacement all invalidate the
/// stream; the snapshot is then built on the UI dispatcher.
/// </summary>
public sealed class UnitState : IEquatable<UnitState>
{
    public Guid UnitId { get; init; }
    public HexPosition? Position { get; init; }
    public bool IsDeployed { get; init; }
    public IUnit? SelectedUnit { get; init; }
    public UnitSelectionKind SelectionKind { get; init; }
    public IReadOnlyList<StateAction> Actions { get; init; } = [];
    public bool IsWeaponsPhase { get; init; }
    public HexDirection? TorsoDirection { get; init; }
    public int TotalMaxArmor { get; init; }
    public int TotalCurrentArmor { get; init; }
    public int TotalMaxStructure { get; init; }
    public int TotalCurrentStructure { get; init; }
    public IReadOnlyCollection<UiEvent> Events { get; init; } = [];
    public UnitStatus Status { get; init; }
    public bool IsProne { get; init; }
    public bool IsImmobile { get; init; }
    public int CurrentHeat { get; init; }
    public MovementPath? MovementTaken { get; init; }

    /// <summary>
    /// Whether the unit has declared a Charge or DFA. The recorded path overlay depends on it, so it
    /// participates in change detection even when the path itself does not change.
    /// </summary>
    public bool HasDeclaredMovementAttack { get; init; }

    /// <summary>
    /// Whether the unit's committed movement overlay should animate its dots in the current
    /// presentation state. Participates in change detection so motion-only changes reconcile
    /// without rebuilding the retained segments.
    /// </summary>
    public bool AnimateMovementDots { get; init; }

    /// <summary>
    /// Bitmask of all destroyed part locations. Blowing off a part does not change its armor or
    /// structure totals, so destruction participates in change detection for damage visuals. The
    /// control resolves its package-specific destroyed-limb mask signature when applying the state.
    /// </summary>
    public int DestroyedLocationSignature { get; init; }

    public bool Equals(UnitState? other)
    {
        if (other == null) return false;

        return UnitId == other.UnitId &&
               EqualsUnitState(other) &&
               EqualsPresentationState(other) &&
               EqualsDamageState(other);
    }

    private bool EqualsUnitState(UnitState other) =>
        ArePositionsEqual(Position, other.Position) &&
        IsDeployed == other.IsDeployed &&
        TorsoDirection == other.TorsoDirection &&
        TotalMaxArmor == other.TotalMaxArmor &&
        TotalCurrentArmor == other.TotalCurrentArmor &&
        TotalMaxStructure == other.TotalMaxStructure &&
        TotalCurrentStructure == other.TotalCurrentStructure &&
        Status == other.Status &&
        IsProne == other.IsProne &&
        IsImmobile == other.IsImmobile &&
        CurrentHeat == other.CurrentHeat;

    private bool EqualsPresentationState(UnitState other) =>
        ReferenceEquals(SelectedUnit, other.SelectedUnit) &&
        SelectionKind == other.SelectionKind &&
        AreActionsEqual(Actions, other.Actions) &&
        IsWeaponsPhase == other.IsWeaponsPhase &&
        AnimateMovementDots == other.AnimateMovementDots;

    private bool EqualsDamageState(UnitState other) =>
        HasDeclaredMovementAttack == other.HasDeclaredMovementAttack &&
        DestroyedLocationSignature == other.DestroyedLocationSignature &&
        AreMovementPathsEqual(MovementTaken, other.MovementTaken) &&
        AreEventsEqual(Events, other.Events);

    public override bool Equals(object? obj)
    {
        return Equals(obj as UnitState);
    }

    public override int GetHashCode()
    {
        return HashCode.Combine(
            UnitId,
            HashCode.Combine(
                Position?.GetHashCode() ?? 0,
                IsDeployed.GetHashCode(),
                SelectedUnit?.GetHashCode() ?? 0,
                IsWeaponsPhase.GetHashCode(),
                TorsoDirection?.GetHashCode() ?? 0),
            Status,
            HashCode.Combine(TotalCurrentArmor, TotalCurrentStructure),
            HashCode.Combine(CurrentHeat, MovementTaken?.GetHashCode() ?? 0, SelectionKind.GetHashCode(),
                HasDeclaredMovementAttack.GetHashCode(), AnimateMovementDots.GetHashCode(),
                DestroyedLocationSignature, IsProne.GetHashCode(), IsImmobile.GetHashCode()));
    }

    private static bool ArePositionsEqual(HexPosition? pos1, HexPosition? pos2)
    {
        if (pos1 == null && pos2 == null) return true;
        if (pos1 == null || pos2 == null) return false;
        return Math.Abs(pos1.Coordinates.H - pos2.Coordinates.H) < 0.01 &&
               Math.Abs(pos1.Coordinates.V - pos2.Coordinates.V) < 0.01 &&
               pos1.Facing == pos2.Facing;
    }

    private static bool AreActionsEqual(IReadOnlyList<StateAction> actions1, IReadOnlyList<StateAction> actions2)
    {
        if (ReferenceEquals(actions1, actions2)) return true;
        if (actions1.Count != actions2.Count) return false;
        for (var i = 0; i < actions1.Count; i++)
        {
            var left = actions1[i];
            var right = actions2[i];
            // OnExecute is a fresh closure per snapshot; compare the state the UI renders instead.
            if (left.Label != right.Label ||
                left.IsVisible != right.IsVisible ||
                left.IsEnabled != right.IsEnabled ||
                left.DisabledReason != right.DisabledReason ||
                left.IsPrimaryAction != right.IsPrimaryAction)
            {
                return false;
            }
        }

        return true;
    }

    private static bool AreEventsEqual(IReadOnlyCollection<UiEvent> events1, IReadOnlyCollection<UiEvent> events2)
    {
        // Only check if there are any events: the queue is drained when a state with events is applied.
        return events1.Count == 0 && events2.Count == 0;
    }

    private static bool AreMovementPathsEqual(MovementPath? path1, MovementPath? path2)
    {
        if (ReferenceEquals(path1, path2)) return true;
        if (path1 is null || path2 is null) return false;
        return path1.Equals(path2) && path1.TotalCost == path2.TotalCost;
    }
}
