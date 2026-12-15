using Sanet.MakaMek.Core.Data.Game.Mechanics.BattleValue;
using Sanet.MakaMek.Core.Models.Units;
using Sanet.MakaMek.Core.Models.Units.Components;
using Sanet.MakaMek.Core.Models.Units.Components.Weapons;
using Sanet.MakaMek.Core.Models.Units.Mechs;
using Sanet.MakaMek.Map.Models;

namespace Sanet.MakaMek.Core.Models.Game.Mechanics.BattleValue;

internal static class MechOffensiveBattleValueExtensions
{
    extension(Mech mech)
    {
        public OffensiveBattleValue CalculateOffensiveBattleValue(
            int heatSinkCapacity,
            int movementHeat,
            bool isCurrentState)
        {
            var weapons = GetIncludedWeapons(mech, isCurrentState);
            var heatEfficiency = 6m + heatSinkCapacity - movementHeat;
            var candidates = BuildWeaponCandidates(weapons, out var totalWeaponHeat);
            var weaponBreakdowns = CalculateWeaponBattleValues(candidates, heatEfficiency);
            var weaponBattleValue = weaponBreakdowns.Sum(weapon => weapon.FinalContribution);
            var ammoBattleValue = CalculateAmmoBattleValue(mech, weapons, isCurrentState);
            var equipmentBattleValue = CalculateEquipmentBattleValue(mech, isCurrentState);
            var tonnageBattleValue = mech.Tonnage * 1m;
            var weaponBattleRating = weaponBattleValue + ammoBattleValue + equipmentBattleValue
                                     + tonnageBattleValue;

            return new OffensiveBattleValue(
                heatEfficiency,
                totalWeaponHeat,
                weaponBreakdowns,
                ammoBattleValue,
                equipmentBattleValue,
                tonnageBattleValue,
                weaponBattleRating);
        }
    }

    private static List<Weapon> GetIncludedWeapons(Mech unit, bool isCurrentState)
    {
        var weapons = isCurrentState
            ? unit.GetAvailableComponents<Weapon>()
            : unit.GetAllComponents<Weapon>();
        return
        [
            .. weapons
                .OrderBy(weapon => weapon.FirstMountPartLocation)
                .ThenBy(weapon => weapon.MountedAtFirstLocationSlots.FirstOrDefault())
                .ThenBy(weapon => weapon.Name, StringComparer.Ordinal)
        ];
    }

    private static List<WeaponCandidate> BuildWeaponCandidates(
        List<Weapon> weapons,
        out decimal totalWeaponHeat)
    {
        var forwardNonArmBattleValue = weapons
            .Where(weapon => IsNonArmWeapon(weapon, rearFiring: false))
            .Sum(weapon => weapon.BattleValue);
        var rearNonArmBattleValue = weapons
            .Where(weapon => IsNonArmWeapon(weapon, rearFiring: true))
            .Sum(weapon => weapon.BattleValue);
        var switchRearAndFront = forwardNonArmBattleValue < rearNonArmBattleValue;

        var candidates = new List<WeaponCandidate>(weapons.Count);
        for (var index = 0; index < weapons.Count; index++)
        {
            var weapon = weapons[index];
            var isArm = weapon.FirstMountPartLocation?.IsArm() == true;
            var isNominalRear = !isArm
                                && (switchRearAndFront ^ IsRearFiring(weapon));
            var baseBattleValue = weapon.BattleValue;
            var arcAdjustedBattleValue = isNominalRear
                ? baseBattleValue / 2m
                : baseBattleValue;
            candidates.Add(new WeaponCandidate(
                index,
                weapon.Name,
                baseBattleValue,
                arcAdjustedBattleValue,
                weapon.Heat));
        }

        totalWeaponHeat = candidates.Sum(candidate => candidate.Heat);
        return candidates;
    }

    private static bool IsNonArmWeapon(Weapon weapon, bool rearFiring)
    {
        var location = weapon.FirstMountPartLocation;
        return location is { } partLocation
               && !partLocation.IsArm()
               && IsRearFiring(weapon) == rearFiring;
    }

    private static bool IsRearFiring(Weapon weapon)
    {
        var location = weapon.FirstMountPartLocation;
        return location is { } partLocation
               && !partLocation.IsArm()
               && weapon.GetFiringArcs().Contains(FiringArc.Rear);
    }

    private static List<WeaponBattleValueBreakdown> CalculateWeaponBattleValues(
        List<WeaponCandidate> candidates,
        decimal heatEfficiency)
    {
        if (candidates.Count == 0)
        {
            return [];
        }

        var zeroHeatWeapons = candidates
            .Where(candidate => candidate.Heat == 0)
            .OrderBy(candidate => candidate.Index)
            .ToList();
        var heatWeapons = candidates
            .Where(candidate => candidate.Heat > 0)
            .OrderByDescending(candidate => candidate.ArcAdjustedBattleValue)
            .ThenBy(candidate => candidate.Heat)
            .ThenBy(candidate => candidate.Index)
            .ToList();

        var results = new Dictionary<int, WeaponBattleValueBreakdown>();
        foreach (var candidate in zeroHeatWeapons)
        {
            results[candidate.Index] = CreateWeaponBreakdown(
                candidate,
                candidate.ArcAdjustedBattleValue);
        }

        var heatEfficiencyExceeded = false;
        var runningHeat = 0m;
        foreach (var candidate in heatWeapons)
        {
            var heatAdjustedBattleValue = heatEfficiencyExceeded
                ? candidate.ArcAdjustedBattleValue / 2m
                : candidate.ArcAdjustedBattleValue;
            results[candidate.Index] = CreateWeaponBreakdown(candidate, heatAdjustedBattleValue);

            if (heatEfficiencyExceeded)
            {
                continue;
            }

            runningHeat += candidate.Heat;
            heatEfficiencyExceeded = runningHeat >= heatEfficiency;
        }

        return
        [
            .. candidates
                .OrderBy(candidate => candidate.Index)
                .Select(candidate => results[candidate.Index])
        ];
    }

    private static WeaponBattleValueBreakdown CreateWeaponBreakdown(
        WeaponCandidate candidate,
        decimal heatAdjustedBattleValue)
    {
        return new WeaponBattleValueBreakdown
        {
            Name = candidate.Name,
            BaseBattleValue = candidate.BaseBattleValue,
            ArcAdjustedBattleValue = candidate.ArcAdjustedBattleValue,
            Heat = candidate.Heat,
            HeatAdjustedBattleValue = heatAdjustedBattleValue,
            FinalContribution = heatAdjustedBattleValue
        };
    }

    private static decimal CalculateAmmoBattleValue(
        Mech unit,
        List<Weapon> weapons,
        bool isCurrentState)
    {
        var weaponModelBattleValues = new Dictionary<string, decimal>(StringComparer.Ordinal);
        foreach (var weapon in weapons)
        {
            var model = weapon.WeaponDefinition.Name;
            weaponModelBattleValues.TryGetValue(model, out var currentBattleValue);
            weaponModelBattleValues[model] = currentBattleValue + weapon.BattleValue;
        }

        var ammoComponents = isCurrentState
            ? unit.GetAvailableComponents<Ammo>().Where(ammo => ammo.RemainingShots > 0)
            : unit.GetAllComponents<Ammo>();
        var ammoBattleValues = new Dictionary<string, decimal>(StringComparer.Ordinal);

        foreach (var ammo in ammoComponents)
        {
            var model = ammo.Definition.Name;
            if (!weaponModelBattleValues.ContainsKey(model))
            {
                continue;
            }

            var battleValue = isCurrentState
                ? ScaleAmmoBattleValue(ammo)
                : ammo.BattleValue;
            ammoBattleValues[model] = ammoBattleValues.GetValueOrDefault(model) + battleValue;
        }

        return ammoBattleValues.Sum(entry =>
            Math.Min(entry.Value, weaponModelBattleValues[entry.Key]));
    }

    private static decimal ScaleAmmoBattleValue(Ammo ammo)
    {
        return ammo.FullAmmoShots <= 0
            ? 0m
            : ammo.BattleValue * ammo.RemainingShots / ammo.FullAmmoShots;
    }

    private static decimal CalculateEquipmentBattleValue(Mech unit, bool isCurrentState)
    {
        IEnumerable<Component> components = isCurrentState
            ? unit.GetAvailableComponents<Component>()
            : unit.GetAllComponents<Component>();
        return components
            .Where(component => component is not Weapon and not Ammo)
            .Sum(component => component.BattleValue);
    }

    internal sealed record OffensiveBattleValue(
        decimal HeatEfficiency,
        decimal TotalWeaponHeat,
        IReadOnlyList<WeaponBattleValueBreakdown> Weapons,
        decimal AmmoBattleValue,
        decimal EquipmentBattleValue,
        decimal TonnageBattleValue,
        decimal WeaponBattleRating);

    private sealed record WeaponCandidate(
        int Index,
        string Name,
        decimal BaseBattleValue,
        decimal ArcAdjustedBattleValue,
        decimal Heat);
}
