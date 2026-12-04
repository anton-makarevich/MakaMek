using Sanet.MakaMek.Core.Data.Units.Components;
using Sanet.MakaMek.Core.Models.Units;

namespace Sanet.MakaMek.Presentation.Models.Combat;

/// <summary>
/// A request to draw one resolved weapon attack. It carries only data the presentation already
/// knows; the platform layer resolves the unit's sprite geometry and decides whether the package
/// has the MMUX v2 metadata the visual needs.
/// </summary>
public sealed record WeaponAttackVisualRequest(
    Guid AttackerId,
    Guid TargetId,
    MakaMekComponent WeaponComponent,
    PartLocation MountedPart,
    PartLocation TargetPart,
    bool IsHit,
    string AttackerTint,
    int SalvoCount,
    WeaponAttackVisualStyle Style,
    int ClusterSize = 1,
    int ClusterCount = 1);
