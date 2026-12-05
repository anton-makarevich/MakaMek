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
    /// The PPC bolt's constant speed in map pixels per millisecond: twice the SRM speed, so it
    /// visibly streaks across the board like a lightning discharge.
    /// </summary>
    private const double PpcSpeed = 1.9;

    /// <summary>Shortest PPC flight, so a point-blank shot still reads as travelling.</summary>
    private const double PpcMinFlight = 80;

    extension(MakaMekComponent component)
    {
        /// <summary>
        /// Resolves the visual family for the component, or <c>null</c> when it is not a ranged
        /// weapon whose attack should be drawn (for example a hatchet or an actuator).
        /// </summary>
        public WeaponAttackVisualKind? ResolveKind() => component.Resolve()?.Kind;

        /// <summary>
        /// Resolves the palette and timing tokens for the component, or <c>null</c> when it has no
        /// ranged attack visual. The style carries the visual family, so this is the single
        /// component-to-family mapping.
        /// </summary>
        public WeaponAttackVisualStyle? Resolve() =>
            component switch
            {
                MakaMekComponent.SmallLaser => Laser("WeaponAttackLaserSmallBrush", 2, 680, 480),
                MakaMekComponent.MediumLaser => Laser("WeaponAttackLaserMediumBrush", 3, 720, 500),
                MakaMekComponent.LargeLaser => Laser("WeaponAttackLaserLargeBrush", 5, 880, 620),
                MakaMekComponent.PPC => new WeaponAttackVisualStyle(
                    WeaponAttackVisualKind.Ppc, "WeaponAttackPpcBrush", 6,
                    TimeSpan.FromMilliseconds(1200), TimeSpan.FromMilliseconds(320),
                    PpcSpeed: PpcSpeed, PpcMinFlight: PpcMinFlight),
                MakaMekComponent.Flamer => new WeaponAttackVisualStyle(
                    WeaponAttackVisualKind.Flamer, "WeaponAttackFlamerBrush", 6,
                    TimeSpan.FromMilliseconds(800), TimeSpan.FromMilliseconds(300)),
                MakaMekComponent.MachineGun => Ballistic(
                    1000, 100, speed: 9, minFlight: 45, thickness: 1.5, burst: true),
                MakaMekComponent.AC2 => Ballistic(1000, 100, speed: 6, minFlight: 60),
                MakaMekComponent.AC5 => Ballistic(1000, 100, speed: 5, minFlight: 70),
                MakaMekComponent.AC10 => Ballistic(1000, 100, speed: 4.4, minFlight: 80),
                MakaMekComponent.AC20 => Ballistic(1000, 100, speed: 3.6, minFlight: 90),
                MakaMekComponent.LRM5 => Missile(0.8, 180),
                MakaMekComponent.LRM10 => Missile(0.8, 180),
                MakaMekComponent.LRM15 => Missile(0.8, 180),
                MakaMekComponent.LRM20 => Missile(0.8, 180),
                MakaMekComponent.SRM2 => Missile(0.95, 150),
                MakaMekComponent.SRM4 => Missile(0.95, 150),
                MakaMekComponent.SRM6 => Missile(0.95, 150),
                _ => null
            };

        /// <summary>
        /// The number of projectiles a baseline effect may show. A missile salvo follows the number
        /// of missiles that actually hit, capped so a single shot cannot flood the effect layer;
        /// every other family is a single shot.
        /// </summary>
        public int ResolveSalvoCount(int missilesHit)
        {
            if (component.ResolveKind() != WeaponAttackVisualKind.Missile) return 1;

            return Math.Clamp(missilesHit, 1, 20);
        }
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

    /// <summary>
    /// A ballistic style. Its duration is the maximum playback; the shot distance and the round
    /// speed decide the actual flight, like a missile or a PPC bolt.
    /// </summary>
    private static WeaponAttackVisualStyle Ballistic(
        double durationMilliseconds,
        double reducedDurationMilliseconds,
        double speed,
        double minFlight,
        double thickness = 2.5,
        bool burst = false) =>
        new(
            WeaponAttackVisualKind.Ballistic,
            "WeaponAttackBallisticBrush",
            thickness,
            TimeSpan.FromMilliseconds(durationMilliseconds),
            TimeSpan.FromMilliseconds(reducedDurationMilliseconds),
            speed,
            minFlight,
            burst);

    private static WeaponAttackVisualStyle Missile(double speed, double minFlight) =>
        new(
            WeaponAttackVisualKind.Missile,
            "WeaponAttackMissileBrush",
            3,
            TimeSpan.FromMilliseconds(3000),
            TimeSpan.FromMilliseconds(300),
            MissileSpeed: speed,
            MissileMinFlight: minFlight);
}
