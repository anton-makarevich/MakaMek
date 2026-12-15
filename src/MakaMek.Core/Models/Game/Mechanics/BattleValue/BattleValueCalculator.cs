using Sanet.MakaMek.Core.Data.Game.Mechanics.BattleValue;
using Sanet.MakaMek.Core.Models.Units;

namespace Sanet.MakaMek.Core.Models.Game.Mechanics.BattleValue;

public sealed class BattleValueCalculator : IBattleValueCalculator
{
    private readonly IReadOnlyList<IUnitBattleValueCalculator> _calculators;

    public BattleValueCalculator(IEnumerable<IUnitBattleValueCalculator> calculators)
    {
        ArgumentNullException.ThrowIfNull(calculators);
        _calculators = calculators.ToList();
    }

    public BattleValueBreakdown CalculateBattleValue(IUnit unit)
    {
        return ResolveCalculator(unit).CalculateBattleValue(unit);
    }

    public BattleValueBreakdown CalculateCurrentBattleValue(IUnit unit)
    {
        return ResolveCalculator(unit).CalculateCurrentBattleValue(unit);
    }

    private IUnitBattleValueCalculator ResolveCalculator(IUnit unit)
    {
        ArgumentNullException.ThrowIfNull(unit);
        var matching = _calculators.Where(calculator => calculator.CanCalculate(unit)).ToList();
        return matching.Count switch
        {
            0 => throw new NotSupportedException(
                $"Battle value calculation is not supported for unit type {unit.GetType().Name}."),
            1 => matching[0],
            _ => throw new InvalidOperationException(
                $"Multiple battle value calculators support unit type {unit.GetType().Name}.")
        };
    }
}
