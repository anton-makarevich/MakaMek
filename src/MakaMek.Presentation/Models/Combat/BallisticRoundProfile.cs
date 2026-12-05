namespace Sanet.MakaMek.Presentation.Models.Combat;

/// <summary>
/// The round recipe for a ballistic weapon: how many rounds to show, how they are staggered, how
/// long one round flies and how big its tracer, muzzle flash and impact dust are. A machine gun
/// resolves one attack in the rules but reads as a sustained stream of small rounds, so the visual
/// round count is a renderer decision kept here where it can be tested.
/// </summary>
/// <param name="RoundCount">Number of visible rounds; one for an autocannon, a sustained stream for a machine gun.</param>
/// <param name="RoundInterval">Delay between consecutive rounds of a burst.</param>
/// <param name="FlightDuration">Time one round takes from the muzzle to its endpoint.</param>
/// <param name="ImpactDuration">How long the dust at the endpoint lives after the round arrives.</param>
/// <param name="TracerLength">Length of the trail behind the round, in map pixels.</param>
/// <param name="TracerWidth">Stroke width of the trail, in map pixels.</param>
/// <param name="HeadRadius">Radius of the bright round head, in map pixels.</param>
/// <param name="MuzzleRadius">Radius of the muzzle flash, in map pixels.</param>
/// <param name="ImpactRadius">Radius of the impact dust, in map pixels.</param>
/// <param name="SpreadRadius">
/// Maximum lateral offset of a burst round from the impact point, in map pixels. Zero for a single
/// round so an autocannon always lands exactly on the target.
/// </param>
public sealed record BallisticRoundProfile(
    int RoundCount,
    TimeSpan RoundInterval,
    TimeSpan FlightDuration,
    TimeSpan ImpactDuration,
    double TracerLength,
    double TracerWidth,
    double HeadRadius,
    double MuzzleRadius,
    double ImpactRadius,
    double SpreadRadius)
{
    /// <summary>Time from the first muzzle flash to the last impact dust.</summary>
    public TimeSpan TotalDuration =>
        RoundInterval * (RoundCount - 1) + FlightDuration + ImpactDuration;
}
