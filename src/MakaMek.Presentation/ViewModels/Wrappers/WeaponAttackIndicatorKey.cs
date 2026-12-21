using Sanet.MakaMek.Core.Models.Units;

namespace Sanet.MakaMek.Presentation.ViewModels.Wrappers;

/// <summary>
/// Stable identity of a weapon declaration indicator: the same attacker, target and weapon slot
/// fields the declaration and its resolution commands carry.
/// </summary>
public readonly record struct WeaponAttackIndicatorKey(
    Guid AttackerId,
    Guid TargetId,
    PartLocation? Location,
    int FirstSlot);
