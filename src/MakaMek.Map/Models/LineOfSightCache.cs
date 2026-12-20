using System.Collections.Concurrent;

namespace Sanet.MakaMek.Map.Models;

/// <summary>
/// Represents a cached line of sight path between two hexes.
/// The path is stored in one direction but can be reversed when needed.
/// </summary>
public class LineOfSightCache
{
    private readonly ConcurrentDictionary<(HexCoordinates from, HexCoordinates target, int attackerLosLevel, int targetLosLevel, bool isHeightlessQuery), List<HexCoordinates>> _cache = new();

    public virtual void AddPath(
        HexCoordinates from,
        HexCoordinates target,
        List<HexCoordinates> path,
        int attackerLosLevel = 0,
        int targetLosLevel = 0,
        bool isHeightlessQuery = false)
    {
        _cache[(from, target, attackerLosLevel, targetLosLevel, isHeightlessQuery)] = path;
    }

    public virtual bool TryGetPath(
        HexCoordinates from,
        HexCoordinates target,
        out List<HexCoordinates>? path,
        int attackerLosLevel = 0,
        int targetLosLevel = 0,
        bool isHeightlessQuery = false)
    {
        // Try to get a direct path
        if (_cache.TryGetValue((from, target, attackerLosLevel, targetLosLevel, isHeightlessQuery), out var directPath))
        {
            path = [.. directPath];
            return true;
        }

        // Try to get a reversed path
        if (_cache.TryGetValue((target, from, targetLosLevel, attackerLosLevel, isHeightlessQuery), out var reversedPath))
        {
            path = [.. reversedPath];
            path.Reverse();
            return true;
        }

        path = null;
        return false;
    }

    public virtual void Invalidate(HexCoordinates coordinate)
    {
        foreach (var (key, path) in _cache)
        {
            if (key.from == coordinate || key.target == coordinate || path.Contains(coordinate))
                _cache.TryRemove(key, out _);
        }
    }

    public virtual void Clear()
    {
        _cache.Clear();
    }
}
