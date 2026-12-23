using Sanet.MakaMek.Core.Models.Units;
using Sanet.MakaMek.Map.Models;

namespace Sanet.MakaMek.Presentation.UiStates;

/// <summary>
/// What a selection request does to <see cref="WeaponsAttackState"/> in its current sub-step.
/// </summary>
internal enum WeaponsAttackSelectionOutcome
{
    /// <summary>The request is rejected: nothing changes and nothing is notified.</summary>
    Ignore,

    /// <summary>The candidate becomes the attacking unit and the state advances to action selection.</summary>
    SelectAttacker,

    /// <summary>The candidate becomes the target of the current attacker.</summary>
    SelectTarget,

    /// <summary>The candidate is not part of this sub-step: nothing changes, but listeners are notified.</summary>
    NotifyOnly
}

/// <summary>
/// The admissibility rules for picking a unit in the weapons attack phase: an own, live unit that has
/// not declared yet can attack, an enemy inside a weapon's reach can be targeted. Exposed as an
/// extension on <see cref="WeaponsAttackStep"/> so the decision can be unit tested without an
/// Avalonia view model.
/// </summary>
internal static class WeaponsAttackSelectionExtensions
{
    extension(WeaponsAttackStep step)
    {
        /// <summary>
        /// Decides what selecting <paramref name="candidate"/> means in this sub-step.
        /// </summary>
        /// <param name="candidate">The unit the player picked, if any.</param>
        /// <param name="canAct">Whether the active player may act at all right now.</param>
        /// <param name="activePlayerId">Id of the active player, or <c>null</c> when unknown.</param>
        /// <param name="weaponRanges">The current per-weapon reachable hexes.</param>
        /// <param name="attackerCanTarget">Whether the current attacker is set, can fire weapons, and is not immobile.</param>
        public WeaponsAttackSelectionOutcome DecideWeaponsAttackSelection(
            IUnit? candidate,
            bool canAct,
            Guid? activePlayerId,
            IEnumerable<HashSet<HexCoordinates>> weaponRanges,
            bool attackerCanTarget)
        {
            if (!canAct || candidate is not { } unit || unit.IsOutOfCommission)
                return WeaponsAttackSelectionOutcome.Ignore;

            if (step == WeaponsAttackStep.SelectingUnit)
            {
                return CanSelectAttacker(unit, activePlayerId)
                    ? WeaponsAttackSelectionOutcome.SelectAttacker
                    : WeaponsAttackSelectionOutcome.Ignore;
            }

            if (step == WeaponsAttackStep.ActionSelection)
            {
                if (CanSelectAttacker(unit, activePlayerId))
                    return WeaponsAttackSelectionOutcome.SelectAttacker;

                return CanSelectTarget(unit, activePlayerId, weaponRanges, attackerCanTarget)
                    ? WeaponsAttackSelectionOutcome.SelectTarget
                    : WeaponsAttackSelectionOutcome.Ignore;
            }

            if (step == WeaponsAttackStep.TargetSelection)
            {
                return CanSelectTarget(unit, activePlayerId, weaponRanges, attackerCanTarget)
                    ? WeaponsAttackSelectionOutcome.SelectTarget
                    : WeaponsAttackSelectionOutcome.Ignore;
            }

            // A sub-step that does not take unit selections (weapon configuration) leaves the selection
            // untouched, but the state still repaints.
            return WeaponsAttackSelectionOutcome.NotifyOnly;
        }
    }

    private static bool CanSelectAttacker(IUnit candidate, Guid? activePlayerId) =>
        candidate.Owner?.Id == activePlayerId
        && !candidate.HasDeclaredWeaponAttack;

    private static bool CanSelectTarget(
        IUnit candidate,
        Guid? activePlayerId,
        IEnumerable<HashSet<HexCoordinates>> weaponRanges,
        bool attackerCanTarget) =>
        attackerCanTarget
        && candidate.Owner?.Id != activePlayerId
        && candidate.Position is { } position
        && weaponRanges.Any(range => range.Contains(position.Coordinates));
}
