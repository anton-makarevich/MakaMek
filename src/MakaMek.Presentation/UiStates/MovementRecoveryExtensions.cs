using Sanet.MakaMek.Core.Data.Game.Commands.Client;
using Sanet.MakaMek.Core.Models.Game.Players;
using Sanet.MakaMek.Core.Models.Units;
using Sanet.MakaMek.Core.Models.Units.Mechs;
using Sanet.MakaMek.Map.Models;
using Sanet.MakaMek.Presentation.Models.Logger;

namespace Sanet.MakaMek.Presentation.UiStates;

/// <summary>
/// Stand-up and fall recovery for the movement host: the standup command, the deferred
/// unit that may resume after a fall, and the prone rotation paths. Kept out of the state so the
/// state does not depend on the standup command payload or the recovery logging.
/// </summary>
internal static class MovementRecoveryExtensions
{
    extension(IMovementHost host)
    {
        public void AttemptStandup(MovementType movementType)
        {
            var viewModel = host.ViewModel;
            if (viewModel.Game?.PhaseStepState?.ActivePlayer == null) return;

            var unit = host.SelectedUnit;
            if (unit?.Position == null) return;

            // Set the selected movement type for later use
            host.SelectedPath = new MovementPath([
                    new PathSegment(unit.Position, unit.Position, [])],
                movementType);
            // Ensure the builder has the unit and movement type set
            host.Builder.SetUnit(unit);
            host.Builder.SetMovementPath(host.SelectedPath);

            host.TransitionTo(MovementStep.SelectingStandingUpDirection);
            viewModel.ShowDirectionSelector(unit.Position.Coordinates, Enum.GetValues<HexDirection>());
            viewModel.NotifyStateChanged();
        }

        public void CompleteStandupAttempt(HexDirection direction)
        {
            var game = host.Game;
            if (game?.PhaseStepState?.ActivePlayer == null) return;

            var unit = host.SelectedUnit;
            if (unit?.Position == null) return;

            var path = host.SelectedPath;
            if (path == null) return;

            // Create a standup command with the selected direction
            var standupCommand = new TryStandupCommand
            {
                GameOriginId = game.Id,
                UnitId = unit.Id,
                PlayerId = game.PhaseStepState.Value.ActivePlayer.Id,
                NewFacing = direction,
                MovementTypeAfterStandup = path.MovementType
            };

            // Hide the selectors; the movement path context is kept so that a fall from
            // this failed standup attempt can resume movement (see ResumeAfterFall)
            host.ViewModel.HideDirectionSelector();
            host.ViewModel.HideSurfaceSelector();
            host.ViewModel.NotifyStateChanged();

            // Publish the command
            game.TryStandupUnit(standupCommand);
        }

        public void HandleProneFacingChange(IUnit unit)
        {
            if (host.ViewModel.Game?.PhaseStepState?.ActivePlayer == null) return;
            if (unit is not Mech mech) return;
            if (mech.Position == null || !mech.IsProne) return;

            var movementPoints = mech.GetMovementPoints(MovementType.Walk);

            // Calculate maximum rotation steps based on available movement points
            var maxRotateSteps = Math.Min(3, movementPoints);

            // Reset possible directions
            host.PossibleDirections = new Dictionary<HexDirection, MovementPath>();

            if (mech.Facing == null) return;

            var movementType = mech.MovementTaken?.MovementType ?? MovementType.Walk;
            host.SelectedPath = new MovementPath([
                    new PathSegment(mech.Position, mech.Position, [])],
                movementType);
            host.Builder.SetMovementPath(host.SelectedPath);
            host.PossibleDirections = mech.GetProneRotationPaths(maxRotateSteps, movementType);

            MovementPathController.RouteDirections(host, mech.Position.Coordinates);
        }

        public void ResumeAfterStandup(Guid unitId)
        {
            if (!IsLocalHumanTurn(host)) return;

            // Fallback: if the selected unit is null (e.g., cleared during a phase change),
            // try to find the unit from the view model
            if (host.SelectedUnit is not { } selected || selected.Id != unitId)
            {
                var stoodUpUnit = host.ViewModel.Units.FirstOrDefault(u => u.Id == unitId);
                if (stoodUpUnit == null)
                {
                    host.Game?.Logger.LogResumeMovementAfterStandupUnitNotFound(unitId);
                    return;
                }
                host.SelectedUnit = stoodUpUnit;
                host.Builder.SetUnit(stoodUpUnit);
            }

            // Check if the unit is no longer prone (standup was successful)
            var path = host.SelectedPath;
            if (path == null || host.SelectedUnit is not Mech { IsProne: false, Position: not null } mech) return;

            if (mech.GetMovementPoints(path.MovementType) < 1)
            {
                // No more movement possible, just confirm
                host.CompleteMovement();
                return;
            }

            host.IsPostStandupMovement = true; // Mark that this unit is in post-standup movement state
            BeginPathSelectionAtCurrentPosition(host, mech, path.MovementType);
        }

        /// <summary>
        /// Discards the unsubmitted post-standup path while keeping the unit locked and the committed
        /// movement type, so the player can pick a different target hex.
        /// </summary>
        public void CancelPostStandupMove()
        {
            if (host.SelectedUnit is not Mech { Position: not null } mech) return;

            host.PossibleDirections = new Dictionary<HexDirection, MovementPath>();
            BeginPathSelectionAtCurrentPosition(
                host, mech, host.SelectedPath?.MovementType ?? MovementType.Walk);
        }

        public void ResumeAfterFall(Guid unitId)
        {
            if (!IsLocalHumanTurn(host)) return;
            if (!TryAdoptFallenUnit(host, unitId)) return;

            if (host.SelectedUnit is not Mech mech)
            {
                host.Game?.Logger.LogResumeMovementAfterFallNotMech(unitId);
                return;
            }

            if (mech.Position == null || !mech.IsProne)
            {
                CompleteAfterFailedFall(host, mech, unitId);
                return;
            }

            host.SelectedPath = RebuildPathAtCurrentPosition(host, mech, unitId);

            var canRotate = !mech.IsImmobile
                && mech.MovementTaken?.MovementType != MovementType.Jump
                && mech.CanChangeFacingWhileProne();
            if (!mech.CanStandup() && !canRotate)
            {
                // Finish in place: keeping a Jump path would be rejected for a prone mech.
                host.SelectedPath = MovementPath.CreateSingleSegmentPath(mech.Position!);
                host.Builder.SetUnit(host.SelectedUnit!);
                host.Builder.SetMovementPath(host.SelectedPath);
                host.CompleteMovement();
                return;
            }

            host.DeferredUnitId = unitId;

            host.ClearHighlighting();
            host.TransitionTo(MovementStep.SelectingMovementType);
            host.ViewModel.NotifySelectedUnitChanged();
        }
    }

    /// <summary>
    /// Rebuilds the path at the unit's current position and returns to target-hex selection. Shared
    /// by the post-standup resume and its cancel, which only differ in what they keep committed.
    /// </summary>
    private static void BeginPathSelectionAtCurrentPosition(
        IMovementHost host, Mech mech, MovementType movementType)
    {
        host.ViewModel.HideDirectionSelector();
        host.ViewModel.HideSurfaceSelector();
        host.ViewModel.HideMovementPath();
        host.SelectedPath = MovementPath.CreateSingleSegmentPath(mech.Position!, movementType);
        host.Builder.SetMovementPath(host.SelectedPath);
        host.HighlightReachableHexes();
        host.TransitionTo(MovementStep.SelectingTargetHex);
    }

    /// <summary>
    /// The recovery paths react to server events rather than player input, so they must only act
    /// for a human playing on this client: a local bot recovers its own units, and a remote player's
    /// client recovers theirs. Unlike <see cref="MovementSession.CanPlayerAct"/>, this ignores the
    /// presentation catch-up, because the human's own fall may arrive while animations play back.
    /// </summary>
    private static bool IsLocalHumanTurn(IMovementHost host) =>
        host.Game is { PhaseStepState.ActivePlayer: { ControlType: PlayerControlType.Human } activePlayer } game
        && game.LocalPlayers.Contains(activePlayer.Id);

    private static bool TryAdoptFallenUnit(IMovementHost host, Guid unitId)
    {
        var activePlayerId = host.Game?.PhaseStepState?.ActivePlayer.Id;
        var selectedUnit = host.SelectedUnit;

        if (selectedUnit == null)
        {
            var fallenUnit = host.ViewModel.Units.FirstOrDefault(u => u.Id == unitId);
            if (fallenUnit == null)
            {
                host.Game?.Logger.LogResumeMovementAfterFallUnitNotFound(unitId);
                return false;
            }

            if (fallenUnit.Owner?.Id != activePlayerId)
            {
                host.Game?.Logger.LogResumeMovementAfterFallUnitNotControlled(unitId);
                return false;
            }

            host.SelectedUnit = fallenUnit;
            host.Builder.SetUnit(fallenUnit);
        }
        else if (selectedUnit.Id != unitId)
        {
            host.Game?.Logger.LogResumeMovementAfterFallUnitMismatch(unitId, selectedUnit.Id);
            return false;
        }

        if (host.SelectedUnit?.Owner?.Id == activePlayerId) return true;

        host.Game?.Logger.LogResumeMovementAfterFallUnitNotControlled(unitId);
        return false;
    }

    private static void CompleteAfterFailedFall(IMovementHost host, Mech mech, Guid unitId)
    {
        host.Game?.Logger.LogResumeMovementAfterFallEndingMovement(
            unitId,
            mech.Position == null ? "not positioned" : "not prone");

        if (mech.Position != null)
        {
            host.Builder.SetUnit(host.SelectedUnit!);
            host.Builder.SetMovementPath(MovementPath.CreateSingleSegmentPath(mech.Position));
        }

        host.CompleteMovement();
    }

    private static MovementPath RebuildPathAtCurrentPosition(IMovementHost host, Mech mech, Guid unitId)
    {
        if (host.SelectedPath is { } path)
            return MovementPath.CreateSingleSegmentPath(mech.Position!, path.MovementType);

        host.Game?.Logger.LogResumeMovementAfterFallNoPath(unitId);

        return MovementPath.CreateSingleSegmentPath(
            mech.Position!,
            mech.MovementTaken?.MovementType ?? MovementType.Walk);
    }
}
