namespace Sanet.MakaMek.Presentation.Models.Combat;

/// <summary>
/// One straight piece of a PPC bolt in map/content coordinates. The two ratios are the position
/// along the shot (0 at the muzzle, 1 at the impact) where the renderer should light the piece, so
/// the bolt can be revealed head-first instead of appearing as a whole beam.
/// </summary>
public sealed record PpcBoltSegment(
    WeaponAttackPoint Start,
    WeaponAttackPoint End,
    double StartRatio,
    double EndRatio);
