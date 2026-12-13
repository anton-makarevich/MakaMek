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
    public IUiState? Create(PhaseNames phase, PhaseStepState? phaseStepState, BattleMapViewModel viewModel) =>
        phase switch
        {
            // A defeated player has no step in the End phase but still owns the End Game action.
            PhaseNames.End =>
                new EndState(viewModel),

            PhaseNames.Initiative when phaseStepState is { ActivePlayer: not null } =>
                new InitiativeState(viewModel),

            PhaseNames.Deployment when phaseStepState is { ActivePlayer: { } deploymentPlayer }
                                       && deploymentPlayer.Units.Any(unit => !unit.IsDeployed) =>
                new DeploymentState(viewModel, phaseStepState.Value),

            PhaseNames.Movement when phaseStepState is { UnitsToPlay: > 0 } =>
                new MovementState(MovementSession.Create(
                    viewModel,
                    phaseStepState.Value,
                    new MovementAttackCoordinator(viewModel))),

            PhaseNames.WeaponsAttack when phaseStepState is { UnitsToPlay: > 0 } =>
                combatUiStateFactory.CreateWeaponsAttackState(viewModel),

            PhaseNames.PhysicalAttack when phaseStepState is { UnitsToPlay: > 0 } =>
                combatUiStateFactory.CreatePhysicalAttackState(viewModel),

            _ when phaseStepState is not null =>
                new IdleState(),

            _ => null
        };
}
