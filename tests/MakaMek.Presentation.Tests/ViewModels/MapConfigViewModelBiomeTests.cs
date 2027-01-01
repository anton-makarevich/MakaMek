using System.Reactive.Concurrency;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using NSubstitute;
using Sanet.Localization;
using Sanet.MakaMek.Assets.Models.Terrains;
using Sanet.MakaMek.Assets.Services;
using Sanet.MakaMek.Core.Services;
using Sanet.MakaMek.Map.Data;
using Sanet.MakaMek.Map.Factories;
using Sanet.MakaMek.Map.Generators;
using Sanet.MakaMek.Map.Models;
using Sanet.MakaMek.Map.Models.Terrains;
using Sanet.MakaMek.Map.Services;
using Sanet.MakaMek.Presentation.ViewModels;
using Sanet.MakaMek.Presentation.ViewModels.Maps;
using Sanet.MakaMek.Presentation.Tests.TestHelpers;
using Sanet.MakaMek.Services;
using Shouldly;

namespace Sanet.MakaMek.Presentation.Tests.ViewModels;

public class MapConfigViewModelBiomeTests
{
    private const string Grasslands = "makamek.biomes.grasslands";
    private const string Snow = "makamek.biomes.snow";
    private const string Desert = "makamek.biomes.desert";
    private const string Moon = "makamek.biomes.moon";

    private readonly IBattleMapFactory _mapFactory = Substitute.For<IBattleMapFactory>();
    private readonly MutableBiomeSupportLookup _biomeLookup = new();
    private readonly IMapPreviewRenderer _previewRenderer = Substitute.For<IMapPreviewRenderer>();
    private readonly ITerrainAssetService _terrainAssetService = Substitute.For<ITerrainAssetService>();
    private readonly IMapResourceProvider _mapResourceProvider = Substitute.For<IMapResourceProvider>();
    private readonly IFileService _fileService = Substitute.For<IFileService>();
    private readonly IDispatcherService _dispatcherService = Substitute.For<IDispatcherService>();
    private readonly ILocalizationService _localizationService = Substitute.For<ILocalizationService>();
    private readonly ILogger<MapConfigViewModel> _logger = Substitute.For<ILogger<MapConfigViewModel>>();

    public MapConfigViewModelBiomeTests()
    {
        var realMapFactory = new BattleMapFactory(
            compatibilityPolicy: new BiomeTerrainCompatibilityPolicy(_biomeLookup));
        _mapFactory.GenerateMap(Arg.Any<int>(), Arg.Any<int>(), Arg.Any<ITerrainGenerator>())
            .Returns(ci => (BattleMap)new BattleMapFactory().CreateEmpty(ci.ArgAt<int>(0), ci.ArgAt<int>(1)));
        _mapFactory.CreateFromData(Arg.Any<BattleMapData>())
            .Returns(ci => realMapFactory.CreateFromData(ci.Arg<BattleMapData>()));
        _mapFactory.CreateWithBiome(Arg.Any<IBattleMap>(), Arg.Any<string>())
            .Returns(ci => realMapFactory.CreateWithBiome(ci.ArgAt<IBattleMap>(0), ci.ArgAt<string>(1)));
        _previewRenderer.GeneratePreview(Arg.Any<IBattleMap>(), Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<object?>(new object()));
        _dispatcherService.RunOnUIThread(Arg.InvokeDelegate<Action>());
        _dispatcherService.RunOnUIThread(Arg.InvokeDelegate<Func<Task>>());
        _dispatcherService.InvokeOnUIThread(Arg.Any<Action>())
            .Returns(ci =>
            {
                ci.Arg<Action>()();
                return Task.CompletedTask;
            });
        _localizationService.GetString(Arg.Any<string>())
            .Returns(ci => ci.Arg<string>());
        _mapResourceProvider.GetAvailableMapsAsync()
            .Returns(Task.FromResult<IReadOnlyList<(string Name, BattleMapData MapData)>>([]));
    }

    private void SetupBiomes(params (string Id, string? Name)[] biomes)
    {
        _biomeLookup.Clear();
        _terrainAssetService.GetLoadedBiomes()
            .Returns(Task.FromResult(biomes.Select(biome => biome.Id)));
        foreach (var (id, name) in biomes)
        {
            _biomeLookup.Set(id, null);
            var manifest = name == null ? null : new BiomeManifest { Id = id, Name = name };
            _terrainAssetService.GetBiomeManifest(id)
                .Returns(Task.FromResult(manifest));
        }
    }

    private void SetupBiomesWithSupport(
        params (string Id, string? Name, IReadOnlySet<MakaMekTerrains>? SupportedTerrains)[] biomes)
    {
        _biomeLookup.Clear();
        _terrainAssetService.GetLoadedBiomes()
            .Returns(Task.FromResult(biomes.Select(biome => biome.Id)));
        foreach (var (id, name, supported) in biomes)
        {
            _biomeLookup.Set(id, supported);
            var manifest = name == null
                ? null
                : new BiomeManifest { Id = id, Name = name, SupportedTerrains = supported };
            _terrainAssetService.GetBiomeManifest(id)
                .Returns(Task.FromResult(manifest));
        }
    }

    private void SetupAvailableMaps(params (string Name, string Biome)[] maps)
    {
        _mapResourceProvider.GetAvailableMapsAsync()
            .Returns(Task.FromResult<IReadOnlyList<(string Name, BattleMapData MapData)>>(
                maps.Select(map => (map.Name, CreateMapData(map.Biome))).ToList()));
    }

    private void SetupAvailableMapsWithTerrains(params (string Name, string Biome, TerrainData[] Terrains)[] maps)
    {
        _mapResourceProvider.GetAvailableMapsAsync()
            .Returns(Task.FromResult<IReadOnlyList<(string Name, BattleMapData MapData)>>(
                maps.Select(map => (map.Name, CreateMapDataWithTerrains(map.Biome, map.Terrains))).ToList()));
    }

    private static BattleMapData CreateMapDataWithTerrains(string biome, params TerrainData[] terrains) => new()
    {
        Biome = biome,
        HexData =
        [
            new HexData
            {
                Coordinates = new HexCoordinateData(1, 1),
                Terrains = terrains
            }
        ]
    };

    private static IReadOnlySet<MakaMekTerrains> ClearAndRough() =>
        new HashSet<MakaMekTerrains> { MakaMekTerrains.Clear, MakaMekTerrains.Rough };

    private static BattleMapData CreateMapData(string biome) => new()
    {
        Biome = biome,
        HexData =
        [
            new HexData
            {
                Coordinates = new HexCoordinateData(1, 1),
                Terrains = [new TerrainData { Type = MakaMekTerrains.Clear }]
            }
        ]
    };

    private MapConfigViewModel CreateSut(IDispatcherService? dispatcherService = null)
    {
        dispatcherService ??= _dispatcherService;
        return new MapConfigViewModel(
            new MapGenerationService(_mapFactory, _previewRenderer, _terrainAssetService),
            new AvailableMapsService(
                _mapResourceProvider,
                _mapFactory,
                _previewRenderer,
                _fileService,
                dispatcherService,
                Substitute.For<ILogger<AvailableMapsService>>()),
            new MapSourceFilter(_localizationService),
            dispatcherService,
            _logger,
            _localizationService);
    }

    [Fact]
    public async Task LoadBiomes_ShowsDisplayNames_AndFallsBackToBiomeId()
    {
        SetupBiomes((Grasslands, "Grasslands"), ("makamek.biomes.unknown", null));
        SetupAvailableMaps(("Map1", Grasslands), ("Map2", "makamek.biomes.unknown"));

        var sut = CreateSut();
        await sut.LoadBiomesAsync();

        sut.BiomeOptions.Select(option => option.Name).ShouldBe(["Grasslands", "makamek.biomes.unknown"]);
        var items = sut.AvailableMaps.OfType<MapPreviewItem>().ToList();
        items[0].DefaultBiomeName.ShouldBe("Grasslands");
        items[1].DefaultBiomeName.ShouldBe("makamek.biomes.unknown");
        sut.GeneratedMapBiomeName.ShouldBe("Grasslands");
    }

    [Fact]
    public async Task IsBiomeOverrideVisible_IsFalse_WhenNoOrOnlyDefaultBiomeLoaded()
    {
        SetupBiomes((Grasslands, "Grasslands"));
        SetupAvailableMaps(("Map1", Grasslands));
        var sut = CreateSut();
        await sut.LoadBiomesAsync();

        sut.IsBiomeOverrideVisible.ShouldBeFalse();
        sut.SelectedBiome!.Id.ShouldBe(Grasslands);

        SetupBiomes();
        var emptySut = CreateSut();
        await emptySut.LoadBiomesAsync();

        emptySut.IsBiomeOverrideVisible.ShouldBeFalse();
    }

    [Fact]
    public async Task IsBiomeOverrideVisible_IsTrue_WhenLoadedBiomeDiffers_AndPreselectsDefault()
    {
        SetupBiomes((Grasslands, "Grasslands"), (Snow, "Snow"));
        SetupAvailableMaps(("Map1", Grasslands));

        var sut = CreateSut();
        await sut.LoadBiomesAsync();

        sut.IsBiomeOverrideVisible.ShouldBeTrue();
        sut.SelectedBiome.ShouldNotBeNull();
        sut.SelectedBiome.Id.ShouldBe(Grasslands);
        sut.SelectedBiome.IsAvailable.ShouldBeTrue();
        sut.BiomeOptions.Select(option => option.Id).ShouldBe([Grasslands, Snow]);
    }

    [Fact]
    public async Task DefaultBiome_WhenUnavailable_IsPreselectedAsPlaceholder_AndUsesOriginalMap()
    {
        SetupBiomes((Grasslands, "Grasslands"), (Snow, "Snow"));
        SetupAvailableMaps(("Desert Map", Desert));

        var sut = CreateSut();
        await sut.LoadBiomesAsync();
        var originalMap = sut.SelectedMap!.Map;

        sut.IsBiomeOverrideVisible.ShouldBeTrue();
        sut.SelectedBiome.ShouldNotBeNull();
        sut.SelectedBiome.Id.ShouldBe(Desert);
        sut.SelectedBiome.IsAvailable.ShouldBeFalse();
        sut.SelectedBiome.Name.ShouldBe(Desert);

        sut.IsBiomeOverrideEnabled = true;

        sut.Map.ShouldBeSameAs(originalMap);
    }

    [Fact]
    public async Task SelectingLoadedAlternative_CreatesEffectiveMap_WithoutMutatingSource()
    {
        SetupBiomes((Grasslands, "Grasslands"), (Snow, "Snow"));
        var source = (BattleMap)new BattleMapFactory().CreateEmpty(8, 7);
        var sourceHex = new Hex(new HexCoordinates(2, 3), 2);
        sourceHex.AddTerrain(new LightWoodsTerrain());
        source.AddHex(sourceHex);
        _mapFactory.CreateFromData(Arg.Any<BattleMapData>()).Returns(source);
        SetupAvailableMaps(("Sparse Map", Grasslands));

        var sut = CreateSut();
        await sut.LoadBiomesAsync();
        var mapNotifications = 0;
        sut.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName == nameof(MapConfigViewModel.Map)) mapNotifications++;
        };

        sut.IsBiomeOverrideEnabled = true;
        sut.SelectedBiome = sut.BiomeOptions.Single(option => option.Id == Snow);

        var effective = sut.Map.ShouldNotBeNull();
        effective.ShouldNotBeSameAs(source);
        effective.Width.ShouldBe(8);
        effective.Height.ShouldBe(7);
        effective.Biome.ShouldBe(Snow);
        var effectiveHex = effective.GetHex(new HexCoordinates(2, 3));
        effectiveHex.ShouldNotBeNull();
        effectiveHex.Biome.ShouldBe(Snow);
        effectiveHex.Level.ShouldBe(2);
        effectiveHex.HasTerrain(MakaMekTerrains.LightWoods).ShouldBeTrue();
        mapNotifications.ShouldBeGreaterThan(0);

        source.Biome.ShouldBe(Grasslands);
        sourceHex.Biome.ShouldBe(Grasslands);

        sut.SelectedBiome = sut.BiomeOptions.Single(option => option.Id == Grasslands);
        sut.Map.ShouldBeSameAs(source);

        sut.IsBiomeOverrideEnabled = false;
        sut.Map.ShouldBeSameAs(source);
    }

    [Fact]
    public async Task DebouncedMapUpdate_DefersBiomeSelectionToDispatcher()
    {
        SetupBiomes((Grasslands, "Grasslands"), (Snow, "Snow"));
        SetupAvailableMaps(("Map1", Grasslands));
        var dispatcher = new ManualDispatcher(defer: true);
        var sut = CreateSut(dispatcher);
        var initialLoad = sut.LoadBiomesAsync();
        dispatcher.Drain();
        await initialLoad;
        dispatcher.Drain();
        await WaitForGeneratingToFinish(sut);
        sut.SelectedTabIndex = 1;
        dispatcher.Drain();
        sut.IsBiomeOverrideEnabled = true;
        dispatcher.Drain();
        sut.SelectedBiome = sut.BiomeOptions.Single(option => option.Id == Snow);
        dispatcher.Drain();

        dispatcher.Clear();
        sut.MapHeight = 20;
        await dispatcher.WaitForActionAsync();

        sut.IsGenerating.ShouldBeTrue();
        sut.Map.ShouldNotBeNull().Height.ShouldNotBe(20);

        dispatcher.Drain();
        await WaitUntilAsync(() =>
        {
            dispatcher.Drain();
            return !sut.IsGenerating && sut.Map?.Height == 20;
        });
        await WaitForGeneratingToFinish(sut);
        sut.SelectedBiome!.Id.ShouldBe(Snow);
        sut.Map!.Biome.ShouldBe(Snow);
        sut.Map.Height.ShouldBe(20);
    }

    [Fact]
    public async Task GenerateTab_Override_UsesEffectiveMapForPreview_AndUpdatesOnChange()
    {
        SetupBiomes((Grasslands, "Grasslands"), (Snow, "Snow"));
        SetupAvailableMaps(("Map1", Grasslands));
        IBattleMap? previewedMap = null;
        _previewRenderer.GeneratePreview(Arg.Any<IBattleMap>(), Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns(ci =>
            {
                previewedMap = ci.Arg<IBattleMap>();
                return Task.FromResult<object?>(new object());
            });

        var sut = CreateSut();
        await sut.LoadBiomesAsync();
        sut.SelectedTabIndex = 1;
        await WaitForGeneratingToFinish(sut);
        await sut.LastGeneratedPreviewTask;

        sut.IsBiomeOverrideEnabled = true;
        sut.SelectedBiome = sut.BiomeOptions.Single(option => option.Id == Snow);
        await sut.LastGeneratedPreviewTask;

        previewedMap.ShouldNotBeNull();
        previewedMap.Biome.ShouldBe(Snow);
        sut.Map.ShouldNotBeNull().Biome.ShouldBe(Snow);

        sut.IsBiomeOverrideEnabled = false;
        await sut.LastGeneratedPreviewTask;
        previewedMap!.Biome.ShouldBe(Grasslands);
    }

    [Fact]
    public async Task GenerateTab_Override_RendersPreviewFromEffectiveMap()
    {
        SetupBiomes((Grasslands, "Grasslands"), (Snow, "Snow"));
        SetupAvailableMaps(("Map1", Grasslands));
        IBattleMap? previewedMap = null;
        _previewRenderer.GeneratePreview(Arg.Any<IBattleMap>(), Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns(ci =>
            {
                previewedMap = ci.Arg<IBattleMap>();
                return Task.FromResult<object?>(new object());
            });

        var sut = CreateSut();
        await sut.LoadBiomesAsync();
        sut.SelectedTabIndex = 1;
        await WaitForGeneratingToFinish(sut);
        await sut.LastGeneratedPreviewTask;

        sut.IsBiomeOverrideEnabled = true;
        sut.SelectedBiome = sut.BiomeOptions.Single(option => option.Id == Snow);
        await sut.LastGeneratedPreviewTask;

        previewedMap.ShouldNotBeNull();
        previewedMap.Biome.ShouldBe(Snow);
        sut.Map.ShouldNotBeNull().Biome.ShouldBe(Snow);

        sut.IsBiomeOverrideEnabled = false;
        await sut.LastGeneratedPreviewTask;
        previewedMap!.Biome.ShouldBe(Grasslands);
    }

    [Fact]
    public async Task Override_RetainedWhenGeneratedMapRegenerates_AndResetOnTabSwitch()
    {
        SetupBiomes((Grasslands, "Grasslands"), (Snow, "Snow"));
        SetupAvailableMaps(("Map1", Grasslands));
        var sut = CreateSut();
        await sut.LoadBiomesAsync();
        sut.SelectedTabIndex = 1;

        sut.IsBiomeOverrideEnabled = true;
        sut.SelectedBiome = sut.BiomeOptions.Single(option => option.Id == Snow);
        var firstEffective = sut.Map.ShouldNotBeNull();
        firstEffective.Biome.ShouldBe(Snow);

        sut.MapHeight = 20;
        await WaitForGeneratingToFinish(sut);

        sut.IsBiomeOverrideEnabled.ShouldBeTrue();
        sut.SelectedBiome!.Id.ShouldBe(Snow);
        var regeneratedEffective = sut.Map.ShouldNotBeNull();
        regeneratedEffective.ShouldNotBeSameAs(firstEffective);
        regeneratedEffective.Height.ShouldBe(20);
        regeneratedEffective.Biome.ShouldBe(Snow);
        sut.GeneratedMapBiomeName.ShouldBe("Grasslands");

        sut.SelectedTabIndex = 0;

        sut.IsBiomeOverrideEnabled.ShouldBeFalse();
        sut.SelectedBiome!.Id.ShouldBe(Grasslands);
        sut.Map.ShouldBeSameAs(sut.SelectedMap!.Map);
        sut.SelectedMap.DefaultBiomeName.ShouldBe("Grasslands");
    }

    [Fact]
    public async Task Override_ResetsWhenSelectingDifferentMap()
    {
        SetupBiomes((Grasslands, "Grasslands"), (Snow, "Snow"));
        SetupAvailableMaps(("Map1", Grasslands), ("Map2", Grasslands));
        var sut = CreateSut();
        await sut.LoadBiomesAsync();
        var maps = sut.AvailableMaps.OfType<MapPreviewItem>().ToList();

        sut.IsBiomeOverrideEnabled = true;
        sut.SelectedBiome = sut.BiomeOptions.Single(option => option.Id == Snow);
        sut.Map.ShouldNotBeNull().Biome.ShouldBe(Snow);

        sut.SelectMap(maps[1]);

        sut.IsBiomeOverrideEnabled.ShouldBeFalse();
        sut.SelectedBiome!.Id.ShouldBe(Grasslands);
        sut.Map.ShouldBeSameAs(maps[1].Map);
        sut.Map!.Biome.ShouldBe(Grasslands);
        maps[1].DefaultBiomeName.ShouldBe("Grasslands");
    }

    [Fact]
    public async Task ImportedMap_OverrideApplies_AndPreviewKeepsOriginalDefault()
    {
        SetupBiomes((Grasslands, "Grasslands"), (Snow, "Snow"));
        const string mapJson = """
                               {
                                 "Biome": "makamek.biomes.grasslands",
                                 "HexData": [
                                   {
                                     "Coordinates": { "Q": 1, "R": 1 },
                                     "Terrains": [{ "Type": 0 }],
                                     "Level": 0
                                   }
                                 ]
                               }
                               """;
        _fileService.OpenFile(Arg.Any<string>())
            .Returns(Task.FromResult<(string? Name, string? Content)>(("Imported.json", mapJson)));
        var sut = CreateSut();
        await sut.LoadBiomesAsync();

        await sut.LoadMapCommand.ExecuteAsync();

        var imported = sut.SelectedMap.ShouldNotBeNull();
        imported.Name.ShouldBe("Imported");
        imported.DefaultBiomeName.ShouldBe("Grasslands");
        sut.IsBiomeOverrideVisible.ShouldBeTrue();
        sut.IsBiomeOverrideEnabled = true;
        sut.SelectedBiome = sut.BiomeOptions.Single(option => option.Id == Snow);

        sut.Map.ShouldNotBeNull().Biome.ShouldBe(Snow);
        imported.Map.Biome.ShouldBe(Grasslands);
        imported.DefaultBiomeName.ShouldBe("Grasslands");
    }

    [Fact]
    public async Task LoadBiomes_WhenTerrainServiceThrows_LogsErrorAndKeepsLoadedBiomes()
    {
        SetupBiomes((Grasslands, "Grasslands"));
        var sut = CreateSut();
        await sut.LoadBiomesAsync();
        var ex = new InvalidOperationException("boom");
        _terrainAssetService.GetLoadedBiomes()
            .Returns(_ => Task.FromException<IEnumerable<string>>(ex));
        _logger.ClearReceivedCalls();

        await sut.LoadBiomesAsync();

        sut.BiomeOptions.Select(option => option.Id).ShouldBe([Grasslands]);
        _logger.Received(1).Log(
            LogLevel.Error,
            Arg.Any<EventId>(),
            Arg.Any<object>(),
            ex,
            Arg.Any<Func<object, Exception?, string>>());
    }

    [Fact]
    public async Task ExportMapCommand_ExportsEffectiveMapBiome()
    {
        SetupBiomes((Grasslands, "Grasslands"), (Snow, "Snow"));
        SetupAvailableMaps(("Map1", Grasslands));
        string? savedJson = null;
        _fileService.SaveJsonFile(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<string>())
            .Returns(ci =>
            {
                savedJson = ci.ArgAt<string>(2);
                return Task.CompletedTask;
            });
        var sut = CreateSut();
        await sut.LoadBiomesAsync();
        sut.IsBiomeOverrideEnabled = true;
        sut.SelectedBiome = sut.BiomeOptions.Single(option => option.Id == Snow);

        await sut.ExportMapCommand.ExecuteAsync();

        savedJson.ShouldNotBeNull();
        var exported = JsonSerializer.Deserialize<BattleMapData>(savedJson);
        exported.ShouldNotBeNull();
        exported.Biome.ShouldBe(Snow);
        exported.HexData.Single().Coordinates.ShouldBe(new HexCoordinateData(1, 1));
    }

    [Fact]
    public async Task Regeneration_WithUnchangedBiomeOptions_DoesNotRebuildOptions()
    {
        SetupBiomes((Grasslands, "Grasslands"), (Snow, "Snow"));
        SetupAvailableMaps(("Map1", Grasslands));
        var sut = CreateSut();
        await sut.LoadBiomesAsync();
        sut.SelectedTabIndex = 1;
        sut.IsBiomeOverrideEnabled = true;
        sut.SelectedBiome = sut.BiomeOptions.Single(option => option.Id == Snow);
        var selected = sut.SelectedBiome;
        var collectionChanges = 0;
        sut.BiomeOptions.CollectionChanged += (_, _) => collectionChanges++;

        sut.MapHeight = 20;
        await WaitForGeneratingToFinish(sut);

        collectionChanges.ShouldBe(0);
        sut.SelectedBiome.ShouldBeSameAs(selected);
    }

    [Fact]
    public async Task QueuedRegenerationRefresh_CannotOverwriteNewerTabAndMapSelection()
    {
        SetupBiomes((Grasslands, "Grasslands"), (Snow, "Snow"));
        SetupAvailableMaps(("Map1", Grasslands), ("Map2", Grasslands));
        var dispatcher = new ManualDispatcher();
        var sut = CreateSut(dispatcher);
        await sut.LoadBiomesAsync();
        sut.SelectedTabIndex = 1;
        sut.IsBiomeOverrideEnabled = true;
        sut.SelectedBiome = sut.BiomeOptions.Single(option => option.Id == Snow);
        sut.Map!.Biome.ShouldBe(Snow);

        dispatcher.Defer = true;
        sut.MapHeight = 20;
        await dispatcher.WaitForActionAsync();
        dispatcher.ActionCount.ShouldBeGreaterThan(0);

        dispatcher.Defer = false;
        var maps = sut.AvailableMaps.OfType<MapPreviewItem>().ToList();
        sut.SelectedTabIndex = 0;
        sut.SelectMap(maps[1]);
        dispatcher.Drain();
        await WaitForGeneratingToFinish(sut);

        sut.IsBiomeOverrideEnabled.ShouldBeFalse();
        sut.SelectedBiome!.Id.ShouldBe(Grasslands);
        sut.Map.ShouldBeSameAs(maps[1].Map);
        sut.Map!.Biome.ShouldBe(Grasslands);
    }

    [Fact]
    public async Task QueuedEffectiveMapUpdate_UsesCurrentSelectionWhenDispatched()
    {
        SetupBiomes((Grasslands, "Grasslands"), (Snow, "Snow"));
        SetupAvailableMaps(("Map1", Grasslands), ("Map2", Grasslands));
        var dispatcher = new ManualDispatcher();
        var sut = CreateSut(dispatcher);
        await sut.LoadBiomesAsync();
        sut.SelectedBiome = sut.BiomeOptions.Single(option => option.Id == Snow);

        dispatcher.Defer = true;
        sut.IsBiomeOverrideEnabled = true;
        dispatcher.ActionCount.ShouldBe(1);

        dispatcher.Defer = false;
        var maps = sut.AvailableMaps.OfType<MapPreviewItem>().ToList();
        sut.SelectMap(maps[1]);
        dispatcher.Drain();

        sut.IsBiomeOverrideEnabled.ShouldBeFalse();
        sut.Map.ShouldBeSameAs(maps[1].Map);
        sut.Map!.Biome.ShouldBe(Grasslands);
    }

    [Fact]
    public async Task LoadBiomes_AppliesLoadedStateOnUiThread()
    {
        SetupBiomes();
        SetupAvailableMaps(("Map1", Grasslands));
        var dispatcher = new ManualDispatcher();
        var sut = CreateSut(dispatcher);
        await WaitForGeneratingToFinish(sut);

        SetupBiomes((Grasslands, "Grasslands"), (Snow, "Snow"));
        dispatcher.Defer = true;
        var loadTask = sut.LoadBiomesAsync();

        loadTask.IsCompleted.ShouldBeFalse();
        sut.BiomeOptions.ShouldNotContain(option => option.Id == Snow);
        sut.AvailableMaps.OfType<MapPreviewItem>().Single().DefaultBiomeName.ShouldBe(Grasslands);

        dispatcher.Drain();
        await loadTask;
        dispatcher.Drain();

        sut.BiomeOptions.Select(option => option.Id).ShouldBe([Grasslands, Snow]);
        sut.AvailableMaps.OfType<MapPreviewItem>().Single().DefaultBiomeName.ShouldBe("Grasslands");
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task LoadAvailableMaps_WhenSelectTabInactive_DoesNotClearGeneratedOverride(bool hasMaps)
    {
        SetupBiomes((Grasslands, "Grasslands"), (Snow, "Snow"));
        var mapsTcs = new TaskCompletionSource<IReadOnlyList<(string Name, BattleMapData MapData)>>();
        _mapResourceProvider.GetAvailableMapsAsync().Returns(mapsTcs.Task);
        var sut = CreateSut();
        await sut.LoadBiomesAsync();

        sut.SelectedTabIndex = 1;
        sut.IsBiomeOverrideEnabled = true;
        sut.SelectedBiome = sut.BiomeOptions.Single(option => option.Id == Snow);
        sut.Map.ShouldNotBeNull().Biome.ShouldBe(Snow);

        IReadOnlyList<(string Name, BattleMapData MapData)> maps =
            hasMaps ? [("Map1", CreateMapData(Grasslands))] : [];
        mapsTcs.SetResult(maps);
        await WaitUntilAsync(() => !sut.IsLoadingMaps);

        sut.IsBiomeOverrideEnabled.ShouldBeTrue();
        sut.SelectedBiome!.Id.ShouldBe(Snow);
        sut.Map.ShouldNotBeNull().Biome.ShouldBe(Snow);
        if (hasMaps)
        {
            sut.SelectedMap.ShouldNotBeNull();
            sut.SelectedMap!.Name.ShouldBe("Map1");
            sut.SelectedMap.DefaultBiomeName.ShouldBe("Grasslands");
        }
        else
        {
            sut.SelectedMap.ShouldBeNull();
        }
    }

    [Fact]
    public async Task DebouncedGeneration_PublishesMapBeforeFinishing()
    {
        SetupBiomes((Grasslands, "Grasslands"), (Snow, "Snow"));
        SetupAvailableMaps(("Map1", Grasslands));
        var dispatcher = new ManualDispatcher();
        var sut = CreateSut(dispatcher);
        await sut.LoadBiomesAsync();
        sut.SelectedTabIndex = 1;
        var previousMap = sut.Map.ShouldNotBeNull();
        dispatcher.Defer = true;

        sut.MapHeight = 20;
        await dispatcher.WaitForActionAsync();

        sut.Map.ShouldBeSameAs(previousMap);
        sut.IsGenerating.ShouldBeTrue();

        dispatcher.Defer = false;
        dispatcher.Drain();
        await WaitForGeneratingToFinish(sut);

        sut.Map.ShouldNotBeSameAs(previousMap);
        sut.Map!.Height.ShouldBe(20);
    }

    [Fact]
    public async Task RequestSelectedMapPreview_WhenNoSelectedMap_DoesNotRenderPreview()
    {
        SetupBiomes((Grasslands, "Grasslands"), (Snow, "Snow"));
        var sut = CreateSut();
        await sut.LoadBiomesAsync();
        await WaitUntilAsync(() => !sut.IsLoadingMaps);

        _previewRenderer.ClearReceivedCalls();
        sut.IsBiomeOverrideEnabled = true;
        await sut.LastSelectedPreviewTask;

        await _previewRenderer.DidNotReceive().GeneratePreview(Arg.Any<IBattleMap>(), Arg.Any<int>(), Arg.Any<CancellationToken>());
        sut.SelectedMap.ShouldBeNull();
    }

    [Fact]
    public async Task GeneratedPreview_WhenRequestBecomesStaleBeforeUiCallback_DisposesStalePreview()
    {
        // Arrange
        SetupBiomes((Grasslands, "Grasslands"), (Snow, "Snow"));
        var generatedPreview = new object();
        var stalePreview = Substitute.For<IDisposable>();
        var newestPreview = new object();
        var useNewestForGenerated = false;
        var staleRender = new TaskCompletionSource<object?>(TaskCreationOptions.RunContinuationsAsynchronously);
        var staleRenderStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var overriddenCallCount = 0;
        _previewRenderer.GeneratePreview(Arg.Any<IBattleMap>(), Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns(callInfo =>
            {
                var map = callInfo.ArgAt<IBattleMap>(0);
                if (map.Biome == Snow)
                {
                    if (Interlocked.Increment(ref overriddenCallCount) == 1)
                    {
                        staleRenderStarted.TrySetResult();
                        return staleRender.Task;
                    }

                    return Task.FromResult<object?>(newestPreview);
                }

                return Task.FromResult<object?>(useNewestForGenerated ? newestPreview : generatedPreview);
            });

        var dispatcher = new ManualDispatcher();
        var sut = CreateSut(dispatcher);
        await sut.LoadBiomesAsync();
        await WaitForGeneratingToFinish(sut);
        sut.SelectedTabIndex = 1;
        await sut.LastGeneratedPreviewTask;
        sut.PreviewImage.ShouldBeSameAs(generatedPreview);
        sut.IsBiomeOverrideEnabled = true;

        dispatcher.Defer = true;
        sut.SelectedBiome = sut.BiomeOptions.First(option => option.Id == Snow);
        dispatcher.Drain();
        await staleRenderStarted.Task.WaitAsync(TimeSpan.FromSeconds(10));

        staleRender.TrySetResult(stalePreview);
        await dispatcher.WaitForActionAsync();

        // Act - a newer request supersedes the render before its queued UI callback runs
        dispatcher.Defer = false;
        useNewestForGenerated = true;
        sut.IsBiomeOverrideEnabled = false;
        await sut.LastGeneratedPreviewTask;

        // Assert - the stale callback discards its preview instead of overwriting the newer one
        dispatcher.Drain();
        stalePreview.Received(1).Dispose();
        sut.PreviewImage.ShouldBeSameAs(newestPreview);
    }

    [Fact]
    public async Task SelectedMapPreview_WhenRequestBecomesStaleBeforeUiCallback_DisposesStalePreview()
    {
        SetupBiomes((Grasslands, "Grasslands"), (Snow, "Snow"));
        SetupAvailableMaps(("Map1", Grasslands));
        var initialPreview = new object();
        var stalePreview = Substitute.For<IDisposable>();
        var staleRender = new TaskCompletionSource<object?>(TaskCreationOptions.RunContinuationsAsynchronously);
        var renderStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var overrideRenderCount = 0;
        _previewRenderer.GeneratePreview(Arg.Any<IBattleMap>(), Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns(callInfo =>
            {
                var map = callInfo.ArgAt<IBattleMap>(0);
                if (map.Biome == Snow)
                {
                    if (Interlocked.Increment(ref overrideRenderCount) == 1)
                    {
                        renderStarted.TrySetResult();
                        return staleRender.Task;
                    }

                    return Task.FromResult<object?>(new object());
                }

                return Task.FromResult<object?>(initialPreview);
            });

        var dispatcher = new ManualDispatcher();
        var sut = CreateSut(dispatcher);
        await sut.LoadBiomesAsync();
        await WaitUntilAsync(() => !sut.IsLoadingMaps);
        await sut.LastSelectedPreviewTask;
        sut.SelectedMap!.PreviewImage.ShouldBeSameAs(initialPreview);
        sut.IsBiomeOverrideEnabled = true;

        dispatcher.Defer = true;
        sut.SelectedBiome = sut.BiomeOptions.Single(option => option.Id == Snow);
        dispatcher.Drain();
        await renderStarted.Task.WaitAsync(TimeSpan.FromSeconds(10));

        staleRender.TrySetResult(stalePreview);
        await dispatcher.WaitForActionAsync();

        dispatcher.Defer = false;
        sut.IsBiomeOverrideEnabled = false;
        dispatcher.Drain();

        stalePreview.Received(1).Dispose();
        sut.SelectedMap.ShouldNotBeNull();
        sut.SelectedMap.PreviewImage.ShouldBeSameAs(initialPreview);
    }

    [Fact]
    public async Task SelectedMapBiomeOverride_WhenSwitchingAlternativeBiome_DisposesPreviousOverridePreview()
    {
        SetupBiomes((Grasslands, "Grasslands"), (Snow, "Snow"), (Desert, "Desert"));
        SetupAvailableMaps(("Map1", Grasslands));
        var selectedOriginal = (BattleMap)new BattleMapFactory().CreateEmpty(5, 5);
        var snowMap = (BattleMap)new BattleMapFactory().CreateEmpty(5, 5, Snow);
        var desertMap = (BattleMap)new BattleMapFactory().CreateEmpty(5, 5, Desert);
        _mapFactory.CreateFromData(Arg.Any<BattleMapData>()).Returns(selectedOriginal);
        _mapFactory.CreateWithBiome(selectedOriginal, Snow).Returns(snowMap);
        _mapFactory.CreateWithBiome(selectedOriginal, Desert).Returns(desertMap);

        var originalPreview = Substitute.For<IDisposable>();
        var snowPreview = Substitute.For<IDisposable>();
        var desertPreview = Substitute.For<IDisposable>();
        _previewRenderer.GeneratePreview(Arg.Any<IBattleMap>(), Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<object?>(new object()));
        _previewRenderer.GeneratePreview(selectedOriginal, Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<object?>(originalPreview));
        _previewRenderer.GeneratePreview(snowMap, Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<object?>(snowPreview));
        _previewRenderer.GeneratePreview(desertMap, Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<object?>(desertPreview));

        var sut = CreateSut();
        await sut.LoadBiomesAsync();
        await WaitUntilAsync(() => !sut.IsLoadingMaps);
        sut.SelectedMap.ShouldNotBeNull();
        await sut.LastSelectedPreviewTask;

        sut.IsBiomeOverrideEnabled = true;
        sut.SelectedBiome = sut.BiomeOptions.Single(option => option.Id == Snow);
        await sut.LastSelectedPreviewTask;

        // Act - switch to another alternative biome without disabling the override
        sut.SelectedBiome = sut.BiomeOptions.Single(option => option.Id == Desert);
        await sut.LastSelectedPreviewTask;

        // Assert
        snowPreview.Received(1).Dispose();
        originalPreview.DidNotReceive().Dispose();
        sut.Map.ShouldBeSameAs(desertMap);

        sut.IsBiomeOverrideEnabled = false;
        await sut.LastSelectedPreviewTask;
        desertPreview.Received(1).Dispose();
        originalPreview.DidNotReceive().Dispose();
        sut.Map.ShouldBeSameAs(selectedOriginal);
    }

    [Fact]
    public async Task SelectedMapBiomeOverride_WhenSelectionClearedWhilePreviewQueued_DiscardsStalePreview()
    {
        SetupBiomes((Grasslands, "Grasslands"), (Snow, "Snow"));
        SetupAvailableMaps(("Map1", Grasslands));
        var selectedOriginal = (BattleMap)new BattleMapFactory().CreateEmpty(5, 5);
        var snowMap = (BattleMap)new BattleMapFactory().CreateEmpty(5, 5, Snow);
        _mapFactory.CreateFromData(Arg.Any<BattleMapData>()).Returns(selectedOriginal);
        _mapFactory.CreateWithBiome(selectedOriginal, Snow).Returns(snowMap);

        var originalPreview = new object();
        var overridePreview = Substitute.For<IDisposable>();
        var renderStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var renderGate = new TaskCompletionSource<object?>(TaskCreationOptions.RunContinuationsAsynchronously);
        _previewRenderer.GeneratePreview(Arg.Any<IBattleMap>(), Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<object?>(new object()));
        _previewRenderer.GeneratePreview(selectedOriginal, Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<object?>(originalPreview));
        _previewRenderer.GeneratePreview(snowMap, Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns(_ =>
            {
                renderStarted.TrySetResult();
                return renderGate.Task;
            });

        var dispatcher = new ManualDispatcher();
        var sut = CreateSut(dispatcher);
        await sut.LoadBiomesAsync();
        await WaitUntilAsync(() => !sut.IsLoadingMaps);
        var selected = sut.SelectedMap.ShouldNotBeNull();
        await sut.LastSelectedPreviewTask;

        sut.IsBiomeOverrideEnabled = true;
        sut.SelectedBiome = sut.BiomeOptions.Single(option => option.Id == Snow);
        await renderStarted.Task.WaitAsync(TimeSpan.FromSeconds(10));

        dispatcher.Defer = true;
        renderGate.TrySetResult(overridePreview);
        await dispatcher.WaitForActionAsync();

        // Act - clear the selected biome while the preview UI callback is queued
        sut.SelectedBiome = null;
        dispatcher.Drain();

        // Assert
        overridePreview.Received(1).Dispose();
        selected.PreviewImage.ShouldBeSameAs(originalPreview);
        sut.Map.ShouldBeSameAs(selectedOriginal);
    }

    [Fact]
    public async Task SelectedMapBiomeOverride_WhenDisabledWhilePreviewQueued_DiscardsNonDisposableStalePreview()
    {
        SetupBiomes((Grasslands, "Grasslands"), (Snow, "Snow"));
        SetupAvailableMaps(("Map1", Grasslands));
        var selectedOriginal = (BattleMap)new BattleMapFactory().CreateEmpty(5, 5);
        var snowMap = (BattleMap)new BattleMapFactory().CreateEmpty(5, 5, Snow);
        _mapFactory.CreateFromData(Arg.Any<BattleMapData>()).Returns(selectedOriginal);
        _mapFactory.CreateWithBiome(selectedOriginal, Snow).Returns(snowMap);

        var originalPreview = new object();
        var stalePreview = new object();
        var renderStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var renderGate = new TaskCompletionSource<object?>(TaskCreationOptions.RunContinuationsAsynchronously);
        _previewRenderer.GeneratePreview(Arg.Any<IBattleMap>(), Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<object?>(new object()));
        _previewRenderer.GeneratePreview(selectedOriginal, Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<object?>(originalPreview));
        _previewRenderer.GeneratePreview(snowMap, Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns(_ =>
            {
                renderStarted.TrySetResult();
                return renderGate.Task;
            });

        var dispatcher = new ManualDispatcher();
        var sut = CreateSut(dispatcher);
        await sut.LoadBiomesAsync();
        await WaitUntilAsync(() => !sut.IsLoadingMaps);
        var selected = sut.SelectedMap.ShouldNotBeNull();
        await sut.LastSelectedPreviewTask;

        sut.IsBiomeOverrideEnabled = true;
        sut.SelectedBiome = sut.BiomeOptions.Single(option => option.Id == Snow);
        await renderStarted.Task.WaitAsync(TimeSpan.FromSeconds(10));

        dispatcher.Defer = true;
        renderGate.TrySetResult(stalePreview);
        await dispatcher.WaitForActionAsync();

        // Act - disable the override while the preview UI callback is still queued
        sut.IsBiomeOverrideEnabled = false;
        dispatcher.Drain();

        // Assert
        selected.PreviewImage.ShouldBeSameAs(originalPreview);
        sut.Map.ShouldBeSameAs(selectedOriginal);
        sut.IsBiomeOverrideEnabled.ShouldBeFalse();
    }

    [Fact]
    public async Task SelectedMapBiomeOverride_WhenRendererReusesOriginalPreview_DoesNotDisposeIt()
    {
        SetupBiomes((Grasslands, "Grasslands"), (Snow, "Snow"));
        SetupAvailableMaps(("Map1", Grasslands));
        var selectedOriginal = (BattleMap)new BattleMapFactory().CreateEmpty(5, 5);
        var overridden = (BattleMap)new BattleMapFactory().CreateEmpty(5, 5, Snow);
        _mapFactory.CreateFromData(Arg.Any<BattleMapData>()).Returns(selectedOriginal);
        _mapFactory.CreateWithBiome(selectedOriginal, Snow).Returns(overridden);
        var sharedPreview = Substitute.For<IDisposable>();
        _previewRenderer.GeneratePreview(Arg.Any<IBattleMap>(), Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<object?>(sharedPreview));

        var sut = CreateSut();
        await sut.LoadBiomesAsync();
        await WaitUntilAsync(() => !sut.IsLoadingMaps);
        var selected = sut.SelectedMap.ShouldNotBeNull();
        await sut.LastSelectedPreviewTask;
        selected.PreviewImage.ShouldBeSameAs(sharedPreview);

        sut.IsBiomeOverrideEnabled = true;
        sut.SelectedBiome = sut.BiomeOptions.Single(option => option.Id == Snow);
        await sut.LastSelectedPreviewTask;

        sut.Map.ShouldBeSameAs(overridden);

        sut.IsBiomeOverrideEnabled = false;
        sut.Map.ShouldBeSameAs(selectedOriginal);

        selected.PreviewImage.ShouldBeSameAs(sharedPreview);
        sharedPreview.DidNotReceive().Dispose();
    }

    [Fact]
    public async Task GenerateTab_WhenMapGenerationReturnsNull_ClearsMapAndSkipsPreview()
    {
        SetupBiomes((Grasslands, "Grasslands"), (Snow, "Snow"));
        SetupAvailableMaps(("Map1", Grasslands));
        _mapFactory.GenerateMap(Arg.Any<int>(), Arg.Any<int>(), Arg.Any<ITerrainGenerator>())
            .Returns((BattleMap)null!);

        var sut = CreateSut();
        await sut.LoadBiomesAsync();
        await WaitUntilAsync(() => !sut.IsLoadingMaps && sut.SelectedMap != null);
        sut.Map.ShouldNotBeNull();
        _previewRenderer.ClearReceivedCalls();

        // Act - switch to Generate tab without a generated map, then regenerate another null map
        sut.SelectedTabIndex = 1;
        sut.Map.ShouldBeNull();
        await sut.LastGeneratedPreviewTask;
        sut.MapHeight = 20;
        await WaitUntilAsync(() => !sut.IsGenerating);

        // Assert
        sut.Map.ShouldBeNull();
        await _previewRenderer.DidNotReceive().GeneratePreview(
            Arg.Any<IBattleMap>(),
            Arg.Any<int>(),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task GeneratedPreview_WhenStalePreviewIsNotDisposable_IsDiscardedWithoutThrowing()
    {
        SetupBiomes((Grasslands, "Grasslands"), (Snow, "Snow"));
        var generatedPreview = new object();
        var stalePreview = new object();
        var newestPreview = new object();
        var useNewestForGenerated = false;
        var staleRender = new TaskCompletionSource<object?>(TaskCreationOptions.RunContinuationsAsynchronously);
        var staleRenderStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var overrideRenderCount = 0;
        _previewRenderer.GeneratePreview(Arg.Any<IBattleMap>(), Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns(callInfo =>
            {
                var map = callInfo.ArgAt<IBattleMap>(0);
                if (map.Biome == Snow)
                {
                    if (Interlocked.Increment(ref overrideRenderCount) == 1)
                    {
                        staleRenderStarted.TrySetResult();
                        return staleRender.Task;
                    }

                    return Task.FromResult<object?>(newestPreview);
                }

                return Task.FromResult<object?>(useNewestForGenerated ? newestPreview : generatedPreview);
            });

        var dispatcher = new ManualDispatcher();
        var sut = CreateSut(dispatcher);
        await sut.LoadBiomesAsync();
        await WaitForGeneratingToFinish(sut);
        sut.SelectedTabIndex = 1;
        await sut.LastGeneratedPreviewTask;
        sut.PreviewImage.ShouldBeSameAs(generatedPreview);
        sut.IsBiomeOverrideEnabled = true;

        dispatcher.Defer = true;
        sut.SelectedBiome = sut.BiomeOptions.First(option => option.Id == Snow);
        dispatcher.Drain();
        await staleRenderStarted.Task.WaitAsync(TimeSpan.FromSeconds(10));

        staleRender.TrySetResult(stalePreview);
        await dispatcher.WaitForActionAsync();

        dispatcher.Defer = false;
        useNewestForGenerated = true;
        sut.IsBiomeOverrideEnabled = false;
        await sut.LastGeneratedPreviewTask;

        dispatcher.Drain();

        sut.PreviewImage.ShouldBeSameAs(newestPreview);
    }

    [Fact]
    public async Task Dispose_WhileMapUpdateAwaitsUiThread_CancelsBeforePreviewRender()
    {
        SetupBiomes((Grasslands, "Grasslands"), (Snow, "Snow"));
        SetupAvailableMaps(("Map1", Grasslands));
        var dispatcher = new ManualDispatcher();
        var sut = CreateSut(dispatcher);
        await sut.LoadBiomesAsync();
        await WaitUntilAsync(() => !sut.IsLoadingMaps);
        await WaitForGeneratingToFinish(sut);
        dispatcher.Defer = true;
        _previewRenderer.ClearReceivedCalls();

        sut.MapHeight = 20;
        await dispatcher.WaitForActionAsync();

        sut.Dispose();
        dispatcher.Drain();

        await _previewRenderer.DidNotReceive().GeneratePreview(
            Arg.Any<IBattleMap>(),
            Arg.Any<int>(),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task BiomeOptions_FilterRestrictedBiomesAgainstActiveMapTerrains()
    {
        SetupBiomesWithSupport(
            (Grasslands, "Grasslands", null),
            (Snow, "Snow", null),
            (Desert, "Desert", ClearAndRough()),
            (Moon, "Moon", ClearAndRough()));
        SetupAvailableMapsWithTerrains(
            ("Compatible", Grasslands, [new TerrainData { Type = MakaMekTerrains.Clear }, new TerrainData { Type = MakaMekTerrains.Rough }]),
            ("Wooded", Grasslands, [new TerrainData { Type = MakaMekTerrains.LightWoods }]),
            ("Wet", Grasslands, [new TerrainData { Type = MakaMekTerrains.Water, Height = 0 }]),
            ("Mixed", Grasslands, [new TerrainData { Type = MakaMekTerrains.Rough }, new TerrainData { Type = MakaMekTerrains.Water, Height = -1 }]));

        var sut = CreateSut();
        await sut.LoadBiomesAsync();
        await WaitUntilAsync(() => !sut.IsLoadingMaps && sut.AvailableMaps.OfType<MapPreviewItem>().Count() == 4);
        var maps = sut.AvailableMaps.OfType<MapPreviewItem>().ToList();

        sut.SelectMap(maps[0]);
        sut.BiomeOptions.Select(option => option.Id).ShouldBe([Grasslands, Snow, Desert, Moon], ignoreOrder: true);

        sut.SelectMap(maps[1]);
        sut.BiomeOptions.Select(option => option.Id).ShouldBe([Grasslands, Snow], ignoreOrder: true);
        sut.IsBiomeOverrideVisible.ShouldBeTrue();

        sut.SelectMap(maps[2]);
        sut.BiomeOptions.Select(option => option.Id).ShouldBe([Grasslands, Snow], ignoreOrder: true);

        sut.SelectMap(maps[3]);
        sut.BiomeOptions.Select(option => option.Id).ShouldBe([Grasslands, Snow], ignoreOrder: true);
    }

    [Fact]
    public async Task BiomeOptions_HideOverride_WhenNoCompatibleAlternativeIsLoaded()
    {
        SetupBiomesWithSupport((Moon, "Moon", ClearAndRough()));
        SetupAvailableMapsWithTerrains(
            ("Wet Custom", "custom.missing", [new TerrainData { Type = MakaMekTerrains.Water, Height = 0 }]));

        var sut = CreateSut();
        await sut.LoadBiomesAsync();
        await WaitUntilAsync(() => !sut.IsLoadingMaps && sut.SelectedMap != null);

        sut.IsBiomeOverrideVisible.ShouldBeFalse();
        sut.SelectedBiome.ShouldNotBeNull().Id.ShouldBe("custom.missing");
        sut.SelectedBiome.IsAvailable.ShouldBeFalse();

        sut.IsBiomeOverrideEnabled = true;
        sut.Map.ShouldBeSameAs(sut.SelectedMap!.Map);
        sut.Map!.Biome.ShouldBe("custom.missing");
    }

    [Fact]
    public async Task GenerateTab_OverrideStaysWhileCompatible_ThenTurnsOffAndRefreshesWhenRegenerationInvalidatesIt()
    {
        SetupBiomesWithSupport(
            (Grasslands, "Grasslands", null),
            (Snow, "Snow", null),
            (Desert, "Desert", ClearAndRough()),
            (Moon, "Moon", ClearAndRough()));

        var compatibleMap = (BattleMap)new BattleMapFactory().CreateEmpty(15, 17);
        compatibleMap.AddHex(CreateHex([MakaMekTerrains.Clear, MakaMekTerrains.Rough]));
        var woodedMap = (BattleMap)new BattleMapFactory().CreateEmpty(15, 17);
        woodedMap.AddHex(CreateHex([MakaMekTerrains.Clear, MakaMekTerrains.LightWoods]));
        _mapFactory.GenerateMap(Arg.Any<int>(), Arg.Any<int>(), Arg.Any<ITerrainGenerator>())
            .Returns(compatibleMap);
        IBattleMap? previewedMap = null;
        _previewRenderer.GeneratePreview(Arg.Any<IBattleMap>(), Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns(ci =>
            {
                previewedMap = ci.Arg<IBattleMap>();
                return Task.FromResult<object?>(new object());
            });

        var sut = CreateSut();
        await sut.LoadBiomesAsync();
        sut.SelectedTabIndex = 1;
        await WaitForGeneratingToFinish(sut);

        sut.IsBiomeOverrideEnabled = true;
        sut.SelectedBiome = sut.BiomeOptions.Single(option => option.Id == Desert);
        sut.Map.ShouldNotBeNull().Biome.ShouldBe(Desert);

        sut.MapHeight = 20;
        await WaitForGeneratingToFinish(sut);
        sut.IsBiomeOverrideEnabled.ShouldBeTrue();
        sut.SelectedBiome!.Id.ShouldBe(Desert);
        sut.Map.ShouldNotBeNull().Biome.ShouldBe(Desert);

        _mapFactory.GenerateMap(Arg.Any<int>(), Arg.Any<int>(), Arg.Any<ITerrainGenerator>())
            .Returns(woodedMap);
        sut.MapHeight = 21;
        await WaitForGeneratingToFinish(sut);

        sut.IsBiomeOverrideEnabled.ShouldBeFalse();
        sut.SelectedBiome.ShouldNotBeNull().Id.ShouldBe(Grasslands);
        sut.Map.ShouldBeSameAs(woodedMap);
        sut.Map!.Biome.ShouldBe(Grasslands);
        sut.BiomeOptions.Select(option => option.Id).ShouldBe([Grasslands, Snow], ignoreOrder: true);
        previewedMap.ShouldBeSameAs(woodedMap);
    }

    [Fact]
    public async Task BiomeMetadataRefresh_RecomputesCompatibleOptions()
    {
        SetupBiomesWithSupport((Grasslands, "Grasslands", null));
        SetupAvailableMapsWithTerrains(
            ("Compatible", Grasslands, [new TerrainData { Type = MakaMekTerrains.Rough }]));

        var sut = CreateSut();
        await sut.LoadBiomesAsync();
        await WaitUntilAsync(() => !sut.IsLoadingMaps && sut.SelectedMap != null);
        sut.IsBiomeOverrideVisible.ShouldBeFalse();
        sut.BiomeOptions.Select(option => option.Id).ShouldBe([Grasslands]);

        SetupBiomesWithSupport(
            (Grasslands, "Grasslands", null),
            (Desert, "Desert", ClearAndRough()));
        await sut.LoadBiomesAsync();

        sut.IsBiomeOverrideVisible.ShouldBeTrue();
        sut.BiomeOptions.Select(option => option.Id).ShouldBe([Grasslands, Desert], ignoreOrder: true);
    }

    private static Hex CreateHex(MakaMekTerrains[] terrains)
    {
        var hex = new Hex(new HexCoordinates(1, 1));
        foreach (var terrain in terrains)
        {
            hex.AddTerrain(Terrain.CreateTerrainOfType(terrain));
        }

        return hex;
    }

    private static async Task WaitUntilAsync(Func<bool> condition)
    {
        for (var attempt = 0; attempt < 1000; attempt++)
        {
            if (condition()) return;
            await Task.Delay(10);
        }

        condition().ShouldBeTrue("condition was not met in time");
    }

    private static async Task WaitForGeneratingToFinish(MapConfigViewModel sut)
    {
        await WaitUntilAsync(() => !sut.IsGenerating);
    }

    private sealed class ManualDispatcher : IDispatcherService
    {
        private readonly object _sync = new();
        private readonly Queue<Action> _actions = new();
        private TaskCompletionSource _actionQueued = CreateSignal();
        private bool _defer;

        public ManualDispatcher(bool defer = false)
        {
            _defer = defer;
        }

        public bool Defer
        {
            get => Volatile.Read(ref _defer);
            set => Volatile.Write(ref _defer, value);
        }

        public int ActionCount
        {
            get
            {
                lock (_sync)
                {
                    return _actions.Count;
                }
            }
        }

        public IScheduler Scheduler => System.Reactive.Concurrency.Scheduler.CurrentThread;

        public void RunOnUIThread(Action action)
        {
            if (!Defer)
            {
                action();
                return;
            }

            Enqueue(action);
        }

        public Task InvokeOnUIThread(Action action)
        {
            if (!Defer)
            {
                action();
                return Task.CompletedTask;
            }

            var tcs = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            Enqueue(() =>
            {
                try
                {
                    action();
                    tcs.TrySetResult();
                }
                catch (Exception ex)
                {
                    tcs.TrySetException(ex);
                }
            });
            return tcs.Task;
        }

        public void RunOnUIThread<TResult>(Func<TResult> callback) => callback();

        public async Task WaitForActionAsync(TimeSpan? timeout = null)
        {
            var deadline = DateTime.UtcNow + (timeout ?? TimeSpan.FromSeconds(10));
            while (true)
            {
                Task wait;
                lock (_sync)
                {
                    if (_actions.Count > 0) return;
                    wait = _actionQueued.Task;
                }

                var remaining = deadline - DateTime.UtcNow;
                if (remaining <= TimeSpan.Zero)
                {
                    throw new TimeoutException("Expected a UI action to be queued.");
                }

                await wait.WaitAsync(remaining);
                lock (_sync)
                {
                    if (_actionQueued.Task.IsCompleted)
                    {
                        _actionQueued = CreateSignal();
                    }
                }
            }
        }

        public void Drain()
        {
            while (true)
            {
                Action action;
                lock (_sync)
                {
                    if (_actions.Count == 0)
                    {
                        _actionQueued = CreateSignal();
                        return;
                    }

                    action = _actions.Dequeue();
                }

                action();
            }
        }

        public void Clear()
        {
            lock (_sync)
            {
                _actions.Clear();
                _actionQueued = CreateSignal();
            }
        }

        private void Enqueue(Action action)
        {
            lock (_sync)
            {
                _actions.Enqueue(action);
                _actionQueued.TrySetResult();
            }
        }

        private static TaskCompletionSource CreateSignal() =>
            new(TaskCreationOptions.RunContinuationsAsynchronously);
    }
}
