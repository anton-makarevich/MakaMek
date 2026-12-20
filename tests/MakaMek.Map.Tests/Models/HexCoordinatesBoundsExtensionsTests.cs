using Sanet.MakaMek.Map.Models;
using Shouldly;

namespace Sanet.MakaMek.Map.Tests.Models;

public class HexCoordinatesBoundsExtensionsTests
{
    [Theory]
    [InlineData(1, 1, true)]
    [InlineData(3, 2, true)]
    [InlineData(0, 1, false)]
    [InlineData(4, 1, false)]
    [InlineData(1, 0, false)]
    [InlineData(1, 3, false)]
    [InlineData(-1, 1, false)]
    [InlineData(1, -1, false)]
    public void IsWithinBounds_UsesOneBasedBounds(int q, int r, bool expected)
    {
        new HexCoordinates(q, r).IsWithinBounds(3, 2).ShouldBe(expected);
    }

    [Fact]
    public void IsWithinBounds_WithNonPositiveDimensions_ReturnsFalse()
    {
        new HexCoordinates(1, 1).IsWithinBounds(0, 0).ShouldBeFalse();
        new HexCoordinates(1, 1).IsWithinBounds(-1, 2).ShouldBeFalse();
        new HexCoordinates(1, 1).IsWithinBounds(2, -1).ShouldBeFalse();
    }
}
