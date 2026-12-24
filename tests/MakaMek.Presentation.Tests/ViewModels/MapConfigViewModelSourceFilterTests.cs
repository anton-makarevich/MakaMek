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

public class MapConfigViewModelSourceFilterTests
{
    private const string Grasslands = "makamek.biomes.grasslands";
    private const string Snow = "makamek.biomes.snow";
    private const string Desert = "makamek.biomes.desert";

    private readonly IBattleMapFactory _mapFactory = Substitute.For<IBattleMapFactory>();
    private readonly MutableBiomeSupportLookup _biomeLookup = new();
    private readonly BattleMapFactory _realMapFactory;
    private readonly IMapPreviewRenderer _previewRenderer = Substitute.For<IMapPreviewRenderer>();
    private readonly ITerrainAssetService _terrainAssetService = Substitute.For<ITerrainAssetService>();
    private readonly IMapResourceProvider _mapResourceProvider = Substitute.For<IMapResourceProvider>();
    private readonly IFileService _fileService = Substitute.For<IFileService>();
    private readonly IDispatcherService _dispatcherService = Substitute.For<IDispatcherService>();
    private readonly ILocalizationService _localizationService = Substitute.For<ILocalizationService>();
    private readonly ILogger<MapConfigViewModel> _logger = Substitute.For<ILogger<MapConfigViewModel>>();

    public MapConfigViewModelSourceFilterTests()
    {
        _realMapFactory = new BattleMapFactory(
            compatibilityPolicy: new BiomeTerrainCompatibilityPolicy(_biomeLookup));
        _mapFactory.GenerateMap(Arg.Any<int>(), Arg.Any<int>(), Arg.Any<ITerrainGenerator>())
            .Returns(ci => _realMapFactory.CreateEmpty(ci.ArgAt<int>(0), ci.ArgAt<int>(1)));
        _mapFactory.CreateFromData(Arg.Any<BattleMapData>())
            .Returns(ci => _realMapFactory.CreateFromData(ci.Arg<BattleMapData>()));
        _mapFactory.CreateWithBiome(Arg.Any<IBattleMap>(), Arg.Any<string>())
            .Returns(ci => _realMapFactory.CreateWithBiome(ci.ArgAt<IBattleMap>(0), ci.ArgAt<string>(1)));
        _previewRenderer.GeneratePreview(Arg.Any<IBattleMap>(), Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns(_ => Task.FromResult<object?>(new object()));
        _dispatcherService.RunOnUIThread(Arg.InvokeDelegate<Action>());
        _dispatcherService.RunOnUIThread(Arg.InvokeDelegate<Func<Task>>());
        _dispatcherService.InvokeOnUIThread(Arg.Any<Action>())
            .Returns(ci =>
            {
                ci.Arg<Action>()();
                return Task.CompletedTask;
            });
        _localizationService.GetString(Arg.Any<string>()).Returns(ci => ci.Arg<string>());
        _localizationService.GetString("MapConfig_AllSources").Returns("All sources");
        _localizationService.GetString("MapConfig_Source_Custom").Returns("Custom");
        _mapResourceProvider.GetAvailableMapsAsync()
            .Returns(Task.FromResult<IReadOnlyList<(string Name, BattleMapData MapData)>>([]));
    }

    private MapConfigViewModel CreateSut() =>
        new(
            new MapGenerationService(_mapFactory, _previewRenderer, _terrainAssetService),
            new AvailableMapsService(
                _mapResourceProvider,
                _mapFactory,
                _previewRenderer,
                _fileService,
                _dispatcherService,
                Substitute.For<ILogger<AvailableMapsService>>()),
            new MapSourceFilter(_localizationService),
            _dispatcherService,
            _logger,
            _localizationService);

    private void SetupAvailableMaps(params (string Name, string Source, string Biome)[] maps)
    {
        _mapResourceProvider.GetAvailableMapsAsync()
            .Returns(Task.FromResult<IReadOnlyList<(string Name, BattleMapData MapData)>>(
                maps.Select(map => (map.Name, CreateMapData(map.Source, map.Biome))).ToList()));
    }

    private void SetupBiomes(params (string Id, string Name)[] biomes)
    {
        _biomeLookup.Clear();
        _terrainAssetService.GetLoadedBiomes()
            .Returns(Task.FromResult<IEnumerable<string>>(biomes.Select(biome => biome.Id)));
        foreach (var (id, name) in biomes)
        {
            _biomeLookup.Set(id, null);
            _terrainAssetService.GetBiomeManifest(id)
                .Returns(Task.FromResult<BiomeManifest?>(new BiomeManifest { Id = id, Name = name }));
        }
    }

    private static BattleMapData CreateMapData(string source, string biome = Grasslands) => new()
    {
        Biome = biome,
        Source = source,
        HexData =
        [
            new HexData
            {
                Coordinates = new HexCoordinateData(1, 1),
                Terrains = [new TerrainData { Type = MakaMekTerrains.Clear }]
            }
        ]
    };

    private static async Task<MapConfigViewModel> CreateLoadedSut(MapConfigViewModel sut)
    {
        await WaitUntilAsync(() => !sut.IsLoadingMaps);
        return sut;
    }

    [Fact]
    public async Task LoadAvailableMaps_BuildsDistinctSortedSourceFilterOptions()
    {
        SetupAvailableMaps(
            ("A", "Map Set 3", Grasslands),
            ("B", "", Grasslands),
            ("C", "Map Set 2", Grasslands),
            ("D", "map set 2", Grasslands));
        var sut = await CreateLoadedSut(CreateSut());

        sut.SourceFilter.Options.Select(option => option.Source)
            .ShouldBe([null, "custom", "Map Set 2", "Map Set 3"]);
        sut.SourceFilter.Options.Select(option => option.Label)
            .ShouldBe(["All sources", "Custom", "Map Set 2", "Map Set 3"]);
        sut.SourceFilter.SelectedOption.ShouldBe(sut.SourceFilter.Options[0]);
    }

    [Fact]
    public async Task SourceFilter_SortsPackageNamesCaseInsensitively()
    {
        SetupAvailableMaps(
            ("A", "Map Set 3", Grasslands),
            ("B", "Map Set 2", Grasslands),
            ("C", "custom", Grasslands));
        var sut = await CreateLoadedSut(CreateSut());

        sut.SourceFilter.Options.Select(option => option.Source)
            .ShouldBe([null, "custom", "Map Set 2", "Map Set 3"]);
        sut.SourceFilter.Options.Select(option => option.Label)
            .ShouldBe(["All sources", "Custom", "Map Set 2", "Map Set 3"]);
    }

    [Fact]
    public async Task SourceFilter_KeepsSelectedMapWhenStillVisible()
    {
        SetupAvailableMaps(
            ("A", "Map Set 2", Grasslands),
            ("B", "Map Set 2", Grasslands),
            ("C", "Map Set 3", Grasslands));
        var sut = await CreateLoadedSut(CreateSut());
        var maps = sut.SourceFilter.AllMaps;
        var selected = maps.Single(map => map.Name == "B");
        sut.SelectMap(selected);

        sut.SourceFilter.SelectedOption = sut.SourceFilter.Options.Single(option => option.Source == "Map Set 2");

        sut.AvailableMaps.OfType<MapPreviewItem>().Select(map => map.Name).ShouldBe(["A", "B"]);
        sut.AvailableMaps.Last().ShouldBeOfType<LoadMapPlaceholder>();
        sut.SelectedMap.ShouldBeSameAs(selected);
        selected.IsSelected.ShouldBeTrue();
        sut.Map.ShouldBeSameAs(selected.Map);
    }

    [Fact]
    public async Task SourceFilter_WhenSelectedMapHidden_SelectsFirstVisible()
    {
        SetupAvailableMaps(
            ("A", "Map Set 2", Grasslands),
            ("B", "Map Set 3", Grasslands),
            ("C", "Map Set 3", Grasslands));
        var sut = await CreateLoadedSut(CreateSut());
        var firstVisible = sut.SourceFilter.AllMaps.Single(map => map.Name == "B");

        sut.SourceFilter.SelectedOption = sut.SourceFilter.Options.Single(option => option.Source == "Map Set 3");

        sut.AvailableMaps.OfType<MapPreviewItem>().Select(map => map.Name).ShouldBe(["B", "C"]);
        sut.AvailableMaps.Last().ShouldBeOfType<LoadMapPlaceholder>();
        sut.SelectedMap.ShouldBeSameAs(firstVisible);
        firstVisible.IsSelected.ShouldBeTrue();
        sut.Map.ShouldBeSameAs(firstVisible.Map);
    }

    [Fact]
    public async Task SourceFilter_WhenNoMapsMatch_ClearsSelectionAndOverride()
    {
        SetupBiomes((Grasslands, "Grasslands"), (Snow, "Snow"));
        SetupAvailableMaps(("A", "Map Set 2", Grasslands));
        var sut = await CreateLoadedSut(CreateSut());
        await sut.LoadBiomesAsync();
        sut.IsBiomeOverrideEnabled = true;
        sut.SelectedBiome = sut.BiomeOptions.Single(option => option.Id == Snow);
        sut.Map!.Biome.ShouldBe(Snow);

        sut.SourceFilter.SelectedOption = new MapSourceFilterOption("Missing", "Missing");

        sut.AvailableMaps.ShouldHaveSingleItem().ShouldBeOfType<LoadMapPlaceholder>();
        sut.SelectedMap.ShouldBeNull();
        sut.IsBiomeOverrideEnabled.ShouldBeFalse();
        sut.Map.ShouldBeNull();
    }

    [Fact]
    public async Task SourceFilter_WhenSelectedMapStaysVisible_PreservesBiomeOverride()
    {
        SetupBiomes((Grasslands, "Grasslands"), (Snow, "Snow"));
        SetupAvailableMaps(
            ("A", "Map Set 2", Grasslands),
            ("B", "Map Set 3", Grasslands));
        var sut = await CreateLoadedSut(CreateSut());
        await sut.LoadBiomesAsync();
        sut.IsBiomeOverrideEnabled = true;
        sut.SelectedBiome = sut.BiomeOptions.Single(option => option.Id == Snow);
        sut.Map!.Biome.ShouldBe(Snow);

        sut.SourceFilter.SelectedOption = sut.SourceFilter.Options.Single(option => option.Source == "Map Set 2");

        sut.SelectedMap!.Name.ShouldBe("A");
        sut.IsBiomeOverrideEnabled.ShouldBeTrue();
        sut.SelectedBiome!.Id.ShouldBe(Snow);
        sut.Map!.Biome.ShouldBe(Snow);
    }

    [Fact]
    public async Task SourceFilter_WhenSelectedMapHidden_ResetsBiomeOverride()
    {
        SetupBiomes((Grasslands, "Grasslands"), (Snow, "Snow"));
        SetupAvailableMaps(
            ("A", "Map Set 2", Grasslands),
            ("B", "Map Set 3", Grasslands));
        var sut = await CreateLoadedSut(CreateSut());
        await sut.LoadBiomesAsync();
        sut.IsBiomeOverrideEnabled = true;
        sut.SelectedBiome = sut.BiomeOptions.Single(option => option.Id == Snow);
        sut.Map!.Biome.ShouldBe(Snow);

        sut.SourceFilter.SelectedOption = sut.SourceFilter.Options.Single(option => option.Source == "Map Set 3");

        sut.SelectedMap!.Name.ShouldBe("B");
        sut.IsBiomeOverrideEnabled.ShouldBeFalse();
        sut.SelectedBiome!.Id.ShouldBe(Grasslands);
        sut.Map!.Biome.ShouldBe(Grasslands);
        sut.Map.ShouldBeSameAs(sut.SelectedMap.Map);
    }

    [Fact]
    public async Task LoadMap_WhileFiltered_ResetsFilterToAllAndSelectsLoadedMap()
    {
        SetupAvailableMaps(("A", "Map Set 2", Grasslands));
        const string importedJson = """
                                   {
                                     "Source": "Map Set 4",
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
            .Returns(Task.FromResult<(string? Name, string? Content)>(("NewMap.json", importedJson)));
        var sut = await CreateLoadedSut(CreateSut());
        sut.SourceFilter.SelectedOption = sut.SourceFilter.Options.Single(option => option.Source == "Map Set 2");

        await sut.LoadMapCommand.ExecuteAsync();

        sut.SourceFilter.SelectedOption!.Source.ShouldBeNull();
        sut.SourceFilter.Options.Select(option => option.Source)
            .ShouldBe([null, "Map Set 2", "Map Set 4"]);
        sut.AvailableMaps.OfType<MapPreviewItem>().Select(map => map.Name)
            .ShouldBe(["A", "NewMap"]);
        sut.AvailableMaps.Last().ShouldBeOfType<LoadMapPlaceholder>();
        sut.SelectedMap!.Name.ShouldBe("NewMap");
        sut.SelectedMap.Source.ShouldBe("Map Set 4");
        sut.SelectedMap.IsSelected.ShouldBeTrue();
    }

    [Fact]
    public async Task LoadBiomesAsync_UpdatesHiddenMapDefaultBiomeName()
    {
        SetupBiomes((Grasslands, "Grasslands"), (Desert, "Desert"));
        SetupAvailableMaps(
            ("A", "Map Set 2", Grasslands),
            ("B", "Map Set 3", Desert));
        var sut = await CreateLoadedSut(CreateSut());
        sut.SourceFilter.SelectedOption = sut.SourceFilter.Options.Single(option => option.Source == "Map Set 2");
        sut.AvailableMaps.OfType<MapPreviewItem>().ShouldHaveSingleItem().Name.ShouldBe("A");

        await sut.LoadBiomesAsync();

        var hidden = sut.SourceFilter.AllMaps.Single(map => map.Name == "B");
        sut.AvailableMaps.OfType<MapPreviewItem>().ShouldNotContain(hidden);
        hidden.DefaultBiomeName.ShouldBe("Desert");
        sut.SourceFilter.AllMaps.Single(map => map.Name == "A").DefaultBiomeName.ShouldBe("Grasslands");
    }

    [Fact]
    public async Task SourceFilter_DoesNotDisposePreviews_AndDisposeDisposesEachOnce()
    {
        SetupAvailableMaps(
            ("A", "Map Set 2", Grasslands),
            ("B", "Map Set 3", Grasslands));
        var previews = new List<IDisposable>();
        _previewRenderer.GeneratePreview(Arg.Any<IBattleMap>(), Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns(_ =>
            {
                var preview = Substitute.For<IDisposable>();
                previews.Add(preview);
                return Task.FromResult<object?>(preview);
            });
        var sut = await CreateLoadedSut(CreateSut());
        var mapPreview = sut.SourceFilter.AllMaps[0].PreviewImage as IDisposable;
        mapPreview.ShouldNotBeNull();

        sut.SourceFilter.SelectedOption = sut.SourceFilter.Options.Single(option => option.Source == "Map Set 3");
        sut.SourceFilter.SelectedOption = sut.SourceFilter.Options[0];

        mapPreview.DidNotReceive().Dispose();

        sut.Dispose();

        mapPreview.Received(1).Dispose();
        sut.SourceFilter.AllMaps.ShouldBeEmpty();
        sut.SourceFilter.Options.ShouldBeEmpty();
    }

    [Fact]
    public async Task PreviewRenderedAfterDispose_IsDisposedAndCleared()
    {
        SetupAvailableMaps(("A", "Map Set 2", Grasslands));
        var itemMap = Substitute.For<IBattleMap>();
        _mapFactory.CreateFromData(Arg.Any<BattleMapData>()).Returns(itemMap);
        var renderResult = new TaskCompletionSource<object?>(TaskCreationOptions.RunContinuationsAsynchronously);
        _previewRenderer.GeneratePreview(Arg.Any<IBattleMap>(), Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns(callInfo => ReferenceEquals(callInfo.Arg<IBattleMap>(), itemMap)
                ? renderResult.Task
                : Task.FromResult<object?>(new object()));
        var sut = CreateSut();
        await WaitUntilAsync(() => sut.SourceFilter.AllMaps.Count == 1 && sut.IsLoadingMaps);
        var item = sut.SourceFilter.AllMaps[0];
        var preview = Substitute.For<IDisposable>();
        var disposed = false;
        preview.When(p => p.Dispose()).Do(_ => disposed = true);

        sut.Dispose();
        renderResult.SetResult(preview);

        await WaitUntilAsync(() => disposed && item.PreviewImage is null);
        preview.Received(1).Dispose();
    }

    private static async Task WaitUntilAsync(Func<bool> condition)
    {
        for (var attempt = 0; attempt < 200; attempt++)
        {
            if (condition()) return;
            await Task.Delay(10);
        }

        condition().ShouldBeTrue("condition was not met in time");
    }
}
