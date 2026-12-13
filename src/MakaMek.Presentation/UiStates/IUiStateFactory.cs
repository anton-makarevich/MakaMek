using Sanet.MakaMek.Core.Models.Game;
using Sanet.MakaMek.Core.Models.Game.Phases;
using Sanet.MakaMek.Presentation.ViewModels;

namespace Sanet.MakaMek.Presentation.UiStates;

/// <summary>
/// Creates the UI state for the phase and phase-step the presentation currently shows.
/// </summary>
public interface IUiStateFactory
{
    /// <summary>
    /// Creates the state that handles input for the given presented phase and step, or <c>null</c>
    /// when the presented phase has no step and therefore no interaction to offer. The End phase is
    /// the exception: it is presented without a step to a player who has no unit left, and its state
    /// still owns the game-over action.
    /// </summary>
    IUiState? Create(PhaseNames phase, PhaseStepState? phaseStepState, BattleMapViewModel viewModel);
}
