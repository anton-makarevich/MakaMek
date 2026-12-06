using Sanet.MakaMek.Core.Data.Game.Commands.Client;
using Sanet.MakaMek.Core.Data.Game.Commands.Client.Builders;
using Sanet.MakaMek.Core.Data.Game.Mechanics.PhysicalAttacks;
using Sanet.MakaMek.Core.Models.Game;
using Sanet.MakaMek.Core.Models.Game.Mechanics.Movement;
using Sanet.MakaMek.Core.Models.Map;
using Sanet.MakaMek.Core.Models.Units;
using Sanet.MakaMek.Core.Models.Units.Mechs;
using Sanet.MakaMek.Map.Data;
using Sanet.MakaMek.Map.Models;
using Sanet.MakaMek.Map.Models.Highlights;
using Sanet.MakaMek.Presentation.Models.Logger;
using Sanet.MakaMek.Presentation.ViewModels;
using Sanet.MakaMek.Presentation.ViewModels.Wrappers;

namespace Sanet.MakaMek.Presentation.UiStates;

public class MovementState : IUiState, IPhysicalAttackDeclarationState
{
    private static readonly IReadOnlyList<PhysicalAttackOptionViewModel> NoAttackOptions = [];

    private readonly BattleMapViewModel _viewModel;
    private readonly Lock _stateLock = new();
    private readonly MoveUnitCommandBuilder _builder;
    private readonly MovementBoard _board;
    private readonly MovementAttackCoordinator _attacks;

    private IUnit? _selectedUnit;
    private ReachableArea? _reachabilityData;
    private Dictionary<HexDirection, MovementPath> _possibleDirections = [];
    private bool _isPostStandupMovement;
    private MovementPath? _selectedPath;
    private Guid? _deferredMovementUnitId;
    private MovementStep _step = MovementStep.SelectingUnit;

    // The surface and facing steps need the hex they were opened for; nothing else does.
    private HexCoordinates? _targetHex;
    private IReadOnlyList<HexReachabilityData> _availableSurfaces = [];

    private IReadOnlyDictionary<IUnit, MovementAttackCandidate> _movementAttackCandidates =
        new Dictionary<IUnit, MovementAttackCandidate>();

    private MovementAttackDeclaration? _pendingAttack;

    public MovementState(
        BattleMapViewModel viewModel,
        PhaseStepState? phaseState,
        MovementAttackCoordinator attacks)
    {
        _viewModel = viewModel;
        _attacks = attacks;
        if (_viewModel.Game == null)
        {
            throw new InvalidOperationException("Game is null");
        }

        // The snapshot that selected this state must also supply the player: while a queued phase
        // change is catching up, the live step can already belong to another phase. Callers that do
        // not supply a snapshot fall back to the view model's presented state.
        if ((phaseState ?? _viewModel.TransitionPhaseStepState)?.ActivePlayer is not { } activePlayer)
        {
            throw new InvalidOperationException("Active player is null");
        }

        _builder = new MoveUnitCommandBuilder(_viewModel.Game.Id, activePlayer.Id);

        // Get hexes with enemy units - these will be excluded from pathfinding
        var prohibitedHexes = _viewModel.Units
            .Where(u => u.Owner?.Id != activePlayer.Id && u.Position != null)
            .Select(u => u.Position!.Coordinates)
            .ToHashSet();

        var friendlyUnitsCoordinates = _viewModel.Units
            .Where(u => u.Owner?.Id == activePlayer.Id && u.Position != null)
            .Select(u => u.Position!.Coordinates)
            .ToHashSet();

        _board = new MovementBoard(prohibitedHexes, friendlyUnitsCoordinates);
    }

    public IClientGame? Game => _viewModel.Game;

    /// <summary>
    /// The battlefield snapshot the state was created with. Immutable: the state never mutates it.
    /// </summary>
    internal MovementBoard Board => _board;

    /// <inheritdoc />
    public bool IsPresentationCatchingUp => _viewModel.IsPresentationCatchingUp;

    public IUnit? SelectedUnit
    {
        get => _selectedUnit;
        internal set => ApplySelectedUnit(value);
    }

    public bool CanSelectUnit(IUnit? unit)
    {
        if (_deferredMovementUnitId is not { } lockedId) return true;
        if (unit == null) return true;
        return unit.Id == lockedId;
    }

    public void HandleUnitSelectionFromList(IUnit? unit)
    {
        if (unit != null && _selectedUnit != null && _selectedUnit != unit)
        {
            ResetUnitSelection();
        }

        SelectedUnit = unit;
    }

    public void HandleMovementTypeSelection(MovementType movementType)
    {
        lock (_stateLock)
        {
            if (_step == MovementStep.SelectingMovementType)
                SelectMovementType(movementType);
        }
    }

    public void HandleHexSelection(Hex hex)
    {
        if (IsPresentationCatchingUp) return;

        if (_pendingAttack != null)
        {
            lock (_stateLock)
            {
                HandlePendingMovementAttackHexSelection(hex);
            }
            return;
        }

        if (HandleUnitSelectionFromHex(hex)) return;

        lock (_stateLock)
        {
            switch (_step)
            {
                case MovementStep.SelectingTargetHex:
                case MovementStep.SelectingDirection:
                    HandleTargetHexSelection(hex);
                    break;
                case MovementStep.ConfirmMovement:
                    HandleHexSelectionInConfirmStep(hex);
                    break;
                case MovementStep.ConfirmMovementAttack:
                    HandlePendingMovementAttackHexSelection(hex);
                    break;
            }
        }
    }

    public void HandleFacingSelection(HexDirection direction)
    {
        if (IsPresentationCatchingUp) return;

        lock (_stateLock)
        {
            switch (_step)
            {
                case MovementStep.SelectingDirection:
                    ConfirmDirection(direction);
                    break;
                case MovementStep.ConfirmMovement:
                    ConfirmMovement();
                    break;
                case MovementStep.SelectingStandingUpDirection:
                    CompleteStandupAttempt(direction);
                    break;
            }
        }
    }

    /// <inheritdoc />
    public bool IsDeclarationOpen => _step == MovementStep.ConfirmMovementAttack;

    /// <inheritdoc />
    public IUnit? DeclarationAttacker => IsDeclarationOpen ? _selectedUnit : null;

    /// <inheritdoc />
    public IUnit? DeclarationTarget => _pendingAttack?.Target;

    /// <inheritdoc />
    public IReadOnlyList<PhysicalAttackOptionViewModel> DeclarationOptions =>
        _pendingAttack?.Options ?? NoAttackOptions;

    /// <inheritdoc />
    public void CloseDeclaration()
    {
        lock (_stateLock)
        {
            if (!IsDeclarationOpen) return;
            CancelPendingMovementAttack();
        }
    }

    public string ActionLabel => !IsActionRequired ? string.Empty : StepActionLabel;

    private string StepActionLabel => _step switch
    {
        MovementStep.SelectingUnit => GetString("Action_SelectUnitToMove"),
        MovementStep.SelectingMovementType => GetString("Action_SelectMovementType"),
        MovementStep.SelectingTargetHex => GetString("Action_SelectTargetHexOrEnemy"),
        MovementStep.SelectingSurface => GetString("Action_SelectSurface"),
        MovementStep.SelectingDirection => GetString("Action_SelectFacingDirection"),
        MovementStep.SelectingStandingUpDirection => GetString("Action_SelectFacingDirection"),
        MovementStep.ConfirmMovement => ConfirmMovementActionLabel,
        MovementStep.ConfirmMovementAttack => GetString("Action_ConfirmMovementAttack"),
        _ => string.Empty
    };

    private string ConfirmMovementActionLabel
    {
        get
        {
            var remainingMp = GetRemainingMovementPoints();
            var movementType = _selectedPath?.MovementType;

            // Check if we can continue movement (walk/run with remaining MPs)
            if (movementType is MovementType.Walk or MovementType.Run && remainingMp > 0)
            {
                return GetString("Action_ConfirmOrSelectNextHex");
            }

            // No more movement possible, just confirm
            return GetString("Action_ConfirmMovement");
        }
    }

    public bool IsActionRequired =>
        this.CanHumanPlayerAct() &&
        _step != MovementStep.Completed;

    public bool CanExecutePlayerAction => !IsPresentationCatchingUp
                                          && _step is MovementStep.ConfirmMovement
                                              or MovementStep.ConfirmMovementAttack;

    public string PlayerActionLabel => _step switch
    {
        MovementStep.ConfirmMovement => _viewModel.LocalizationService.GetString("Action_MoveUnit"),
        MovementStep.ConfirmMovementAttack => GetMovementAttackActionLabel(),
        _ => string.Empty
    };

    public MovementStep CurrentMovementStep => _step;

    public void ExecutePlayerAction()
    {
        if (IsPresentationCatchingUp) return;

        lock (_stateLock)
        {
            switch (_step)
            {
                case MovementStep.ConfirmMovement:
                    ConfirmMovement();
                    break;
                case MovementStep.ConfirmMovementAttack:
                    ConfirmMovementAttack();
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
            if (_step == MovementStep.ConfirmMovementAttack)
            {
                return
                [
                    new StateAction(GetMovementAttackActionLabel(), true, ExecutePlayerAction)
                ];
            }

            if (_step != MovementStep.SelectingMovementType || _selectedUnit == null)
                return [];

            if (_selectedUnit is Mech { IsProne: true } mech
                && _viewModel.Game is { } game)
            {
                // Post-fall: MovementTaken being non-null means the unit was already moving when it fell.
                // Lock the standup to the originally declared movement type
                return mech.MovementTaken != null
                    ? MovementActionBuilder.BuildLockedProne(
                        _viewModel.LocalizationService, game, mech,
                        StayProne, AttemptStandup, HandleProneFacingChange)
                    : MovementActionBuilder.BuildStartOfPhaseProne(
                        _viewModel.LocalizationService, game, mech,
                        StayProne, AttemptStandup, HandleProneFacingChange);
            }

            return MovementActionBuilder.BuildNormal(
                _viewModel.LocalizationService, _selectedUnit, _viewModel.Game,
                HandleMovementTypeSelection);
        }
    }

    #region Unit selection

    private void ApplySelectedUnit(IUnit? value)
    {
        lock (_stateLock)
        {
            if (!this.CanHumanPlayerAct()) return;
            // A pending Charge/DFA declaration owns the unit until it is confirmed or cancelled.
            if (_pendingAttack != null) return;

            if (value == null)
            {
                ResetUnitSelection();
                return;
            }

            if (!CanSelectUnit(value)) return;

            if (value.Status == UnitStatus.Destroyed) return;
            if (value.HasMoved && value.Id != _deferredMovementUnitId) return;

            _selectedUnit = value;
            _builder.SetUnit(value);
            _isPostStandupMovement = false;
            TransitionTo(MovementStep.SelectingMovementType);
            _viewModel.NotifySelectedUnitChanged();
        }
    }

    private bool HandleUnitSelectionFromHex(Hex hex)
    {
        var unit = _viewModel.Units.FirstOrDefault(u => u.Position?.Coordinates == hex.Coordinates);
        if (unit == null) return false;

        if (unit == _selectedUnit)
        {
            if (_step != MovementStep.SelectingUnit) return false;
            SelectedUnit = null;
            return true;
        }

        if (unit.Owner?.Id != _viewModel.Game?.PhaseStepState?.ActivePlayer.Id) return false;
        if (!CanSelectUnit(unit)) return false;

        SelectedUnit = null;
        SelectedUnit = unit;
        return true;
    }

    private void ResetUnitSelection()
    {
        if (_isPostStandupMovement) return;
        lock (_stateLock)
        {
            if (_selectedUnit == null) return;
            _selectedUnit = null;
            _builder.Reset();
            ClearPendingMovementAttack();
            _viewModel.HideMovementPath();
            _viewModel.HideDirectionSelector();
            _viewModel.HideSurfaceSelector();
            ClearHighlighting();
            TransitionTo(MovementStep.SelectingUnit);
            _viewModel.NotifySelectedUnitChanged();
        }
    }

    #endregion

    #region Movement type and path selection

    private void SelectMovementType(MovementType movementType)
    {
        if (!this.CanHumanPlayerAct()) return;
        if (_selectedUnit?.Position == null) return;
        if (_step != MovementStep.SelectingMovementType) return;

        if (movementType == MovementType.StandingStill)
        {
            // For standing still, we create an empty movement path
            var path = MovementPath.CreateSingleSegmentPath(_selectedUnit.Position);
            _builder.SetMovementPath(path);
            CompleteMovement();
            return;
        }

        _selectedPath = new MovementPath([
                new PathSegment(_selectedUnit.Position, _selectedUnit.Position, [])],
            movementType);
        HighlightReachableHexes();
        TransitionTo(MovementStep.SelectingTargetHex);
    }

    private void HighlightReachableHexes()
    {
        if (_selectedPath == null) return;
        var movementType = _selectedPath.MovementType;

        ClearHighlighting();

        var remainingMp = GetRemainingMovementPoints();

        if (_selectedUnit != null && _viewModel.Game?.BattleMap is { } battleMap)
        {
            var reachable = MovementPathfinder.ReachableFrom(_selectedUnit, _selectedPath, battleMap, _board);
            _reachabilityData = reachable.Area;

            _viewModel.HighlightCoordinates(
                reachable.Area.AllReachableCoordinates,
                new MovementReachableHighlight(movementType));

            UpdateMovementAttackCandidates(movementType, remainingMp);
        }

        _viewModel.NotifyStateChanged();
    }

    private void ClearHighlighting()
    {
        if (_reachabilityData != null)
            _viewModel.RemoveHighlight<MovementReachableHighlight>(_reachabilityData.Value.AllReachableCoordinates);
        _reachabilityData = null;
        ClearMovementAttackHighlights();
    }

    private int GetRemainingMovementPoints() =>
        MovementPathfinder.RemainingMovementPoints(_selectedUnit, _selectedPath);

    private void HandleTargetHexSelection(Hex hex)
    {
        if (_selectedUnit?.Position == null
            || _selectedPath == null
            || Game == null
            || _reachabilityData == null) return;

        // An enemy hex is never reachable. If it can be legally charged or DFA'd it opens the
        // declaration; an ineligible enemy is ignored instead of cancelling the move.
        if (TryHandleEnemyHex(hex)) return;

        // Reset selection if clicked outside reachable hexes during target hex selection
        // BUT NOT if the unit is in post-standup movement state (must complete declared movement)
        if (!_reachabilityData.Value.IsHexReachable(hex.Coordinates))
        {
            ResetUnitSelection();
            return;
        }

        var availableSurfaces = _reachabilityData.Value
            .GetReachableSurfacesForCoordinate(hex.Coordinates)
            .DistinctBy(s => s.Surface)
            .ToList();

        // If only one surface, proceed directly
        if (availableSurfaces.Count == 1)
        {
            BuildPathsForSurfaceSelection(hex, availableSurfaces[0].Surface);
            return;
        }

        // Multiple surfaces - pause for user selection
        _targetHex = hex.Coordinates;
        _availableSurfaces = availableSurfaces;
        TransitionTo(MovementStep.SelectingSurface);
    }

    private void BuildPathsForSurfaceSelection(Hex hex, HexSurface surface)
    {
        _possibleDirections = MovementPathfinder.PathsToHex(
            Game!, _selectedUnit!, _selectedPath!, _reachabilityData!.Value,
            GetRemainingMovementPoints(), _board, hex.Coordinates, surface);
        _targetHex = hex.Coordinates;
        TransitionTo(MovementStep.SelectingDirection);
    }

    private void HandleSurfaceSelection(HexSurface surface)
    {
        if (_step != MovementStep.SelectingSurface) return;
        if (_targetHex is not { } targetHex) return;

        _possibleDirections = MovementPathfinder.PathsToHex(
            Game!, _selectedUnit!, _selectedPath!, _reachabilityData!.Value,
            GetRemainingMovementPoints(), _board, targetHex, surface);
        TransitionTo(MovementStep.SelectingDirection);
    }

    private void ConfirmDirection(HexDirection direction)
    {
        if (_step != MovementStep.SelectingDirection) return;
        if (!_possibleDirections.TryGetValue(direction, out var path)) return;

        _selectedPath = _selectedPath?.Append(path) ?? path;
        _builder.SetMovementPath(_selectedPath);

        _viewModel.ShowDirectionSelector(path.Destination.Coordinates, [direction]);
        _viewModel.ShowMovementPath(_selectedPath);

        var movementType = _selectedPath.MovementType;
        var remainingMp = GetRemainingMovementPoints();
        TransitionTo(MovementStep.ConfirmMovement);
        if (movementType is MovementType.Walk or MovementType.Run && remainingMp > 0)
        {
            HighlightReachableHexes();
        }
        else
        {
            // Reachability is not recomputed from the new destination (a jump or a path that
            // used every MP), so the candidates and their highlights are stale.
            ClearMovementAttackHighlights();
        }
        _viewModel.NotifyStateChanged();
    }

    private void ConfirmMovement()
    {
        if (_step != MovementStep.ConfirmMovement) return;

        var direction = _viewModel.AvailableDirections?.FirstOrDefault();
        if (direction == null || !_possibleDirections.TryGetValue(direction.Value, out var path))
        {
            // A cancelled movement-attack declaration restores the confirmation step after the
            // direction selector is gone; the path built so far is the move to confirm.
            if (_selectedPath is not { TotalCost: > 0 } pathSoFar) return;
            _builder.SetMovementPath(pathSoFar);
            CompleteMovement();
            return;
        }

        if (_viewModel.MovementPath == null || _viewModel.MovementPath.Last().To != path.Destination)
        {
            if (_selectedUnit?.Position == null) return;
            path = MovementPath.CreateSingleSegmentPath(_selectedUnit.Position);
            _builder.SetMovementPath(path);
        }

        CompleteMovement();
    }

    private void HandleHexSelectionInConfirmStep(Hex hex)
    {
        // An enemy hex can open a Charge/DFA declaration even in the confirmation step.
        if (TryHandleEnemyHex(hex)) return;

        // Reset selection if clicked outside reachable hexes during the confirmation step
        // This matches the behavior in HandleTargetHexSelection and the direction step
        if (_reachabilityData != null && !_reachabilityData.Value.IsHexReachable(hex.Coordinates))
        {
            ResetUnitSelection();
            return;
        }

        if (_selectedPath?.MovementType is not (MovementType.Walk or MovementType.Run)) return;
        if (GetRemainingMovementPoints() <= 0) return;
        HandleTargetHexSelection(hex);
    }

    private void CompleteMovement()
    {
        lock (_stateLock)
        {
            _deferredMovementUnitId = null;
            ClearPendingMovementAttack();

            ClearHighlighting();
            _selectedUnit = null;
            _viewModel.HideMovementPath();
            _viewModel.HideDirectionSelector();
            _viewModel.HideSurfaceSelector();
            _viewModel.NotifySelectedUnitChanged();
            _isPostStandupMovement = false; // Reset post-standup state when movement is completed
            TransitionTo(MovementStep.Completed);

            var command = _builder.Build();
            if (command != null && _viewModel.Game is { } clientGame)
            {
                _builder.Reset();
                clientGame.MoveUnit(command.Value);
            }
        }
    }

    private List<IUnit> GetAllUnits() =>
        Game?.Players.SelectMany(player => player.Units).ToList() ?? [];

    #endregion

    #region Charge and DFA declarations

    private void UpdateMovementAttackCandidates(MovementType movementType, int remainingMp)
    {
        if (Game is not { } game)
        {
            _movementAttackCandidates = new Dictionary<IUnit, MovementAttackCandidate>();
            return;
        }

        _movementAttackCandidates = MovementAttackCoordinator.FindCandidates(
            game, _selectedUnit, _selectedPath, _board, movementType, remainingMp);
        _attacks.Highlight(_movementAttackCandidates, movementType);
    }

    private void ClearMovementAttackHighlights()
    {
        _attacks.ClearHighlights(_movementAttackCandidates);
        _movementAttackCandidates = new Dictionary<IUnit, MovementAttackCandidate>();
    }

    private bool TryHandleEnemyHex(Hex hex)
    {
        if (Game?.PhaseStepState?.ActivePlayer is not { } activePlayer) return false;

        var enemies = _viewModel.Units
            .Where(unit =>
                unit.Position?.Coordinates == hex.Coordinates
                && unit.Owner?.Id != activePlayer.Id)
            .ToList();
        if (enemies.Count == 0) return false;

        // Several enemies can share a hex; prefer the first one that is a legal target.
        foreach (var enemy in enemies)
        {
            if (!_movementAttackCandidates.TryGetValue(enemy, out var candidate)) continue;
            OpenMovementAttackDeclaration(candidate);
            break;
        }

        return true;
    }

    private void HandlePendingMovementAttackHexSelection(Hex hex)
    {
        if (_pendingAttack?.Target is not { } target) return;

        var otherUnit = _viewModel.Units.FirstOrDefault(unit =>
            unit.Position?.Coordinates == hex.Coordinates
            && unit.Id != target.Id);
        if (otherUnit == null) return;

        if (_movementAttackCandidates.TryGetValue(otherUnit, out var candidate))
            OpenMovementAttackDeclaration(candidate);
    }

    private void OpenMovementAttackDeclaration(MovementAttackCandidate candidate)
    {
        if (_selectedUnit == null
            || _selectedUnit.Pilot is null
            || _selectedPath == null
            || _selectedPath.Destination.Coordinates != candidate.Path.Start.Coordinates
            || Game is not { } game
            || game.BattleMap is not { } map) return;

        var path = _selectedPath.Append(candidate.Path);
        var declaration = candidate.Declaration;
        var stopPosition = path.GetStopPosition(declaration) ?? path.Destination;
        if (declaration.AttackType == PhysicalAttackType.DFA)
        {
            // Mirror BaseGame.OnMoveUnit: the attacker waits airborne above the approach hex.
            stopPosition = stopPosition with
            {
                AirborneLevel = map.GetDfaAirborneBaseLevel(
                    stopPosition,
                    path.Destination,
                    game.RulesProvider.GetDfaAirborneBaseOffset())
            };
        }

        var scenario = PhysicalAttackScenario.ForPreview(
            _selectedUnit,
            candidate.Target,
            declaration.AttackType,
            stopPosition,
            path.MovementType,
            candidate.Target.MovementTaken?.HexesTraveled ?? 0);
        var breakdown = game.PhysicalAttackCalculator.GetMovementAttackModifierBreakdown(scenario, map);
        var descriptionLines = _attacks.BuildDescription(game, _selectedUnit, candidate.Target, declaration);
        var option = new PhysicalAttackOptionViewModel(
            declaration.AttackType,
            [],
            true,
            null,
            breakdown.Total,
            breakdown,
            (_, _) => { },
            _viewModel.LocalizationService,
            descriptionLines);

        _pendingAttack = new MovementAttackDeclaration(candidate.Target, path, declaration, [option]);

        _viewModel.HideDirectionSelector();
        _viewModel.HideSurfaceSelector();
        _viewModel.ShowMovementPath(path);
        TransitionTo(MovementStep.ConfirmMovementAttack);
    }

    private void ClearPendingMovementAttack() => _pendingAttack = null;

    private void ConfirmMovementAttack()
    {
        if (!this.CanHumanPlayerAct()) return;

        if (_selectedUnit == null
            || _pendingAttack is not { } pending
            || Game is not { } game
            || game.BattleMap is not { } map)
        {
            CancelPendingMovementAttack();
            return;
        }

        var validation = game.MovementAttackValidator.Validate(
            _selectedUnit,
            pending.Path.ToData(),
            pending.Path.MovementType,
            pending.Declaration,
            GetAllUnits(),
            map);
        if (!validation.IsValid)
        {
            CancelPendingMovementAttack();
            return;
        }

        _builder.SetMovementPath(pending.Path);
        _builder.SetMovementAttackTarget(pending.Target);
        CompleteMovement();
    }

    private void CancelPendingMovementAttack()
    {
        ClearPendingMovementAttack();
        _viewModel.ShowMovementPath(_selectedPath);

        if (_selectedPath is { TotalCost: > 0 })
        {
            // The partial move is still active. Restore the confirmation step together with the
            // single-direction selector it showed before the declaration opened. The declaration
            // can be opened from a direction selection for a different, unconfirmed hex, so the
            // dictionary must only hold the partial move: a stale entry for another hex would make
            // the confirmation replace the partial move with a standing-still path.
            _possibleDirections = new Dictionary<HexDirection, MovementPath>
            {
                [_selectedPath.Destination.Facing] = _selectedPath
            };
            _viewModel.ShowDirectionSelector(
                _selectedPath.Destination.Coordinates,
                [_selectedPath.Destination.Facing]);
            TransitionTo(MovementStep.ConfirmMovement);
        }
        else
        {
            TransitionTo(MovementStep.SelectingTargetHex);
        }

        HighlightReachableHexes();
    }

    private string GetMovementAttackActionLabel() =>
        _attacks.GetActionLabel(_pendingAttack?.Declaration.AttackType);

    #endregion

    #region Stand-up and fall recovery

    public void AttemptStandup(MovementType movementType)
    {
        lock (_stateLock)
        {
            if (_viewModel.Game?.PhaseStepState?.ActivePlayer == null) return;
            if (_selectedUnit?.Position == null) return;

            // Set the selected movement type for later use
            _selectedPath = new MovementPath([
                    new PathSegment(_selectedUnit.Position, _selectedUnit.Position, [])],
                movementType);
            // Ensure the builder has the unit and movement type set
            _builder.SetUnit(_selectedUnit);
            _builder.SetMovementPath(_selectedPath);

            TransitionTo(MovementStep.SelectingStandingUpDirection);
            _viewModel.ShowDirectionSelector(_selectedUnit.Position.Coordinates, Enum.GetValues<HexDirection>());
            _viewModel.NotifyStateChanged();
        }
    }

    public void CompleteStandupAttempt(HexDirection direction)
    {
        lock (_stateLock)
        {
            if (_viewModel.Game?.PhaseStepState?.ActivePlayer == null) return;
            if (_selectedUnit?.Position == null) return;
            if (_selectedPath == null) return;

            // Create a standup command with the selected direction
            var standupCommand = new TryStandupCommand
            {
                GameOriginId = _viewModel.Game.Id,
                UnitId = _selectedUnit.Id,
                PlayerId = _viewModel.Game.PhaseStepState.Value.ActivePlayer.Id,
                NewFacing = direction,
                MovementTypeAfterStandup = _selectedPath.MovementType
            };

            // Hide the selectors; the movement path context is kept so that a fall from
            // this failed standup attempt can resume movement (see ResumeMovementAfterFall)
            _viewModel.HideDirectionSelector();
            _viewModel.HideSurfaceSelector();
            _viewModel.NotifyStateChanged();

            // Publish the command
            _viewModel.Game.TryStandupUnit(standupCommand);
        }
    }

    public void HandleProneFacingChange(Mech mech)
    {
        if (_viewModel.Game?.PhaseStepState?.ActivePlayer == null) return;
        if (mech.Position == null || !mech.IsProne) return;

        var movementPoints = mech.GetMovementPoints(MovementType.Walk);

        // Calculate maximum rotation steps based on available movement points
        var maxRotateSteps = Math.Min(3, movementPoints);

        // Reset possible directions
        _possibleDirections = [];

        if (mech.Facing == null) return;

        _selectedPath = new MovementPath([
                new PathSegment(mech.Position, mech.Position, [])],
            MovementType.Walk);
        _builder.SetMovementPath(_selectedPath);
        _possibleDirections = MovementPathfinder.ProneRotationPaths(mech, maxRotateSteps);

        _targetHex = mech.Position.Coordinates;
        TransitionTo(MovementStep.SelectingDirection);
    }

    public void ResumeMovementAfterStandup(Guid unitId)
    {
        lock (_stateLock)
        {
            // Fallback: if _selectedUnit is null (e.g., cleared during phase change),
            // try to find the unit from the view model
            if (_selectedUnit == null || _selectedUnit.Id != unitId)
            {
                var stoodUpUnit = _viewModel.Units.FirstOrDefault(u => u.Id == unitId);
                if (stoodUpUnit == null)
                {
                    Game?.Logger.LogResumeMovementAfterStandupUnitNotFound(unitId);
                    return;
                }
                _selectedUnit = stoodUpUnit;
                _builder.SetUnit(stoodUpUnit);
            }

            // Check if the unit is no longer prone (standup was successful)
            if (_selectedPath == null ||
                _selectedUnit is not Mech { IsProne: false, Position: not null } mech) return;

            if (mech.GetMovementPoints(_selectedPath.MovementType) < 1)
            {
                // No more movement possible, just confirm
                CompleteMovement();
                return;
            }

            _isPostStandupMovement = true; // Mark that this unit is in post-standup movement state
            _selectedPath = new MovementPath([
                    new PathSegment(mech.Position, mech.Position, [])],
                _selectedPath.MovementType);
            _builder.SetMovementPath(_selectedPath);
            HighlightReachableHexes();
            TransitionTo(MovementStep.SelectingTargetHex);
        }
    }

    public void ResumeMovementAfterFall(Guid unitId)
    {
        lock (_stateLock)
        {
            if (!TryAdoptFallenUnit(unitId)) return;

            if (_selectedUnit is not Mech mech)
            {
                Game?.Logger.LogResumeMovementAfterFallNotMech(unitId);
                return;
            }

            if (mech.Position == null || !mech.IsProne)
            {
                CompleteMovementAfterFailedFall(mech, unitId);
                return;
            }

            _selectedPath = RebuildPathAtCurrentPosition(mech, unitId);

            if (!mech.CanStandup())
            {
                _builder.SetUnit(_selectedUnit);
                _builder.SetMovementPath(_selectedPath);
                CompleteMovement();
                return;
            }

            _deferredMovementUnitId = unitId;

            TransitionTo(MovementStep.SelectingMovementType);
            _viewModel.NotifySelectedUnitChanged();
        }
    }

    private bool TryAdoptFallenUnit(Guid unitId)
    {
        var activePlayerId = Game?.PhaseStepState?.ActivePlayer.Id;

        if (_selectedUnit == null)
        {
            var fallenUnit = _viewModel.Units.FirstOrDefault(u => u.Id == unitId);
            if (fallenUnit == null)
            {
                Game?.Logger.LogResumeMovementAfterFallUnitNotFound(unitId);
                return false;
            }

            if (fallenUnit.Owner?.Id != activePlayerId)
            {
                Game?.Logger.LogResumeMovementAfterFallUnitNotControlled(unitId);
                return false;
            }

            _selectedUnit = fallenUnit;
            _builder.SetUnit(fallenUnit);
        }
        else if (_selectedUnit.Id != unitId)
        {
            Game?.Logger.LogResumeMovementAfterFallUnitMismatch(unitId, _selectedUnit.Id);
            return false;
        }

        if (_selectedUnit.Owner?.Id == activePlayerId) return true;

        Game?.Logger.LogResumeMovementAfterFallUnitNotControlled(unitId);
        return false;
    }

    private void CompleteMovementAfterFailedFall(Mech mech, Guid unitId)
    {
        Game?.Logger.LogResumeMovementAfterFallEndingMovement(
            unitId,
            mech.Position == null ? "not positioned" : "not prone");

        if (mech.Position != null)
        {
            _builder.SetUnit(_selectedUnit!);
            _builder.SetMovementPath(MovementPath.CreateSingleSegmentPath(mech.Position));
        }

        CompleteMovement();
    }

    private MovementPath RebuildPathAtCurrentPosition(Mech mech, Guid unitId)
    {
        if (_selectedPath != null)
            return MovementPath.CreateSingleSegmentPath(mech.Position!, _selectedPath.MovementType);

        Game?.Logger.LogResumeMovementAfterFallNoPath(unitId);

        return MovementPath.CreateSingleSegmentPath(
            mech.Position!,
            mech.MovementTaken?.MovementType ?? MovementType.Walk);
    }

    #endregion

    #region Step transitions

    private void TransitionTo(MovementStep step)
    {
        Enter(step);
        _step = step;
        _viewModel.NotifyStateChanged();
    }

    /// <summary>
    /// Runs the view-model side effects of entering a step. The previous step classes did this in
    /// their constructors, i.e. before the step was assigned, so the order is kept here.
    /// </summary>
    private void Enter(MovementStep step)
    {
        switch (step)
        {
            case MovementStep.SelectingSurface when _targetHex is { } targetHex:
                var selector = new SurfaceSelectorViewModel(
                    _availableSurfaces,
                    surface =>
                    {
                        _viewModel.HideSurfaceSelector();
                        HandleSurfaceSelection(surface);
                    },
                    _viewModel.LocalizationService,
                    () =>
                    {
                        _viewModel.HideSurfaceSelector();
                        TransitionTo(MovementStep.SelectingTargetHex);
                    });
                _viewModel.ShowSurfaceSelector(targetHex, selector);
                _viewModel.NotifyStateChanged();
                break;

            case MovementStep.SelectingDirection when _targetHex is { } directionTarget
                                                       && _possibleDirections.Count > 0:
                _viewModel.ShowDirectionSelector(directionTarget, _possibleDirections.Keys);
                _viewModel.NotifyStateChanged();
                break;
        }
    }

    #endregion

    private string GetString(string key) => _viewModel.LocalizationService.GetString(key);

    private void StayProne() => HandleMovementTypeSelection(MovementType.StandingStill);
}
