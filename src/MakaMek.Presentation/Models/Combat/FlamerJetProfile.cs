namespace Sanet.MakaMek.Presentation.Models.Combat;

/// <summary>
/// The recipe for one flamer jet: the cone direction, the sustained emission window, the fire and
/// smoke plumes, and the small impact puff that a hit leaves behind. The profile is pure data so its
/// direction, timing, cone spread and mobile particle budget can be tested without a renderer; the
/// platform layer only turns it into emitter parameters.
/// </summary>
/// <param name="Angle">Jet direction in degrees, where 0 is right and positive turns clockwise.</param>
/// <param name="Distance">Muzzle-to-impact distance in map pixels.</param>
/// <param name="Spread">Degrees either side of the angle the cone opens to.</param>
/// <param name="EmissionDuration">How long the jet keeps emitting; the flare plays for this long.</param>
/// <param name="TotalDuration">
/// Emission plus the longest plume lifetime, so every particle has died when the effect ends.
/// </param>
/// <param name="ImpactDelay">
/// How long the jet takes to reach the target, used to start the hit puff when the flames arrive.
/// </param>
/// <param name="ImpactRadius">Radius of the lingering hit flame and smoke, in map pixels.</param>
/// <param name="MuzzleRadius">Radius of the muzzle flash and spawn area, in map pixels.</param>
/// <param name="IsHit">Whether the shot hit; a miss has no lingering puff at the edge point.</param>
/// <param name="IsReducedMotion">Whether the particle-free, static cone is requested.</param>
/// <param name="Fire">The bright fire plume.</param>
/// <param name="Smoke">The slower, darker smoke that trails the fire.</param>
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
    FlamerPlume Smoke)
{
    private const double SpreadDegrees = 14;
    private const double FireLifetimeMinMilliseconds = 150;
    private const double FireLifetimeMaxMilliseconds = 280;
    private const double SmokeLifetimeMinMilliseconds = 240;
    private const double SmokeLifetimeMaxMilliseconds = 340;
    private const double ImpactLifetimeMilliseconds = 300;
    private const double FireRatePerSecond = 240;
    private const double SmokeRatePerSecond = 90;
    private const int FireMaxParticles = 150;
    private const int SmokeMaxParticles = 80;
    private const double FireDrag = 3.0;
    private const double SmokeDrag = 4.0;
    private const double FireGravity = -0.00035;
    private const double SmokeGravity = -0.00012;
    private const double FireSizeStartRatio = 0.45;
    private const double FireSizeEndRatio = 1.3;
    private const double SmokeSizeStartRatio = 0.7;
    private const double SmokeSizeEndRatio = 2.0;
    private const double MuzzleRadiusRatio = 0.55;
    private const double HitImpactRadiusRatio = 1.6;
    private const double MissImpactRadiusRatio = 1;
    private const double SpeedDistanceDivisor = 140;
    private const double MinSpeed = 0.45;
    private const double MaxSpeed = 2.4;
    private const double SmokeSpeedRatio = 0.6;
    private const double SpeedVariation = 0.1;
    private const double MinImpactDelayMilliseconds = 80;
    private const double FrameSettleMilliseconds = 50;
    private const double MaxTotalMilliseconds = 1000;
    private const double Epsilon = 1e-6;

    /// <summary>
    /// Resolves the jet for a shot. The emission window is the visual's duration, so the phase gate
    /// and the flare stay in step; the smoke fade extends the ambient effect past it, bounded to one
    /// second. A reduced-motion shot has no particles and only needs the short static flash window.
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
        var fireSpeed = Math.Clamp(distance / SpeedDistanceDivisor, MinSpeed, MaxSpeed);
        var smokeSpeed = fireSpeed * SmokeSpeedRatio;
        var impactDelay = Math.Clamp(
            distance / fireSpeed,
            MinImpactDelayMilliseconds,
            Math.Max(MinImpactDelayMilliseconds, emission));
        var total = Math.Min(
            Math.Max(
                emission + SmokeLifetimeMaxMilliseconds + FrameSettleMilliseconds,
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
                fireSpeed * (1 - SpeedVariation),
                fireSpeed * (1 + SpeedVariation),
                FireLifetimeMinMilliseconds,
                FireLifetimeMaxMilliseconds,
                FireDrag,
                FireGravity,
                Math.Max(1, weight * FireSizeStartRatio),
                Math.Max(2, weight * FireSizeEndRatio),
                FireMaxParticles),
            new FlamerPlume(
                SmokeRatePerSecond,
                smokeSpeed * (1 - SpeedVariation),
                smokeSpeed * (1 + SpeedVariation),
                SmokeLifetimeMinMilliseconds,
                SmokeLifetimeMaxMilliseconds,
                SmokeDrag,
                SmokeGravity,
                Math.Max(1, weight * SmokeSizeStartRatio),
                Math.Max(2, weight * SmokeSizeEndRatio),
                SmokeMaxParticles));
    }
}
