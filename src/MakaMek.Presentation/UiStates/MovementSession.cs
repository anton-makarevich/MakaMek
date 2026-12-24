using Sanet.MakaMek.Core.Data.Game.Commands.Client.Builders;
using Sanet.MakaMek.Core.Models.Game;
using Sanet.MakaMek.Core.Models.Game.Players;
using Sanet.MakaMek.Core.Models.Units;
using Sanet.MakaMek.Map.Models;
using Sanet.MakaMek.Presentation.ViewModels;

namespace Sanet.MakaMek.Presentation.UiStates;

/// <summary>
/// Everything a movement state mutates during a phase: the selected unit and path, the reachability
/// snapshot, the pending charge/DFA and the step. The controllers read and write it through
/// <see cref="IMovementHost"/>; <see cref="MovementState"/> is the public facade over it.
/// </summary>
internal sealed class MovementSession : IMovementHost
{
    private readonly MovementAttackCoordinator _attacks;

    private MovementSession(
        BattleMapViewModel viewModel,
        MoveUnitCommandBuilder builder,
        MovementBoard board,
        MovementAttackCoordinator attacks)
    {
        ViewModel = viewModel;
        Builder = builder;
        Board = board;
        _attacks = attacks;
    }

    /// <summary>
    /// Builds the session for the presented phase step, with the battlefield snapshot the movement
    /// pathfinding needs.
    /// </summary>
    public static MovementSession Create(
        BattleMapViewModel viewModel,
        PhaseStepState? phaseState,
        MovementAttackCoordinator attacks)
    {
        if (viewModel.Game == null)
        {
            throw new InvalidOperationException("Game is null");
        }

        // The snapshot that selected this state must also supply the player: while a queued phase
        // change is catching up, the live step can already belong to another phase. Callers that do
        // not supply a snapshot fall back to the view model's presented state.
        if ((phaseState ?? viewModel.TransitionPhaseStepState)?.ActivePlayer is not { } activePlayer)
        {
            throw new InvalidOperationException("Active player is null");
        }

        var builder = new MoveUnitCommandBuilder(viewModel.Game.Id, activePlayer.Id);

        // Get hexes with enemy units - these will be excluded from pathfinding
        var prohibitedHexes = viewModel.Units
            .Where(u => u.Owner?.Id != activePlayer.Id && u.Position != null)
            .Select(u => u.Position!.Coordinates)
            .ToHashSet();

        var friendlyUnitsCoordinates = viewModel.Units
            .Where(u => u.Owner?.Id == activePlayer.Id && u.Position != null)
            .Select(u => u.Position!.Coordinates)
            .ToHashSet();

        return new MovementSession(
            viewModel,
            builder,
            new MovementBoard(prohibitedHexes, friendlyUnitsCoordinates),
            attacks);
    }

    public BattleMapViewModel ViewModel { get; }

    public IClientGame? Game => ViewModel.Game;

    public MovementBoard Board { get; }

    public MoveUnitCommandBuilder Builder { get; }

    public MovementStep Step { get; set; } = MovementStep.SelectingUnit;

    public IUnit? SelectedUnit { get; set; }

    public MovementPath? SelectedPath { get; set; }

    public Guid? DeferredUnitId { get; set; }

    public bool IsPostStandupMovement { get; set; }

    public HexCoordinates? TargetHex { get; set; }

    public IReadOnlyDictionary<MovementType, ReachableArea> Reachability { get; set; } =
        new Dictionary<MovementType, ReachableArea>();

    public IReadOnlyList<HexReachabilityData> AvailableSurfaces { get; set; } = [];

    public IReadOnlyDictionary<HexDirection, MovementPath> PossibleDirections { get; set; } =
        new Dictionary<HexDirection, MovementPath>();

    public IReadOnlyDictionary<IUnit, MovementAttackCandidate> AttackCandidates { get; set; } =
        new Dictionary<IUnit, MovementAttackCandidate>();

    public MovementAttackDeclaration? PendingAttack { get; set; }

    public bool CanPlayerAct
    {
        get
        {
            if (ViewModel.IsPresentationCatchingUp) return false;
            if (ViewModel.Game is not { CanActivePlayerAct: true } game) return false;
            return game.PhaseStepState?.ActivePlayer.ControlType == PlayerControlType.Human;
        }
    }

    public void TransitionTo(MovementStep step)
    {
        this.Enter(step);
        Step = step;
        ViewModel.NotifyStateChanged();
    }

    public void CompleteMovement()
    {
        DeferredUnitId = null;
        this.ClearPendingDeclaration();

        ClearHighlighting();
        SelectedUnit = null;
        ViewModel.HideMovementPath();
        ViewModel.HideDirectionSelector();
        ViewModel.HideSurfaceSelector();
        ViewModel.NotifySelectedUnitChanged();
        IsPostStandupMovement = false; // Reset post-standup state when movement is completed
        TransitionTo(MovementStep.Completed);

        var command = Builder.Build();
        if (command != null && ViewModel.Game is { } clientGame)
        {
            Builder.Reset();
            clientGame.MoveUnit(command.Value);
        }
    }

    public void HighlightReachableHexes() => MovementPathController.Highlight(this, _attacks);

    public void ClearHighlighting() => MovementPathController.ClearHighlighting(this);

    public void HandlePreviewHex(Hex hex) =>
        MovementPathController.HandlePreviewHex(this, hex, _attacks);

    public void HandleTargetHex(Hex hex) =>
        MovementPathController.HandleTargetHex(this, hex, _attacks);

    public void HandleHexInConfirmStep(Hex hex) =>
        MovementPathController.HandleHexSelectionInConfirmStep(this, hex, _attacks);

    public void HandlePendingHexSelection(Hex hex) =>
        MovementDeclarationController.HandlePendingHexSelection(this, _attacks, hex);

    public string AttackActionLabel => this.DeclarationActionLabel(_attacks);
}
