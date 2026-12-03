namespace Sanet.MakaMek.Presentation.Models.Combat;

/// <summary>
/// Laser-specific presentation data derived from the resolved weapon attack. The style resolver
/// owns the per-component colour and weight; this extension turns that weight into the stacked
/// lines, flash sizes and flicker the beam renderer needs.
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
    }
}
