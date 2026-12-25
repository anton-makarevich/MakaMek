using System.Text.Json;
using Microsoft.Extensions.Logging;
using NSubstitute;
using Sanet.MakaMek.Assets.Services;
using Sanet.MakaMek.Core.Services;
using Sanet.MakaMek.Map.Data;
using Sanet.MakaMek.Map.Factories;
using Sanet.MakaMek.Map.Models;
using Sanet.MakaMek.Map.Models.Terrains;
using Sanet.MakaMek.Map.Services;
using Sanet.MakaMek.Presentation.ViewModels;
using Sanet.MakaMek.Presentation.ViewModels.Maps;
using Sanet.MakaMek.Services;
using Shouldly;

namespace Sanet.MakaMek.Presentation.Tests.ViewModels.Maps;

public class AvailableMapsServiceTests
{
    private readonly IMapResourceProvider _mapResourceProvider = Substitute.For<IMapResourceProvider>();
    private readonly IBattleMapFactory _mapFactory = Substitute.For<IBattleMapFactory>();
    private readonly IMapPreviewRenderer _previewRenderer = Substitute.For<IMapPreviewRenderer>();
    private readonly IFileService _fileService = Substitute.For<IFileService>();
    private readonly IDispatcherService _dispatcherService = Substitute.For<IDispatcherService>();
    private readonly ILogger<AvailableMapsService> _logger = Substitute.For<ILogger<AvailableMapsService>>();
    private readonly AvailableMapsService _sut;

    public AvailableMapsServiceTests()
    {
        _dispatcherService.InvokeOnUIThread(Arg.Any<Action>())
            .Returns(ci =>
            {
                ci.Arg<Action>()();
                return Task.CompletedTask;
            });
        _previewRenderer.GeneratePreview(Arg.Any<IBattleMap>(), Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<object?>(new object()));
        _sut = new AvailableMapsService(
            _mapResourceProvider,
            _mapFactory,
            _previewRenderer,
            _fileService,
            _dispatcherService,
            _logger);
    }

    private static BattleMapData CreateMapData(string? source = null, List<HexData>? joinColumn = null) => new()
    {
        Source = source!,
        HexData =
        [
            new HexData
            {
                Coordinates = new HexCoordinateData(1, 1),
                Terrains = [new TerrainData { Type = MakaMekTerrains.Clear }]
            }
        ],
        JoinColumn = joinColumn
    };

    [Fact]
    public async Task GetAvailableMapsAsync_CopiesSourceAndJoinColumn()
    {
        List<HexData> joinColumn =
        [
            new HexData
            {
                Coordinates = new HexCoordinateData(16, 1),
                Terrains = [new TerrainData { Type = MakaMekTerrains.Water, Height = -1 }]
            }
        ];
        _mapResourceProvider.GetAvailableMapsAsync()
            .Returns([("Map1", CreateMapData("Map Set 2", joinColumn)), ("Map2", CreateMapData())]);
        _mapFactory.CreateFromData(Arg.Any<BattleMapData>())
            .Returns(_ => new BattleMapFactory().CreateEmpty(1, 1));

        var items = await _sut.GetAvailableMapsAsync();

        items.Count.ShouldBe(2);
        items[0].Source.ShouldBe("Map Set 2");
        items[0].JoinColumn.ShouldBe(joinColumn);
        items[1].Source.ShouldBe("custom");
        items[1].JoinColumn.ShouldBeNull();
    }

    [Fact]
    public async Task CreateItemFromFileAsync_PreservesSourceAndJoinColumn()
    {
        List<HexData> joinColumn =
        [
            new HexData
            {
                Coordinates = new HexCoordinateData(16, 1),
                Terrains = [new TerrainData { Type = MakaMekTerrains.Clear }]
            }
        ];
        var json = JsonSerializer.Serialize(CreateMapData("  Map Set 3  ", joinColumn));
        _mapFactory.CreateFromData(Arg.Any<BattleMapData>())
            .Returns(_ => new BattleMapFactory().CreateEmpty(1, 1));

        var item = await _sut.CreateItemFromFileAsync("Custom.json", json);

        item.ShouldNotBeNull();
        item.Name.ShouldBe("Custom");
        item.Source.ShouldBe("Map Set 3");
        item.JoinColumn.ShouldNotBeNull();
        item.JoinColumn.Count.ShouldBe(1);
        item.JoinColumn[0].Coordinates.ShouldBe(new HexCoordinateData(16, 1));
    }

    [Fact]
    public async Task CreateItemFromFileAsync_WithoutMetadata_UsesDefaults()
    {
        const string json = """
                            {
                              "HexData": [
                                {
                                  "Coordinates": { "Q": 1, "R": 1 },
                                  "Terrains": [{ "Type": 0 }],
                                  "Level": 0
                                }
                              ]
                            }
                            """;
        _mapFactory.CreateFromData(Arg.Any<BattleMapData>())
            .Returns(_ => new BattleMapFactory().CreateEmpty(1, 1));

        var item = await _sut.CreateItemFromFileAsync("Imported.json", json);

        item.ShouldNotBeNull();
        item.Source.ShouldBe("custom");
        item.JoinColumn.ShouldBeNull();
    }

    [Fact]
    public async Task Export_WithCatalogueMetadata_WritesSourceAndJoinColumn()
    {
        List<HexData> joinColumn =
        [
            new HexData
            {
                Coordinates = new HexCoordinateData(16, 1),
                Terrains = [new TerrainData { Type = MakaMekTerrains.Clear }]
            }
        ];
        string? savedJson = null;
        _fileService.SaveJsonFile(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<string>())
            .Returns(ci =>
            {
                savedJson = ci.ArgAt<string>(2);
                return Task.CompletedTask;
            });
        var map = new BattleMapFactory().CreateEmpty(1, 1);
        var item = new MapPreviewItem
        {
            Name = "Map",
            Map = map,
            Source = "Map Set 2",
            JoinColumn = joinColumn
        };

        await _sut.Export(map, item, "Export");

        savedJson.ShouldNotBeNull();
        var exported = JsonSerializer.Deserialize<BattleMapData>(savedJson);
        exported.ShouldNotBeNull();
        exported.Source.ShouldBe("Map Set 2");
        exported.JoinColumn.ShouldNotBeNull();
        exported.JoinColumn.Count.ShouldBe(1);
        exported.JoinColumn[0].Coordinates.ShouldBe(new HexCoordinateData(16, 1));
    }

    [Fact]
    public async Task GetAvailableMapsAsync_AwaitsTerrainAssetInitializationBeforeCreatingMaps()
    {
        var terrainService = Substitute.For<ITerrainAssetService>();
        var initialization = new TaskCompletionSource<IEnumerable<string>>(TaskCreationOptions.RunContinuationsAsynchronously);
        terrainService.GetLoadedBiomes().Returns(initialization.Task);
        _mapResourceProvider.GetAvailableMapsAsync().Returns([("Map1", CreateMapData("Map Set 2"))]);
        _mapFactory.CreateFromData(Arg.Any<BattleMapData>())
            .Returns(_ => new BattleMapFactory().CreateEmpty(1, 1));
        var sut = new AvailableMapsService(
            _mapResourceProvider,
            _mapFactory,
            _previewRenderer,
            _fileService,
            _dispatcherService,
            _logger,
            terrainService);

        var loadTask = sut.GetAvailableMapsAsync();
        await Task.Delay(20);
        loadTask.IsCompleted.ShouldBeFalse();
        _mapFactory.DidNotReceive().CreateFromData(Arg.Any<BattleMapData>());

        initialization.SetResult(["makamek.biomes.desert"]);
        var maps = await loadTask;

        maps.Count.ShouldBe(1);
        _mapFactory.Received(1).CreateFromData(Arg.Any<BattleMapData>());
    }

    [Fact]
    public async Task CreateItemFromFileAsync_AwaitsTerrainAssetInitializationBeforeCreatingMaps()
    {
        var terrainService = Substitute.For<ITerrainAssetService>();
        var initialization = new TaskCompletionSource<IEnumerable<string>>(TaskCreationOptions.RunContinuationsAsynchronously);
        terrainService.GetLoadedBiomes().Returns(initialization.Task);
        var json = JsonSerializer.Serialize(CreateMapData("Map Set 3"));
        _mapFactory.CreateFromData(Arg.Any<BattleMapData>())
            .Returns(_ => new BattleMapFactory().CreateEmpty(1, 1));
        var sut = new AvailableMapsService(
            _mapResourceProvider,
            _mapFactory,
            _previewRenderer,
            _fileService,
            _dispatcherService,
            _logger,
            terrainService);

        var loadTask = sut.CreateItemFromFileAsync("Custom.json", json);
        await Task.Delay(20);
        loadTask.IsCompleted.ShouldBeFalse();
        _mapFactory.DidNotReceive().CreateFromData(Arg.Any<BattleMapData>());

        initialization.SetResult(["makamek.biomes.desert"]);
        var item = await loadTask;

        item.ShouldNotBeNull();
        _mapFactory.Received(1).CreateFromData(Arg.Any<BattleMapData>());
    }

    [Fact]
    public async Task Export_WithoutCatalogueItem_WritesCustomSourceAndNoJoinColumn()
    {
        string? savedJson = null;
        _fileService.SaveJsonFile(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<string>())
            .Returns(ci =>
            {
                savedJson = ci.ArgAt<string>(2);
                return Task.CompletedTask;
            });
        var map = new BattleMapFactory().CreateEmpty(1, 1);

        await _sut.Export(map, null, "Export");

        savedJson.ShouldNotBeNull();
        var exported = JsonSerializer.Deserialize<BattleMapData>(savedJson);
        exported.ShouldNotBeNull();
        exported.Source.ShouldBe("custom");
        exported.JoinColumn.ShouldBeNull();
        savedJson.ShouldNotContain("JoinColumn");
    }
}
