using Sanet.MakaMek.Core.Models.Units.Components.Weapons;
using Sanet.MakaMek.Map.Models;

namespace Sanet.MakaMek.Presentation.ViewModels.Wrappers;

public record WeaponAttackIndicatorViewModel
{
    public required Guid AttackerId { get; init; }
    public required HexCoordinates From { get; init; }
    public required HexCoordinates To { get; init; }
    public required Weapon Weapon { get; init; }
    public required string AttackerTint { get; init; } 
    public required int LineOffset { get; init; }
    public required Guid TargetId { get; init; }

    public WeaponAttackIndicatorKey Key
    {
        get
        {
            var assignment = Weapon.SlotAssignments.Count > 0 ? Weapon.SlotAssignments[0] : null;
            return new WeaponAttackIndicatorKey(
                AttackerId,
                TargetId,
                assignment?.Location,
                assignment?.FirstSlot ?? 0);
        }
    }
}
