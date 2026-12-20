using Sanet.MakaMek.Map.Exceptions;
using Sanet.MakaMek.Map.Generators;
using Sanet.MakaMek.Map.Models;
using Sanet.MakaMek.Map.Models.Terrains;
using Shouldly;

namespace Sanet.MakaMek.Map.Tests.Generators;

public class AlternatingRowsGeneratorTests
{
    [Fact]
    public void GeneratesAlternatingTerrains()
    {
        // Arrange
        const int width = 5;
        const int height = 5;
        var evenTerrain = new ClearTerrain();
        var oddTerrain = new LightWoodsTerrain();
        var generator = new AlternatingRowsGenerator(width, height, evenTerrain, oddTerrain);

        // Act & Assert
        for (var r = 1; r < height+1; r++)
        {
            var hex = generator.Generate(new HexCoordinates(2, r));
            if (r % 2 == 0)
            {
                hex.HasTerrain(MakaMekTerrains.Clear).ShouldBeTrue();
                hex.HasTerrain((MakaMekTerrains.LightWoods)).ShouldBeFalse();
            }
            else
            {
                hex.HasTerrain(MakaMekTerrains.Clear).ShouldBeFalse();
                hex.HasTerrain((MakaMekTerrains.LightWoods)).ShouldBeTrue();
            }
        }
    }

    [Theory]
    [InlineData(0, 1)]
    [InlineData(6, 1)]
    [InlineData(1, 0)]
    [InlineData(1, 6)]
    public void OutOfBounds_ShouldThrow(int q, int r)
    {
        // Arrange
        const int width = 5;
        const int height = 5;
        var evenTerrain = new ClearTerrain();
        var oddTerrain = new LightWoodsTerrain();
        var generator = new AlternatingRowsGenerator(width, height, evenTerrain, oddTerrain);
        var coordinates = new HexCoordinates(q, r);

        // Act & Assert
        var ex = Should.Throw<HexOutsideOfMapBoundariesException>(() => generator.Generate(coordinates));
        ex.Coordinates.ShouldBe(coordinates);
        ex.MapWidth.ShouldBe(width);
        ex.MapHeight.ShouldBe(height);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void Constructor_WithWidthLessThan1_ThrowsArgumentOutOfRangeException(int width)
    {
        var ex = Should.Throw<ArgumentOutOfRangeException>(() =>
            new AlternatingRowsGenerator(width, 5, new ClearTerrain(), new LightWoodsTerrain()));

        ex.ParamName.ShouldBe("width");
        ex.Message.ShouldStartWith("Width must be at least 1.");
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void Constructor_WithHeightLessThan1_ThrowsArgumentOutOfRangeException(int height)
    {
        var ex = Should.Throw<ArgumentOutOfRangeException>(() =>
            new AlternatingRowsGenerator(5, height, new ClearTerrain(), new LightWoodsTerrain()));

        ex.ParamName.ShouldBe("height");
        ex.Message.ShouldStartWith("Height must be at least 1.");
    }

    [Fact]
    public void GeneratesConsistentTerrainForSameRow()
    {
        // Arrange
        const int width = 5;
        const int height = 5;
        var evenTerrain = new ClearTerrain();
        var oddTerrain = new LightWoodsTerrain();
        var generator = new AlternatingRowsGenerator(width, height, evenTerrain, oddTerrain);

        // Act & Assert
        for (var r = 1; r < height+1; r++)
        {
            var expectedTerrain = r % 2 == 0 ? MakaMekTerrains.Clear : MakaMekTerrains.LightWoods;

            // Check all hexes in the same row have the same terrain
            for (var q = 1; q < width+1; q++)
            {
                var hex = generator.Generate(new HexCoordinates(q, r));
                hex.HasTerrain(expectedTerrain).ShouldBeTrue();
            }
        }
    }
}
