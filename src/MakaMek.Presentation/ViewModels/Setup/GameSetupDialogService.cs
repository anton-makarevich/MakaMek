using System.ComponentModel;
using Sanet.MakaMek.Core.Data.Units;
using Sanet.MakaMek.Core.Utils;
using Sanet.MakaMek.Presentation.ViewModels.Wrappers;
using Sanet.MVVM.Core.Services;
using Sanet.MakaMek.Core.Models.Game.Mechanics.BattleValue;
namespace Sanet.MakaMek.Presentation.ViewModels.Setup;

/// <summary>
/// Runs the setup dialogs (unit picker, pilot editor and tint picker) and exposes only their results.
/// Kept out of the setup session so it does not depend on the dialog view models.
/// </summary>
public sealed class GameSetupDialogService
{
    private readonly IMechFactory _mechFactory;
    private readonly IBattleValueCalculator _battleValueCalculator;
    private readonly Func<string, ColorPickerViewModel> _colorPickerFactory;

    public GameSetupDialogService(
        IMechFactory mechFactory,
        IBattleValueCalculator battleValueCalculator,
        Func<string, ColorPickerViewModel> colorPickerFactory)
    {
        _mechFactory = mechFactory;
        _battleValueCalculator = battleValueCalculator;
        _colorPickerFactory = colorPickerFactory;
    }

    /// <summary>
    /// Shows the available-units dialog and returns the picked unit, or <c>null</c> when cancelled.
    /// </summary>
    /// <param name="remainingBattleValue">Current remaining BV budget; null means unlimited.</param>
    /// <param name="remainingBattleValueProvider">Supplies the live remaining BV budget while the dialog is open.</param>
    /// <param name="budgetSource">Notifies when the remaining BV budget changes so the picker refreshes.</param>
    public async Task<UnitData?> ShowAvailableUnitsAsync(
        INavigationService navigationService,
        IList<UnitData> availableUnits,
        bool canAddUnit,
        int? remainingBattleValue = null,
        Func<int?>? remainingBattleValueProvider = null,
        INotifyPropertyChanged? budgetSource = null)
    {
        if (!canAddUnit) return null;

        var tableViewModel = new AvailableUnitsTableViewModel(
            availableUnits, _mechFactory, _battleValueCalculator, remainingBattleValue, remainingBattleValueProvider);
        tableViewModel.SetNavigationService(navigationService);

        PropertyChangedEventHandler? budgetChangedHandler = null;
        if (budgetSource != null)
        {
            budgetChangedHandler = (_, args) =>
            {
                if (string.IsNullOrEmpty(args.PropertyName) ||
                    args.PropertyName == nameof(PlayerViewModel.RemainingBattleValue))
                {
                    tableViewModel.RefreshBattleValueBudget();
                }
            };
            budgetSource.PropertyChanged += budgetChangedHandler;
        }

        try
        {
            var result = await navigationService.ShowViewModelForResultAsync<AvailableUnitsTableViewModel, UnitSelectionResult>(tableViewModel);
            return result.SelectedUnit;
        }
        finally
        {
            if (budgetChangedHandler != null)
            {
                budgetSource!.PropertyChanged -= budgetChangedHandler;
            }
        }
    }

    /// <summary>
    /// Shows the unit info/pilot-edit dialog.
    /// </summary>
    public Task<PilotEditResult?> ShowUnitInfoAsync(
        INavigationService navigationService,
        UnitData unitData,
        PilotData? pilotData,
        bool canEdit)
    {
        var infoViewModel = new UnitInfoViewModel(
            unitData, pilotData, _mechFactory, _battleValueCalculator, canEdit);
        infoViewModel.SetNavigationService(navigationService);
        return navigationService.ShowViewModelForResultAsync<UnitInfoViewModel, PilotEditResult?>(infoViewModel);
    }

    /// <summary>
    /// Shows the tint picker and returns the chosen <c>#RRGGBB</c> color, or <c>null</c> when the
    /// player cannot edit the tint or cancels the dialog.
    /// </summary>
    public async Task<string?> ShowColorPickerAsync(
        INavigationService navigationService,
        string currentTint,
        bool canEdit)
    {
        if (!canEdit) return null;

        var colorPickerViewModel = _colorPickerFactory(currentTint);
        colorPickerViewModel.SetNavigationService(navigationService);

        var result = await navigationService
            .ShowViewModelForResultAsync<ColorPickerViewModel, ColorSelectionResult>(colorPickerViewModel);
        return result.Tint;
    }
}
