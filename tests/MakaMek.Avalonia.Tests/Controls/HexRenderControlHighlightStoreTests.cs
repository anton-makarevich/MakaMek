using System.Reactive.Concurrency;
using Avalonia;
using Avalonia.Headless;
using NSubstitute;
using Sanet.MakaMek.Assets.Services;
using Sanet.MakaMek.Avalonia.Controls;
using Sanet.MakaMek.Avalonia.Controls.Extensions;
using Sanet.MakaMek.Avalonia.Controls.Services;
using Sanet.MakaMek.Map.Data;
using Sanet.MakaMek.Map.Models;
using Sanet.MakaMek.Presentation;
using Sanet.MakaMek.Presentation.Models.Highlights;
using Shouldly;

namespace MakaMek.Avalonia.Tests.Controls;

/// <summary>
/// The renderer reads highlights from the Presentation store and uses its per-coordinate change
/// stream to invalidate cached highlight lists, so render ordering and clearing follow store updates.
/// </summary>
public class HexRenderControlHighlightStoreTests
{
    private static Task Dispatch(Action action)
    {
        var session = HeadlessUnitTestSession.GetOrStartForAssembly(
            typeof(HexRenderControlHighlightStoreTests).Assembly);
        return session.Dispatch(action, CancellationToken.None);
    }

    [Fact]
    public Task StoreChanges_InvalidateHighlightCache_AndRenderInRenderOrder() => Dispatch(() =>
    {
        var resources = Substitute.For<IAvaloniaResourcesLocator>();
        var sut = new HexRenderControl(
            Substitute.For<ITerrainAssetService>(),
            null,
            Scheduler.Immediate,
            resources)
        {
            Width = 120,
            Height = 100
        };
        var store = new HexHighlightStore();
        var coordinates = new HexCoordinates(0, 0);
        var hex = new Hex(coordinates);
        sut.SetHighlightStore(store);
        sut.SetHexData([new HexRenderData(hex, [], null, null)], new HexRenderConfiguration(false, false, false));
        sut.Measure(new Size(120, 100));
        sut.Arrange(new Rect(0, 0, 120, 100));

        var cache = HighlightCache(sut);
        var attack = new AttackReachableHighlight(["PPC"]);
        var movement = new MovementReachableHighlight(MovementType.Walk);
        store.Add(coordinates, attack);
        cache.Contains(coordinates).ShouldBeFalse("adding a highlight must invalidate the cached list");

        sut.RenderToPngBytes(120, 100);
        cache.Contains(coordinates).ShouldBeTrue();
        var sorted = ((IReadOnlyList<IHexHighlightType>)cache[coordinates]!).ToList();
        sorted.Count.ShouldBe(1);
        sorted[0].ShouldBeOfType<AttackReachableHighlight>();

        store.Add(coordinates, movement);
        cache.Contains(coordinates).ShouldBeFalse("adding a second type must invalidate the cached list");

        sut.RenderToPngBytes(120, 100);
        sorted = ((IReadOnlyList<IHexHighlightType>)cache[coordinates]!).ToList();
        sorted.Select(highlight => highlight.GetType())
            .ShouldBe([typeof(MovementReachableHighlight), typeof(AttackReachableHighlight)],
                "highlights draw in RenderOrder regardless of insertion order");

        store.Clear();
        cache.Contains(coordinates).ShouldBeFalse("clearing the store must invalidate the cached list");
        sut.RenderToPngBytes(120, 100);
        ((IReadOnlyList<IHexHighlightType>)cache[coordinates]!).ShouldBeEmpty();
        store.Dispose();
    });

    private static System.Collections.IDictionary HighlightCache(HexRenderControl control) =>
        (System.Collections.IDictionary)typeof(HexRenderControl)
            .GetField("_sortedHighlightsCache", System.Reflection.BindingFlags.Instance |
                                                System.Reflection.BindingFlags.NonPublic)!
            .GetValue(control)!;
}
