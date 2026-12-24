using Sanet.MakaMek.Core.Models.Game.Mechanics.Movement;
using Sanet.MakaMek.Core.Models.Units;
using Sanet.MakaMek.Map.Models;

namespace Sanet.MakaMek.Presentation.UiStates;

/// <summary>
/// Charge/DFA target discovery for <see cref="MovementState"/>: keeps the candidate set and its
/// highlights in sync with reachability and resolves enemy-hex clicks to a declaration.
/// </summary>
internal static class MovementDeclarationController
{
    /// <summary>
    /// Finds the attack targets for the supplied paths. A target reachable by several movement types
    /// keeps the candidate of the first path, so the paths must be ordered by preference.
    /// </summary>
    public static void UpdateCandidates(
        IMovementHost host,
        MovementAttackCoordinator attacks,
        IReadOnlyList<MovementPath> paths)
    {
        var candidates = new Dictionary<IUnit, MovementAttackCandidate>();
        host.AttackCandidates = candidates;
        if (host.Game is not { } game || paths.Count == 0) return;

        foreach (var path in paths)
        {
            var found = MovementAttackCoordinator.FindCandidates(
                game, host.SelectedUnit, path, host.Board, path.MovementType,
                path.RemainingMovementPoints(host.SelectedUnit), candidates.Keys);
            foreach (var (target, candidate) in found)
                candidates[target] = candidate;
        }

        attacks.Highlight(candidates, paths[0].MovementType);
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
            host.OpenDeclaration(attacks, candidate);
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
            host.OpenDeclaration(attacks, candidate);
    }
}
