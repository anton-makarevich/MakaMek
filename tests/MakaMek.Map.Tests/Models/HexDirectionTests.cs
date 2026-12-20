using Sanet.MakaMek.Map.Models;
using Shouldly;

namespace Sanet.MakaMek.Map.Tests.Models;

public class HexDirectionTests
{
    [Theory]
    [InlineData(HexDirection.Top, HexDirection.Bottom)]
    [InlineData(HexDirection.TopRight, HexDirection.BottomLeft)]
    [InlineData(HexDirection.BottomRight, HexDirection.TopLeft)]
    [InlineData(HexDirection.Bottom, HexDirection.Top)]
    [InlineData(HexDirection.BottomLeft, HexDirection.TopRight)]
    [InlineData(HexDirection.TopLeft, HexDirection.BottomRight)]
    public void GetOppositeDirection_ReturnsCorrectOppositeDirection(HexDirection input, HexDirection expected)
    {
        // Act
        var result = input.GetOppositeDirection();

        // Assert
        result.ShouldBe(expected);
    }
    
    [Theory]
    [InlineData(HexDirection.Top, 0, HexDirection.Top)] // No rotation
    [InlineData(HexDirection.Top, 1, HexDirection.TopRight)] // Rotate 1 hexside clockwise
    [InlineData(HexDirection.Top, 2, HexDirection.BottomRight)] // Rotate 2 hexsides clockwise
    [InlineData(HexDirection.Top, 3, HexDirection.Bottom)] // Rotate 3 hexsides clockwise (opposite)
    [InlineData(HexDirection.Top, 4, HexDirection.BottomLeft)] // Rotate 4 hexsides clockwise
    [InlineData(HexDirection.Top, 5, HexDirection.TopLeft)] // Rotate 5 hexsides clockwise
    [InlineData(HexDirection.Top, 6, HexDirection.Top)] // Full rotation (back to original)
    [InlineData(HexDirection.TopRight, 2, HexDirection.Bottom)] // Starting from TopRight, rotate 2
    [InlineData(HexDirection.Bottom, 3, HexDirection.Top)] // Starting from Bottom, rotate 3
    [InlineData(HexDirection.Top, -1, HexDirection.TopLeft)] // Rotate 1 hexside counter-clockwise
    [InlineData(HexDirection.Top, -2, HexDirection.BottomLeft)] // Rotate 3 hexsides counter-clockwise
    [InlineData(HexDirection.Top, -3, HexDirection.Bottom)] // Starting from TopRight, rotate -2
    [InlineData(HexDirection.Top, -7, HexDirection.TopLeft)] // Should be the same as -1
    [InlineData(HexDirection.BottomRight, -12, HexDirection.BottomRight)] // Full multiple of 6 below -6
    [InlineData(HexDirection.Top, -13, HexDirection.TopLeft)] // Should be the same as -1
    [InlineData(HexDirection.Top, int.MinValue, HexDirection.BottomLeft)] // Extreme negative input
    [InlineData(HexDirection.Top, 7, HexDirection.TopRight)] // Should be the same as 1
    public void Rotate_ReturnsCorrectDirection(HexDirection startDirection, int hexsides, HexDirection expectedDirection)
    {
        // Act
        var result = startDirection.Rotate(hexsides);

        // Assert
        result.ShouldBe(expectedDirection);
    }
    
    [Theory]
    [InlineData(HexDirection.Top, HexDirection.Top, 0)]
    [InlineData(HexDirection.Top, HexDirection.TopRight, 1)]
    [InlineData(HexDirection.Top, HexDirection.BottomRight, 2)]
    [InlineData(HexDirection.Top, HexDirection.Bottom, 3)]
    [InlineData(HexDirection.Top, HexDirection.BottomLeft, 2)]
    [InlineData(HexDirection.Top, HexDirection.TopLeft, 1)]
    [InlineData(HexDirection.TopRight, HexDirection.Top, 1)]
    [InlineData(HexDirection.TopRight, HexDirection.Bottom, 2)]
    [InlineData(HexDirection.TopRight, HexDirection.BottomLeft, 3)]
    [InlineData(HexDirection.BottomRight, HexDirection.TopLeft, 3)]
    [InlineData(HexDirection.Bottom, HexDirection.Top, 3)]
    [InlineData(HexDirection.BottomLeft, HexDirection.Top, 2)]
    [InlineData(HexDirection.TopLeft, HexDirection.Top, 1)]
    public void ShortestRotationTo_ReturnsMinimumSidesBetweenDirections(
        HexDirection from, HexDirection to, int expected)
    {
        var result = from.ShortestRotationTo(to);

        result.ShouldBe(expected);
    }

    [Theory]
    [InlineData(HexDirection.Top, HexDirection.Top, 0)]
    [InlineData(HexDirection.Top, HexDirection.TopRight, 1)]
    [InlineData(HexDirection.Top, HexDirection.BottomRight, 2)]
    [InlineData(HexDirection.Top, HexDirection.Bottom, 3)]
    [InlineData(HexDirection.Top, HexDirection.BottomLeft, -2)]
    [InlineData(HexDirection.Top, HexDirection.TopLeft, -1)]
    [InlineData(HexDirection.TopLeft, HexDirection.Top, 1)]
    [InlineData(HexDirection.Bottom, HexDirection.TopLeft, 2)]
    public void SignedRotationTo_ReturnsShortestSignedSteps(
        HexDirection from, HexDirection to, int expected)
    {
        var result = from.SignedRotationTo(to);

        result.ShouldBe(expected);
    }

    [Theory]
    [InlineData(HexDirection.Top, 5, 4)]
    [InlineData(HexDirection.TopRight, 4, 3)]
    [InlineData(HexDirection.BottomRight, 3, 2)]
    [InlineData(HexDirection.Bottom, 2, 1)]
    [InlineData(HexDirection.BottomLeft, 1, 0)]
    [InlineData(HexDirection.TopLeft, 0, 5)]
    public void GetHexPointEdgeCornerIndices_ReturnsCornerPairForDirection(
        HexDirection direction, int expectedStartIndex, int expectedEndIndex)
    {
        var result = direction.GetHexPointEdgeCornerIndices();

        result.StartIndex.ShouldBe(expectedStartIndex);
        result.EndIndex.ShouldBe(expectedEndIndex);
    }

    [Fact]
    public void AllDirections_ContainsAllEnumValues()
    {
        // Arrange - Get all enum values dynamically
        var allEnumValues = Enum.GetValues<HexDirection>();
        
        // Act
        var allDirections = HexDirectionExtensions.AllDirections;
        
        // Assert - Verify the same count
        allDirections.Length.ShouldBe(allEnumValues.Length, 
            "AllDirections array should contain the same number of elements as the HexDirection enum");
        
        // Assert - Verify all enum values are present in AllDirections
        foreach (var enumValue in allEnumValues)
        {
            allDirections.ShouldContain(enumValue, 
                $"AllDirections should contain {enumValue}");
        }
        
        // Assert - Verify no duplicates in AllDirections
        allDirections.Distinct().Count().ShouldBe(allDirections.Length,
            "AllDirections should not contain duplicate values");
    }
}
