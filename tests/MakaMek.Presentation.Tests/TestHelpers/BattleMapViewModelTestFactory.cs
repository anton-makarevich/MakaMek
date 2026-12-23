using Microsoft.Extensions.Logging;
using Sanet.Localization;
using Sanet.MakaMek.Assets.Services;
using Sanet.MakaMek.Core.Models.Game;
using Sanet.MakaMek.Core.Models.Game.Rules;
using Sanet.MakaMek.Core.Services.Transport;
using Sanet.MakaMek.Map.Services;
using Sanet.MakaMek.Presentation.Models;
using Sanet.MakaMek.Presentation.UiStates;
using Sanet.MakaMek.Presentation.ViewModels;
using Sanet.MakaMek.Presentation.ViewModels.BattleMapChildren;
using Sanet.MakaMek.Presentation.ViewModels.Settings;
using Sanet.MakaMek.Services;

namespace Sanet.MakaMek.Presentation.Tests.TestHelpers;

/// <summary>
/// Builds <see cref="BattleMapViewModel"/> for tests with the same dependency signature the view
/// model used to expose, composing the DI-injected collaborators the composition root normally
/// supplies. Keeping this here means a constructor change touches one test helper instead of every
/// test construction.
/// </summary>
public static class BattleMapViewModelTestFactory
{
    public static BattleMapViewModel Create(
        IImageService imageService,
        ITerrainAssetService terrainAssetService,
        ILocalizationService localizationService,
        IDispatcherService dispatcherService,
        IRulesProvider rulesProvider,
        IPlatformService platformService,
        ICombatUiStateFactory combatUiStateFactory,
        ICommandPublisher commandPublisher,
        ILogger<BattleMapViewModel> logger,
        IPdfExportService? pdfExportService = null,
        IFileService? fileService = null,
        ITerrainBitmaskService? terrainBitmaskService = null,
        IUnitSpriteService? unitSpriteService = null,
        GamePresentationService? gamePresentation = null,
        IGameManager? gameManager = null)
    {
        var scheduler = new PhaseAnimationScheduler(
            new PhaseAnimationGate(),
            dispatcherService,
            TimeProvider.System);
        var uiStateFactory = new BattleMapUiStateFactory(combatUiStateFactory);
        var childViewModelsFactory = new BattleMapChildViewModelsFactory(
            localizationService,
            rulesProvider,
            scheduler,
            pdfExportService,
            fileService,
            terrainBitmaskService,
            gamePresentation,
            gameManager);

        return new BattleMapViewModel(
            imageService,
            terrainAssetService,
            localizationService,
            dispatcherService,
            platformService,
            commandPublisher,
            logger,
            uiStateFactory,
            childViewModelsFactory,
            terrainBitmaskService,
            unitSpriteService);
    }
}
