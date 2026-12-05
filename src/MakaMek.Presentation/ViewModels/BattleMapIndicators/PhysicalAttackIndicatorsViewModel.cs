using Sanet.MakaMek.Core.Data.Game.Commands.Server;
using Sanet.MakaMek.Core.Data.Game.Mechanics.PhysicalAttacks;
using Sanet.MakaMek.Core.Models.Game;
using Sanet.MakaMek.Core.Models.Game.Mechanics.PhysicalAttack;
using Sanet.MakaMek.Core.Models.Units;
using Sanet.MakaMek.Presentation.Models.Presentation;
using Sanet.MakaMek.Presentation.ViewModels.Wrappers;
using Sanet.MVVM.Core.ViewModels;

namespace Sanet.MakaMek.Presentation.ViewModels.BattleMapIndicators;

/// <summary>
/// The physical attack badges the map draws for declarations that have not been fully resolved.
/// There is one badge per attacker because a unit declares at most one physical attack per turn.
/// </summary>
public class PhysicalAttackIndicatorsViewModel : BaseViewModel
{
    public List<PhysicalAttackIndicatorViewModel>? Indicators { get; private set; }

    /// <summary>
    /// Adds the badge for a declaration, replacing any declaration the same attacker already made so
    /// a repeated command does not stack two badges.
    /// </summary>
    public void Upsert(IUnit attacker, IUnit target, PhysicalAttackDeclarationData declaration)
    {
        if (attacker.Position is not { } attackerPosition || attacker.Owner == null) return;
        if (target.Position is not { } targetPosition) return;

        Indicators ??= [];
        Indicators.RemoveAll(indicator => indicator.AttackerId == attacker.Id);
        Indicators.Add(new PhysicalAttackIndicatorViewModel
        {
            AttackerId = attacker.Id,
            TargetId = target.Id,
            AttackType = declaration.AttackType,
            From = attackerPosition.Coordinates,
            To = targetPosition.Coordinates,
            AttackerTint = attacker.Owner.Tint,
            PendingLimbs = declaration.AttackerLimbs.ToList()
        });
        NotifyIndicatorsChanged();
    }

    /// <summary>
    /// Drops a movement-origin badge once its attacker no longer holds the declaration. The unit
    /// clears a Charge or DFA when it is destroyed, so this is how a voided declaration leaves the
    /// map without a resolution.
    /// </summary>
    public void RemoveVoided(IClientGame game)
    {
        if (Indicators is not { Count: > 0 }) return;
        if (!Indicators.Any(indicator =>
                PhysicalAttackDefinitions.IsMovementAttack(indicator.AttackType)))
            return;

        var unitsById = game.GetAllUnits().ToDictionary(unit => unit.Id);

        var removed = Indicators.RemoveAll(indicator =>
            PhysicalAttackDefinitions.IsMovementAttack(indicator.AttackType)
            && (!unitsById.TryGetValue(indicator.AttackerId, out var attacker)
                || !attacker.HasPendingMovementAttack));

        if (removed > 0) NotifyIndicatorsChanged();
    }

    /// <summary>
    /// Removes the limb a resolution reports from its badge; the badge itself only goes when the last
    /// declared limb is resolved. Hits and misses both count, and a command that reports an already
    /// resolved limb changes nothing.
    /// </summary>
    public void ApplyResolution(PhysicalAttackResolutionCommand command)
    {
        if (Indicators is not { Count: > 0 }) return;

        // A charge or a DFA declared against one unit can resolve against another unit that
        // replaced it in the target hex. The badge belongs to the declared target, so match that
        // instead; Charge and Dfa are mutually exclusive.
        var originalTargetId = command.ResolutionData.Charge?.OriginalTargetId;
        if (originalTargetId is null
            && command.ResolutionData.Dfa is { IsReplacementTarget: true } dfaResolution)
            originalTargetId = dfaResolution.OriginalTargetId;

        var indicatorTargetId = originalTargetId ?? command.TargetId;

        var index = Indicators.FindIndex(indicator =>
            indicator.AttackerId == command.AttackerId
            && indicator.TargetId == indicatorTargetId
            && indicator.AttackType == command.ResolutionData.AttackType);
        if (index < 0) return;

        var indicator = Indicators[index];

        // A movement-origin attack resolves once for the whole declaration and has no limb
        // remainder, so the badge simply goes away when its resolution is reported.
        if (PhysicalAttackDefinitions.IsMovementAttack(command.ResolutionData.AttackType))
        {
            Indicators.RemoveAt(index);
            NotifyIndicatorsChanged();
            return;
        }

        // A paired-arm attack such as Push resolves once for the whole declaration, so its badge
        // has no per-limb remainder. Punch and Kick still clear one limb per resolution.
        if (PhysicalAttackDefinitions.TryGet(command.ResolutionData.AttackType, out var definition)
            && definition.ResolvesAsSingleAttack)
        {
            Indicators.RemoveAt(index);
            NotifyIndicatorsChanged();
            return;
        }

        var remainingLimbs = indicator.PendingLimbs
            .Where(limb => limb != command.ResolutionData.AttackerLimb)
            .ToList();

        // The limb was not declared, or it was already resolved.
        if (remainingLimbs.Count == indicator.PendingLimbs.Count) return;

        if (remainingLimbs.Count == 0)
        {
            Indicators.RemoveAt(index);
        }
        else
        {
            Indicators[index] = indicator with { PendingLimbs = remainingLimbs };
        }

        NotifyIndicatorsChanged();
    }

    public void Clear()
    {
        if (Indicators is not { Count: > 0 }) return;
        Indicators.Clear();
        NotifyIndicatorsChanged();
    }

    private void NotifyIndicatorsChanged() => NotifyPropertyChanged(nameof(Indicators));
}
