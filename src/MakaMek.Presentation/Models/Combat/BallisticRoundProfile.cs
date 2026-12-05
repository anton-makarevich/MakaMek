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
    private const double MachineGunImpactMilliseconds = 45;
    private const double AutocannonImpactMilliseconds = 55;
    private const double ReducedImpactMilliseconds = 30;
    private const int MachineGunRounds = 15;
    private const double MachineGunRoundIntervalMilliseconds = 60;
    private const double Epsilon = 1e-6;

    /// <summary>Time from the first muzzle flash to the last impact dust.</summary>
    public TimeSpan TotalDuration =>
        RoundInterval * (RoundCount - 1) + FlightDuration + ImpactDuration;

    /// <summary>
    /// The playback length for a style and shot distance, so the attack factory can hold the phase
    /// for exactly as long as the rounds are visible. Like a missile salvo or a PPC bolt, a longer
    /// shot takes longer; the style duration is only the cap that keeps the effect bounded.
    /// </summary>
    public static TimeSpan ResolvePlaybackDuration(
        WeaponAttackVisualStyle style,
        double distance,
        bool reducedMotion)
    {
        if (reducedMotion) return style.ReducedDuration;

        var (roundCount, interval, flight, impact) = ResolveTiming(
            style, distance, style.Duration.TotalMilliseconds, false);
        return interval * (roundCount - 1) + flight + impact;
    }

    /// <summary>
    /// Resolves the round count, launch stagger, flight and impact timing for a playback budget.
    /// The budget is the style duration when the factory pre-computes the playback, and the
    /// resulting playback when the renderer resolves the profile from the finished visual; both
    /// describe the same sequence.
    /// </summary>
    internal static (int RoundCount, TimeSpan RoundInterval, TimeSpan FlightDuration, TimeSpan ImpactDuration)
        ResolveTiming(
            WeaponAttackVisualStyle style,
            double distance,
            double playbackBudgetMilliseconds,
            bool reducedMotion)
    {
        var burst = !reducedMotion && style.IsBurst;
        var budgetMilliseconds = Math.Max(0, playbackBudgetMilliseconds);
        var impact = TimeSpan.FromMilliseconds(Math.Min(
            budgetMilliseconds,
            reducedMotion
                ? ReducedImpactMilliseconds
                : burst ? MachineGunImpactMilliseconds : AutocannonImpactMilliseconds));

        var roundCount = burst ? MachineGunRounds : 1;
        var interval = burst
            ? TimeSpan.FromMilliseconds(MachineGunRoundIntervalMilliseconds)
            : TimeSpan.Zero;
        var available = budgetMilliseconds - impact.TotalMilliseconds;
        while (roundCount > 1 && interval.TotalMilliseconds * (roundCount - 1) + 1 > available)
        {
            roundCount--;
        }

        if (roundCount == 1)
        {
            interval = TimeSpan.Zero;
        }

        var speed = Math.Max(Epsilon, style.BallisticSpeed);
        var flightBudget = Math.Max(0, available - interval.TotalMilliseconds * (roundCount - 1));
        var flight = TimeSpan.FromMilliseconds(Math.Min(
            Math.Max(distance / speed, style.BallisticMinFlight),
            flightBudget));

        return (roundCount, interval, flight, impact);
    }
}
