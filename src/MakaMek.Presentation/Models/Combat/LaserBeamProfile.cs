namespace Sanet.MakaMek.Presentation.Models.Combat;

/// <summary>
/// The stacked-line recipe for a direct-fire energy beam. The resolver keeps the ratios in one
/// place so the small, medium and large lasers stay distinguishable by weight without the
/// renderer guessing at glow sizes.
/// </summary>
/// <param name="CoreThickness">Width of the bright centre line.</param>
/// <param name="GlowThickness">Width of the coloured glow around the core.</param>
/// <param name="HaloThickness">Width of the faint outer haze.</param>
/// <param name="MuzzleRadius">Radius of the flash at the weapon origin.</param>
/// <param name="ImpactRadius">Radius of the flash at the impact point.</param>
/// <param name="FlickerDepth">
/// Fraction of the peak opacity removed by the single flicker keyframe, in the range 0..1.
/// </param>
/// <param name="FlickerDuration">Length of the dip-and-recover flicker.</param>
public sealed record LaserBeamProfile(
    double CoreThickness,
    double GlowThickness,
    double HaloThickness,
    double MuzzleRadius,
    double ImpactRadius,
    double FlickerDepth,
    TimeSpan FlickerDuration);
