using NSubstitute;
using Sanet.MakaMek.Presentation.UiStates;
using Shouldly;

namespace Sanet.MakaMek.Presentation.Tests.UiStates;

public class WeaponsAttackActionBuilderTests
{
    [Fact]
    public void Build_ActionSelection_UsesSkipAsPrimaryAction_WhenStateHasNoPrimaryAction()
    {
        var skipped = false;
        var state = Substitute.For<IUiState>();
        state.CanExecutePlayerAction.Returns(false);

        var actions = WeaponsAttackActionBuilder.Build(
            WeaponsAttackStep.ActionSelection,
            hasAttacker: true,
            attackerIsImmobile: false,
            canFireWeapons: true,
            hasSelectedWeapons: false,
            skipLabel: "Skip Attack",
            turnTorsoLabel: "Turn Torso",
            selectTargetLabel: "Select Target",
            declareLabel: "Declare Attack",
            skip: () => skipped = true,
            turnTorso: () => { },
            selectTarget: () => { },
            state: state).ToList();

        actions.Count.ShouldBe(3);
        actions[0].Label.ShouldBe("Skip Attack");
        actions[0].IsPrimaryAction.ShouldBeTrue();
        actions[0].IsEnabled.ShouldBeTrue();
        actions[0].OnExecute();
        skipped.ShouldBeTrue();
        actions[1].Label.ShouldBe("Turn Torso");
        actions[2].Label.ShouldBe("Select Target");
    }

    [Fact]
    public void Build_TargetSelection_UsesSkipAsPrimaryAction_WhenNoWeaponsSelectedAndNoPrimaryAction()
    {
        var skipped = false;

        var actions = WeaponsAttackActionBuilder.Build(
            WeaponsAttackStep.TargetSelection,
            hasAttacker: true,
            attackerIsImmobile: false,
            canFireWeapons: true,
            hasSelectedWeapons: false,
            skipLabel: "Skip Attack",
            turnTorsoLabel: "Turn Torso",
            selectTargetLabel: "Select Target",
            declareLabel: "Declare Attack",
            skip: () => skipped = true,
            turnTorso: () => { },
            selectTarget: () => { },
            state: null).ToList();

        var action = actions.ShouldHaveSingleItem();
        action.Label.ShouldBe("Skip Attack");
        action.IsPrimaryAction.ShouldBeTrue();
        action.IsEnabled.ShouldBeTrue();
        action.OnExecute();
        skipped.ShouldBeTrue();
    }

    [Fact]
    public void Build_TargetSelection_UsesDeclareAsPrimaryAction_WhenWeaponsSelectedAndNoPrimaryAction()
    {
        var declared = false;

        var actions = WeaponsAttackActionBuilder.Build(
            WeaponsAttackStep.TargetSelection,
            hasAttacker: true,
            attackerIsImmobile: false,
            canFireWeapons: true,
            hasSelectedWeapons: true,
            skipLabel: "Skip Attack",
            turnTorsoLabel: "Turn Torso",
            selectTargetLabel: "Select Target",
            declareLabel: "Declare Attack",
            skip: () => declared = true,
            turnTorso: () => { },
            selectTarget: () => { },
            state: null).ToList();

        var action = actions.ShouldHaveSingleItem();
        action.Label.ShouldBe("Declare Attack");
        action.IsPrimaryAction.ShouldBeTrue();
        action.OnExecute();
        declared.ShouldBeTrue();
    }
}
