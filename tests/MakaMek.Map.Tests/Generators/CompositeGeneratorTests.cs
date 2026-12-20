using NSubstitute;
using Sanet.MakaMek.Map.Exceptions;
using Sanet.MakaMek.Map.Generators;
using Sanet.MakaMek.Map.Generators.Levels;
using Sanet.MakaMek.Map.Models;
using Sanet.MakaMek.Map.Models.Terrains;
using Shouldly;

namespace Sanet.MakaMek.Map.Tests.Generators;

public class CompositeGeneratorTests
{
    [Theory]
    [InlineData(0, 1)]   // Q < 1 (left of map)
    [InlineData(6, 1)]   // Q >= width + 1 (right of map)
    [InlineData(1, 0)]   // R < 1 (above map)
    [InlineData(1, 6)]   // R >= height + 1 (below map)
    public void Generate_WithOutOfBoundsCoordinates_ThrowsHexOutsideOfMapBoundariesException(int q, int r)
    {
        // Arrange
        const int width = 5;
        const int height = 5;
        var baseTerrain = new ClearTerrain();
        var levelProvider = Substitute.For<ILevelProvider>();
        var overlays = new List<(Dictionary<HexCoordinates, int>, Func<HexCoordinates, int, Random, Terrain>, bool)>();
        var random = new Random(42);
        var sut = new CompositeGenerator(width, height, baseTerrain, levelProvider, overlays, random);
        var coordinates = new HexCoordinates(q, r);

        // Act & Assert
        var ex = Should.Throw<HexOutsideOfMapBoundariesException>(() => sut.Generate(coordinates));
        ex.Coordinates.ShouldBe(coordinates);
        ex.MapWidth.ShouldBe(width);
        ex.MapHeight.ShouldBe(height);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void Constructor_WithWidthLessThan1_ThrowsArgumentOutOfRangeException(int width)
    {
        var ex = Should.Throw<ArgumentOutOfRangeException>(() => CreateSut(width, 5));

        ex.ParamName.ShouldBe("width");
        ex.Message.ShouldStartWith("Width must be at least 1.");
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void Constructor_WithHeightLessThan1_ThrowsArgumentOutOfRangeException(int height)
    {
        var ex = Should.Throw<ArgumentOutOfRangeException>(() => CreateSut(5, height));

        ex.ParamName.ShouldBe("height");
        ex.Message.ShouldStartWith("Height must be at least 1.");
    }

    private static CompositeGenerator CreateSut(int width, int height)
    {
        var levelProvider = Substitute.For<ILevelProvider>();
        var overlays = new List<(Dictionary<HexCoordinates, int>, Func<HexCoordinates, int, Random, Terrain>, bool)>();
        return new CompositeGenerator(width, height, new ClearTerrain(), levelProvider, overlays, new Random(42));
    }
}
