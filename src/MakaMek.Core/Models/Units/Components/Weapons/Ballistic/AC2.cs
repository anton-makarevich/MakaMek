using Sanet.MakaMek.Core.Data.Units.Components;

namespace Sanet.MakaMek.Core.Models.Units.Components.Weapons.Ballistic;

public sealed class Ac2(ComponentData? componentData = null) : Weapon(Definition, componentData)
{
    // Static definition for this weapon type
    public static readonly WeaponDefinition Definition = new(
        Name: "AC/2",
        ElementaryDamage: 2,
        Heat: 1,
        Range: new WeaponRange(4, 8, 16, 24),
        Type: WeaponType.Ballistic,
        BattleValue: 37,
        FullAmmoRounds: 45,
        WeaponComponentType: MakaMekComponent.AC2,
        AmmoComponentType: MakaMekComponent.ISAmmoAC2,
        AmmoBattleValuePerTon: 5m);
    
    public static Ammo CreateAmmo()
    {
        return new Ammo(Definition);
    }
}
