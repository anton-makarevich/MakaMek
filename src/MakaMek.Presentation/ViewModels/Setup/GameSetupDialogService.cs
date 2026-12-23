using Sanet.MakaMek.Core.Data.Units;
using Sanet.MakaMek.Core.Models.Game.Mechanics.BattleValue;
using Sanet.MakaMek.Core.Utils;
using Sanet.MakaMek.Presentation.ViewModels.Wrappers;
using Sanet.MVVM.Core.Services;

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
    public async Task<UnitData?> ShowAvailableUnitsAsync(
        INavigationService navigationService,
        IList<UnitData> availableUnits,
        bool canAddUnit,
        int? remainingBattleValue = null)
    {
        if (!canAddUnit) return null;

        var tableViewModel = new AvailableUnitsTableViewModel(
            availableUnits, _mechFactory, _battleValueCalculator, remainingBattleValue);
        tableViewModel.SetNavigationService(navigationService);

        var result = await navigationService.ShowViewModelForResultAsync<AvailableUnitsTableViewModel, UnitSelectionResult>(tableViewModel);
        return result.SelectedUnit;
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
