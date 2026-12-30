using Sanet.MakaMek.Core.Models.Game.Mechanics.Movement;
using Sanet.MakaMek.Core.Models.Units;
using Sanet.MakaMek.Core.Models.Units.Mechs;
using Sanet.MakaMek.Map.Models;

namespace Sanet.MakaMek.Core.Models.Map;

/// <summary>
/// Extension methods for BattleMap
/// </summary>
public static class BattleMapExtensions
{
    /// <param name="map">The battle map</param>
    extension(IBattleMap map)
    {
        /// <summary>
        /// Gets all hex coordinates that are on the edge/border of the map
        /// </summary>
        /// <returns>List of hex coordinates on the map's edge</returns>
        public List<HexCoordinates> GetEdgeHexCoordinates()
        {
            var edgeHexes = new List<HexCoordinates>();

            var width = map.Width;
            var height = map.Height;

            // Add the first row
            for (var q = 1; q <= width; q++)
            {
                edgeHexes.Add(new HexCoordinates(q, 1));
            }

            // Add the last row (only if different from the first row)
            if (height > 1)
            {
                for (var q = 1; q <= width; q++)
                {
                    edgeHexes.Add(new HexCoordinates(q, height));
                }
            }

            // Add first and last columns (excluding corners already added)
            for (var r = 2; r < height; r++)
            {
                edgeHexes.Add(new HexCoordinates(1, r));
                if (width > 1)
                {
                    edgeHexes.Add(new HexCoordinates(width, r));
                }
            }

            return edgeHexes;
        }

        /// <summary>
        /// Gets the hex coordinate of the center of the map
        /// </summary>
        /// <returns>The center hex coordinate</returns>
        public HexCoordinates GetCenterHexCoordinate()
        {
            var centerQ = (map.Width + 1) / 2;
            var centerR = (map.Height + 1) / 2;
            return new HexCoordinates(centerQ, centerR);
        }

        /// <summary>
        /// Gets all reachable coordinates for a unit with a given movement type.
        /// </summary>
        /// <param name="unit">The unit to calculate reachable coordinates for</param>
        /// <param name="movementType">The movement type to use</param>
        /// <param name="prohibitedHexes">Hexes that cannot be entered or passed through (e.g., occupied by enemy units)</param>
        /// <param name="friendlyUnitsCoordinates">Hexes occupied by friendly units (unit can pass but not stop there; its own start hex stays reachable)</param>
        /// <returns>List of coordinates that could be reached by a unit using a specified movement type</returns>
        public ReachableArea GetReachableHexesForUnit(
            IUnit unit,
            MovementType movementType,
            IReadOnlySet<HexCoordinates> prohibitedHexes,
            IReadOnlySet<HexCoordinates> friendlyUnitsCoordinates)
        {
            if (unit.Position == null)
                return new ReachableArea([], []);

            var movementPoints = unit.GetMovementPoints(movementType);
            var canMoveBackward = unit.CanMoveBackward(movementType);
            return map.GetReachableHexesForPosition(unit.Position,
                movementPoints,
                canMoveBackward,
                movementType,
                prohibitedHexes,
                friendlyUnitsCoordinates,
                unit.Height,
                unit.MaxLevelChangeForward,
                unit.MaxLevelChangeBackward);
        }

        /// <summary>
        /// Finds all possible paths from a start position to a target hex, considering all possible facing directions.
        /// </summary>
        /// <param name="startPosition">The starting position with facing</param>
        /// <param name="targetHex">The target hex coordinates</param>
        /// <param name="movementType">The type of movement (Jump, Walk, Run)</param>
        /// <param name="movementPoints">Available movement points</param>
        /// <param name="reachableArea">Reachability data containing forward and backward reachable hexes</param>
        /// <param name="unitHeight">Unit height</param>
        /// <param name="maxLevelChangeForward">Number of levels a unit can pass when moving forward</param>
        /// <param name="maxLevelChangeBackward">Number of levels a unit can pass when moving backward</param>
        /// <param name="prohibitedHexes">Hexes that cannot be entered or passed through</param>
        /// <param name="pathFindingMode">The pathfinding strategy to use (the shortest or longest path)</param>
        /// <param name="targetSurface">The surface to use for the destination hex (defaults to Ground)</param>
        /// <param name="approachWaypointOffset">Extra levels added to the jump approach waypoint.
        /// The rules layer supplies the value. When 0, the map builds the raw profile.</param>
        /// <returns>Dictionary mapping each valid facing direction to the path that reaches that facing</returns>
        public Dictionary<HexDirection, MovementPath> GetPathsToHexWithAllFacings(
            HexPosition startPosition,
            HexCoordinates targetHex,
            MovementType movementType,
            int movementPoints,
            ReachableArea reachableArea,
            int unitHeight,
            int maxLevelChangeForward,
            int maxLevelChangeBackward,
            IReadOnlySet<HexCoordinates>? prohibitedHexes = null,
            PathFindingMode pathFindingMode = PathFindingMode.Shortest,
            HexSurface? targetSurface = null,
            int approachWaypointOffset = 0)
        {
            var possibleDirections = new Dictionary<HexDirection, MovementPath>();
            var isForwardReachable = reachableArea.IsForwardReachable(targetHex);
            var isBackwardReachable = reachableArea.IsBackwardReachable(targetHex);

            foreach (var direction in HexDirectionExtensions.AllDirections)
            {
                var targetPos = new HexPosition(targetHex, direction, targetSurface ?? HexSurface.Ground);
                MovementPath? path = null;

                // Try forward movement (or Jump, which ignores reachability)
                if (movementType == MovementType.Jump || isForwardReachable)
                {
                    path = map.FindPath(startPosition, targetPos, movementType, movementPoints, unitHeight, prohibitedHexes, pathFindingMode, maxLevelChange: maxLevelChangeForward, approachWaypointOffset: approachWaypointOffset);
                }

                // Try backward movement for Walk only
                if (path == null && movementType == MovementType.Walk && isBackwardReachable)
                {
                    var oppositeStartPos = startPosition.GetOppositeDirectionPosition();
                    var oppositeTargetPos = targetPos.GetOppositeDirectionPosition();

                    path = map.FindPath(oppositeStartPos, oppositeTargetPos, movementType, movementPoints, unitHeight, prohibitedHexes, pathFindingMode, maxLevelChange: maxLevelChangeBackward, approachWaypointOffset: approachWaypointOffset)
                        ?.ReverseFacing();
                }

                if (path != null)
                {
                    possibleDirections[direction] = path;
                }
            }

            return possibleDirections;
        }

        /// <summary>
        /// The movement points left on <paramref name="path"/> and the hexes the unit can still reach
        /// from its destination. Reachability is computed from the remaining points rather than the
        /// unit's full allowance, because the path may already have spent some of them.
        /// </summary>
        /// <param name="unit">The unit moving along the path.</param>
        /// <param name="path">The movement built so far.</param>
        /// <param name="prohibitedHexes">Hexes that cannot be entered or passed through.</param>
        /// <param name="friendlyUnitsCoordinates">Hexes occupied by friendly units.</param>
        public ReachableMovement GetReachableMovement(
            IUnit unit,
            MovementPath path,
            IReadOnlySet<HexCoordinates> prohibitedHexes,
            IReadOnlySet<HexCoordinates> friendlyUnitsCoordinates)
        {
            var movementType = path.MovementType;
            var remaining = path.RemainingMovementPoints(unit);
            if (unit is Mech { IsProne: true })
                return new ReachableMovement(remaining, new ReachableArea([], []));

            var area = map.GetReachableHexesForPosition(
                path.Destination,
                remaining,
                unit.CanMoveBackward(movementType),
                movementType,
                prohibitedHexes,
                friendlyUnitsCoordinates,
                unit.Height,
                unit.MaxLevelChangeForward,
                unit.MaxLevelChangeBackward);
            return new ReachableMovement(remaining, area);
        }

        /// <summary>
        /// Finds all possible paths from the path's destination to <paramref name="targetHex"/>, one
        /// per valid facing, using the movement points left on the path.
        /// </summary>
        /// <param name="unit">The unit moving along the path.</param>
        /// <param name="path">The movement built so far.</param>
        /// <param name="reachableArea">The reachability the path's destination was selected from.</param>
        /// <param name="prohibitedHexes">Hexes that cannot be entered or passed through.</param>
        /// <param name="targetHex">The destination hex to build the paths into.</param>
        /// <param name="targetSurface">The surface to use for the destination hex.</param>
        /// <param name="approachWaypointOffset">Extra levels added to the jump approach waypoint.</param>
        public Dictionary<HexDirection, MovementPath> GetPathsToHex(
            IUnit unit,
            MovementPath path,
            ReachableArea reachableArea,
            IReadOnlySet<HexCoordinates> prohibitedHexes,
            HexCoordinates targetHex,
            HexSurface? targetSurface,
            int approachWaypointOffset)
        {
            return map.GetPathsToHexWithAllFacings(
                path.Destination,
                targetHex,
                path.MovementType,
                path.RemainingMovementPoints(unit),
                reachableArea,
                unit.Height,
                unit.MaxLevelChangeForward,
                unit.MaxLevelChangeBackward,
                prohibitedHexes,
                targetSurface: targetSurface,
                approachWaypointOffset: approachWaypointOffset);
        }

        /// <summary>
        /// Gets all reachable coordinates for a unit with a given movement type.
        /// </summary>
        /// <param name="position">Position to calculate reachable hexes from</param>
        /// <param name="movementPoints">Movement points available</param>
        /// <param name="canMoveBackward">If the unit can move backward</param>
        /// <param name="movementType">The movement type to use</param>
        /// <param name="prohibitedHexes">Hexes that cannot be entered or passed through (e.g., occupied by enemy units)</param>
        /// <param name="friendlyUnitsCoordinates">Hexes occupied by friendly units (unit can pass but not stop there; its own start hex stays reachable)</param>
        /// <param name="unitHeight">Unit height in levels</param>
        /// <param name="maxLevelChangeForward">Number of levels a unit can pass when moving forward</param>
        /// <param name="maxLevelChangeBackward">Number of levels a unit can pass when moving backward</param>
        /// <returns>List of coordinates that could be reached by a unit using a specified movement type</returns>
        public ReachableArea GetReachableHexesForPosition(
            HexPosition position,
            int movementPoints,
            bool canMoveBackward,
            MovementType movementType,
            IReadOnlySet<HexCoordinates> prohibitedHexes,
            IReadOnlySet<HexCoordinates> friendlyUnitsCoordinates,
            int unitHeight,
            int maxLevelChangeForward,
            int maxLevelChangeBackward)
        {
            if (movementPoints <= 0)
                return new ReachableArea([], []);

            var startCoordinates = position.Coordinates;
            bool CanStopAt(HexReachabilityData hex) =>
                hex.Coordinates == startCoordinates || !friendlyUnitsCoordinates.Contains(hex.Coordinates);

            if (movementType == MovementType.Jump)
            {
                // For jumping, we use the simplified method that ignores terrain and facing
                var reachableHexes = map
                    .GetJumpReachableHexes(
                        position.Coordinates,
                        movementPoints,
                        prohibitedHexes,
                        position.Surface)
                    .Where(CanStopAt)
                    .ToList();

                // For jumping, there's no forward/backward distinction
                return new ReachableArea(reachableHexes, []);
            }

            // Get forward reachable hexes
            var forwardReachableHexes = map
                .GetReachableHexes(position, movementPoints, unitHeight, prohibitedHexes, maxLevelChange: maxLevelChangeForward)
                .Where(CanStopAt)
                .ToList();

            // Get backward reachable hexes if the unit can move backward
            if (!canMoveBackward)
                return new ReachableArea(forwardReachableHexes, []);
            var oppositePosition = position.GetOppositeDirectionPosition();
            var backwardReachableHexes = map
                .GetReachableHexes(oppositePosition, movementPoints, unitHeight, prohibitedHexes, maxLevelChange: maxLevelChangeBackward)
                .Where(CanStopAt)
                .ToList();

            return new ReachableArea(forwardReachableHexes, backwardReachableHexes);
        }

        /// <summary>
        /// The absolute base level of a pending Death From Above attacker's feet while it waits in
        /// its approach hex: the supplied airborne offset above the higher of the reference levels of
        /// the declared target hex and the approach hex (Total Warfare p. 150; BattleMech Manual
        /// p. 37 errata clarification). Line of sight adds the unit's height to this value.
        /// Returns <c>null</c> when either hex is missing from the map.
        /// </summary>
        /// <param name="approachPosition">The approach hex where the attacker waits.</param>
        /// <param name="declaredTargetPosition">The declared DFA target hex from the movement path.</param>
        /// <param name="airborneBaseOffset">The rules-provided DFA airborne base offset.</param>
        public int? GetDfaAirborneBaseLevel(HexPosition approachPosition,
            HexPosition declaredTargetPosition,
            int airborneBaseOffset)
        {
            var approachHex = map.GetHex(approachPosition.Coordinates);
            var targetHex = map.GetHex(declaredTargetPosition.Coordinates);
            if (approachHex == null || targetHex == null) return null;

            return Math.Max(approachHex.GetReferenceLevel(), targetHex.GetReferenceLevel())
                   + airborneBaseOffset;
        }
    }
}
