using Sanet.MakaMek.Core.Data.Units.Components;

namespace Sanet.MakaMek.Presentation.Models.Combat;

/// <summary>
/// One resolved weapon attack ready to draw: its endpoints, hit result, visual tokens and the
/// bounded time the phase gate may wait for it.
/// </summary>
/// <param name="AttackerId">Unit that fired.</param>
/// <param name="TargetId">Unit that was targeted.</param>
/// <param name="WeaponComponent">Component that fired.</param>
/// <param name="Kind">Visual family of the weapon.</param>
/// <param name="AttackerTint">Owner tint, kept for renderers that layer it with the palette.</param>
/// <param name="Origin">Weapon origin in map/content coordinates.</param>
/// <param name="Impact">Impact point in map/content coordinates.</param>
/// <param name="IsHit">Whether the shot hit; a miss ends on the target hex edge.</param>
/// <param name="SalvoCount">Number of projectiles the effect may show.</param>
/// <param name="ColorResourceKey">Brush resource the renderer resolves.</param>
/// <param name="Thickness">Effect weight in unscaled map pixels.</param>
/// <param name="Duration">
/// Playback length. A flamer may keep its flame fading for a short, bounded time after this window.
/// </param>
/// <param name="PhaseHoldDuration">
/// How long the phase gate may wait for this effect. Zero under reduced motion, because a reduced
/// effect must never make the game wait.
/// </param>
/// <param name="IsReducedMotion">Whether the renderer must use its static/short variant.</param>
/// <param name="ClusterSize">
/// Missiles represented by one visible dot, taken from the firing weapon's definition; one for
/// systems without missile clusters.
/// </param>
/// <param name="ClusterCount">
/// Clusters the firing weapon fires, taken from its definition; one for systems without clusters.
/// </param>
public sealed record WeaponAttackVisual(
    Guid AttackerId,
    Guid TargetId,
    MakaMekComponent WeaponComponent,
    WeaponAttackVisualKind Kind,
    string AttackerTint,
    WeaponAttackPoint Origin,
    WeaponAttackPoint Impact,
    bool IsHit,
    int SalvoCount,
    string ColorResourceKey,
    double Thickness,
    TimeSpan Duration,
    TimeSpan PhaseHoldDuration,
    bool IsReducedMotion,
    int ClusterSize = 1,
    int ClusterCount = 1);
