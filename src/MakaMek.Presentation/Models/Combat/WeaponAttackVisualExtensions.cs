namespace Sanet.MakaMek.Presentation.Models.Combat;

/// <summary>
/// Per-family presentation data derived from the resolved weapon attack. The style resolver owns
/// the per-component colour and weight; this extension turns that weight and the shot geometry into
/// the recipes the renderers need, so the Avalonia layer only draws what it is told.
/// </summary>
public static class WeaponAttackVisualExtensions
{
    private const double CoreRatio = 0.5;
    private const double GlowRatio = 1.0;
    private const double HaloRatio = 2.2;
    private const double MuzzleRatio = 1.6;
    private const double ImpactRatio = 2.0;
    private const double FlickerDepth = 0.32;
    private const double FlickerMilliseconds = 70;

    private const double TracerLengthRatio = 12;
    private const double TracerWidthRatio = 1.0;
    private const double HeadRadiusRatio = 1.35;
    private const double BallisticMuzzleRadiusRatio = 2.2;
    private const double HitImpactRadiusRatio = 2.6;
    private const double MissImpactRadiusRatio = 1.6;
    private const double BurstSpreadRatio = 3;
    private const int MachineGunRounds = 15;
    private const double MachineGunRoundIntervalMilliseconds = 60;
    private const double MachineGunImpactMilliseconds = 45;
    private const double AutocannonImpactMilliseconds = 55;
    private const double ReducedImpactMilliseconds = 30;

    extension(WeaponAttackVisual visual)
    {
        /// <summary>
        /// Builds the laser beam profile, or <c>null</c> when the visual belongs to another weapon
        /// family. Widths grow with the resolved style thickness so small, medium and large lasers
        /// keep their relative weight at any zoom.
        /// </summary>
        public LaserBeamProfile? ResolveLaserProfile()
        {
            if (visual.Kind != WeaponAttackVisualKind.Laser) return null;

            var weight = Math.Max(1, visual.Thickness);
            return new LaserBeamProfile(
                Math.Max(1, weight * CoreRatio),
                Math.Max(2, weight * GlowRatio),
                Math.Max(3, weight * HaloRatio),
                Math.Max(3, weight * MuzzleRatio),
                Math.Max(4, weight * ImpactRatio),
                FlickerDepth,
                TimeSpan.FromMilliseconds(FlickerMilliseconds));
        }

        /// <summary>
        /// Builds the ballistic round profile, or <c>null</c> when the visual belongs to another
        /// weapon family. The flight time grows with the shot distance and is capped so the whole
        /// burst never outlives the published effect duration. A machine gun is a sustained stream
        /// of small rounds, so it fills its roughly one-second window instead of firing one round.
        /// </summary>
        public BallisticRoundProfile? ResolveBallisticProfile()
        {
            if (visual.Kind != WeaponAttackVisualKind.Ballistic) return null;
            if (visual.WeaponComponent.Resolve() is not { } style) return null;

            var burst = !visual.IsReducedMotion && style.IsBurst;
            var weight = Math.Max(1, visual.Thickness);
            var duration = Math.Max(0, visual.Duration.TotalMilliseconds);
            var impact = TimeSpan.FromMilliseconds(Math.Min(
                duration,
                visual.IsReducedMotion
                    ? ReducedImpactMilliseconds
                    : burst ? MachineGunImpactMilliseconds : AutocannonImpactMilliseconds));

            var roundCount = burst ? MachineGunRounds : 1;
            var interval = burst
                ? TimeSpan.FromMilliseconds(MachineGunRoundIntervalMilliseconds)
                : TimeSpan.Zero;
            var budget = duration - impact.TotalMilliseconds;
            while (roundCount > 1 && interval.TotalMilliseconds * (roundCount - 1) + 1 > budget)
            {
                roundCount--;
            }

            if (roundCount == 1)
            {
                interval = TimeSpan.Zero;
            }

            var distance = Math.Sqrt(
                Math.Pow(visual.Impact.X - visual.Origin.X, 2)
                + Math.Pow(visual.Impact.Y - visual.Origin.Y, 2));
            var flight = TimeSpan.FromMilliseconds(Math.Min(
                Math.Max(distance / style.BallisticSpeed, style.BallisticMinFlight),
                budget - interval.TotalMilliseconds * (roundCount - 1)));

            return new BallisticRoundProfile(
                roundCount,
                interval,
                flight,
                impact,
                Math.Max(6, weight * TracerLengthRatio),
                Math.Max(1, weight * TracerWidthRatio),
                Math.Max(1, weight * HeadRadiusRatio),
                Math.Max(2, weight * BallisticMuzzleRadiusRatio),
                Math.Max(2, weight * (visual.IsHit ? HitImpactRadiusRatio : MissImpactRadiusRatio)),
                roundCount > 1 ? weight * BurstSpreadRatio : 0);
        }

        /// <summary>
        /// Builds the missile salvo profile, or <c>null</c> when the visual belongs to another weapon
        /// family. The visible dot count follows the salvo/cluster data and the flight time follows
        /// the shot distance, so the whole salvo never plays a fixed length.
        /// </summary>
        public MissileSalvoProfile? ResolveMissileProfile()
        {
            if (visual.Kind != WeaponAttackVisualKind.Missile) return null;
            if (visual.WeaponComponent.Resolve() is not { } style) return null;

            var distance = Math.Sqrt(
                Math.Pow(visual.Impact.X - visual.Origin.X, 2)
                + Math.Pow(visual.Impact.Y - visual.Origin.Y, 2));
            return MissileSalvoProfile.Resolve(
                style,
                visual.ClusterCount,
                visual.ClusterSize,
                visual.SalvoCount,
                visual.IsHit,
                distance,
                visual.IsReducedMotion);
        }

        /// <summary>
        /// Builds the flamer jet profile, or <c>null</c> when the visual belongs to another weapon
        /// family. Its emission window is the visual's duration and the smoke fade may outlive it,
        /// bounded so the ambient effect never keeps the phase or the layer waiting indefinitely.
        /// </summary>
        public FlamerJetProfile? ResolveFlamerProfile() =>
            visual.Kind == WeaponAttackVisualKind.Flamer
                ? FlamerJetProfile.Resolve(visual)
                : null;

        /// <summary>
        /// Builds the PPC bolt profile, or <c>null</c> when the visual belongs to another weapon
        /// family. Its flight time follows the shot distance and is bounded by the visual's
        /// duration, so a long shot reads as a travelling bolt instead of a fixed flash.
        /// </summary>
        public PpcBoltProfile? ResolvePpcProfile() =>
            visual.Kind == WeaponAttackVisualKind.Ppc
                ? PpcBoltProfile.Resolve(visual)
                : null;
    }
}
