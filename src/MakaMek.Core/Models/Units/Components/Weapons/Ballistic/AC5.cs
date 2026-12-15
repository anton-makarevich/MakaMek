using Sanet.MakaMek.Core.Data.Units.Components;

namespace Sanet.MakaMek.Core.Models.Units.Components.Weapons.Ballistic;

public sealed class Ac5(ComponentData? componentData = null) : Weapon(Definition, componentData)
{
    // Static definition for this weapon type
    public static readonly WeaponDefinition Definition = new(
        Name: "AC/5",
        ElementaryDamage: 5,
        Heat: 1,
        Range: new WeaponRange(3, 6, 12, 18),
        Type: WeaponType.Ballistic,
        BattleValue: 70,
        Size:4,
        FullAmmoRounds: 20,
        WeaponComponentType: MakaMekComponent.AC5,
        AmmoComponentType: MakaMekComponent.ISAmmoAC5,
        AmmoBattleValuePerTon: 9m);
    
    public static Ammo CreateAmmo()
    {
        return new Ammo(Definition);
    }
}
