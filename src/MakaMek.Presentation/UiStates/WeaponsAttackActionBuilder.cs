namespace Sanet.MakaMek.Presentation.UiStates;

/// <summary>
/// Builds the action-menu entries for the weapons-attack steps. Kept out of
/// <see cref="WeaponsAttackState"/> so the state does not depend on the action row type.
/// </summary>
public static class WeaponsAttackActionBuilder
{
    public static IEnumerable<StateAction> Build(
        WeaponsAttackStep step,
        bool hasAttacker,
        bool attackerIsImmobile,
        bool canFireWeapons,
        string turnTorsoLabel,
        string selectTargetLabel,
        Action? turnTorso,
        Action selectTarget,
        IUiState state)
    {
        if (!hasAttacker) return [];

        return step switch
        {
            WeaponsAttackStep.ActionSelection => BuildActionSelection(
                attackerIsImmobile,
                canFireWeapons,
                turnTorsoLabel,
                selectTargetLabel,
                turnTorso,
                selectTarget,
                state),
            WeaponsAttackStep.TargetSelection => BuildTargetSelection(state),
            _ => []
        };
    }

    private static List<StateAction> BuildActionSelection(
        bool attackerIsImmobile,
        bool canFireWeapons,
        string turnTorsoLabel,
        string selectTargetLabel,
        Action? turnTorso,
        Action selectTarget,
        IUiState state)
    {
        var actions = new List<StateAction>();
        if (state.PrimaryAction() is { } primary)
            actions.Add(primary);

        if (attackerIsImmobile) return actions;

        // A unit with a pending Charge or DFA cannot fire, but it may still twist its torso:
        // charge alignment follows the feet, so a twist does not affect the attack
        // (Total Warfare, p. 148).
        if (turnTorso != null)
        {
            actions.Add(new StateAction(turnTorsoLabel, true, turnTorso));
        }

        if (canFireWeapons)
        {
            actions.Add(new StateAction(selectTargetLabel, true, selectTarget));
        }

        return actions;
    }

    private static List<StateAction> BuildTargetSelection(IUiState state) =>
        state.PrimaryAction() is { } primary ? [primary] : [];
}
