using Sanet.MakaMek.Core.Data.Game.Mechanics.PhysicalAttacks;
using Sanet.MakaMek.Core.Models.Game.Phases;
using Sanet.MakaMek.Core.Models.Units.Components.Weapons;
using Sanet.MakaMek.Core.Utils;
using Sanet.MakaMek.Map.Models;

namespace Sanet.MakaMek.Core.Models.Units;

public static class UnitExtensions
{
    /// <param name="unit">The unit to clone</param>
    extension(IUnit unit)
    {
        /// <summary>
        /// Creates a deep copy of the unit's own facts by converting it to data and recreating it.
        /// Position and pilot are not copied: consumers that need them must deploy or assign a pilot explicitly.
        /// </summary>
        /// <param name="mechFactory">The factory to use for creating the cloned unit</param>
        /// <returns>A new unit instance with the same own facts as the original</returns>
        public Unit CloneUnit(IMechFactory mechFactory)
        {
            var data = unit.ToData();
            return mechFactory.Create(data);
        }

        /// <summary>
        /// Whether the unit is a Death From Above attacker still waiting in its approach hex. Such a
        /// unit is airborne for line-of-sight purposes during the Weapon Attack Phase; the airborne
        /// base level is stored on <see cref="IUnit.Position"/> by the shared move handler.
        /// </summary>
        public bool IsAirborneDfaAttacker =>
            unit.HasPendingMovementAttack
            && unit.DeclaredPhysicalAttack.IsDfa()
            && unit.Position?.AirborneLevel is not null;

        /// <summary>
        /// Whether the unit has finished its action in the given phase.
        /// </summary>
        public bool HasFinishedPhaseAction(PhaseNames phase) => phase switch
        {
            PhaseNames.Deployment => unit.IsDeployed,
            PhaseNames.Movement => unit.HasMoved,
            PhaseNames.WeaponsAttack => unit.HasDeclaredWeaponAttack,
            PhaseNames.PhysicalAttack => unit.HasDeclaredPhysicalAttack || unit.HasSkippedPhysicalAttack,
            _ => false
        };

        /// <summary>
        /// Whether the unit still has to act in the given phase.
        /// </summary>
        public bool IsStillToActIn(PhaseNames phase) =>
            !unit.IsOutOfCommission && !unit.HasFinishedPhaseAction(phase);

        /// <summary>
        /// Determines the direction an attack enters this unit's hex, taken from this unit's own
        /// facing. A missing position on either unit falls back to the front.
        /// </summary>
        /// <param name="attacker">The attacking unit.</param>
        /// <returns>The direction of the attack relative to this unit.</returns>
        public HitDirection GetAttackDirection(IUnit? attacker)
        {
            if (attacker?.Position == null || unit.Position == null)
                return HitDirection.Front;

            return unit.GetAttackDirectionFrom(attacker.Position.Coordinates);
        }

        /// <summary>
        /// Determines the direction an attack enters this unit's hex from an explicit origin
        /// coordinate, measured against this unit's own facing. A Death From Above uses the hex
        /// where the attacker started its jump instead of its airborne position.
        /// </summary>
        /// <param name="fromCoordinates">The hex the attack is measured from.</param>
        /// <returns>The direction of the attack relative to this unit.</returns>
        public HitDirection GetAttackDirectionFrom(HexCoordinates fromCoordinates)
        {
            if (unit.Position == null || unit.Position.Coordinates == fromCoordinates)
                return HitDirection.Front;

            var arc = unit.Position.Coordinates.GetFiringArc(
                fromCoordinates,
                unit.Position.Facing);

            return arc switch
            {
                FiringArc.Left => HitDirection.Left,
                FiringArc.Right => HitDirection.Right,
                FiringArc.Rear => HitDirection.Rear,
                _ => HitDirection.Front
            };
        }

        /// <summary>
        /// The cluster split of the weapon mounted at an attack assignment on this unit. Reading it
        /// from the weapon itself keeps the visual layer aligned with the definition the damage
        /// resolution used; a missing weapon falls back to a single projectile.
        /// </summary>
        /// <param name="location">Mount location from the weapon's primary assignment.</param>
        /// <param name="firstSlot">First critical slot from the weapon's primary assignment.</param>
        public (int ClusterSize, int ClusterCount) GetMountedWeaponClusters(
            PartLocation location,
            int firstSlot)
        {
            var weapon = unit.GetMountedComponentAtLocation<Weapon>(location, firstSlot);
            return (weapon?.ClusterSize ?? 1, weapon?.Clusters ?? 1);
        }
    }
}
