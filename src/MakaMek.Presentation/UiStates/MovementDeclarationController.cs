using Sanet.MakaMek.Core.Models.Units;
using Sanet.MakaMek.Map.Models;

namespace Sanet.MakaMek.Presentation.UiStates;

/// <summary>
/// Charge/DFA target discovery for <see cref="MovementState"/>: keeps the candidate set and its
/// highlights in sync with reachability and resolves enemy-hex clicks to a declaration.
/// </summary>
internal static class MovementDeclarationController
{
    public static void UpdateCandidates(
        IMovementHost host,
        MovementAttackCoordinator attacks,
        MovementType movementType,
        int remainingMp)
    {
        if (host.Game is not { } game)
        {
            host.AttackCandidates = new Dictionary<IUnit, MovementAttackCandidate>();
            return;
        }

        var candidates = MovementAttackCoordinator.FindCandidates(
            game, host.SelectedUnit, host.SelectedPath, host.Board, movementType, remainingMp);
        host.AttackCandidates = candidates;
        attacks.Highlight(candidates, movementType);
    }

    public static bool TryHandleEnemyHex(IMovementHost host, MovementAttackCoordinator attacks, Hex hex)
    {
        if (host.Game?.PhaseStepState?.ActivePlayer is not { } activePlayer) return false;

        var enemies = host.ViewModel.Units
            .Where(unit =>
                unit.Position?.Coordinates == hex.Coordinates
                && unit.Owner?.Id != activePlayer.Id)
            .ToList();
        if (enemies.Count == 0) return false;

        // Several enemies can share a hex; prefer the first one that is a legal target.
        foreach (var enemy in enemies)
        {
            if (!host.AttackCandidates.TryGetValue(enemy, out var candidate)) continue;
            MovementAttackDeclarationController.Open(host, attacks, candidate);
            break;
        }

        return true;
    }

    public static void HandlePendingHexSelection(
        IMovementHost host,
        MovementAttackCoordinator attacks,
        Hex hex)
    {
        if (host.PendingAttack?.Target is not { } target) return;

        var otherUnit = host.ViewModel.Units.FirstOrDefault(unit =>
            unit.Position?.Coordinates == hex.Coordinates
            && unit.Id != target.Id);
        if (otherUnit == null) return;

        if (host.AttackCandidates.TryGetValue(otherUnit, out var candidate))
            MovementAttackDeclarationController.Open(host, attacks, candidate);
    }
}
