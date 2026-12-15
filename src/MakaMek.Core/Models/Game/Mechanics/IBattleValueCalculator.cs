using Sanet.MakaMek.Core.Data.Game.Mechanics;
using Sanet.MakaMek.Core.Models.Units;

namespace Sanet.MakaMek.Core.Models.Game.Mechanics;

public interface IBattleValueCalculator
{
    BattleValueBreakdown CalculateBattleValue(IUnit unit);
    BattleValueBreakdown CalculateCurrentBattleValue(IUnit unit);
}
