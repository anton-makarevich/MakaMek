using Sanet.MakaMek.Map.Models;

namespace Sanet.MakaMek.Map.Generators;

/// <summary>
/// Shared setup and helpers for generators that grow terrain paths inward from a random map edge.
/// </summary>
public abstract class PathGeneratorBase
{
    private readonly PathWalker _pathWalker;

    protected int Width { get; }
    protected int Height { get; }
    protected Random Random { get; }
    protected HashSet<HexCoordinates>? ExistingWaterHexes { get; }
    protected Func<HexCoordinates, int>? LevelLookup { get; }

    protected PathGeneratorBase(
        int width,
        int height,
        Random? random = null,
        HashSet<HexCoordinates>? existingWaterHexes = null,
        Func<HexCoordinates, int>? levelLookup = null)
    {
        MapDimensionValidator.Validate(width, height);

        Width = width;
        Height = height;
        Random = random ?? new Random();
        ExistingWaterHexes = existingWaterHexes;
        LevelLookup = levelLookup;
        _pathWalker = new PathWalker(width, height);
    }

    protected static Dictionary<HexCoordinates, int> GeneratePaths(
        int count,
        string countParamName,
        string pathName,
        Func<Dictionary<HexCoordinates, int>, IEnumerable<HexCoordinates>> generateSingle)
    {
        if (count < 0)
            throw new ArgumentOutOfRangeException(countParamName, $"{pathName} count must be non-negative.");

        var result = new Dictionary<HexCoordinates, int>();

        for (var i = 0; i < count; i++)
        {
            var path = generateSingle(result);
            foreach (var hex in path)
                result[hex] = 0;
        }

        return result;
    }

    protected HexCoordinates PickRandomEdgeStart(string pathName, Func<HexCoordinates, bool>? isExcluded = null)
    {
        var edgeHexes = new List<HexCoordinates>();

        for (var q = 1; q <= Width; q++)
        {
            edgeHexes.Add(new HexCoordinates(q, 1));
        }

        if (Height > 1)
        {
            for (var q = 1; q <= Width; q++)
            {
                edgeHexes.Add(new HexCoordinates(q, Height));
            }
        }

        for (var r = 2; r < Height; r++)
        {
            edgeHexes.Add(new HexCoordinates(1, r));
        }

        if (Width > 1)
        {
            for (var r = 2; r < Height; r++)
            {
                edgeHexes.Add(new HexCoordinates(Width, r));
            }
        }

        if (ExistingWaterHexes is { Count: > 0 })
            edgeHexes.RemoveAll(ExistingWaterHexes.Contains);

        if (isExcluded is not null)
            edgeHexes.RemoveAll(coordinate => isExcluded(coordinate));

        if (edgeHexes.Count == 0)
            throw new InvalidOperationException(
                $"No valid edge hexes available for {pathName.ToLowerInvariant()} generation (all edges are water).");

        return edgeHexes[Random.Next(edgeHexes.Count)];
    }

    protected HexCoordinates GetCenterHexCoordinate()
    {
        return new HexCoordinates((Width + 1) / 2, (Height + 1) / 2);
    }

    protected bool IsOnMap(HexCoordinates coordinates)
    {
        return _pathWalker.IsOnMap(coordinates);
    }

    protected HashSet<HexCoordinates> Flood(
        HexCoordinates start,
        Func<HexCoordinates, HexCoordinates, bool> tryEnter)
    {
        return _pathWalker.Flood(start, tryEnter);
    }
}
