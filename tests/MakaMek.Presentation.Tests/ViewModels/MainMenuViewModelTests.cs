using AsyncAwaitBestPractices.MVVM;
using Microsoft.Extensions.Logging;
using NSubstitute;
using Sanet.MakaMek.Assets.Configuration;
using Sanet.MakaMek.Assets.ResourceProviders;
using Sanet.MakaMek.Assets.Services;
using Sanet.MakaMek.Bots.Models;
using Sanet.MakaMek.Core.Models.Game;
using Sanet.MakaMek.Core.Models.Game.Factories;
using Sanet.MakaMek.Core.Services;
using Sanet.MakaMek.Core.Services.Transport;
using Sanet.Transport.SignalR.Client.Relay;
using Sanet.MakaMek.Core.Utils;
using Sanet.Localization;
using Sanet.MakaMek.Map.Factories;
using Sanet.MakaMek.Presentation.ViewModels;
using Sanet.MakaMek.Presentation.ViewModels.Setup;
using Sanet.MakaMek.Presentation.ViewModels.Maps;
using Sanet.MakaMek.Presentation.ViewModels.Settings;
using Sanet.MakaMek.Map.Services;
using Sanet.MakaMek.Services;
using Sanet.MVVM.Core.Services;
using Shouldly;
using Sanet.MakaMek.Core.Models.Game.Mechanics.BattleValue;
using Sanet.MakaMek.Core.Models.Units.Pilots;

namespace Sanet.MakaMek.Presentation.Tests.ViewModels;

public class MainMenuViewModelTests
{
    private readonly MainMenuViewModel _sut;
    private readonly INavigationService _navigationService;
    private readonly IDispatcherService _dispatcherService;
    private readonly IUnitCachingService _unitCachingService = Substitute.For<IUnitCachingService>();
    private readonly ITerrainAssetService _terrainAssetService = Substitute.For<ITerrainAssetService>();
    private readonly ILocalizationService _localizationService = Substitute.For<ILocalizationService>();

    public MainMenuViewModelTests()
    {
        _navigationService = Substitute.For<INavigationService>();
        _dispatcherService = Substitute.For<IDispatcherService>();
        _dispatcherService.When(x => x.RunOnUIThread(Arg.Any<Action>()))
            .Do(ci => ci.Arg<Action>()());

        // Set up a default behavior for unit caching service
        _unitCachingService.GetAvailableModels().Returns(["LCT-1V", "SHD-2D"]);
        _terrainAssetService.GetLoadedBiomes().Returns(["grassland", "desert"]);

        // Set up a default behavior for localization service
        _localizationService.GetString("MainMenu_Loading_Content").Returns("Loading content...");
        _localizationService.GetString("MainMenu_Loading_Units").Returns("Loading units...");
        _localizationService.GetString("MainMenu_Loading_Biomes").Returns("Loading biomes...");
        _localizationService.GetString("MainMenu_Loading_UnitsProgress").Returns("Loading units {0}/{1}");
        _localizationService.GetString("MainMenu_Loading_BiomesProgress").Returns("Loading biomes {0}/{1}");
        _localizationService.GetString("MainMenu_Loading_NoItemsFound").Returns("No items found");
        _localizationService.GetString("MainMenu_Loading_NoUnitsFound").Returns("No units found");
        _localizationService.GetString("MainMenu_Loading_NoBiomesFound").Returns("No biomes found");
        _localizationService.GetString("MainMenu_Loading_ItemsLoaded").Returns("Loaded {0} items");
        _localizationService.GetString("MainMenu_Loading_UnitsLoaded").Returns("Loaded {0} units");
        _localizationService.GetString("MainMenu_Loading_BiomesLoaded").Returns("Loaded {0} biomes");
        _localizationService.GetString("MainMenu_Loading_Error").Returns("Error loading content: {0}");
        _localizationService.GetString("MainMenu_Loading_UnitsError").Returns("Error loading units: {0}");
        _localizationService.GetString("MainMenu_Loading_BiomesError").Returns("Error loading biomes: {0}");

        _sut = CreateSut();
        _sut.SetNavigationService(_navigationService);
    }

    private MainMenuViewModel CreateSut(int messageDelay = 0) =>
        new(CreateAssetLoadingViewModel(), messageDelay);

    private AssetLoadingViewModel CreateAssetLoadingViewModel() =>
        new(_unitCachingService,
            _terrainAssetService,
            _localizationService,
            _dispatcherService,
            Substitute.For<ILogger<AssetLoadingViewModel>>(),
            Substitute.For<IAssetProviderConfigurationProvider>(),
            Substitute.For<IResourceStreamProviderFactory>());

    private StartNewGameViewModel CreateStartNewGameViewModel(MapConfigViewModel mapConfig)
    {
        var unitsLoader = Substitute.For<IUnitsLoader>();
        var dispatcherService = Substitute.For<IDispatcherService>();
        var gameFactory = Substitute.For<IGameFactory>();
        var botManager = Substitute.For<IBotManager>();
        var clipboardService = Substitute.For<IClipboardService>();
        var mapPreviewRenderer = Substitute.For<IMapPreviewRenderer>();
        var relayHubConfigurationProvider = Substitute.For<IRelayHubConfigurationProvider>();
        var relayRoomClient = Substitute.For<IRelayRoomClient>();

        return new StartNewGameViewModel(
            new GameSetupSession(
                unitsLoader,
                dispatcherService,
                gameFactory,
                Substitute.For<IMechFactory>(),
                Substitute.For<IBattleValueCalculator>(),
                botManager,
                new DefaultPlayerStore(Substitute.For<IFileCachingService>()),
                new GameSetupDialogService(
                    Substitute.For<IMechFactory>(),
                    Substitute.For<IBattleValueCalculator>(),
                    tint => new ColorPickerViewModel(tint)),
                new LocalPlayerCommands(botManager),
                new RandomUnitSelector(),
                Substitute.For<IPilotProvider>()),
            new SetupDependenciesFactory(
                Substitute.For<IGameManager>(),
                Substitute.For<ICommandPublisher>(),
                dispatcherService,
                clipboardService,
                _localizationService,
                Substitute.For<IBattleMapFactory>(),
                Substitute.For<IGameConnector>(),
                new HostingHubProbe(
                    relayHubConfigurationProvider,
                    relayRoomClient,
                    Substitute.For<ILogger<HostingHubProbe>>()),
                new RoomCodeClipboardReader(clipboardService),
                new LobbyMapPreview(
                    mapPreviewRenderer,
                    Substitute.For<ILogger<LobbyMapPreview>>())),
            mapConfig,
            Substitute.For<IImageService>(),
            Substitute.For<ILogger<StartNewGameViewModel>>());
    }

    private JoinGameViewModel CreateJoinGameViewModel()
    {
        var botManager = Substitute.For<IBotManager>();
        var clipboardService = Substitute.For<IClipboardService>();
        var mapPreviewRenderer = Substitute.For<IMapPreviewRenderer>();
        var relayHubConfigurationProvider = Substitute.For<IRelayHubConfigurationProvider>();
        var relayRoomClient = Substitute.For<IRelayRoomClient>();

        return new JoinGameViewModel(
            new GameSetupSession(
                Substitute.For<IUnitsLoader>(),
                Substitute.For<IDispatcherService>(),
                Substitute.For<IGameFactory>(),
                Substitute.For<IMechFactory>(),
                Substitute.For<IBattleValueCalculator>(),
                botManager,
                new DefaultPlayerStore(Substitute.For<IFileCachingService>()),
                new GameSetupDialogService(
                    Substitute.For<IMechFactory>(),
                    Substitute.For<IBattleValueCalculator>(),
                    tint => new ColorPickerViewModel(tint)),
                new LocalPlayerCommands(botManager),
                new RandomUnitSelector(),
                Substitute.For<IPilotProvider>()),
            new SetupDependenciesFactory(
                Substitute.For<IGameManager>(),
                Substitute.For<ICommandPublisher>(),
                Substitute.For<IDispatcherService>(),
                clipboardService,
                _localizationService,
                Substitute.For<IBattleMapFactory>(),
                Substitute.For<IGameConnector>(),
                new HostingHubProbe(
                    relayHubConfigurationProvider,
                    relayRoomClient,
                    Substitute.For<ILogger<HostingHubProbe>>()),
                new RoomCodeClipboardReader(clipboardService),
                new LobbyMapPreview(
                    mapPreviewRenderer,
                    Substitute.For<ILogger<LobbyMapPreview>>())),
            _localizationService,
            Substitute.For<IImageService>(),
            Substitute.For<ILogger<JoinGameViewModel>>());
    }

    private static MapConfigViewModel CreateMapConfig()
    {
        var dispatcher = Substitute.For<IDispatcherService>();
        dispatcher.RunOnUIThread(Arg.InvokeDelegate<Action>());
        dispatcher.RunOnUIThread(Arg.InvokeDelegate<Func<Task>>());
        dispatcher.InvokeOnUIThread(Arg.Any<Action>())
            .Returns(ci =>
            {
                ci.Arg<Action>()();
                return Task.CompletedTask;
            });

        var localization = Substitute.For<ILocalizationService>();
        return new MapConfigViewModel(
            new MapGenerationService(
                Substitute.For<IBattleMapFactory>(),
                Substitute.For<IMapPreviewRenderer>()),
            new AvailableMapsService(
                Substitute.For<IMapResourceProvider>(),
                Substitute.For<IBattleMapFactory>(),
                Substitute.For<IMapPreviewRenderer>(),
                Substitute.For<IFileService>(),
                dispatcher,
                Substitute.For<ILogger<AvailableMapsService>>()),
            new MapSourceFilter(localization),
            dispatcher,
            Substitute.For<ILogger<MapConfigViewModel>>(),
            localization);
    }

    [Fact]
    public void Constructor_InitializesCommands()
    {
        // Assert
        _sut.StartNewGameCommand.ShouldNotBeNull();
        _sut.JoinGameCommand.ShouldNotBeNull();
        _sut.AboutCommand.ShouldNotBeNull();
        _sut.SettingsCommand.ShouldNotBeNull();
        _sut.Version.ShouldStartWith("v");
    }

    [Fact]
    public async Task StartNewGameCommand_WhenExecuted_NavigatesToStartNewGameViewModel()
    {
        // Arrange
        var command = _sut.StartNewGameCommand as IAsyncCommand;
        command.ShouldNotBeNull();
        var startVm = CreateStartNewGameViewModel(CreateMapConfig());
        _navigationService.GetNewViewModelAsync<StartNewGameViewModel>().Returns(startVm);

        // Act
        await command.ExecuteAsync();

        // Assert
        await _navigationService.Received(1).NavigateToViewModelAsync(startVm);
    }
    
    [Fact]
    public async Task StartNewGameCommand_ShouldThrow_WhenNavigationServiceDoesNotReturnStartNewGameViewModel()
    {
        // Arrange
        _navigationService.GetNewViewModelAsync<StartNewGameViewModel>().Returns((StartNewGameViewModel?)null);
        // Act & Assert
        (await Should.ThrowAsync<Exception>(async () => await ((IAsyncCommand)_sut.StartNewGameCommand)
            .ExecuteAsync())).Message.ShouldContain("StartNewGameViewModel is not registered");
    }
    
    [Fact]
    public async Task JoinGameCommand_WhenExecuted_NavigatesToJoinGameViewModel()
    {
        // Arrange
        var command = _sut.JoinGameCommand as IAsyncCommand;
        command.ShouldNotBeNull();
        var joinVm = CreateJoinGameViewModel();
        _navigationService.GetNewViewModelAsync<JoinGameViewModel>().Returns(joinVm);

        // Act
        await command.ExecuteAsync();

        // Assert
        await _navigationService.Received(1).NavigateToViewModelAsync(joinVm);
    }
    
    [Fact]
    public async Task JoinGameCommand_ShouldThrow_WhenNavigationServiceDoesNotReturnJoinGameViewModel()
    {
        // Arrange
        _navigationService.GetNewViewModelAsync<JoinGameViewModel>().Returns((JoinGameViewModel?)null);
        // Act & Assert
        (await Should.ThrowAsync<Exception>(async () => await ((IAsyncCommand)_sut.JoinGameCommand)
            .ExecuteAsync())).Message.ShouldContain("JoinGameViewModel is not registered");
    }
    
    [Fact]
    public async Task AboutCommand_WhenExecuted_NavigatesToAboutViewModel()
    {
        // Arrange
        var command = _sut.AboutCommand as IAsyncCommand;
        command.ShouldNotBeNull();
        var aboutVm = new AboutViewModel(
            Substitute.For<IExternalNavigationService>(),
            Substitute.For<ILocalizationService>());
        _navigationService.GetNewViewModelAsync<AboutViewModel>().Returns(aboutVm);

        // Act
        await command.ExecuteAsync();

        // Assert
        await _navigationService.Received(1).NavigateToViewModelAsync(aboutVm);
    }
    
    [Fact]
    public async Task AboutCommand_ShouldThrow_WhenNavigationServiceDoesNotReturnAboutViewModel()
    {
        // Arrange
        _navigationService.GetNewViewModelAsync<AboutViewModel>().Returns((AboutViewModel?)null);
        // Act & Assert
        (await Should.ThrowAsync<Exception>(async () => await ((IAsyncCommand)_sut.AboutCommand)
            .ExecuteAsync())).Message.ShouldContain("AboutViewModel is not registered");
    }

    [Fact]
    public async Task SettingsCommand_WhenExecuted_NavigatesToSettingsViewModel()
    {
        // Arrange
        var command = _sut.SettingsCommand as IAsyncCommand;
        command.ShouldNotBeNull();
        var fileCachingService = Substitute.For<IFileCachingService>();
        var settingsLogger = Substitute.For<ILogger<SettingsViewModel>>();
        var hubConfigurationProvider = Substitute.For<IRelayHubConfigurationProvider>();
        var settingsVm = new SettingsViewModel(
            _localizationService,
            new AssetLoadingViewModel(
                _unitCachingService,
                _terrainAssetService,
                _localizationService,
                Substitute.For<IDispatcherService>(),
                Substitute.For<ILogger<AssetLoadingViewModel>>(),
                Substitute.For<IAssetProviderConfigurationProvider>(),
                Substitute.For<IResourceStreamProviderFactory>()),
            new HubSettingsService(
                hubConfigurationProvider,
                Substitute.For<IRelayRoomClient>(),
                _localizationService,
                Substitute.For<ILogger<HubSettingsService>>()),
            new AssetProviderSettingsService(
                Substitute.For<IAssetProviderConfigurationProvider>(),
                _unitCachingService,
                _terrainAssetService,
                _localizationService,
                Substitute.For<ILogger<AssetProviderSettingsService>>()),
            new GamePresentationService(
                fileCachingService,
                Substitute.For<ILogger<GamePresentationService>>()),
            new AssetCacheService(
                fileCachingService,
                _unitCachingService,
                _terrainAssetService),
            settingsLogger);
        _navigationService.GetNewViewModelAsync<SettingsViewModel>().Returns(settingsVm);

        // Act
        await command.ExecuteAsync();

        // Assert
        await _navigationService.Received(1).NavigateToViewModelAsync(settingsVm);
    }

    [Fact]
    public async Task SettingsCommand_ShouldThrow_WhenNavigationServiceDoesNotReturnSettingsViewModel()
    {
        // Arrange
        _navigationService.GetNewViewModelAsync<SettingsViewModel>().Returns((SettingsViewModel?)null);
        // Act & Assert
        (await Should.ThrowAsync<Exception>(async () => await ((IAsyncCommand)_sut.SettingsCommand)
            .ExecuteAsync())).Message.ShouldContain("SettingsViewModel is not registered");
    }

    [Fact]
    public async Task PreloadUnits_WhenExceptionThrown_SetsErrorTextAndKeepsLoadingTrue()
    {
        // Arrange
        const string errorMessage = "Test error message";
        _unitCachingService
            .GetAvailableModels()
            .Returns(Task.FromException<IEnumerable<string>>(new Exception(errorMessage)));
        
        var sut = CreateSut();
        sut.SetNavigationService(_navigationService);
        
        // Small delay to allow the background task to complete
        for (var i = 0; i < 100 && sut.IsLoading && !sut.LoadingText.Contains(errorMessage); i++)
            await Task.Delay(10);
        
        // Assert
        sut.LoadingText.ShouldContain(errorMessage);
        sut.IsLoading.ShouldBeTrue();
    }
    
    [Fact]
    public async Task PreloadUnits_WhenNoUnitsFound_SetsNoItemsFoundTextAndKeepsLoadingTrue()
    {
        // Arrange
        _unitCachingService.GetAvailableModels().Returns([]);
        
        var sut = CreateSut();
        sut.SetNavigationService(_navigationService);
        
        // Small delay to allow the background task to complete
        for (var i = 0; i < 100 && sut.IsLoading && !sut.LoadingText.Contains("No units found"); i++)
            await Task.Delay(10);
        
        // Assert
        sut.LoadingText.ShouldContain("No units found");
        sut.IsLoading.ShouldBeTrue();
    }
    
    [Fact]
    public async Task PreloadBiomes_WhenExceptionThrown_SetsErrorTextAndKeepsLoadingTrue()
    {
        // Arrange
        const string errorMessage = "Test error message";
        _terrainAssetService
            .GetLoadedBiomes()
            .Returns(Task.FromException<IEnumerable<string>>(new Exception(errorMessage)));
        
        var sut = CreateSut();
        sut.SetNavigationService(_navigationService);
        
        // Small delay to allow the background task to complete
        for (var i = 0; i < 100 && sut.IsLoading && !sut.LoadingText.Contains(errorMessage); i++)
            await Task.Delay(10);
        
        // Assert
        sut.LoadingText.ShouldContain(errorMessage);
        sut.IsLoading.ShouldBeTrue();
    }
    
    [Fact]
    public async Task PreloadBiomes_WhenNoBiomesFound_SetsNoBiomesFoundTextAndKeepsLoadingTrue()
    {
        // Arrange
        _terrainAssetService.GetLoadedBiomes().Returns([]);
        
        var sut = CreateSut();
        sut.SetNavigationService(_navigationService);
        
        // Small delay to allow the background task to complete
        for (var i = 0; i < 100 && sut.IsLoading && !sut.LoadingText.Contains("No biomes found"); i++)
            await Task.Delay(10);
        
        // Assert
        sut.LoadingText.ShouldContain("No biomes found");
        sut.IsLoading.ShouldBeTrue();
    }

    [Fact]
    public void UnitLoadProgress_UpdatesLoadingTextAndLoadingProgress()
    {
        // Arrange
        var sut = CreateSut();
        sut.SetNavigationService(_navigationService);

        // Act
        _unitCachingService.LoadProgress += Raise.Event<EventHandler<ResourceLoadProgressEventArgs>>(
            new ResourceLoadProgressEventArgs(2, 5));

        // Assert
        sut.LoadingText.ShouldContain("Loading units 2/5");
        sut.LoadingProgress.ShouldBe(2d / 5);
    }

    [Fact]
    public void BiomeLoadProgress_UpdatesLoadingTextAndLoadingProgress()
    {
        // Arrange
        var sut = CreateSut();
        sut.SetNavigationService(_navigationService);

        // Act
        _terrainAssetService.LoadProgress += Raise.Event<EventHandler<ResourceLoadProgressEventArgs>>(
            new ResourceLoadProgressEventArgs(1, 4));

        // Assert
        sut.LoadingText.ShouldContain("Loading biomes 1/4");
        sut.LoadingProgress.ShouldBe(1d / 4);
    }

    [Fact]
    public void LoadingProgress_IsSetToOne_WhenBothPreloadsComplete()
    {
        // Arrange
        var sut = CreateSut();
        sut.SetNavigationService(_navigationService);

        // Act - both preloads report completion through progress events
        _unitCachingService.LoadProgress += Raise.Event<EventHandler<ResourceLoadProgressEventArgs>>(
            new ResourceLoadProgressEventArgs(5, 5));
        _terrainAssetService.LoadProgress += Raise.Event<EventHandler<ResourceLoadProgressEventArgs>>(
            new ResourceLoadProgressEventArgs(10, 10));

        // Assert
        sut.LoadingProgress.ShouldBe(1);
    }

    [Fact]
    public void LoadingProgress_ReflectsBothPreloads_WhenOneCompletesBeforeOther()
    {
        // Arrange
        var sut = CreateSut();
        sut.SetNavigationService(_navigationService);

        // Act - units complete (5/5) while biomes are still at partial progress (2/10)
        _unitCachingService.LoadProgress += Raise.Event<EventHandler<ResourceLoadProgressEventArgs>>(
            new ResourceLoadProgressEventArgs(5, 5));
        _terrainAssetService.LoadProgress += Raise.Event<EventHandler<ResourceLoadProgressEventArgs>>(
            new ResourceLoadProgressEventArgs(2, 10));

        // Assert - overall progress is derived from both loaded/total pairs, not just one
        sut.LoadingProgress.ShouldBe((5d + 2d) / (5d + 10d));
        sut.LoadingProgress.ShouldNotBe(1);
    }
}
