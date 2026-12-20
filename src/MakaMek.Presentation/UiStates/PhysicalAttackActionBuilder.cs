namespace Sanet.MakaMek.Presentation.UiStates;

/// <summary>
/// Builds the action-menu entries for the physical-attack steps. Kept out of
/// <see cref="PhysicalAttackState"/> so the state does not depend on the action row type.
/// </summary>
public static class PhysicalAttackActionBuilder
{
    public static IEnumerable<StateAction> Build(
        PhysicalAttackStep step,
        bool hasAttacker,
        IUiState state)
    {
        if (!hasAttacker 
            || step is not (PhysicalAttackStep.TargetSelection or PhysicalAttackStep.Declaration)) return [];

        return state.PrimaryAction() is { } primary ? [primary] : [];
    }
}
