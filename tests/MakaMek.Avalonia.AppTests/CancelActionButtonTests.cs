using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Sanet.MakaMek.Avalonia;
using Sanet.MakaMek.Avalonia.Views;
using Sanet.MakaMek.Core.Models.Units;
using Sanet.MakaMek.Presentation.UiStates;
using Sanet.MakaMek.Presentation.ViewModels;
using Shouldly;

namespace MakaMek.Avalonia.AppTests;

/// <summary>
/// The explicit Cancel has to sit beside the confirmation it cancels, not somewhere else in the
/// overlay. These tests boot the real view and bind it to a state that offers both actions, so a
/// missing or misordered binding fails here instead of only in the running app.
/// </summary>
public class CancelActionButtonTests
{
    [Fact]
    public Task CancelButton_IsRenderedNextToThePrimaryAction() => HarnessSession.Run(() =>
    {
        var (window, view, _) = ShowBattleMapWithCancellableState();
        try
        {
            var primary = PrimaryButton(view);
            var pair = primary.Parent.ShouldBeOfType<StackPanel>();
            pair.Orientation.ShouldBe(Orientation.Horizontal);

            var buttons = pair.Children.OfType<Button>().ToList();
            buttons.Count.ShouldBe(2, "the pair renders exactly Cancel and the confirmation");
            var cancel = buttons[0];
            cancel.IsEffectivelyVisible.ShouldBeTrue();
            primary.IsEffectivelyVisible.ShouldBeTrue();

            var cancelLeft = cancel.TranslatePoint(new Point(0, 0), view).ShouldNotBeNull().X;
            var primaryLeft = primary.TranslatePoint(new Point(0, 0), view).ShouldNotBeNull().X;
            cancelLeft.ShouldBeLessThan(primaryLeft, "Cancel is placed before the confirmation");
        }
        finally
        {
            window.Close();
        }
    });

    [Fact]
    public Task ClickingCancel_DelegatesToTheCurrentState() => HarnessSession.Run(() =>
    {
        var (window, view, state) = ShowBattleMapWithCancellableState();
        try
        {
            var pair = PrimaryButton(view).Parent.ShouldBeOfType<StackPanel>();
            var cancel = pair.Children.OfType<Button>().First();

            Click(window, cancel);

            state.Received(1).CancelAction();
        }
        finally
        {
            window.Close();
        }
    });

    [Fact]
    public Task CancelButton_IsHidden_WhenTheStateCannotCancel() => HarnessSession.Run(() =>
    {
        var (window, view, state) = ShowBattleMapWithCancellableState();
        try
        {
            state.CanCancelAction.Returns(false);
            state.GetAvailableActions().Returns([]);

            var viewModel = (BattleMapViewModel)view.DataContext!;
            viewModel.NotifyStateChanged();
            Settle(window);

            var pair = PrimaryButton(view).Parent.ShouldBeOfType<StackPanel>();
            pair.Children.OfType<Button>().First().IsEffectivelyVisible.ShouldBeFalse();
            PrimaryButton(view).IsEffectivelyVisible.ShouldBeTrue();
        }
        finally
        {
            window.Close();
        }
    });

    [Fact]
    public Task Confirmation_IsNotDuplicatedByTheActionMenu() => HarnessSession.Run(() =>
    {
        var (window, view, state) = ShowBattleMapWithCancellableState();
        try
        {
            // The primary confirmation is rendered by the pair, so the action menu must not list it
            // a second time.
            state.GetAvailableActions().Returns(
            [
                new StateAction("Declare Attack", true, () => { }, IsPrimaryAction: true),
                new StateAction("Turn Torso", true, () => { })
            ]);
            var viewModel = (BattleMapViewModel)view.DataContext!;
            viewModel.NotifyStateChanged();
            Settle(window);

            viewModel.AvailableActions.Select(action => action.Label).ShouldBe(["Turn Torso"]);
            view.GetVisualDescendants().OfType<Button>()
                .Count(button => Equals(button.Content, "Declare Attack"))
                .ShouldBe(1);
        }
        finally
        {
            window.Close();
        }
    });

    private static Button PrimaryButton(Visual view) =>
        view.GetVisualDescendants().OfType<Button>()
            .Single(button => Equals(button.Content, "Declare Attack"));

    private static void Click(Window window, Control control)
    {
        var point = control.TranslatePoint(
            new Point(control.Bounds.Width / 2, control.Bounds.Height / 2), window)!.Value;
        window.MouseDown(point, MouseButton.Left);
        window.MouseUp(point, MouseButton.Left);
        Settle(window);
    }

    private static void Settle(Window window)
    {
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        Dispatcher.UIThread.RunJobs();
    }

    private static (Window Window, BattleMapView View, IUiState State)
        ShowBattleMapWithCancellableState()
    {
        var services = ((App)Application.Current!).ServiceProvider!;
        var viewModel = ActivatorUtilities.CreateInstance<BattleMapViewModel>(
            services, new TestDispatcherService());

        var state = Substitute.For<IUiState>();
        state.CanExecutePlayerAction.Returns(true);
        state.CanCancelAction.Returns(true);
        state.PlayerActionLabel.Returns("Declare Attack");
        state.ActionLabel.Returns("Select target");
        state.IsActionRequired.Returns(true);
        state.SelectedUnit.Returns((IUnit?)null);
        state.GetAvailableActions().Returns([]);
        SetCurrentState(viewModel, state);
        viewModel.NotifyStateChanged();

        var view = new BattleMapView { DataContext = viewModel };
        var window = new Window { Width = 1280, Height = 800, Content = view };
        window.Show();
        Settle(window);
        return (window, view, state);
    }

    private static void SetCurrentState(BattleMapViewModel viewModel, IUiState state)
    {
        typeof(BattleMapViewModel).GetProperty(nameof(BattleMapViewModel.CurrentState))!
            .GetSetMethod(true)!.Invoke(viewModel, [state]);
    }
}
