using Sanet.MakaMek.Core.Models.Game;
using Sanet.MakaMek.Core.Models.Units;
using Sanet.MakaMek.Map.Models;
using Sanet.MakaMek.Presentation.ViewModels.Wrappers;

namespace Sanet.MakaMek.Presentation.UiStates;

/// <summary>
/// The movement phase's <see cref="IUiState"/>: translates input into calls on the movement
/// controllers and exposes what the action menu and the map need. The mutable movement state lives
/// in <see cref="MovementSession"/>.
/// </summary>
public class MovementState : IUiState, IPhysicalAttackDeclarationState
{
    private static readonly IReadOnlyList<PhysicalAttackOptionViewModel> NoAttackOptions = [];

    private readonly Lock _stateLock = new();
    private readonly MovementSession _session;

    internal MovementState(MovementSession session)
    {
        _session = session;
    }

    /// <summary>
    /// The mutable movement state this facade drives. Internal so the tests can seed and assert the
    /// state without reflection.
    /// </summary>
    internal MovementSession Session => _session;

    public IClientGame? Game => _session.Game;

    /// <inheritdoc />
    public bool IsPresentationCatchingUp => _session.ViewModel.IsPresentationCatchingUp;

    public IUnit? SelectedUnit
    {
        get => _session.SelectedUnit;
        internal set
        {
            lock (_stateLock)
            {
                MovementUnitSelectionController.Apply(_session, value);
            }
        }
    }

    public bool CanSelectUnit(IUnit? unit) => MovementUnitSelectionController.CanSelect(_session, unit);

    public void HandleUnitSelectionFromList(IUnit? unit)
    {
        if (unit != null && _session.PendingAttack == null
            && _session.SelectedUnit != null && _session.SelectedUnit != unit)
        {
            lock (_stateLock)
            {
                MovementUnitSelectionController.Reset(_session);
            }
        }

        SelectedUnit = unit;
    }

    public void HandleMovementTypeSelection(MovementType movementType)
    {
        lock (_stateLock)
        {
            if (_session.Step == MovementStep.SelectingMovementType)
                MovementPathController.SelectMovementType(_session, movementType);
        }
    }

    public void HandleHexSelection(Hex hex)
    {
        if (IsPresentationCatchingUp) return;

        if (_session.PendingAttack != null)
        {
            lock (_stateLock)
            {
                _session.HandlePendingHexSelection(hex);
            }
            return;
        }

        lock (_stateLock)
        {
            if (MovementUnitSelectionController.HandleFromHex(_session, hex)) return;
        }

        lock (_stateLock)
        {
            switch (_session.Step)
            {
                case MovementStep.SelectingTargetHex:
                case MovementStep.SelectingDirection:
                    _session.HandleTargetHex(hex);
                    break;
                case MovementStep.ConfirmMovement:
                    _session.HandleHexInConfirmStep(hex);
                    break;
                case MovementStep.ConfirmMovementAttack:
                    _session.HandlePendingHexSelection(hex);
                    break;
            }
        }
    }

    public void HandleFacingSelection(HexDirection direction)
    {
        if (IsPresentationCatchingUp) return;

        lock (_stateLock)
        {
            switch (_session.Step)
            {
                case MovementStep.SelectingDirection:
                    MovementPathController.ConfirmDirection(_session, direction);
                    break;
                case MovementStep.ConfirmMovement:
                    MovementPathController.ConfirmMovement(_session);
                    break;
                case MovementStep.SelectingStandingUpDirection:
                    CompleteStandupAttemptCore(direction);
                    break;
            }
        }
    }

    /// <inheritdoc />
    public bool IsDeclarationOpen => _session.Step == MovementStep.ConfirmMovementAttack;

    /// <inheritdoc />
    public IUnit? DeclarationAttacker => IsDeclarationOpen ? _session.SelectedUnit : null;

    /// <inheritdoc />
    public IUnit? DeclarationTarget => _session.PendingAttack?.Target;

    /// <inheritdoc />
    public IReadOnlyList<PhysicalAttackOptionViewModel> DeclarationOptions =>
        _session.PendingAttack?.Options ?? NoAttackOptions;

    /// <inheritdoc />
    public void CloseDeclaration()
    {
        lock (_stateLock)
        {
            if (!IsDeclarationOpen) return;
            _session.CancelDeclaration();
        }
    }

    public string ActionLabel => !IsActionRequired ? string.Empty : StepActionLabel;

    private string StepActionLabel => _session.Step switch
    {
        MovementStep.SelectingUnit => GetString("Action_SelectUnitToMove"),
        MovementStep.SelectingMovementType => GetString("Action_SelectMovementType"),
        MovementStep.SelectingTargetHex => GetString("Action_SelectTargetHexOrEnemy"),
        MovementStep.SelectingSurface => GetString("Action_SelectSurface"),
        MovementStep.SelectingDirection => GetString("Action_SelectFacingDirection"),
        MovementStep.SelectingStandingUpDirection => GetString("Action_SelectFacingDirection"),
        MovementStep.ConfirmMovement => MovementActionBuilder.ConfirmLabel(
            _session.SelectedPath, _session.SelectedUnit, _session.ViewModel.LocalizationService),
        MovementStep.ConfirmMovementAttack => GetString("Action_ConfirmMovementAttack"),
        _ => string.Empty
    };

    public bool IsActionRequired =>
        this.CanHumanPlayerAct() &&
        _session.Step != MovementStep.Completed;

    public bool CanExecutePlayerAction => !IsPresentationCatchingUp
                                          && _session.Step is MovementStep.ConfirmMovement
                                              or MovementStep.ConfirmMovementAttack;

    public string PlayerActionLabel => _session.Step switch
    {
        MovementStep.ConfirmMovement => GetString("Action_MoveUnit"),
        MovementStep.ConfirmMovementAttack => _session.AttackActionLabel,
        _ => string.Empty
    };

    public MovementStep CurrentMovementStep => _session.Step;

    /// <inheritdoc />
    public bool CanCancelAction => this.CanHumanPlayerAct() && CanExecutePlayerAction;

    public void ExecutePlayerAction()
    {
        if (IsPresentationCatchingUp) return;

        lock (_stateLock)
        {
            switch (_session.Step)
            {
                case MovementStep.ConfirmMovement:
                    MovementPathController.ConfirmMovement(_session);
                    break;
                case MovementStep.ConfirmMovementAttack:
                    ConfirmMovementAttackCore();
                    break;
            }
        }
    }

    /// <inheritdoc />
    public void CancelAction()
    {
        if (!this.CanHumanPlayerAct()) return;

        lock (_stateLock)
        {
            switch (_session.Step)
            {
                case MovementStep.ConfirmMovement when _session.IsPostStandupMovement:
                    // The standup is committed and the unit stays locked, so only the unsubmitted
                    // path is discarded before returning to target selection.
                    MovementRecoveryController.CancelPostStandupMove(_session);
                    break;
                case MovementStep.ConfirmMovement:
                    MovementUnitSelectionController.Reset(_session);
                    break;
                case MovementStep.ConfirmMovementAttack:
                    _session.CancelDeclaration();
                    break;
            }
        }
    }

    // TODO that should be a part of UnitPresentationExtensions
    public IEnumerable<StateAction> GetAvailableActions()
    {
        if (IsPresentationCatchingUp) return [];

        lock (_stateLock)
        {
            return MovementActionBuilder.Build(
                _session.Step,
                _session.ViewModel.LocalizationService,
                _session.SelectedUnit,
                _session.Game,
                () => _session.AttackActionLabel,
                ExecutePlayerAction,
                StayProne,
                HandleMovementTypeSelection,
                AttemptStandup,
                HandleProneFacingChange);
        }
    }

    #region Charge and DFA declarations

    public void ConfirmMovementAttack()
    {
        lock (_stateLock)
        {
            ConfirmMovementAttackCore();
        }
    }

    private void ConfirmMovementAttackCore() => _session.ConfirmDeclaration();

    #endregion

    #region Stand-up and fall recovery

    public void AttemptStandup(MovementType movementType)
    {
        lock (_stateLock)
        {
            MovementRecoveryController.AttemptStandup(_session, movementType);
        }
    }

    public void CompleteStandupAttempt(HexDirection direction)
    {
        lock (_stateLock)
        {
            CompleteStandupAttemptCore(direction);
        }
    }

    private void CompleteStandupAttemptCore(HexDirection direction) =>
        MovementRecoveryController.CompleteStandupAttempt(_session, direction);

    private void HandleProneFacingChange(IUnit mech)
    {
        lock (_stateLock)
        {
            MovementRecoveryController.HandleProneFacingChange(_session, mech);
        }
    }

    public void ResumeMovementAfterStandup(Guid unitId)
    {
        lock (_stateLock)
        {
            MovementRecoveryController.ResumeAfterStandup(_session, unitId);
        }
    }

    public void ResumeMovementAfterFall(Guid unitId)
    {
        lock (_stateLock)
        {
            MovementRecoveryController.ResumeAfterFall(_session, unitId);
        }
    }

    #endregion

    private string GetString(string key) => _session.ViewModel.LocalizationService.GetString(key);

    private void StayProne() => HandleMovementTypeSelection(MovementType.StandingStill);
}
