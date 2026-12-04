using Sanet.MakaMek.Core.Data.Units.Components;

namespace Sanet.MakaMek.Presentation.Models.Combat;

/// <summary>
/// The recipe for one missile salvo: the visible missile tracks, the launch stagger, the flight and
/// smoke timing, the dot and puff sizes and the two bounded times the effect needs. The visible dot
/// count follows the weapon definition's cluster data (an LRM cluster of five is one dot, every SRM
/// is its own missile), and the flight time follows the shot distance and the style's constant
/// missile speed, so a longer shot takes longer instead of every salvo playing a fixed length.
/// </summary>
/// <param name="Tracks">One track per visible missile, in launch order.</param>
/// <param name="LaunchInterval">Delay between consecutive launches.</param>
/// <param name="FlightDuration">Time one missile takes from the launcher to its endpoint.</param>
/// <param name="SmokeDuration">How long a smoke puff lives, and the ambient tail after the last
/// missile lands. The phase gate does not wait for it.</param>
/// <param name="SmokePuffsPerMissile">Puffs each missile leaves on its path.</param>
/// <param name="HeadRadius">Radius of the bright missile head, in map pixels.</param>
/// <param name="GlowRadius">Radius of the faint exhaust glow, in map pixels.</param>
/// <param name="SmokeRadius">Radius of one smoke puff or dust speck, in map pixels.</param>
/// <param name="PhaseHoldDuration">
/// Time from the first launch to the last impact plus a short settle, which is what the phase gate
/// may wait for. The smoke fade is intentionally excluded.
/// </param>
/// <param name="TotalDuration">Time from the first launch to the last smoke puff fading.</param>
public sealed record MissileSalvoProfile(
    IReadOnlyList<MissileTrack> Tracks,
    TimeSpan LaunchInterval,
    TimeSpan FlightDuration,
    TimeSpan SmokeDuration,
    int SmokePuffsPerMissile,
    double HeadRadius,
    double GlowRadius,
    double SmokeRadius,
    TimeSpan PhaseHoldDuration,
    TimeSpan TotalDuration)
{
    private const double LaunchIntervalMilliseconds = 34;
    private const double SmokeMilliseconds = 650;
    private const double ImpactSettleMilliseconds = 120;
    private const double LrmArcRatio = 0.14;
    private const double SrmArcRatio = 0.04;
    private const double ArcVariation = 0.12;
    private const double LaunchSpreadRadius = 7;
    private const double HitConvergeRadius = 5;
    private const double MissSpreadRadius = 16;
    private const double GoldenAngle = 2.399963229728653;
    private const int SmokePuffs = 6;
    private const double HeadRadiusRatio = 0.9;
    private const double GlowRadiusRatio = 2.1;
    private const double SmokeRadiusRatio = 2.4;

    /// <summary>
    /// Resolves the salvo for a shot. The style's duration is the longest flight the effect may
    /// take, not the playback length: the flight itself is derived from the distance and the
    /// missile speed, and only the smoke fade extends the ambient effect past the phase gate.
    /// </summary>
    /// <param name="style">Missile style carrying the speed, minimum flight and duration cap.</param>
    /// <param name="definition">
    /// Weapon definition the rules use, so the visible dots follow the same clusters and cluster
    /// size as the damage resolution; <c>null</c> falls back to a single missile per salvo.
    /// </param>
    /// <param name="salvoCount">Missiles that hit, as reported by the resolution command.</param>
    /// <param name="isHit">Whether the shot hit; a miss shows the full volley flying to the edge.</param>
    /// <param name="distance">Launcher-to-impact distance in map pixels.</param>
    /// <param name="reducedMotion">Whether the static, particle-free variant is requested.</param>
    public static MissileSalvoProfile Resolve(
        WeaponAttackVisualStyle style,
        WeaponDefinition? definition,
        int salvoCount,
        bool isHit,
        double distance,
        bool reducedMotion)
    {
        if (reducedMotion) return Reduced(style);

        var missileCount = ResolveMissileCount(definition, salvoCount, isHit);
        var maxFlight = Math.Max(0, style.Duration.TotalMilliseconds);
        var intervalMilliseconds = missileCount > 1
            ? Math.Min(LaunchIntervalMilliseconds, maxFlight / missileCount)
            : 0;
        var flightMilliseconds = style.MissileSpeed > 0
            ? Math.Min(Math.Max(distance / style.MissileSpeed, style.MissileMinFlight), maxFlight)
            : maxFlight;
        var smokeMilliseconds = maxFlight > 0 ? Math.Min(SmokeMilliseconds, maxFlight) : 0;
        var launchTime = intervalMilliseconds * (missileCount - 1);
        var phaseHoldMilliseconds = launchTime + flightMilliseconds
            + Math.Min(ImpactSettleMilliseconds, smokeMilliseconds);

        var weight = Math.Max(1, style.Thickness);
        return new MissileSalvoProfile(
            CreateTracks(missileCount, distance, IsLrm(definition), isHit),
            TimeSpan.FromMilliseconds(intervalMilliseconds),
            TimeSpan.FromMilliseconds(flightMilliseconds),
            TimeSpan.FromMilliseconds(smokeMilliseconds),
            SmokePuffs,
            Math.Max(1.5, weight * HeadRadiusRatio),
            Math.Max(3, weight * GlowRadiusRatio),
            Math.Max(2, weight * SmokeRadiusRatio),
            TimeSpan.FromMilliseconds(phaseHoldMilliseconds),
            TimeSpan.FromMilliseconds(launchTime + flightMilliseconds + smokeMilliseconds));
    }

    private static MissileSalvoProfile Reduced(WeaponAttackVisualStyle style)
    {
        var weight = Math.Max(1, style.Thickness);
        return new MissileSalvoProfile(
            [],
            TimeSpan.Zero,
            TimeSpan.Zero,
            TimeSpan.Zero,
            0,
            Math.Max(1.5, weight * HeadRadiusRatio),
            Math.Max(3, weight * GlowRadiusRatio),
            Math.Max(2, weight * SmokeRadiusRatio),
            TimeSpan.Zero,
            style.ReducedDuration);
    }

    /// <summary>
    /// One dot per missile cluster that connected: an LRM-20 hit with all twenty missiles shows four
    /// dots, an SRM-6 shows six. A miss has no hit data, so it shows the launcher's full cluster
    /// count on its way to the hex edge.
    /// </summary>
    private static int ResolveMissileCount(
        WeaponDefinition? definition,
        int salvoCount,
        bool isHit)
    {
        var clusterCount = Math.Max(1, definition?.Clusters ?? 1);
        var clusterSize = Math.Max(1, definition?.ClusterSize ?? 1);
        if (!isHit) return clusterCount;

        var hits = Math.Max(1, salvoCount);
        if (clusterSize == 1) return Math.Clamp(hits, 1, clusterCount);

        return Math.Clamp((hits + clusterSize - 1) / clusterSize, 1, clusterCount);
    }

    private static bool IsLrm(WeaponDefinition? definition) =>
        definition is { ClusterSize: > 1 };

    private static List<MissileTrack> CreateTracks(
        int missileCount,
        double distance,
        bool isLrm,
        bool isHit)
    {
        var arcRatio = isLrm ? LrmArcRatio : SrmArcRatio;
        var impactRadius = isHit ? HitConvergeRadius : MissSpreadRadius;
        var spread = missileCount > 1;
        var tracks = new List<MissileTrack>(missileCount);

        for (var index = 0; index < missileCount; index++)
        {
            var variation = 1 + (index % 3 - 1) * ArcVariation;
            tracks.Add(new MissileTrack(
                spread ? SpreadOffset(index, LaunchSpreadRadius, 0.6) : new WeaponAttackPoint(0, 0),
                spread ? SpreadOffset(index, impactRadius, 2.1) : new WeaponAttackPoint(0, 0),
                Math.Max(0, distance * arcRatio * variation)));
        }

        return tracks;
    }

    /// <summary>
    /// A deterministic offset around a point, so the salvo has a visible spread without taking a
    /// random source and so the tracks can be asserted in tests.
    /// </summary>
    private static WeaponAttackPoint SpreadOffset(int index, double radius, double phase)
    {
        var angle = phase + index * GoldenAngle;
        var factor = 0.55 + 0.45 * (index * 37 % 100) / 100.0;
        return new WeaponAttackPoint(
            Math.Cos(angle) * radius * factor,
            Math.Sin(angle) * radius * factor);
    }
}
