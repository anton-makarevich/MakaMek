using Sanet.MakaMek.Map.Exceptions;
using Sanet.MakaMek.Map.Generators;
using Sanet.MakaMek.Map.Models;
using Sanet.MakaMek.Map.Models.Terrains;
using Shouldly;

namespace Sanet.MakaMek.Map.Tests.Generators;

public class SingleTerrainGeneratorTests
{
    [Fact]
    public void GeneratesCorrectTerrain()
    {
        // Arrange
        const int width = 5;
        const int height = 5;
        var terrain = new ClearTerrain();
        var generator = new SingleTerrainGenerator(width, height, terrain);

        // Act
        var hex = generator.Generate(new HexCoordinates(2, 2));

        // Assert
        hex.HasTerrain(MakaMekTerrains.Clear).ShouldBeTrue();
    }

    [Theory]
    [InlineData(0, 1)]
    [InlineData(6, 1)]
    [InlineData(1, 0)]
    [InlineData(1, 6)]
    public void OutOfBounds_ThrowsException(int q, int r)
    {
        // Arrange
        const int width = 5;
        const int height = 5;
        var terrain = new ClearTerrain();
        var generator = new SingleTerrainGenerator(width, height, terrain);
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
            new SingleTerrainGenerator(width, 5, new ClearTerrain()));

        ex.ParamName.ShouldBe("width");
        ex.Message.ShouldStartWith("Width must be at least 1.");
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void Constructor_WithHeightLessThan1_ThrowsArgumentOutOfRangeException(int height)
    {
        var ex = Should.Throw<ArgumentOutOfRangeException>(() =>
            new SingleTerrainGenerator(5, height, new ClearTerrain()));

        ex.ParamName.ShouldBe("height");
        ex.Message.ShouldStartWith("Height must be at least 1.");
    }
}
