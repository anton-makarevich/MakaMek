using System.Windows.Input;
using AsyncAwaitBestPractices.MVVM;
using Sanet.MakaMek.Core.Data.Units;
using Sanet.MakaMek.Core.Models.Game.Mechanics.BattleValue;
using Sanet.MakaMek.Core.Utils;
using Sanet.MakaMek.Presentation.ViewModels.Wrappers;
using Sanet.MVVM.Core.ViewModels;

namespace Sanet.MakaMek.Presentation.ViewModels;

/// <summary>
/// ViewModel for the AvailableUnitsTable view, handling unit filtering, sorting, and selection
/// </summary>
public class AvailableUnitsTableViewModel : BaseViewModel, IResultProvider<UnitSelectionResult>
{
    private readonly List<AvailableUnitViewModel> _availableUnits;
    private readonly TaskCompletionSource<UnitSelectionResult> _resultTaskCompletionSource = new();
    private readonly IMechFactory _mechFactory;
    private readonly IBattleValueCalculator _battleValueCalculator;
    private readonly Func<int?> _remainingBattleValueProvider;
    private AvailableUnitViewModel? _selectedAvailableUnit;
    private WeightClass? _selectedWeightClassFilter; // Default is `all` so no filtering
    private bool _showAllClasses;
    private SortColumn _currentSortColumn = SortColumn.Name;
    private bool _isSortAscending = true;
    private const string FilterAllKey = "All";

    private enum SortColumn
    {
        Name,
        BattleValue,
        Tonnage
    }

    public AvailableUnitsTableViewModel(IList<UnitData> availableUnits, IMechFactory mechFactory,
        IBattleValueCalculator battleValueCalculator, int? remainingBattleValue = null,
        Func<int?>? remainingBattleValueProvider = null)
    {
        _mechFactory = mechFactory;
        _battleValueCalculator = battleValueCalculator;
        _remainingBattleValueProvider = remainingBattleValueProvider ?? (() => remainingBattleValue);
        _availableUnits = [.. availableUnits.Select(CreateRow)];

        // Initialize with "All" filter selected
        _showAllClasses = true;

        // Initialize commands
        SortByNameCommand = new AsyncCommand(SortByName);
        SortByBattleValueCommand = new AsyncCommand(SortByBattleValue);
        SortByTonnageCommand = new AsyncCommand(SortByTonnage);
        AddUnitCommand = new AsyncCommand(AddUnit, _ => CanAddUnit);
        CancelCommand = new AsyncCommand(Cancel);
        ShowUnitInfoCommand = new AsyncCommand(ShowUnitInfo, _ => CanShowUnitInfo);
    }

    public int? RemainingBattleValue => _remainingBattleValueProvider();

    public bool HasBattleValueBudget => RemainingBattleValue.HasValue;

    private AvailableUnitViewModel CreateRow(UnitData unitData) =>
        new(unitData, () => CalculateBattleValue(unitData));

    private int CalculateBattleValue(UnitData unitData)
    {
        try
        {
            var unit = _mechFactory.Create(unitData);
            return _battleValueCalculator.CalculateBattleValue(unit).Total;
        }
        catch
        {
            return 0;
        }
    }

    public void RefreshBattleValueBudget()
    {
        NotifyPropertyChanged(nameof(RemainingBattleValue));
        NotifyPropertyChanged(nameof(HasBattleValueBudget));
        NotifyPropertyChanged(nameof(FilteredAvailableUnits));
        NotifyPropertyChanged(nameof(CanAddUnit));
        (AddUnitCommand as AsyncCommand)?.RaiseCanExecuteChanged();
    }

    /// <summary>
    /// Gets the filtered and sorted list of available units based on the selected weight class filter and sort settings
    /// </summary>
    public IEnumerable<AvailableUnitViewModel> FilteredAvailableUnits
    {
        get
        {
            var filtered = _showAllClasses
                ? _availableUnits
                : _availableUnits.Where(u => u.Mass.ToWeightClass() == _selectedWeightClassFilter);

            if (RemainingBattleValue is { } remainingBattleValue)
            {
                filtered = filtered.Where(u => u.BattleValue <= remainingBattleValue);
            }

            return ApplySorting(filtered);
        }
    }

    /// <summary>
    /// Gets the list of weight class filter options (including "All")
    /// </summary>
    public List<string> WeightClassFilters { get; } = PrepareFilters();

    private static List<string> PrepareFilters()
    {
        var filters = Enum.GetNames<WeightClass>()
            .Where(c => c != nameof(WeightClass.Unknown))
            .ToList();
        
        filters.Insert(0, FilterAllKey);
        return filters;
    }

    /// <summary>
    /// Gets or sets the selected weight class filter as a string
    /// </summary>
    public string SelectedWeightClassFilterString
    {
        get => _showAllClasses ? FilterAllKey : _selectedWeightClassFilter?.ToString()??FilterAllKey;
        set
        {
            if (value == FilterAllKey)
            {
                _showAllClasses = true;
            }
            else if (Enum.TryParse<WeightClass>(value, out var weightClass) && weightClass != WeightClass.Unknown)
            {
                _showAllClasses = false;
                _selectedWeightClassFilter = weightClass;
            }
            
            NotifyPropertyChanged();
            NotifyPropertyChanged(nameof(FilteredAvailableUnits));
        }
    }

    /// <summary>
    /// Gets or sets the currently selected row bound by the table.
    /// </summary>
    public AvailableUnitViewModel? SelectedAvailableUnit
    {
        get => _selectedAvailableUnit;
        set
        {
            SetProperty(ref _selectedAvailableUnit, value);
            NotifyPropertyChanged(nameof(SelectedUnit));
            NotifyPropertyChanged(nameof(CanAddUnit));
            NotifyPropertyChanged(nameof(CanShowUnitInfo));
            (AddUnitCommand as AsyncCommand)?.RaiseCanExecuteChanged();
            (ShowUnitInfoCommand as AsyncCommand)?.RaiseCanExecuteChanged();
        }
    }

    /// <summary>
    /// Gets or sets the currently selected unit data, preserving the original unit payload.
    /// </summary>
    public UnitData? SelectedUnit
    {
        get => _selectedAvailableUnit?.UnitData;
        set
        {
            var row = value.HasValue
                ? _availableUnits.FirstOrDefault(u => u.UnitData == value.Value)
                : null;
            SelectedAvailableUnit = row;
        }
    }

    /// <summary>
    /// Gets whether a unit can be added right now (unit is selected and player can add units)
    /// </summary>
    public bool CanAddUnit =>
        _selectedAvailableUnit != null &&
        (RemainingBattleValue is not { } remainingBattleValue || _selectedAvailableUnit.BattleValue <= remainingBattleValue);

    /// <summary>
    /// Gets whether unit info can be shown (unit is selected)
    /// </summary>
    public bool CanShowUnitInfo => _selectedAvailableUnit != null;

    /// <summary>
    /// Command to add the selected unit
    /// </summary>
    public ICommand AddUnitCommand { get; }

    /// <summary>
    /// Command to show unit info for the selected unit
    /// </summary>
    public ICommand ShowUnitInfoCommand { get; }

    /// <summary>
    /// Command to cancel unit selection
    /// </summary>
    public ICommand CancelCommand { get; }

    /// <summary>
    /// Command to sort by Name column
    /// </summary>
    public ICommand SortByNameCommand { get; }

    /// <summary>
    /// Command to sort by Battle Value column
    /// </summary>
    public ICommand SortByBattleValueCommand { get; }

    /// <summary>
    /// Command to sort by Tonnage column
    /// </summary>
    public ICommand SortByTonnageCommand { get; }

    /// <summary>
    /// Gets the sort indicator for the Name column (↓ for ascending, ↑ for descending, empty if not sorted)
    /// </summary>
    public string NameSortIndicator => _currentSortColumn == SortColumn.Name
        ? (_isSortAscending ? "↓" : "↑")
        : string.Empty;

    /// <summary>
    /// Gets the sort indicator for the Battle Value column (↓ for ascending, ↑ for descending, empty if not sorted)
    /// </summary>
    public string BattleValueSortIndicator => _currentSortColumn == SortColumn.BattleValue
        ? (_isSortAscending ? "↓" : "↑")
        : string.Empty;

    /// <summary>
    /// Gets the sort indicator for the Tonnage column (↓ for ascending, ↑ for descending, empty if not sorted)
    /// </summary>
    public string TonnageSortIndicator => _currentSortColumn == SortColumn.Tonnage
        ? (_isSortAscending ? "↓" : "↑")
        : string.Empty;

    private Task SortByName()
    {
        if (_currentSortColumn == SortColumn.Name)
        {
            // Toggle sort order if already sorting by Name
            _isSortAscending = !_isSortAscending;
        }
        else
        {
            // Switch to Name column with ascending order
            _currentSortColumn = SortColumn.Name;
            _isSortAscending = true;
        }

        RefreshSorting();
        return Task.CompletedTask;
    }

    private Task SortByBattleValue()
    {
        if (_currentSortColumn == SortColumn.BattleValue)
        {
            _isSortAscending = !_isSortAscending;
        }
        else
        {
            _currentSortColumn = SortColumn.BattleValue;
            _isSortAscending = true;
        }

        RefreshSorting();
        return Task.CompletedTask;
    }

    private Task SortByTonnage()
    {
        if (_currentSortColumn == SortColumn.Tonnage)
        {
            // Toggle sort order if already sorting by Tonnage
            _isSortAscending = !_isSortAscending;
        }
        else
        {
            // Switch to Tonnage column with ascending order
            _currentSortColumn = SortColumn.Tonnage;
            _isSortAscending = true;
        }

        RefreshSorting();
        return Task.CompletedTask;
    }

    private void RefreshSorting()
    {
        NotifyPropertyChanged(nameof(FilteredAvailableUnits));
        NotifyPropertyChanged(nameof(NameSortIndicator));
        NotifyPropertyChanged(nameof(BattleValueSortIndicator));
        NotifyPropertyChanged(nameof(TonnageSortIndicator));
    }

    private IEnumerable<AvailableUnitViewModel> ApplySorting(IEnumerable<AvailableUnitViewModel> units)
    {
        return _currentSortColumn switch
        {
            SortColumn.Name => _isSortAscending
                ? units.OrderBy(u => u.Chassis, StringComparer.InvariantCulture)
                    .ThenBy(u => u.Model, StringComparer.InvariantCulture)
                : units.OrderByDescending(u => u.Chassis, StringComparer.InvariantCulture)
                    .ThenByDescending(u => u.Model, StringComparer.InvariantCulture),
            SortColumn.BattleValue => _isSortAscending
                ? units.OrderBy(u => u.BattleValue)
                    .ThenBy(u => u.Chassis, StringComparer.InvariantCulture)
                    .ThenBy(u => u.Model, StringComparer.InvariantCulture)
                : units.OrderByDescending(u => u.BattleValue)
                    .ThenByDescending(u => u.Chassis, StringComparer.InvariantCulture)
                    .ThenByDescending(u => u.Model, StringComparer.InvariantCulture),
            SortColumn.Tonnage => _isSortAscending
                ? units.OrderBy(u => u.Mass)
                    .ThenBy(u => u.Chassis, StringComparer.InvariantCulture)
                : units.OrderByDescending(u => u.Mass)
                    .ThenByDescending(u => u.Chassis, StringComparer.InvariantCulture),
            _ => units
        };
    }

    private Task AddUnit()
    {
        if (!CanAddUnit) return Task.CompletedTask;

        // Complete the task with the original selected unit data
        _resultTaskCompletionSource.TrySetResult(UnitSelectionResult.WithUnit(_selectedAvailableUnit!.UnitData));
        return Task.CompletedTask;
    }

    private Task Cancel()
    {
        // Complete the task with cancelled result
        _resultTaskCompletionSource.TrySetResult(UnitSelectionResult.Cancelled());
        return Task.CompletedTask;
    }

    private async Task ShowUnitInfo()
    {
        if (!CanShowUnitInfo || _selectedAvailableUnit == null) return;

        var infoViewModel = new UnitInfoViewModel(
            _selectedAvailableUnit.UnitData, null, _mechFactory, _battleValueCalculator);
        await NavigationService.ShowViewModelForResultAsync<UnitInfoViewModel, PilotEditResult?>(infoViewModel);
    }

    /// <summary>
    /// Gets a task that completes when a unit is selected or the dialog is cancelled.
    /// Note: This method returns the same task instance on every call. Once the task completes,
    /// all subsequent awaits will receive the same result. Create a new ViewModel instance for each dialog invocation.
    /// </summary>
    public Task<UnitSelectionResult> GetResultAsync()
    {
        return _resultTaskCompletionSource.Task;
    }
}

