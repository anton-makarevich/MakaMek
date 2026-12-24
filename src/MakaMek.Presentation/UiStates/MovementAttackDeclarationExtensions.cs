using Sanet.MakaMek.Core.Data.Game.Mechanics.PhysicalAttacks;
using Sanet.MakaMek.Core.Models.Game;
using Sanet.MakaMek.Core.Models.Game.Mechanics.Movement;
using Sanet.MakaMek.Core.Models.Map;
using Sanet.MakaMek.Core.Models.Units;
using Sanet.MakaMek.Map.Models;
using Sanet.MakaMek.Presentation.ViewModels.Wrappers;

namespace Sanet.MakaMek.Presentation.UiStates;

/// <summary>
/// Opening, confirming and cancelling a charge/DFA declaration. Kept out of the state so the state
/// does not depend on the attack scenario, the preview options or the map's DFA geometry.
/// </summary>
internal static class MovementAttackDeclarationExtensions
{
    extension(IMovementHost host)
    {
        public void OpenDeclaration(MovementAttackCoordinator attacks, MovementAttackCandidate candidate)
        {
            if (host.SelectedUnit is not { } attacker
                || attacker.Pilot is null) return;

            // Without a chosen movement type the candidate supplies it. The selected path stays
            // empty so cancelling the declaration returns to the type preview.
            var selectedPath = host.SelectedPath
                ?? MovementPath.CreateSingleSegmentPath(candidate.Path.Start, candidate.Path.MovementType);
            if (selectedPath.Destination.Coordinates != candidate.Path.Start.Coordinates
                || host.Game is not { } game
                || game.BattleMap is not { } map) return;

            var path = selectedPath.Append(candidate.Path);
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
                attacker,
                candidate.Target,
                declaration.AttackType,
                stopPosition,
                path.MovementType,
                candidate.Target.MovementTaken?.HexesTraveled ?? 0);
            var breakdown = game.PhysicalAttackCalculator.GetMovementAttackModifierBreakdown(scenario, map);
            var option = new PhysicalAttackOptionViewModel(
                declaration.AttackType,
                [],
                true,
                null,
                breakdown.Total,
                breakdown,
                (_, _) => { },
                host.ViewModel.LocalizationService,
                attacks.BuildDescription(game, attacker, candidate.Target, declaration));

            host.PendingAttack = new MovementAttackDeclaration(candidate.Target, path, declaration, [option]);

            host.ViewModel.HideDirectionSelector();
            host.ViewModel.HideSurfaceSelector();
            host.ViewModel.ShowMovementPath(path);
            host.TransitionTo(MovementStep.ConfirmMovementAttack);
        }

        public void ClearPendingDeclaration() => host.PendingAttack = null;

        public void ConfirmDeclaration()
        {
            if (!host.CanPlayerAct) return;

            if (host.SelectedUnit is not { } attacker
                || host.PendingAttack is not { } pending
                || host.Game is not { } game
                || game.BattleMap is not { } map)
            {
                host.CancelDeclaration();
                return;
            }

            var validation = game.MovementAttackValidator.Validate(
                attacker,
                pending.Path.ToData(),
                pending.Path.MovementType,
                pending.Declaration,
                AllUnits(game),
                map);
            if (!validation.IsValid)
            {
                host.CancelDeclaration();
                return;
            }

            host.Builder.SetMovementPath(pending.Path);
            host.Builder.SetMovementAttackTarget(pending.Target);
            host.CompleteMovement();
        }

        public void CancelDeclaration()
        {
            host.ClearPendingDeclaration();
            host.ViewModel.ShowMovementPath(host.SelectedPath);

            if (host.SelectedPath is { TotalCost: > 0 } partial)
            {
                // The partial move is still active. Restore the confirmation step together with the
                // single-direction selector it showed before the declaration opened. The declaration
                // can be opened from a direction selection for a different, unconfirmed hex, so the
                // dictionary must only hold the partial move: a stale entry for another hex would make
                // the confirmation replace the partial move with a standing-still path.
                host.PossibleDirections = new Dictionary<HexDirection, MovementPath>
                {
                    [partial.Destination.Facing] = partial
                };
                host.ViewModel.ShowDirectionSelector(
                    partial.Destination.Coordinates,
                    [partial.Destination.Facing]);
                host.TransitionTo(MovementStep.ConfirmMovement);
            }
            else
            {
                host.TransitionTo(host.SelectedPath == null
                    ? MovementStep.SelectingMovementType
                    : MovementStep.SelectingTargetHex);
            }

            host.HighlightReachableHexes();
        }

        public string DeclarationActionLabel(MovementAttackCoordinator attacks) =>
            attacks.GetActionLabel(host.PendingAttack?.Declaration.AttackType);
    }

    private static List<IUnit> AllUnits(IClientGame game) =>
        [.. game.Players.SelectMany(player => player.Units)];
}
