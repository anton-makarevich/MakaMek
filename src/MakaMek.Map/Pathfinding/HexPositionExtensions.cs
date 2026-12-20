using Sanet.MakaMek.Map.Models;

namespace Sanet.MakaMek.Map.Pathfinding;

/// <summary>
/// Expands one walking position into the legal transitions of its adjacent hexes, applying the
/// prohibited-hex and movement-budget rules shared by pathfinding and reachability.
/// </summary>
internal static class HexPositionExtensions
{
    extension(HexPosition position)
    {
        public IEnumerable<HexTraversalStep> ExpandTraversals(
            IHexGrid grid,
            IHexMovementRules movementRules,
            IReadOnlySet<HexCoordinates> prohibitedHexes,
            int unitHeight,
            int? maxLevelChange,
            int currentCost,
            int maxMovementPoints)
        {
            var currentHex = grid.GetHex(position.Coordinates);
            if (currentHex is null) yield break;

            foreach (var neighbour in position.Coordinates.GetAllNeighbours())
            {
                var neighbourHex = grid.GetHex(neighbour);
                if (neighbourHex is null || prohibitedHexes.Contains(neighbour))
                    continue;

                var requiredFacing = position.Coordinates.GetDirectionToNeighbour(neighbour);
                var turningCost = position.GetTurningCost(requiredFacing);

                foreach (var transition in movementRules.GetTransitions(
                             currentHex,
                             neighbourHex,
                             position.Surface,
                             unitHeight,
                             maxLevelChange))
                {
                    // Compare in a wider type first: a rule can price a step high enough that
                    // summing in int would wrap and let an over-budget step through.
                    var totalCost = (long)currentCost + transition.MovementCost + turningCost;
                    if (totalCost > maxMovementPoints)
                        continue;

                    yield return new HexTraversalStep(
                        currentHex,
                        neighbourHex,
                        requiredFacing,
                        transition,
                        (int)totalCost);
                }
            }
        }
    }
}
