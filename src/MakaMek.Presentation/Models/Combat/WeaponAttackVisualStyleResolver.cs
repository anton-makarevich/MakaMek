using Sanet.MakaMek.Core.Data.Units.Components;

namespace Sanet.MakaMek.Presentation.Models.Combat;

/// <summary>
/// Classifies a mounted component into a weapon visual family and resolves its presentation tokens.
/// The mapping is pure data so it can be tested without a renderer; the Avalonia layer only draws
/// what this returns.
/// </summary>
public static class WeaponAttackVisualStyleResolver
{
    /// <summary>
    /// Resolves the visual family for a component, or <c>null</c> when the component is not a
    /// ranged weapon whose attack should be drawn (for example a hatchet or an actuator).
    /// </summary>
    public static WeaponAttackVisualKind? ResolveKind(MakaMekComponent component) =>
        component switch
        {
            MakaMekComponent.SmallLaser
                or MakaMekComponent.MediumLaser
                or MakaMekComponent.LargeLaser
                or MakaMekComponent.PPC => WeaponAttackVisualKind.Laser,

            MakaMekComponent.LRM5
                or MakaMekComponent.LRM10
                or MakaMekComponent.LRM15
                or MakaMekComponent.LRM20
                or MakaMekComponent.SRM2
                or MakaMekComponent.SRM4
                or MakaMekComponent.SRM6 => WeaponAttackVisualKind.Missile,

            MakaMekComponent.AC2
                or MakaMekComponent.AC5
                or MakaMekComponent.AC10
                or MakaMekComponent.AC20
                or MakaMekComponent.MachineGun => WeaponAttackVisualKind.Ballistic,

            MakaMekComponent.Flamer => WeaponAttackVisualKind.Flamer,

            _ => null
        };

    /// <summary>
    /// Resolves the palette and timing tokens for a component, or <c>null</c> when the component
    /// has no ranged attack visual.
    /// </summary>
    public static WeaponAttackVisualStyle? Resolve(MakaMekComponent component) =>
        component switch
        {
            MakaMekComponent.SmallLaser => Laser("WeaponAttackLaserSmallBrush", 2, 180, 80),
            MakaMekComponent.MediumLaser => Laser("WeaponAttackLaserMediumBrush", 3, 220, 100),
            MakaMekComponent.LargeLaser => Laser("WeaponAttackLaserLargeBrush", 5, 280, 120),
            MakaMekComponent.PPC => Laser("WeaponAttackPpcBrush", 6, 320, 130),
            MakaMekComponent.Flamer => new WeaponAttackVisualStyle(
                WeaponAttackVisualKind.Flamer, "WeaponAttackFlamerBrush", 6,
                TimeSpan.FromMilliseconds(600), TimeSpan.FromMilliseconds(220)),
            MakaMekComponent.MachineGun => new WeaponAttackVisualStyle(
                WeaponAttackVisualKind.Ballistic, "WeaponAttackBallisticBrush", 1.5,
                TimeSpan.FromMilliseconds(180), TimeSpan.FromMilliseconds(80)),
            MakaMekComponent.AC2
                or MakaMekComponent.AC5
                or MakaMekComponent.AC10
                or MakaMekComponent.AC20 => Ballistic(240, 100),
            MakaMekComponent.LRM5
                or MakaMekComponent.LRM10
                or MakaMekComponent.LRM15
                or MakaMekComponent.LRM20
                or MakaMekComponent.SRM2
                or MakaMekComponent.SRM4
                or MakaMekComponent.SRM6 => Missile(),
            _ => null
        };

    /// <summary>
    /// The number of projectiles a baseline effect may show. A missile salvo follows the number of
    /// missiles that actually hit, capped so a single shot cannot flood the effect layer; every
    /// other family is a single shot.
    /// </summary>
    public static int ResolveSalvoCount(MakaMekComponent component, int missilesHit)
    {
        if (ResolveKind(component) != WeaponAttackVisualKind.Missile) return 1;

        return Math.Clamp(missilesHit, 1, 20);
    }

    private static WeaponAttackVisualStyle Laser(
        string colorResourceKey,
        double thickness,
        double durationMilliseconds,
        double reducedDurationMilliseconds) =>
        new(
            WeaponAttackVisualKind.Laser,
            colorResourceKey,
            thickness,
            TimeSpan.FromMilliseconds(durationMilliseconds),
            TimeSpan.FromMilliseconds(reducedDurationMilliseconds));

    private static WeaponAttackVisualStyle Ballistic(
        double durationMilliseconds,
        double reducedDurationMilliseconds) =>
        new(
            WeaponAttackVisualKind.Ballistic,
            "WeaponAttackBallisticBrush",
            2.5,
            TimeSpan.FromMilliseconds(durationMilliseconds),
            TimeSpan.FromMilliseconds(reducedDurationMilliseconds));

    private static WeaponAttackVisualStyle Missile() =>
        new(
            WeaponAttackVisualKind.Missile,
            "WeaponAttackMissileBrush",
            3,
            TimeSpan.FromMilliseconds(650),
            TimeSpan.FromMilliseconds(220));
}
