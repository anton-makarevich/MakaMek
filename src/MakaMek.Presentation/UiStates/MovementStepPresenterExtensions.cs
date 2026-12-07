using Sanet.MakaMek.Presentation.ViewModels.Wrappers;

namespace Sanet.MakaMek.Presentation.UiStates;

/// <summary>
/// The view-model effects of entering a movement step (the surface and facing selectors). Kept out
/// of <see cref="MovementState"/> so the state does not depend on the selector view models.
/// </summary>
internal static class MovementStepPresenterExtensions
{
    extension(IMovementHost host)
    {
        /// <summary>
        /// Runs the side effects of entering <paramref name="step"/>. The step is assigned by the
        /// state after this returns, which preserves the order the previous step objects had.
        /// </summary>
        public void Enter(MovementStep step)
        {
            switch (step)
            {
                case MovementStep.SelectingSurface when host.TargetHex is { } targetHex:
                    var selector = new SurfaceSelectorViewModel(
                        host.AvailableSurfaces,
                        surface =>
                        {
                            host.ViewModel.HideSurfaceSelector();
                            MovementPathController.HandleSurfaceSelection(host, surface);
                        },
                        host.ViewModel.LocalizationService,
                        () =>
                        {
                            host.ViewModel.HideSurfaceSelector();
                            host.TransitionTo(MovementStep.SelectingTargetHex);
                        });
                    host.ViewModel.ShowSurfaceSelector(targetHex, selector);
                    host.ViewModel.NotifyStateChanged();
                    break;

                case MovementStep.SelectingDirection when host.TargetHex is { } directionTarget
                                                           && host.PossibleDirections.Count > 0:
                    host.ViewModel.ShowDirectionSelector(directionTarget, host.PossibleDirections.Keys);
                    host.ViewModel.NotifyStateChanged();
                    break;
            }
        }
    }
}
