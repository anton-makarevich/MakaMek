namespace Sanet.MakaMek.Presentation.Models.Combat;

/// <summary>
/// The recipe for one flamer jet: the cone direction, the sustained emission window, the two-layer
/// fire plume (a hot core inside a wider flame) and the small impact puff that a hit leaves behind.
/// The profile is pure data so its direction, timing, cone spread and mobile particle budget can be
/// tested without a renderer; the platform layer only turns it into emitter parameters.
/// </summary>
/// <param name="Angle">Jet direction in degrees, where 0 is right and positive turns clockwise.</param>
/// <param name="Distance">Muzzle-to-impact distance in map pixels.</param>
/// <param name="Spread">Degrees either side of the angle the outer flame opens to.</param>
/// <param name="EmissionDuration">How long the jet keeps emitting; the flare plays for this long.</param>
/// <param name="TotalDuration">
/// Emission plus the longest fire particle life, plus a small frame settle, so every particle has
/// died when the effect ends.
/// </param>
/// <param name="ImpactDelay">
/// How long the jet takes to reach the target, used to start the hit puff when the flames arrive.
/// </param>
/// <param name="ImpactRadius">Radius of the lingering hit flame, in map pixels.</param>
/// <param name="MuzzleRadius">Radius of the muzzle flash and spawn area, in map pixels.</param>
/// <param name="IsHit">Whether the shot hit; a miss has no lingering puff at the edge point.</param>
/// <param name="IsReducedMotion">Whether the particle-free, static cone is requested.</param>
/// <param name="Fire">The wider orange flame.</param>
/// <param name="Core">The smaller, brighter hot core of the flame.</param>
public sealed record FlamerJetProfile(
    double Angle,
    double Distance,
    double Spread,
    TimeSpan EmissionDuration,
    TimeSpan TotalDuration,
    TimeSpan ImpactDelay,
    double ImpactRadius,
    double MuzzleRadius,
    bool IsHit,
    bool IsReducedMotion,
    FlamerPlume Fire,
    FlamerPlume Core)
{
    private const double SpreadDegrees = 14;
    private const double CoreSpreadDegrees = 7;
    private const double FireLifetimeMinMilliseconds = 150;
    private const double FireLifetimeMaxMilliseconds = 260;
    private const double CoreLifetimeMinMilliseconds = 60;
    private const double CoreLifetimeMaxMilliseconds = 140;
    private const double CoreEmissionMilliseconds = 220;
    private const double ImpactLifetimeMilliseconds = 300;
    private const double FireRatePerSecond = 320;
    private const double CoreRatePerSecond = 180;
    private const int FireMaxParticles = 110;
    private const int CoreMaxParticles = 40;
    private const double FireDrag = 3.0;
    private const double CoreDrag = 2.4;
    private const double FireGravity = -0.0009;
    private const double CoreGravity = -0.0012;
    private const double FireFlutter = 6;
    private const double CoreFlutter = 10;
    private const double FireSizeStartRatio = 0.25;
    private const double FireSizeEndRatio = 1.0;
    private const double CoreSizeStartRatio = 0.15;
    private const double CoreSizeEndRatio = 0.5;
    private const double MuzzleRadiusRatio = 0.55;
    private const double HitImpactRadiusRatio = 1.6;
    private const double MissImpactRadiusRatio = 1;
    private const double TravelDurationMilliseconds = 210;
    private const double MinSpeed = 0.3;
    private const double MaxSpeed = 2.0;
    private const double SpeedVariation = 0.1;
    private const double CoreSpeedRatio = 1.05;
    private const double MinImpactDelayMilliseconds = 80;
    private const double FrameSettleMilliseconds = 50;
    private const double MaxTotalMilliseconds = 2000;
    private const double Epsilon = 1e-6;

    /// <summary>
    /// Resolves the jet for a shot. The emission window is the visual's duration, so the phase gate
    /// and the flare stay in step; the fire fade extends the ambient effect past it, bounded to two
    /// seconds. A reduced-motion shot has no particles and only needs the short static flash window.
    /// </summary>
    /// <param name="visual">The resolved attack, carrying the endpoints, hit result and timing.</param>
    public static FlamerJetProfile Resolve(WeaponAttackVisual visual)
    {
        var offsetX = visual.Impact.X - visual.Origin.X;
        var offsetY = visual.Impact.Y - visual.Origin.Y;
        var distance = Math.Sqrt(offsetX * offsetX + offsetY * offsetY);
        var angle = distance > Epsilon
            ? Math.Atan2(offsetY, offsetX) * 180 / Math.PI
            : 0;

        var weight = Math.Max(1, visual.Thickness);
        var impactRadius = weight * (visual.IsHit ? HitImpactRadiusRatio : MissImpactRadiusRatio);
        var muzzleRadius = Math.Max(2, weight * MuzzleRadiusRatio);

        if (visual.IsReducedMotion)
        {
            return new FlamerJetProfile(
                angle,
                distance,
                0,
                visual.Duration,
                visual.Duration,
                TimeSpan.Zero,
                impactRadius,
                muzzleRadius,
                visual.IsHit,
                true,
                FlamerPlume.Off,
                FlamerPlume.Off);
        }

        var emission = Math.Max(0, visual.Duration.TotalMilliseconds);
        var dragTimeConstant = 1000 / FireDrag;
        var speedDistanceDivisor = dragTimeConstant
                                   * (1 - Math.Exp(-TravelDurationMilliseconds / dragTimeConstant));
        var fireSpeed = Math.Clamp(distance / speedDistanceDivisor, MinSpeed, MaxSpeed);
        var impactDelay = Math.Clamp(
            TravelMilliseconds(distance, fireSpeed),
            MinImpactDelayMilliseconds,
            Math.Max(MinImpactDelayMilliseconds, emission));
        var lifetime = Math.Max(FireLifetimeMaxMilliseconds, CoreLifetimeMaxMilliseconds);
        var total = Math.Min(
            Math.Max(
                emission + lifetime + FrameSettleMilliseconds,
                impactDelay + ImpactLifetimeMilliseconds),
            MaxTotalMilliseconds);

        return new FlamerJetProfile(
            angle,
            distance,
            SpreadDegrees,
            TimeSpan.FromMilliseconds(emission),
            TimeSpan.FromMilliseconds(total),
            TimeSpan.FromMilliseconds(impactDelay),
            impactRadius,
            muzzleRadius,
            visual.IsHit,
            false,
            new FlamerPlume(
                FireRatePerSecond,
                emission,
                SpreadDegrees,
                fireSpeed * (1 - SpeedVariation),
                fireSpeed * (1 + SpeedVariation),
                FireLifetimeMinMilliseconds,
                FireLifetimeMaxMilliseconds,
                FireDrag,
                FireGravity,
                FireFlutter,
                Math.Max(1, weight * FireSizeStartRatio),
                Math.Max(2, weight * FireSizeEndRatio),
                FireMaxParticles),
            new FlamerPlume(
                CoreRatePerSecond,
                Math.Min(CoreEmissionMilliseconds, emission),
                CoreSpreadDegrees,
                fireSpeed * CoreSpeedRatio * (1 - SpeedVariation),
                fireSpeed * CoreSpeedRatio * (1 + SpeedVariation),
                CoreLifetimeMinMilliseconds,
                CoreLifetimeMaxMilliseconds,
                CoreDrag,
                CoreGravity,
                CoreFlutter,
                Math.Max(1, weight * CoreSizeStartRatio),
                Math.Max(2, weight * CoreSizeEndRatio),
                CoreMaxParticles));
    }

    /// <summary>
    /// The time for a flame particle launched at <paramref name="speed"/> to cover
    /// <paramref name="distance"/> under the fire plume's exponential drag. Solving the decay rather
    /// than dividing the distance by the speed keeps the hit puff on the flame front instead of
    /// firing it while the flames are still short of the target.
    /// </summary>
    private static double TravelMilliseconds(double distance, double speed)
    {
        if (distance <= 0 || speed <= 0) return 0;

        var reach = speed * 1000 / FireDrag;
        return distance >= reach
            ? double.PositiveInfinity
            : -(1000 / FireDrag) * Math.Log(1 - distance / reach);
    }
}
