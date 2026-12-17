using Sanet.MakaMek.Core.Data.Units;
using Sanet.MakaMek.Core.Tests.Utils;
using Sanet.MakaMek.Presentation.ViewModels.Wrappers;
using Shouldly;

namespace Sanet.MakaMek.Presentation.Tests.ViewModels.Wrappers;

public class AvailableUnitViewModelTests
{
    [Fact]
    public void Constructor_WithFixedBattleValue_ExposesUnitAndItsDesignBattleValue()
    {
        var unitData = MechFactoryTests.CreateDummyMechData();

        var sut = new AvailableUnitViewModel(unitData, 750);

        sut.UnitData.ShouldBe(unitData);
        sut.BattleValue.ShouldBe(750);
        sut.Chassis.ShouldBe(unitData.Chassis);
        sut.Model.ShouldBe(unitData.Model);
        sut.Mass.ShouldBe(unitData.Mass);
    }
}
