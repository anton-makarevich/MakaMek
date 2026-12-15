using Sanet.MakaMek.Core.Models.Units.Components;
using Sanet.MakaMek.Core.Models.Units.Components.Weapons;

namespace Sanet.MakaMek.Core.Data.Units.Components;

/// <summary>
/// Represents the core definition of a weapon system, used by both Weapon and Ammo classes.
/// This allows sharing common properties and damage calculation between weapons and their ammunition.
/// </summary>
public record WeaponDefinition(
    string Name,
    int ElementaryDamage,
    int Heat,
    WeaponRange Range,
    WeaponType Type,
    decimal BattleValue,
    WeaponRange? UnderwaterRange = null,
    int Clusters = 1,
    int ClusterSize = 1,
    int Size = 1,
    int FullAmmoRounds = 1,
    MakaMekComponent WeaponComponentType = MakaMekComponent.MachineGun, // TODO: why is that machine gun???
    MakaMekComponent? AmmoComponentType = null,
    int ExternalHeat = 0,
    MountingOptions MountingOptions = MountingOptions.Standard,
    decimal AmmoBattleValuePerTon = 0m)
    : ComponentDefinition(Name, Size, 1, BattleValue, true, WeaponComponentType)
{
    /// <summary>
    /// Indicates whether this weapon requires ammunition to fire
    /// </summary>
    public bool RequiresAmmo => AmmoComponentType.HasValue;

    /// <summary>
    /// The total damage calculated as ElementaryDamage * Clusters * ClusterSize
    /// </summary>
    public int TotalDamage => ElementaryDamage * Clusters * ClusterSize;

    /// <summary>
    /// The total number of projectiles/missiles in a single shot
    /// </summary>
    public int WeaponSize => Clusters * ClusterSize;

    /// <summary>
    /// Indicates whether this weapon can fire underwater
    /// </summary>
    public bool CanFireUnderwater => UnderwaterRange != null;

}
