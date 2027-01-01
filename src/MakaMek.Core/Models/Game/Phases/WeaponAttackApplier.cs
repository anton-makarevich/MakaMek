using Sanet.MakaMek.Core.Data.Game;
using Sanet.MakaMek.Core.Data.Game.Commands.Server;
using Sanet.MakaMek.Core.Models.Game.Players;
using Sanet.MakaMek.Core.Models.Units;
using Sanet.MakaMek.Core.Models.Units.Components.Weapons;

namespace Sanet.MakaMek.Core.Models.Game.Phases;

/// <summary>
/// Applies one resolved weapon attack: damage, external heat, the resolution command, hull breach,
/// critical hits and the consciousness rolls, then records the damage for the end-of-phase PSRs.
/// Extracted from <see cref="WeaponAttackResolutionPhase"/>.
/// </summary>
internal sealed class WeaponAttackApplier(ServerGame game, WeaponAttackResolutionState state)
{
    private sealed class CriticalHitsOutcome(
        IReadOnlyList<ComponentHitData> componentHits,
        IReadOnlyList<PartLocation> blownOffParts)
    {
        public IReadOnlyList<ComponentHitData> ComponentHits { get; } = componentHits;
        public IReadOnlyList<PartLocation> BlownOffParts { get; } = blownOffParts;
    }

    public void Apply(
        IPlayer player,
        IUnit attacker,
        Weapon weapon,
        IUnit target,
        AttackResolutionData resolution)
    {
        // Track destroyed parts before damage
        var destroyedPartsBefore = GetDestroyedParts(target);
        var wasDestroyedBefore = target.IsDestroyed;

        ApplyDamage(target, weapon, resolution);

        // Check which parts are newly destroyed and whether the unit was destroyed by this attack
        var newlyDestroyedParts = GetDestroyedParts(target).Except(destroyedPartsBefore).ToList();
        var unitNewlyDestroyed = !wasDestroyedBefore && target.IsDestroyed;

        resolution = resolution with
        {
            DestroyedParts = newlyDestroyedParts.Count != 0 ? newlyDestroyedParts : null,
            UnitDestroyed = unitNewlyDestroyed
        };

        PublishResolution(player, attacker, weapon, target, resolution);

        ApplyHullBreach(target, resolution);
        var criticalHitsCommand = CalculateCriticalHitsCommand(target, resolution);

        // Apply and publish critical hits, then resolve pilot consequences (including ammo
        // explosion consciousness rolls) after the resolution and critical-hit commands.
        game.ResolveCriticalHitsAndPilotConsequences(
            target,
            criticalHitsCommand,
            game.CommandPublisher.PublishCommand);

        var criticalHits = new CriticalHitsOutcome(
            criticalHitsCommand?.CriticalHits.SelectMany(ch => ch.HitComponents ?? []).ToList() ?? [],
            criticalHitsCommand?.CriticalHits.Where(ch => ch.IsBlownOff).Select(ch => ch.Location).ToList() ?? []);

        var allDestroyedParts = (resolution.DestroyedParts ?? []).Concat(criticalHits.BlownOffParts).Distinct();
        state.Accumulate(target.Id, criticalHits.ComponentHits, allDestroyedParts);
    }

    private static List<PartLocation> GetDestroyedParts(IUnit unit) =>
        [.. unit.Parts.Values
            .Where(p => p.IsDestroyed).Select(p => p.Location)];

    private static void ApplyDamage(IUnit target, Weapon weapon, AttackResolutionData resolution)
    {
        if (resolution is not { IsHit: true, HitLocationsData.HitLocations: not null }) return;

        target.ApplyDamage(resolution.HitLocationsData.HitLocations, resolution.AttackDirection);

        // Apply external heat if the weapon has ExternalHeat property
        if (weapon.ExternalHeat > 0
            && resolution.HitLocationsData.HitLocations.Any(h => h.CoveringHexAbsorption == null))
        {
            target.AddExternalHeat(weapon.Name, weapon.ExternalHeat);
        }
    }

    private void PublishResolution(
        IPlayer player,
        IUnit attacker,
        Weapon weapon,
        IUnit target,
        AttackResolutionData resolution)
    {
        var command = new WeaponAttackResolutionCommand
        {
            ResolutionId = Guid.NewGuid(),
            GameOriginId = game.Id,
            PlayerId = player.Id,
            AttackerId = attacker.Id,
            WeaponData = weapon.ToData(),
            TargetId = target.Id,
            ResolutionData = resolution
        };

        attacker.FireWeapon(command.WeaponData);

        game.CommandPublisher.PublishCommand(command);
    }

    /// <summary>
    /// Calculates and sends the hull breach if the target was submerged and took damage.
    /// </summary>
    private void ApplyHullBreach(IUnit target, AttackResolutionData resolution)
    {
        var hitLocations = resolution.HitLocationsData?.HitLocations;
        if (hitLocations == null || !hitLocations.Any(h => h.Damage.Any(HasAnyDamage))) return;

        var hullBreachCommand = game.HullBreachCalculator
            .CalculateAndApplyHullBreach(target, [.. hitLocations.SelectMany(h => h.Damage)]);

        if (hullBreachCommand == null) return;

        hullBreachCommand.GameOriginId = game.Id;
        game.CommandPublisher.PublishCommand(hullBreachCommand);
    }

    /// <summary>
    /// Calculates the critical hits if any location received structure damage, or returns null
    /// when there are no structure-damage locations or no critical hits occurred.
    /// </summary>
    private CriticalHitsResolutionCommand? CalculateCriticalHitsCommand(IUnit target, AttackResolutionData resolution)
    {
        var hitLocations = resolution.HitLocationsData?.HitLocations;
        if (hitLocations == null || !hitLocations.Any(h => h.Damage.Any(d => d.StructureDamage > 0)))
            return null;

        return game.CriticalHitsCalculator
            .CalculateCriticalHits(target, [.. hitLocations.SelectMany(h => h.Damage)]);
    }

    private static bool HasAnyDamage(LocationDamageData damage) =>
        damage.ArmorDamage > 0 || damage.StructureDamage > 0;
}
