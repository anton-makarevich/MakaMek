using Sanet.MakaMek.Core.Data.Game;
using Sanet.MakaMek.Core.Data.Game.Commands.Server;
using Sanet.MakaMek.Core.Models.Game.Dice;
using Sanet.MakaMek.Core.Models.Units;
using Sanet.MakaMek.Core.Models.Units.Components.Weapons;
using Sanet.MakaMek.Core.Models.Units.Mechs;
using Sanet.MakaMek.Core.Models.Units.Pilots;
using Sanet.MakaMek.Core.Utils;

namespace Sanet.MakaMek.Core.Models.Game.Mechanics;

/// <summary>
/// Calculator for determining critical hits based on structure damage
/// </summary>
public class CriticalHitsCalculator : ICriticalHitsCalculator
{
    private readonly IDiceRoller _diceRoller;
    private readonly IDamageTransferCalculator _damageTransferCalculator;
    private readonly IMechFactory _mechFactory;

    /// <summary>
    /// Initializes a calculator that resolves critical hits against a private simulation copy of each unit.
    /// </summary>
    /// <param name="diceRoller">The dice roller used for critical-hit resolution.</param>
    /// <param name="damageTransferCalculator">The calculator used for component explosion damage.</param>
    /// <param name="mechFactory">The factory used to create isolated simulation copies.</param>
    public CriticalHitsCalculator(
        IDiceRoller diceRoller,
        IDamageTransferCalculator damageTransferCalculator,
        IMechFactory mechFactory)
    {
        _diceRoller = diceRoller;
        _damageTransferCalculator = damageTransferCalculator;
        _mechFactory = mechFactory;
    }
    
    /// <summary>
    /// Calculates critical hits without mutating the authoritative unit, including the newly destroyed
    /// locations and unit-destruction state they would cause.
    /// </summary>
    /// <param name="unit">The unit receiving the critical-hit effects.</param>
    /// <param name="hitLocationsData">The structure-damage locations that require critical-hit resolution.</param>
    /// <returns>A command containing the calculated results and destruction metadata, or <see langword="null"/> when no critical hits occurred.</returns>
    public CriticalHitsResolutionCommand? CalculateCriticalHits(IUnit unit, List<LocationDamageData> hitLocationsData)
    {
        var requests = CreateDamageRequests(hitLocationsData);
        return CalculateCriticalHits(unit, requests);
    }

    public CriticalHitsResolutionCommand? CalculateForcedCriticalHits(
        IUnit unit,
        IReadOnlyList<PartLocation> locations)
    {
        var requests = locations
            .Distinct()
            .Select(location => CriticalHitRequest.ForForcedCriticalHit(location, 1))
            .ToList();

        return CalculateCriticalHits(unit, requests);
    }

    private CriticalHitsResolutionCommand? CalculateCriticalHits(
        IUnit unit,
        List<CriticalHitRequest> requests)
    {
        if (requests.Count == 0)
            return null;

        var destroyedPartsBefore = GetDestroyedParts(unit);
        var wasDestroyedBefore = unit.IsDestroyed;

        var simulationUnit = CreateSimulationUnit(unit);
        var allCriticalHitsData = ProcessAndApplyCriticalHitsDamage(simulationUnit, requests);

        // If no critical hits occurred, no need to send a command
        if (allCriticalHitsData.Count == 0)
            return null;

        return CreateResolutionCommand(
            unit,
            simulationUnit,
            allCriticalHitsData,
            destroyedPartsBefore,
            wasDestroyedBefore);
    }

    private static List<CriticalHitRequest> CreateDamageRequests(IEnumerable<LocationDamageData> hitLocationsData) =>
        [.. hitLocationsData
            .Where(damage => damage.StructureDamage > 0)
            .Select(damage => CriticalHitRequest.ForDamage(damage.Location, damage.StructureDamage))];

    private static HashSet<PartLocation> GetDestroyedParts(IUnit unit) =>
        [.. unit.Parts.Values
            .Where(part => part.IsDestroyed)
            .Select(part => part.Location)];

    private static List<PartLocation> GetNewlyDestroyedParts(
        Unit simulationUnit,
        HashSet<PartLocation> destroyedPartsBefore) =>
        [.. simulationUnit.Parts.Values
            .Where(part => part.IsDestroyed && !destroyedPartsBefore.Contains(part.Location))
            .Select(part => part.Location)];

    private static CriticalHitsResolutionCommand CreateResolutionCommand(
        IUnit unit,
        Unit simulationUnit,
        List<LocationCriticalHitsData> criticalHits,
        HashSet<PartLocation> destroyedPartsBefore,
        bool wasDestroyedBefore)
    {
        // The authoritative unit is deliberately left untouched, so the destruction metadata must be
        // read from the simulation copy the critical hits were actually applied to.
        var newlyDestroyedParts = GetNewlyDestroyedParts(simulationUnit, destroyedPartsBefore);

        return new CriticalHitsResolutionCommand
        {
            GameOriginId = Guid.Empty,
            TargetId = unit.Id,
            CriticalHits = criticalHits,
            DestroyedParts = newlyDestroyedParts.Count > 0 ? newlyDestroyedParts : null,
            UnitDestroyed = !wasDestroyedBefore && simulationUnit.IsDestroyed
        };
    }
    
    public HeatExplosionResolution CalculateCriticalHitsForHeatExplosion(
        Unit unit,
        Ammo explodingComponent) // only ammo can explode from heat
    {
        var explosionDamage = explodingComponent.GetExplosionDamage();
        if (explosionDamage <= 0) return HeatExplosionResolution.None; //no possible damage, no explosion
        
        var location = explodingComponent.FirstMountPartLocation;
        if (!location.HasValue) return HeatExplosionResolution.None;

        // Ensure the component has a resolvable slot
        var slots = explodingComponent.MountedAtFirstLocationSlots;
        if (slots.Length == 0)
            return HeatExplosionResolution.None;
        
        var explosionDamageData = _damageTransferCalculator
            .CalculateExplosionDamage(unit, location.Value, explosionDamage);

        // Create the initial forced critical hit for the exploding component
        var componentHitData = new ComponentHitData
        {
            Type = explodingComponent.ComponentType,
            Slot = slots[0],
            ExplosionDamage = explosionDamage,
            ExplosionDamageDistribution = [.. explosionDamageData]
        };

        var forcedCriticalHit = new LocationCriticalHitsData(
            location.Value,
            [], // No roll for forced critical hit
            1, // One forced critical hit
            [componentHitData],
            false // Not blown off
        );
        
        var destroyedPartsBefore = GetDestroyedParts(unit);
        var wasDestroyedBefore = unit.IsDestroyed;

        var simulationUnit = CreateSimulationUnit(unit);
        simulationUnit.ApplyCriticalHits([forcedCriticalHit]);
        var explosionConsequences = ProcessAndApplyCriticalHitsDamage(
            simulationUnit,
            CreateDamageRequests(explosionDamageData));

        var criticalHits = new List<LocationCriticalHitsData> { forcedCriticalHit }
            .Concat(explosionConsequences).ToList();

        // Read the destruction off the simulation copy: the authoritative unit is only damaged later,
        // when the resulting command is handled.
        var newlyDestroyedParts = GetNewlyDestroyedParts(simulationUnit, destroyedPartsBefore);

        return new HeatExplosionResolution(
            criticalHits,
            newlyDestroyedParts.Count > 0 ? newlyDestroyedParts : null,
            !wasDestroyedBefore && simulationUnit.IsDestroyed);
    }
    
    private Unit CreateSimulationUnit(IUnit unit)
    {
        var simulationUnit = unit.CloneUnit(_mechFactory);
        // The clone drops the pilot; copy it so critical-hit crew effects are evaluated on the
        // simulation without touching the original pilot.
        if (unit.Pilot is { } pilot)
            simulationUnit.AssignPilot(new MechWarrior(pilot.ToData()));
        return simulationUnit;
    }

    private List<LocationCriticalHitsData> ProcessAndApplyCriticalHitsDamage(
        Unit unit,
        List<CriticalHitRequest> requests)
    {
        var allCriticalHitsData = new List<LocationCriticalHitsData>();
        var requestsToProcess = new Queue<CriticalHitRequest>(requests);

        while (requestsToProcess.Count > 0)
        {
            var request = requestsToProcess.Dequeue();
            var criticalHitsData = ResolveCriticalHitRequest(unit, request);
            if (criticalHitsData != null)
            {
                // Apply intermediate results only to the simulation unit so chained explosions
                // can resolve against the updated state without mutating the authoritative unit.
                unit.ApplyCriticalHits([criticalHitsData]);
                allCriticalHitsData.Add(criticalHitsData);
            }

            var explosions = criticalHitsData?
                .HitComponents?.SelectMany(c => c.ExplosionDamageDistribution) ?? [];
            foreach (var explosion in explosions)
            {
                if (explosion.StructureDamage > 0)
                {
                    requestsToProcess.Enqueue(
                        CriticalHitRequest.ForDamage(explosion.Location, explosion.StructureDamage));
                }
            }
        }

        return allCriticalHitsData;
    }

    private LocationCriticalHitsData? ResolveCriticalHitRequest(Unit unit, CriticalHitRequest request) =>
        request.ForcedCriticalHitCount is { } forcedCriticalHitCount
            ? unit is Mech mech
                ? mech.ResolveCriticalHitSlots(
                    request.Location,
                    forcedCriticalHitCount,
                    _diceRoller,
                    _damageTransferCalculator)
                : null
            : CalculateCriticalHitsForLocation(unit, request.Location, request.StructureDamage);

    /// <summary>
    /// Calculates critical hits for a specific location that received structure damage
    /// </summary>
    private LocationCriticalHitsData? CalculateCriticalHitsForLocation(
        Unit unit,
        PartLocation location,
        int structureDamage)
    {
        if (!unit.Parts.TryGetValue(location, out var part) 
            || part is not { CurrentStructure: > 0 } || structureDamage <= 0)
            return null;

        // Roll for critical hits
        var criticalHitsData = unit.CalculateCriticalHitsData(location, _diceRoller, _damageTransferCalculator);
        if (criticalHitsData == null)
            return null;
        
        return criticalHitsData with { Location = location };
    }

    private readonly record struct CriticalHitRequest(
        PartLocation Location,
        int StructureDamage,
        int? ForcedCriticalHitCount)
    {
        public static CriticalHitRequest ForDamage(PartLocation location, int structureDamage) =>
            new(location, structureDamage, null);

        public static CriticalHitRequest ForForcedCriticalHit(PartLocation location, int count) =>
            new(location, 0, count);
    }
}
