using Sanet.MakaMek.Core.Data.Game.Mechanics.BattleValue;
using Sanet.MakaMek.Core.Models.Game.Rules;
using Sanet.MakaMek.Core.Models.Units;
using Sanet.MakaMek.Core.Models.Units.Components;
using Sanet.MakaMek.Core.Models.Units.Components.Engines;
using Sanet.MakaMek.Core.Models.Units.Mechs;
using Sanet.MakaMek.Core.Models.Units.Pilots;
using Sanet.MakaMek.Map.Models;

namespace Sanet.MakaMek.Core.Models.Game.Mechanics.BattleValue;

public sealed class MechBattleValueCalculator : IUnitBattleValueCalculator
{
    private static readonly decimal[,] SkillMultipliers =
    {
        { 2.42m, 2.31m, 2.21m, 2.10m, 1.93m, 1.75m, 1.68m, 1.59m, 1.50m },
        { 2.21m, 2.11m, 2.02m, 1.92m, 1.76m, 1.60m, 1.54m, 1.46m, 1.38m },
        { 1.93m, 1.85m, 1.76m, 1.68m, 1.54m, 1.40m, 1.35m, 1.28m, 1.21m },
        { 1.66m, 1.58m, 1.51m, 1.44m, 1.32m, 1.20m, 1.16m, 1.10m, 1.04m },
        { 1.38m, 1.32m, 1.26m, 1.20m, 1.10m, 1.00m, 0.95m, 0.90m, 0.85m },
        { 1.31m, 1.19m, 1.13m, 1.08m, 0.99m, 0.90m, 0.86m, 0.81m, 0.77m },
        { 1.24m, 1.12m, 1.07m, 1.02m, 0.94m, 0.85m, 0.81m, 0.77m, 0.72m },
        { 1.17m, 1.06m, 1.01m, 0.96m, 0.88m, 0.80m, 0.76m, 0.72m, 0.68m },
        { 1.10m, 0.99m, 0.95m, 0.90m, 0.83m, 0.75m, 0.71m, 0.68m, 0.64m }
    };

    private readonly IRulesProvider _rulesProvider;

    public MechBattleValueCalculator(IRulesProvider rulesProvider)
    {
        _rulesProvider = rulesProvider;
    }

    public bool CanCalculate(IUnit unit) => unit is Mech;

    public BattleValueBreakdown CalculateBattleValue(IUnit unit)
    {
        return Calculate(unit, isCurrentState: false);
    }

    public BattleValueBreakdown CalculateCurrentBattleValue(IUnit unit)
    {
        return Calculate(unit, isCurrentState: true);
    }

    private BattleValueBreakdown Calculate(IUnit unit, bool isCurrentState)
    {
        if (unit is not Mech mech)
        {
            throw new NotSupportedException(
                $"Battle value calculation is not supported for unit type {unit.GetType().Name}.");
        }

        var movement = CalculateMovement(mech, isCurrentState);
        var defensive = mech.CalculateDefensiveBattleValue(
            movement.TargetMovementModifier,
            isCurrentState);
        var heatSinkCapacity = isCurrentState
            ? mech.HeatDissipation
            : mech.DesignHeatDissipation;
        var offensive = mech.CalculateOffensiveBattleValue(
            heatSinkCapacity,
            movement.MovementHeat,
            isCurrentState);
        var offensiveBattleRating = offensive.WeaponBattleRating * movement.SpeedFactor;
        var unskilledBattleValue = RoundHalfUp(
            defensive.DefensiveBattleRating + offensiveBattleRating);
        var pilotSkillMultiplier = isCurrentState ? GetPilotSkillMultiplier(mech.Pilot) : 1m;
        var total = RoundHalfUp(unskilledBattleValue * pilotSkillMultiplier);

        return new BattleValueBreakdown
        {
            ArmorPoints = defensive.ArmorPoints,
            StructurePoints = defensive.StructurePoints,
            ArmorBattleValue = defensive.ArmorBattleValue,
            StructureBattleValue = defensive.StructureBattleValue,
            GyroBattleValue = defensive.GyroBattleValue,
            DefensiveEquipmentBattleValue = defensive.DefensiveEquipmentBattleValue,
            ExplosiveAmmoPenalty = defensive.ExplosiveAmmoPenalty,
            DefensiveSubtotal = defensive.DefensiveSubtotal,
            TargetMovementModifier = movement.TargetMovementModifier,
            DefensiveFactor = defensive.DefensiveFactor,
            DefensiveBattleRating = defensive.DefensiveBattleRating,
            HeatSinkCapacity = heatSinkCapacity,
            MovementHeat = movement.MovementHeat,
            HeatEfficiency = offensive.HeatEfficiency,
            TotalWeaponHeat = offensive.TotalWeaponHeat,
            Weapons = offensive.Weapons,
            AmmoBattleValue = offensive.AmmoBattleValue,
            EquipmentBattleValue = offensive.EquipmentBattleValue,
            TonnageBattleValue = offensive.TonnageBattleValue,
            WeaponBattleRating = offensive.WeaponBattleRating,
            BattleValueMovementPoints = movement.BattleValueMovementPoints,
            SpeedFactor = movement.SpeedFactor,
            OffensiveBattleRating = offensiveBattleRating,
            PilotSkillMultiplier = pilotSkillMultiplier,
            UnskilledBattleValue = unskilledBattleValue,
            Total = total
        };
    }

    private MovementProfile CalculateMovement(Mech mech, bool isCurrentState)
    {
        var walkingMp = isCurrentState
            ? mech.DamageReducedMovement
            : CalculateDesignWalkingMp(mech);
        var hasMasc = mech.GetAllComponents<Masc>().Any(masc =>
            !isCurrentState || IsFunctionalComponent(masc));
        var runningMp = hasMasc
            ? walkingMp * 2
            : (int)Math.Ceiling(walkingMp * 1.5);
        var jumpingMp = CalculateJumpingMp(mech, isCurrentState);

        var runningTmm = runningMp > 0
            ? _rulesProvider.GetTargetMovementModifier(runningMp)
            : 0;
        var jumpingTmm = jumpingMp > 0
            ? _rulesProvider.GetTargetMovementModifier(jumpingMp) + 1
            : 0;
        var targetMovementModifier = Math.Max(runningTmm, jumpingTmm);

        var runningHeat = runningMp > 0
            ? _rulesProvider.GetMovementHeatPoints(MovementType.Run, runningMp)
            : 0;
        var jumpingHeat = jumpingMp > 0
            ? _rulesProvider.GetMovementHeatPoints(MovementType.Jump, jumpingMp)
            : 0;
        var movementHeat = Math.Max(runningHeat, jumpingHeat);
        var battleValueMp = runningMp + (jumpingMp + 1) / 2;

        return new MovementProfile(
            targetMovementModifier,
            movementHeat,
            battleValueMp,
            CalculateSpeedFactor(battleValueMp));
    }

    private static int CalculateDesignWalkingMp(Mech mech)
    {
        var engine = mech.GetAllComponents<Engine>().FirstOrDefault();
        return engine is null || mech.Tonnage <= 0
            ? 0
            : engine.Rating / mech.Tonnage;
    }

    private static int CalculateJumpingMp(Mech mech, bool isCurrentState)
    {
        return mech.GetAllComponents<JumpJets>()
            .Where(jumpJet => !isCurrentState || IsOperationalComponent(jumpJet))
            .Sum(jumpJet => jumpJet.JumpMp);
    }

    private static decimal CalculateSpeedFactor(int mp)
    {
        var factor = Math.Pow(1 + (mp - 5) / 10d, 1.2);
        return Math.Round((decimal)factor, 2, MidpointRounding.AwayFromZero);
    }

    private static decimal GetPilotSkillMultiplier(IPilot? pilot)
    {
        var gunnery = pilot?.Gunnery ?? 4;
        var piloting = pilot?.Piloting ?? 5;
        if (gunnery is < 0 or > 8)
        {
            throw new ArgumentOutOfRangeException(
                nameof(pilot), gunnery, "Gunnery skill must be between 0 and 8.");
        }

        if (piloting is < 0 or > 8)
        {
            throw new ArgumentOutOfRangeException(
                nameof(pilot), piloting, "Piloting skill must be between 0 and 8.");
        }

        return SkillMultipliers[gunnery, piloting];
    }

    private static int RoundHalfUp(decimal value)
    {
        return (int)Math.Round(value, 0, MidpointRounding.AwayFromZero);
    }

    private static bool IsOperationalComponent(Component component)
    {
        return component.IsActive && IsFunctionalComponent(component);
    }

    private static bool IsFunctionalComponent(Component component)
    {
        return !component.IsDestroyed
               && component.IsMounted
               && !component.IsFlooded
               && !component.SlotAssignments.Any(assignment => assignment.UnitPart.IsDestroyed);
    }

    private sealed record MovementProfile(
        int TargetMovementModifier,
        int MovementHeat,
        int BattleValueMovementPoints,
        decimal SpeedFactor);
}
