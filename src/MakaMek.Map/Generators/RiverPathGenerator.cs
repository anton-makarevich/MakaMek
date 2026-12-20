using Sanet.MakaMek.Map.Models;

namespace Sanet.MakaMek.Map.Generators;

public class RiverPathGenerator : PathGeneratorBase
{
    public RiverPathGenerator(
        int width,
        int height,
        Random? random = null,
        HashSet<HexCoordinates>? existingWaterHexes = null,
        Func<HexCoordinates, int>? levelLookup = null)
        : base(width, height, random, existingWaterHexes, levelLookup)
    {
    }

    public Dictionary<HexCoordinates, int> GenerateRivers(int riverCount)
    {
        return GeneratePaths(riverCount, nameof(riverCount), "River", GenerateSingleRiver);
    }

    internal List<HexCoordinates> GenerateSingleRiver(
        Dictionary<HexCoordinates, int> existingRivers)
    {
        var startHex = PickRandomEdgeStart("River", existingRivers.ContainsKey);
        var centerDirection = startHex.GetDirectionToward(GetCenterHexCoordinate(), Random);

        return new RiverWalk(this, existingRivers).Run(startHex, centerDirection);
    }

    /// <summary>
    /// Walks a single river chain from an edge start towards the map center. The previous direction
    /// is kept with the highest probability; otherwise the walk turns left or right. The chain stops
    /// at the map edge, at existing water or the same river, or when the elevation gradient reverses.
    /// </summary>
    private sealed class RiverWalk(RiverPathGenerator owner, Dictionary<HexCoordinates, int> existingRivers)
    {
        private readonly LevelFlowTracker _flow = new(owner.LevelLookup);
        private HexDirection? _currentDirection;

        public List<HexCoordinates> Run(HexCoordinates start, HexDirection centerDirection)
        {
            var river = new List<HexCoordinates> { start };
            var current = start;

            while (true)
            {
                var direction = ChooseDirection(centerDirection);
                var next = current.GetNeighbour(direction);

                if (!CanEnter(next, current, river))
                    break;

                river.Add(next);
                _currentDirection = direction;
                current = next;
            }

            return river;
        }

        private HexDirection ChooseDirection(HexDirection centerDirection)
        {
            if (_currentDirection is not { } direction)
                return centerDirection;

            var roll = owner.Random.NextDouble();
            return roll switch
            {
                < 0.5 => direction,
                < 0.75 => direction.Rotate(1),
                _ => direction.Rotate(-1)
            };
        }

        private bool CanEnter(HexCoordinates next, HexCoordinates current, List<HexCoordinates> river)
        {
            if (!owner.IsOnMap(next)) return false;
            if (owner.ExistingWaterHexes?.Contains(next) == true) return false;
            if (existingRivers.ContainsKey(next)) return false;
            if (river.Contains(next)) return false;

            return _flow.Allows(current, next);
        }
    }

    /// <summary>
    /// Keeps a river flowing in a single elevation direction: the first non-zero level change locks
    /// the flow sign, and a later reversal ends the river.
    /// </summary>
    private sealed class LevelFlowTracker(Func<HexCoordinates, int>? levelLookup)
    {
        private int? _lockedSign;

        public bool Allows(HexCoordinates from, HexCoordinates to)
        {
            if (levelLookup is null) return true;

            var delta = levelLookup(to) - levelLookup(from);
            if (delta == 0) return true;

            var sign = Math.Sign(delta);
            if (_lockedSign is null)
            {
                _lockedSign = sign;
                return true;
            }

            return sign == _lockedSign.Value;
        }
    }
}
