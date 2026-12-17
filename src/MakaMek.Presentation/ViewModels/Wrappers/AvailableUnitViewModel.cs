using Sanet.MakaMek.Core.Data.Units;

namespace Sanet.MakaMek.Presentation.ViewModels.Wrappers;

/// <summary>
/// A short-lived presentation row combining an available unit with its calculated design BV.
/// </summary>
public sealed class AvailableUnitViewModel
{
    private readonly Lazy<int> _battleValue;

    public AvailableUnitViewModel(UnitData unitData, int battleValue) : this(unitData, () => battleValue)
    {
    }

    public AvailableUnitViewModel(UnitData unitData, Func<int> battleValueFactory)
    {
        UnitData = unitData;
        _battleValue = new Lazy<int>(battleValueFactory);
    }

    public UnitData UnitData { get; }
    public int BattleValue => _battleValue.Value;
    public string Chassis => UnitData.Chassis;
    public string Model => UnitData.Model;
    public int Mass => UnitData.Mass;
}
