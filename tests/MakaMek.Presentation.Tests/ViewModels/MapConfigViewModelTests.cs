using Microsoft.Extensions.Logging;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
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
using Sanet.MakaMek.Services;
using Shouldly;

namespace Sanet.MakaMek.Presentation.Tests.ViewModels;

public class MapConfigViewModelTests
{
    private readonly MapConfigViewModel _sut;
    private readonly IMapPreviewRenderer _previewRenderer = Substitute.For<IMapPreviewRenderer>();
    private readonly IBattleMapFactory _mapFactory = Substitute.For<IBattleMapFactory>();
    private readonly IMapResourceProvider _mapResourceProvider = Substitute.For<IMapResourceProvider>();
    private readonly IFileService _fileService = Substitute.For<IFileService>();
    private readonly ILogger<MapConfigViewModel> _logger = Substitute.For<ILogger<MapConfigViewModel>>();
    private readonly ILogger<AvailableMapsService> _availableMapsLogger = Substitute.For<ILogger<AvailableMapsService>>();
    private readonly IDispatcherService _dispatcherService = Substitute.For<IDispatcherService>();
    private readonly ILocalizationService _localizationService = Substitute.For<ILocalizationService>();

    private const string TestBiome = "makamek.biomes.desert";
    
    public MapConfigViewModelTests()
    {
        _mapFactory.GenerateMap(Arg.Any<int>(), Arg.Any<int>(), Arg.Any<ITerrainGenerator>())
            .Returns(ci => (BattleMap)new BattleMapFactory().CreateEmpty(ci.ArgAt<int>(0), ci.ArgAt<int>(1)));
        
        // Configure the dispatcher to execute actions immediately
        _dispatcherService.RunOnUIThread(Arg.InvokeDelegate<Action>());
        _dispatcherService.RunOnUIThread(Arg.InvokeDelegate<Func<Task>>());
        _dispatcherService.InvokeOnUIThread(Arg.Any<Action>())
            .Returns(ci =>
            {
                ci.Arg<Action>()();
                return Task.CompletedTask;
            });
        
        // Configure localization service mock - return the key if not configured
        var formattedKeys = new HashSet<string>
        {
            "MapConfig_Width_Formatted",
            "MapConfig_Height_Formatted",
            "MapConfig_ForestCoverage_Formatted",
            "MapConfig_LightWoods_Formatted",
            "MapConfig_HillCoverage_Formatted",
            "MapConfig_MaxElevation_Formatted",
            "MapConfig_RoughCoverage_Formatted",
            "MapConfig_LakeCoverage_Formatted",
            "MapConfig_LakeMaxDepth_Formatted",
            "MapConfig_RiverCount_Formatted",
            "MapConfig_RoadCount_Formatted"
        };
        _localizationService.GetString(Arg.Is<string>(k => !formattedKeys.Contains(k))).Returns(callInfo => callInfo.Arg<string>());
        _localizationService.GetString("MapConfig_Width_Formatted").Returns("Width: {0} hexes");
        _localizationService.GetString("MapConfig_Height_Formatted").Returns("Height: {0} hexes");
        _localizationService.GetString("MapConfig_ForestCoverage_Formatted").Returns("Forest Coverage: {0}%");
        _localizationService.GetString("MapConfig_LightWoods_Formatted").Returns("Light Woods: {0}%");
        _localizationService.GetString("MapConfig_HillCoverage_Formatted").Returns("Hill Coverage: {0}%");
        _localizationService.GetString("MapConfig_MaxElevation_Formatted").Returns("Max Elevation: {0}");
        _localizationService.GetString("MapConfig_RoughCoverage_Formatted").Returns("Rough Coverage: {0}%");
        _localizationService.GetString("MapConfig_LakeCoverage_Formatted").Returns("Lake Coverage: {0}%");
        _localizationService.GetString("MapConfig_LakeMaxDepth_Formatted").Returns("Lake Max Depth: {0}");
        _localizationService.GetString("MapConfig_RiverCount_Formatted").Returns("Rivers: {0}");
        _localizationService.GetString("MapConfig_RoadCount_Formatted").Returns("Roads: {0}");
        
        _sut = CreateSut();
    }

    private MapConfigViewModel CreateSut() =>
        new(
            new MapGenerationService(_mapFactory, _previewRenderer),
            new AvailableMapsService(
                _mapResourceProvider,
                _mapFactory,
                _previewRenderer,
                _fileService,
                _dispatcherService,
                _availableMapsLogger),
            new MapSourceFilter(_localizationService),
            _dispatcherService,
            _logger,
            _localizationService);

    private static BattleMapData CreateSingleMapData() =>
        new()
        {
            Biome = TestBiome,
            HexData =
            [
                new HexData
                {
                    Coordinates = new HexCoordinateData(1, 1),
                    Terrains = [new TerrainData {Type=MakaMekTerrains.Clear}],
                    Level = 0
                }
            ]
        };

    [Fact]
    public void Constructor_SetsDefaultValues()
    {
        _sut.MapWidth.ShouldBe(15);
        _sut.MapHeight.ShouldBe(17);
        _sut.ForestCoverage.ShouldBe(20);
        _sut.LightWoodsPercentage.ShouldBe(30);
        _sut.HasForest.ShouldBeTrue();
        _sut.RoughCoverage.ShouldBe(10);
        _sut.LakeMaxDepth.ShouldBe(2);
        _sut.HasHills.ShouldBeFalse();
        _sut.HasLakes.ShouldBeFalse();
        _sut.RiverCount.ShouldBe(0);
    }

    [Theory]
    [InlineData(0, false)]
    [InlineData(1, true)]
    [InlineData(50, true)]
    public void ForestCoverage_WhenChanged_UpdatesHasForest(int coverage, bool expectedEnabled)
    {
        _sut.ForestCoverage = coverage;

        _sut.HasForest.ShouldBe(expectedEnabled);
    }

    [Theory]
    [InlineData(0, false)]
    [InlineData(1, true)]
    [InlineData(50, true)]
    public void HillCoverage_WhenChanged_UpdatesHasHills(int coverage, bool expectedEnabled)
    {
        _sut.HillCoverage = coverage;

        _sut.HasHills.ShouldBe(expectedEnabled);
    }

    [Theory]
    [InlineData(0, false)]
    [InlineData(1, true)]
    [InlineData(50, true)]
    public void LakeCoverage_WhenChanged_UpdatesHasLakes(int coverage, bool expectedEnabled)
    {
        _sut.LakeCoverage = coverage;

        _sut.HasLakes.ShouldBe(expectedEnabled);
    }

    [Fact]
    public void MapWidth_SetAndGet_ShouldUpdateCorrectly()
    {
        var newWidth = 20;

        _sut.MapWidth = newWidth;

        _sut.MapWidth.ShouldBe(newWidth);
    }

    [Fact]
    public void MapHeight_SetAndGet_ShouldUpdateCorrectly()
    {
        var newHeight = 25;

        _sut.MapHeight = newHeight;

        _sut.MapHeight.ShouldBe(newHeight);
    }

    [Fact]
    public void ForestCoverage_SetAndGet_ShouldUpdateCorrectly()
    {
        var newCoverage = 35;

        _sut.ForestCoverage = newCoverage;

        _sut.ForestCoverage.ShouldBe(newCoverage);
    }

    [Fact]
    public void LightWoodsPercentage_SetAndGet_ShouldUpdateCorrectly()
    {
        const int newPercentage = 60;

        _sut.LightWoodsPercentage = newPercentage;

        _sut.LightWoodsPercentage.ShouldBe(newPercentage);
    }
    
    [Fact]
    public void HillCoverage_SetAndGet_ShouldUpdateCorrectly()
    {
        const int newCoverage = 35;

        _sut.HillCoverage = newCoverage;

        _sut.HillCoverage.ShouldBe(newCoverage);
    }
    
    [Fact]
    public void MaxElevation_SetAndGet_ShouldUpdateCorrectly()
    {
        const int newElevation = 3;

        _sut.MaxElevation = newElevation;

        _sut.MaxElevation.ShouldBe(newElevation);
    }

    [Fact]
    public void LakeCoverage_SetAndGet_ShouldUpdateCorrectly()
    {
        const int newCoverage = 15;

        _sut.LakeCoverage = newCoverage;

        _sut.LakeCoverage.ShouldBe(newCoverage);
    }

    [Fact]
    public void LakeMaxDepth_SetAndGet_ShouldUpdateCorrectly()
    {
        const int newDepth = 3;

        _sut.LakeMaxDepth = newDepth;

        _sut.LakeMaxDepth.ShouldBe(newDepth);
    }

    [Fact]
    public void MapWidthFormatted_ReturnsFormattedValue()
    {
        _sut.MapWidthFormatted.ShouldBe("Width: 15 hexes");
    }

    [Fact]
    public void MapHeightFormatted_ReturnsFormattedValue()
    {
        _sut.MapHeightFormatted.ShouldBe("Height: 17 hexes");
    }

    [Fact]
    public void ForestCoverageFormatted_ReturnsFormattedValue()
    {
        _sut.ForestCoverageFormatted.ShouldBe("Forest Coverage: 20%");
    }

    [Fact]
    public void LightWoodsFormatted_ReturnsFormattedValue()
    {
        _sut.LightWoodsFormatted.ShouldBe("Light Woods: 30%");
    }

    [Fact]
    public void HillCoverageFormatted_ReturnsFormattedValue()
    {
        _sut.HillCoverageFormatted.ShouldBe("Hill Coverage: 0%");
    }

    [Fact]
    public void MaxElevationFormatted_ReturnsFormattedValue()
    {
        _sut.MaxElevationFormatted.ShouldBe("Max Elevation: 2");
    }

    [Fact]
    public void LakeCoverageFormatted_ReturnsFormattedValue()
    {
        _sut.LakeCoverageFormatted.ShouldBe("Lake Coverage: 0%");
    }

    [Fact]
    public void LakeMaxDepthFormatted_ReturnsFormattedValue()
    {
        _sut.LakeMaxDepthFormatted.ShouldBe("Lake Max Depth: 2");
    }

    [Fact]
    public void MapWidthFormatted_UpdatesWhenMapWidthChanges()
    {
        _sut.MapWidth = 20;

        _sut.MapWidthFormatted.ShouldBe("Width: 20 hexes");
    }

    [Fact]
    public void MapHeightFormatted_UpdatesWhenMapHeightChanges()
    {
        _sut.MapHeight = 25;

        _sut.MapHeightFormatted.ShouldBe("Height: 25 hexes");
    }

    [Fact]
    public void ForestCoverageFormatted_UpdatesWhenForestCoverageChanges()
    {
        _sut.ForestCoverage = 35;

        _sut.ForestCoverageFormatted.ShouldBe("Forest Coverage: 35%");
    }

    [Fact]
    public void LightWoodsFormatted_UpdatesWhenLightWoodsPercentageChanges()
    {
        _sut.LightWoodsPercentage = 50;

        _sut.LightWoodsFormatted.ShouldBe("Light Woods: 50%");
    }

    [Fact]
    public void HillCoverageFormatted_UpdatesWhenHillCoverageChanges()
    {
        _sut.HillCoverage = 15;

        _sut.HillCoverageFormatted.ShouldBe("Hill Coverage: 15%");
    }

    [Fact]
    public void MaxElevationFormatted_UpdatesWhenMaxElevationChanges()
    {
        _sut.MaxElevation = 4;

        _sut.MaxElevationFormatted.ShouldBe("Max Elevation: 4");
    }

    [Fact]
    public void LakeCoverageFormatted_UpdatesWhenLakeCoverageChanges()
    {
        _sut.LakeCoverage = 10;

        _sut.LakeCoverageFormatted.ShouldBe("Lake Coverage: 10%");
    }

    [Fact]
    public void RiverCountFormatted_UpdatesWhenRiverCountChanges()
    {
        _sut.RiverCount = 2;

        _sut.RiverCountFormatted.ShouldBe("Rivers: 2");
    }

    [Fact]
    public void LakeMaxDepthFormatted_UpdatesWhenLakeMaxDepthChanges()
    {
        _sut.LakeMaxDepth = 3;

        _sut.LakeMaxDepthFormatted.ShouldBe("Lake Max Depth: 3");
    }

    [Fact]
    public void RiverCount_SetAndGet_ShouldUpdateCorrectly()
    {
        const int newCount = 2;

        _sut.RiverCount = newCount;

        _sut.RiverCount.ShouldBe(newCount);
    }

    [Fact]
    public void RoughCoverage_SetAndGet_ShouldUpdateCorrectly()
    {
        const int newCoverage = 15;

        _sut.RoughCoverage = newCoverage;

        _sut.RoughCoverage.ShouldBe(newCoverage);
    }

    [Fact]
    public void RiverCountFormatted_ReturnsFormattedValue()
    {
        _sut.RiverCountFormatted.ShouldBe("Rivers: 0");
    }

    [Fact]
    public void Constructor_SetsDefaultRoadCount()
    {
        _sut.RoadCount.ShouldBe(0);
    }

    [Fact]
    public void RoadCount_SetAndGet_ShouldUpdateCorrectly()
    {
        const int newCount = 2;

        _sut.RoadCount = newCount;

        _sut.RoadCount.ShouldBe(newCount);
    }

    [Fact]
    public void RoadCountFormatted_ReturnsFormattedValue()
    {
        _sut.RoadCountFormatted.ShouldBe("Roads: 0");
    }

    [Fact]
    public void RoadCountFormatted_UpdatesWhenRoadCountChanges()
    {
        _sut.RoadCount = 2;

        _sut.RoadCountFormatted.ShouldBe("Roads: 2");
    }

    [Fact]
    public void RoughCoverageFormatted_ReturnsFormattedValue()
    {
        _sut.RoughCoverageFormatted.ShouldBe("Rough Coverage: 10%");
    }

    [Fact]
    public void RoughCoverageFormatted_UpdatesWhenRoughCoverageChanges()
    {
        _sut.RoughCoverage = 20;

        _sut.RoughCoverageFormatted.ShouldBe("Rough Coverage: 20%");
    }

    [Fact]
    public void MaxRoughCoverage_DefaultsTo100MinusForestCoverage()
    {
        // ForestCoverage defaults to 20
        _sut.MaxRoughCoverage.ShouldBe(80);
    }

    [Fact]
    public void MaxRoughCoverage_UpdatesWhenForestCoverageChanges()
    {
        _sut.ForestCoverage = 50;

        _sut.MaxRoughCoverage.ShouldBe(50);
    }

    [Fact]
    public void ForestCoverage_WhenChanged_NotifiesMaxRoughCoverage()
    {
        var notified = false;
        _sut.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(MapConfigViewModel.MaxRoughCoverage))
                notified = true;
        };

        _sut.ForestCoverage = 30;

        notified.ShouldBeTrue();
    }

    [Fact]
    public void ForestCoverage_WhenChanged_NotifiesRoughCoverageFormatted()
    {
        var notified = false;
        _sut.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(MapConfigViewModel.RoughCoverageFormatted))
                notified = true;
        };

        _sut.ForestCoverage = 30;

        notified.ShouldBeTrue();
    }

    [Fact]
    public void MaxForestCoverage_DefaultsTo100MinusRoughCoverage()
    {
        _sut.MaxForestCoverage.ShouldBe(100 - _sut.RoughCoverage);
    }

    [Fact]
    public void MaxForestCoverage_UpdatesWhenRoughCoverageChanges()
    {
        _sut.RoughCoverage = 30;

        _sut.MaxForestCoverage.ShouldBe(70);
    }

    [Fact]
    public void RoughCoverage_WhenChanged_NotifiesMaxForestCoverage()
    {
        var notified = false;
        _sut.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(MapConfigViewModel.MaxForestCoverage))
                notified = true;
        };

        _sut.RoughCoverage = 20;

        notified.ShouldBeTrue();
    }

    [Fact]
    public async Task Constructor_GeneratesInitialPreview()
    {
        // Arrange - setup mock to return a completed task
        var objectImage = new object();
        _previewRenderer.GeneratePreview(
            Arg.Any<IBattleMap>(),
            Arg.Any<int>(),
            Arg.Any<CancellationToken>()).Returns(Task.FromResult<object?>(objectImage));
            
        // Act - create a new instance
        var sut = CreateSut();
        
        // Allow any pending async operations to complete
        var i = 0;
        while (sut.IsGenerating)
        {
            await Task.Delay(10);
            i++;
            if (i > 10) throw new TimeoutException("Preview generation timed out");
        }

        // Assert - initial preview should be generated
        await _previewRenderer.Received().GeneratePreview(
            Arg.Any<IBattleMap>(),
            Arg.Any<int>(),
            Arg.Any<CancellationToken>());
        sut.SelectedTabIndex = 1; // Switch to the Generate tab to access the generated map
        sut.Map.ShouldNotBeNull();
        sut.IsGenerating.ShouldBeFalse();
    }

    [Fact]
    public async Task PreviewImage_IsNotNull_AfterConstruction()
    {
        // Arrange
        var mockImage = new object();
        _previewRenderer.GeneratePreview(
            Arg.Any<IBattleMap>(),
            Arg.Any<int>(),
            Arg.Any<CancellationToken>()).Returns(Task.FromResult<object?>(mockImage));

        // Act
        var sut = CreateSut();
        
        // Allow any pending async operations to complete
        await Task.Delay(100);

        // Assert
        sut.PreviewImage.ShouldBe(mockImage);
    }

    [Fact]
    public async Task MapHeight_Changed_GeneratesNewPreview()
    {
        // Arrange
        var mockImage1 = Substitute.For<IDisposable>();
        var mockImage2 = Substitute.For<IDisposable>();
        _previewRenderer.GeneratePreview(
            Arg.Any<IBattleMap>(),
            Arg.Any<int>(),
            Arg.Any<CancellationToken>()).Returns(
            Task.FromResult<object?>(mockImage1),
            Task.FromResult<object?>(mockImage2));

        // Act
        var sut = CreateSut();
        var i = 0;
        while (sut.IsGenerating)
        {
            await Task.Delay(10);
            i++;
            if (i > 10) throw new TimeoutException("Preview generation timed out");
        }
        sut.PreviewImage.ShouldBe(mockImage1);
        sut.MapHeight = 20;
        sut.IsGenerating.ShouldBeTrue();
        sut.PreviewImage.ShouldBe(mockImage1);

        // Wait for the delay to complete
        i = 0;
        while (sut.IsGenerating)
        {
            await Task.Delay(10);
            i++;
            if (i > 100) throw new TimeoutException("Preview generation timed out");
        }

        // Assert
        sut.PreviewImage.ShouldBe(mockImage2);
        sut.IsGenerating.ShouldBeFalse();
        mockImage1.Received().Dispose();
    }

    [Fact]
    public async Task PreviewImage_RemainsNull_WhenGeneratePreviewReturnsNull()
    {
        // Arrange
        _previewRenderer.GeneratePreview(
            Arg.Any<IBattleMap>(),
            Arg.Any<int>(),
            Arg.Any<CancellationToken>()).Returns(Task.FromResult<object?>(null));

        // Act
        var sut = CreateSut();
        var i = 0;
        while (sut.IsGenerating)
        {
            await Task.Delay(10);
            i++;
            if (i > 100) throw new TimeoutException("Preview generation timed out");
        }

        // Assert
        sut.PreviewImage.ShouldBeNull();
        sut.SelectedTabIndex = 1; // Switch to the Generate tab to access the generated map
        sut.Map.ShouldNotBeNull();
        sut.IsGenerating.ShouldBeFalse();
    }

    [Fact]
    public async Task LoadAvailableMapsAsync_PreselectsFirstMap()
    {
        // Arrange
        var mapData = CreateSingleMapData();
        _mapResourceProvider.GetAvailableMapsAsync()
            .Returns(new List<(string Name, BattleMapData MapData)>
            {
                ("Map1", mapData),
                ("Map2", mapData)
            });
        var map = (BattleMap)new BattleMapFactory().CreateEmpty(5, 5);
        _mapFactory.CreateFromData(Arg.Any<BattleMapData>()).Returns(map);
        
        var previewImage = new object();
        _previewRenderer.GeneratePreview(
            Arg.Any<IBattleMap>(),
            Arg.Any<int>(),
            Arg.Any<CancellationToken>()).Returns(Task.FromResult<object?>(previewImage));

        var sut = CreateSut();

        // Act
        await sut.LoadAvailableMaps();

        // Assert
        var maps = sut.AvailableMaps.OfType<MapPreviewItem>().ToList();
        maps.Count.ShouldBe(2);
        maps[0].PreviewImage.ShouldBe(previewImage);
        sut.SelectedMap.ShouldNotBeNull();
        sut.SelectedMap.Name.ShouldBe("Map1");
        sut.SelectedMap.IsSelected.ShouldBeTrue();
        sut.AvailableMaps.Last().ShouldBeOfType<LoadMapPlaceholder>();
    }

    [Fact]
    public async Task SelectMap_UpdatesSelectedMapAndDeselectsPrevious()
    {
        // Arrange
        var mapData = CreateSingleMapData();
        _mapResourceProvider.GetAvailableMapsAsync()
            .Returns(new List<(string Name, BattleMapData MapData)>
            {
                ("Map1", mapData),
                ("Map2", mapData)
            });

        var map = (BattleMap)new BattleMapFactory().CreateEmpty(5, 5);
        _mapFactory.CreateFromData(Arg.Any<BattleMapData>()).Returns(map);

        var sut = CreateSut();
        await sut.LoadAvailableMaps();

        var maps = sut.AvailableMaps.OfType<MapPreviewItem>().ToList();

        // Act
        sut.SelectMap(maps[1]);

        // Assert
        sut.SelectedMap.ShouldBe(maps[1]);
        maps[0].IsSelected.ShouldBeFalse();
        maps[1].IsSelected.ShouldBeTrue();
    }

    [Fact]
    public async Task Map_ReturnsSelectedMap_WhenTabIndexIsZero()
    {
        // Arrange
        var mapData = CreateSingleMapData();
        _mapResourceProvider.GetAvailableMapsAsync()
            .Returns(new List<(string Name, BattleMapData MapData)>
            {
                ("TestMap", mapData)
            });
        var map = (BattleMap)new BattleMapFactory().CreateEmpty(5, 5);
        _mapFactory.CreateFromData(Arg.Any<BattleMapData>()).Returns(map);

        var sut = CreateSut();
        await sut.LoadAvailableMaps();

        // Act
        sut.SelectedTabIndex = 0;

        // Assert
        sut.Map.ShouldBe(map);
    }

    [Fact]
    public void Map_ReturnsGeneratedMap_WhenTabIndexIsOne()
    {
        // GeneratedMap is set synchronously (before the first await) inside UpdateMapAsync,
        // so this synchronous test is reliable without awaiting.
        // Act
        _sut.SelectedTabIndex = 1;

        // Assert
        _sut.Map.ShouldNotBeNull();
    }

    [Fact]
    public void SelectedTabIndex_DefaultsToZero()
    {
        _sut.SelectedTabIndex.ShouldBe(0);
    }

    [Fact]
    public void AvailableMaps_InitiallyEmpty()
    {
        _sut.AvailableMaps.OfType<MapPreviewItem>().ShouldBeEmpty();
    }

    [Fact]
    public void IsLoadingMaps_DefaultsToFalse()
    {
        // Arrange
        var sut = CreateSut();

        // Assert
        sut.IsLoadingMaps.ShouldBeFalse();
    }

    [Fact]
    public async Task LoadAvailableMapsAsync_HandlesException_AndSetsLoadingToFalse()
    {
        // Arrange
        _mapResourceProvider.GetAvailableMapsAsync()
            .ThrowsAsync(new InvalidOperationException("Test exception"));

        var sut = CreateSut();

        // Act
        await sut.LoadAvailableMaps();

        // Assert
        sut.IsLoadingMaps.ShouldBeFalse();
        sut.AvailableMaps.ShouldBeEmpty();
        _logger.Received().Log(
            LogLevel.Error,
            Arg.Any<EventId>(),
            Arg.Any<object>(),
            Arg.Any<InvalidOperationException>(),
            Arg.Any<Func<object, Exception?, string>>()
        );
    }

    [Fact]
    public async Task Dispose_DisposesPreviewImage()
    {
        // Arrange
        var mockDisposable = Substitute.For<IDisposable>();
        _previewRenderer.GeneratePreview(
            Arg.Any<IBattleMap>(),
            Arg.Any<int>(),
            Arg.Any<CancellationToken>()).Returns(Task.FromResult<object?>(mockDisposable));
        var mapData = CreateSingleMapData();
        _mapResourceProvider.GetAvailableMapsAsync()
            .Returns(new List<(string Name, BattleMapData MapData)>
            {
                ("TestMap", mapData)
            });
        var map = (BattleMap)new BattleMapFactory().CreateEmpty(5, 5);
        _mapFactory.CreateFromData(Arg.Any<BattleMapData>()).Returns(map);

        var sut = CreateSut();
        
        await sut.LoadAvailableMaps();

        // Act
        sut.Dispose();

        // Assert
        mockDisposable.Received(3).Dispose(); // one for the generated map, one for the initially loaded available map and one for the reloaded map
    }
    
    [Fact]
    public void Dispose_CalledTwice_DoesNotThrow()
    {
        // Arrange
        var sut = CreateSut();

        // Act & Assert - Should not throw
        sut.Dispose();
        sut.Dispose(); // Calling twice should be safe
    }

    [Fact]
    public async Task LoadMapCommand_LoadsMapAndSelects()
    {
        // Arrange
        const string mapJson = """
                               {
                                 "Biome": "makamek.biomes.grasslands",
                                 "HexData": [
                                 {
                                   "Coordinates": {
                                     "Q": 1,
                                     "R": 1
                                   },
                                   "Terrains": [{"Type": 0 }],
                                   "Level": 0
                                 }
                                 ]
                               }
                               """;
        const string fileName = "TestMap.json";
        _fileService.OpenFile(Arg.Any<string>()).Returns(Task.FromResult<(string? Name, string? Content)>((fileName, mapJson)));

        var expectedMap = (BattleMap)new BattleMapFactory().CreateEmpty(2, 2);
        _mapFactory.CreateFromData(Arg.Any<BattleMapData>()).Returns(expectedMap);
        
        var sut = CreateSut();
        
        // Act
        await sut.LoadMapCommand.ExecuteAsync();
        
        // Assert
        sut.AvailableMaps.OfType<MapPreviewItem>().ShouldContain(m => m.Name == "TestMap"); // .json should be trimmed
        sut.SelectedMap.ShouldNotBeNull();
        sut.SelectedMap!.Name.ShouldBe("TestMap");
        sut.SelectedMap.Map.ShouldBe(expectedMap);
        sut.SelectedTabIndex = 0; // ensure the Select Map tab is active
        sut.Map.ShouldBe(expectedMap);
    }

    [Fact]
    public async Task LoadMapCommand_WhenFileContentIsEmpty_DoesNothing()
    {
        // Arrange
        _fileService.OpenFile(Arg.Any<string>())
            .Returns(Task.FromResult<(string? Name, string? Content)>(("TestMap.json", "   ")));

        var sut = CreateSut();

        // Act
        await sut.LoadMapCommand.ExecuteAsync();

        // Assert
        sut.AvailableMaps.OfType<MapPreviewItem>().ShouldBeEmpty();
        sut.SelectedMap.ShouldBeNull();
        _mapFactory.DidNotReceive().CreateFromData(Arg.Any<BattleMapData>());
    }

    [Fact]
    public async Task LoadMapCommand_WhenHexDataIsEmpty_DoesNothing()
    {
        // Arrange
        _fileService.OpenFile(Arg.Any<string>())
            .Returns(Task.FromResult<(string? Name, string? Content)>(("TestMap.json", """{"HexData": []}""")));

        var sut = CreateSut();

        // Act
        await sut.LoadMapCommand.ExecuteAsync();

        // Assert
        sut.AvailableMaps.OfType<MapPreviewItem>().ShouldBeEmpty();
        sut.SelectedMap.ShouldBeNull();
        _mapFactory.DidNotReceive().CreateFromData(Arg.Any<BattleMapData>());
    }

    [Fact]
    public async Task LoadMapCommand_WhenOpenFileThrows_LogsErrorAndDoesNotThrow()
    {
        // Arrange
        var ex = new InvalidOperationException("boom");
        _fileService.OpenFile(Arg.Any<string>())
            .Returns(_ => Task.FromException<(string? Name, string? Content)>(ex));

        var sut = CreateSut();

        // Act
        await sut.LoadMapCommand.ExecuteAsync();

        // Assert
        sut.AvailableMaps.OfType<MapPreviewItem>().ShouldBeEmpty();
        sut.SelectedMap.ShouldBeNull();
        _logger.Received(1).Log(
            LogLevel.Error,
            Arg.Any<EventId>(),
            Arg.Any<object>(),
            ex,
            Arg.Any<Func<object, Exception?, string>>()
        );
    }
    
    [Fact]
    public async Task LoadMapCommand_WhenFileNameIsEmpty_UsesDefaultMapName()
    {
        // Arrange
        _fileService.OpenFile(Arg.Any<string>())
            .Returns(Task.FromResult<(string? Name, string? Content)>((null, "{\"HexData\":[{\"Coordinates\":{\"Q\":1,\"R\":1},\"Terrains\":[{\"Type\":0}],\"Level\":0}]}")));

        _mapFactory.CreateFromData(Arg.Any<BattleMapData>()).Returns((BattleMap)new BattleMapFactory().CreateEmpty(2, 2));

        var sut = CreateSut();

        // Act
        await sut.LoadMapCommand.ExecuteAsync();

        // Assert
        sut.AvailableMaps.OfType<MapPreviewItem>().ShouldContain(m => m.Name == "Loaded Map");
    }

    [Fact]
    public void LoadAvailableMaps_PopulatesItemsImmediately_ThenGeneratesPreviewsInParallel()
    {
        // Arrange
        var mapData = CreateSingleMapData();
        var maps = new List<(string Name, BattleMapData MapData)>
        {
            ("Map1", mapData),
            ("Map2", mapData),
            ("Map3", mapData)
        };
        _mapResourceProvider.GetAvailableMapsAsync().Returns(maps);

        var map = (BattleMap)new BattleMapFactory().CreateEmpty(5, 5);
        _mapFactory.CreateFromData(Arg.Any<BattleMapData>()).Returns(map);

        var previewImage = new object();
        var previewGenerationTasks = new List<Task<object?>>();

        _previewRenderer.GeneratePreview(
                Arg.Any<IBattleMap>(),
                Arg.Any<int>(),
                Arg.Any<CancellationToken>())
            .Returns(_ =>
            {
                var task = Task.FromResult<object?>(previewImage);
                previewGenerationTasks.Add(task);
                return task;
            });

        var sut = CreateSut();

        // Items should be populated immediately
        var mapItems = sut.AvailableMaps.OfType<MapPreviewItem>().ToList();
        mapItems.Count.ShouldBe(3);
        mapItems.All(m => !string.IsNullOrEmpty(m.Name)).ShouldBeTrue();
        sut.AvailableMaps.Last().ShouldBeOfType<LoadMapPlaceholder>();

        // Preselection should happen immediately
        sut.SelectedMap.ShouldNotBeNull();
        sut.SelectedMap.Name.ShouldBe("Map1");
        sut.SelectedMap.IsSelected.ShouldBeTrue();

        // Assert - all previews should be generated
        previewGenerationTasks.Count.ShouldBe(4);// 3 loaded and 1 generated
        mapItems.All(m => m.PreviewImage == previewImage).ShouldBeTrue();
    }

    [Fact]
    public async Task LoadAvailableMaps_WhenPreviewGenerationFails_LogsErrorAndLeavesPreviewNull()
    {
        // Arrange
        var mapData1 = new BattleMapData
        {
            HexData =
            [
                new HexData
                {
                    Coordinates = new HexCoordinateData(1, 1),
                    Terrains = [new TerrainData {Type=MakaMekTerrains.Clear}],
                    Level = 0
                }
            ]
        };

        var mapData2 = new BattleMapData
        {
            HexData =
            [
                new HexData
                {
                    Coordinates = new HexCoordinateData(2, 2),
                    Terrains = [new TerrainData {Type=MakaMekTerrains.Clear}],
                    Level = 0
                }
            ]
        };

        _mapResourceProvider.GetAvailableMapsAsync()
            .Returns(new List<(string Name, BattleMapData MapData)>
            {
                ("Map1", mapData1),
                ("Map2", mapData2)
            });

        var map1 = (BattleMap)new BattleMapFactory().CreateEmpty(5, 5);
        var map2 = (BattleMap)new BattleMapFactory().CreateEmpty(6, 6);

        _mapFactory.CreateFromData(mapData1).Returns(map1);
        _mapFactory.CreateFromData(mapData2).Returns(map2);
        
        _previewRenderer.GeneratePreview(
            Arg.Is<IBattleMap>(x => x.Width == 5 && x.Height == 5),
            Arg.Any<int>(),
            Arg.Any<CancellationToken>())
            .Returns(Task.FromException<object?>(new InvalidOperationException("Preview failed")));
        
        _previewRenderer.GeneratePreview(
            Arg.Is<IBattleMap>(x => x.Width == 6 && x.Height == 6),
            Arg.Any<int>(),
            Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<object?>(new object()));

        var sut = CreateSut();
        
        // Act
        await sut.LoadAvailableMaps();

        // Assert
        var mapItems = sut.AvailableMaps.OfType<MapPreviewItem>().ToList();
        mapItems.Count.ShouldBe(2);
        sut.AvailableMaps.Last().ShouldBeOfType<LoadMapPlaceholder>();
        
        // Map1 should have a null preview due to an error
        var map1Item = mapItems.First(m => m.Name == "Map1");
        map1Item.PreviewImage.ShouldBeNull();
        
        // Map2 should have a preview
        var map2Item = mapItems.First(m => m.Name == "Map2");
        map2Item.PreviewImage.ShouldNotBeNull();
        
        // Error should be logged for Map1
        _availableMapsLogger.Received().Log(
            LogLevel.Error,
            Arg.Any<EventId>(),
            Arg.Any<object>(),
            Arg.Any<InvalidOperationException>(),
            Arg.Any<Func<object, Exception?, string>>());
    }

    [Fact]
    public async Task LoadAvailableMaps_WhenNoMapsAvailable_DoesNotThrow()
    {
        // Arrange
        _mapResourceProvider.GetAvailableMapsAsync()
            .Returns(new List<(string Name, BattleMapData MapData)>());

        var sut = CreateSut();

        // Act & Assert - Should not throw
        await sut.LoadAvailableMaps();
        
        sut.AvailableMaps.Count.ShouldBe(1);
        sut.AvailableMaps[0].ShouldBeOfType<LoadMapPlaceholder>();
        sut.SelectedMap.ShouldBeNull();
        sut.IsLoadingMaps.ShouldBeFalse();
    }

    [Fact]
    public async Task LoadAvailableMaps_AddsPlaceholder_WhenNoMapsAvailable()
    {
        _mapResourceProvider.GetAvailableMapsAsync()
            .Returns(new List<(string Name, BattleMapData MapData)>());

        var sut = CreateSut();
        await sut.LoadAvailableMaps();

        sut.AvailableMaps.ShouldHaveSingleItem();
        sut.AvailableMaps[0].ShouldBeOfType<LoadMapPlaceholder>();
    }

    [Fact]
    public async Task LoadAvailableMaps_AppendsPlaceholderAtEnd()
    {
        var mapData = CreateSingleMapData();
        _mapResourceProvider.GetAvailableMapsAsync()
            .Returns(new List<(string Name, BattleMapData MapData)>
            {
                ("Map1", mapData),
                ("Map2", mapData)
            });
        var map = (BattleMap)new BattleMapFactory().CreateEmpty(5, 5);
        _mapFactory.CreateFromData(Arg.Any<BattleMapData>()).Returns(map);
        _previewRenderer.GeneratePreview(
            Arg.Any<IBattleMap>(),
            Arg.Any<int>(),
            Arg.Any<CancellationToken>()).Returns(Task.FromResult<object?>(new object()));

        var sut = CreateSut();
        await sut.LoadAvailableMaps();

        var lastItem = sut.AvailableMaps.Last();
        lastItem.ShouldBeOfType<LoadMapPlaceholder>();
    }

    [Fact]
    public async Task LoadMapCommand_InsertsBeforePlaceholder()
    {
        const string mapJson = """
                               {
                                 "Biome": "makamek.biomes.grasslands",
                                 "HexData": [
                                 {
                                   "Coordinates": { "Q": 1, "R": 1 },
                                   "Terrains": [{"Type": 0 }],
                                   "Level": 0
                                 }
                                 ]
                               }
                               """;
        _fileService.OpenFile(Arg.Any<string>()).Returns(Task.FromResult<(string? Name, string? Content)>(("NewMap.json", mapJson)));
        _mapFactory.CreateFromData(Arg.Any<BattleMapData>()).Returns((BattleMap)new BattleMapFactory().CreateEmpty(2, 2));

        var mapData = CreateSingleMapData();
        _mapResourceProvider.GetAvailableMapsAsync()
            .Returns(new List<(string Name, BattleMapData MapData)>
            {
                ("ExistingMap", mapData)
            });
        var existingMap = (BattleMap)new BattleMapFactory().CreateEmpty(5, 5);
        _mapFactory.CreateFromData(Arg.Is<BattleMapData>(d => d == mapData)).Returns(existingMap);
        _previewRenderer.GeneratePreview(
            Arg.Any<IBattleMap>(),
            Arg.Any<int>(),
            Arg.Any<CancellationToken>()).Returns(Task.FromResult<object?>(new object()));

        var sut = CreateSut();
        await sut.LoadAvailableMaps();
        await sut.LoadMapCommand.ExecuteAsync();

        sut.AvailableMaps.OfType<MapPreviewItem>().Count().ShouldBe(2);
        sut.AvailableMaps.Last().ShouldBeOfType<LoadMapPlaceholder>();
        sut.AvailableMaps.OfType<MapPreviewItem>().Last().Name.ShouldBe("NewMap");
    }

    [Fact]
    public async Task LoadMapCommand_AddsMapNormally_WhenNoPlaceholderPresent()
    {
        const string mapJson = """
                               {
                                 "Biome": "makamek.biomes.grasslands",
                                 "HexData": [
                                 {
                                   "Coordinates": { "Q": 1, "R": 1 },
                                   "Terrains": [{"Type": 0 }],
                                   "Level": 0
                                 }
                                 ]
                               }
                               """;
        _fileService.OpenFile(Arg.Any<string>()).Returns(Task.FromResult<(string? Name, string? Content)>(("NewMap.json", mapJson)));
        _mapFactory.CreateFromData(Arg.Any<BattleMapData>()).Returns((BattleMap)new BattleMapFactory().CreateEmpty(2, 2));
        _previewRenderer.GeneratePreview(
            Arg.Any<IBattleMap>(),
            Arg.Any<int>(),
            Arg.Any<CancellationToken>()).Returns(Task.FromResult<object?>(new object()));

        var sut = CreateSut();

        sut.AvailableMaps.Clear();

        await sut.LoadMapCommand.ExecuteAsync();

        sut.AvailableMaps.OfType<MapPreviewItem>().Count().ShouldBe(1);
        sut.SelectedMap.ShouldNotBeNull();
        sut.SelectedMap!.Name.ShouldBe("NewMap");
    }

    [Fact]
    public async Task UpdateMap_CancelsPreviousOperation_WhenCalledMultipleTimes()
    {
        // Arrange
        var secondPreview = new object();
        var callCount = 0;
        var firstCallTcs = new TaskCompletionSource<object?>();

        _previewRenderer.GeneratePreview(
                Arg.Any<IBattleMap>(),
                Arg.Any<int>(),
                Arg.Any<CancellationToken>())
            .Returns(callInfo =>
            {
                var token = callInfo.ArgAt<CancellationToken>(2);
                if (Interlocked.Increment(ref callCount) != 1) return Task.FromResult<object?>(secondPreview);
                // Block the first call; resolve as canceled when the token fires
                token.Register(() => firstCallTcs.TrySetCanceled(token));
                return firstCallTcs.Task;

            });

        var sut = CreateSut();

        // Act - Trigger multiple rapid updates
        sut.MapWidth = 20; // First update
        await Task.Delay(10); // Small delay
        sut.MapHeight = 25; // Second update (should cancel first)

        // Wait for operations to complete
        var i = 0;
        while (sut.IsGenerating)
        {
            await Task.Delay(10);
            i++;
            if (i > 100) throw new TimeoutException("Operations timed out");
        }

        // Assert - Should complete successfully without throwing
        sut.IsGenerating.ShouldBeFalse();
        sut.PreviewImage.ShouldBe(secondPreview);
    }

    [Fact]
    public async Task Dispose_CancelsPendingOperations()
    {
        // Arrange
        var previewTask = new TaskCompletionSource<object?>();
        CancellationToken capturedToken = CancellationToken.None;
        _previewRenderer.GeneratePreview(
                Arg.Any<IBattleMap>(),
                Arg.Any<int>(),
                Arg.Any<CancellationToken>())
            .Returns(callInfo =>
            {
                capturedToken = callInfo.ArgAt<CancellationToken>(2);
                return previewTask.Task;
            });

        var sut = CreateSut();
        
        // The constructor's UpdateMap() calls GeneratePreviewAsync synchronously before awaiting;
        // capturedToken is set by the time the constructor returns.
        // If for any reason it isn't set yet, wait briefly.
        var i = 0;
        while (capturedToken == CancellationToken.None && i < 50)
        {
            await Task.Delay(10);
            i++;
        }

        // Act
        sut.Dispose();

        // Assert - the token passed to the renderer must be canceled
        capturedToken.IsCancellationRequested.ShouldBeTrue();
    }
    
    [Fact]
    public async Task HillCoverage_WhenGreaterThanZero_GeneratesMapWithHills()
    {
        // Arrange
        var mockImage = new object();
        _previewRenderer.GeneratePreview(
            Arg.Any<IBattleMap>(),
            Arg.Any<int>(),
            Arg.Any<CancellationToken>()).Returns(Task.FromResult<object?>(mockImage));

        var sut = CreateSut();

        // Wait for the initial generation to complete
        var i = 0;
        while (sut.IsGenerating)
        {
            await Task.Delay(10);
            i++;
            if (i > 10) throw new TimeoutException("Initial generation timed out");
        }

        // Act - set hill coverage > 0 to trigger hill generation
        sut.HillCoverage = 25;
        sut.MaxElevation = 3;

        // Wait for a generation to complete
        i = 0;
        while (sut.IsGenerating)
        {
            await Task.Delay(10);
            i++;
            if (i > 100) throw new TimeoutException("Hill generation timed out");
        }

        // Assert
        sut.SelectedTabIndex = 1; // Switch to the Generate tab
        sut.Map.ShouldNotBeNull();
        _mapFactory.Received().GenerateMap(sut.MapWidth, sut.MapHeight, Arg.Any<ITerrainGenerator>());
    }

    [Fact]
    public async Task ExportMapCommand_WhenMapIsAvailable_SavesFile()
    {
        // Arrange
        _sut.SelectedTabIndex = 1;

        // Act
        await _sut.ExportMapCommand.ExecuteAsync();

        // Assert
        await _fileService.Received(1).SaveJsonFile(
            Arg.Any<string>(),
            "map.json",
            Arg.Any<string>());
    }

    [Fact]
    public async Task ExportMapCommand_WhenMapIsNull_DoesNothing()
    {
        // Act
        await _sut.ExportMapCommand.ExecuteAsync();

        // Assert
        await _fileService.DidNotReceive().SaveJsonFile(
            Arg.Any<string>(),
            Arg.Any<string>(),
            Arg.Any<string>());
    }

    [Fact]
    public async Task ExportMapCommand_WhenSaveFileThrows_LogsError()
    {
        // Arrange
        _sut.SelectedTabIndex = 1;
        var exception = new InvalidOperationException("Save failed");
        _fileService.SaveJsonFile(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<string>())
            .Returns(Task.FromException(exception));

        // Act
        await _sut.ExportMapCommand.ExecuteAsync();

        // Assert
        _availableMapsLogger.Received(1).Log(
            LogLevel.Error,
            Arg.Any<EventId>(),
            Arg.Any<object>(),
            exception,
            Arg.Any<Func<object, Exception?, string>>());
    }

    [Fact]
    public async Task BiomeOverride_WhenEnabledOnGenerateTab_UsesSelectedBiomeForGeneratedMap()
    {
        // Arrange
        var terrainAssetService = Substitute.For<ITerrainAssetService>();
        terrainAssetService.GetLoadedBiomes().Returns(new[] { "makamek.biomes.grasslands", "makamek.biomes.desert" });
        terrainAssetService.GetBiomeManifest("makamek.biomes.grasslands")
            .Returns(new BiomeManifest { Id = "makamek.biomes.grasslands", Name = "Grasslands" });
        terrainAssetService.GetBiomeManifest("makamek.biomes.desert")
            .Returns(new BiomeManifest { Id = "makamek.biomes.desert", Name = "Desert" });

        var generatedMap = (BattleMap)new BattleMapFactory().CreateEmpty(15, 17, "makamek.biomes.grasslands");
        var overriddenMap = (BattleMap)new BattleMapFactory().CreateEmpty(15, 17, "makamek.biomes.desert");
        _mapFactory.GenerateMap(Arg.Any<int>(), Arg.Any<int>(), Arg.Any<ITerrainGenerator>())
            .Returns(generatedMap);
        _mapFactory.CreateWithBiome(generatedMap, "makamek.biomes.desert").Returns(overriddenMap);
        _previewRenderer.GeneratePreview(Arg.Any<IBattleMap>(), Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<object?>(new object()));

        var sut = new MapConfigViewModel(
            new MapGenerationService(_mapFactory, _previewRenderer, terrainAssetService),
            new AvailableMapsService(_mapResourceProvider, _mapFactory, _previewRenderer, _fileService, _dispatcherService, _availableMapsLogger),
            new MapSourceFilter(_localizationService),
            _dispatcherService,
            _logger,
            _localizationService,
            terrainAssetService);

        var i = 0;
        while (sut.IsGenerating)
        {
            await Task.Delay(10);
            i++;
            if (i > 100) throw new TimeoutException("Initial generation timed out");
        }

        sut.SelectedTabIndex = 1;
        sut.IsBiomeOverrideVisible.ShouldBeTrue();
        sut.GeneratedMapBiomeName.ShouldBe("Grasslands");

        // Act
        sut.IsBiomeOverrideEnabled = true;
        sut.SelectedBiome = sut.BiomeOptions.First(b => b.Id == "makamek.biomes.desert");

        await WaitUntilAsync(() => ReferenceEquals(sut.Map, overriddenMap));

        // Assert
        sut.Map.ShouldBe(overriddenMap);
        _mapFactory.Received(1).CreateWithBiome(generatedMap, "makamek.biomes.desert");
    }

    [Fact]
    public async Task BiomeOverride_WhenDisabled_RestoresOriginalGeneratedMap()
    {
        // Arrange
        var terrainAssetService = Substitute.For<ITerrainAssetService>();
        terrainAssetService.GetLoadedBiomes().Returns(new[] { "makamek.biomes.grasslands", "makamek.biomes.desert" });
        terrainAssetService.GetBiomeManifest("makamek.biomes.grasslands")
            .Returns(new BiomeManifest { Id = "makamek.biomes.grasslands", Name = "Grasslands" });
        terrainAssetService.GetBiomeManifest("makamek.biomes.desert")
            .Returns(new BiomeManifest { Id = "makamek.biomes.desert", Name = "Desert" });

        var generatedMap = (BattleMap)new BattleMapFactory().CreateEmpty(15, 17, "makamek.biomes.grasslands");
        var overriddenMap = (BattleMap)new BattleMapFactory().CreateEmpty(15, 17, "makamek.biomes.desert");
        _mapFactory.GenerateMap(Arg.Any<int>(), Arg.Any<int>(), Arg.Any<ITerrainGenerator>())
            .Returns(generatedMap);
        _mapFactory.CreateWithBiome(generatedMap, "makamek.biomes.desert").Returns(overriddenMap);
        _previewRenderer.GeneratePreview(Arg.Any<IBattleMap>(), Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<object?>(new object()));

        var sut = new MapConfigViewModel(
            new MapGenerationService(_mapFactory, _previewRenderer, terrainAssetService),
            new AvailableMapsService(_mapResourceProvider, _mapFactory, _previewRenderer, _fileService, _dispatcherService, _availableMapsLogger),
            new MapSourceFilter(_localizationService),
            _dispatcherService,
            _logger,
            _localizationService,
            terrainAssetService);

        var i = 0;
        while (sut.IsGenerating)
        {
            await Task.Delay(10);
            i++;
            if (i > 100) throw new TimeoutException("Initial generation timed out");
        }

        sut.SelectedTabIndex = 1;
        sut.IsBiomeOverrideEnabled = true;
        sut.SelectedBiome = sut.BiomeOptions.First(b => b.Id == "makamek.biomes.desert");
        await WaitUntilAsync(() => ReferenceEquals(sut.Map, overriddenMap));
        sut.Map.ShouldBe(overriddenMap);

        // Act
        sut.IsBiomeOverrideEnabled = false;

        // Assert
        sut.Map.ShouldBe(generatedMap);
    }

    [Fact]
    public async Task BiomeOverride_WhenEnabledWithNoSelectedMapOnSelectTab_DoesNotThrow()
    {
        // Arrange
        var terrainAssetService = Substitute.For<ITerrainAssetService>();
        terrainAssetService.GetLoadedBiomes().Returns(new[] { "makamek.biomes.grasslands" });
        terrainAssetService.GetBiomeManifest("makamek.biomes.grasslands")
            .Returns(new BiomeManifest { Id = "makamek.biomes.grasslands", Name = "Grasslands" });
        _previewRenderer.GeneratePreview(Arg.Any<IBattleMap>(), Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<object?>(new object()));

        var sut = new MapConfigViewModel(
            new MapGenerationService(_mapFactory, _previewRenderer, terrainAssetService),
            new AvailableMapsService(_mapResourceProvider, _mapFactory, _previewRenderer, _fileService, _dispatcherService, _availableMapsLogger),
            new MapSourceFilter(_localizationService),
            _dispatcherService,
            _logger,
            _localizationService,
            terrainAssetService);

        var i = 0;
        while (sut.IsGenerating)
        {
            await Task.Delay(10);
            i++;
            if (i > 100) throw new TimeoutException("Initial generation timed out");
        }

        sut.SelectedTabIndex.ShouldBe(0);
        sut.SelectedMap.ShouldBeNull();

        // Act
        sut.IsBiomeOverrideEnabled = true;

        // Assert
        sut.Map.ShouldBeNull();
        sut.IsGenerating.ShouldBeFalse();
    }

    [Fact]
    public async Task SelectedMapBiomeOverride_WhenEnabled_RendersOverridePreviewAndRestoresOnDisable()
    {
        // Arrange
        var terrainAssetService = Substitute.For<ITerrainAssetService>();
        terrainAssetService.GetLoadedBiomes().Returns(new[] { "makamek.biomes.grasslands", "makamek.biomes.desert" });
        terrainAssetService.GetBiomeManifest("makamek.biomes.grasslands")
            .Returns(new BiomeManifest { Id = "makamek.biomes.grasslands", Name = "Grasslands" });
        terrainAssetService.GetBiomeManifest("makamek.biomes.desert")
            .Returns(new BiomeManifest { Id = "makamek.biomes.desert", Name = "Desert" });

        var mapData = CreateSingleMapData();
        _mapResourceProvider.GetAvailableMapsAsync()
            .Returns(new List<(string Name, BattleMapData MapData)> { ("Map1", mapData) });
        var selectedOriginal = (BattleMap)new BattleMapFactory().CreateEmpty(5, 5, "makamek.biomes.grasslands");
        var overridden = (BattleMap)new BattleMapFactory().CreateEmpty(5, 5, "makamek.biomes.desert");
        _mapFactory.CreateFromData(Arg.Any<BattleMapData>()).Returns(selectedOriginal);
        _mapFactory.CreateWithBiome(selectedOriginal, "makamek.biomes.desert").Returns(overridden);

        var originalPreview = Substitute.For<IDisposable>();
        var overridePreview = Substitute.For<IDisposable>();
        _previewRenderer.GeneratePreview(Arg.Any<IBattleMap>(), Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<object?>(new object()));
        _previewRenderer.GeneratePreview(selectedOriginal, Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<object?>(originalPreview));
        _previewRenderer.GeneratePreview(overridden, Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<object?>(overridePreview));

        var sut = new MapConfigViewModel(
            new MapGenerationService(_mapFactory, _previewRenderer, terrainAssetService),
            new AvailableMapsService(_mapResourceProvider, _mapFactory, _previewRenderer, _fileService, _dispatcherService, _availableMapsLogger),
            new MapSourceFilter(_localizationService),
            _dispatcherService,
            _logger,
            _localizationService,
            terrainAssetService);

        await sut.LoadAvailableMaps();
        var selected = sut.SelectedMap!;
        selected.PreviewImage.ShouldBe(originalPreview);

        // Act - enable override
        sut.IsBiomeOverrideEnabled = true;
        sut.SelectedBiome = sut.BiomeOptions.First(b => b.Id == "makamek.biomes.desert");
        var timeout = 0;
        while (!ReferenceEquals(selected.PreviewImage, overridePreview) && timeout < 100)
        {
            await Task.Delay(10);
            timeout++;
        }

        // Assert override applied
        selected.PreviewImage.ShouldBe(overridePreview);
        sut.Map.ShouldBe(overridden);

        // Act - disable override restores original preview
        sut.IsBiomeOverrideEnabled = false;
        await WaitUntilAsync(() => ReferenceEquals(selected.PreviewImage, originalPreview));

        selected.PreviewImage.ShouldBe(originalPreview);
        sut.Map.ShouldBe(selectedOriginal);
        overridePreview.Received().Dispose();
    }

    [Fact]
    public async Task SelectedMapBiomeOverride_WhenPreviewRenderFails_LogsError()
    {
        // Arrange
        var terrainAssetService = Substitute.For<ITerrainAssetService>();
        terrainAssetService.GetLoadedBiomes().Returns(new[] { "makamek.biomes.grasslands", "makamek.biomes.desert" });
        terrainAssetService.GetBiomeManifest("makamek.biomes.grasslands")
            .Returns(new BiomeManifest { Id = "makamek.biomes.grasslands", Name = "Grasslands" });
        terrainAssetService.GetBiomeManifest("makamek.biomes.desert")
            .Returns(new BiomeManifest { Id = "makamek.biomes.desert", Name = "Desert" });

        var mapData = CreateSingleMapData();
        _mapResourceProvider.GetAvailableMapsAsync()
            .Returns(new List<(string Name, BattleMapData MapData)> { ("Map1", mapData) });
        var selectedOriginal = (BattleMap)new BattleMapFactory().CreateEmpty(5, 5, "makamek.biomes.grasslands");
        var overridden = (BattleMap)new BattleMapFactory().CreateEmpty(5, 5, "makamek.biomes.desert");
        _mapFactory.CreateFromData(Arg.Any<BattleMapData>()).Returns(selectedOriginal);
        _mapFactory.CreateWithBiome(selectedOriginal, "makamek.biomes.desert").Returns(overridden);

        var originalPreview = new object();
        _previewRenderer.GeneratePreview(Arg.Any<IBattleMap>(), Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<object?>(new object()));
        _previewRenderer.GeneratePreview(selectedOriginal, Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<object?>(originalPreview));
        var previewException = new InvalidOperationException("preview failed");
        _previewRenderer.GeneratePreview(overridden, Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromException<object?>(previewException));

        var sut = new MapConfigViewModel(
            new MapGenerationService(_mapFactory, _previewRenderer, terrainAssetService),
            new AvailableMapsService(_mapResourceProvider, _mapFactory, _previewRenderer, _fileService, _dispatcherService, _availableMapsLogger),
            new MapSourceFilter(_localizationService),
            _dispatcherService,
            _logger,
            _localizationService,
            terrainAssetService);

        await sut.LoadAvailableMaps();
        _logger.ClearReceivedCalls();

        // Act
        sut.IsBiomeOverrideEnabled = true;
        sut.SelectedBiome = sut.BiomeOptions.First(b => b.Id == "makamek.biomes.desert");
        await WaitUntilAsync(HasErrorLog);

        // Assert
        sut.SelectedMap!.PreviewImage.ShouldBe(originalPreview);
        _logger.Received().Log(
            LogLevel.Error,
            Arg.Any<EventId>(),
            Arg.Any<object>(),
            previewException,
            Arg.Any<Func<object, Exception?, string>>());
    }

    [Fact]
    public async Task SelectedMapBiomeOverride_WhenPreviewRenderCanceled_DisposesPreviewAndKeepsOriginal()
    {
        // Arrange
        var terrainAssetService = Substitute.For<ITerrainAssetService>();
        terrainAssetService.GetLoadedBiomes().Returns(new[] { "makamek.biomes.grasslands", "makamek.biomes.desert" });
        terrainAssetService.GetBiomeManifest("makamek.biomes.grasslands")
            .Returns(new BiomeManifest { Id = "makamek.biomes.grasslands", Name = "Grasslands" });
        terrainAssetService.GetBiomeManifest("makamek.biomes.desert")
            .Returns(new BiomeManifest { Id = "makamek.biomes.desert", Name = "Desert" });

        var mapData = CreateSingleMapData();
        _mapResourceProvider.GetAvailableMapsAsync()
            .Returns(new List<(string Name, BattleMapData MapData)> { ("Map1", mapData) });
        var selectedOriginal = (BattleMap)new BattleMapFactory().CreateEmpty(5, 5, "makamek.biomes.grasslands");
        var overridden = (BattleMap)new BattleMapFactory().CreateEmpty(5, 5, "makamek.biomes.desert");
        _mapFactory.CreateFromData(Arg.Any<BattleMapData>()).Returns(selectedOriginal);
        _mapFactory.CreateWithBiome(selectedOriginal, "makamek.biomes.desert").Returns(overridden);

        var originalPreview = new object();
        var renderStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _previewRenderer.GeneratePreview(Arg.Any<IBattleMap>(), Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<object?>(new object()));
        _previewRenderer.GeneratePreview(selectedOriginal, Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<object?>(originalPreview));
        _previewRenderer.GeneratePreview(overridden, Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns(_ =>
            {
                renderStarted.TrySetResult();
                return Task.FromCanceled<object?>(new CancellationToken(true));
            });

        var sut = new MapConfigViewModel(
            new MapGenerationService(_mapFactory, _previewRenderer, terrainAssetService),
            new AvailableMapsService(_mapResourceProvider, _mapFactory, _previewRenderer, _fileService, _dispatcherService, _availableMapsLogger),
            new MapSourceFilter(_localizationService),
            _dispatcherService,
            _logger,
            _localizationService,
            terrainAssetService);

        await sut.LoadAvailableMaps();

        // Act
        sut.IsBiomeOverrideEnabled = true;
        sut.SelectedBiome = sut.BiomeOptions.First(b => b.Id == "makamek.biomes.desert");
        await WaitUntilAsync(() => renderStarted.Task.IsCompleted);
        await sut.LastSelectedPreviewTask;

        // Assert - canceled preview should not replace original
        sut.SelectedMap!.PreviewImage.ShouldBe(originalPreview);
    }

    [Fact]
    public async Task GeneratedPreview_WhenOverrideRenderFails_LogsErrorFromBackgroundRequest()
    {
        // Arrange
        var terrainAssetService = Substitute.For<ITerrainAssetService>();
        terrainAssetService.GetLoadedBiomes().Returns(new[] { "makamek.biomes.grasslands", "makamek.biomes.desert" });
        terrainAssetService.GetBiomeManifest("makamek.biomes.grasslands")
            .Returns(new BiomeManifest { Id = "makamek.biomes.grasslands", Name = "Grasslands" });
        terrainAssetService.GetBiomeManifest("makamek.biomes.desert")
            .Returns(new BiomeManifest { Id = "makamek.biomes.desert", Name = "Desert" });

        var generatedMap = (BattleMap)new BattleMapFactory().CreateEmpty(15, 17, "makamek.biomes.grasslands");
        var overriddenMap = (BattleMap)new BattleMapFactory().CreateEmpty(15, 17, "makamek.biomes.desert");
        _mapFactory.GenerateMap(Arg.Any<int>(), Arg.Any<int>(), Arg.Any<ITerrainGenerator>())
            .Returns(generatedMap);
        _mapFactory.CreateWithBiome(generatedMap, "makamek.biomes.desert").Returns(overriddenMap);

        _previewRenderer.GeneratePreview(generatedMap, Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<object?>(new object()));
        var previewException = new InvalidOperationException("background preview failed");
        _previewRenderer.GeneratePreview(overriddenMap, Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromException<object?>(previewException));

        var sut = new MapConfigViewModel(
            new MapGenerationService(_mapFactory, _previewRenderer, terrainAssetService),
            new AvailableMapsService(_mapResourceProvider, _mapFactory, _previewRenderer, _fileService, _dispatcherService, _availableMapsLogger),
            new MapSourceFilter(_localizationService),
            _dispatcherService,
            _logger,
            _localizationService,
            terrainAssetService);

        await WaitUntilAsync(() => !sut.IsGenerating);

        sut.SelectedTabIndex = 1;
        _logger.ClearReceivedCalls();

        // Act
        sut.IsBiomeOverrideEnabled = true;
        sut.SelectedBiome = sut.BiomeOptions.First(b => b.Id == "makamek.biomes.desert");
        await WaitUntilAsync(HasErrorLog);

        // Assert
        _logger.Received().Log(
            LogLevel.Error,
            Arg.Any<EventId>(),
            Arg.Any<object>(),
            previewException,
            Arg.Any<Func<object, Exception?, string>>());
    }

    [Fact]
    public async Task GeneratedPreview_WhenOverrideRenderCanceled_DoesNotLogError()
    {
        // Arrange
        var terrainAssetService = Substitute.For<ITerrainAssetService>();
        terrainAssetService.GetLoadedBiomes().Returns(new[] { "makamek.biomes.grasslands", "makamek.biomes.desert" });
        terrainAssetService.GetBiomeManifest("makamek.biomes.grasslands")
            .Returns(new BiomeManifest { Id = "makamek.biomes.grasslands", Name = "Grasslands" });
        terrainAssetService.GetBiomeManifest("makamek.biomes.desert")
            .Returns(new BiomeManifest { Id = "makamek.biomes.desert", Name = "Desert" });

        var generatedMap = (BattleMap)new BattleMapFactory().CreateEmpty(15, 17, "makamek.biomes.grasslands");
        var overriddenMap = (BattleMap)new BattleMapFactory().CreateEmpty(15, 17, "makamek.biomes.desert");
        _mapFactory.GenerateMap(Arg.Any<int>(), Arg.Any<int>(), Arg.Any<ITerrainGenerator>())
            .Returns(generatedMap);
        _mapFactory.CreateWithBiome(generatedMap, "makamek.biomes.desert").Returns(overriddenMap);

        var renderStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _previewRenderer.GeneratePreview(generatedMap, Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<object?>(new object()));
        _previewRenderer.GeneratePreview(overriddenMap, Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns(_ =>
            {
                renderStarted.TrySetResult();
                return Task.FromCanceled<object?>(new CancellationToken(true));
            });

        var sut = new MapConfigViewModel(
            new MapGenerationService(_mapFactory, _previewRenderer, terrainAssetService),
            new AvailableMapsService(_mapResourceProvider, _mapFactory, _previewRenderer, _fileService, _dispatcherService, _availableMapsLogger),
            new MapSourceFilter(_localizationService),
            _dispatcherService,
            _logger,
            _localizationService,
            terrainAssetService);

        await WaitUntilAsync(() => !sut.IsGenerating);

        sut.SelectedTabIndex = 1;
        _logger.ClearReceivedCalls();

        // Act
        sut.IsBiomeOverrideEnabled = true;
        sut.SelectedBiome = sut.BiomeOptions.First(b => b.Id == "makamek.biomes.desert");
        await WaitUntilAsync(() => renderStarted.Task.IsCompleted);
        await sut.LastGeneratedPreviewTask;

        // Assert - cancellation is expected and should not crash the view model
        sut.PreviewImage.ShouldNotBeNull();
        _logger.DidNotReceive().Log(
            LogLevel.Error,
            Arg.Any<EventId>(),
            Arg.Any<object>(),
            Arg.Any<Exception>(),
            Arg.Any<Func<object, Exception?, string>>());
    }

    [Fact]
    public async Task GeneratedPreview_WhenOverrideRenderFails_LogsError()
    {
        // Arrange
        var terrainAssetService = Substitute.For<ITerrainAssetService>();
        terrainAssetService.GetLoadedBiomes().Returns(new[] { "makamek.biomes.grasslands", "makamek.biomes.desert" });
        terrainAssetService.GetBiomeManifest("makamek.biomes.grasslands")
            .Returns(new BiomeManifest { Id = "makamek.biomes.grasslands", Name = "Grasslands" });
        terrainAssetService.GetBiomeManifest("makamek.biomes.desert")
            .Returns(new BiomeManifest { Id = "makamek.biomes.desert", Name = "Desert" });

        var generatedMap = (BattleMap)new BattleMapFactory().CreateEmpty(15, 17, "makamek.biomes.grasslands");
        var overriddenMap = (BattleMap)new BattleMapFactory().CreateEmpty(15, 17, "makamek.biomes.desert");
        _mapFactory.GenerateMap(Arg.Any<int>(), Arg.Any<int>(), Arg.Any<ITerrainGenerator>())
            .Returns(generatedMap);
        _mapFactory.CreateWithBiome(generatedMap, "makamek.biomes.desert").Returns(overriddenMap);

        _previewRenderer.GeneratePreview(generatedMap, Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<object?>(new object()));
        var previewException = new InvalidOperationException("override preview failed");
        _previewRenderer.GeneratePreview(overriddenMap, Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromException<object?>(previewException));

        var sut = new MapConfigViewModel(
            new MapGenerationService(_mapFactory, _previewRenderer, terrainAssetService),
            new AvailableMapsService(_mapResourceProvider, _mapFactory, _previewRenderer, _fileService, _dispatcherService, _availableMapsLogger),
            new MapSourceFilter(_localizationService),
            _dispatcherService,
            _logger,
            _localizationService,
            terrainAssetService);

        await WaitUntilAsync(() => !sut.IsGenerating);

        sut.SelectedTabIndex = 1;
        _logger.ClearReceivedCalls();

        // Act
        sut.IsBiomeOverrideEnabled = true;
        sut.SelectedBiome = sut.BiomeOptions.First(b => b.Id == "makamek.biomes.desert");
        await WaitUntilAsync(HasErrorLog);

        // Assert
        _logger.Received().Log(
            LogLevel.Error,
            Arg.Any<EventId>(),
            Arg.Any<object>(),
            previewException,
            Arg.Any<Func<object, Exception?, string>>());
    }

    [Fact]
    public async Task GeneratedPreview_WhenOverrideRequestBecomesStale_DisposesStalePreview()
    {
        // Arrange
        var terrainAssetService = Substitute.For<ITerrainAssetService>();
        terrainAssetService.GetLoadedBiomes().Returns(new[] { "makamek.biomes.grasslands", "makamek.biomes.desert" });
        terrainAssetService.GetBiomeManifest("makamek.biomes.grasslands")
            .Returns(new BiomeManifest { Id = "makamek.biomes.grasslands", Name = "Grasslands" });
        terrainAssetService.GetBiomeManifest("makamek.biomes.desert")
            .Returns(new BiomeManifest { Id = "makamek.biomes.desert", Name = "Desert" });

        var generatedMap = (BattleMap)new BattleMapFactory().CreateEmpty(15, 17, "makamek.biomes.grasslands");
        var overriddenMap = (BattleMap)new BattleMapFactory().CreateEmpty(15, 17, "makamek.biomes.desert");
        _mapFactory.GenerateMap(Arg.Any<int>(), Arg.Any<int>(), Arg.Any<ITerrainGenerator>())
            .Returns(generatedMap);
        _mapFactory.CreateWithBiome(generatedMap, "makamek.biomes.desert").Returns(overriddenMap);

        var initialPreview = new object();
        var stalePreview = Substitute.For<IDisposable>();
        var freshPreview = new object();
        var staleTcs = new TaskCompletionSource<object?>();
        var staleRenderStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var overriddenCallCount = 0;
        _previewRenderer.GeneratePreview(generatedMap, Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<object?>(initialPreview));
        _previewRenderer.GeneratePreview(overriddenMap, Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns(_ =>
            {
                overriddenCallCount++;
                if (overriddenCallCount == 1)
                {
                    staleRenderStarted.TrySetResult();
                    return staleTcs.Task;
                }
                return Task.FromResult<object?>(freshPreview);
            });

        var sut = new MapConfigViewModel(
            new MapGenerationService(_mapFactory, _previewRenderer, terrainAssetService),
            new AvailableMapsService(_mapResourceProvider, _mapFactory, _previewRenderer, _fileService, _dispatcherService, _availableMapsLogger),
            new MapSourceFilter(_localizationService),
            _dispatcherService,
            _logger,
            _localizationService,
            terrainAssetService);

        var i = 0;
        while (sut.IsGenerating)
        {
            await Task.Delay(10);
            i++;
            if (i > 100) throw new TimeoutException("Initial generation timed out");
        }

        sut.SelectedTabIndex = 1;
        sut.IsBiomeOverrideEnabled = true;
        sut.SelectedBiome = sut.BiomeOptions.First(b => b.Id == "makamek.biomes.desert");

        await WaitUntilAsync(() => staleRenderStarted.Task.IsCompleted);
        overriddenCallCount.ShouldBe(1);

        // Trigger a newer request so the pending one becomes stale
        sut.IsBiomeOverrideEnabled = false;
        sut.IsBiomeOverrideEnabled = true;
        sut.SelectedBiome = sut.BiomeOptions.First(b => b.Id == "makamek.biomes.desert");
        await WaitUntilAsync(() => ReferenceEquals(sut.PreviewImage, freshPreview));

        staleTcs.TrySetResult(stalePreview);
        await WaitUntilAsync(() => WasDisposed(stalePreview));

        // Assert
        stalePreview.Received(1).Dispose();
        sut.PreviewImage.ShouldBe(freshPreview);
    }

    [Fact]
    public async Task SelectedMapBiomeOverride_WhenRequestBecomesStale_DisposesStalePreview()
    {
        // Arrange
        var terrainAssetService = Substitute.For<ITerrainAssetService>();
        terrainAssetService.GetLoadedBiomes().Returns(new[] { "makamek.biomes.grasslands", "makamek.biomes.desert" });
        terrainAssetService.GetBiomeManifest("makamek.biomes.grasslands")
            .Returns(new BiomeManifest { Id = "makamek.biomes.grasslands", Name = "Grasslands" });
        terrainAssetService.GetBiomeManifest("makamek.biomes.desert")
            .Returns(new BiomeManifest { Id = "makamek.biomes.desert", Name = "Desert" });

        var mapData = CreateSingleMapData();
        _mapResourceProvider.GetAvailableMapsAsync()
            .Returns(new List<(string Name, BattleMapData MapData)> { ("Map1", mapData) });
        var selectedOriginal = (BattleMap)new BattleMapFactory().CreateEmpty(5, 5, "makamek.biomes.grasslands");
        var overridden = (BattleMap)new BattleMapFactory().CreateEmpty(5, 5, "makamek.biomes.desert");
        _mapFactory.CreateFromData(Arg.Any<BattleMapData>()).Returns(selectedOriginal);
        _mapFactory.CreateWithBiome(selectedOriginal, "makamek.biomes.desert").Returns(overridden);

        var originalPreview = new object();
        var stalePreview = Substitute.For<IDisposable>();
        var staleTcs = new TaskCompletionSource<object?>();
        var staleRenderStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _previewRenderer.GeneratePreview(Arg.Any<IBattleMap>(), Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<object?>(new object()));
        _previewRenderer.GeneratePreview(selectedOriginal, Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<object?>(originalPreview));
        _previewRenderer.GeneratePreview(overridden, Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns(_ =>
            {
                staleRenderStarted.TrySetResult();
                return staleTcs.Task;
            });

        var sut = new MapConfigViewModel(
            new MapGenerationService(_mapFactory, _previewRenderer, terrainAssetService),
            new AvailableMapsService(_mapResourceProvider, _mapFactory, _previewRenderer, _fileService, _dispatcherService, _availableMapsLogger),
            new MapSourceFilter(_localizationService),
            _dispatcherService,
            _logger,
            _localizationService,
            terrainAssetService);

        await sut.LoadAvailableMaps();
        var selected = sut.SelectedMap!;

        sut.IsBiomeOverrideEnabled = true;
        sut.SelectedBiome = sut.BiomeOptions.First(b => b.Id == "makamek.biomes.desert");
        await WaitUntilAsync(() => staleRenderStarted.Task.IsCompleted);

        // Act - cancel/stale by disabling override before preview completes
        sut.IsBiomeOverrideEnabled = false;
        staleTcs.TrySetResult(stalePreview);
        await WaitUntilAsync(() => WasDisposed(stalePreview));

        // Assert
        stalePreview.Received(1).Dispose();
        selected.PreviewImage.ShouldBe(originalPreview);
    }

    [Fact]
    public async Task SelectMap_WhenItemAlreadySelected_KeepsOverridePreview()
    {
        // Arrange
        var terrainAssetService = Substitute.For<ITerrainAssetService>();
        terrainAssetService.GetLoadedBiomes().Returns(["makamek.biomes.grasslands", "makamek.biomes.desert"]);
        terrainAssetService.GetBiomeManifest("makamek.biomes.grasslands")
            .Returns(new BiomeManifest { Id = "makamek.biomes.grasslands", Name = "Grasslands" });
        terrainAssetService.GetBiomeManifest("makamek.biomes.desert")
            .Returns(new BiomeManifest { Id = "makamek.biomes.desert", Name = "Desert" });

        var mapData = CreateSingleMapData();
        _mapResourceProvider.GetAvailableMapsAsync()
            .Returns(new List<(string Name, BattleMapData MapData)> { ("Map1", mapData) });
        var selectedOriginal = (BattleMap)new BattleMapFactory().CreateEmpty(5, 5, "makamek.biomes.grasslands");
        var overridden = (BattleMap)new BattleMapFactory().CreateEmpty(5, 5, "makamek.biomes.desert");
        _mapFactory.CreateFromData(Arg.Any<BattleMapData>()).Returns(selectedOriginal);
        _mapFactory.CreateWithBiome(selectedOriginal, "makamek.biomes.desert").Returns(overridden);

        var originalPreview = new object();
        var overridePreview = Substitute.For<IDisposable>();
        _previewRenderer.GeneratePreview(Arg.Any<IBattleMap>(), Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<object?>(new object()));
        _previewRenderer.GeneratePreview(selectedOriginal, Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<object?>(originalPreview));
        _previewRenderer.GeneratePreview(overridden, Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<object?>(overridePreview));

        var sut = new MapConfigViewModel(
            new MapGenerationService(_mapFactory, _previewRenderer, terrainAssetService),
            new AvailableMapsService(_mapResourceProvider, _mapFactory, _previewRenderer, _fileService, _dispatcherService, _availableMapsLogger),
            new MapSourceFilter(_localizationService),
            _dispatcherService,
            _logger,
            _localizationService,
            terrainAssetService);

        await sut.LoadAvailableMaps();
        var selected = sut.SelectedMap!;
        sut.IsBiomeOverrideEnabled = true;
        sut.SelectedBiome = sut.BiomeOptions.First(option => option.Id == "makamek.biomes.desert");
        await WaitUntilAsync(() => ReferenceEquals(selected.PreviewImage, overridePreview));
        var effectiveMap = sut.Map;

        // Act
        sut.SelectMap(selected);

        // Assert
        sut.IsBiomeOverrideEnabled.ShouldBeTrue();
        sut.Map.ShouldBeSameAs(effectiveMap);
        selected.PreviewImage.ShouldBe(overridePreview);
        overridePreview.DidNotReceive().Dispose();
    }

    [Fact]
    public async Task SelectedMapBiomeOverride_WhenOriginalPreviewCompletesLater_KeepsOverrideAndRestoresOriginal()
    {
        // Arrange
        var terrainAssetService = Substitute.For<ITerrainAssetService>();
        terrainAssetService.GetLoadedBiomes().Returns(["makamek.biomes.grasslands", "makamek.biomes.desert"]);
        terrainAssetService.GetBiomeManifest("makamek.biomes.grasslands")
            .Returns(new BiomeManifest { Id = "makamek.biomes.grasslands", Name = "Grasslands" });
        terrainAssetService.GetBiomeManifest("makamek.biomes.desert")
            .Returns(new BiomeManifest { Id = "makamek.biomes.desert", Name = "Desert" });

        var mapData = CreateSingleMapData();
        _mapResourceProvider.GetAvailableMapsAsync()
            .Returns(new List<(string Name, BattleMapData MapData)> { ("Map1", mapData) });
        var selectedOriginal = (BattleMap)new BattleMapFactory().CreateEmpty(5, 5, "makamek.biomes.grasslands");
        var overridden = (BattleMap)new BattleMapFactory().CreateEmpty(5, 5, "makamek.biomes.desert");
        _mapFactory.CreateFromData(Arg.Any<BattleMapData>()).Returns(selectedOriginal);
        _mapFactory.CreateWithBiome(selectedOriginal, "makamek.biomes.desert").Returns(overridden);

        var originalPreview = new object();
        var overridePreview = Substitute.For<IDisposable>();
        var initialPreviewTcs = new TaskCompletionSource<object?>(TaskCreationOptions.RunContinuationsAsynchronously);
        var overriddenRenderCalls = 0;
        _previewRenderer.GeneratePreview(Arg.Any<IBattleMap>(), Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<object?>(new object()));
        _previewRenderer.GeneratePreview(selectedOriginal, Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns(initialPreviewTcs.Task);
        _previewRenderer.GeneratePreview(overridden, Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns(_ =>
            {
                Interlocked.Increment(ref overriddenRenderCalls);
                return Task.FromResult<object?>(overridePreview);
            });

        var sut = new MapConfigViewModel(
            new MapGenerationService(_mapFactory, _previewRenderer, terrainAssetService),
            new AvailableMapsService(_mapResourceProvider, _mapFactory, _previewRenderer, _fileService, _dispatcherService, _availableMapsLogger),
            new MapSourceFilter(_localizationService),
            _dispatcherService,
            _logger,
            _localizationService,
            terrainAssetService);

        await WaitUntilAsync(() => sut.AvailableMaps.OfType<MapPreviewItem>().Any());
        await WaitUntilAsync(() => sut.BiomeOptions.Any());
        var item = sut.AvailableMaps.OfType<MapPreviewItem>().Single();

        // Act - select and override the row before its original preview finishes
        sut.SelectMap(item);
        sut.IsBiomeOverrideEnabled = true;
        sut.SelectedBiome = sut.BiomeOptions.First(option => option.Id == "makamek.biomes.desert");

        overriddenRenderCalls.ShouldBe(0);

        initialPreviewTcs.TrySetResult(originalPreview);
        await WaitUntilAsync(() => !sut.IsLoadingMaps);
        await WaitUntilAsync(() => ReferenceEquals(item.PreviewImage, overridePreview));

        // Assert - the late original preview is captured and restored without being replaced
        overridePreview.DidNotReceive().Dispose();

        sut.IsBiomeOverrideEnabled = false;
        await WaitUntilAsync(() => ReferenceEquals(item.PreviewImage, originalPreview));
        overridePreview.Received(1).Dispose();
    }

    [Fact]
    public async Task SwitchingToSelectTabWithoutSelectedMap_ClearsMapAndDoesNotRenderPreview()
    {
        // Arrange
        var renderCalls = 0;
        _mapResourceProvider.GetAvailableMapsAsync()
            .Returns(new List<(string Name, BattleMapData MapData)>());
        _previewRenderer.GeneratePreview(Arg.Any<IBattleMap>(), Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns(_ =>
            {
                Interlocked.Increment(ref renderCalls);
                return Task.FromResult<object?>(new object());
            });

        var sut = CreateSut();
        await WaitUntilAsync(() => !sut.IsGenerating);
        var callsBeforeTabEntry = Volatile.Read(ref renderCalls);
        sut.SelectedTabIndex = 1;
        await WaitUntilAsync(() => Volatile.Read(ref renderCalls) > callsBeforeTabEntry);
        await sut.LastGeneratedPreviewTask;
        sut.Map.ShouldNotBeNull();
        sut.SelectedMap.ShouldBeNull();
        _previewRenderer.ClearReceivedCalls();

        // Act - return to the Select tab when no pre-existing map is selected
        sut.SelectedTabIndex = 0;

        // Assert - the generated map is no longer exposed and no preview is requested
        sut.Map.ShouldBeNull();
        await _previewRenderer.DidNotReceive().GeneratePreview(
            Arg.Any<IBattleMap>(), Arg.Any<int>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task GeneratedPreview_WhenBackgroundRenderIsCanceled_KeepsPreviewAndDoesNotLogError()
    {
        // Arrange
        var terrainAssetService = Substitute.For<ITerrainAssetService>();
        terrainAssetService.GetLoadedBiomes().Returns(["makamek.biomes.grasslands", "makamek.biomes.desert"]);
        terrainAssetService.GetBiomeManifest("makamek.biomes.grasslands")
            .Returns(new BiomeManifest { Id = "makamek.biomes.grasslands", Name = "Grasslands" });
        terrainAssetService.GetBiomeManifest("makamek.biomes.desert")
            .Returns(new BiomeManifest { Id = "makamek.biomes.desert", Name = "Desert" });

        var generatedMap = (BattleMap)new BattleMapFactory().CreateEmpty(15, 17, "makamek.biomes.grasslands");
        var overriddenMap = (BattleMap)new BattleMapFactory().CreateEmpty(15, 17, "makamek.biomes.desert");
        _mapFactory.GenerateMap(Arg.Any<int>(), Arg.Any<int>(), Arg.Any<ITerrainGenerator>())
            .Returns(generatedMap);
        _mapFactory.CreateWithBiome(generatedMap, "makamek.biomes.desert").Returns(overriddenMap);

        var initialPreview = new object();
        var renderRequested = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _previewRenderer.GeneratePreview(generatedMap, Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<object?>(initialPreview));
        _previewRenderer.GeneratePreview(overriddenMap, Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns(_ =>
            {
                renderRequested.TrySetResult();
                return Task.FromException<object?>(new OperationCanceledException("render canceled"));
            });

        var sut = new MapConfigViewModel(
            new MapGenerationService(_mapFactory, _previewRenderer, terrainAssetService),
            new AvailableMapsService(_mapResourceProvider, _mapFactory, _previewRenderer, _fileService, _dispatcherService, _availableMapsLogger),
            new MapSourceFilter(_localizationService),
            _dispatcherService,
            _logger,
            _localizationService,
            terrainAssetService);

        await WaitUntilAsync(() => !sut.IsGenerating);
        sut.SelectedTabIndex = 1;
        sut.PreviewImage.ShouldBeSameAs(initialPreview);
        _logger.ClearReceivedCalls();

        // Act - a biome override requests a generated preview whose render is canceled
        sut.IsBiomeOverrideEnabled = true;
        sut.SelectedBiome = sut.BiomeOptions.First(option => option.Id == "makamek.biomes.desert");
        await WaitUntilAsync(() => renderRequested.Task.IsCompleted);
        await sut.LastGeneratedPreviewTask;

        // Assert - cancellation is expected: the current preview survives and no error is logged
        sut.PreviewImage.ShouldBeSameAs(initialPreview);
        _logger.DidNotReceive().Log(
            LogLevel.Error,
            Arg.Any<EventId>(),
            Arg.Any<object>(),
            Arg.Any<Exception>(),
            Arg.Any<Func<object, Exception?, string>>());
    }

    [Fact]
    public async Task SelectedMapBiomeOverride_WhenRenderIsCanceled_KeepsOriginalPreviewAndDoesNotLogError()
    {
        // Arrange
        var terrainAssetService = Substitute.For<ITerrainAssetService>();
        terrainAssetService.GetLoadedBiomes().Returns(["makamek.biomes.grasslands", "makamek.biomes.desert"]);
        terrainAssetService.GetBiomeManifest("makamek.biomes.grasslands")
            .Returns(new BiomeManifest { Id = "makamek.biomes.grasslands", Name = "Grasslands" });
        terrainAssetService.GetBiomeManifest("makamek.biomes.desert")
            .Returns(new BiomeManifest { Id = "makamek.biomes.desert", Name = "Desert" });

        var mapData = CreateSingleMapData();
        _mapResourceProvider.GetAvailableMapsAsync()
            .Returns(new List<(string Name, BattleMapData MapData)> { ("Map1", mapData) });
        var selectedOriginal = (BattleMap)new BattleMapFactory().CreateEmpty(5, 5, "makamek.biomes.grasslands");
        var overridden = (BattleMap)new BattleMapFactory().CreateEmpty(5, 5, "makamek.biomes.desert");
        _mapFactory.CreateFromData(Arg.Any<BattleMapData>()).Returns(selectedOriginal);
        _mapFactory.CreateWithBiome(selectedOriginal, "makamek.biomes.desert").Returns(overridden);

        var originalPreview = new object();
        var renderRequested = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _previewRenderer.GeneratePreview(Arg.Any<IBattleMap>(), Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<object?>(new object()));
        _previewRenderer.GeneratePreview(selectedOriginal, Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<object?>(originalPreview));
        _previewRenderer.GeneratePreview(overridden, Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns(_ =>
            {
                renderRequested.TrySetResult();
                return Task.FromException<object?>(new OperationCanceledException("render canceled"));
            });

        var sut = new MapConfigViewModel(
            new MapGenerationService(_mapFactory, _previewRenderer, terrainAssetService),
            new AvailableMapsService(_mapResourceProvider, _mapFactory, _previewRenderer, _fileService, _dispatcherService, _availableMapsLogger),
            new MapSourceFilter(_localizationService),
            _dispatcherService,
            _logger,
            _localizationService,
            terrainAssetService);

        await sut.LoadAvailableMaps();
        var selected = sut.SelectedMap!;
        selected.PreviewImage.ShouldBeSameAs(originalPreview);
        _logger.ClearReceivedCalls();

        // Act - a biome override renders a canceled preview for the selected map
        sut.IsBiomeOverrideEnabled = true;
        sut.SelectedBiome = sut.BiomeOptions.First(option => option.Id == "makamek.biomes.desert");
        await WaitUntilAsync(() => renderRequested.Task.IsCompleted);
        await sut.LastSelectedPreviewTask;

        // Assert - the original preview remains and cancellation is not treated as a failure
        selected.PreviewImage.ShouldBeSameAs(originalPreview);
        _logger.DidNotReceive().Log(
            LogLevel.Error,
            Arg.Any<EventId>(),
            Arg.Any<object>(),
            Arg.Any<Exception>(),
            Arg.Any<Func<object, Exception?, string>>());
    }

    [Fact]
    public async Task GeneratedPreview_WhenRendererReturnsSameInstance_DoesNotDisposePreview()
    {
        // Arrange
        var sharedPreview = Substitute.For<IDisposable>();
        _previewRenderer.GeneratePreview(
            Arg.Any<IBattleMap>(),
            Arg.Any<int>(),
            Arg.Any<CancellationToken>()).Returns(Task.FromResult<object?>(sharedPreview));

        var sut = CreateSut();
        await WaitUntilAsync(() => ReferenceEquals(sut.PreviewImage, sharedPreview));

        // Act
        sut.MapHeight = 20;
        await WaitUntilAsync(() => !sut.IsGenerating);

        // Assert
        sut.PreviewImage.ShouldBeSameAs(sharedPreview);
        sharedPreview.DidNotReceive().Dispose();
    }

    private bool HasErrorLog() =>
        _logger.ReceivedCalls().Any(call => call.GetMethodInfo().Name == nameof(ILogger.Log));

    private static bool WasDisposed(IDisposable disposable) =>
        disposable.ReceivedCalls().Any(call => call.GetMethodInfo().Name == nameof(IDisposable.Dispose));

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
