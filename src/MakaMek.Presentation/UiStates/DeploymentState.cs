using Sanet.MakaMek.Core.Data.Game.Commands.Client.Builders;
using Sanet.MakaMek.Core.Models.Game;
using Sanet.MakaMek.Core.Models.Units;
using Sanet.Localization;
using Sanet.MakaMek.Map.Models;
using Sanet.MakaMek.Presentation.ViewModels;

namespace Sanet.MakaMek.Presentation.UiStates;

public class DeploymentState : IUiState
{
    private readonly BattleMapViewModel _viewModel;
    private readonly DeploymentCommandBuilder _builder;
    private readonly ILocalizationService _localizationService;
    private Hex? _selectedHex;
    private IUnit? _selectedUnit;
    
    public IClientGame? Game => _viewModel.Game;

    /// <inheritdoc />
    public bool IsPresentationCatchingUp => _viewModel.IsPresentationCatchingUp;
    
    private enum SubState
    {
        SelectingUnit,
        SelectingHex,
        SelectingDirection,
        Completed
    }
    
    private SubState _currentSubState = SubState.SelectingUnit;

    public DeploymentState(BattleMapViewModel viewModel, PhaseStepState? phaseState = null)
    {
        _viewModel = viewModel;
        _localizationService = viewModel.LocalizationService;
        if (_viewModel.Game == null)
        {
            throw new InvalidOperationException("Game is null"); 
        }
        if ((phaseState ?? viewModel.TransitionPhaseStepState)?.ActivePlayer is not { } activePlayer)
        {
            throw new InvalidOperationException("Active player is null"); 
        }
        _builder = new DeploymentCommandBuilder(_viewModel.Game.Id, activePlayer.Id);
    }

    public IUnit? SelectedUnit
    {
        get => _selectedUnit;
        private set
        {
            if (!this.CanHumanPlayerAct()) return;
            if (_currentSubState != SubState.SelectingUnit) return;
            if (value == null) return;

            _selectedUnit = value;
            _builder.SetUnit(value);
            _currentSubState = SubState.SelectingHex;
            _viewModel.NotifySelectedUnitChanged();
            _viewModel.NotifyStateChanged();
        }
    }

    public void HandleUnitSelectionFromList(IUnit? unit)
    {
        SelectedUnit = unit;
    }

    public void HandleHexSelection(Hex hex)
    {
        if (!this.CanHumanPlayerAct()) return;
        if (_currentSubState is SubState.SelectingHex 
                             or SubState.SelectingDirection) HandleHexForDeployment(hex);
    }

    public void HandleFacingSelection(HexDirection direction)
    {
        if (!this.CanHumanPlayerAct()) return;
        if (_currentSubState != SubState.SelectingDirection) return;
        _builder.SetDirection(direction);
        _viewModel.HideDirectionSelector();
        CompleteDeployment();
    }

    private void HandleHexForDeployment(Hex hex)
    {
        if (IsHexOccupied(hex))
            return;
            
        _selectedHex = hex;
        _builder.SetPosition(hex.Coordinates);
        _currentSubState = SubState.SelectingDirection;
        
        _viewModel.ShowDirectionSelector(_selectedHex.Coordinates, HexDirectionExtensions.AllDirections);
    }

    private bool IsHexOccupied(Hex hex)
    {
        return _viewModel.Units.Any(u => u.IsDeployed &&u.Position!.Coordinates == hex.Coordinates);
    }

    private void CompleteDeployment()
    {
        var command = _builder.Build();
        if (command != null && _viewModel.Game is { } clientGame)
        {
            clientGame.DeployUnit(command.Value);
        }
        _selectedUnit = null;
        _builder.Reset();
        _selectedHex = null;
        _currentSubState = SubState.Completed;
        _viewModel.NotifySelectedUnitChanged();
        _viewModel.NotifyStateChanged();
    }

    public string ActionLabel
    {
        get
        {
            if (!IsActionRequired)
                return string.Empty;
            return _currentSubState switch
            {
                SubState.SelectingUnit => _localizationService.GetString("Action_SelectUnitToDeploy"),
                SubState.SelectingHex => _localizationService.GetString("Action_SelectDeploymentHex"),
                SubState.SelectingDirection => _localizationService.GetString("Action_SelectFacingDirection"),
                _ => string.Empty
            };
        }
    }

    public bool IsActionRequired => _viewModel.Game is { CanActivePlayerAct: true, PhaseStepState.UnitsToPlay: > 0 }
                                    && this.IsActiveHumanPlayer();
}

