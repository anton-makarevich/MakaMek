namespace Sanet.MakaMek.Presentation.Models.Combat;

/// <summary>
/// The recipe for one PPC shot: a jagged bolt that travels from the muzzle to the impact, the
/// piece-by-piece reveal ratios, a couple of short forks, the charge and impact bursts, and the
/// bounded timings. The bolt flies like a missile: a straight line at a constant speed, about twice
/// the SRM speed, so a long shot visibly reaches across the board instead of playing a fixed flash.
/// </summary>
/// <param name="Segments">The main bolt pieces, ordered from the muzzle to the impact.</param>
/// <param name="Forks">Short side discharges that branch off the main bolt.</param>
/// <param name="FlightDuration">Time the bolt head takes to reach the target.</param>
/// <param name="TailDuration">Time the bolt and the impact burst need to fade after arrival.</param>
/// <param name="ImpactDuration">Time the impact burst stays visible; never longer than the tail.</param>
/// <param name="CoreThickness">Width of the bright centre line.</param>
/// <param name="GlowThickness">Width of the coloured glow around the core.</param>
/// <param name="HaloThickness">Width of the faint outer halo.</param>
/// <param name="HeadRadius">Radius of the bright travelling head.</param>
/// <param name="MuzzleRadius">Radius of the charge flash at the muzzle.</param>
/// <param name="ImpactRadius">Radius of the impact burst.</param>
/// <param name="IsHit">Whether the shot connected; a miss gets a smaller impact burst.</param>
/// <param name="IsReducedMotion">Whether the static, non-travelling variant is requested.</param>
public sealed record PpcBoltProfile(
    IReadOnlyList<PpcBoltSegment> Segments,
    IReadOnlyList<PpcBoltSegment> Forks,
    TimeSpan FlightDuration,
    TimeSpan TailDuration,
    TimeSpan ImpactDuration,
    double CoreThickness,
    double GlowThickness,
    double HaloThickness,
    double HeadRadius,
    double MuzzleRadius,
    double ImpactRadius,
    bool IsHit,
    bool IsReducedMotion)
{
    private const double DefaultSpeed = 1.9;
    private const double DefaultMinFlightMilliseconds = 80;
    private const double MaxTailMilliseconds = 240;
    private const double MaxImpactMilliseconds = 220;
    private const int MinSegments = 6;
    private const int MaxSegments = 16;
    private const double PixelsPerSegment = 34;
    private const double MinJitter = 3;
    private const double MaxJitter = 16;
    private const double JitterToSegmentRatio = 0.45;
    private const double GoldenAngle = 2.399963229728653;
    private const double CoreRatio = 0.45;
    private const double GlowRatio = 1.0;
    private const double HaloRatio = 2.1;
    private const double HeadRatio = 0.9;
    private const double MuzzleRatio = 1.6;
    private const double HitImpactRadiusRatio = 2.2;
    private const double MissImpactRadiusRatio = 1.5;
    private const double ForkLengthRatio = 1.15;
    private const double MinForkLength = 8;
    private const double MaxForkLength = 42;
    private const double ForkActivationRatio = 0.12;
    private const double Epsilon = 1e-6;

    /// <summary>The full time the effect needs, including the fading tail.</summary>
    public TimeSpan TotalDuration => FlightDuration + TailDuration;

    /// <summary>
    /// The playback length for a style and shot distance, so the attack factory can hold the phase
    /// for exactly as long as the bolt is visible. Like a missile salvo, a longer shot takes longer.
    /// </summary>
    public static TimeSpan ResolvePlaybackDuration(
        WeaponAttackVisualStyle style,
        double distance,
        bool reducedMotion)
    {
        if (reducedMotion) return style.ReducedDuration;

        var speed = style.PpcSpeed > 0 ? style.PpcSpeed : DefaultSpeed;
        var minFlight = style.PpcSpeed > 0 ? style.PpcMinFlight : DefaultMinFlightMilliseconds;
        var (flight, tail, _) = ResolveTiming(style.Duration, distance, speed, minFlight);
        return flight + tail;
    }

    /// <summary>
    /// Resolves the bolt for one shot, or the static variant when reduced motion is requested.
    /// </summary>
    /// <param name="visual">The resolved attack, carrying the endpoints, hit result and timing.</param>
    public static PpcBoltProfile Resolve(WeaponAttackVisual visual)
    {
        var weight = Math.Max(1, visual.Thickness);
        var offsetX = visual.Impact.X - visual.Origin.X;
        var offsetY = visual.Impact.Y - visual.Origin.Y;
        var distance = Math.Sqrt(offsetX * offsetX + offsetY * offsetY);
        var segmentCount = Math.Clamp(
            (int)Math.Ceiling(distance / PixelsPerSegment), MinSegments, MaxSegments);
        var (direction, perpendicular) = ResolveAxes(offsetX, offsetY, distance);
        var amplitude = Math.Clamp(
            distance / segmentCount * JitterToSegmentRatio, MinJitter, MaxJitter);
        var points = BuildPoints(
            visual.Origin, visual.Impact, direction, perpendicular, distance, segmentCount, amplitude);
        var (speed, minFlight) = ResolveFlightTokens(visual);
        var (flight, tail, impact) = visual.IsReducedMotion
            ? (TimeSpan.Zero, visual.Duration, TimeSpan.Zero)
            : ResolveTiming(visual.Duration, distance, speed, minFlight);

        return new PpcBoltProfile(
            BuildSegments(points),
            BuildForks(points, direction, perpendicular, distance, segmentCount, amplitude),
            flight,
            tail,
            impact,
            Math.Max(1, weight * CoreRatio),
            Math.Max(2, weight * GlowRatio),
            Math.Max(3, weight * HaloRatio),
            Math.Max(2, weight * HeadRatio),
            Math.Max(3, weight * MuzzleRatio),
            Math.Max(3, weight * (visual.IsHit ? HitImpactRadiusRatio : MissImpactRadiusRatio)),
            visual.IsHit,
            visual.IsReducedMotion);
    }

    private static ((double X, double Y) Direction, (double X, double Y) Perpendicular) ResolveAxes(
        double offsetX,
        double offsetY,
        double distance)
    {
        if (distance <= Epsilon) return ((1, 0), (0, 1));

        var directionX = offsetX / distance;
        var directionY = offsetY / distance;
        return ((directionX, directionY), (-directionY, directionX));
    }

    /// <summary>
    /// Builds the jittered joints of the bolt. The endpoints stay exact so the bolt always starts
    /// at the weapon and ends on the target; the interior joints wobble perpendicular to the shot.
    /// </summary>
    private static List<WeaponAttackPoint> BuildPoints(
        WeaponAttackPoint origin,
        WeaponAttackPoint impact,
        (double X, double Y) direction,
        (double X, double Y) perpendicular,
        double distance,
        int segmentCount,
        double amplitude)
    {
        var points = new List<WeaponAttackPoint>(segmentCount + 1) { origin };
        for (var index = 1; index < segmentCount; index++)
        {
            var progress = (double)index / segmentCount;
            var wobble = Wobble(index) * amplitude;
            points.Add(new WeaponAttackPoint(
                origin.X + direction.X * distance * progress + perpendicular.X * wobble,
                origin.Y + direction.Y * distance * progress + perpendicular.Y * wobble));
        }

        points.Add(impact);
        return points;
    }

    private static List<PpcBoltSegment> BuildSegments(List<WeaponAttackPoint> points)
    {
        var count = points.Count - 1;
        var segments = new List<PpcBoltSegment>(count);
        for (var index = 0; index < count; index++)
        {
            segments.Add(new PpcBoltSegment(
                points[index],
                points[index + 1],
                (double)index / count,
                (double)(index + 1) / count));
        }

        return segments;
    }

    /// <summary>
    /// Adds two or three short two-piece forks at evenly spaced points along the bolt, alternating
    /// sides, so the discharge reads as crackling lightning rather than a zig-zag line.
    /// </summary>
    private static List<PpcBoltSegment> BuildForks(
        List<WeaponAttackPoint> points,
        (double X, double Y) direction,
        (double X, double Y) perpendicular,
        double distance,
        int segmentCount,
        double amplitude)
    {
        var forkCount = segmentCount >= 8 ? 3 : 2;
        var length = Math.Clamp(
            distance / segmentCount * ForkLengthRatio, MinForkLength, MaxForkLength);
        var forks = new List<PpcBoltSegment>(forkCount * 2);

        for (var fork = 0; fork < forkCount; fork++)
        {
            var anchorIndex = Math.Clamp(
                (int)Math.Round((fork + 1d) / (forkCount + 1) * segmentCount),
                1,
                segmentCount - 1);
            var anchor = points[anchorIndex];
            var side = fork % 2 == 0 ? 1 : -1;
            var ratio = (double)anchorIndex / segmentCount;
            var midRatio = Math.Min(1, ratio + ForkActivationRatio * 0.5);
            var endRatio = Math.Min(1, ratio + ForkActivationRatio);
            var mid = new WeaponAttackPoint(
                anchor.X + perpendicular.X * side * length * 0.55 + direction.X * length * 0.2,
                anchor.Y + perpendicular.Y * side * length * 0.55 + direction.Y * length * 0.2);
            var wobble = Wobble(anchorIndex + 7) * amplitude * 0.35;
            var end = new WeaponAttackPoint(
                anchor.X + perpendicular.X * (side * length + wobble) + direction.X * length * 0.45,
                anchor.Y + perpendicular.Y * (side * length + wobble) + direction.Y * length * 0.45);

            forks.Add(new PpcBoltSegment(anchor, mid, ratio, midRatio));
            forks.Add(new PpcBoltSegment(mid, end, midRatio, endRatio));
        }

        return forks;
    }

    /// <summary>
    /// A deterministic wobble so the bolt shape can be asserted in tests. It is irregular to the
    /// eye but never takes a random source.
    /// </summary>
    private static double Wobble(int index) =>
        Math.Sin(index * GoldenAngle) * (0.55 + 0.45 * ((index * 37) % 100) / 100.0);

    /// <summary>
    /// The bolt travels like a missile: a constant speed read from the style, with a minimum flight
    /// so a point-blank shot still reads as travelling. The defaults mirror the style tokens for a
    /// synthetic visual whose component is not a PPC.
    /// </summary>
    private static (double Speed, double MinFlight) ResolveFlightTokens(WeaponAttackVisual visual) =>
        visual.WeaponComponent.Resolve() is { PpcSpeed: > 0 } style
            ? (style.PpcSpeed, Math.Max(0, style.PpcMinFlight))
            : (DefaultSpeed, DefaultMinFlightMilliseconds);

    /// <summary>
    /// Bounds every part of the effect inside the published duration. The flight is the
    /// straight-line distance divided by the constant speed; the tail fades the bolt and the impact
    /// burst. A fixed tail rather than a ratio keeps the timing stable when the factory derives the
    /// playback from this same function.
    /// </summary>
    private static (TimeSpan Flight, TimeSpan Tail, TimeSpan Impact) ResolveTiming(
        TimeSpan duration,
        double distance,
        double speed,
        double minFlight)
    {
        var budget = Math.Max(0, duration.TotalMilliseconds);
        if (budget <= 0) return (TimeSpan.Zero, TimeSpan.Zero, TimeSpan.Zero);

        var tail = Math.Min(MaxTailMilliseconds, budget);
        var available = Math.Max(0, budget - tail);
        var flight = available <= 0
            ? 0
            : Math.Min(Math.Max(distance / speed, minFlight), available);
        var impact = Math.Min(MaxImpactMilliseconds, tail);

        return (
            TimeSpan.FromMilliseconds(flight),
            TimeSpan.FromMilliseconds(tail),
            TimeSpan.FromMilliseconds(impact));
    }
}
