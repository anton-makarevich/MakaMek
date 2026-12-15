using Sanet.MakaMek.Core.Models.Units;

namespace Sanet.MakaMek.Core.Models.Game.Mechanics.BattleValue;

public interface IUnitBattleValueCalculator : IBattleValueCalculator
{
    bool CanCalculate(IUnit unit);
}
