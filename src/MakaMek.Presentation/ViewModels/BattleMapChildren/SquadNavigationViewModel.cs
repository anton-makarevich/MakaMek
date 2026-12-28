using System.Windows.Input;
using AsyncAwaitBestPractices.MVVM;
using Sanet.MakaMek.Core.Models.Game;
using Sanet.MakaMek.Core.Models.Game.Phases;
using Sanet.MakaMek.Core.Models.Game.Players;
using Sanet.MakaMek.Core.Models.Units;
using Sanet.MakaMek.Presentation.UiStates;
using Sanet.MVVM.Core.ViewModels;

namespace Sanet.MakaMek.Presentation.ViewModels.BattleMapChildren;

/// <summary>
/// Squad status bar navigation: which local units are navigable in the current phase and how a
/// click or the next-unit command selects and focuses them. Selection always goes through the
/// parent's <see cref="SelectedUnit"/> setter so the current state's selection rules are not
/// bypassed.
/// </summary>
public class SquadNavigationViewModel : BaseViewModel
{
    private readonly Func<IUiState> _currentStateAccessor;
    private readonly Func<IUnit?> _selectedUnitAccessor;
    private readonly Func<PhaseStepState?> _presentedPhaseStepStateAccessor;
    private readonly Func<IClientGame?> _gameAccessor;
    private readonly Func<bool> _isCatchingUpAccessor;
    private readonly Action<IUnit?> _selectUnit;

    public SquadNavigationViewModel(
        Func<IUiState> currentStateAccessor,
        Func<IUnit?> selectedUnitAccessor,
        Func<PhaseStepState?> presentedPhaseStepStateAccessor,
        Func<IClientGame?> gameAccessor,
        Func<bool> isCatchingUpAccessor,
        Action<IUnit?> selectUnit)
    {
        _currentStateAccessor = currentStateAccessor;
        _selectedUnitAccessor = selectedUnitAccessor;
        _presentedPhaseStepStateAccessor = presentedPhaseStepStateAccessor;
        _gameAccessor = gameAccessor;
        _isCatchingUpAccessor = isCatchingUpAccessor;
        _selectUnit = selectUnit;

        NextAvailableUnitCommand = new AsyncCommand(SelectNextAvailableUnit);
        SelectSquadUnitCommand = new AsyncCommand<IUnit>(unit =>
        {
            SelectSquadUnit(unit);
            return Task.CompletedTask;
        }, parameter => parameter is IUnit unit && IsUnitAvailableForNavigation(unit));
    }

    /// <summary>
    /// Gets the command that advances to the next available local unit.
    /// </summary>
    public ICommand NextAvailableUnitCommand { get; }

    /// <summary>
    /// Gets the command that selects the unit of a clicked squad tile. It cannot execute for a
    /// unit that is not available, which is what disables that unit's tile.
    /// </summary>
    public ICommand SelectSquadUnitCommand { get; }

    /// <summary>
    /// Callback used after successful squad navigation, without adding a separate map control.
    /// </summary>
    public Action<IUnit>? FocusUnit { get; set; }

    /// <summary>
    /// Gets the units for the squad status bar: the active player's, including unavailable ones,
    /// while that player is a local human. Empty on a remote player's or a bot's turn.
    /// </summary>
    public IEnumerable<IUnit> LocalUnits => IsLocalPlayerTurn
        // A new list each time: the bar rebuilds its tiles from it, which is how they refresh.
        ? _presentedPhaseStepStateAccessor()?.ActivePlayer.Units.ToList() ?? []
        : [];

    public bool IsSquadStatusBarVisible => LocalUnits.Any();

    /// <summary>
    /// Gets whether a local unit is available for selection in the current phase.
    /// </summary>
    public bool IsNextAvailableUnitVisible => LocalUnits.Any(IsUnitAvailableForNavigation);

    /// <summary>
    /// Selects the next available local unit in squad order without opening the record sheet.
    /// </summary>
    public Task SelectNextAvailableUnit()
    {
        if (_isCatchingUpAccessor()) return Task.CompletedTask;

        var availableUnits = LocalUnits
            .Where(IsUnitAvailableForNavigation)
            .ToList();
        if (availableUnits.Count == 0) return Task.CompletedTask;

        var selectedUnit = _selectedUnitAccessor();
        var currentIndex = selectedUnit is not null
            ? availableUnits.IndexOf(selectedUnit)
            : -1;
        var nextUnit = availableUnits[(currentIndex + 1) % availableUnits.Count];

        // Reselecting the same unit would restart its unfinished movement or attack.
        if (selectedUnit != nextUnit)
            _selectUnit(nextUnit);
        if (_selectedUnitAccessor() == nextUnit)
            FocusUnit?.Invoke(nextUnit);
        return Task.CompletedTask;
    }

    /// <summary>
    /// Selects a unit from the squad bar under the current state's own selection rules and
    /// centers the map on it, without opening the record sheet.
    /// </summary>
    public void SelectSquadUnit(IUnit? unit)
    {
        if (_isCatchingUpAccessor()) return;
        if (unit == null) return;
        // Reselecting the same unit would restart its unfinished movement or attack.
        if (_selectedUnitAccessor() != unit)
            _selectUnit(unit);
        if (_selectedUnitAccessor() == unit)
            FocusUnit?.Invoke(unit);
    }

    private bool IsUnitAvailableForNavigation(IUnit unit)
    {
        if (unit.IsOutOfCommission || unit.IsShutdown || !_currentStateAccessor().CanSelectUnit(unit))
            return false;

        // The end phase permits browsing. Action phases must also respect the active
        // player's turn and completed actions; target selection is not squad navigation.
        var currentState = _currentStateAccessor();
        if (currentState is EndState) return true;
        if (!currentState.CanHumanPlayerAct() || !currentState.IsActiveHumanPlayer()
            || unit.Owner?.Id != _presentedPhaseStepStateAccessor()?.ActivePlayer.Id)
            return false;

        return currentState switch
        {
            DeploymentState => _selectedUnitAccessor() == null
                               && !unit.HasFinishedPhaseAction(PhaseNames.Deployment),
            MovementState => !unit.HasFinishedPhaseAction(PhaseNames.Movement),
            WeaponsAttackState weapons =>
                weapons.CurrentStep is WeaponsAttackStep.SelectingUnit or WeaponsAttackStep.ActionSelection
                && !unit.HasFinishedPhaseAction(PhaseNames.WeaponsAttack),
            PhysicalAttackState physical =>
                physical.CurrentStep is PhysicalAttackStep.SelectingUnit or PhysicalAttackStep.TargetSelection
                && !unit.HasFinishedPhaseAction(PhaseNames.PhysicalAttack),
            _ => false
        };
    }

    private bool IsLocalPlayerTurn
    {
        get
        {
            var activePlayer = _presentedPhaseStepStateAccessor()?.ActivePlayer;
            return activePlayer is { ControlType: PlayerControlType.Human }
                   && _gameAccessor()?.LocalPlayers.Contains(activePlayer.Id) == true;
        }
    }
}
