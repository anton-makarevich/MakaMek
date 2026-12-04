namespace Sanet.MakaMek.Presentation.Models.Combat;

/// <summary>
/// The tuning for one particle plume of a flamer jet, either the fire or the smoke that trails it.
/// Values use the particle engine's units: milliseconds, map pixels and pixels per millisecond, so
/// the renderer only maps them onto its emitter parameters.
/// </summary>
/// <param name="Rate">Particles emitted per second while the plume lasts.</param>
/// <param name="EmissionMilliseconds">How long this plume keeps emitting; a short core stops early.</param>
/// <param name="Spread">Degrees either side of the jet angle this plume opens to.</param>
/// <param name="SpeedMin">Slowest launch speed in pixels per millisecond.</param>
/// <param name="SpeedMax">Fastest launch speed in pixels per millisecond.</param>
/// <param name="LifetimeMin">Shortest particle life in milliseconds.</param>
/// <param name="LifetimeMax">Longest particle life in milliseconds.</param>
/// <param name="Drag">Exponential velocity decay per second, which slows the jet after the muzzle.</param>
/// <param name="Gravity">Downward acceleration in pixels per millisecond squared; negative rises.</param>
/// <param name="Flutter">Horizontal flicker cycles per second; zero keeps the particle shape stable.</param>
/// <param name="SizeFrom">Particle size at birth in map pixels.</param>
/// <param name="SizeTo">Particle size at death in map pixels.</param>
/// <param name="MaxParticles">Hard cap on live particles for this plume.</param>
public sealed record FlamerPlume(
    double Rate,
    double EmissionMilliseconds,
    double Spread,
    double SpeedMin,
    double SpeedMax,
    double LifetimeMin,
    double LifetimeMax,
    double Drag,
    double Gravity,
    double Flutter,
    double SizeFrom,
    double SizeTo,
    int MaxParticles)
{
    /// <summary>A plume that emits nothing, used by the reduced-motion variant.</summary>
    public static FlamerPlume Off { get; } = new(0, 0, 0, 0, 0, 1, 1, 0, 0, 0, 0, 0, 0);
}
