namespace Sanet.MakaMek.Core.Data.Game.Mechanics.BattleValue;

public sealed record BattleValueBreakdown
{
    public required int ArmorPoints { get; init; }
    public required int StructurePoints { get; init; }
    public required decimal ArmorBattleValue { get; init; }
    public required decimal StructureBattleValue { get; init; }
    public required decimal GyroBattleValue { get; init; }
    public required decimal DefensiveEquipmentBattleValue { get; init; }
    public required decimal ExplosiveAmmoPenalty { get; init; }
    public required decimal DefensiveSubtotal { get; init; }
    public required int TargetMovementModifier { get; init; }
    public required decimal DefensiveFactor { get; init; }
    public required decimal DefensiveBattleRating { get; init; }

    public required int HeatSinkCapacity { get; init; }
    public required int MovementHeat { get; init; }
    public required decimal HeatEfficiency { get; init; }
    public required decimal TotalWeaponHeat { get; init; }
    public required IReadOnlyList<WeaponBattleValueBreakdown> Weapons { get; init; }
    public required decimal AmmoBattleValue { get; init; }
    public required decimal EquipmentBattleValue { get; init; }
    public required decimal TonnageBattleValue { get; init; }
    public required decimal WeaponBattleRating { get; init; }
    public required int BattleValueMovementPoints { get; init; }
    public required decimal SpeedFactor { get; init; }
    public required decimal OffensiveBattleRating { get; init; }
    public required decimal PilotSkillMultiplier { get; init; }
    public required int UnskilledBattleValue { get; init; }
    public required int Total { get; init; }
}
