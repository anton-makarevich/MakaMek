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
        bool hasSelectedAttackType,
        string skipLabel,
        string declareLabel,
        Action skip,
        Action confirmDeclaration,
        IUiState? state = null)
    {
        if (!hasAttacker) return [];

        return step switch
        {
            PhysicalAttackStep.TargetSelection =>
                state?.PrimaryAction() is { } primary
                    ? [primary]
                    : [new StateAction(skipLabel, true, skip, IsPrimaryAction: true)],
            PhysicalAttackStep.Declaration =>
            [
                state?.PrimaryAction() ?? new StateAction(
                    hasSelectedAttackType ? declareLabel : skipLabel,
                    true,
                    confirmDeclaration,
                    IsPrimaryAction: true)
            ],
            _ => []
        };
    }
}
