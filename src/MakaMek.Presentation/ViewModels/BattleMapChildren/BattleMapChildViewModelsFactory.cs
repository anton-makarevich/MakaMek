using Microsoft.Extensions.Logging;
using Sanet.Localization;
using Sanet.MakaMek.Core.Models.Game;
using Sanet.MakaMek.Core.Models.Game.Rules;
using Sanet.MakaMek.Map.Services;
using Sanet.MakaMek.Presentation.Models;
using Sanet.MakaMek.Presentation.ViewModels.BattleMapIndicators;
using Sanet.MakaMek.Presentation.ViewModels.Settings;
using Sanet.MakaMek.Presentation.ViewModels.Wrappers;
using Sanet.MakaMek.Services;

namespace Sanet.MakaMek.Presentation.ViewModels.BattleMapChildren;

/// <summary>
/// Composition factory for the battle map's child ViewModels and playback collaborators. The view
/// model injects it instead of constructing those collaborators, so the dependency graph stays in
/// the composition root. Parent-bound children receive accessors to the map, never the map itself,
/// and the accessors are only evaluated after the view model is constructed.
/// </summary>
public sealed class BattleMapChildViewModelsFactory(
    ILocalizationService localizationService,
    IRulesProvider rulesProvider,
    PhaseAnimationScheduler phaseAnimationScheduler,
    IPdfExportService? pdfExportService = null,
    IFileService? fileService = null,
    ITerrainBitmaskService? terrainBitmaskService = null,
    GamePresentationService? gamePresentation = null,
    IGameManager? gameManager = null)
{
    /// <summary>
    /// Creates every child collaborator for one battle map.
    /// </summary>
    /// <param name="parent">The battle map the children read state from and act on.</param>
    /// <param name="logger">The battle map's logger, used for the connection-status child.</param>
    /// <param name="dispatcherService">
    /// The dispatcher the battle map received. Children that marshal work or subscribe on a
    /// dispatcher must use the same one as their parent, not a separately resolved instance.
    /// </param>
    public BattleMapChildViewModels Create(
        BattleMapViewModel parent,
        ILogger logger,
        IDispatcherService dispatcherService) => new(
        new PhasePresentationCoordinator(
            phaseAnimationScheduler,
            dispatcherService,
            () => parent.Game,
            parent.ProcessCommand,
            parent.OnPresentedStateChanged,
            parent.NotifyStateChanged),
        new BattleMapPlaybackStreams(gamePresentation, dispatcherService, parent.BuildUnitStates),
        new WeaponAttackVisualPublisher(gamePresentation),
        new HighlightBoundaryOutlineTracker(terrainBitmaskService),
        new WeaponAttackIndicatorsViewModel(),
        new PhysicalAttackIndicatorsViewModel(),
        new InitiativeTracker(),
        new TurnNotificationsViewModel(
            localizationService,
            () => parent.Game,
            () => parent.ActivePlayerTint),
        new CommandFeedbackViewModel(localizationService, dispatcherService),
        new SquadNavigationViewModel(
            () => parent.CurrentState,
            () => parent.SelectedUnit,
            () => parent.TransitionPhaseStepState,
            () => parent.Game,
            () => parent.IsPresentationCatchingUp,
            unit => parent.SelectedUnit = unit),
        new UtilityPanelsViewModel(),
        new MapExportViewModel(
            localizationService,
            pdfExportService,
            fileService,
            () => parent.Game),
        new BattleMapSessionLifecycleViewModel(
            localizationService,
            () => parent.Game,
            game => parent.Game = game,
            () => parent.NavigationService,
            parent.NotifyStateChanged,
            gameManager,
            logger),
        new HeatProjectionViewModel(localizationService, rulesProvider),
        new HeatProjectionViewModel(localizationService, rulesProvider),
        new HexRenderConfigurationViewModel(),
        dispatcherService.CreateStandaloneConnectionStatus(logger));
}
