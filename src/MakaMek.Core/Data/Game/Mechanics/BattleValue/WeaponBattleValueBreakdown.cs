namespace Sanet.MakaMek.Core.Data.Game.Mechanics.BattleValue;

public sealed record WeaponBattleValueBreakdown
{
    public required string Name { get; init; }
    public required decimal BaseBattleValue { get; init; }
    public required decimal ArcAdjustedBattleValue { get; init; }
    public required decimal Heat { get; init; }
    public required decimal HeatAdjustedBattleValue { get; init; }
    public required decimal FinalContribution { get; init; }
}
