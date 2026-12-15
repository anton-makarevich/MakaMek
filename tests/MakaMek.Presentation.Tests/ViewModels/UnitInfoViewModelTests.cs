using NSubstitute;
using Sanet.MakaMek.Core.Data.Game.Mechanics;
using Sanet.MakaMek.Core.Data.Units;
using Sanet.MakaMek.Core.Models.Game.Mechanics;
using Sanet.MakaMek.Core.Models.Game.Rules;
using Sanet.MakaMek.Core.Models.Units;
using Sanet.MakaMek.Core.Tests.Utils;
using Sanet.MakaMek.Core.Utils;
using Sanet.Localization;
using Sanet.MakaMek.Presentation.ViewModels;
using Shouldly;
using Sanet.MakaMek.Core.Data.Game.Mechanics.BattleValue;
using Sanet.MakaMek.Core.Models.Game.Mechanics.BattleValue;

namespace Sanet.MakaMek.Presentation.Tests.ViewModels;

public class UnitInfoViewModelTests
{
    private readonly IMechFactory _mechFactory = Substitute.For<IMechFactory>();
    private readonly IBattleValueCalculator _battleValueCalculator = Substitute.For<IBattleValueCalculator>();

    public UnitInfoViewModelTests()
    {
        _battleValueCalculator.CalculateBattleValue(Arg.Any<Unit>())
            .Returns(CreateBreakdown(1000));
    }

    [Fact]
    public void Constructor_SetsUnitFromFactory()
    {
        var unitData = MechFactoryTests.CreateDummyMechData();
        var unit = CreateRealUnit(unitData);
        _mechFactory.Create(unitData).Returns(unit);

        var sut = new UnitInfoViewModel(unitData, null, _mechFactory, _battleValueCalculator);

        sut.Unit.ShouldBe(unit);
        sut.HasPilot.ShouldBeFalse();
        sut.BattleValue.ShouldBe(1000);
    }

    [Fact]
    public void Constructor_UsesCalculatorForDesignBattleValue()
    {
        var unitData = MechFactoryTests.CreateDummyMechData();
        var unit = CreateRealUnit(unitData);
        _mechFactory.Create(unitData).Returns(unit);
        _battleValueCalculator.CalculateBattleValue(unit).Returns(CreateBreakdown(1335));

        var sut = new UnitInfoViewModel(unitData, null, _mechFactory, _battleValueCalculator);

        sut.BattleValue.ShouldBe(1335);
        _battleValueCalculator.Received(1).CalculateBattleValue(unit);
    }

    [Fact]
    public void Constructor_SetsHasPilotTrue_WhenPilotDataProvided()
    {
        var unitData = MechFactoryTests.CreateDummyMechData();
        var pilotData = new PilotData();
        var unit = CreateRealUnit(unitData);
        _mechFactory.Create(unitData).Returns(unit);

        var sut = new UnitInfoViewModel(unitData, pilotData, _mechFactory, _battleValueCalculator);

        sut.HasPilot.ShouldBeTrue();
    }

    [Fact]
    public void Constructor_AssignsPilotToUnit_WhenPilotDataProvided()
    {
        var unitData = MechFactoryTests.CreateDummyMechData();
        var pilotData = new PilotData();
        var unit = CreateRealUnit(unitData);
        _mechFactory.Create(unitData).Returns(unit);

        _ = new UnitInfoViewModel(unitData, pilotData, _mechFactory, _battleValueCalculator);

        unit.Pilot.ShouldNotBeNull();
    }

    [Fact]
    public async Task GetResultAsync_ReturnsTaskThatCompletes_WhenCloseCommandExecuted()
    {
        var unitData = MechFactoryTests.CreateDummyMechData();
        var unit = CreateRealUnit(unitData);
        _mechFactory.Create(unitData).Returns(unit);

        var sut = new UnitInfoViewModel(unitData, null, _mechFactory, _battleValueCalculator);

        var resultTask = sut.GetResultAsync();
        resultTask.IsCompleted.ShouldBeFalse();

        sut.CloseCommand.Execute(null);

        var result = await resultTask;
        result.ShouldBeNull();
    }

    [Fact]
    public void CanEdit_IsFalseByDefault()
    {
        var unitData = MechFactoryTests.CreateDummyMechData();
        var unit = CreateRealUnit(unitData);
        _mechFactory.Create(unitData).Returns(unit);

        var sut = new UnitInfoViewModel(unitData, null, _mechFactory, _battleValueCalculator);

        sut.CanEdit.ShouldBeFalse();
    }

    [Fact]
    public void CanEdit_IsTrue_WhenPassedTrue()
    {
        var unitData = MechFactoryTests.CreateDummyMechData();
        var unit = CreateRealUnit(unitData);
        _mechFactory.Create(unitData).Returns(unit);

        var sut = new UnitInfoViewModel(unitData, null, _mechFactory, _battleValueCalculator, canEdit: true);

        sut.CanEdit.ShouldBeTrue();
    }

    [Fact]
    public async Task SaveCommand_ResolvesResultWithEditedPilotData()
    {
        var unitData = MechFactoryTests.CreateDummyMechData();
        var unit = CreateRealUnit(unitData);
        _mechFactory.Create(unitData).Returns(unit);
        var pilotData = new PilotData
        {
            FirstName = "John",
            LastName = "Doe",
            Gunnery = 4,
            Piloting = 5
        };

        var sut = new UnitInfoViewModel(unitData, pilotData, _mechFactory, _battleValueCalculator, canEdit: true);

        var resultTask = sut.GetResultAsync();
        sut.Pilot!.EditableFirstName = "Jane";
        sut.Pilot!.EditableLastName = "Smith";
        sut.SaveCommand.Execute(null);

        var result = await resultTask;
        result.ShouldNotBeNull();
        result.PilotData!.Value.FirstName.ShouldBe("Jane");
        result.PilotData!.Value.LastName.ShouldBe("Smith");
    }

    [Fact]
    public async Task SaveCommand_ResolvesResultWithEditedUnitName()
    {
        var unitData = MechFactoryTests.CreateDummyMechData() with { Name = "Original" };
        var unit = CreateRealUnit(unitData);
        _mechFactory.Create(unitData).Returns(unit);

        var sut = new UnitInfoViewModel(unitData, null, _mechFactory, _battleValueCalculator, canEdit: true);

        var resultTask = sut.GetResultAsync();
        sut.EditableName = "Renamed";
        sut.SaveCommand.Execute(null);

        var result = await resultTask;
        result.ShouldNotBeNull();
        result.UnitData.Name.ShouldBe("Renamed");
    }

    [Fact]
    public async Task SaveCommand_PreservesOriginalName_WhenEditableNameUnchanged()
    {
        var unitData = MechFactoryTests.CreateDummyMechData() with { Name = "Original" };
        var unit = CreateRealUnit(unitData);
        _mechFactory.Create(unitData).Returns(unit);

        var sut = new UnitInfoViewModel(unitData, null, _mechFactory, _battleValueCalculator, canEdit: true);

        var resultTask = sut.GetResultAsync();
        sut.SaveCommand.Execute(null);

        var result = await resultTask;
        result.ShouldNotBeNull();
        result.UnitData.Name.ShouldBe("Original");
    }

    [Fact]
    public async Task SaveCommand_IgnoresEditableName_WhenCannotEdit()
    {
        var unitData = MechFactoryTests.CreateDummyMechData() with { Name = "Original" };
        var unit = CreateRealUnit(unitData);
        _mechFactory.Create(unitData).Returns(unit);

        var sut = new UnitInfoViewModel(unitData, null, _mechFactory, _battleValueCalculator, canEdit: false);

        var resultTask = sut.GetResultAsync();
        sut.EditableName = "Should Not Stick";
        sut.SaveCommand.Execute(null);

        var result = await resultTask;
        result.ShouldNotBeNull();
        result.UnitData.Name.ShouldBe("Original");
    }

    [Fact]
    public async Task SaveCommand_ReturnsNullPilotData_WhenCannotEditAndPilotExists()
    {
        var unitData = MechFactoryTests.CreateDummyMechData();
        var pilotData = new PilotData
        {
            FirstName = "John",
            LastName = "Doe",
            Gunnery = 4,
            Piloting = 5
        };
        var unit = CreateRealUnit(unitData);
        _mechFactory.Create(unitData).Returns(unit);

        var sut = new UnitInfoViewModel(unitData, pilotData, _mechFactory, _battleValueCalculator, canEdit: false);

        var resultTask = sut.GetResultAsync();
        sut.SaveCommand.Execute(null);

        var result = await resultTask;
        result.ShouldNotBeNull();
        result.PilotData.ShouldBeNull();
    }

    [Fact]
    public void EditableName_InitializedFromDisplayName()
    {
        var unitData = MechFactoryTests.CreateDummyMechData() with { Name = "My Mech" };
        var unit = CreateRealUnit(unitData);
        _mechFactory.Create(unitData).Returns(unit);

        var sut = new UnitInfoViewModel(unitData, null, _mechFactory, _battleValueCalculator, canEdit: true);

        sut.EditableName.ShouldBe("My Mech");
    }

    [Fact]
    public void EditableName_FallsBackToChassisModel_WhenNameIsNull()
    {
        var unitData = MechFactoryTests.CreateDummyMechData() with { Name = null! };
        var unit = CreateRealUnit(unitData);
        _mechFactory.Create(unitData).Returns(unit);

        var sut = new UnitInfoViewModel(unitData, null, _mechFactory, _battleValueCalculator);

        sut.EditableName.ShouldBe("Locust LCT-1V");
    }

    [Fact]
    public async Task CloseCommand_ResolvesWithNull()
    {
        var unitData = MechFactoryTests.CreateDummyMechData();
        var unit = CreateRealUnit(unitData);
        _mechFactory.Create(unitData).Returns(unit);

        var sut = new UnitInfoViewModel(unitData, null, _mechFactory, _battleValueCalculator, canEdit: true);

        var resultTask = sut.GetResultAsync();
        sut.CloseCommand.Execute(null);

        var result = await resultTask;
        result.ShouldBeNull();
    }

    private static BattleValueBreakdown CreateBreakdown(int total) => new()
    {
        ArmorPoints = 0,
        StructurePoints = 0,
        ArmorBattleValue = 0,
        StructureBattleValue = 0,
        GyroBattleValue = 0,
        DefensiveEquipmentBattleValue = 0,
        ExplosiveAmmoPenalty = 0,
        DefensiveSubtotal = 0,
        TargetMovementModifier = 0,
        DefensiveFactor = 1,
        DefensiveBattleRating = 0,
        HeatSinkCapacity = 0,
        MovementHeat = 0,
        HeatEfficiency = 0,
        TotalWeaponHeat = 0,
        Weapons = [],
        AmmoBattleValue = 0,
        EquipmentBattleValue = 0,
        TonnageBattleValue = 0,
        WeaponBattleRating = 0,
        BattleValueMovementPoints = 0,
        SpeedFactor = 1,
        OffensiveBattleRating = 0,
        PilotSkillMultiplier = 1,
        UnskilledBattleValue = total,
        Total = total
    };

    private static Unit CreateRealUnit(UnitData unitData)
    {
        var factory = new MechFactory(
            new TotalWarfareRulesProvider(),
            new ClassicBattletechComponentProvider(),
            Substitute.For<ILocalizationService>());
        return factory.Create(unitData);
    }
}
