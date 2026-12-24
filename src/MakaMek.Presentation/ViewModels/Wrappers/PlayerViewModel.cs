using System.Collections.ObjectModel;
using System.Windows.Input;
using AsyncAwaitBestPractices.MVVM;
using Sanet.MakaMek.Bots.Data;
using Sanet.MakaMek.Core.Data.Units;
using Sanet.MakaMek.Core.Models.Game.Players;
using Sanet.MakaMek.Presentation.ViewModels.Setup;
using Sanet.MVVM.Core.ViewModels;

namespace Sanet.MakaMek.Presentation.ViewModels.Wrappers;

public class PlayerViewModel : BindableBase
{
    private readonly Action? _onUnitChanged;
    private readonly Action<PlayerViewModel>? _joinGameAction;
    private readonly Action<PlayerViewModel>? _setReadyAction;
    private readonly Func<PlayerViewModel, Task>? _showAvailableUnits;
    private readonly Func<UnitData, PilotData?, bool, Task<PilotEditResult?>>? _showUnitInfo;
    private readonly Dictionary<Guid, PilotData> _unitPilots = [];
    private string _editableName;
    private readonly Func<Player, Task>? _onPlayerNameChanged;
    private readonly Func<Player, Task>? _onPlayerTintChanged;
    private readonly Func<PlayerViewModel, Task>? _showColorPicker;
    private readonly Func<bool> _isConnectionAvailable;
    private readonly Func<UnitData, int>? _calculateBattleValue;
    private readonly Func<PlayerViewModel, bool>? _canAddRandomUnits;
    private readonly Func<PlayerViewModel, Task<bool>>? _addRandomUnits;
    private readonly Func<PilotData>? _createDefaultPilot;
    private int? _battleValueLimit;
    private bool _isRandomFillInProgress;
    private float _aggressivenessIndex;

    public Player Player
    {
        get;
    }

    public bool IsLocalPlayer { get; }

    /// <summary>
    /// Indicates whether this player can be removed from the game setup
    /// </summary>
    public bool IsRemovable => !field && IsLocalPlayer && Status == PlayerStatus.NotJoined;

    public PlayerStatus Status => Player.Status;

    public string? JoinErrorMessage
    {
        get;
        set => SetProperty(ref field, value);
    }

    public ObservableCollection<UnitViewModel> Units { get; }

    public bool IsBot => Player.ControlType == PlayerControlType.Bot;

    public float AggressivenessIndex
    {
        get => _aggressivenessIndex;
        set => SetProperty(ref _aggressivenessIndex, value);
    }

    public bool IsEditingName
    {
        get;
        set
        {
            SetProperty(ref field, value);
            NotifyPropertyChanged(nameof(CanEditName));
        }
    }

    public string EditableName
    {
        get => _editableName;
        set => SetProperty(ref _editableName, value);
    }

    public void RefreshStatus()
    {
        NotifyPropertyChanged(nameof(Status));
        NotifyPropertyChanged(nameof(CanAddUnit));
        NotifyPropertyChanged(nameof(CanRemoveUnit));
        NotifyPropertyChanged(nameof(CanJoin));
        NotifyPropertyChanged(nameof(CanSetReady));
        NotifyPropertyChanged(nameof(CanSelectUnit));
        NotifyPropertyChanged(nameof(CanEditName));
        NotifyPropertyChanged(nameof(IsRemovable));
        NotifyPropertyChanged(nameof(CanEditAggressiveness));
        NotifyPropertyChanged(nameof(CanEditTint));
        NotifyRandomAddState();
    }

    public ICommand ShowAvailableUnitsCommand { get; }
    public ICommand ShowUnitInfoCommand { get; }
    public ICommand ShowColorPickerCommand { get; }
    public ICommand JoinGameCommand { get; }
    public ICommand SetReadyCommand { get; }
    public ICommand RemoveUnitCommand { get; }
    public ICommand AddRandomUnitsCommand { get; }

    public string Name => Player.Name;

    public string Tint => Player.Tint;

    public PlayerViewModel(
        Player player,
        bool isLocalPlayer,
        Action<PlayerViewModel>? joinGameAction = null,
        Action<PlayerViewModel>? setReadyAction = null,
        Func<PlayerViewModel, Task>? showAvailableUnits = null,
        Func<UnitData, PilotData?, bool, Task<PilotEditResult?>>? showUnitInfo = null,
        Action? onUnitChanged = null,
        Func<Player, Task>? onPlayerNameChanged = null,
        bool isDefaultPlayer = false,
        Func<bool>? isConnectionAvailable = null,
        Func<PlayerViewModel, Task>? showColorPicker = null,
        Func<Player, Task>? onPlayerTintChanged = null,
        Func<UnitData, int>? calculateBattleValue = null,
        Func<PlayerViewModel, bool>? canAddRandomUnits = null,
        Func<PlayerViewModel, Task<bool>>? addRandomUnits = null,
        Func<PilotData>? createDefaultPilot = null)
    {
        Player = player;
        _editableName = player.Name;
        IsLocalPlayer = isLocalPlayer;
        IsRemovable = isDefaultPlayer;
        _isConnectionAvailable = isConnectionAvailable ?? (() => true);
        _joinGameAction = joinGameAction;
        _setReadyAction = setReadyAction;
        _showAvailableUnits = showAvailableUnits;
        _showUnitInfo = showUnitInfo;
        _onUnitChanged = onUnitChanged;
        _onPlayerNameChanged = onPlayerNameChanged;
        _onPlayerTintChanged = onPlayerTintChanged;
        _showColorPicker = showColorPicker;
        _calculateBattleValue = calculateBattleValue;
        _canAddRandomUnits = canAddRandomUnits;
        _addRandomUnits = addRandomUnits;
        _createDefaultPilot = createDefaultPilot;

        Units = [];
        //AddUnitCommand = new AsyncCommand();
        JoinGameCommand = new AsyncCommand(ExecuteJoinGame);
        SetReadyCommand = new AsyncCommand(ExecuteSetReady);
        ShowAvailableUnitsCommand = new AsyncCommand(ExecuteShowUnits);
        ShowUnitInfoCommand = new AsyncCommand<Guid>(ExecuteShowUnitInfo);
        ShowColorPickerCommand = new AsyncCommand(ExecuteShowColorPicker);
        RemoveUnitCommand = new AsyncCommand<Guid>(ExecuteRemoveUnit);
        AddRandomUnitsCommand = new AsyncCommand(ExecuteAddRandomUnits);
    }
    
    public bool CanJoin => IsLocalPlayer && Units.Count > 0 && Status == PlayerStatus.NotJoined
                           && _isConnectionAvailable() && !IsOverBattleValueBudget;
    public bool CanSetReady => IsLocalPlayer && Status == PlayerStatus.Joined;

    public bool CanAddUnit => IsLocalPlayer && Status == PlayerStatus.NotJoined;

    public bool CanRemoveUnit => IsLocalPlayer && Status == PlayerStatus.NotJoined;

    public bool CanSelectUnit => IsLocalPlayer && Status == PlayerStatus.NotJoined;

    public bool CanEditName => IsLocalPlayer && Status == PlayerStatus.NotJoined && !IsEditingName;

    /// <summary>
    /// Whether the tint can be changed. Like the name, it is only editable by the local player
    /// before joining: after that the tint has already been published to the other clients.
    /// </summary>
    public bool CanEditTint => IsLocalPlayer && Status == PlayerStatus.NotJoined;

    public bool CanEditAggressiveness => IsBot && Status == PlayerStatus.NotJoined;

    /// <summary>
    /// Whether the setup session can currently fill this player's remaining budget from the catalogue.
    /// </summary>
    public bool CanAddRandomUnits =>
        CanAddUnit && HasBattleValueLimit && (RemainingBattleValue ?? 0) > 0
        && !_isRandomFillInProgress
        && (_canAddRandomUnits?.Invoke(this) ?? false);

    /// <summary>
    /// Random assembly is a budget-only action, so it is only shown to editable players in a limited lobby.
    /// </summary>
    public bool IsRandomAddVisible => CanAddUnit && HasBattleValueLimit;

    /// <summary>
    /// Raised when the catalogue has no positive-BV design that fits the remaining budget.
    /// </summary>
    public bool HasRandomAddWarning
    {
        get;
        private set => SetProperty(ref field, value);
    }

    public int UsedBattleValue => Units.Sum(u => u.BattleValue);

    public int? BattleValueLimit => _battleValueLimit;

    public bool HasBattleValueLimit => _battleValueLimit.HasValue;

    public int? RemainingBattleValue => _battleValueLimit - UsedBattleValue;

    public bool IsOverBattleValueBudget =>
        _battleValueLimit is { } limit && UsedBattleValue > limit;

    public int OverBattleValueBudget =>
        _battleValueLimit is { } limit && UsedBattleValue > limit ? UsedBattleValue - limit : 0;

    public void ApplyBattleValueLimit(int? maxBattleValuePerPlayer)
    {
        _battleValueLimit = maxBattleValuePerPlayer;
        NotifyBattleValueProperties();
    }

    private void NotifyBattleValueProperties()
    {
        NotifyPropertyChanged(nameof(UsedBattleValue));
        NotifyPropertyChanged(nameof(BattleValueLimit));
        NotifyPropertyChanged(nameof(HasBattleValueLimit));
        NotifyPropertyChanged(nameof(RemainingBattleValue));
        NotifyPropertyChanged(nameof(IsOverBattleValueBudget));
        NotifyPropertyChanged(nameof(OverBattleValueBudget));
        NotifyPropertyChanged(nameof(CanJoin));
        HasRandomAddWarning = false;
        NotifyRandomAddState();
    }

    /// <summary>
    /// Re-evaluates the random-add binding after lobby-wide state (such as catalogue loading) changes.
    /// </summary>
    public void RefreshRandomAddState()
    {
        NotifyRandomAddState();
    }

    private void NotifyRandomAddState()
    {
        NotifyPropertyChanged(nameof(CanAddRandomUnits));
        NotifyPropertyChanged(nameof(IsRandomAddVisible));
    }

    private Task ExecuteJoinGame()
    {
        if (!CanJoin) return Task.CompletedTask;
        
        _joinGameAction?.Invoke(this); 
        
        return Task.CompletedTask;
    }
    
    private Task ExecuteSetReady()
    {
        if (!CanSetReady) return Task.CompletedTask;
        
        _setReadyAction?.Invoke(this);
        
        return Task.CompletedTask;
    }
    
    private async Task ExecuteShowUnits()
    {
        if (!CanAddUnit) return;

        if (_showAvailableUnits != null)
        {
            await _showAvailableUnits.Invoke(this);
        }
    }

    private async Task ExecuteAddRandomUnits()
    {
        if (!CanAddRandomUnits || _addRandomUnits == null) return;

        _isRandomFillInProgress = true;
        NotifyRandomAddState();
        var completed = false;
        var added = false;
        try
        {
            added = await _addRandomUnits(this);
            completed = true;
        }
        finally
        {
            _isRandomFillInProgress = false;
            if (completed)
            {
                HasRandomAddWarning = !added && CanAddRandomUnits;
            }
            NotifyRandomAddState();
        }
    }

    private async Task ExecuteShowColorPicker()
    {
        if (!CanEditTint || _showColorPicker == null) return;

        await _showColorPicker.Invoke(this);
    }

    /// <summary>
    /// Applies a tint chosen in the picker: updates the player (and therefore every unit that reads
    /// its owner's tint) and notifies the owner so the default player's choice is persisted.
    /// </summary>
    public void UpdateTint(string tint)
    {
        var normalizedTint = PlayerTint.Normalize(tint);
        if (Player.Tint == normalizedTint) return;

        Player.Tint = normalizedTint;
        NotifyPropertyChanged(nameof(Tint));
        _onPlayerTintChanged?.Invoke(Player);
    }

    private async Task ExecuteShowUnitInfo(Guid unitId)
    {
        if (unitId == Guid.Empty) return;

        var unit = Units.FirstOrDefault(u => u.Id == unitId);
        if (unit == null) return;

        var pilotData = GetPilotDataForUnit(unitId);
        if (_showUnitInfo != null)
        {
            var canEdit = CanEditName;
            var result = await _showUnitInfo.Invoke(unit.UnitData, pilotData, canEdit);
            if (result != null)
            {
                var updatedUnitData = result.UnitData with { Id = unit.UnitData.Id };
                unit.UpdateUnitData(updatedUnitData);
                if (result.PilotData is { } editedPilot)
                {
                    UpdatePilotForUnit(unitId, editedPilot);
                }
            }
        }
    }

    private Task ExecuteRemoveUnit(Guid unitId)
    {
        if (!CanRemoveUnit || unitId == Guid.Empty) return Task.CompletedTask;

        var unit = Units.FirstOrDefault(u => u.Id == unitId);
        if (unit == null) return Task.CompletedTask;
        var removed = Units.Remove(unit);
        if (!removed) return Task.CompletedTask;
        
        // Remove pilot data for this unit
        _unitPilots.Remove(unitId);
        
        NotifyPropertyChanged(nameof(CanSetReady));
        NotifyBattleValueProperties();
        _onUnitChanged?.Invoke();

        return Task.CompletedTask;
    }

    public Task AddUnit(UnitData unit, PilotData? pilotData = null, int? battleValue = null)
    {
        if (unit.Id == null || unit.Id == Guid.Empty)
        {
            unit = unit with { Id = Guid.NewGuid() };
        }
        var resolvedPilot = pilotData ?? _createDefaultPilot?.Invoke() ?? PilotData.CreateDefaultPilot("MechWarrior","");
        var resolvedBattleValue = battleValue ?? _calculateBattleValue?.Invoke(unit) ?? 0;
        Units.Add(new UnitViewModel(unit, resolvedPilot, battleValue: resolvedBattleValue));

        _unitPilots[unit.Id!.Value] = resolvedPilot;

        NotifyBattleValueProperties();
        _onUnitChanged?.Invoke();
        
        return Task.CompletedTask;
    }

    public void StartEditingName()
    {
        if (!CanEditName) return;

        IsEditingName = true;
        EditableName = Player.Name;
    }

    public void SaveName()
    {
        if (string.IsNullOrWhiteSpace(EditableName))
        {
            // Don't allow empty names
            EditableName = Player.Name;
            IsEditingName = false;
            return;
        }

        Player.Name = EditableName.Trim();
        IsEditingName = false;
        
        NotifyPropertyChanged(nameof(Name));
        NotifyPropertyChanged(nameof(EditableName));

        // Notify parent that the player name changed
        _onPlayerNameChanged?.Invoke(Player);
    }

    public void CancelEditName()
    {
        EditableName = Player.Name;
        IsEditingName = false;
    }

    public void AddUnits(IEnumerable<UnitData> unitsToAdd, List<PilotAssignmentData> pilotAssignments)
    {
        Units.Clear();
        _unitPilots.Clear();
        NotifyBattleValueProperties();
        foreach(var unit in unitsToAdd)
        {
            var pilotAssignment = pilotAssignments.FirstOrDefault(pa => pa.UnitId == unit.Id);
            
            AddUnit(unit, pilotAssignment.UnitId != Guid.Empty ? pilotAssignment.PilotData : null );
        }
    }

    public List<UnitData> GetUnitsData()
    {
        return [.. Units.Select(u => u.UnitData)];
    }

    /// <summary>
    /// Gets the pilot data for the specified unit
    /// </summary>
    /// <param name="unitId">The ID of the unit</param>
    /// <returns>The pilot data for the unit</returns>
    public PilotData? GetPilotDataForUnit(Guid unitId)
    {
        if (_unitPilots.TryGetValue(unitId, out var pilotData)) return pilotData;
        return null;
    }

    /// <summary>
    /// Updates the pilot data for the specified unit
    /// </summary>
    /// <param name="unitId">The ID of the unit</param>
    /// <param name="pilotData">The new pilot data</param>
    public void UpdatePilotForUnit(Guid unitId, PilotData pilotData)
    {
        _unitPilots[unitId] = pilotData;
        var unit = Units.FirstOrDefault(u => u.Id == unitId);
        unit?.UpdatePilot(pilotData);
    }

    /// <summary>
    /// Gets the bot settings for this player
    /// </summary>
    /// <returns>BotSettings with configured AggressivenessIndex, or Default for non-bots</returns>
    public BotSettings GetBotSettings()
    {
        if (!IsBot) return BotSettings.Default;
        return new BotSettings(_aggressivenessIndex);
    }
}