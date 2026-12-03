using Sanet.MakaMek.Core.Data.Units.Components;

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
    private const int MachineGunRounds = 4;
    private const double MachineGunRoundIntervalMilliseconds = 18;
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
        /// burst never outlives the published effect duration.
        /// </summary>
        public BallisticRoundProfile? ResolveBallisticProfile()
        {
            if (visual.Kind != WeaponAttackVisualKind.Ballistic) return null;

            var burst = visual.WeaponComponent == MakaMekComponent.MachineGun;
            var weight = Math.Max(1, visual.Thickness);
            var roundCount = !visual.IsReducedMotion && burst ? MachineGunRounds : 1;
            var interval = !visual.IsReducedMotion && burst
                ? TimeSpan.FromMilliseconds(MachineGunRoundIntervalMilliseconds)
                : TimeSpan.Zero;
            var impact = TimeSpan.FromMilliseconds(
                visual.IsReducedMotion
                    ? ReducedImpactMilliseconds
                    : burst ? MachineGunImpactMilliseconds : AutocannonImpactMilliseconds);

            var budget = Math.Max(
                1,
                visual.Duration.TotalMilliseconds
                - impact.TotalMilliseconds
                - interval.TotalMilliseconds * (roundCount - 1));
            var distance = Math.Sqrt(
                Math.Pow(visual.Impact.X - visual.Origin.X, 2)
                + Math.Pow(visual.Impact.Y - visual.Origin.Y, 2));
            var flight = TimeSpan.FromMilliseconds(Math.Min(
                Math.Max(
                    distance / visual.WeaponComponent.ResolveBallisticSpeed(),
                    visual.WeaponComponent.ResolveBallisticMinFlight()),
                budget));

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
                burst && !visual.IsReducedMotion ? weight * BurstSpreadRatio : 0);
        }
    }

    extension(MakaMekComponent component)
    {
        /// <summary>
        /// Pixels per millisecond a ballistic round travels. A heavier autocannon round is slower,
        /// and the machine-gun burst is the fastest so it never reads as a slow missile.
        /// </summary>
        private double ResolveBallisticSpeed() =>
            component switch
            {
                MakaMekComponent.MachineGun => 9,
                MakaMekComponent.AC2 => 6,
                MakaMekComponent.AC5 => 5,
                MakaMekComponent.AC10 => 4.4,
                _ => 3.6
            };

        /// <summary>
        /// The shortest flight a round takes, so a point-blank shot still reads as a travelling
        /// round instead of appearing instantly on the target.
        /// </summary>
        private double ResolveBallisticMinFlight() =>
            component switch
            {
                MakaMekComponent.MachineGun => 45,
                MakaMekComponent.AC2 => 60,
                MakaMekComponent.AC5 => 70,
                MakaMekComponent.AC10 => 80,
                _ => 90
            };
    }
}
