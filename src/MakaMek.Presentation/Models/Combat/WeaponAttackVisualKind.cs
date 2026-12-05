namespace Sanet.MakaMek.Presentation.Models.Combat;

/// <summary>
/// The visual family a resolved weapon attack belongs to. The family decides which renderer a
/// platform layer should use; the concrete palette and timing live in
/// <see cref="WeaponAttackVisualStyle"/>.
/// </summary>
public enum WeaponAttackVisualKind
{
    /// <summary>Direct-fire energy weapons: the laser classes.</summary>
    Laser,

    /// <summary>The PPC's crackling bolt of energy.</summary>
    Ppc,

    /// <summary>Missile launchers, including LRM and SRM families.</summary>
    Missile,

    /// <summary>Autocannons and machine guns.</summary>
    Ballistic,

    /// <summary>The flamer's short cone of fire.</summary>
    Flamer
}
