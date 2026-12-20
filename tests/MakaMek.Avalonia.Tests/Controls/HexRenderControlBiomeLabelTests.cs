using Sanet.MakaMek.Map.Factories;
using System.Globalization;
using System.Reactive.Concurrency;
using Avalonia.Headless;
using Avalonia.Media;
using Avalonia.Threading;
using NSubstitute;
using Sanet.MakaMek.Assets.Models.Terrains;
using Sanet.MakaMek.Assets.Services;
using Sanet.MakaMek.Avalonia.Controls;
using Sanet.MakaMek.Avalonia.Controls.Services;
using Sanet.MakaMek.Map.Data;
using Sanet.MakaMek.Map.Models;
using Sanet.MakaMek.Presentation;
using Sanet.MakaMek.Map.Models.Terrains;
using Shouldly;

namespace MakaMek.Avalonia.Tests.Controls;

public class HexRenderControlBiomeLabelTests
{
    private const string DefaultBiome = "makamek.biomes.grasslands";
    private readonly SolidColorBrush _whiteBrush = new(Colors.White);
    private readonly SolidColorBrush _movementStroke = new(Colors.Lime);

    private static Task Dispatch(Action action)
    {
        var session = HeadlessUnitTestSession.GetOrStartForAssembly(
            typeof(HexRenderControlBiomeLabelTests).Assembly);
        return session.Dispatch(action, CancellationToken.None);
    }

    private static Task DispatchAsync(Func<Task> action)
    {
        var session = HeadlessUnitTestSession.GetOrStartForAssembly(
            typeof(HexRenderControlBiomeLabelTests).Assembly);
        return session.Dispatch(async () =>
        {
            await action();
            return true;
        }, CancellationToken.None);
    }

    private HexRenderControl CreateSut(ITerrainAssetService service)
    {
        var resources = Substitute.For<IAvaloniaResourcesLocator>();
        resources.TryFindResource("WhiteHighlightBrush").Returns(_whiteBrush);
        resources.TryFindResource("MovementReachableStrokeBrush").Returns(_movementStroke);

        return new HexRenderControl(service, null, Scheduler.CurrentThread, resources);
    }

    private static HexRenderData Data(string biome) =>
        new(CreateHex(biome), [], null, null);

    private static Hex CreateHex(string biome)
    {
        var map = (BattleMap)new BattleMapFactory().CreateEmpty(1, 1, biome);
        var hex = new Hex(new HexCoordinates(1, 1));
        hex.AddTerrain(new ClearTerrain());
        map.AddHex(hex);
        return hex;
    }

    [Fact]
    public Task SetHexData_AppliesManifestLabelsColor_ToLabelsAndOutline() => Dispatch(() =>
    {
        // Arrange
        var service = Substitute.For<ITerrainAssetService>();
        service.GetBiomeManifest(DefaultBiome).Returns(Task.FromResult<BiomeManifest?>(
            new BiomeManifest { Id = DefaultBiome, LabelsColor = "#123456" }));
        var sut = CreateSut(service);

        // Act
        sut.SetHexData([Data(DefaultBiome)], HexRenderConfiguration.Default);

        // Assert
        var brush = sut.LabelBrushForTest.ShouldBeOfType<SolidColorBrush>();
        brush.Color.ShouldBe(Color.Parse("#123456"));
        sut.LabelOutlinePenForTest.Brush.ShouldBeSameAs(brush);
    });

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("#FFF")]
    [InlineData("123456")]
    [InlineData("#12345G")]
    [InlineData("#1234567")]
    [InlineData("rgb(0,0,0)")]
    public Task SetHexData_WhenLabelsColorIsAbsentOrMalformed_FallsBackToThemedWhite(string? labelsColor) =>
        Dispatch(() =>
        {
            var service = Substitute.For<ITerrainAssetService>();
            service.GetBiomeManifest(DefaultBiome).Returns(Task.FromResult<BiomeManifest?>(
                new BiomeManifest { Id = DefaultBiome, LabelsColor = labelsColor }));
            var sut = CreateSut(service);

            sut.SetHexData([Data(DefaultBiome)], HexRenderConfiguration.Default);

            sut.LabelBrushForTest.ShouldBeSameAs(_whiteBrush);
            sut.LabelOutlinePenForTest.Brush.ShouldBeSameAs(_whiteBrush);
        });

    [Fact]
    public Task SetHexData_WhenManifestIsMissing_FallsBackToThemedWhite() => Dispatch(() =>
    {
        var service = Substitute.For<ITerrainAssetService>();
        service.GetBiomeManifest(DefaultBiome).Returns(Task.FromResult<BiomeManifest?>(null));
        var sut = CreateSut(service);

        sut.SetHexData([Data(DefaultBiome)], HexRenderConfiguration.Default);

        sut.LabelBrushForTest.ShouldBeSameAs(_whiteBrush);
        sut.LabelOutlinePenForTest.Brush.ShouldBeSameAs(_whiteBrush);
    });

    [Fact]
    public Task SetHexData_WhenBiomeChanges_IgnoresStaleAsyncManifestResult() => DispatchAsync(async () =>
    {
        const string slowBiome = "makamek.biomes.slow";
        const string fastBiome = "makamek.biomes.fast";
        var slow = new TaskCompletionSource<BiomeManifest?>(TaskCreationOptions.RunContinuationsAsynchronously);
        var fast = new TaskCompletionSource<BiomeManifest?>(TaskCreationOptions.RunContinuationsAsynchronously);
        var service = Substitute.For<ITerrainAssetService>();
        service.GetBiomeManifest(slowBiome).Returns(slow.Task);
        service.GetBiomeManifest(fastBiome).Returns(fast.Task);
        var sut = CreateSut(service);

        sut.SetHexData([Data(slowBiome)], HexRenderConfiguration.Default);
        sut.SetHexData([Data(fastBiome)], HexRenderConfiguration.Default);
        fast.SetResult(new BiomeManifest { Id = fastBiome, LabelsColor = "#FF0000" });
        await WaitUntilAsync(() =>
            sut.LabelBrushForTest is ISolidColorBrush { Color: var color } && color == Colors.Red);

        slow.SetResult(new BiomeManifest { Id = slowBiome, LabelsColor = "#000000" });
        await Task.Delay(50);

        await Dispatcher.UIThread.InvokeAsync(() =>
            sut.LabelBrushForTest.ShouldBeOfType<SolidColorBrush>().Color.ShouldBe(Colors.Red));
    });

    [Fact]
    public Task SetHexData_WhenMetadataRefreshes_AppliesNewColor() => Dispatch(() =>
    {
        var labelsColor = "#FF0000";
        var service = Substitute.For<ITerrainAssetService>();
        service.GetBiomeManifest(DefaultBiome).Returns(_ => Task.FromResult<BiomeManifest?>(
            new BiomeManifest { Id = DefaultBiome, LabelsColor = labelsColor }));
        var sut = CreateSut(service);
        var data = new[] { Data(DefaultBiome) };

        sut.SetHexData(data, HexRenderConfiguration.Default);
        sut.LabelBrushForTest.ShouldBeOfType<SolidColorBrush>().Color.ShouldBe(Colors.Red);

        labelsColor = "#000000";
        sut.SetHexData(data, HexRenderConfiguration.Default);

        sut.LabelBrushForTest.ShouldBeOfType<SolidColorBrush>().Color.ShouldBe(Colors.Black);
    });

    [Fact]
    public Task SetHexData_WhenLabelsColorUnchanged_PreservesCachedLabels_AndClearsWhenItChanges() => Dispatch(() =>
    {
        var service = Substitute.For<ITerrainAssetService>();
        service.GetBiomeManifest(DefaultBiome).Returns(Task.FromResult<BiomeManifest?>(
            new BiomeManifest { Id = DefaultBiome, LabelsColor = "#FF0000" }));
        var sut = CreateSut(service);
        var data = new[] { Data(DefaultBiome) };

        sut.SetHexData(data, HexRenderConfiguration.Default);
        var coordCache = CacheField(sut, "_coordLabelCache");
        var terrainCache = CacheField(sut, "_terrainLabelCache");
        var key = new HexCoordinates(1, 1);
        var cachedLabel = new FormattedText("cached", CultureInfo.CurrentCulture,
            FlowDirection.LeftToRight, Typeface.Default, 12, _whiteBrush);
        coordCache[key] = cachedLabel;
        terrainCache[key] = cachedLabel;

        sut.SetHexData(data, HexRenderConfiguration.Default);

        coordCache.Count.ShouldBe(1);
        terrainCache.Count.ShouldBe(1);

        service.GetBiomeManifest(DefaultBiome).Returns(Task.FromResult<BiomeManifest?>(
            new BiomeManifest { Id = DefaultBiome, LabelsColor = null }));
        sut.SetHexData(data, HexRenderConfiguration.Default);

        coordCache.Count.ShouldBe(0);
        terrainCache.Count.ShouldBe(0);
    });

    private static System.Collections.IDictionary CacheField(HexRenderControl control, string name) =>
        (System.Collections.IDictionary)typeof(HexRenderControl)
            .GetField(name, System.Reflection.BindingFlags.Instance |
                            System.Reflection.BindingFlags.NonPublic)!
            .GetValue(control)!;

    private static async Task WaitUntilAsync(Func<bool> condition)
    {
        for (var attempt = 0; attempt < 100; attempt++)
        {
            if (await Dispatcher.UIThread.InvokeAsync(condition)) return;
            await Task.Delay(10);
        }

        (await Dispatcher.UIThread.InvokeAsync(condition)).ShouldBeTrue("condition was not met in time");
    }
}
