using Sanet.MakaMek.Core.Data.Game.Commands.Client;
using Sanet.MakaMek.Core.Data.Game.Commands.Server;
using Sanet.MakaMek.Core.Models.Game;
using Sanet.MakaMek.Core.Models.Units.Components.Weapons;
using Sanet.MakaMek.Presentation.Models.Presentation;
using Sanet.MakaMek.Presentation.ViewModels.Wrappers;
using Sanet.MVVM.Core.ViewModels;

namespace Sanet.MakaMek.Presentation.ViewModels.BattleMapIndicators;

/// <summary>
/// The weapon attack badges the map draws for declarations that have not been resolved yet. One
/// badge per declared weapon, offset per target so several attacks against one unit stay readable.
/// </summary>
public class WeaponAttackIndicatorsViewModel : BaseViewModel
{
    private const int LineOffsetStep = 5;

    public List<WeaponAttackIndicatorViewModel>? Indicators { get; private set; }

    /// <summary>
    /// Adds a badge for every assignment of a weapon attack declaration. Target offsets are local to
    /// the declaration, so a later declaration starts a fresh group and never overlaps an earlier one.
    /// </summary>
    public void AddDeclaration(IClientGame game, WeaponAttackDeclarationCommand command)
    {
        var units = game.GetAllUnits();
        var attacker = units.FirstOrDefault(unit => unit.Id == command.UnitId);

        if (attacker?.Position == null || attacker.Owner == null) return;

        Indicators ??= [];

        var targetOffsets = new Dictionary<Guid, int>();

        var newIndicators = command.WeaponTargets
            .Select(weaponTarget =>
            {
                var assignment = weaponTarget.Weapon.Assignments.Count > 0
                    ? weaponTarget.Weapon.Assignments[0]
                    : null;
                if (assignment is null) return null;

                var target = units.FirstOrDefault(unit => unit.Id == weaponTarget.TargetId);

                if (target?.Position == null) throw new InvalidOperationException("The target should be deployed");

                var offset = targetOffsets.GetValueOrDefault(target.Id, LineOffsetStep);

                var weapon = attacker.GetMountedComponentAtLocation<Weapon>(
                    assignment.Location,
                    assignment.FirstSlot);

                if (weapon == null) throw new InvalidOperationException("The weapon is not found");

                var indicator = new WeaponAttackIndicatorViewModel
                {
                    AttackerId = attacker.Id,
                    From = attacker.Position!.Coordinates,
                    To = target.Position!.Coordinates,
                    Weapon = weapon,
                    AttackerTint = attacker.Owner.Tint,
                    LineOffset = offset,
                    TargetId = target.Id
                };

                targetOffsets[target.Id] = offset + LineOffsetStep;

                return indicator;
            })
            .Where(indicator => indicator is not null)
            .Select(indicator => indicator!)
            .ToList();

        Indicators.AddRange(newIndicators);
        NotifyIndicatorsChanged();
    }

    /// <summary>
    /// Removes the badge whose attacker, target and weapon slot match the resolution. Matching the
    /// attacker matters when two units fire the same weapon slot at the same target.
    /// </summary>
    public void RemoveResolution(WeaponAttackResolutionCommand command)
    {
        if (Indicators is not { Count: > 0 }) return;

        var assignment = command.WeaponData.Assignments.Count > 0
            ? command.WeaponData.Assignments[0]
            : null;
        if (assignment is null) return;

        var removed = Indicators.RemoveAll(indicator =>
            indicator.AttackerId == command.AttackerId
            && indicator.Weapon.SlotAssignments.Count > 0
            && indicator.Weapon.SlotAssignments[0] is { } slotAssignment
            && slotAssignment.Location == assignment.Location
            && slotAssignment.FirstSlot == assignment.FirstSlot
            && indicator.TargetId == command.TargetId);

        if (removed > 0) NotifyIndicatorsChanged();
    }

    public void Clear()
    {
        if (Indicators is not { Count: > 0 }) return;
        Indicators.Clear();
        NotifyIndicatorsChanged();
    }

    private void NotifyIndicatorsChanged() => NotifyPropertyChanged(nameof(Indicators));
}
