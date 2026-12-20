using System.Reactive;
using System.Reactive.Linq;
using System.Reactive.Subjects;
using Sanet.MakaMek.Map.Data;
using Sanet.MakaMek.Map.Models.MovementCosts;
using Sanet.MakaMek.Map.Models.Terrains;

namespace Sanet.MakaMek.Map.Models;

/// <summary>
/// Represents a single hex on the game map
/// </summary>
public class Hex : IDisposable
{
    public HexCoordinates Coordinates { get; }
    private int _level;
    private readonly Dictionary<MakaMekTerrains, Terrain> _terrains = [];
    private readonly Subject<Unit> _terrainsSubject = new();
    private readonly Subject<Unit> _levelSubject = new();
    private bool _disposed;

    public int Level
    {
        get => _level;
        internal set
        {
            if (_level == value) return;
            _level = value;
            if (!_disposed)
                _levelSubject.OnNext(default);
        }
    }

    /// <summary>
    /// The biome identifier for this hex, inherited from the map when added to a battle map
    /// </summary>
    public string Biome { get; internal set; } = string.Empty;

    public Hex(HexCoordinates coordinates, int level = 0)
    {
        Coordinates = coordinates;
        _level = level;
    }

    /// <summary>
    /// Observable that emits when terrain collection changes
    /// </summary>
    public IObservable<Unit> TerrainsChanged => _terrainsSubject.AsObservable();

    /// <summary>
    /// Observable that emits when the hex level changes
    /// </summary>
    public IObservable<Unit> LevelChanged => _levelSubject.AsObservable();

    public void AddTerrain(Terrain terrain)
    {
        if (_disposed) return;
        _terrains[terrain.Id] = terrain;
        _terrainsSubject.OnNext(default);
    }

    public void RemoveTerrain(MakaMekTerrains terrainId)
    {
        if (_disposed) return;
        if (_terrains.Remove(terrainId))
            _terrainsSubject.OnNext(default);
    }
    
    public void ReplaceTerrains(List<Terrain> terrains)
    {
        if (_disposed) return;
        _terrains.Clear();
        foreach (var terrain in terrains)
        {
            _terrains[terrain.Id] = terrain;
        }
        _terrainsSubject.OnNext(default);
    }

    public bool HasTerrain(MakaMekTerrains terrainId) => _terrains.ContainsKey(terrainId);

    public Terrain? GetTerrain(MakaMekTerrains terrainId) =>
        _terrains.GetValueOrDefault(terrainId);

    public IEnumerable<Terrain> GetTerrains() => _terrains.Values;

    public int GetCeiling()
    {
        var maxTerrainHeight = _terrains.Count != 0
            ? _terrains.Values.Max(t => t.Height) 
            : 0;
        return Level + maxTerrainHeight;
    }

    /// <summary>
    /// Gets the movement costs for entering this hex from another hex,
    /// considering road/paved connections. Returns both the hex entry cost
    /// and the additional terrain-specific cost.
    /// </summary>
    public IEnumerable<MovementCost> GetEnterMovementCost(Hex fromHex, HexSurface fromSurface, HexSurface toSurface)
    {
        return GetEnterMovementCostList(fromHex, fromSurface, toSurface);
    }

    /// <summary>
    /// List-returning form of <see cref="GetEnterMovementCost"/> for callers inside the assembly
    /// that need the materialised breakdown. Kept internal so the public signature stays
    /// binary-compatible for package consumers.
    /// </summary>
    internal IReadOnlyList<MovementCost> GetEnterMovementCostList(Hex fromHex, HexSurface fromSurface, HexSurface toSurface)
    {
        var hexEntry = new HexEnterMovementCost { Value = 1 };

        var toRoad = this.GetRoadSurfaceTerrain(toSurface);

        if (fromHex.GetRoadSurfaceTerrain(fromSurface) is not null && toRoad is not null)
        {
            // Road-to-road: total cost = 1 (entry only, no additional terrain cost)
            var terrainCost = new TerrainMovementCost
            {
                TerrainId = toRoad.Id, Value = toRoad.MovementCost, Depth = this.GetWaterDepth()
            };
            return [hexEntry, terrainCost];
        }

        var terrainCosts = _terrains.Values
            .Where(t => t.AppliesToSurface(toSurface))
            .Select(t => new TerrainMovementCost
            {
                TerrainId = t.Id,
                Value = t.MovementCost,
                Depth = this.GetWaterDepth()
            }).ToList();

        return [hexEntry, ..terrainCosts];
    }

    /// <summary>
    /// Gets the level difference between this hex and another hex
    /// </summary>
    /// <param name="hex">The other hex to compare with</param>
    /// <returns>The difference in levels (this.Level - hex.Level)</returns>
    public int GetLevelDifference(Hex hex)
    {
        return Level - hex.Level;
    }

    public HexData ToData()
    {
        return new HexData
        {
            Coordinates = Coordinates.ToData(),
            Terrains = [.. GetTerrains().Select(t => t.ToData())],
            Level = Level
        };
    }

    /// <summary>
    /// Disposes the Hex and completes the observable subject
    /// </summary>
    public void Dispose()
    {
        if (_disposed) return;
        _terrainsSubject.OnCompleted();
        _terrainsSubject.Dispose();
        _levelSubject.OnCompleted();
        _levelSubject.Dispose();
        _disposed = true;
        GC.SuppressFinalize(this);
    }
}