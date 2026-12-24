using System;
using System.Collections.Generic;
using System.Net.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Sanet.Localization;
using Sanet.Localization.Providers;
using Sanet.MakaMek.Assets.Configuration;
using Sanet.MakaMek.Assets.ResourceProviders;
using Sanet.MakaMek.Assets.Services;
using Sanet.MakaMek.Assets.Services.PackageReaders;
using Sanet.MakaMek.Avalonia.Controls.Services;
using Sanet.MakaMek.Avalonia.Converters;
using Sanet.MakaMek.Avalonia.Services;
using Sanet.MakaMek.Bots.Models;
using Sanet.MakaMek.Core.Models.Game;
using Sanet.MakaMek.Core.Models.Game.Dice;
using Sanet.MakaMek.Core.Models.Game.Factories;
using Sanet.MakaMek.Core.Models.Game.Mechanics;
using Sanet.MakaMek.Core.Models.Game.Mechanics.BattleValue;
using Sanet.MakaMek.Core.Models.Game.Mechanics.Mechs.Falling;
using Sanet.MakaMek.Core.Models.Game.Mechanics.PhysicalAttack;
using Sanet.MakaMek.Core.Models.Game.Mechanics.WeaponAttack;
using Sanet.MakaMek.Core.Models.Game.Phases;
using Sanet.MakaMek.Core.Models.Units.Pilots;
using Sanet.MakaMek.Core.Models.Game.Rules;
using Sanet.MakaMek.Core.Services;
using Sanet.MakaMek.Core.Services.Cryptography;
using Sanet.MakaMek.Core.Services.Transport;
using Sanet.MakaMek.Core.Services.Transport.Relay;
using Sanet.MakaMek.Core.Utils;
using Sanet.MakaMek.Localization;
using Sanet.MakaMek.Map.Factories;
using Sanet.MakaMek.Map.Models.Terrains;
using Sanet.MakaMek.Map.Pathfinding;
using Sanet.MakaMek.Map.Services;
using Sanet.MakaMek.Presentation;
using Sanet.MakaMek.Presentation.ViewModels;
using Sanet.MakaMek.Presentation.ViewModels.Maps;
using Sanet.MakaMek.Presentation.ViewModels.Settings;
using Sanet.MakaMek.Presentation.ViewModels.Setup;
using Sanet.MakaMek.Services;
using Sanet.MakaMek.Services.Avalonia;
using Sanet.Transport;
using Sanet.Transport.Rx;
using Sanet.Transport.SignalR.Client.Factories;
using Sanet.Transport.SignalR.Client.Relay;

namespace Sanet.MakaMek.Avalonia.DI;

public static class CoreServices
{
    public static void RegisterServices(this IServiceCollection services)
    {
        // A single HTTP client for all remote asset providers. Native hosts keep the MakaMek-Game
        // User-Agent because GitHub's anonymous Contents API rejects requests without one. A
        // browser head registers its own header-free client before this runs: a script-set
        // User-Agent is not CORS-safelisted there, so it turns every asset GET into a preflight
        // that the data bucket answers with 403 (see issue #1956).
        services.TryAddSingleton(_ =>
        {
            var client = new HttpClient();
            client.DefaultRequestHeaders.UserAgent.ParseAdd("MakaMek-Game");
            return client;
        });

        // Factory that maps AssetProviderConfigData to concrete IResourceStreamProvider instances.
        services.AddSingleton<IResourceStreamProviderFactory, ResourceStreamProviderFactory>();

        // Unit caching service — providers are resolved lazily from IAssetProviderConfigurationProvider
        // on first cache access, so users can add/remove/toggle providers in Settings and the
        // changes take effect on the next asset load without a restart.
        // TryAdd lets a host (e.g. the headless test harness) pre-register its own
        // IUnitCachingService for this registration to defer to.
        services.AddSingleton<MmuxUnitPackageReader>();
        services.TryAddSingleton<IUnitCachingService>(sp =>
        {
            var loggerFactory = sp.GetRequiredService<ILoggerFactory>();
            var configProvider = sp.GetRequiredService<IAssetProviderConfigurationProvider>();
            var providerFactory = sp.GetRequiredService<IResourceStreamProviderFactory>();
            var packageReader = sp.GetRequiredService<MmuxUnitPackageReader>();
            var emptyProviders = Array.Empty<IResourceStreamProvider>();
            return new UnitCachingService(emptyProviders, loggerFactory, packageReader, async () =>
            {
                var configs = await configProvider.GetActiveProviders(AssetType.Units);
                return providerFactory.CreateAll(configs);
            });
        });

        // Terrain cache collaborators: stateless helpers plus the reader/loader singletons.
        services.AddSingleton<ITerrainImageResolver, TerrainImageResolver>();
        services.AddSingleton<MmtxTerrainPackageReader>();
        services.AddSingleton<TerrainPackageLoader>();

        // Terrain caching service — same lazy pattern as units above.
        // TryAdd lets a host (e.g. the headless test harness) pre-register its own
        // ITerrainAssetService for this registration to defer to.
        services.TryAddSingleton<ITerrainAssetService>(sp =>
        {
            var loggerFactory = sp.GetRequiredService<ILoggerFactory>();
            var configProvider = sp.GetRequiredService<IAssetProviderConfigurationProvider>();
            var providerFactory = sp.GetRequiredService<IResourceStreamProviderFactory>();
            var emptyProviders = Array.Empty<IResourceStreamProvider>();
            return new TerrainCachingService(emptyProviders, loggerFactory, async () =>
            {
                var configs = await configProvider.GetActiveProviders(AssetType.Hexes);
                return providerFactory.CreateAll(configs);
            },
            sp.GetRequiredService<ITerrainImageResolver>(),
            sp.GetRequiredService<TerrainPackageLoader>());
        });

        // Register both image services
        services.AddSingleton<AvaloniaAssetImageService>(_ =>
            new AvaloniaAssetImageService("avares://Sanet.MakaMek.Avalonia/Assets"));
        services.AddSingleton<CachedImageService>();

        // Decodes MMUX v2 sprite atlases once per model for the board unit controls.
        services.AddSingleton<IUnitSpriteService, UnitSpriteService>();

        // Register a hybrid service that routes to the appropriate underlying service
        services.AddSingleton<IImageService>(sp =>
        {
            var avaloniaService = sp.GetRequiredService<AvaloniaAssetImageService>();
            var cachedService = sp.GetRequiredService<CachedImageService>();
            var terrainService = sp.GetService<ITerrainAssetService>();
            return new HybridImageService(avaloniaService, cachedService,
                sp.GetRequiredService<ILogger<HybridImageService>>(), terrainService);
        });

        // Register map preview renderer
        services.AddSingleton<IMapPreviewRenderer, SkiaMapPreviewRenderer>();

        services.AddSingleton<IMapResourceProvider>(sp =>
            new EmbeddedMapResourceProvider(
                sp.GetRequiredService<ILogger<EmbeddedMapResourceProvider>>(),
                new AssemblyResourceStreamProvider("json", typeof(App).Assembly)));
        services.AddSingleton<IFileService, AvaloniaFileService>();
        services.AddSingleton<IClipboardService, AvaloniaClipboardService>();

        services.AddSingleton<IPdfExportService, SkiaPdfExportService>();

        services.AddSingleton<IUnitsLoader, MmuxUnitsLoader>();

        // Every lobby session gets its own transient provider, so its cursor and name list are shared
        // by all local players in that session and reset when a new session is created.
        services.AddTransient<IPilotProvider>(sp => new PilotProvider(
            () => typeof(App).Assembly.GetManifestResourceStream(
                "Sanet.MakaMek.Avalonia.Resources.Pilots.pilot-names.txt"),
            sp.GetRequiredService<ILogger<PilotProvider>>()));

        services.AddLocalization(new EmbeddedResourcesProvider(
            typeof(LocalizationResourcesAnchor).Assembly,
            LocalizationResourcesAnchor.ResourceBaseName));
        services.AddSingleton<IAvaloniaResourcesLocator, AvaloniaResourcesLocator>();

        // Converters that consume ILocalizationService
        services.AddSingleton<ModifierToTextConverter>();
        services.AddSingleton<SegmentEventToTextConverter>();
        services.AddSingleton<ConsciousnessStatusConverter>();
        services.AddSingleton<MovementBreakdownConverter>();
        services.AddSingleton<HubStatusTextConverter>();
        services.AddSingleton<ConnectionStatusTextConverter>();
        services.AddSingleton<UnitStatusTextConverter>();

        // Converters that consume IAvaloniaResourcesLocator
        services.AddSingleton<ComponentStatusBackgroundConverter>();
        services.AddSingleton<EventTypeToBackgroundConverter>();
        services.AddSingleton<ConsciousnessColorConverter>();
        services.AddSingleton<SelectedItemToBrushConverter>();
        services.AddSingleton<HubStatusBackgroundConverter>();
        services.AddSingleton<ConnectionStatusBackgroundConverter>();

        // Register RxTransportPublisher for local players
        services.AddSingleton<RxTransportPublisher>();

        // Combat UiStates are composed by a presentation-layer factory so the board view model does
        // not construct the selection policies and range analyzers itself.
        services.AddCombatUiStateFactory();
        services.AddBattleMapServices();

        // Register CommandTransportAdapter with just the RxTransportPublisher initially
        // The network publisher will be added dynamically when needed. Both the adapter and the
        // command publisher are singletons so GameManager, GameConnector, ViewModels and the
        // local games all share ONE command pipeline: publishers added by GameConnector (LAN /
        // relay) must be visible to the adapter that games publish through and subscribe to.
        // Transient lifetimes silently split the pipeline — commands never reach the network.
        services.AddSingleton<CommandTransportAdapter>(sp =>
        {
            var rxPublisher = sp.GetRequiredService<RxTransportPublisher>();
            var loggerFactory = sp.GetRequiredService<ILoggerFactory>();
            return new CommandTransportAdapter(loggerFactory, rxPublisher);
        });

        services.AddSingleton<ICommandPublisher, CommandPublisher>();
        services.AddSingleton<IRulesProvider, TotalWarfareRulesProvider>();
        services.AddSingleton<IComponentProvider, ClassicBattletechComponentProvider>();
        services.AddSingleton<IMechFactory, MechFactory>();
        services.AddSingleton<IDiceRoller, RandomDiceRoller>();
        services.AddSingleton<IDamageTransferCalculator, DamageTransferCalculator>();
        services.AddSingleton<ICriticalHitsCalculator, CriticalHitsCalculator>();
        services.AddSingleton<IHullBreachCalculator, HullBreachCalculator>();
        services.AddSingleton<IConsciousnessCalculator, ConsciousnessCalculator>();
        services.AddSingleton<IHeatEffectsCalculator, HeatEffectsCalculator>();
        services.AddSingleton<IToHitCalculator, ToHitCalculator>();
        services.AddSingleton<IUnitBattleValueCalculator, MechBattleValueCalculator>();
        services.AddSingleton<IBattleValueCalculator, BattleValueCalculator>();
        services.AddSingleton<IPhysicalAttackCalculator, PhysicalAttackCalculator>();
        services.AddSingleton<IPhysicalAttackResolver, PhysicalAttackResolver>();
        services.AddSingleton<IPhysicalAttackEligibility, PhysicalAttackEligibility>();
        services.AddSingleton<IMovementAttackValidator, MovementAttackValidator>();
        services.AddSingleton<IPilotingSkillCalculator, PilotingSkillCalculator>();
        services.AddSingleton<PilotingSkillModifierCalculator>();
        services.AddSingleton<IFallingDamageCalculator, FallingDamageCalculator>();
        services.AddSingleton<FallingDamageResolver>();
        services.AddSingleton<IFallProcessor, FallProcessor>();
        services.AddSingleton<IPhaseManager, BattleTechPhaseManager>();
        services.AddSingleton<IWeaponAttackResolver, WeaponAttackResolver>();
        services.AddSingleton<IGameFactory, GameFactory>();
        services.AddSingleton<IHexMovementRules, HexMovementRules>();
        services.AddSingleton<IHexJumpRules, HexJumpRules>();
        services.AddSingleton<BattleMapCollaboratorFactories>();
        services.AddSingleton<IBiomeTerrainCompatibilityPolicy>(sp =>
            new BiomeTerrainCompatibilityPolicy(sp.GetService<ITerrainAssetService>()));
        services.AddSingleton<IBattleMapFactory, BattleMapFactory>();
        services.AddSingleton<ITerrainBitmaskService, TerrainBitmaskService>();
        services.AddSingleton<ITransportFactory, SignalRTransportFactory>();
        services.AddSingleton<IOnlineStatusForwarder, OnlineStatusForwarder>();
        services.TryAddSingleton<IOnlineSessionLifetime, NoOpOnlineSessionLifetime>();
        services.AddSingleton<IGameManager, GameManager>();
        services.AddTransient<IGameConnector, GameConnector>();
        services.AddSingleton<IDispatcherService, AvaloniaDispatcherService>();
        services.AddSingleton<IHashService, HashService>();
        services.AddSingleton<IBotManager, BotManager>();
        services.AddSingleton<IPlatformService, AvaloniaPlatformService>();

        // Shared in-memory configuration source that populates the RelayClient section for all heads.
        // Defaults come from build-time-embedded Demo hub values (DemoHubDefaults); use the
        // in-app Settings to add/edit hubs for development.
        services.AddSingleton<IConfiguration>(_ =>
        {
            var configuration = new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?>
                {
                    [RelayClientOptions.SectionName + ":BaseUrl"] = DemoHubDefaults.BaseUrl,
                    [RelayClientOptions.SectionName + ":ApiKey"] = DemoHubDefaults.ApiKey
                })
                .Build();
            return configuration;
        });

        // Relay publisher factory — shared, creates relay publishers for online hosts.
        services.AddSingleton<IPublisherFactory, RelayPublisherFactory>();

        // Relay hub configuration — seeds the built-in Demo hub from RelayClientOptions
        // (MAKAMEK_RELAY_BASE_URL / MAKAMEK_RELAY_API_KEY) and persists user-defined hubs.
        services.AddSingleton<IRelayHubConfigurationProvider, RelayHubConfigurationProvider>();

        // Asset provider configuration — seeds the built-in data bucket provider and persists
        // user-defined providers (see issues #1332 / #1333). The bucket is the only built-in
        // source: the GitHub Contents API is rate limited for anonymous callers
        // (60 requests/hour/IP), so it is available as an optional provider added in Settings
        // (e.g. to test unreleased assets from a branch) rather than as a default.
        services.AddSingleton<IAssetProviderConfigurationProvider>(sp =>
        {
            var cachingService = sp.GetRequiredService<IFileCachingService>();
            var loggerFactory = sp.GetRequiredService<ILoggerFactory>();
            var defaults = new List<AssetProviderConfigData>
            {
                new(
                    "bucket",
                    ProviderType.Bucket,
                    AssetType.Units,
                    "https://data-preview.makamek.nl",
                    IsActive: true,
                    IsDefault: true,
                    SortOrder: 0),
                new(
                    "bucket-hexes",
                    ProviderType.Bucket,
                    AssetType.Hexes,
                    BucketDefaults.BaseUrl,
                    IsActive: true,
                    IsDefault: true,
                    SortOrder: 0)
            };
            return new AssetProviderConfigurationProvider(
                defaults,
                cachingService,
                loggerFactory.CreateLogger<AssetProviderConfigurationProvider>());
        });

        // Relay room client — reads the active hub configuration from IRelayHubConfigurationProvider
        // on every request instead of a frozen options snapshot.
        services.AddOptions<RelayClientOptions>()
            .BindConfiguration(RelayClientOptions.SectionName);
        services.AddHttpClient<IRelayRoomClient, RelayRoomClient>();
    }

    public static void RegisterViewModels(this IServiceCollection services)
    {
        services.AddTransient<MainMenuViewModel>();
        services.AddTransient<StartNewGameViewModel>();
        services.AddTransient<JoinGameViewModel>();
        services.AddTransient<BattleMapViewModel>();
        services.AddTransient<EndGameViewModel>();
        services.AddTransient<AboutViewModel>();
        services.AddTransient<AssetLoadingViewModel>();
        services.AddTransient<SettingsViewModel>();

        // Child view model of the new-game screen, wired here so neither screen builds its
        // collaborators itself.
        services.AddTransient<MapGenerationService>();
        services.AddTransient<AvailableMapsService>();
        services.AddTransient<MapSourceFilter>();
        services.AddTransient<MapConfigViewModel>();

        // New-game setup graph: the lobby session and its helpers, plus the factory that bundles the
        // coordinator collaborators for each setup screen.
        services.AddTransient<GameSetupSession>();
        services.AddTransient<RandomUnitSelector>();
        services.AddTransient<DefaultPlayerStore>();
        services.AddTransient<GameSetupDialogService>(sp =>
            new GameSetupDialogService(
                sp.GetRequiredService<IMechFactory>(),
                sp.GetRequiredService<IBattleValueCalculator>(),
                tint => new ColorPickerViewModel(tint)));
        services.AddTransient<LocalPlayerCommands>(sp => new LocalPlayerCommands(
            sp.GetRequiredService<IBotManager>(),
            sp.GetRequiredService<ILogger<LocalPlayerCommands>>(),
            sp.GetRequiredService<ILocalizationService>(),
            sp.GetRequiredService<IDispatcherService>()));
        services.AddTransient<HostingHubProbe>();
        services.AddTransient<RoomCodeClipboardReader>();
        services.AddTransient<LobbyMapPreview>();
        services.AddTransient<SetupDependenciesFactory>();
    }

    /// <summary>
    /// Settings-screen coordinators. Registered separately from the view model so the screen receives
    /// them through constructor injection instead of building its collaborators.
    /// </summary>
    public static void RegisterSettingsServices(this IServiceCollection services)
    {
        services.AddTransient<HubSettingsService>();
        services.AddTransient<AssetProviderSettingsService>();
        services.AddTransient<AssetCacheService>();
        services.AddSingleton<GamePresentationService>();
    }
}