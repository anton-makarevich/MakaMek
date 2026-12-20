using Sanet.MakaMek.Core.Models.Game.Mechanics.Movement;
using Sanet.MakaMek.Core.Models.Map;
using Sanet.MakaMek.Core.Models.Units;
using Sanet.MakaMek.Map.Models;
using Sanet.MakaMek.Presentation.Models.Highlights;

namespace Sanet.MakaMek.Presentation.UiStates;

/// <summary>
/// Movement-type and path selection for <see cref="MovementState"/>: reachability and its
/// highlights, the target hex, surface and facing steps, and confirming the built path. Kept out of
/// the state so the state does not depend on the reachability and highlight types.
/// </summary>
internal static class MovementPathController
{
    public static void SelectMovementType(IMovementHost host, MovementType movementType)
    {
        if (!host.CanPlayerAct) return;

        var unit = host.SelectedUnit;
        if (unit?.Position == null) return;
        if (host.Step != MovementStep.SelectingMovementType) return;

        if (movementType == MovementType.StandingStill)
        {
            // For standing still, we create an empty movement path
            host.Builder.SetMovementPath(MovementPath.CreateSingleSegmentPath(unit.Position));
            host.CompleteMovement();
            return;
        }

        host.SelectedPath = new MovementPath([
                new PathSegment(unit.Position, unit.Position, [])],
            movementType);
        host.HighlightReachableHexes();
        host.TransitionTo(MovementStep.SelectingTargetHex);
    }

    public static void Highlight(IMovementHost host, MovementAttackCoordinator attacks)
    {
        if (host.SelectedPath is not { } path) return;
        var movementType = path.MovementType;

        ClearHighlighting(host);

        if (host.SelectedUnit is { } unit && host.Game?.BattleMap is { } battleMap)
        {
            var reachable = battleMap.GetReachableMovement(
                unit, path, host.Board.ProhibitedHexes, host.Board.FriendlyUnitHexes);
            host.Reachability = reachable.Area;

            host.ViewModel.HighlightCoordinates(
                reachable.Area.AllReachableCoordinates,
                new MovementReachableHighlight(movementType));

            MovementDeclarationController.UpdateCandidates(
                host, attacks, movementType, reachable.RemainingMovementPoints);
        }

        host.ViewModel.NotifyStateChanged();
    }

    public static void ClearHighlighting(IMovementHost host)
    {
        if (host.Reachability is { } reachability)
            host.ViewModel.RemoveHighlight<MovementReachableHighlight>(reachability.AllReachableCoordinates);
        host.Reachability = null;
        ClearAttackCandidates(host);
    }

    private static void ClearAttackCandidates(IMovementHost host)
    {
        MovementAttackCoordinator.ClearHighlights(host.ViewModel, host.AttackCandidates);
        host.AttackCandidates = new Dictionary<IUnit, MovementAttackCandidate>();
    }

    public static void HandleTargetHex(IMovementHost host, Hex hex, MovementAttackCoordinator attacks)
    {
        if (host.SelectedUnit?.Position == null
            || host.SelectedPath == null
            || host.Game == null
            || host.Reachability is not { } reachability) return;

        // An enemy hex is never reachable. If it can be legally charged or DFA'd it opens the
        // declaration; an ineligible enemy is ignored instead of cancelling the move.
        if (MovementDeclarationController.TryHandleEnemyHex(host, attacks, hex)) return;

        // Reset selection if clicked outside reachable hexes during target hex selection
        // BUT NOT if the unit is in post-standup movement state (must complete declared movement)
        if (!reachability.IsHexReachable(hex.Coordinates))
        {
            MovementUnitSelectionController.Reset(host);
            return;
        }

        var availableSurfaces = reachability
            .GetReachableSurfacesForCoordinate(hex.Coordinates)
            .DistinctBy(s => s.Surface)
            .ToList();

        // If only one surface, proceed directly
        if (availableSurfaces.Count == 1)
        {
            BuildPaths(host, hex.Coordinates, availableSurfaces[0].Surface);
            return;
        }

        // Multiple surfaces - pause for user selection
        host.TargetHex = hex.Coordinates;
        host.AvailableSurfaces = availableSurfaces;
        host.TransitionTo(MovementStep.SelectingSurface);
    }

    public static void HandleSurfaceSelection(IMovementHost host, HexSurface surface)
    {
        if (host.Step != MovementStep.SelectingSurface) return;
        if (host.TargetHex is not { } targetHex) return;

        BuildPaths(host, targetHex, surface);
    }

    private static void BuildPaths(IMovementHost host, HexCoordinates targetHex, HexSurface? surface)
    {
        if (host.Game is not { } game
            || host.SelectedUnit is not { } unit
            || host.SelectedPath is not { } path
            || host.Reachability is not { } reachability) return;

        host.PossibleDirections = game.BattleMap is { } map
            ? map.GetPathsToHex(
                unit, path, reachability, host.Board.ProhibitedHexes, targetHex, surface,
                game.RulesProvider.GetDfaAirborneBaseOffset())
            : [];
        RouteDirections(host, targetHex);
    }

    /// <summary>
    /// Applies the only legal direction without a selection step, or presents the direction selector
    /// when there is a choice (or none).
    /// </summary>
    public static void RouteDirections(IMovementHost host, HexCoordinates targetHex)
    {
        host.TargetHex = targetHex;

        if (host.PossibleDirections.Count == 1)
        {
            ApplyDirection(host, host.PossibleDirections.Keys.First());
            return;
        }

        host.TransitionTo(MovementStep.SelectingDirection);
    }

    public static void ConfirmDirection(IMovementHost host, HexDirection direction)
    {
        if (host.Step != MovementStep.SelectingDirection) return;
        if (!host.PossibleDirections.ContainsKey(direction)) return;

        ApplyDirection(host, direction);
    }

    private static void ApplyDirection(IMovementHost host, HexDirection direction)
    {
        var path = host.PossibleDirections[direction];

        host.SelectedPath = host.SelectedPath?.Append(path) ?? path;
        host.Builder.SetMovementPath(host.SelectedPath);

        host.ViewModel.ShowDirectionSelector(path.Destination.Coordinates, [direction]);
        host.ViewModel.ShowMovementPath(host.SelectedPath);

        var movementType = host.SelectedPath.MovementType;
        var remainingMp = host.SelectedPath?.RemainingMovementPoints(host.SelectedUnit) ?? 0;
        host.TransitionTo(MovementStep.ConfirmMovement);
        if (movementType is MovementType.Walk or MovementType.Run && remainingMp > 0)
        {
            host.HighlightReachableHexes();
        }
        else
        {
            // Reachability is not recomputed from the new destination (a jump or a path that
            // used every MP), so the candidates and their highlights are stale.
            ClearAttackCandidates(host);
        }
        host.ViewModel.NotifyStateChanged();
    }

    public static void ConfirmMovement(IMovementHost host)
    {
        if (host.Step != MovementStep.ConfirmMovement) return;

        var direction = host.ViewModel.AvailableDirections?.FirstOrDefault();
        if (direction == null || !host.PossibleDirections.TryGetValue(direction.Value, out var path))
        {
            // A cancelled movement-attack declaration restores the confirmation step after the
            // direction selector is gone; the path built so far is the move to confirm.
            if (host.SelectedPath is not { TotalCost: > 0 } pathSoFar) return;
            host.Builder.SetMovementPath(pathSoFar);
            host.CompleteMovement();
            return;
        }

        if (host.ViewModel.MovementPath == null || host.ViewModel.MovementPath.Last().To != path.Destination)
        {
            if (host.SelectedUnit?.Position == null) return;
            path = MovementPath.CreateSingleSegmentPath(host.SelectedUnit.Position);
            host.Builder.SetMovementPath(path);
        }

        host.CompleteMovement();
    }

    public static void HandleHexSelectionInConfirmStep(
        IMovementHost host,
        Hex hex,
        MovementAttackCoordinator attacks)
    {
        // An enemy hex can open a Charge/DFA declaration even in the confirmation step.
        if (MovementDeclarationController.TryHandleEnemyHex(host, attacks, hex)) return;

        // Reset selection if clicked outside reachable hexes during the confirmation step
        // This matches the behavior in the target and direction steps
        if (host.Reachability is { } reachability && !reachability.IsHexReachable(hex.Coordinates))
        {
            MovementUnitSelectionController.Reset(host);
            return;
        }

        if (host.SelectedPath?.MovementType is not (MovementType.Walk or MovementType.Run)) return;
        if ((host.SelectedPath?.RemainingMovementPoints(host.SelectedUnit) ?? 0) <= 0) return;
        HandleTargetHex(host, hex, attacks);
    }
}
