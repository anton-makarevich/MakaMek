using Sanet.MakaMek.Map.Models;
using Shouldly;

namespace Sanet.MakaMek.Map.Tests.Models;

public class LineOfSightCacheTests
{
    [Fact]
    public void TryGetPath_NoCache_ReturnsFalse()
    {
        // Arrange
        var cache = new LineOfSightCache();
        var from = new HexCoordinates(1, 1);
        var to = new HexCoordinates(3, 3);

        // Act
        var result = cache.TryGetPath(from, to, out var path);

        // Assert
        result.ShouldBeFalse();
        path.ShouldBeNull();
    }

    [Fact]
    public void TryGetPath_DirectPath_ReturnsTrue()
    {
        // Arrange
        var cache = new LineOfSightCache();
        var from = new HexCoordinates(1, 1);
        var to = new HexCoordinates(3, 3);
        var expectedPath = new List<HexCoordinates> 
        { 
            new(1, 1), 
            new(2, 2), 
            new(3, 3) 
        };
        cache.AddPath(from, to, expectedPath);

        // Act
        var result = cache.TryGetPath(from, to, out var path);

        // Assert
        result.ShouldBeTrue();
        path.ShouldBe(expectedPath);
    }

    [Fact]
    public void TryGetPath_ReversedPath_ReturnsReversedList()
    {
        // Arrange
        var cache = new LineOfSightCache();
        var from = new HexCoordinates(1, 1);
        var to = new HexCoordinates(3, 3);
        var originalPath = new List<HexCoordinates> 
        { 
            new(1, 1), 
            new(2, 2), 
            new(3, 3) 
        };
        cache.AddPath(from, to, originalPath);

        // Act
        var result = cache.TryGetPath(to, from, out var path);

        // Assert
        result.ShouldBeTrue();
        path.ShouldNotBeNull();
        path.Count.ShouldBe(3);
        path[0].ShouldBe(new HexCoordinates(3, 3));
        path[1].ShouldBe(new HexCoordinates(2, 2));
        path[2].ShouldBe(new HexCoordinates(1, 1));
    }

    [Fact]
    public void TryGetPath_ContextMismatch_ReturnsFalse()
    {
        // Arrange
        var cache = new LineOfSightCache();
        var from = new HexCoordinates(1, 1);
        var to = new HexCoordinates(3, 3);
        var path = new List<HexCoordinates> { new(1, 1), new(2, 2), new(3, 3) };
        cache.AddPath(from, to, path, attackerLosLevel: 2, targetLosLevel: 5, isHeightlessQuery: false);

        // Act & Assert
        cache.TryGetPath(from, to, out _, attackerLosLevel: 4, targetLosLevel: 5, isHeightlessQuery: false)
            .ShouldBeFalse();
        cache.TryGetPath(from, to, out _, attackerLosLevel: 2, targetLosLevel: 5, isHeightlessQuery: true)
            .ShouldBeFalse();
        cache.TryGetPath(to, from, out var reversed, attackerLosLevel: 5, targetLosLevel: 2, isHeightlessQuery: false)
            .ShouldBeTrue();
        reversed.ShouldBe([new(3, 3), new(2, 2), new(1, 1)]);
    }

    [Fact]
    public void Clear_RemovesAllPaths()
    {
        // Arrange
        var cache = new LineOfSightCache();
        var from = new HexCoordinates(1, 1);
        var to = new HexCoordinates(3, 3);
        var path = new List<HexCoordinates> { new(1, 1), new(2, 2), new(3, 3) };
        cache.AddPath(from, to, path);

        // Act
        cache.Clear();

        // Assert
        cache.TryGetPath(from, to, out _).ShouldBeFalse();
        cache.TryGetPath(to, from, out _).ShouldBeFalse();
    }

    [Fact]
    public void Invalidate_RemovesPathsContainingCoordinate_AndKeepsOthers()
    {
        var cache = new LineOfSightCache();
        var affectedFrom = new HexCoordinates(1, 1);
        var affectedTo = new HexCoordinates(3, 3);
        var affectedPath = new List<HexCoordinates> { new(1, 1), new(2, 2), new(3, 3) };
        cache.AddPath(affectedFrom, affectedTo, affectedPath);
        var otherFrom = new HexCoordinates(1, 5);
        var otherTo = new HexCoordinates(3, 5);
        var otherPath = new List<HexCoordinates> { new(1, 5), new(2, 5), new(3, 5) };
        cache.AddPath(otherFrom, otherTo, otherPath);

        cache.Invalidate(new HexCoordinates(2, 2));

        cache.TryGetPath(affectedFrom, affectedTo, out _).ShouldBeFalse();
        cache.TryGetPath(otherFrom, otherTo, out var remainingPath).ShouldBeTrue();
        remainingPath.ShouldBe(otherPath);
    }

    [Fact]
    public void Invalidate_RemovesPathsWithCoordinateAsEndpoint()
    {
        var cache = new LineOfSightCache();
        var from = new HexCoordinates(1, 1);
        var to = new HexCoordinates(3, 3);
        var path = new List<HexCoordinates> { new(1, 1), new(2, 2), new(3, 3) };
        cache.AddPath(from, to, path);

        cache.Invalidate(from);

        cache.TryGetPath(from, to, out _).ShouldBeFalse();
        cache.TryGetPath(to, from, out _).ShouldBeFalse();
    }
}
