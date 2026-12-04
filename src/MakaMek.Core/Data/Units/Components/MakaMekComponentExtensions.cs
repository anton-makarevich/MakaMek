using Sanet.MakaMek.Core.Models.Units.Components.Weapons.Ballistic;
using Sanet.MakaMek.Core.Models.Units.Components.Weapons.Energy;
using Sanet.MakaMek.Core.Models.Units.Components.Weapons.Melee;
using Sanet.MakaMek.Core.Models.Units.Components.Weapons.Missile;

namespace Sanet.MakaMek.Core.Data.Units.Components;

/// <summary>
/// Definition lookups for component enum values. Gameplay and presentation both read weapon data
/// (clusters, cluster size, damage, range) from the same <see cref="WeaponDefinition"/> instead of
/// keeping their own copies of those values.
/// </summary>
public static class MakaMekComponentExtensions
{
    extension(MakaMekComponent component)
    {
        /// <summary>
        /// Resolves the definition of a weapon component, or <c>null</c> when the component is not a
        /// weapon. The returned definition is the one the weapon class itself uses, so changing a
        /// weapon's clusters or cluster size updates both resolution and its visuals.
        /// </summary>
        public WeaponDefinition? ResolveWeaponDefinition() =>
            component switch
            {
                MakaMekComponent.SmallLaser => SmallLaser.Definition,
                MakaMekComponent.MediumLaser => MediumLaser.Definition,
                MakaMekComponent.LargeLaser => LargeLaser.Definition,
                MakaMekComponent.PPC => Ppc.Definition,
                MakaMekComponent.Flamer => Flamer.Definition,
                MakaMekComponent.MachineGun => MachineGun.Definition,
                MakaMekComponent.AC2 => Ac2.Definition,
                MakaMekComponent.AC5 => Ac5.Definition,
                MakaMekComponent.AC10 => Ac10.Definition,
                MakaMekComponent.AC20 => Ac20.Definition,
                MakaMekComponent.LRM5 => Lrm5.Definition,
                MakaMekComponent.LRM10 => Lrm10.Definition,
                MakaMekComponent.LRM15 => Lrm15.Definition,
                MakaMekComponent.LRM20 => Lrm20.Definition,
                MakaMekComponent.SRM2 => Srm2.Definition,
                MakaMekComponent.SRM4 => Srm4.Definition,
                MakaMekComponent.SRM6 => Srm6.Definition,
                MakaMekComponent.Hatchet => Hatchet.Definition,
                _ => null
            };
    }
}
