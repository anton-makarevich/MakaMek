using Sanet.MakaMek.Core.Models.Units;
using Sanet.MakaMek.Core.Models.Units.Components.Engines;
using Sanet.MakaMek.Core.Models.Units.Components.Internal;
using Sanet.MakaMek.Core.Models.Units.Components.Weapons;
using Sanet.MakaMek.Core.Models.Units.Mechs;

namespace Sanet.MakaMek.Core.Models.Game.Mechanics.BattleValue;

internal static class MechDefensiveBattleValueExtensions
{
    private const decimal ExplosiveAmmoPenaltyPerSlot = 15m;
    private const decimal ArmorBattleValueFactor = 2.5m;
    private const decimal StructureBattleValueFactor = 1.5m;

    extension(Mech mech)
    {
        public DefensiveBattleValue CalculateDefensiveBattleValue(
            int targetMovementModifier,
            bool isCurrentState)
        {
            var engine = mech.GetAllComponents<Engine>().FirstOrDefault();
            var armorPoints = isCurrentState ? mech.TotalCurrentArmor : mech.TotalMaxArmor;
            var structurePoints = isCurrentState
                ? mech.TotalCurrentStructure
                : mech.TotalMaxStructure;
            var armorBattleValue = armorPoints * ArmorBattleValueFactor;
            var engineModifier = engine?.Type.GetBattleValueModifier() ?? 1m;
            var structureBattleValue = structurePoints * StructureBattleValueFactor * engineModifier;
            var hasGyro = isCurrentState
                ? mech.GetAvailableComponents<Gyro>().Any()
                : mech.GetAllComponents<Gyro>().Any();
            var gyroBattleValue = hasGyro ? mech.Tonnage * 0.5m : 0m;
            var defensiveEquipmentBattleValue = 0m;
            var explosiveAmmoPenalty = CalculateExplosiveAmmoPenalty(mech, engine, isCurrentState);
            var defensiveSubtotal = Math.Max(
                1m,
                armorBattleValue
                + structureBattleValue
                + gyroBattleValue
                + defensiveEquipmentBattleValue
                - explosiveAmmoPenalty);
            var defensiveFactor = 1m + targetMovementModifier / 10m;

            return new DefensiveBattleValue(
                armorPoints,
                structurePoints,
                armorBattleValue,
                structureBattleValue,
                gyroBattleValue,
                defensiveEquipmentBattleValue,
                explosiveAmmoPenalty,
                defensiveSubtotal,
                defensiveFactor,
                defensiveSubtotal * defensiveFactor);
        }
    }

    private static decimal CalculateExplosiveAmmoPenalty(
        Mech unit,
        Engine? engine,
        bool isCurrentState)
    {
        var ammoComponents = isCurrentState
            ? unit.GetAvailableComponents<Ammo>().Where(ammo => ammo.RemainingShots > 0)
            : unit.GetAllComponents<Ammo>();
        var penalty = 0m;

        foreach (var ammo in ammoComponents)
        {
            var location = ammo.FirstMountPartLocation;
            if (location is null || !HasExplosiveAmmoPenalty(engine, location.Value))
            {
                continue;
            }

            penalty += ExplosiveAmmoPenaltyPerSlot * ammo.Size;
        }

        return penalty;
    }

    private static bool HasExplosiveAmmoPenalty(Engine? engine, PartLocation location)
    {
        if (location.IsArm())
        {
            return location.GetDamageTransferLocation() is { } inward
                   && HasExplosiveAmmoPenalty(engine, inward);
        }

        if (location is PartLocation.LeftTorso or PartLocation.RightTorso)
        {
            return !IsCaseProtected(location) || HasSideTorsoEngineCriticals(engine);
        }

        return true;
    }

    private static bool IsCaseProtected(PartLocation location) => location switch
    {
        _ => false
    };

    private static bool HasSideTorsoEngineCriticals(Engine? engine) =>
        engine?.Type == EngineType.XLFusion;

    internal sealed record DefensiveBattleValue(
        int ArmorPoints,
        int StructurePoints,
        decimal ArmorBattleValue,
        decimal StructureBattleValue,
        decimal GyroBattleValue,
        decimal DefensiveEquipmentBattleValue,
        decimal ExplosiveAmmoPenalty,
        decimal DefensiveSubtotal,
        decimal DefensiveFactor,
        decimal DefensiveBattleRating);
}
