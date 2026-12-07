using Sanet.MakaMek.Core.Models.Game;
using Sanet.MakaMek.Core.Models.Game.Phases;
using Sanet.MakaMek.Presentation.ViewModels;

namespace Sanet.MakaMek.Presentation.UiStates;

/// <summary>
/// Maps the presented phase and phase step to the UI state that owns input for it. Combat phases
/// delegate to the combat factory so their policies and analyzers stay out of the view model.
/// </summary>
public sealed class BattleMapUiStateFactory(ICombatUiStateFactory combatUiStateFactory)
    : IUiStateFactory
{
    public IUiState Create(PhaseNames phase, PhaseStepState phaseStepState, BattleMapViewModel viewModel) =>
        phase switch
        {
            PhaseNames.Initiative when phaseStepState.ActivePlayer != null =>
                new InitiativeState(viewModel),

            PhaseNames.Deployment when phaseStepState.ActivePlayer.Units.Any(unit => !unit.IsDeployed) =>
                new DeploymentState(viewModel, phaseStepState),

            PhaseNames.Movement when phaseStepState.UnitsToPlay > 0 =>
                new MovementState(MovementSession.Create(
                    viewModel,
                    phaseStepState,
                    new MovementAttackCoordinator(viewModel))),

            PhaseNames.WeaponsAttack when phaseStepState.UnitsToPlay > 0 =>
                combatUiStateFactory.CreateWeaponsAttackState(viewModel),

            PhaseNames.PhysicalAttack when phaseStepState.UnitsToPlay > 0 =>
                combatUiStateFactory.CreatePhysicalAttackState(viewModel),

            PhaseNames.End =>
                new EndState(viewModel),

            _ => new IdleState()
        };
}
