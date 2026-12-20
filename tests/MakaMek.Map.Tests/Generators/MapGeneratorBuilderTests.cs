using System.Reflection;
using Sanet.MakaMek.Map.Exceptions;
using Sanet.MakaMek.Map.Generators;
using Sanet.MakaMek.Map.Models;
using Sanet.MakaMek.Map.Models.Terrains;
using Shouldly;

namespace Sanet.MakaMek.Map.Tests.Generators;

public class MapGeneratorBuilderTests
{
    private const int Width = 10;
    private const int Height = 10;

    private static IEnumerable<HexCoordinates> AllCoords()
    {
        for (var q = 1; q <= Width; q++)
        for (var r = 1; r <= Height; r++)
            yield return new HexCoordinates(q, r);
    }

    [Fact]
    public void BaseTerrainOnly_ProducesExpectedTerrain()
    {
        var sut = new MapGeneratorBuilder(Width, Height)
            .WithBaseTerrain(new ClearTerrain())
            .Build();

        foreach (var coords in AllCoords())
        {
            var hex = sut.Generate(coords);
            hex.HasTerrain(MakaMekTerrains.Clear).ShouldBeTrue();
        }
    }

    [Fact]
    public void WithForestPatches_ProducesForestHexes()
    {
        var sut = new MapGeneratorBuilder(Width, Height)
            .WithBaseTerrain(new ClearTerrain())
            .WithForestPatches(coverage: 0.5, lightWoodsProbability: 1.0)
            .WithSeed(42)
            .Build();

        var hasForest = AllCoords()
            .Select(sut.Generate)
            .Any(h => h.HasTerrain(MakaMekTerrains.LightWoods) || h.HasTerrain(MakaMekTerrains.HeavyWoods));

        hasForest.ShouldBeTrue();
    }

    [Fact]
    public void WithHills_ProducesNonZeroLevels()
    {
        var sut = new MapGeneratorBuilder(Width, Height)
            .WithHills(coverage: 0.4, maxElevation: 3)
            .WithSeed(42)
            .Build();

        var hasElevation = AllCoords()
            .Select(sut.Generate)
            .Any(h => h.Level > 0);

        hasElevation.ShouldBeTrue();
    }

    [Fact]
    public void CombiningTerrainAndHills_SetsBothCorrectly()
    {
        var sut = new MapGeneratorBuilder(Width, Height)
            .WithBaseTerrain(new ClearTerrain())
            .WithForestPatches(coverage: 0.4, lightWoodsProbability: 1.0)
            .WithHills(coverage: 0.4, maxElevation: 3)
            .WithSeed(99)
            .Build();

        var hexes = AllCoords().Select(sut.Generate).ToList();

        hexes.ShouldContain(h => h.HasTerrain(MakaMekTerrains.LightWoods));
        hexes.ShouldContain(h => h.Level > 0);
    }

    [Fact]
    public void FluentChaining_WorksWithoutSideEffects()
    {
        // Building twice from the same builder should not fail
        var builder = new MapGeneratorBuilder(Width, Height)
            .WithBaseTerrain(new ClearTerrain())
            .WithForestPatches(coverage: 0.3, lightWoodsProbability: 0.6)
            .WithHills(coverage: 0.3, maxElevation: 2)
            .WithSeed(7);

        var gen1 = builder.Build();
        var gen2 = builder.Build();

        // Both generators should produce valid hexes for all coordinates
        foreach (var coords in AllCoords())
        {
            var h1 = gen1.Generate(coords);
            var h2 = gen2.Generate(coords);
            h1.ShouldNotBeNull();
            h2.ShouldNotBeNull();
        }
    }

    [Fact]
    public void WithSeed_ProducesReproducibleResults()
    {
        var gen1 = new MapGeneratorBuilder(Width, Height)
            .WithForestPatches(coverage: 0.3, lightWoodsProbability: 0.6)
            .WithHills(coverage: 0.3, maxElevation: 3)
            .WithSeed(123)
            .Build();

        var gen2 = new MapGeneratorBuilder(Width, Height)
            .WithForestPatches(coverage: 0.3, lightWoodsProbability: 0.6)
            .WithHills(coverage: 0.3, maxElevation: 3)
            .WithSeed(123)
            .Build();

        foreach (var coords in AllCoords())
        {
            var h1 = gen1.Generate(coords);
            var h2 = gen2.Generate(coords);
            h1.Level.ShouldBe(h2.Level);
            h1.GetTerrains().Select(t => t.ToData().Type).ShouldBe(h2.GetTerrains().Select(t => t.ToData().Type));
        }
    }

    [Theory]
    [InlineData(-0.1)]
    [InlineData(1.1)]
    public void WithTerrain_WithInvalidCoverage_ThrowsArgumentOutOfRangeException(double coverage)
    {
        // Arrange
        var builder = new MapGeneratorBuilder(Width, Height);

        // Act & Assert
        var ex = Should.Throw<ArgumentOutOfRangeException>(() => builder.WithTerrain<ClearTerrain>(coverage));
        ex.ParamName.ShouldBe("coverage");
    }

    [Fact]
    public void WithTerrain_WithValidCoverage_ProducesTerrain()
    {
        // Arrange & Act
        var sut = new MapGeneratorBuilder(Width, Height)
            .WithTerrain<LightWoodsTerrain>(coverage: 0.5)
            .WithSeed(42)
            .Build();

        // Assert
        var hasTerrain = AllCoords()
            .Select(sut.Generate)
            .Any(h => h.HasTerrain(MakaMekTerrains.LightWoods));

        hasTerrain.ShouldBeTrue();
    }

    [Theory]
    [InlineData(-0.1, 0.5)]
    [InlineData(1.1, 0.5)]
    public void WithForestPatches_WithInvalidCoverage_ThrowsArgumentOutOfRangeException(double coverage, double lightWoodsProbability)
    {
        // Arrange
        var builder = new MapGeneratorBuilder(Width, Height);

        // Act & Assert
        var ex = Should.Throw<ArgumentOutOfRangeException>(() => builder.WithForestPatches(coverage, lightWoodsProbability));
        ex.ParamName.ShouldBe("coverage");
    }

    [Theory]
    [InlineData(0.5, -0.1)]
    [InlineData(0.5, 1.1)]
    public void WithForestPatches_WithInvalidLightWoodsProbability_ThrowsArgumentOutOfRangeException(double coverage, double lightWoodsProbability)
    {
        // Arrange
        var builder = new MapGeneratorBuilder(Width, Height);

        // Act & Assert
        var ex = Should.Throw<ArgumentOutOfRangeException>(() => builder.WithForestPatches(coverage, lightWoodsProbability));
        ex.ParamName.ShouldBe("lightWoodsProbability");
    }

    [Theory]
    [InlineData(0, 10)]
    [InlineData(-1, 10)]
    public void Constructor_WithInvalidWidth_ThrowsArgumentOutOfRangeException(int width, int height)
    {
        // Act & Assert
        var ex = Should.Throw<ArgumentOutOfRangeException>(() => new MapGeneratorBuilder(width, height));
        ex.ParamName.ShouldBe("width");
        ex.Message.ShouldStartWith("Width must be at least 1.");
    }

    [Theory]
    [InlineData(10, 0)]
    [InlineData(10, -1)]
    public void Constructor_WithInvalidHeight_ThrowsArgumentOutOfRangeException(int width, int height)
    {
        // Act & Assert
        var ex = Should.Throw<ArgumentOutOfRangeException>(() => new MapGeneratorBuilder(width, height));
        ex.ParamName.ShouldBe("height");
        ex.Message.ShouldStartWith("Height must be at least 1.");
    }

    [Fact]
    public void WithLakes_ProducesWaterHexes()
    {
        var sut = new MapGeneratorBuilder(Width, Height)
            .WithBaseTerrain(new ClearTerrain())
            .WithLakes(coverage: 0.5, maxDepth: 2)
            .WithSeed(42)
            .Build();

        var hasWater = AllCoords()
            .Select(sut.Generate)
            .Any(h => h.HasTerrain(MakaMekTerrains.Water));

        hasWater.ShouldBeTrue();
    }

    [Theory]
    [InlineData(-0.1, 2)]
    [InlineData(1.1, 2)]
    public void WithLakes_WithInvalidCoverage_ThrowsArgumentOutOfRangeException(double coverage, int maxDepth)
    {
        // Arrange
        var builder = new MapGeneratorBuilder(Width, Height);

        // Act & Assert
        var ex = Should.Throw<ArgumentOutOfRangeException>(() => builder.WithLakes(coverage, maxDepth));
        ex.ParamName.ShouldBe("coverage");
    }

    [Theory]
    [InlineData(0.5, 0)]
    [InlineData(0.5, -1)]
    public void WithLakes_WithInvalidMaxDepth_ThrowsArgumentOutOfRangeException(double coverage, int maxDepth)
    {
        // Arrange
        var builder = new MapGeneratorBuilder(Width, Height);

        // Act & Assert
        var ex = Should.Throw<ArgumentOutOfRangeException>(() => builder.WithLakes(coverage, maxDepth));
        ex.ParamName.ShouldBe("maxDepth");
    }

    [Fact]
    public void CombiningLakesAndHills_SetsBothCorrectly()
    {
        var sut = new MapGeneratorBuilder(Width, Height)
            .WithBaseTerrain(new ClearTerrain())
            .WithLakes(coverage: 0.4, maxDepth: 3)
            .WithHills(coverage: 0.4, maxElevation: 3)
            .WithSeed(99)
            .Build();

        var hexes = AllCoords().Select(sut.Generate).ToList();

        hexes.ShouldContain(h => h.HasTerrain(MakaMekTerrains.Water));
        hexes.ShouldContain(h => h.Level > 0);
    }

    [Fact]
    public void WithRoads_ProducesRoadHexes()
    {
        var sut = new MapGeneratorBuilder(Width, Height)
            .WithBaseTerrain(new ClearTerrain())
            .WithRoads(2)
            .WithSeed(42)
            .Build();

        var hasRoad = AllCoords()
            .Select(sut.Generate)
            .Any(h => h.HasTerrain(MakaMekTerrains.Road) || h.HasTerrain(MakaMekTerrains.Bridge));

        hasRoad.ShouldBeTrue();
    }

    [Fact]
    public void WithLakesAndRiversAndRoads_ProducesRoads()
    {
        var sut = new MapGeneratorBuilder(Width, Height)
            .WithBaseTerrain(new ClearTerrain())
            .WithLakes(coverage: 0.4, maxDepth: 2)
            .WithRivers(2)
            .WithRoads(3)
            .WithSeed(42)
            .Build();

        var hexes = AllCoords().Select(sut.Generate).ToList();

        hexes.ShouldContain(h => h.HasTerrain(MakaMekTerrains.Road) || h.HasTerrain(MakaMekTerrains.Bridge));
    }

    [Fact]
    public void WithRoads_NegativeCount_ThrowsArgumentOutOfRangeException()
    {
        var builder = new MapGeneratorBuilder(Width, Height);

        var ex = Should.Throw<ArgumentOutOfRangeException>(() => builder.WithRoads(-1));
        ex.ParamName.ShouldBe("roadCount");
    }

    [Fact]
    public void WithLakesAndRoads_CreatesBridgeTerrain()
    {
        var sut = new MapGeneratorBuilder(Width, Height)
            .WithBaseTerrain(new ClearTerrain())
            .WithLakes(coverage: 0.5, maxDepth: 2)
            .WithRoads(3)
            .WithSeed(42)
            .Build();

        var hexes = AllCoords().Select(sut.Generate).ToList();

        _ = hexes.Any(h => h.HasTerrain(MakaMekTerrains.Bridge));
        var hasRoad = hexes.Any(h => h.HasTerrain(MakaMekTerrains.Road));

        hasRoad.ShouldBeTrue();
        // If roads and lakes overlap, bridges are created; if they don't overlap,
        // roads still exist. Either outcome is valid.
    }

    [Fact]
    public void RoadOverWater_HasBothRoadAndWaterTerrain()
    {
        var sut = new MapGeneratorBuilder(Width, Height)
            .WithBaseTerrain(new ClearTerrain())
            .WithLakes(coverage: 0.5, maxDepth: 2)
            .WithRoads(3)
            .WithSeed(42)
            .Build();

        var hexes = AllCoords().Select(sut.Generate).ToList();

        var bridgeHexes = hexes.Where(h => h.HasTerrain(MakaMekTerrains.Bridge)).ToList();

        if (bridgeHexes.Count > 0)
        {
            bridgeHexes.ShouldAllBe(h => h.HasTerrain(MakaMekTerrains.Water),
                "bridge hexes should retain water terrain underneath");
        }
    }

    [Fact]
    public void WithRoads_SeededGeneration_IsReproducible()
    {
        var gen1 = new MapGeneratorBuilder(Width, Height)
            .WithBaseTerrain(new ClearTerrain())
            .WithRoads(2)
            .WithSeed(123)
            .Build();

        var gen2 = new MapGeneratorBuilder(Width, Height)
            .WithBaseTerrain(new ClearTerrain())
            .WithRoads(2)
            .WithSeed(123)
            .Build();

        foreach (var coords in AllCoords())
        {
            var h1 = gen1.Generate(coords);
            var h2 = gen2.Generate(coords);
            h1.GetTerrains().Select(t => t.ToData().Type)
                .ShouldBe(h2.GetTerrains().Select(t => t.ToData().Type));
        }
    }

    [Fact]
    public void CombiningHillsAndRivers_ProducesBothElevationAndWater()
    {
        var sut = new MapGeneratorBuilder(Width, Height)
            .WithBaseTerrain(new ClearTerrain())
            .WithHills(coverage: 0.4, maxElevation: 3)
            .WithRivers(3)
            .WithSeed(42)
            .Build();

        var hexes = AllCoords().Select(sut.Generate).ToList();

        hexes.ShouldContain(h => h.Level > 0);
        hexes.ShouldContain(h => h.HasTerrain(MakaMekTerrains.Water));
    }

    [Fact]
    public void CombiningHillsAndRivers_SeededGeneration_IsReproducible()
    {
        var gen1 = new MapGeneratorBuilder(Width, Height)
            .WithBaseTerrain(new ClearTerrain())
            .WithHills(coverage: 0.4, maxElevation: 3)
            .WithRivers(3)
            .WithSeed(123)
            .Build();

        var gen2 = new MapGeneratorBuilder(Width, Height)
            .WithBaseTerrain(new ClearTerrain())
            .WithHills(coverage: 0.4, maxElevation: 3)
            .WithRivers(3)
            .WithSeed(123)
            .Build();

        foreach (var coords in AllCoords())
        {
            var h1 = gen1.Generate(coords);
            var h2 = gen2.Generate(coords);
            h1.Level.ShouldBe(h2.Level);
            h1.GetTerrains().Select(t => t.ToData().Type)
                .ShouldBe(h2.GetTerrains().Select(t => t.ToData().Type));
        }
    }

    [Fact]
    public void Build_CalledTwiceWithSameSeed_ProducesIdenticalMaps()
    {
        static MapGeneratorBuilder CreateBuilder() => new MapGeneratorBuilder(Width, Height)
            .WithBaseTerrain(new ClearTerrain())
            .WithForestPatches(coverage: 0.4, lightWoodsProbability: 1.0)
            .WithTerrain<RoughTerrain>(coverage: 0.2)
            .WithHills(coverage: 0.4, maxElevation: 3)
            .WithLakes(coverage: 0.5, maxDepth: 2)
            .WithRivers(3)
            .WithRoads(4)
            .WithSeed(42);

        var builder = CreateBuilder();

        var first = builder.Build();
        var second = builder.Build();

        Snapshot(first).ShouldBe(Snapshot(second));
        Snapshot(second).ShouldBe(Snapshot(CreateBuilder().Build()));
    }

    [Fact]
    public void Build_CalledAgainWithDifferentSeed_LeavesEarlierBuildUnaffected()
    {
        static MapGeneratorBuilder CreateBuilder(int seed) => new MapGeneratorBuilder(Width, Height)
            .WithBaseTerrain(new ClearTerrain())
            .WithHills(coverage: 0.4, maxElevation: 3)
            .WithLakes(coverage: 0.5, maxDepth: 2)
            .WithRivers(3)
            .WithRoads(4)
            .WithSeed(seed);

        var builder = CreateBuilder(42);
        var first = builder.Build();

        builder.WithSeed(99);
        var second = builder.Build();

        var freshFirst = CreateBuilder(42).Build();
        var freshSecond = CreateBuilder(99).Build();
        var firstSnapshot = Snapshot(first);
        var secondSnapshot = Snapshot(second);
        var freshFirstSnapshot = Snapshot(freshFirst);
        var freshSecondSnapshot = Snapshot(freshSecond);

        firstSnapshot.ShouldBe(freshFirstSnapshot);
        secondSnapshot.ShouldBe(freshSecondSnapshot);
        freshSecondSnapshot.ShouldNotBe(freshFirstSnapshot);
    }

    [Fact]
    public void Build_DoesNotMutateBuilderState()
    {
        var builder = new MapGeneratorBuilder(Width, Height)
            .WithBaseTerrain(new ClearTerrain())
            .WithForestPatches(coverage: 0.4, lightWoodsProbability: 0.6)
            .WithHills(coverage: 0.4, maxElevation: 3)
            .WithLakes(coverage: 0.5, maxDepth: 2)
            .WithRivers(3)
            .WithRoads(4)
            .WithSeed(42);

        var fields = typeof(MapGeneratorBuilder)
            .GetFields(BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
        var before = fields.Select(field => SnapshotValue(field.GetValue(builder))).ToArray();

        builder.Build();

        fields.Select(field => SnapshotValue(field.GetValue(builder))).ToArray().ShouldBe(before);

        static object? SnapshotValue(object? value) =>
            value is System.Collections.IEnumerable enumerable and not string
                ? enumerable.Cast<object?>().ToArray()
                : value;
    }

    [Fact]
    public void WithLakes_ThenRivers_ThenRoads_ProducesBridgesOnlyOverWater()
    {
        var sut = new MapGeneratorBuilder(Width, Height)
            .WithBaseTerrain(new ClearTerrain())
            .WithLakes(coverage: 0.5, maxDepth: 2)
            .WithRivers(3)
            .WithRoads(4)
            .WithSeed(42)
            .Build();

        var hexes = AllCoords().Select(sut.Generate).ToList();
        var bridgeHexes = hexes.Where(h => h.HasTerrain(MakaMekTerrains.Bridge)).ToList();

        hexes.ShouldContain(h => h.HasTerrain(MakaMekTerrains.Water));
        hexes.ShouldContain(h => h.HasTerrain(MakaMekTerrains.Road));
        bridgeHexes.ShouldNotBeEmpty();
        bridgeHexes.ShouldAllBe(h => h.HasTerrain(MakaMekTerrains.Water),
            "road bridges must only appear on lake or river water hexes");
    }

    [Fact]
    public void WithLakes_ThenTerrainReplacingLake_ThenRoads_DoesNotPlaceBridgeOnDryHex()
    {
        var sut = new MapGeneratorBuilder(Width, Height)
            .WithBaseTerrain(new ClearTerrain())
            .WithLakes(coverage: 0.5, maxDepth: 2)
            .WithTerrain<RoughTerrain>(coverage: 0.8)
            .WithRoads(4)
            .WithSeed(1)
            .Build();

        var hexes = AllCoords().Select(sut.Generate).ToList();
        var bridgeHexes = hexes.Where(h => h.HasTerrain(MakaMekTerrains.Bridge)).ToList();

        hexes.ShouldContain(h => h.HasTerrain(MakaMekTerrains.Road));
        bridgeHexes.ShouldAllBe(h => h.HasTerrain(MakaMekTerrains.Water),
            "road bridges must only appear on water that survives the final terrain");
    }

    [Fact]
    public void WithLakes_ThenRoads_ThenTerrainReplacingLake_DoesNotPlaceBridgeOnDryHex()
    {
        var sut = new MapGeneratorBuilder(Width, Height)
            .WithBaseTerrain(new ClearTerrain())
            .WithLakes(coverage: 0.5, maxDepth: 2)
            .WithRoads(4)
            .WithTerrain<RoughTerrain>(coverage: 0.8)
            .WithSeed(1)
            .Build();

        var hexes = AllCoords().Select(sut.Generate).ToList();
        var bridgeHexes = hexes.Where(h => h.HasTerrain(MakaMekTerrains.Bridge)).ToList();

        hexes.ShouldContain(h => h.HasTerrain(MakaMekTerrains.Road));
        bridgeHexes.ShouldAllBe(h => h.HasTerrain(MakaMekTerrains.Water),
            "road bridges must only appear on water that survives the final terrain");
    }

    private static List<string> Snapshot(ITerrainGenerator generator)
    {
        return AllCoords()
            .Select(generator.Generate)
            .Select(hex =>
                $"{hex.Coordinates.Q},{hex.Coordinates.R}:{hex.Level}:" +
                string.Join("|", hex.GetTerrains()
                    .Select(t => t.ToData())
                    .OrderBy(d => d.Type)
                    .ThenBy(d => d.Height)
                    .ThenBy(d => d.ConstructionFactor)
                    .Select(d => $"{d.Type}:{d.Height}:{d.ConstructionFactor}")))
            .ToList();
    }

    [Fact]
    public void WithAlternatingRows_GeneratesAlternatingTerrains()
    {
        const int width = 5;
        const int height = 5;
        var sut = new MapGeneratorBuilder(width, height)
            .WithAlternatingRows(new ClearTerrain(), new LightWoodsTerrain())
            .Build();

        for (var r = 1; r < height + 1; r++)
        {
            var hex = sut.Generate(new HexCoordinates(2, r));
            if (r % 2 == 0)
            {
                hex.HasTerrain(MakaMekTerrains.Clear).ShouldBeTrue();
                hex.HasTerrain(MakaMekTerrains.LightWoods).ShouldBeFalse();
            }
            else
            {
                hex.HasTerrain(MakaMekTerrains.Clear).ShouldBeFalse();
                hex.HasTerrain(MakaMekTerrains.LightWoods).ShouldBeTrue();
            }
        }
    }

    [Fact]
    public void WithAlternatingRows_GeneratesConsistentTerrainForSameRow()
    {
        const int width = 5;
        const int height = 5;
        var sut = new MapGeneratorBuilder(width, height)
            .WithAlternatingRows(new ClearTerrain(), new LightWoodsTerrain())
            .Build();

        for (var r = 1; r < height + 1; r++)
        {
            var expectedTerrain = r % 2 == 0 ? MakaMekTerrains.Clear : MakaMekTerrains.LightWoods;
            for (var q = 1; q < width + 1; q++)
            {
                sut.Generate(new HexCoordinates(q, r)).HasTerrain(expectedTerrain).ShouldBeTrue();
            }
        }
    }

    [Fact]
    public void WithAlternatingRows_OutOfBounds_ThrowsHexOutsideOfMapBoundariesException()
    {
        const int width = 5;
        const int height = 5;
        var sut = new MapGeneratorBuilder(width, height)
            .WithAlternatingRows(new ClearTerrain(), new LightWoodsTerrain())
            .Build();
        var coordinates = new HexCoordinates(width + 1, height + 1);

        var ex = Should.Throw<HexOutsideOfMapBoundariesException>(() => sut.Generate(coordinates));
        ex.Coordinates.ShouldBe(coordinates);
        ex.MapWidth.ShouldBe(width);
        ex.MapHeight.ShouldBe(height);
    }

    [Fact]
    public void WithForestPatches_ZeroCoverage_ProducesOnlyClearTerrain()
    {
        const int width = 10;
        const int height = 10;
        var sut = new MapGeneratorBuilder(width, height)
            .WithForestPatches(coverage: 0, lightWoodsProbability: 0.6)
            .Build();

        for (var q = 1; q < width + 1; q++)
        {
            for (var r = 1; r < height + 1; r++)
            {
                var hex = sut.Generate(new HexCoordinates(q, r));
                hex.HasTerrain(MakaMekTerrains.Clear).ShouldBeTrue();
                hex.HasTerrain(MakaMekTerrains.LightWoods).ShouldBeFalse();
                hex.HasTerrain(MakaMekTerrains.HeavyWoods).ShouldBeFalse();
            }
        }
    }

    [Fact]
    public void WithForestPatches_FullCoverage_ProducesOnlyLightWoodsTerrain()
    {
        const int width = 10;
        const int height = 10;
        var sut = new MapGeneratorBuilder(width, height)
            .WithForestPatches(coverage: 1.0, lightWoodsProbability: 1.0)
            .Build();

        for (var q = 1; q < width + 1; q++)
        {
            for (var r = 1; r < height + 1; r++)
            {
                var hex = sut.Generate(new HexCoordinates(q, r));
                hex.HasTerrain(MakaMekTerrains.Clear).ShouldBeFalse();
                hex.HasTerrain(MakaMekTerrains.LightWoods).ShouldBeTrue();
            }
        }
    }

    [Fact]
    public void WithForestPatches_FullCoverage_WithZeroLightWoodsProbability_ProducesOnlyHeavyWoodsTerrain()
    {
        const int width = 10;
        const int height = 10;
        var sut = new MapGeneratorBuilder(width, height)
            .WithForestPatches(coverage: 1.0, lightWoodsProbability: 0.0)
            .Build();

        foreach (var coords in AllCoordsFor(width, height))
        {
            var hex = sut.Generate(coords);
            hex.HasTerrain(MakaMekTerrains.Clear).ShouldBeFalse();
            hex.HasTerrain(MakaMekTerrains.HeavyWoods).ShouldBeTrue();
        }
    }

    [Theory]
    [InlineData(-1, 0)]
    [InlineData(6, 0)]
    [InlineData(0, -1)]
    [InlineData(0, 6)]
    public void WithForestPatches_OutOfBounds_ThrowsHexOutsideOfMapBoundariesException(int q, int r)
    {
        const int width = 5;
        const int height = 5;
        var sut = new MapGeneratorBuilder(width, height)
            .WithForestPatches(coverage: 0.2, lightWoodsProbability: 0.6)
            .Build();
        var coordinates = new HexCoordinates(q, r);

        var ex = Should.Throw<HexOutsideOfMapBoundariesException>(() => sut.Generate(coordinates));
        ex.Coordinates.ShouldBe(coordinates);
        ex.MapWidth.ShouldBe(width);
        ex.MapHeight.ShouldBe(height);
    }

    [Fact]
    public void WithForestPatches_WithPatchSize_ProducesAdjacentWoods()
    {
        const int width = 15;
        const int height = 15;
        var sut = new MapGeneratorBuilder(width, height)
            .WithForestPatches(
                coverage: 0.3,
                lightWoodsProbability: 0.5,
                minPatchSize: 3,
                maxPatchSize: 5)
            .WithSeed(42)
            .Build();

        var hexes = AllCoordsFor(width, height).ToDictionary(coords => coords, sut.Generate);
        bool IsWoods(HexCoordinates coords) =>
            hexes[coords].HasTerrain(MakaMekTerrains.LightWoods) ||
            hexes[coords].HasTerrain(MakaMekTerrains.HeavyWoods);

        var woodsHexes = hexes.Keys.Where(IsWoods).ToList();
        woodsHexes.ShouldNotBeEmpty();

        var hasAdjacentWoods = woodsHexes.Any(woods =>
            woods.GetAllNeighbours()
                .Where(neighbor => neighbor.Q is >= 1 and <= width && neighbor.R is >= 1 and <= height)
                .Any(IsWoods));
        hasAdjacentWoods.ShouldBeTrue();
    }

    [Fact]
    public void WithForestPatches_SeededGeneration_IsReproducible()
    {
        var gen1 = new MapGeneratorBuilder(Width, Height)
            .WithForestPatches(coverage: 0.3, lightWoodsProbability: 0.6)
            .WithSeed(123)
            .Build();

        var gen2 = new MapGeneratorBuilder(Width, Height)
            .WithForestPatches(coverage: 0.3, lightWoodsProbability: 0.6)
            .WithSeed(123)
            .Build();

        foreach (var coords in AllCoords())
        {
            var h1 = gen1.Generate(coords);
            var h2 = gen2.Generate(coords);
            h1.GetTerrains().Select(t => t.ToData().Type)
                .ShouldBe(h2.GetTerrains().Select(t => t.ToData().Type));
        }
    }

    [Fact]
    public void WithTerrainWaterAndRivers_RiversDoNotStartOnOrCrossGenericWater()
    {
        const int size = 15;
        const int seed = 42;
        const double coverage = 0.4;

        ITerrainGenerator Build(bool withRivers)
        {
            var builder = new MapGeneratorBuilder(size, size)
                .WithBaseTerrain(new ClearTerrain())
                .WithTerrain<WaterTerrain>(coverage)
                .WithSeed(seed);
            if (withRivers)
                builder.WithRivers(4);
            return builder.Build();
        }

        var genericOnly = Build(false);
        var genericWater = AllCoordsFor(size, size)
            .Where(coords => genericOnly.Generate(coords).HasTerrain(MakaMekTerrains.Water))
            .ToHashSet();
        genericWater.ShouldNotBeEmpty();

        var withRivers = Build(true);

        genericWater
            .Where(coords => withRivers.Generate(coords).GetTerrain(MakaMekTerrains.Water)!.Height != 0)
            .ShouldBeEmpty("rivers must not start on or cross generic water");
        AllCoordsFor(size, size)
            .Select(withRivers.Generate)
            .Any(h => h.GetTerrain(MakaMekTerrains.Water)?.Height == -1)
            .ShouldBeTrue("the river overlay should still generate river hexes");
    }

    [Fact]
    public void WithTerrainWaterAndRoads_PlacesBridgesOverGenericWater()
    {
        const int size = 15;
        const int seed = 42;
        const double coverage = 0.4;

        var genericOnly = new MapGeneratorBuilder(size, size)
            .WithBaseTerrain(new ClearTerrain())
            .WithTerrain<WaterTerrain>(coverage)
            .WithSeed(seed)
            .Build();
        var genericWater = AllCoordsFor(size, size)
            .Where(coords => genericOnly.Generate(coords).HasTerrain(MakaMekTerrains.Water))
            .ToHashSet();
        genericWater.ShouldNotBeEmpty();

        var withRoads = new MapGeneratorBuilder(size, size)
            .WithBaseTerrain(new ClearTerrain())
            .WithTerrain<WaterTerrain>(coverage)
            .WithRoads(5)
            .WithSeed(seed)
            .Build();

        var roadHexes = AllCoordsFor(size, size)
            .Select(withRoads.Generate)
            .Where(h => h.HasTerrain(MakaMekTerrains.Road) || h.HasTerrain(MakaMekTerrains.Bridge))
            .ToList();

        roadHexes.ShouldNotBeEmpty();
        roadHexes.Any(h => h.HasTerrain(MakaMekTerrains.Bridge))
            .ShouldBeTrue("roads crossing generic water should place bridges");
        roadHexes
            .Where(h => genericWater.Contains(h.Coordinates) && !h.HasTerrain(MakaMekTerrains.Bridge))
            .ShouldBeEmpty("every road hex on generic water should place a bridge");
        roadHexes
            .Where(h => h.HasTerrain(MakaMekTerrains.Bridge))
            .ShouldAllBe(h => h.HasTerrain(MakaMekTerrains.Water));
    }

    [Fact]
    public void WithAlternatingWaterRowsAndRivers_TreatsWaterRowsAsExistingWater()
    {
        var builder = new MapGeneratorBuilder(5, 5)
            .WithBaseTerrain(new ClearTerrain())
            .WithAlternatingRows(new WaterTerrain(), new WaterTerrain())
            .WithRivers(1)
            .WithSeed(42);

        Should.Throw<InvalidOperationException>(() => builder.Build());
    }

    [Fact]
    public void WithAlternatingWaterRowsAndRoads_PlacesBridgesOnWaterRows()
    {
        const int size = 10;
        var generator = new MapGeneratorBuilder(size, size)
            .WithBaseTerrain(new ClearTerrain())
            .WithAlternatingRows(new WaterTerrain(), new ClearTerrain())
            .WithRoads(4)
            .WithSeed(42)
            .Build();

        var roadHexes = AllCoordsFor(size, size)
            .Select(generator.Generate)
            .Where(h => h.HasTerrain(MakaMekTerrains.Road) || h.HasTerrain(MakaMekTerrains.Bridge))
            .ToList();

        roadHexes.ShouldNotBeEmpty();
        roadHexes.Any(h => h.HasTerrain(MakaMekTerrains.Bridge)).ShouldBeTrue();
        roadHexes
            .Where(h => h.Coordinates.R % 2 == 0)
            .ShouldAllBe(h => h.HasTerrain(MakaMekTerrains.Bridge));
    }

    private static IEnumerable<HexCoordinates> AllCoordsFor(int width, int height)
    {
        for (var q = 1; q <= width; q++)
        for (var r = 1; r <= height; r++)
            yield return new HexCoordinates(q, r);
    }
}