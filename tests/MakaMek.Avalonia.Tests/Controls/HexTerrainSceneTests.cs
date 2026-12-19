using System.Reactive.Concurrency;
using Sanet.MakaMek.Avalonia.Controls.Services;
using Sanet.MakaMek.Map.Data;
using Sanet.MakaMek.Map.Models;
using Sanet.MakaMek.Map.Models.Terrains;
using Shouldly;

namespace MakaMek.Avalonia.Tests.Controls;

/// <summary>
/// The scene is the seam between the board host and the renderer: a refresh must keep entries
/// whose hex did not change, and a terrain change must refresh only the affected hex and its
/// neighbours. Both are what stops a board refresh from rebuilding the whole canvas.
/// </summary>
public class HexTerrainSceneTests
{
    private static HexRenderData Data(Hex hex) => new(hex, [], null, null);

    [Fact]
    public void SetHexData_WithTheSameEntries_DoesNotInvalidateOrRecreateThem()
    {
        var hex = new Hex(new HexCoordinates(1, 1));
        var invalidations = 0;
        var recreations = 0;
        using var sut = new HexTerrainScene(Scheduler.Immediate, () => invalidations++);

        sut.SetHexData([Data(hex)], _ =>
        {
            recreations++;
            return Data(hex);
        });
        invalidations = 0;

        sut.SetHexData([Data(hex)], _ =>
        {
            recreations++;
            return Data(hex);
        });

        invalidations.ShouldBe(0);
        recreations.ShouldBe(0);
        sut.SortedCoordinates.ShouldBe([hex.Coordinates]);
    }

    [Fact]
    public void SetHexData_WhenAnEntryChanges_RaisesUpdateForThatCoordinateOnly()
    {
        var first = new Hex(new HexCoordinates(1, 1));
        var second = new Hex(new HexCoordinates(2, 1));
        using var sut = new HexTerrainScene(Scheduler.Immediate, () => { });
        var updated = new List<HexCoordinates>();
        sut.HexUpdated += updated.Add;

        sut.SetHexData([Data(first), Data(second)]);
        updated.Clear();

        var changed = new HexRenderData(first, [], new CanonicalBitmaskResult(1, 0), null);
        sut.SetHexData([changed, Data(second)]);

        updated.ShouldBe([first.Coordinates]);
    }

    [Fact]
    public void RemoveHexEntries_DropsTheEntryAndItsSubscription()
    {
        var hex = new Hex(new HexCoordinates(1, 1));
        var invalidations = 0;
        using var sut = new HexTerrainScene(Scheduler.Immediate, () => invalidations++);
        sut.SetHexData([Data(hex)]);
        invalidations = 0;

        sut.RemoveHexEntries([hex.Coordinates]);
        invalidations = 0;

        sut.HexData.ShouldNotContainKey(hex.Coordinates);
        sut.SortedCoordinates.ShouldBeEmpty();

        hex.AddTerrain(new RoughTerrain());

        invalidations.ShouldBe(0);
    }

    [Fact]
    public void TerrainChange_RefreshesOnlyTheHexAndItsNeighbours()
    {
        var centre = new Hex(new HexCoordinates(3, 3));
        var neighbours = centre.Coordinates.GetAllNeighbours()
            .Select(coordinates => new Hex(coordinates))
            .ToList();
        var far = new Hex(new HexCoordinates(9, 9));
        var allData = neighbours.Select(Data).Append(Data(centre)).Append(Data(far))
            .ToDictionary(data => data.Hex.Coordinates);

        var requested = new List<HexCoordinates>();
        using var sut = new HexTerrainScene(Scheduler.Immediate, () => { });
        sut.SetHexData(allData.Values, coordinates =>
        {
            requested.Add(coordinates);
            return allData.TryGetValue(coordinates, out var data) ? data : null;
        });
        requested.Clear();
        var updated = new List<HexCoordinates>();
        sut.HexUpdated += updated.Add;

        centre.AddTerrain(new RoughTerrain());

        requested.ShouldContain(centre.Coordinates);
        foreach (var neighbour in neighbours)
            requested.ShouldContain(neighbour.Coordinates);
        requested.ShouldNotContain(far.Coordinates);

        updated.ShouldBe([centre.Coordinates]);
    }

    [Fact]
    public void TerrainChange_UpdatesNeighbourConnectivityData()
    {
        var centre = new Hex(new HexCoordinates(3, 3));
        var neighbour = new Hex(new HexCoordinates(3, 2));
        var neighbourData = Data(neighbour);

        using var sut = new HexTerrainScene(Scheduler.Immediate, () => { });
        sut.SetHexData([Data(centre), neighbourData], coordinates =>
        {
            if (coordinates.Equals(centre.Coordinates))
                return Data(centre);
            if (coordinates.Equals(neighbour.Coordinates))
                return centre.HasTerrain(MakaMekTerrains.Road)
                    ? new HexRenderData(neighbour, [], null, new CanonicalBitmaskResult(0b000011, 0))
                    : neighbourData;
            return null;
        });
        var updated = new List<HexCoordinates>();
        sut.HexUpdated += updated.Add;

        centre.AddTerrain(new RoadTerrain());

        updated.ShouldContain(neighbour.Coordinates);
        sut.HexData[neighbour.Coordinates].RoadBitmask.ShouldBe(new CanonicalBitmaskResult(0b000011, 0));
    }

    [Fact]
    public void SetHexData_IndexesContentLayersInDrawOrder()
    {
        var waterLower = new Hex(new HexCoordinates(0, 3));
        var waterUpper = new Hex(new HexCoordinates(0, 2));
        var edgeHex = new Hex(new HexCoordinates(0, 4));
        var edge = new HexEdge(edgeHex.Coordinates, HexDirection.Top, 1);
        var overlayHex = new Hex(new HexCoordinates(0, 5));
        overlayHex.AddTerrain(new LightWoodsTerrain());
        var roadHex = new Hex(new HexCoordinates(0, 6));
        var plainHex = new Hex(new HexCoordinates(0, 7));
        var water = new CanonicalBitmaskResult(0b000001, 0);
        var road = new CanonicalBitmaskResult(0b000011, 0);

        using var sut = new HexTerrainScene(Scheduler.Immediate, () => { });
        sut.SetHexData(
        [
            new HexRenderData(waterLower, [], water, null),
            new HexRenderData(plainHex, [], null, null),
            new HexRenderData(waterUpper, [], water, null),
            new HexRenderData(edgeHex, [edge], null, null),
            new HexRenderData(overlayHex, [], null, null),
            new HexRenderData(roadHex, [], null, road)
        ]);

        sut.SortedEntries.Select(entry => entry.Hex.Coordinates).ShouldBe(
        [
            waterUpper.Coordinates,
            waterLower.Coordinates,
            edgeHex.Coordinates,
            overlayHex.Coordinates,
            roadHex.Coordinates,
            plainHex.Coordinates
        ]);
        sut.WaterEntries.Select(entry => entry.Hex.Coordinates).ShouldBe(
            [waterUpper.Coordinates, waterLower.Coordinates]);
        sut.EdgeEntries.Select(entry => entry.Hex.Coordinates).ShouldBe([edgeHex.Coordinates]);
        sut.OverlayEntries.Select(entry => entry.Hex.Coordinates).ShouldBe([overlayHex.Coordinates]);
        sut.RoadEntries.Select(entry => entry.Hex.Coordinates).ShouldBe([roadHex.Coordinates]);
    }

    [Fact]
    public void TerrainChange_WithoutFactory_RefreshesOverlayAndRoadIndexes()
    {
        var roadHex = new Hex(new HexCoordinates(0, 1));
        var road = new CanonicalBitmaskResult(0b000011, 0);
        var plainHex = new Hex(new HexCoordinates(0, 2));
        using var sut = new HexTerrainScene(Scheduler.Immediate, () => { });
        sut.SetHexData(
        [
            new HexRenderData(roadHex, [], null, road),
            Data(plainHex)
        ]);
        sut.RoadEntries.Count.ShouldBe(1);
        sut.OverlayEntries.ShouldBeEmpty();

        roadHex.AddTerrain(new RubbleTerrain());
        plainHex.AddTerrain(new LightWoodsTerrain());

        sut.RoadEntries.ShouldBeEmpty();
        sut.OverlayEntries.Select(entry => entry.Hex.Coordinates).ShouldBe(
            [roadHex.Coordinates, plainHex.Coordinates]);
    }

    [Fact]
    public void SetHexData_WithSameRenderData_RefreshesLayerIndexesFromLiveTerrain()
    {
        var roadHex = new Hex(new HexCoordinates(0, 1));
        var road = new CanonicalBitmaskResult(0b000011, 0);
        var data = new HexRenderData(roadHex, [], null, road);
        using var sut = new HexTerrainScene(Scheduler.Immediate, () => { });
        sut.SetHexData([data]);
        sut.RoadEntries.Count.ShouldBe(1);

        sut.Suspend();
        roadHex.AddTerrain(new RubbleTerrain());
        roadHex.AddTerrain(new LightWoodsTerrain());
        sut.SetHexData([data]);

        sut.RoadEntries.ShouldBeEmpty();
        sut.OverlayEntries.Select(entry => entry.Hex.Coordinates).ShouldBe([roadHex.Coordinates]);
    }

    [Fact]
    public void RemoveHexEntries_RemovesLayerIndexEntries()
    {
        var waterHex = new Hex(new HexCoordinates(0, 1));
        var water = new CanonicalBitmaskResult(0b000001, 0);
        using var sut = new HexTerrainScene(Scheduler.Immediate, () => { });
        sut.SetHexData([new HexRenderData(waterHex, [], water, null)]);
        sut.WaterEntries.Count.ShouldBe(1);

        sut.RemoveHexEntries([waterHex.Coordinates]);

        sut.WaterEntries.ShouldBeEmpty();
        sut.EdgeEntries.ShouldBeEmpty();
        sut.OverlayEntries.ShouldBeEmpty();
        sut.RoadEntries.ShouldBeEmpty();
    }

    [Fact]
    public void TerrainChange_WithoutFactory_RaisesUpdateForTheChangedHex()
    {
        var hex = new Hex(new HexCoordinates(1, 1));
        var invalidations = 0;
        using var sut = new HexTerrainScene(Scheduler.Immediate, () => invalidations++);
        sut.SetHexData([Data(hex)]);
        var updated = new List<HexCoordinates>();
        sut.HexUpdated += updated.Add;
        invalidations = 0;

        hex.AddTerrain(new RoughTerrain());

        invalidations.ShouldBe(1);
        updated.ShouldBe([hex.Coordinates]);
    }

    [Fact]
    public void SuspendAndResume_RestoresSubscriptionsAndRefreshesStaleEntries()
    {
        var hex = new Hex(new HexCoordinates(1, 1));
        var invalidations = 0;
        using var sut = new HexTerrainScene(Scheduler.Immediate, () => invalidations++);
        sut.SetHexData([Data(hex)], _ => Data(hex));
        invalidations = 0;

        sut.Suspend();
        hex.AddTerrain(new RoughTerrain());
        invalidations.ShouldBe(0);

        sut.Resume();

        // Resume recomputes the entry and re-subscribes, so the next terrain change is delivered.
        hex.AddTerrain(new LightWoodsTerrain());
        invalidations.ShouldBeGreaterThan(1);
    }
}
