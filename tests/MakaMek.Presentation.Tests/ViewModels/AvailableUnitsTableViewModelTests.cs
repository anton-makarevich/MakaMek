using AsyncAwaitBestPractices.MVVM;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using Sanet.MakaMek.Core.Data.Game.Mechanics.BattleValue;
using Sanet.MakaMek.Core.Data.Units;
using Sanet.MakaMek.Core.Models.Game.Mechanics;
using Sanet.MakaMek.Core.Models.Game.Rules;
using Sanet.MakaMek.Core.Tests.Utils;
using Sanet.MakaMek.Core.Utils;
using Sanet.Localization;
using Sanet.MakaMek.Presentation.ViewModels;
using Sanet.MakaMek.Presentation.ViewModels.Wrappers;
using Sanet.MVVM.Core.Services;
using Shouldly;
using Sanet.MakaMek.Core.Models.Game.Mechanics.BattleValue;

namespace Sanet.MakaMek.Presentation.Tests.ViewModels;

public class AvailableUnitsTableViewModelTests
{
    private readonly IMechFactory _mechFactory = Substitute.For<IMechFactory>();
    private readonly IBattleValueCalculator _battleValueCalculator =
        new MechBattleValueCalculator(new TotalWarfareRulesProvider());

    public AvailableUnitsTableViewModelTests()
    {
        var realMechFactory = new MechFactory(
            new TotalWarfareRulesProvider(),
            new ClassicBattletechComponentProvider(),
            Substitute.For<ILocalizationService>());
        _mechFactory.Create(Arg.Any<UnitData>()).Returns(ci => realMechFactory.Create(ci.Arg<UnitData>()));
    }

    [Fact]
    public void Constructor_ShouldInitializeWithAllUnitsSortedByName_WhenShowAllClassesIsTrue()
    {
        // Arrange
        var units = CreateTestUnits();

        // Act
        var sut = new AvailableUnitsTableViewModel(units, _mechFactory, _battleValueCalculator);

        // Assert
        sut.WeightClassFilters.ShouldBe([
            "All",
            "Light",
            "Medium",
            "Heavy",
            "Assault"
        ]);
        sut.SelectedWeightClassFilterString.ShouldBe("All");
        // Units should be sorted by name (Chassis then Model) ascending by default
        sut.FilteredAvailableUnits.Select(u => u.Chassis).ShouldBe([
            "Atlas",
            "Centurion",
            "Commando",
            "Locust",
            "Warhammer"
        ]);
        sut.CanAddUnit.ShouldBeFalse(); // No unit selected initially
    }

    [Theory]
    [InlineData(WeightClass.Light, new[] { "Commando COM-2D", "Locust LCT-1V" })] // Sorted by name
    [InlineData(WeightClass.Medium, new[] { "Centurion CN9-A" })]
    [InlineData(WeightClass.Heavy, new[] { "Warhammer WHM-6R" })]
    [InlineData(WeightClass.Assault, new[] { "Atlas AS7-D" })]
    public void FilteredAvailableUnits_ShouldReturnCorrectUnits_ForWeightClassFilter(
        WeightClass weightClass,
        string[] expectedUnitNames)
    {
        // Arrange
        var units = CreateTestUnits();
        var sut = new AvailableUnitsTableViewModel(units, _mechFactory, _battleValueCalculator)
        {
            // Act
            SelectedWeightClassFilterString = weightClass.ToString()
        };

        var result = sut.FilteredAvailableUnits.ToList();

        // Assert
        result.Count.ShouldBe(expectedUnitNames.Length);
        result.Select(u => $"{u.Chassis} {u.Model}").ShouldBe(expectedUnitNames);
    }

    [Fact]
    public void SelectedWeightClassFilterString_ShouldSetShowAllClassesToTrue_WhenSetToAll()
    {
        // Arrange
        var units = CreateTestUnits();
        var sut = new AvailableUnitsTableViewModel(units, _mechFactory, _battleValueCalculator)
        {
            SelectedWeightClassFilterString = nameof(WeightClass.Light)
        };

        // Act
        sut.SelectedWeightClassFilterString = "All";

        // Assert
        sut.SelectedWeightClassFilterString.ShouldBe("All");
        // All units should be returned, sorted by name
        sut.FilteredAvailableUnits.Select(u => u.Chassis).ShouldBe([
            "Atlas",
            "Centurion",
            "Commando",
            "Locust",
            "Warhammer"
        ]);
    }

    [Fact]
    public void SelectedWeightClassFilterString_ShouldNotifyPropertyChanged_WhenChanged()
    {
        // Arrange
        var units = CreateTestUnits();
        var sut = new AvailableUnitsTableViewModel(units, _mechFactory, _battleValueCalculator);

        var propertyChanged = false;
        var filteredUnitsChanged = false;
        sut.PropertyChanged += (_, args) => {
            if (args.PropertyName == nameof(AvailableUnitsTableViewModel.SelectedWeightClassFilterString))
                propertyChanged = true;
            if (args.PropertyName == nameof(AvailableUnitsTableViewModel.FilteredAvailableUnits))
                filteredUnitsChanged = true;
        };

        // Act
        sut.SelectedWeightClassFilterString = "Light";

        // Assert
        propertyChanged.ShouldBeTrue();
        filteredUnitsChanged.ShouldBeTrue();
    }

    [Fact]
    public void SelectedUnit_ShouldUpdateCanAddUnit_WhenSet()
    {
        // Arrange
        var units = CreateTestUnits();
        var sut = new AvailableUnitsTableViewModel(units, _mechFactory, _battleValueCalculator);
        var unit = units.First();
        sut.CanAddUnit.ShouldBeFalse();

        // Act
        sut.SelectedUnit = unit;

        // Assert
        sut.SelectedUnit.ShouldBe(unit);
        sut.CanAddUnit.ShouldBeTrue();
    }

    [Fact]
    public void SelectedAvailableUnit_ShouldReflectTheChosenRowAndAllowAdding()
    {
        var units = CreateTestUnits();
        var sut = new AvailableUnitsTableViewModel(units, _mechFactory, _battleValueCalculator);
        var row = sut.FilteredAvailableUnits.First(u => u.Chassis == "Centurion");

        sut.SelectedAvailableUnit = row;

        sut.SelectedAvailableUnit.ShouldBeSameAs(row);
        sut.SelectedUnit.ShouldBe(row.UnitData);
        sut.CanAddUnit.ShouldBeTrue();
    }

    [Fact]
    public void SelectedUnit_ShouldUpdateCanAddUnitToFalse_WhenSetToNull()
    {
        // Arrange
        var units = CreateTestUnits();
        var sut = new AvailableUnitsTableViewModel(units, _mechFactory, _battleValueCalculator);
        var unit = units.First();
        sut.SelectedUnit = unit; // First set to a unit
        sut.CanAddUnit.ShouldBeTrue();

        // Act
        sut.SelectedUnit = null;

        // Assert
        sut.SelectedUnit.ShouldBeNull();
        sut.CanAddUnit.ShouldBeFalse();
    }

    [Fact]
    public void SelectedUnit_ShouldNotifyPropertyChanged_WhenChanged()
    {
        // Arrange
        var units = CreateTestUnits();
        var sut = new AvailableUnitsTableViewModel(units, _mechFactory, _battleValueCalculator);
        var unit = units.First();

        var selectedUnitChanged = false;
        var canAddUnitChanged = false;
        sut.PropertyChanged += (_, args) => {
            if (args.PropertyName == nameof(AvailableUnitsTableViewModel.SelectedUnit))
                selectedUnitChanged = true;
            if (args.PropertyName == nameof(AvailableUnitsTableViewModel.CanAddUnit))
                canAddUnitChanged = true;
        };

        // Act
        sut.SelectedUnit = unit;

        // Assert
        selectedUnitChanged.ShouldBeTrue();
        canAddUnitChanged.ShouldBeTrue();
    }

    [Fact]
    public void CanAddUnit_ShouldBeFalse_WhenNoUnitSelected()
    {
        // Arrange
        var units = CreateTestUnits();
        var sut = new AvailableUnitsTableViewModel(units, _mechFactory, _battleValueCalculator);

        // Act & Assert
        sut.CanAddUnit.ShouldBeFalse();
    }

    [Fact]
    public void FilteredAvailableUnits_ShouldReturnEmpty_WhenNoUnitsMatchFilter()
    {
        // Arrange
        var unit = MechFactoryTests.CreateDummyMechData() with { Mass = 20 }; // Light class unit
        var units = new List<UnitData> { unit };
        var sut = new AvailableUnitsTableViewModel(units, _mechFactory, _battleValueCalculator)
        {
            // Act - Set filter to Heavy class, but unit is Light class
            SelectedWeightClassFilterString = nameof(WeightClass.Heavy)
        };

        var result = sut.FilteredAvailableUnits.ToList();

        // Assert
        result.Count.ShouldBe(0);
    }

    [Fact]
    public void SelectedWeightClassFilterString_ShouldIgnoreInvalidValues()
    {
        // Arrange
        var units = CreateTestUnits();
        var sut = new AvailableUnitsTableViewModel(units, _mechFactory, _battleValueCalculator)
        {
            // Act
            SelectedWeightClassFilterString = "InvalidClass"
        };

        // Assert
        sut.SelectedWeightClassFilterString.ShouldBe("All"); // Should remain as All
    }

    [Fact]
    public async Task SortByNameCommand_WhenExecutedOnce_ShouldToggleToDescending()
    {
        // Arrange
        var units = CreateTestUnits();
        var sut = new AvailableUnitsTableViewModel(units, _mechFactory, _battleValueCalculator);

        // Act - First click toggles to descending
        await (sut.SortByNameCommand as IAsyncCommand)!.ExecuteAsync();
        var result = sut.FilteredAvailableUnits.ToList();

        // Assert
        sut.NameSortIndicator.ShouldBe("↑"); // Up arrow for descending
        sut.TonnageSortIndicator.ShouldBe(string.Empty);

        // Verify units are sorted by name descending
        result.Select(u => $"{u.Chassis} {u.Model}").ShouldBe([
            "Warhammer WHM-6R",
            "Locust LCT-1V",
            "Commando COM-2D",
            "Centurion CN9-A",
            "Atlas AS7-D"
        ]);
    }

    [Fact]
    public async Task SortByNameCommand_WhenExecutedTwice_ShouldToggleBackToAscending()
    {
        // Arrange
        var units = CreateTestUnits();
        var sut = new AvailableUnitsTableViewModel(units, _mechFactory, _battleValueCalculator);

        // Act - First click to descending, second click back to ascending
        await (sut.SortByNameCommand as IAsyncCommand)!.ExecuteAsync();
        await (sut.SortByNameCommand as IAsyncCommand)!.ExecuteAsync();
        var result = sut.FilteredAvailableUnits.ToList();

        // Assert
        sut.NameSortIndicator.ShouldBe("↓"); // Down arrow for ascending
        sut.TonnageSortIndicator.ShouldBe(string.Empty);

        // Verify units are sorted by name ascending
        result.Select(u => $"{u.Chassis} {u.Model}").ShouldBe([
            "Atlas AS7-D",
            "Centurion CN9-A",
            "Commando COM-2D",
            "Locust LCT-1V",
            "Warhammer WHM-6R"
        ]);
    }

    [Fact]
    public async Task SortByTonnageCommand_WhenExecuted_ShouldSortByTonnageAscending()
    {
        // Arrange
        var units = CreateTestUnits();
        var sut = new AvailableUnitsTableViewModel(units, _mechFactory, _battleValueCalculator);

        // Act
        await (sut.SortByTonnageCommand as IAsyncCommand)!.ExecuteAsync();
        var result = sut.FilteredAvailableUnits.ToList();

        // Assert
        sut.NameSortIndicator.ShouldBe(string.Empty); // No indicator for Name
        sut.TonnageSortIndicator.ShouldBe("↓"); // Down arrow for ascending

        // Verify units are sorted by tonnage ascending (then by name as secondary sort)
        result.Select(u => $"{u.Chassis} {u.Model} ({u.Mass})").ShouldBe([
            "Locust LCT-1V (20)",
            "Commando COM-2D (25)",
            "Centurion CN9-A (50)",
            "Warhammer WHM-6R (70)",
            "Atlas AS7-D (100)"
        ]);
    }

    [Fact]
    public async Task SortByTonnageCommand_WhenExecutedTwice_ShouldToggleToDescending()
    {
        // Arrange
        var units = CreateTestUnits();
        var sut = new AvailableUnitsTableViewModel(units, _mechFactory, _battleValueCalculator);

        // Act - First click to ascending, second click to descending
        await (sut.SortByTonnageCommand as IAsyncCommand)!.ExecuteAsync();
        await (sut.SortByTonnageCommand as IAsyncCommand)!.ExecuteAsync();
        var result = sut.FilteredAvailableUnits.ToList();

        // Assert
        sut.NameSortIndicator.ShouldBe(string.Empty);
        sut.TonnageSortIndicator.ShouldBe("↑"); // Up arrow for descending

        // Verify units are sorted by tonnage descending
        result.Select(u => $"{u.Chassis} {u.Model} ({u.Mass})").ShouldBe([
            "Atlas AS7-D (100)",
            "Warhammer WHM-6R (70)",
            "Centurion CN9-A (50)",
            "Commando COM-2D (25)",
            "Locust LCT-1V (20)"
        ]);
    }

    [Fact]
    public async Task SortByTonnageCommand_ThenSortByName_ShouldSwitchSortColumn()
    {
        // Arrange
        var units = CreateTestUnits();
        var sut = new AvailableUnitsTableViewModel(units, _mechFactory, _battleValueCalculator);

        // Act - Sort by tonnage, then switch to name
        await (sut.SortByTonnageCommand as IAsyncCommand)!.ExecuteAsync();
        await (sut.SortByNameCommand as IAsyncCommand)!.ExecuteAsync();
        var result = sut.FilteredAvailableUnits.ToList();

        // Assert
        sut.NameSortIndicator.ShouldBe("↓"); // Name column now active with ascending
        sut.TonnageSortIndicator.ShouldBe(string.Empty); // Tonnage indicator removed

        // Verify units are sorted by name ascending
        result.Select(u => $"{u.Chassis} {u.Model}").ShouldBe([
            "Atlas AS7-D",
            "Centurion CN9-A",
            "Commando COM-2D",
            "Locust LCT-1V",
            "Warhammer WHM-6R"
        ]);
    }

    [Fact]
    public async Task FilteredAvailableUnits_ShouldMaintainSorting_WhenFilterChanges()
    {
        // Arrange
        var units = CreateTestUnits();
        var sut = new AvailableUnitsTableViewModel(units, _mechFactory, _battleValueCalculator);

        // Act - Sort by tonnage descending, then apply filter
        await (sut.SortByTonnageCommand as IAsyncCommand)!.ExecuteAsync();
        await (sut.SortByTonnageCommand as IAsyncCommand)!.ExecuteAsync(); // Toggle to descending
        sut.SelectedWeightClassFilterString = "Light";
        var result = sut.FilteredAvailableUnits.ToList();

        // Assert
        sut.TonnageSortIndicator.ShouldBe("↑"); // Still descending

        // Verify filtered units are still sorted by tonnage descending
        result.Select(u => $"{u.Chassis} {u.Model} ({u.Mass})").ShouldBe([
            "Commando COM-2D (25)",
            "Locust LCT-1V (20)"
        ]);
    }

    [Fact]
    public void SortByName_WithUnitsHavingSameChassis_ShouldSortByModel()
    {
        // Arrange
        var units = new List<UnitData>
        {
            MechFactoryTests.CreateDummyMechData() with
            {
                Chassis = "Atlas",
                Model = "AS7-K",
                Mass = 100
            },
            MechFactoryTests.CreateDummyMechData() with
            {
                Chassis = "Atlas",
                Model = "AS7-D",
                Mass = 100
            },
            MechFactoryTests.CreateDummyMechData() with
            {
                Chassis = "Atlas",
                Model = "AS7-S",
                Mass = 100
            }
        };
        var sut = new AvailableUnitsTableViewModel(units, _mechFactory, _battleValueCalculator);

        // Act - Default is ascending by name
        var result = sut.FilteredAvailableUnits.ToList();

        // Assert
        result.Select(u => u.Model).ShouldBe(["AS7-D", "AS7-K", "AS7-S"]);
    }

    [Fact]
    public async Task SortByTonnage_WithUnitsHavingSameMass_ShouldSortByNameAsSecondary()
    {
        // Arrange
        var units = new List<UnitData>
        {
            MechFactoryTests.CreateDummyMechData() with
            {
                Chassis = "Warhammer",
                Model = "WHM-6R",
                Mass = 70
            },
            MechFactoryTests.CreateDummyMechData() with
            {
                Chassis = "Archer",
                Model = "ARC-2R",
                Mass = 70
            },
            MechFactoryTests.CreateDummyMechData() with
            {
                Chassis = "Marauder",
                Model = "MAD-3R",
                Mass = 70
            }
        };
        var sut = new AvailableUnitsTableViewModel(units, _mechFactory, _battleValueCalculator);

        // Act - Sort by tonnage
        await (sut.SortByTonnageCommand as IAsyncCommand)!.ExecuteAsync();
        var result = sut.FilteredAvailableUnits.ToList();

        // Assert
        // All have same mass, so should be sorted by Chassis
        result.Select(u => u.Chassis).ShouldBe(["Archer", "Marauder", "Warhammer"]);
    }

    [Fact]
    public async Task SortByNameCommand_ShouldNotifyPropertyChanged()
    {
        // Arrange
        var units = CreateTestUnits();
        var sut = new AvailableUnitsTableViewModel(units, _mechFactory, _battleValueCalculator);

        var filteredUnitsChanged = false;
        var nameSortIndicatorChanged = false;
        var tonnageSortIndicatorChanged = false;

        sut.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName == nameof(AvailableUnitsTableViewModel.FilteredAvailableUnits))
                filteredUnitsChanged = true;
            if (args.PropertyName == nameof(AvailableUnitsTableViewModel.NameSortIndicator))
                nameSortIndicatorChanged = true;
            if (args.PropertyName == nameof(AvailableUnitsTableViewModel.TonnageSortIndicator))
                tonnageSortIndicatorChanged = true;
        };

        // Act
        await (sut.SortByNameCommand as IAsyncCommand)!.ExecuteAsync();

        // Assert
        filteredUnitsChanged.ShouldBeTrue();
        nameSortIndicatorChanged.ShouldBeTrue();
        tonnageSortIndicatorChanged.ShouldBeTrue();
    }
    
    [Fact]
    public async Task AddUnitCommand_ShouldCompleteTaskWithSelectedUnit()
    {
        // Arrange
        var units = CreateTestUnits();
        var sut = new AvailableUnitsTableViewModel(units, _mechFactory, _battleValueCalculator);
        var unit = units.First();
        sut.SelectedUnit = unit;

        // Act
        var resultTask = sut.GetResultAsync();
        await (sut.AddUnitCommand as IAsyncCommand)!.ExecuteAsync();

        // Assert
        var result = await resultTask;
        result.SelectedUnit.ShouldBe(unit);
    }

    [Fact]
    public async Task CancelCommand_ShouldCompleteTaskWithNullResult()
    {
        // Arrange
        var units = CreateTestUnits();
        var sut = new AvailableUnitsTableViewModel(units, _mechFactory, _battleValueCalculator);

        // Act
        var resultTask = sut.GetResultAsync();
        await (sut.CancelCommand as IAsyncCommand)!.ExecuteAsync();

        // Assert
        var result = await resultTask;
        result.SelectedUnit.ShouldBeNull();
    }
    
    [Fact]
    public void CanShowUnitInfo_ShouldBeFalse_WhenNoUnitSelected()
    {
        var units = CreateTestUnits();
        var sut = new AvailableUnitsTableViewModel(units, _mechFactory, _battleValueCalculator);

        sut.CanShowUnitInfo.ShouldBeFalse();
    }

    [Fact]
    public void CanShowUnitInfo_ShouldBeTrue_WhenUnitIsSelected()
    {
        var units = CreateTestUnits();
        var sut = new AvailableUnitsTableViewModel(units, _mechFactory, _battleValueCalculator);
        var unit = units.First();

        sut.SelectedUnit = unit;

        sut.CanShowUnitInfo.ShouldBeTrue();
    }

    [Fact]
    public void CanShowUnitInfo_ShouldUpdateToFalse_WhenSelectionCleared()
    {
        var units = CreateTestUnits();
        var sut = new AvailableUnitsTableViewModel(units, _mechFactory, _battleValueCalculator);
        sut.SelectedUnit = units.First();
        sut.CanShowUnitInfo.ShouldBeTrue();

        sut.SelectedUnit = null;

        sut.CanShowUnitInfo.ShouldBeFalse();
    }

    [Fact]
    public void CanShowUnitInfo_ShouldNotifyPropertyChanged_WhenUnitSelected()
    {
        var units = CreateTestUnits();
        var sut = new AvailableUnitsTableViewModel(units, _mechFactory, _battleValueCalculator);
        var unit = units.First();

        var canShowUnitInfoChanged = false;
        sut.PropertyChanged += (_, args) => {
            if (args.PropertyName == nameof(AvailableUnitsTableViewModel.CanShowUnitInfo))
                canShowUnitInfoChanged = true;
        };

        sut.SelectedUnit = unit;

        canShowUnitInfoChanged.ShouldBeTrue();
    }

    [Fact]
    public async Task ShowUnitInfoCommand_ShouldNavigateToUnitInfoView_WhenUnitIsSelected()
    {
        var units = CreateTestUnits();
        var sut = new AvailableUnitsTableViewModel(units, _mechFactory, _battleValueCalculator);
        var unit = units.First();
        sut.SelectedUnit = unit;

        var navigationService = Substitute.For<INavigationService>();
        sut.SetNavigationService(navigationService);
        var realMechFactory = new MechFactory(
            new TotalWarfareRulesProvider(),
            new ClassicBattletechComponentProvider(),
            Substitute.For<ILocalizationService>());
        var realUnit = realMechFactory.Create(unit);
        _mechFactory.Create(Arg.Any<UnitData>()).Returns(realUnit);

        await (sut.ShowUnitInfoCommand as IAsyncCommand)!.ExecuteAsync();

        await navigationService.Received(1).ShowViewModelForResultAsync<UnitInfoViewModel, PilotEditResult?>(Arg.Any<UnitInfoViewModel>());
    }

    [Fact]
    public async Task ShowUnitInfoCommand_ShouldNotNavigate_WhenNoUnitSelected()
    {
        var units = CreateTestUnits();
        var sut = new AvailableUnitsTableViewModel(units, _mechFactory, _battleValueCalculator);

        var navigationService = Substitute.For<INavigationService>();
        sut.SetNavigationService(navigationService);

        await (sut.ShowUnitInfoCommand as IAsyncCommand)!.ExecuteAsync();

        await navigationService.DidNotReceive().ShowViewModelForResultAsync<UnitInfoViewModel, PilotEditResult?>(Arg.Any<UnitInfoViewModel>());
    }

    [Fact]
    public void FilteredAvailableUnits_ShowsBattleValueAndIncludesExactFitExcludesOneOverBudget()
    {
        var units = CreateTestUnits();
        var factory = CreateRealMechFactory();
        var calculator = Substitute.For<IBattleValueCalculator>();
        var valueQueue = new Queue<int>([450, 500, 501]);
        calculator.CalculateBattleValue(Arg.Any<Sanet.MakaMek.Core.Models.Units.IUnit>())
            .Returns(_ => Breakdown(valueQueue.Dequeue()));

        var sut = new AvailableUnitsTableViewModel(units.Take(3).ToList(), factory, calculator, remainingBattleValue: 500);

        var filtered = sut.FilteredAvailableUnits.ToList();
        filtered.Select(row => row.Chassis).ShouldBe(["Commando", "Locust"]);
        filtered.Select(row => row.BattleValue).ShouldBe([500, 450]);
        sut.RemainingBattleValue.ShouldBe(500);
        sut.HasBattleValueBudget.ShouldBeTrue();
    }

    [Fact]
    public async Task SortByBattleValueCommand_ShouldToggleAscendingAndDescending()
    {
        var units = CreateTestUnits();
        var factory = CreateRealMechFactory();
        var calculator = Substitute.For<IBattleValueCalculator>();
        var valueQueue = new Queue<int>([300, 100, 500]);
        calculator.CalculateBattleValue(Arg.Any<Sanet.MakaMek.Core.Models.Units.IUnit>())
            .Returns(_ => Breakdown(valueQueue.Dequeue()));
        var sut = new AvailableUnitsTableViewModel(units.Take(3).ToList(), factory, calculator);

        await (sut.SortByBattleValueCommand as IAsyncCommand)!.ExecuteAsync();

        sut.BattleValueSortIndicator.ShouldBe("↓");
        sut.NameSortIndicator.ShouldBe(string.Empty);
        sut.TonnageSortIndicator.ShouldBe(string.Empty);
        sut.FilteredAvailableUnits.Select(u => u.BattleValue).ShouldBe([100, 300, 500]);
        sut.FilteredAvailableUnits.Select(u => u.Chassis).ShouldBe(["Commando", "Locust", "Centurion"]);

        await (sut.SortByBattleValueCommand as IAsyncCommand)!.ExecuteAsync();

        sut.BattleValueSortIndicator.ShouldBe("↑");
        sut.FilteredAvailableUnits.Select(u => u.BattleValue).ShouldBe([500, 300, 100]);
        sut.FilteredAvailableUnits.Select(u => u.Chassis).ShouldBe(["Centurion", "Locust", "Commando"]);
    }

    [Fact]
    public async Task SortByBattleValue_WithEqualValues_ShouldSortByNameAsSecondary()
    {
        var units = CreateTestUnits();
        var factory = CreateRealMechFactory();
        var calculator = Substitute.For<IBattleValueCalculator>();
        var valueQueue = new Queue<int>([200, 200, 100]);
        calculator.CalculateBattleValue(Arg.Any<Sanet.MakaMek.Core.Models.Units.IUnit>())
            .Returns(_ => Breakdown(valueQueue.Dequeue()));
        var sut = new AvailableUnitsTableViewModel(units.Take(3).ToList(), factory, calculator);

        await (sut.SortByBattleValueCommand as IAsyncCommand)!.ExecuteAsync();

        sut.FilteredAvailableUnits.Select(u => u.Chassis).ShouldBe(["Centurion", "Commando", "Locust"]);
    }

    [Fact]
    public void FilteredAvailableUnits_WithUnlimitedBudget_ShowsAllUnits()
    {
        var units = CreateTestUnits();
        var sut = new AvailableUnitsTableViewModel(units, _mechFactory, _battleValueCalculator);

        sut.FilteredAvailableUnits.Count().ShouldBe(units.Count);
        sut.HasBattleValueBudget.ShouldBeFalse();
        sut.RemainingBattleValue.ShouldBeNull();
    }

    [Fact]
    public void FilteredAvailableUnits_CombinesWeightClassAndBudgetPredicates()
    {
        var units = CreateTestUnits();
        var factory = CreateRealMechFactory();
        var calculator = Substitute.For<IBattleValueCalculator>();
        var valueQueue = new Queue<int>([200, 400, 900, 300, 500]);
        calculator.CalculateBattleValue(Arg.Any<Sanet.MakaMek.Core.Models.Units.IUnit>())
            .Returns(_ => Breakdown(valueQueue.Dequeue()));

        var sut = new AvailableUnitsTableViewModel(units, factory, calculator, remainingBattleValue: 350)
        {
            SelectedWeightClassFilterString = nameof(WeightClass.Light)
        };

        var filtered = sut.FilteredAvailableUnits.ToList();
        filtered.Select(row => row.Chassis).ShouldBe(["Locust"]);
        filtered[0].BattleValue.ShouldBe(200);
    }

    private static MechFactory CreateRealMechFactory() =>
        new(
            new TotalWarfareRulesProvider(),
            new ClassicBattletechComponentProvider(),
            Substitute.For<Sanet.Localization.ILocalizationService>());

    [Fact]
    public void Constructor_DoesNotCalculateBattleValuesUntilRowsAreUsed()
    {
        var units = CreateTestUnits();
        var factory = CreateRealMechFactory();
        var calculator = Substitute.For<IBattleValueCalculator>();

        var sut = new AvailableUnitsTableViewModel(units, factory, calculator);

        sut.FilteredAvailableUnits.Count().ShouldBe(units.Count);
        calculator.DidNotReceive().CalculateBattleValue(Arg.Any<Sanet.MakaMek.Core.Models.Units.IUnit>());
    }

    [Fact]
    public void FilteredAvailableUnits_WithUncreatableUnit_FallsBackToZeroBattleValue()
    {
        var factory = Substitute.For<IMechFactory>();
        factory.Create(Arg.Any<UnitData>()).Throws(new InvalidOperationException("uncreatable"));
        var sut = new AvailableUnitsTableViewModel(
            [MechFactoryTests.CreateDummyMechData()], factory, Substitute.For<IBattleValueCalculator>());

        sut.FilteredAvailableUnits.Single().BattleValue.ShouldBe(0);
    }

    [Fact]
    public async Task FilteredAndAddUseLiveRemainingBudget()
    {
        var units = CreateTestUnits().Take(3).ToList();
        var factory = CreateRealMechFactory();
        var calculator = Substitute.For<IBattleValueCalculator>();
        var valueQueue = new Queue<int>([300, 450, 600]);
        calculator.CalculateBattleValue(Arg.Any<Sanet.MakaMek.Core.Models.Units.IUnit>())
            .Returns(_ => Breakdown(valueQueue.Dequeue()));
        var budget = 500;
        var sut = new AvailableUnitsTableViewModel(
            units, factory, calculator, remainingBattleValue: budget,
            remainingBattleValueProvider: () => budget);

        sut.FilteredAvailableUnits.Select(row => row.Chassis).ShouldBe(["Commando", "Locust"]);
        var commando = sut.FilteredAvailableUnits.First(row => row.Chassis == "Commando");
        sut.SelectedAvailableUnit = commando;
        sut.CanAddUnit.ShouldBeTrue();
        var resultTask = sut.GetResultAsync();

        budget = 350;
        sut.RefreshBattleValueBudget();
        sut.FilteredAvailableUnits.Select(row => row.Chassis).ShouldBe(["Locust"]);
        sut.CanAddUnit.ShouldBeFalse();
        await (sut.AddUnitCommand as IAsyncCommand)!.ExecuteAsync();
        resultTask.IsCompleted.ShouldBeFalse();

        budget = 650;
        sut.RefreshBattleValueBudget();
        sut.FilteredAvailableUnits.Count().ShouldBe(3);
        sut.CanAddUnit.ShouldBeTrue();
        await (sut.AddUnitCommand as IAsyncCommand)!.ExecuteAsync();
        resultTask.IsCompleted.ShouldBeTrue();
        (await resultTask).SelectedUnit.ShouldBe(commando.UnitData);
    }

    [Fact]
    public void AddUnitCommand_ReturnsOriginalUnitDataFromSelectedRow()
    {
        var units = CreateTestUnits();
        var unit = units.First();
        var sut = new AvailableUnitsTableViewModel(units, _mechFactory, _battleValueCalculator);
        sut.SelectedUnit = unit;

        var resultTask = sut.GetResultAsync();
        sut.AddUnitCommand.Execute(null);

        resultTask.Result.SelectedUnit.ShouldBe(unit);
    }

    private static BattleValueBreakdown Breakdown(int total) =>
        new()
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
            DefensiveFactor = 0,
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
            SpeedFactor = 0,
            OffensiveBattleRating = 0,
            PilotSkillMultiplier = 1,
            UnskilledBattleValue = total,
            Total = total
        };

    private static List<UnitData> CreateTestUnits()
    {
        return
        [
            MechFactoryTests.CreateDummyMechData() with
            {
                Chassis = "Locust",
                Model = "LCT-1V",
                Mass = 20 // Light
            },

            MechFactoryTests.CreateDummyMechData() with
            {
                Chassis = "Commando",
                Model = "COM-2D",
                Mass = 25 // Light
            },

            MechFactoryTests.CreateDummyMechData() with
            {
                Chassis = "Centurion",
                Model = "CN9-A",
                Mass = 50 // Medium
            },

            MechFactoryTests.CreateDummyMechData() with
            {
                Chassis = "Warhammer",
                Model = "WHM-6R",
                Mass = 70 // Heavy
            },

            MechFactoryTests.CreateDummyMechData() with
            {
                Chassis = "Atlas",
                Model = "AS7-D",
                Mass = 100 // Assault
            }
        ];
    }
}
