using Sanet.MakaMek.Map.Models;

namespace Sanet.MakaMek.Map.Generators;

/// <summary>
/// Generates branching road networks that grow inward from a random map edge.
/// Unlike rivers (which follow a single meandering path), roads branch: at every
/// hex each of the six directions is rolled independently against a probability
/// that favors continuing straight, producing organic forks and junctions.
/// Roads cannot cross elevation changes greater than 1 level.
/// </summary>
public class RoadPathGenerator : PathGeneratorBase
{
    private const int StraightProbability = 85;
    private const int AdjacentProbability = 10;
    private const int OtherProbability = 5;
    private const int MaxPassableLevelDifference = 1;

    private readonly HashSet<HexCoordinates> _existingRoadHexes = [];

    public RoadPathGenerator(
        int width,
        int height,
        Random? random = null,
        HashSet<HexCoordinates>? existingWaterHexes = null,
        Func<HexCoordinates, int>? levelLookup = null)
        : base(width, height, random, existingWaterHexes, levelLookup)
    {
    }

    public Dictionary<HexCoordinates, int> GenerateRoads(int roadCount)
    {
        return GeneratePaths(roadCount, nameof(roadCount), "Road", _ => GenerateSingleRoad());
    }

    internal HashSet<HexCoordinates> GenerateSingleRoad()
    {
        var startHex = PickRandomEdgeStart("Road", _existingRoadHexes.Contains);
        _existingRoadHexes.Add(startHex);

        // Direction each hex was entered by; the next hex prefers continuing straight.
        var straightDirections = new Dictionary<HexCoordinates, HexDirection>
        {
            [startHex] = startHex.GetDirectionToward(GetCenterHexCoordinate(), Random)
        };

        return Flood(
            startHex,
            (current, candidate) => TryExtendRoad(current, candidate, straightDirections));
    }

    /// <summary>
    /// Decides whether the road branches into a candidate hex: it must be new, within the
    /// elevation limit, and win its per-direction probability roll.
    /// </summary>
    private bool TryExtendRoad(
        HexCoordinates current,
        HexCoordinates candidate,
        Dictionary<HexCoordinates, HexDirection> straightDirections)
    {
        if (_existingRoadHexes.Contains(candidate))
            return false;

        var hexLevel = LevelLookup?.Invoke(current);
        if (hexLevel != null && Math.Abs(LevelLookup!(candidate) - hexLevel.Value) > MaxPassableLevelDifference)
            return false;

        var direction = current.GetDirectionToNeighbour(candidate);
        var probability = GetProbabilityForDirection(direction, straightDirections[current]);
        if (Random.Next(100) >= probability)
            return false;

        _existingRoadHexes.Add(candidate);
        straightDirections[candidate] = direction;
        return true;
    }

    private static int GetProbabilityForDirection(HexDirection candidate, HexDirection straightDirection)
    {
        return straightDirection.ShortestRotationTo(candidate) switch
        {
            0 => StraightProbability,   // same direction
            1 => AdjacentProbability,   // one rotation away (±1)
            _ => OtherProbability       // two or three rotations away
        };
    }
}
