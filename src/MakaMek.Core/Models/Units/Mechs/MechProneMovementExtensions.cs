using Sanet.MakaMek.Map.Data;
using Sanet.MakaMek.Map.Models;
using Sanet.MakaMek.Map.Models.MovementCosts;

namespace Sanet.MakaMek.Core.Models.Units.Mechs;

/// <summary>
/// Movement paths for a prone 'Mech rotating in place. Exposed as behavior on <see cref="Mech"/> so the
/// mech itself only carries the values.
/// </summary>
public static class MechProneMovementExtensions
{
    extension(Mech mech)
    {
        /// <summary>
        /// Faces a prone mech can rotate to for the given number of steps, each with its rotation cost.
        /// </summary>
        public Dictionary<HexDirection, MovementPath> GetProneRotationPaths(
            int maxRotateSteps,
            MovementType movementType = MovementType.Walk)
        {
            var paths = new Dictionary<HexDirection, MovementPath>();
            if (mech.Position is not { } position || mech.Facing is not { } currentFacing) return paths;

            for (var steps = 1; steps <= maxRotateSteps; steps++)
            {
                Add(position, currentFacing.Rotate(steps), steps);

                if (steps == 3) break; // The opposite direction is already reached at 3 steps

                Add(position, currentFacing.Rotate(-steps), steps);
            }

            return paths;

            void Add(HexPosition start, HexDirection direction, int cost)
            {
                paths[direction] = new MovementPath([
                    new PathSegment(
                        start,
                        start with { Facing = direction },
                        [
                            new RotationMovementCost
                            {
                                FromFacing = start.Facing,
                                ToFacing = direction,
                                Value = cost
                            }
                        ])
                ], movementType);
            }
        }

        /// <summary>
        /// A prone mech may only rotate in its own hex: a move path is legal only when it is not a
        /// jump and every segment stays in the mech's current hex (Total Warfare, p. 49).
        /// </summary>
        public bool IsMovementPathLegalWhileProne(
            MovementType movementType,
            IReadOnlyList<PathSegmentData> segments)
        {
            if (!mech.IsProne) return true;
            if (movementType == MovementType.Jump) return false;
            if (mech.Position is not { } position) return false;

            var currentCoordinates = position.Coordinates.ToData();
            return segments.All(segment =>
                segment.From.Coordinates == currentCoordinates
                && segment.To.Coordinates == currentCoordinates);
        }
    }
}
