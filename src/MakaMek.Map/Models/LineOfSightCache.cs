using System.Collections.Concurrent;

namespace Sanet.MakaMek.Map.Models;

/// <summary>
/// Represents a cached line of sight path between two hexes.
/// The path is stored in one direction but can be reversed when needed.
/// </summary>
public class LineOfSightCache
{
    private readonly ConcurrentDictionary<(HexCoordinates from, HexCoordinates to, int attackerLosLevel, int targetLosLevel, bool isHeightlessQuery), List<HexCoordinates>> _cache = new();

    public void AddPath(
        HexCoordinates from,
        HexCoordinates to,
        List<HexCoordinates> path,
        int attackerLosLevel = 0,
        int targetLosLevel = 0,
        bool isHeightlessQuery = false)
    {
        _cache[(from, to, attackerLosLevel, targetLosLevel, isHeightlessQuery)] = path;
    }

    public bool TryGetPath(
        HexCoordinates from,
        HexCoordinates to,
        out List<HexCoordinates>? path,
        int attackerLosLevel = 0,
        int targetLosLevel = 0,
        bool isHeightlessQuery = false)
    {
        // Try to get a direct path
        if (_cache.TryGetValue((from, to, attackerLosLevel, targetLosLevel, isHeightlessQuery), out var directPath))
        {
            path = [.. directPath];
            return true;
        }

        // Try to get a reversed path
        if (_cache.TryGetValue((to, from, targetLosLevel, attackerLosLevel, isHeightlessQuery), out var reversedPath))
        {
            path = [.. reversedPath];
            path.Reverse();
            return true;
        }

        path = null;
        return false;
    }

    public void Invalidate(HexCoordinates coordinate)
    {
        foreach (var (key, path) in _cache)
        {
            if (key.from == coordinate || key.to == coordinate || path.Contains(coordinate))
                _cache.TryRemove(key, out _);
        }
    }

    public void Clear()
    {
        _cache.Clear();
    }
}
