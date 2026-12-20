using System.Reactive.Concurrency;
using Avalonia.Controls;
using Avalonia.Headless;
using Microsoft.Extensions.Logging.Abstractions;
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

/// <summary>
/// A board refresh used to clear the canvas and build a new renderer, which also dropped every
/// decoded terrain bitmap. These tests pin the replacement contract: one renderer for the life of
/// the map, the same bitmap cache across refreshes, and untouched selector children.
/// </summary>
public class HexMapRenderReuseTests
{
    private static Task Dispatch(Action action)
    {
        var session = HeadlessUnitTestSession.GetOrStartForAssembly(
            typeof(HexMapRenderReuseTests).Assembly);
        return session.Dispatch(action, CancellationToken.None);
    }

    private static HexRenderData Data(Hex hex) => new(hex, [], null, null);

    [Fact]
    public Task SetHexData_CalledRepeatedly_ReusesRendererAndBitmapCache() => Dispatch(() =>
    {
        var sut = new HexMap();
        var selector = new Border();
        sut.Children.Add(selector);
        var hex = new Hex(new HexCoordinates(1, 1));
        var data = new[] { Data(hex) };
        var terrainAssetService = Substitute.For<ITerrainAssetService>();

        sut.SetHexData(data, HexRenderConfiguration.Default, NullLogger.Instance,
            terrainAssetService, null, Scheduler.Immediate);
        var renderer = sut.Children.OfType<HexRenderControl>().Single();
        renderer.BitmapCache.SetCached("base:test", null);

        sut.SetHexData(data, HexRenderConfiguration.Default, NullLogger.Instance,
            terrainAssetService, null, Scheduler.Immediate);
        sut.SetHexData(data, HexRenderConfiguration.Default, NullLogger.Instance,
            terrainAssetService, null, Scheduler.Immediate);

        sut.Children.OfType<HexRenderControl>().Count().ShouldBe(1);
        sut.Children.OfType<HexRenderControl>().Single().ShouldBeSameAs(renderer);
        renderer.BitmapCache.IsCached("base:test").ShouldBeTrue();
        sut.Children.ShouldContain(selector);
        sut.Children.IndexOf(renderer).ShouldBe(0);
    });

    [Fact]
    public Task SetHexData_WhenAnEdgeChanges_InvalidatesTheOldEdgeBitmap() => Dispatch(() =>
    {
        var sut = new HexMap();
        var terrainAssetService = Substitute.For<ITerrainAssetService>();
        var hex = new Hex(new HexCoordinates(1, 1));
        var topEdge = new HexEdge(hex.Coordinates, HexDirection.Top, 1);

        sut.SetHexData([new HexRenderData(hex, [topEdge], null, null)], HexRenderConfiguration.Default,
            NullLogger.Instance, terrainAssetService, null, Scheduler.Immediate);
        var renderer = sut.Children.OfType<HexRenderControl>().Single();
        var oldKey = DecodedBitmapCache.EdgeKey(hex.Biome, HexDirection.Top,
            TerrainAssetType.EdgeTop.ToString(), hex.Coordinates.Q, hex.Coordinates.R);
        renderer.BitmapCache.SetCached(oldKey, null);

        var bottomEdge = new HexEdge(hex.Coordinates, HexDirection.Top, -1);
        sut.SetHexData([new HexRenderData(hex, [bottomEdge], null, null)], HexRenderConfiguration.Default,
            NullLogger.Instance, terrainAssetService, null, Scheduler.Immediate);

        renderer.BitmapCache.IsCached(oldKey).ShouldBeFalse();
    });

    [Fact]
    public Task TerrainChange_RefreshesHexDataWithoutTouchingChildren() => Dispatch(() =>
    {
        var sut = new HexMap();
        var selector = new Border();
        sut.Children.Add(selector);
        var centre = new Hex(new HexCoordinates(1, 1));
        var neighbour = new Hex(new HexCoordinates(1, 2));

        sut.SetHexData([Data(centre), Data(neighbour)], HexRenderConfiguration.Default,
            NullLogger.Instance, Substitute.For<ITerrainAssetService>(), null, Scheduler.Immediate,
            renderDataFactory: coordinates => coordinates.Equals(centre.Coordinates) || coordinates.Equals(neighbour.Coordinates)
                ? Data(coordinates.Equals(centre.Coordinates) ? centre : neighbour)
                : null);

        var renderer = sut.Children.OfType<HexRenderControl>().Single();
        var children = sut.Children.ToList();

        centre.AddTerrain(new RoughTerrain());

        sut.Children.ToList().ShouldBe(children);
        sut.Children.OfType<HexRenderControl>().Single().ShouldBeSameAs(renderer);
        sut.Children.ShouldContain(selector);
    });
}
