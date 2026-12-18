using Sanet.MakaMek.Core.Data.Units;

namespace Sanet.MakaMek.Presentation.ViewModels.Wrappers;

/// <summary>
/// A short-lived presentation row combining an available unit with its calculated design BV.
/// </summary>
public sealed class AvailableUnitViewModel(UnitData unitData, int battleValue)
{
    public UnitData UnitData { get; } = unitData;
    public int BattleValue { get; } = battleValue;
    public string Chassis => UnitData.Chassis;
    public string Model => UnitData.Model;
    public int Mass => UnitData.Mass;
}
