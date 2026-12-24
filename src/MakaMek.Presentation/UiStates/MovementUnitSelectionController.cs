using Sanet.MakaMek.Core.Models.Units;
using Sanet.MakaMek.Core.Models.Units.Mechs;
using Sanet.MakaMek.Map.Models;

namespace Sanet.MakaMek.Presentation.UiStates;

/// <summary>
/// Unit selection for <see cref="MovementState"/>: which unit may be picked, adopting it into the
/// state, and clearing the selection again. Kept out of the state so the state does not depend on
/// the unit status rules.
/// </summary>
internal static class MovementUnitSelectionController
{
    public static bool CanSelect(IMovementHost host, IUnit? unit)
    {
        if (unit == null) return true;
        if (unit.IsOutOfCommission) return false;
        // The post-standup flow keeps its selected unit until the move completes; offering another
        // unit would be a no-op, so it must not be listed as selectable either.
        if (host.IsPostStandupMovement && host.SelectedUnit is not null) return false;
        if (host.DeferredUnitId is not { } lockedId) return true;
        return unit.Id == lockedId;
    }

    public static void Apply(IMovementHost host, IUnit? value)
    {
        if (!host.CanPlayerAct) return;
        // A pending Charge/DFA declaration owns the unit until it is confirmed or cancelled.
        if (host.PendingAttack != null) return;
        // The post-standup flow owns the selected unit until the move completes, matching Reset's
        // guard so a switch cannot discard the remaining movement. An empty selection still falls
        // through so recovery paths can re-adopt the unit.
        if (host.IsPostStandupMovement && host.SelectedUnit is not null) return;

        if (value == null)
        {
            Reset(host);
            return;
        }

        if (!CanSelect(host, value)) return;

        if (value.HasMoved && value.Id != host.DeferredUnitId) return;
        if (value == host.SelectedUnit && host.Step != MovementStep.SelectingUnit) return;

        host.ClearHighlighting();
        host.SelectedUnit = value;
        host.Builder.SetUnit(value);
        host.IsPostStandupMovement = false;
        host.TransitionTo(MovementStep.SelectingMovementType);
        if (CanPreviewMovement(host, value))
        {
            host.SelectedPath = null;
            host.HighlightReachableHexes();
        }
        host.ViewModel.NotifySelectedUnitChanged();
    }

    /// <summary>
    /// A prone unit has to stand up first and a fallen unit keeps its declared movement type, so
    /// neither can choose the type by its target hex.
    /// </summary>
    private static bool CanPreviewMovement(IMovementHost host, IUnit unit) =>
        host.DeferredUnitId == null && unit is not Mech { IsProne: true };

    public static bool HandleFromHex(IMovementHost host, Hex hex)
    {
        var unit = host.ViewModel.Units.FirstOrDefault(u => u.Position?.Coordinates == hex.Coordinates);
        if (unit == null) return false;

        if (unit == host.SelectedUnit)
        {
            if (host.Step != MovementStep.SelectingUnit) return false;
            Apply(host, null);
            return true;
        }

        if (unit.Owner?.Id != host.Game?.PhaseStepState?.ActivePlayer.Id) return false;
        if (!CanSelect(host, unit)) return false;

        Apply(host, null);
        Apply(host, unit);
        return true;
    }

    public static void Reset(IMovementHost host)
    {
        if (host.IsPostStandupMovement) return;
        if (host.SelectedUnit == null) return;

        host.SelectedUnit = null;
        host.Builder.Reset();
        host.ClearPendingDeclaration();
        host.ViewModel.HideMovementPath();
        host.ViewModel.HideDirectionSelector();
        host.ViewModel.HideSurfaceSelector();
        host.ClearHighlighting();
        host.TransitionTo(MovementStep.SelectingUnit);
        host.ViewModel.NotifySelectedUnitChanged();
    }
}
