using Sanet.MakaMek.Core.Data.Units.Components;

namespace Sanet.MakaMek.Core.Models.Units.Components.Weapons.Ballistic;

public sealed class MachineGun(ComponentData? componentData = null) : Weapon(Definition, componentData)
{
    // Static definition for this weapon type
    public static readonly WeaponDefinition Definition = new(
        Name: "Machine Gun",
        ElementaryDamage: 2,
        Heat: 0,
        Range: new WeaponRange(0, 1, 2, 3),
        Type: WeaponType.Ballistic,
        BattleValue: 5,
        FullAmmoRounds:200,
        WeaponComponentType: MakaMekComponent.MachineGun,
        AmmoComponentType: MakaMekComponent.ISAmmoMG,
        AmmoBattleValuePerTon: 1m);

    public static Ammo CreateAmmo()
    {
        return new Ammo(Definition);
    }
}
