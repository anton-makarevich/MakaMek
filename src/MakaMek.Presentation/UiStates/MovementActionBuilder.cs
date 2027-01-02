using System.Globalization;
using Sanet.Localization;
using Sanet.MakaMek.Core.Data.Game.Mechanics;
using Sanet.MakaMek.Core.Data.Game.Mechanics.PilotingSkillRollContexts;
using Sanet.MakaMek.Core.Models.Game;
using Sanet.MakaMek.Core.Models.Game.Mechanics.Movement;
using Sanet.MakaMek.Core.Models.Units;
using Sanet.MakaMek.Core.Models.Units.Mechs;
using Sanet.MakaMek.Core.Utils;
using Sanet.MakaMek.Map.Models;

namespace Sanet.MakaMek.Presentation.UiStates;

/// <summary>
/// Builds the action-menu entries for the movement steps. Kept out of <see cref="MovementState"/> so
/// the state does not depend on the action row type.
/// </summary>
public static class MovementActionBuilder
{
    /// <summary>
    /// The action menu for the current step: the confirm-attack row, the prone menu, or the normal
    /// movement menu.
    /// </summary>
    public static IEnumerable<StateAction> Build(
        MovementStep step,
        ILocalizationService localization,
        IUnit? unit,
        IClientGame? game,
        Action stayProne,
        Action<MovementType> selectMovementType,
        Action<MovementType> attemptStandup,
        Action<Mech> changeFacing,
        Action activateMasc,
        IUiState state)
    {
        if (step == MovementStep.ConfirmMovementAttack)
        {
            return state.PrimaryAction() is { } primary ? [primary] : [];
        }

        if (step != MovementStep.SelectingMovementType || unit == null) return [];

        if (unit is Mech { IsProne: true } mech && game is { } activeGame)
        {
            // Post-fall: MovementTaken being non-null means the unit was already moving when it fell.
            // Lock the standup to the originally declared movement type
            return mech.MovementTaken is { } movementTaken
                ? BuildLockedProne(
                    localization, activeGame, mech, movementTaken.MovementType, stayProne, attemptStandup, changeFacing)
                : BuildStartOfPhaseProne(localization, activeGame, mech, stayProne, attemptStandup, changeFacing);
        }

        return BuildNormal(localization, unit, game, selectMovementType, activateMasc);
    }

    /// <summary>
    /// The action label for the confirmation step: continue moving or just confirm.
    /// </summary>
    public static string ConfirmLabel(
        MovementPath? path,
        IUnit? unit,
        ILocalizationService localization,
        bool hasReachableContinuation)
    {
        var remainingMp = path?.RemainingMovementPoints(unit) ?? 0;
        var movementType = path?.MovementType;

        if (hasReachableContinuation
            && movementType is MovementType.Walk or MovementType.Run
            && remainingMp > 0)
        {
            return localization.GetString("Action_ConfirmOrSelectNextHex");
        }

        return localization.GetString("Action_ConfirmMovement");
    }

    private static List<StateAction> BuildNormal(
        ILocalizationService localization,
        IUnit unit,
        IClientGame? game,
        Action<MovementType> selectMovementType,
        Action activateMasc)
    {
        var actions = new List<StateAction>
        {
            new(
                localization.GetString("Action_StandStill"),
                true,
                () => selectMovementType(MovementType.StandingStill))
        };

        if (unit.IsImmobile) return actions;

        actions.Add(new StateAction(
            string.Format(CultureInfo.InvariantCulture,
                localization.GetString("Action_MovementPoints"),
                localization.GetString("MovementType_Walk"),
                unit.GetMovementPoints(MovementType.Walk)),
            true,
            () => selectMovementType(MovementType.Walk)));

        if (unit is Mech { CanRun: true })
        {
            actions.Add(new StateAction(
                string.Format(CultureInfo.InvariantCulture,
                    localization.GetString("Action_MovementPoints"),
                    localization.GetString("MovementType_Run"),
                    unit.GetMovementPoints(MovementType.Run)),
                true,
                () => selectMovementType(MovementType.Run)));
        }

        if (unit is Mech mech && mech.CanActivateMasc)
        {
            actions.Add(new StateAction(
                localization.GetString("Action_ActivateMasc"),
                true,
                activateMasc));
        }

        if (unit is not Mech { CanJump: true }) return actions;
        var jumpPoints = unit.GetMovementPoints(MovementType.Jump);

        var jumpActionText = string.Format(CultureInfo.InvariantCulture,
            localization.GetString("Action_MovementPoints"),
            localization.GetString("MovementType_Jump"),
            jumpPoints);

        if (unit is Mech jumpMech && game is not null && jumpMech.IsPsrForJumpRequired())
        {
            jumpActionText += PsrProbabilityText(game, jumpMech, PilotingSkillRollType.JumpWithDamage);
        }

        actions.Add(new StateAction(
            jumpActionText,
            true,
            () => selectMovementType(MovementType.Jump)));

        return actions;
    }

    private static List<StateAction> BuildLockedProne(
        ILocalizationService localization,
        IClientGame game,
        Mech mech,
        MovementType lockedType,
        Action stayProne,
        Action<MovementType> attemptStandup,
        Action<Mech> changeFacing)
    {
        var actions = new List<StateAction>
        {
            StayProne(localization, stayProne)
        };

        if (mech.IsImmobile) return actions;

        if (mech.CanStandup())
        {
            var probabilityText = PsrProbabilityText(game, mech, PilotingSkillRollType.StandupAttempt);
            actions.Add(new StateAction(
                StandupText(localization, mech, lockedType, probabilityText),
                true,
                () => attemptStandup(lockedType)));
        }

        if (mech.CanChangeFacingWhileProne())
            actions.Add(ChangeFacing(localization, mech, changeFacing));

        return actions;
    }

    private static List<StateAction> BuildStartOfPhaseProne(
        ILocalizationService localization,
        IClientGame game,
        Mech mech,
        Action stayProne,
        Action<MovementType> attemptStandup,
        Action<Mech> changeFacing)
    {
        var actions = new List<StateAction>
        {
            StayProne(localization, stayProne)
        };

        if (mech.IsImmobile) return actions;

        if (mech.CanStandup())
        {
            var probabilityText = PsrProbabilityText(game, mech, PilotingSkillRollType.StandupAttempt);

            if (mech.IsMinimumMovement)
            {
                actions.Add(new StateAction(
                    localization.GetString("Action_AttemptStandup") + probabilityText,
                    true,
                    () => attemptStandup(MovementType.Walk)));
            }
            else
            {
                actions.Add(new StateAction(
                    StandupText(localization, mech, MovementType.Walk, probabilityText),
                    true,
                    () => attemptStandup(MovementType.Walk)));

                if (mech.CanRun)
                {
                    actions.Add(new StateAction(
                        StandupText(localization, mech, MovementType.Run, probabilityText),
                        true,
                        () => attemptStandup(MovementType.Run)));
                }
            }
        }

        if (mech.CanChangeFacingWhileProne())
            actions.Add(ChangeFacing(localization, mech, changeFacing));

        return actions;
    }

    private static StateAction StayProne(ILocalizationService localization, Action stayProne) =>
        new(
            localization.GetString("Action_StayProne"),
            true,
            stayProne);

    private static StateAction ChangeFacing(ILocalizationService localization, Mech mech, Action<Mech> changeFacing)
    {
        var availableMp = mech.GetMovementPoints(MovementType.Walk);
        return new StateAction(
            string.Format(CultureInfo.InvariantCulture,
                localization.GetString("Action_ChangeFacing"),
                availableMp),
            true,
            () => changeFacing(mech));
    }

    private static string StandupText(
        ILocalizationService localization,
        Mech mech,
        MovementType movementType,
        string probabilityText)
    {
        if (mech.IsMinimumMovement)
            return localization.GetString("Action_AttemptStandup") + probabilityText;

        var typeKey = movementType == MovementType.Run ? "MovementType_Run" : "MovementType_Walk";
        return string.Format(
            CultureInfo.InvariantCulture,
            localization.GetString("Action_MovementPoints"),
            localization.GetString(typeKey),
            mech.GetMovementPoints(movementType)) + probabilityText;
    }

    private static string PsrProbabilityText(IClientGame game, Mech mech, PilotingSkillRollType rollType)
    {
        var psrBreakdown = game.PilotingSkillCalculator.GetPsrBreakdown(
            mech, new PilotingSkillRollContext(rollType));
        var probability = DiceUtils.Calculate2d6Probability(psrBreakdown.ModifiedPilotingSkill);
        return $" ({probability:0}%)";
    }
}
