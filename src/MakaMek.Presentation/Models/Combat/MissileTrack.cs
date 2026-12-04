namespace Sanet.MakaMek.Presentation.Models.Combat;

/// <summary>
/// One visible missile's deviation from the straight line between the launcher and the target:
/// where it leaves the launcher, where it ends near the impact point and how high its arc rises.
/// Offsets keep the salvo from reading as a single rigid wave while staying pure and testable.
/// </summary>
/// <param name="StartOffset">Launch offset around the weapon origin, in map pixels.</param>
/// <param name="ImpactOffset">Arrival offset around the impact point, in map pixels.</param>
/// <param name="ArcHeight">Height of the arc above the straight line, in map pixels; the renderer
/// picks the side, so the value is never negative.</param>
public sealed record MissileTrack(
    WeaponAttackPoint StartOffset,
    WeaponAttackPoint ImpactOffset,
    double ArcHeight);
