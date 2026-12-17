using System.ComponentModel;
using NSubstitute;
using Sanet.Localization;
using Sanet.MakaMek.Core.Data.Units;
using Sanet.MakaMek.Core.Tests.Utils;
using Sanet.MakaMek.Core.Utils;
using Sanet.MakaMek.Presentation.ViewModels;
using Sanet.MakaMek.Presentation.ViewModels.Setup;
using Sanet.MakaMek.Presentation.ViewModels.Wrappers;
using Sanet.MVVM.Core.Services;
using Shouldly;
using Sanet.MakaMek.Core.Models.Game.Mechanics;
using Sanet.MakaMek.Core.Models.Game.Mechanics.BattleValue;
using Sanet.MakaMek.Core.Models.Game.Rules;

namespace Sanet.MakaMek.Presentation.Tests.ViewModels.Setup;

public class GameSetupDialogServiceTests
{
    private readonly INavigationService _navigationService = Substitute.For<INavigationService>();
    private readonly GameSetupDialogService _sut;
    private string? _requestedTint;

    public GameSetupDialogServiceTests()
    {
        _sut = new GameSetupDialogService(
            Substitute.For<IMechFactory>(),
            Substitute.For<IBattleValueCalculator>(),
                tint =>
            {
                _requestedTint = tint;
                return new ColorPickerViewModel(tint);
            });
    }

    [Fact]
    public async Task ShowColorPickerAsync_WhenTheTintIsNotEditable_ReturnsNullWithoutOpeningTheDialog()
    {
        var result = await _sut.ShowColorPickerAsync(_navigationService, "#123456", canEdit: false);

        result.ShouldBeNull();
        _requestedTint.ShouldBeNull();
        await _navigationService.DidNotReceive()
            .ShowViewModelForResultAsync<ColorPickerViewModel, ColorSelectionResult>(
                Arg.Any<ColorPickerViewModel>());
    }

    [Fact]
    public async Task ShowColorPickerAsync_SeedsTheDialogWithTheCurrentTint()
    {
        StubResult(ColorSelectionResult.WithTint("#123456"));

        await _sut.ShowColorPickerAsync(_navigationService, "#123456", canEdit: true);

        _requestedTint.ShouldBe("#123456");
    }

    [Fact]
    public async Task ShowColorPickerAsync_WhenAccepted_ReturnsTheChosenTint()
    {
        StubResult(ColorSelectionResult.WithTint("#ABCDEF"));

        var result = await _sut.ShowColorPickerAsync(_navigationService, "#123456", canEdit: true);

        result.ShouldBe("#ABCDEF");
    }

    [Fact]
    public async Task ShowColorPickerAsync_WhenCancelled_ReturnsNull()
    {
        StubResult(ColorSelectionResult.Cancelled());

        var result = await _sut.ShowColorPickerAsync(_navigationService, "#123456", canEdit: true);

        result.ShouldBeNull();
    }

    [Fact]
    public async Task ShowAvailableUnitsAsync_PassesRemainingBudgetToPicker()
    {
        var factory = new MechFactory(
            new TotalWarfareRulesProvider(),
            new ClassicBattletechComponentProvider(),
            Substitute.For<ILocalizationService>());
        var calculator = Substitute.For<IBattleValueCalculator>();
        calculator.CalculateBattleValue(Arg.Any<Sanet.MakaMek.Core.Models.Units.IUnit>())
            .Returns(ci => new Sanet.MakaMek.Core.Data.Game.Mechanics.BattleValue.BattleValueBreakdown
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
                UnskilledBattleValue = 0,
                Total = 0
            });
        var sut = new GameSetupDialogService(factory, calculator, tint => new ColorPickerViewModel(tint));
        AvailableUnitsTableViewModel? captured = null;
        _navigationService
            .ShowViewModelForResultAsync<AvailableUnitsTableViewModel, UnitSelectionResult>(
                Arg.Do<AvailableUnitsTableViewModel>(vm => captured = vm))
            .Returns(UnitSelectionResult.Cancelled());

        await sut.ShowAvailableUnitsAsync(
            _navigationService,
            [MechFactoryTests.CreateDummyMechData()],
            canAddUnit: true,
            remainingBattleValue: 750);

        captured.ShouldNotBeNull();
        captured!.RemainingBattleValue.ShouldBe(750);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("RemainingBattleValue")]
    public async Task ShowAvailableUnitsAsync_WhenBudgetSourceRaisesBudgetChange_RefreshesPickerBudget(
        string? propertyName)
    {
        var budgetSource = Substitute.For<INotifyPropertyChanged>();
        var refreshedProperties = new List<string?>();
        _navigationService
            .ShowViewModelForResultAsync<AvailableUnitsTableViewModel, UnitSelectionResult>(
                Arg.Any<AvailableUnitsTableViewModel>())
            .Returns(ci =>
            {
                var picker = ci.Arg<AvailableUnitsTableViewModel>();
                picker.PropertyChanged += (_, args) => refreshedProperties.Add(args.PropertyName);
                budgetSource.PropertyChanged += Raise.Event<PropertyChangedEventHandler>(
                    new PropertyChangedEventArgs(propertyName!));
                return Task.FromResult(UnitSelectionResult.Cancelled());
            });

        await _sut.ShowAvailableUnitsAsync(
            _navigationService,
            [MechFactoryTests.CreateDummyMechData()],
            canAddUnit: true,
            budgetSource: budgetSource);

        refreshedProperties.ShouldContain(nameof(AvailableUnitsTableViewModel.RemainingBattleValue));
    }

    [Fact]
    public async Task ShowAvailableUnitsAsync_WhenBudgetSourceRaisesUnrelatedChange_DoesNotRefreshPickerBudget()
    {
        var budgetSource = Substitute.For<INotifyPropertyChanged>();
        var refreshedProperties = new List<string?>();
        _navigationService
            .ShowViewModelForResultAsync<AvailableUnitsTableViewModel, UnitSelectionResult>(
                Arg.Any<AvailableUnitsTableViewModel>())
            .Returns(ci =>
            {
                var picker = ci.Arg<AvailableUnitsTableViewModel>();
                picker.PropertyChanged += (_, args) => refreshedProperties.Add(args.PropertyName);
                budgetSource.PropertyChanged += Raise.Event<PropertyChangedEventHandler>(
                    new PropertyChangedEventArgs("SomeOtherProperty"));
                return Task.FromResult(UnitSelectionResult.Cancelled());
            });

        await _sut.ShowAvailableUnitsAsync(
            _navigationService,
            [MechFactoryTests.CreateDummyMechData()],
            canAddUnit: true,
            budgetSource: budgetSource);

        refreshedProperties.ShouldBeEmpty();
    }

    private void StubResult(ColorSelectionResult result) =>
        _navigationService
            .ShowViewModelForResultAsync<ColorPickerViewModel, ColorSelectionResult>(
                Arg.Any<ColorPickerViewModel>())
            .Returns(result);
}
