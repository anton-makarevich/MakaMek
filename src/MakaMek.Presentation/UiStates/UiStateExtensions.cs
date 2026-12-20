using Sanet.MakaMek.Core.Models.Game.Players;

namespace Sanet.MakaMek.Presentation.UiStates;

/// <summary>
/// Helper methods for UI state player action checks
/// </summary>
public static class UiStateExtensions
{
    extension(IUiState state)
    {
        /// <summary>
        /// Checks if a human player can currently act. Use this in guard clauses.
        /// Returns false if the game is null, the active player cannot act, or the active player is not human-controlled.
        /// </summary>
        public bool CanHumanPlayerAct() 
            => state is { IsPresentationCatchingUp: false, Game: { CanActivePlayerAct: true, PhaseStepState.ActivePlayer.ControlType: PlayerControlType.Human } };

        /// <summary>
        /// Checks if the current active player is a local human player.
        /// This is typically used for IsActionRequired property implementations.
        /// </summary>
        public bool IsActiveHumanPlayer() 
            => state is { IsPresentationCatchingUp: false, Game.PhaseStepState.ActivePlayer: { Id: var playerId, ControlType: PlayerControlType.Human } }
               && state.Game.LocalPlayers.Contains(playerId);

        /// <summary>
        /// Projects the state's primary player action as a menu entry. The row already renders the
        /// primary action, so callers keep filtering it out of menus; this makes the state's own
        /// label and availability the single source of truth for alternate entry points.
        /// </summary>
        internal StateAction? PrimaryAction() =>
            state.CanExecutePlayerAction
                ? new StateAction(state.PlayerActionLabel, true, state.ExecutePlayerAction, IsPrimaryAction: true)
                : null;
    }
}
