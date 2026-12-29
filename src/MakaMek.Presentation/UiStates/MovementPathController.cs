using Sanet.MakaMek.Core.Models.Game.Mechanics.Movement;
using Sanet.MakaMek.Core.Models.Map;
using Sanet.MakaMek.Core.Models.Units;
using Sanet.MakaMek.Core.Models.Units.Mechs;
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
    /// <summary>
    /// The movement types a target hex can select, cheapest first.
    /// </summary>
    private static readonly MovementType[] PreviewedMovementTypes = [MovementType.Walk, MovementType.Run];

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

        host.SelectedPath = MovementPath.CreateSingleSegmentPath(unit.Position, movementType);
        host.HighlightReachableHexes();
        host.TransitionTo(MovementStep.SelectingTargetHex);
    }

    /// <summary>
    /// Handles a hex picked before a movement type: the cheapest previewed type that reaches it is
    /// selected as if it was picked from the menu, and the hex becomes its first target.
    /// </summary>
    public static void HandlePreviewHex(IMovementHost host, Hex hex, MovementAttackCoordinator attacks)
    {
        if (host.SelectedPath != null || host.SelectedUnit?.Position is not { } position) return;
        if (hex.Coordinates == position.Coordinates) return;
        if (MovementDeclarationController.TryHandleEnemyHex(host, attacks, hex)) return;

        foreach (var movementType in PreviewedMovementTypes)
        {
            if (!host.Reachability.TryGetValue(movementType, out var area)
                || !area.IsHexReachable(hex.Coordinates)) continue;

            SelectMovementType(host, movementType);
            HandleTargetHex(host, hex, attacks);
            return;
        }
    }

    /// <summary>
    /// Highlights what the selected path can still reach, or every previewed movement type while no
    /// type is selected.
    /// </summary>
    public static void Highlight(IMovementHost host, MovementAttackCoordinator attacks)
    {
        // Until the first target is picked the unit has not moved, so the previewed areas stay valid.
        var known = host.Step == MovementStep.SelectingMovementType
            ? host.Reachability
            : new Dictionary<MovementType, ReachableArea>();

        ClearHighlighting(host);

        if (host.SelectedUnit is { } unit && host.Game?.BattleMap is { } battleMap)
        {
            var paths = host.SelectedPath is { } path ? [path] : GetPreviewPaths(unit);
            host.Reachability = paths.ToDictionary(
                item => item.MovementType,
                item => known.TryGetValue(item.MovementType, out var area)
                    ? area
                    : battleMap.GetReachableMovement(
                        unit, item, host.Board.ProhibitedHexes, host.Board.FriendlyUnitHexes).Area);

            host.ViewModel.HighlightRegions(BuildRegions(paths, host.Reachability));
            MovementDeclarationController.UpdateCandidates(host, attacks, paths);
        }

        host.ViewModel.NotifyStateChanged();
    }

    private static List<MovementPath> GetPreviewPaths(IUnit unit)
    {
        if (unit.Position is not { } position
            || unit.IsImmobile
            || unit.GetMovementPoints(MovementType.Walk) < 1) return [];

        return
        [
            .. PreviewedMovementTypes
                .Where(type => type != MovementType.Run || unit is Mech { CanRun: true })
                .Select(type => MovementPath.CreateSingleSegmentPath(position, type))
        ];
    }

    /// <summary>
    /// One highlight per hex: a hex several types can reach belongs to the first of them.
    /// </summary>
    private static Dictionary<HexCoordinates, IHexHighlightType> BuildRegions(
        IReadOnlyList<MovementPath> paths,
        IReadOnlyDictionary<MovementType, ReachableArea> reachability)
    {
        var regions = new Dictionary<HexCoordinates, IHexHighlightType>();
        foreach (var movementType in paths.Select(path => path.MovementType))
        {
            var highlight = new MovementReachableHighlight(movementType);
            foreach (var coordinates in reachability[movementType].AllReachableCoordinates)
                regions.TryAdd(coordinates, highlight);
        }

        return regions;
    }

    public static void ClearHighlighting(IMovementHost host)
    {
        if (host.Reachability.Count > 0)
        {
            host.ViewModel.RemoveHighlight<MovementReachableHighlight>(
                host.Reachability.Values.SelectMany(area => area.AllReachableCoordinates).ToHashSet());
        }

        host.Reachability = new Dictionary<MovementType, ReachableArea>();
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
            || host.SelectedPath is not { } selectedPath
            || host.Game == null
            || !host.Reachability.TryGetValue(selectedPath.MovementType, out var reachability)) return;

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
            || !host.Reachability.TryGetValue(path.MovementType, out var reachability)) return;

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
        if (movementType is MovementType.Walk or MovementType.Run
            && remainingMp > 0
            && host.SelectedUnit is not Mech { IsProne: true })
        {
            host.HighlightReachableHexes();
        }
        else
        {
            // Reachability is not recomputed from the new destination (a jump, a prone rotation, or
            // a path that used every MP), so the candidates and their highlights are stale.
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
        // A prone mech cannot leave its hex, so there is no next target hex to select.
        if (host.SelectedUnit is Mech { IsProne: true }) return;

        // An enemy hex can open a Charge/DFA declaration even in the confirmation step.
        if (MovementDeclarationController.TryHandleEnemyHex(host, attacks, hex)) return;

        // Reset selection if clicked outside reachable hexes during the confirmation step
        // This matches the behavior in the target and direction steps
        if (host.SelectedPath is { } selectedPath
            && host.Reachability.TryGetValue(selectedPath.MovementType, out var reachability)
            && !reachability.IsHexReachable(hex.Coordinates))
        {
            MovementUnitSelectionController.Reset(host);
            return;
        }

        if (host.SelectedPath?.MovementType is not (MovementType.Walk or MovementType.Run)) return;
        if ((host.SelectedPath?.RemainingMovementPoints(host.SelectedUnit) ?? 0) <= 0) return;
        HandleTargetHex(host, hex, attacks);
    }
}
