namespace Sanet.MakaMek.Presentation.Models.Combat;

/// <summary>
/// Resolves the board-space geometry of a weapon attack request and picks the reduced-motion
/// timing. Returns <c>null</c> when the attacker has no MMUX v2 visual metadata, so the platform
/// layer can skip the effect without throwing or blocking the game.
/// </summary>
public static class WeaponAttackVisualFactory
{
    /// <summary>
    /// Builds the visual for one request, or <c>null</c> when the attacker has no visual cell.
    /// </summary>
    /// <param name="request">Resolved attack data from the presentation layer.</param>
    /// <param name="attacker">Attacker sprite geometry, including its optional part rects.</param>
    /// <param name="target">Target sprite geometry; may lack rects and still provide its hex.</param>
    /// <param name="missAngleDegrees">Board-space direction used to pick a point on the miss edge.</param>
    /// <param name="reducedMotion">Whether the short, non-blocking variant is requested.</param>
    public static WeaponAttackVisual? Create(
        WeaponAttackVisualRequest request,
        UnitAttackGeometry attacker,
        UnitAttackGeometry target,
        double missAngleDegrees,
        bool reducedMotion)
    {
        if (attacker.CellWidth <= 0 || attacker.CellHeight <= 0) return null;

        var origin = WeaponAttackGeometry.ResolvePartCenter(attacker, request.MountedPart);
        var impact = request.IsHit
            ? WeaponAttackGeometry.ResolvePartCenter(target, request.TargetPart)
            : WeaponAttackGeometry.ResolveHexEdgePoint(target.Hex, missAngleDegrees);
        var (duration, phaseHold) = ResolveTiming(request, origin, impact, reducedMotion);

        return new WeaponAttackVisual(
            request.AttackerId,
            request.TargetId,
            request.WeaponComponent,
            request.Style.Kind,
            request.AttackerTint,
            origin,
            impact,
            request.IsHit,
            request.SalvoCount,
            request.Style.ColorResourceKey,
            request.Style.Thickness,
            duration,
            reducedMotion ? TimeSpan.Zero : phaseHold,
            reducedMotion,
            request.ClusterSize,
            request.ClusterCount);
    }

    /// <summary>
    /// A missile salvo derives its playback length from the shot distance and the style's constant
    /// speed, and holds the phase only until the last impact plus a short settle; the smoke fade
    /// keeps running after the phase has moved on. Every other family uses the style's bounded
    /// duration for both.
    /// </summary>
    private static (TimeSpan Duration, TimeSpan PhaseHold) ResolveTiming(
        WeaponAttackVisualRequest request,
        WeaponAttackPoint origin,
        WeaponAttackPoint impact,
        bool reducedMotion)
    {
        if (request.Style.Kind == WeaponAttackVisualKind.Ppc)
        {
            var ppcDistance = Math.Sqrt(
                Math.Pow(impact.X - origin.X, 2) + Math.Pow(impact.Y - origin.Y, 2));
            var playback = PpcBoltProfile.ResolvePlaybackDuration(
                request.Style, ppcDistance, reducedMotion);
            return (playback, playback);
        }

        if (request.Style.Kind != WeaponAttackVisualKind.Missile)
        {
            var playback = reducedMotion ? request.Style.ReducedDuration : request.Style.Duration;
            return (playback, playback);
        }

        var distance = Math.Sqrt(
            Math.Pow(impact.X - origin.X, 2) + Math.Pow(impact.Y - origin.Y, 2));
        var profile = MissileSalvoProfile.Resolve(
            request.Style,
            request.ClusterCount,
            request.ClusterSize,
            request.SalvoCount,
            request.IsHit,
            distance,
            reducedMotion);
        return (profile.TotalDuration, profile.PhaseHoldDuration);
    }
}
