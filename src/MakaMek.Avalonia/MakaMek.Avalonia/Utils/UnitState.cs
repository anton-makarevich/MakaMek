using System;
using System.Collections.Generic;
using System.Linq;
using Sanet.MakaMek.Core.Events;
using Sanet.MakaMek.Core.Models.Units;
using Sanet.MakaMek.Map.Models;
using Sanet.MakaMek.Presentation.Models.Assets;
using Sanet.MakaMek.Presentation.UiStates;

namespace Sanet.MakaMek.Avalonia.Utils;

internal class UnitState : IEquatable<UnitState>
{
    public HexPosition? Position { get; init; }
    public bool IsDeployed { get; init; }
    public object? SelectedUnit { get; init; }
    public UnitSelectionKind SelectionKind { get; init; }
    public IEnumerable<StateAction> Actions { get; init; } = [];
    public bool IsWeaponsPhase { get; init; }
    public HexDirection? TorsoDirection { get; init; }
    public int TotalMaxArmor { get; init; }
    public int TotalCurrentArmor { get; init; }
    public int TotalMaxStructure { get; init; }
    public int TotalCurrentStructure { get; init; }
    public IReadOnlyCollection<UiEvent> Events { get; init; } = [];
    public UnitStatus Status { get; init; }
    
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
    /// Stable set of destroyed limbs resolved against the package's mask palette. Participates in change
    /// detection so the control rebuilds its masked atlas exactly once per destruction event.
    /// </summary>
    public int DestroyedPartSignature { get; init; }

    /// <summary>
    /// Complete per-location damage snapshot including rear-only armor changes. Participates in change
    /// detection so the control recomposes its damaged visuals only when the state changes.
    /// </summary>
    public UnitDamageSnapshot? DamageSnapshot { get; init; }

    public bool Equals(UnitState? other)
    {
        if (other == null) return false;

        return ArePositionsEqual(Position, other.Position) &&
               IsDeployed == other.IsDeployed &&
               SelectedUnit == other.SelectedUnit &&
               SelectionKind == other.SelectionKind &&
               AreActionsEqual(Actions, other.Actions) &&
               IsWeaponsPhase == other.IsWeaponsPhase &&
               TorsoDirection == other.TorsoDirection &&
               TotalMaxArmor == other.TotalMaxArmor &&
               TotalCurrentArmor == other.TotalCurrentArmor &&
               TotalMaxStructure == other.TotalMaxStructure &&
               TotalCurrentStructure == other.TotalCurrentStructure &&
               Status == other.Status &&
               CurrentHeat == other.CurrentHeat &&
               HasDeclaredMovementAttack == other.HasDeclaredMovementAttack &&
               AnimateMovementDots == other.AnimateMovementDots &&
               DestroyedPartSignature == other.DestroyedPartSignature &&
               Equals(DamageSnapshot, other.DamageSnapshot) &&
               AreMovementPathsEqual(MovementTaken, other.MovementTaken) &&
               AreEventsEqual(Events, other.Events);
    }

    public override bool Equals(object? obj)
    {
        return Equals(obj as UnitState);
    }

    public override int GetHashCode()
    {
        // Simple implementation that considers the main properties
        return HashCode.Combine(
            Position?.GetHashCode() ?? 0,
            IsDeployed.GetHashCode(),
            SelectedUnit?.GetHashCode() ?? 0,
            IsWeaponsPhase.GetHashCode(),
            TorsoDirection?.GetHashCode() ?? 0,
            Status,
            HashCode.Combine(TotalCurrentArmor, TotalCurrentStructure),
            HashCode.Combine(CurrentHeat, MovementTaken?.GetHashCode() ?? 0, SelectionKind.GetHashCode(),
                HasDeclaredMovementAttack.GetHashCode(), AnimateMovementDots.GetHashCode(), DestroyedPartSignature,
                DamageSnapshot?.GetHashCode() ?? 0)
        );
    }

    private bool ArePositionsEqual(HexPosition? pos1, HexPosition? pos2)
    {
        if (pos1 == null && pos2 == null) return true;
        if (pos1 == null || pos2 == null) return false;
        return Math.Abs(pos1.Coordinates.H - pos2.Coordinates.H) < 0.01 &&
               Math.Abs(pos1.Coordinates.V - pos2.Coordinates.V) < 0.01 &&
               pos1.Facing == pos2.Facing;
    }

    private static bool AreActionsEqual(IEnumerable<StateAction> actions1, IEnumerable<StateAction> actions2)
    {
        var list1 = actions1.ToList();
        var list2 = actions2.ToList();

        if (list1.Count != list2.Count) return false;
        for(var i = 0; i < list1.Count; i++)
        {
            if (!list1[i].Equals(list2[i])) return false;
        }
        return true;
    }

    private bool AreEventsEqual(IEnumerable<UiEvent> events1, IEnumerable<UiEvent> events2)
    {
        // Only check if there are any events, since we're just interested in 
        // whether there are new events to process
        return !events1.Any() && !events2.Any();
    }

    private bool AreMovementPathsEqual(MovementPath? path1, MovementPath? path2)
    {
        if (path1 is null || path2 is null)
            return false;
        if (path1.Start != path2.Start)
            return false;
        if (path1.Destination != path2.Destination)
            return false;
        if (path1.TotalCost != path2.TotalCost)
            return false;
        return true;
    }
}