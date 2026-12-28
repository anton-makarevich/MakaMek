using Sanet.MakaMek.Core.Models.Game;
using Sanet.MakaMek.Core.Models.Game.Phases;
using Sanet.MakaMek.Core.Models.Units;
using Sanet.MakaMek.Core.Models.Units.Components.Weapons;
using Sanet.MakaMek.Map.Models;
using Sanet.MakaMek.Presentation.ViewModels;
using Sanet.MakaMek.Presentation.ViewModels.Wrappers;

namespace Sanet.MakaMek.Presentation.UiStates;

public class WeaponsAttackState : IUiState, ICombatSelectionRoles
{
    private readonly BattleMapViewModel _viewModel;
    private readonly Lock _stateLock = new();
    private readonly WeaponRangeHighlighter _rangeHighlighter;
    private readonly WeaponSelectionPresenter _presenter;
    private readonly WeaponsConfigurationController _configuration;

    public IClientGame Game { get; }

    /// <inheritdoc />
    public bool IsPresentationCatchingUp => _viewModel.IsPresentationCatchingUp;

    public WeaponsAttackStep CurrentStep { get; private set; } = WeaponsAttackStep.SelectingUnit;

    public string ActionLabel => CurrentStep switch
    {
        WeaponsAttackStep.SelectingUnit => _viewModel.LocalizationService.GetString("Action_SelectUnitToFire"),
        WeaponsAttackStep.ActionSelection => _viewModel.LocalizationService.GetString("Action_SelectAction"),
        WeaponsAttackStep.WeaponsConfiguration => _viewModel.LocalizationService.GetString("Action_ConfigureWeapons"),
        WeaponsAttackStep.TargetSelection => _viewModel.LocalizationService.GetString("Action_SelectTarget"),
        _ => string.Empty
    };

    public bool IsActionRequired => this.CanHumanPlayerAct();

    public bool CanExecutePlayerAction =>
        this.CanHumanPlayerAct()
        && CurrentStep is WeaponsAttackStep.ActionSelection or WeaponsAttackStep.TargetSelection;

    /// <inheritdoc />
    public bool CanCancelAction => CanExecutePlayerAction;

    public string PlayerActionLabel
    {
        get
        {
            if (!IsActionRequired) return string.Empty;
            return CurrentStep switch
            {
                WeaponsAttackStep.ActionSelection => _viewModel.LocalizationService.GetString("Action_SkipAttack"),
                WeaponsAttackStep.TargetSelection => Attacker?.WeaponAttackState.SelectedWeapons.Any() == true
                    ? _viewModel.LocalizationService.GetString("Action_DeclareAttack")
                    : _viewModel.LocalizationService.GetString("Action_SkipAttack"),
                _ => string.Empty
            };
        }
    }

    public void ExecutePlayerAction() => ConfirmWeaponSelections();

    /// <inheritdoc />
    public void CancelAction()
    {
        if (!CanCancelAction) return;

        switch (CurrentStep)
        {
            case WeaponsAttackStep.ActionSelection:
                // Drop the attacker and return to unit selection without submitting a Skip.
                ResetUnitSelection();
                break;
            case WeaponsAttackStep.TargetSelection:
                // Keep the attacker but discard the pending target and weapon selections.
                CancelTargetSelection();
                break;
        }
    }

    internal WeaponsAttackState(
        BattleMapViewModel viewModel,
        WeaponRangeHighlighter rangeHighlighter,
        WeaponSelectionPresenter presenter,
        WeaponsConfigurationController configuration)
    {
        Game = viewModel.Game! ?? throw new InvalidOperationException("Game is not client game");
        _viewModel = viewModel;
        _rangeHighlighter = rangeHighlighter;
        _presenter = presenter;
        _configuration = configuration;
        if (viewModel.TransitionPhaseStepState?.ActivePlayer == null)
        {
            throw new InvalidOperationException("Active player is null");
        }
    }

    public IUnit? SelectedUnit
    {
        get => CurrentStep == WeaponsAttackStep.TargetSelection ? SelectedTarget : Attacker;
        private set
        {
            lock (_stateLock)
            {
                var outcome = CurrentStep.DecideWeaponsAttackSelection(value,
                    this.CanHumanPlayerAct(),
                    Game.PhaseStepState?.ActivePlayer.Id,
                    _rangeHighlighter.WeaponRanges.Values,
                    AttackerCanTarget);
                switch (outcome)
                {
                    case WeaponsAttackSelectionOutcome.Ignore:
                        return;
                    case WeaponsAttackSelectionOutcome.SelectAttacker:
                        ApplyAttackerSelection(value!);
                        break;
                    case WeaponsAttackSelectionOutcome.SelectTarget:
                        ApplyTargetSelection(value!);
                        break;
                }

                _viewModel.NotifyStateChanged();
            }
        }
    }

    private void ApplyAttackerSelection(IUnit unit)
    {
        Attacker = unit;
        _presenter.Rebuild(unit, HandleWeaponSelection, HandleAimedShotRequest);
        CurrentStep = WeaponsAttackStep.ActionSelection;

        if (unit.CanFireWeapons)
        {
            // Highlight weapon ranges for the newly selected unit
            HighlightWeaponRanges();
        }
    }

    private void ApplyTargetSelection(IUnit unit)
    {
        CurrentStep = WeaponsAttackStep.TargetSelection;
        SelectedTarget = unit;
        _presenter.Update(Attacker, unit, _rangeHighlighter);
        _viewModel.IsWeaponSelectionVisible = true;
    }

    public void HandleUnitSelectionFromList(IUnit? unit)
    {
        SelectedUnit = unit;
    }

    public void HandleHexSelection(Hex hex)
    {
        // Handle cancellation when a direction selector is shown (torso rotation step)
        if (CurrentStep == WeaponsAttackStep.WeaponsConfiguration)
        {
            CancelTorsoRotation();
            return;
        }

        if (CurrentStep == WeaponsAttackStep.TargetSelection)
        {
            // Cancel target selection if clicked outside weapon range (non-highlighted hex)
            if (!_rangeHighlighter.IsHexInRange(hex.Coordinates))
            {
                CancelTargetSelection();
                return;
            }
        }

        HandleUnitSelectionFromHex(hex);
    }

    private void HandleUnitSelectionFromHex(Hex hex)
    {
        if (!this.CanHumanPlayerAct()) return;

        lock (_stateLock)
        {
            if (CurrentStep is WeaponsAttackStep.SelectingUnit or WeaponsAttackStep.ActionSelection)
            {
                // Two units can share a hex after a blocked domino displacement. Pick the friendly
                // candidate for attacker selection, then fall back to an enemy for direct targeting.
                var friendly = FindUnitOnHex(hex, friendly: true);
                if (friendly != null)
                {
                    SelectAttackerFromHex(friendly);
                    return;
                }

                if (CurrentStep == WeaponsAttackStep.ActionSelection
                    && TrySelectTargetFromHex(FindUnitOnHex(hex, friendly: false)))
                {
                    _viewModel.NotifyStateChanged();
                }

                return;
            }

            if (CurrentStep == WeaponsAttackStep.TargetSelection)
            {
                if (TrySelectTargetFromHex(FindUnitOnHex(hex, friendly: false)))
                    _viewModel.NotifyStateChanged();
                return;
            }

            _viewModel.NotifyStateChanged();
        }
    }

    private IUnit? FindUnitOnHex(Hex hex, bool friendly)
    {
        var activePlayerId = Game.PhaseStepState?.ActivePlayer.Id;

        return _viewModel.Units.FirstOrDefault(unit =>
            unit.Position?.Coordinates == hex.Coordinates
            && (friendly
                ? unit.Owner?.Id == activePlayerId
                : unit.Owner?.Id != activePlayerId));
    }

    /// <summary>
    /// Replaces the attacker with the unit under the cursor, dropping the previous attacker's
    /// selections and highlights first.
    /// </summary>
    private void SelectAttackerFromHex(IUnit unit)
    {
        if (unit.Owner != Game.PhaseStepState?.ActivePlayer
            || unit.HasFinishedPhaseAction(PhaseNames.WeaponsAttack))
            return;

        if (Attacker is not null)
        {
            _rangeHighlighter.Clear();
            ResetUnitSelection();
        }

        SelectedUnit = unit;
    }

    /// <summary>
    /// Selects the enemy under the cursor when it is a valid target in the current step.
    /// </summary>
    private bool TrySelectTargetFromHex(IUnit? unit)
    {
        if (unit == null) return false;

        var outcome = CurrentStep.DecideWeaponsAttackSelection(
            unit,
            this.CanHumanPlayerAct(),
            Game.PhaseStepState?.ActivePlayer.Id,
            _rangeHighlighter.WeaponRanges.Values,
            AttackerCanTarget);
        if (outcome != WeaponsAttackSelectionOutcome.SelectTarget) return false;

        SelectedUnit = unit;
        return true;
    }

    public void HandleFacingSelection(HexDirection direction)
    {
        if (!this.CanHumanPlayerAct()) return;
        if (CurrentStep != WeaponsAttackStep.WeaponsConfiguration
            || Attacker == null
            || !_configuration.CanRotateTo(direction)) return;

        lock (_stateLock)
        {
            _configuration.ApplyTorsoRotation(Attacker, direction);

            // Return to action selection after rotation
            CurrentStep = WeaponsAttackStep.ActionSelection;
            _viewModel.NotifyStateChanged();
        }
    }

    public void HandleTorsoRotation(Guid unitId)
    {
        if (Attacker?.Id != unitId) return;
        _rangeHighlighter.Clear();
        HighlightWeaponRanges();
    }

    private void ResetUnitSelection()
    {
        lock (_stateLock)
        {
            SelectedTarget = null;
            Attacker?.WeaponAttackState.ClearAllWeaponTargets();
            Attacker = null;
            _rangeHighlighter.Clear();
            _presenter.Clear();
            CurrentStep = WeaponsAttackStep.SelectingUnit;
            _viewModel.NotifyStateChanged();
        }
    }

    private void CancelTorsoRotation()
    {
        if (CurrentStep != WeaponsAttackStep.WeaponsConfiguration) return;

        // Hide the direction selector
        _configuration.HideDirectionSelector();

        // Return to an action selection step
        CurrentStep = WeaponsAttackStep.ActionSelection;
        _viewModel.NotifyStateChanged();
    }

    private void CancelTargetSelection()
    {
        lock (_stateLock)
        {
            if (CurrentStep != WeaponsAttackStep.TargetSelection) return;

            // Clear target and weapon selections
            Attacker?.WeaponAttackState.ClearAllWeaponTargets();
            SelectedTarget = null;
            _presenter.ResetSelections();
            _viewModel.IsWeaponSelectionVisible = false;

            // Return to an action selection step
            CurrentStep = WeaponsAttackStep.ActionSelection;
            _viewModel.NotifyStateChanged();
        }
    }

    public IEnumerable<StateAction> GetAvailableActions()
    {
        if (Attacker is not { } attacker)
            return [];

        var capturedAttacker = attacker;
        var capturedStep = CurrentStep;
        return WeaponsAttackActionBuilder.Build(
            capturedStep,
            hasAttacker: true,
            attackerIsImmobile: attacker.IsImmobile,
            canFireWeapons: attacker.CanFireWeapons,
            turnTorsoLabel: _viewModel.LocalizationService.GetString("Action_TurnTorso"),
            selectTargetLabel: _viewModel.LocalizationService.GetString("Action_SelectTarget"),
            // A menu can retain the actions it built before the catch-up started; guard each
            // callback so a stale button cannot move the workflow to a phase the player cannot see.
            turnTorso: () => OpenTorsoRotationIfEligible(capturedAttacker, capturedStep),
            selectTarget: () => ChangeStepIfEligible(capturedAttacker, capturedStep, WeaponsAttackStep.TargetSelection),
            state: this);
    }

    private bool IsActionStillEligible(IUnit capturedAttacker, WeaponsAttackStep capturedStep) =>
        this.CanHumanPlayerAct()
        && CurrentStep == capturedStep
        && ReferenceEquals(Attacker, capturedAttacker);

    private void OpenTorsoRotationIfEligible(IUnit capturedAttacker, WeaponsAttackStep capturedStep)
    {
        if (!IsActionStillEligible(capturedAttacker, capturedStep)) return;

        _configuration.GetTorsoRotationAction(capturedAttacker, () =>
            ChangeStepIfEligible(capturedAttacker, capturedStep, WeaponsAttackStep.WeaponsConfiguration))?.Invoke();
    }

    private void ChangeStepIfEligible(
        IUnit capturedAttacker,
        WeaponsAttackStep capturedStep,
        WeaponsAttackStep nextStep)
    {
        if (!IsActionStillEligible(capturedAttacker, capturedStep)) return;

        CurrentStep = nextStep;
        _viewModel.NotifyStateChanged();
    }

    private void HighlightWeaponRanges()
    {
        if (Attacker is not { } attacker) return;
        _rangeHighlighter.Highlight(attacker, Game);
    }

    private void ClearWeaponRangeHighlights() => _rangeHighlighter.Clear();

    /// <summary>
    /// Gets all weapons that can fire at a given hex coordinate
    /// </summary>
    public IReadOnlyList<Weapon> GetWeaponsInRange(HexCoordinates target) =>
        _rangeHighlighter.GetWeaponsInRange(target);

    private bool AttackerCanTarget => Attacker is { CanFireWeapons: true, IsImmobile: false };

    public IUnit? Attacker
    {
        get;
        private set
        {
            field = value;
            _viewModel.NotifySelectedUnitChanged();
        }
    }

    public IUnit? SelectedTarget
    {
        get;
        private set
        {
            field = value;
            UpdateSelectedTargetViewModel();
            _viewModel.NotifySelectedUnitChanged();
        }
    }

    public IUnit? PrimaryTarget => Attacker?.WeaponAttackState.PrimaryTarget;

    public IEnumerable<WeaponSelectionViewModel> WeaponSelectionItems => _presenter.Items;

    private void HandleWeaponSelection(Weapon weapon, bool selected)
    {
        if (SelectedTarget == null || Attacker == null)
            return;

        if (!selected)
        {
            Attacker.WeaponAttackState.RemoveWeaponTarget(weapon, Attacker);
        }
        else
        {
            Attacker.WeaponAttackState.SetWeaponTarget(weapon, SelectedTarget, Attacker);
        }

        _presenter.Update(Attacker, SelectedTarget, _rangeHighlighter);
        UpdateSelectedTargetViewModel();
        _viewModel.NotifyStateChanged();
    }

    private void HandleAimedShotRequest(WeaponSelectionViewModel weaponVm) =>
        _presenter.ShowAimedShotSelector(weaponVm);

    private void HandleSetPrimaryTarget(IUnit target)
    {
        if (Attacker == null) return;

        Attacker.WeaponAttackState.SetPrimaryTarget(target);
        UpdateSelectedTargetViewModel();
        _presenter.Update(Attacker, SelectedTarget, _rangeHighlighter);
        _viewModel.NotifyStateChanged();
    }

    private void UpdateSelectedTargetViewModel() =>
        _presenter.UpdateSelectedTarget(Attacker, SelectedTarget, HandleSetPrimaryTarget);

    public void ConfirmWeaponSelections()
    {
        // A retained action button can still be on screen when the catch-up starts, and the overlay
        // calls this directly instead of going through ExecutePlayerAction. Refuse it like every
        // other input so the attack cannot be submitted for a phase the player cannot see yet.
        if (!CanExecutePlayerAction)
            return;

        if (Attacker is not { } attacker)
            return;

        Game.SubmitWeaponAttack(attacker, _presenter.GetAimedShotTarget);

        // Reset state after sending command
        ClearWeaponRangeHighlights();
        attacker.WeaponAttackState.ClearAllWeaponTargets();
        SelectedTarget = null;
        Attacker = null;
        _viewModel.IsWeaponSelectionVisible = false;

        // Clear the weapon view models
        _presenter.Clear();

        CurrentStep = WeaponsAttackStep.SelectingUnit;
        _viewModel.NotifyStateChanged();
    }
}

