using NSubstitute;
using Sanet.MakaMek.Presentation.UiStates;
using Shouldly;

namespace Sanet.MakaMek.Presentation.Tests.UiStates;

public class WeaponsAttackActionBuilderTests
{
    private static IUiState CreateState(bool canExecute, string label = "Primary")
    {
        var state = Substitute.For<IUiState>();
        state.CanExecutePlayerAction.Returns(canExecute);
        state.PlayerActionLabel.Returns(label);
        return state;
    }

    [Fact]
    public void Build_WhenNoAttacker_ReturnsEmpty()
    {
        var state = CreateState(canExecute: true);

        var actions = WeaponsAttackActionBuilder.Build(
            WeaponsAttackStep.ActionSelection,
            hasAttacker: false,
            attackerIsImmobile: false,
            canFireWeapons: true,
            turnTorsoLabel: "Turn Torso",
            selectTargetLabel: "Select Target",
            turnTorso: () => { },
            selectTarget: () => { },
            state).ToList();

        actions.ShouldBeEmpty();
    }

    [Fact]
    public void Build_ActionSelection_UsesStatePrimaryActionAndAddsOptions()
    {
        var state = CreateState(canExecute: true, label: "Skip Attack");

        var actions = WeaponsAttackActionBuilder.Build(
            WeaponsAttackStep.ActionSelection,
            hasAttacker: true,
            attackerIsImmobile: false,
            canFireWeapons: true,
            turnTorsoLabel: "Turn Torso",
            selectTargetLabel: "Select Target",
            turnTorso: () => { },
            selectTarget: () => { },
            state).ToList();

        actions.Count.ShouldBe(3);
        actions[0].Label.ShouldBe("Skip Attack");
        actions[0].IsPrimaryAction.ShouldBeTrue();
        actions[0].OnExecute();
        state.Received(1).ExecutePlayerAction();
        actions[1].Label.ShouldBe("Turn Torso");
        actions[2].Label.ShouldBe("Select Target");
    }

    [Fact]
    public void Build_ActionSelection_OmitsPrimaryAction_WhenStateCannotExecute()
    {
        var state = CreateState(canExecute: false);

        var actions = WeaponsAttackActionBuilder.Build(
            WeaponsAttackStep.ActionSelection,
            hasAttacker: true,
            attackerIsImmobile: false,
            canFireWeapons: true,
            turnTorsoLabel: "Turn Torso",
            selectTargetLabel: "Select Target",
            turnTorso: () => { },
            selectTarget: () => { },
            state).ToList();

        actions.Select(action => action.Label).ShouldBe(["Turn Torso", "Select Target"]);
        actions.ShouldAllBe(action => !action.IsPrimaryAction);
    }

    [Fact]
    public void Build_ActionSelection_ReturnsOnlyPrimaryAction_WhenAttackerIsImmobile()
    {
        var state = CreateState(canExecute: true, label: "Skip Attack");

        var actions = WeaponsAttackActionBuilder.Build(
            WeaponsAttackStep.ActionSelection,
            hasAttacker: true,
            attackerIsImmobile: true,
            canFireWeapons: true,
            turnTorsoLabel: "Turn Torso",
            selectTargetLabel: "Select Target",
            turnTorso: () => { },
            selectTarget: () => { },
            state).ToList();

        var action = actions.ShouldHaveSingleItem();
        action.Label.ShouldBe("Skip Attack");
        action.IsPrimaryAction.ShouldBeTrue();
    }

    [Fact]
    public void Build_ActionSelection_OmitsUnavailableSecondaryActions()
    {
        var state = CreateState(canExecute: true, label: "Skip Attack");

        var actions = WeaponsAttackActionBuilder.Build(
            WeaponsAttackStep.ActionSelection,
            hasAttacker: true,
            attackerIsImmobile: false,
            canFireWeapons: false,
            turnTorsoLabel: "Turn Torso",
            selectTargetLabel: "Select Target",
            turnTorso: null,
            selectTarget: () => { },
            state).ToList();

        var action = actions.ShouldHaveSingleItem();
        action.Label.ShouldBe("Skip Attack");
    }

    [Fact]
    public void Build_TargetSelection_UsesStatePrimaryAction()
    {
        var state = CreateState(canExecute: true, label: "Declare Attack");

        var actions = WeaponsAttackActionBuilder.Build(
            WeaponsAttackStep.TargetSelection,
            hasAttacker: true,
            attackerIsImmobile: false,
            canFireWeapons: true,
            turnTorsoLabel: "Turn Torso",
            selectTargetLabel: "Select Target",
            turnTorso: () => { },
            selectTarget: () => { },
            state).ToList();

        var action = actions.ShouldHaveSingleItem();
        action.Label.ShouldBe("Declare Attack");
        action.IsPrimaryAction.ShouldBeTrue();
        action.OnExecute();
        state.Received(1).ExecutePlayerAction();
    }

    [Fact]
    public void Build_TargetSelection_OmitsPrimaryAction_WhenStateCannotExecute()
    {
        var state = CreateState(canExecute: false);

        var actions = WeaponsAttackActionBuilder.Build(
            WeaponsAttackStep.TargetSelection,
            hasAttacker: true,
            attackerIsImmobile: false,
            canFireWeapons: true,
            turnTorsoLabel: "Turn Torso",
            selectTargetLabel: "Select Target",
            turnTorso: () => { },
            selectTarget: () => { },
            state).ToList();

        actions.ShouldBeEmpty();
    }

    [Fact]
    public void Build_UnknownStep_ReturnsEmpty()
    {
        var state = CreateState(canExecute: true);

        var actions = WeaponsAttackActionBuilder.Build(
            WeaponsAttackStep.SelectingUnit,
            hasAttacker: true,
            attackerIsImmobile: false,
            canFireWeapons: true,
            turnTorsoLabel: "Turn Torso",
            selectTargetLabel: "Select Target",
            turnTorso: () => { },
            selectTarget: () => { },
            state).ToList();

        actions.ShouldBeEmpty();
    }
}
