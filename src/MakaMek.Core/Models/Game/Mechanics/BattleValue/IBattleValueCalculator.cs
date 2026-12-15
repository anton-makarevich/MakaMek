using Sanet.MakaMek.Core.Data.Game.Mechanics.BattleValue;
using Sanet.MakaMek.Core.Models.Units;

namespace Sanet.MakaMek.Core.Models.Game.Mechanics.BattleValue;

public interface IBattleValueCalculator
{
    BattleValueBreakdown CalculateBattleValue(IUnit unit);
    BattleValueBreakdown CalculateCurrentBattleValue(IUnit unit);
}
