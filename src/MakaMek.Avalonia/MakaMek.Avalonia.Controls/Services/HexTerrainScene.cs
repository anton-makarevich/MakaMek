using System.Reactive.Concurrency;
using System.Reactive.Disposables;
using System.Reactive.Linq;
using Sanet.MakaMek.Map.Data;
using Sanet.MakaMek.Map.Models;

namespace Sanet.MakaMek.Avalonia.Controls.Services;

/// <summary>
/// Owns the render data for a board and keeps it in step with the live hexes.
/// A board refresh replaces the data set, but entries whose hex is unchanged are reused,
/// so their subscriptions and the renderer caches that hang off them survive.
/// Terrain changes recompute only the affected hex and its neighbours and report the
/// coordinates that actually changed.
/// </summary>
public sealed class HexTerrainScene : IDisposable
{
    private readonly IScheduler _scheduler;
    private readonly Action _invalidate;
    private readonly Dictionary<HexCoordinates, HexRenderData> _hexData = [];
    private readonly Dictionary<HexCoordinates, IDisposable> _subscriptions = [];
    private readonly List<HexCoordinates> _sortedCoordinates = [];
    private Func<HexCoordinates, HexRenderData?>? _recreate;
    private bool _suspended;
    private bool _disposed;

    public HexTerrainScene(IScheduler scheduler, Action invalidate)
    {
        _scheduler = scheduler;
        _invalidate = invalidate;
    }

    /// <summary>Current render data, keyed by coordinates.</summary>
    public IReadOnlyDictionary<HexCoordinates, HexRenderData> HexData => _hexData;

    /// <summary>Coordinates in back-to-front draw order.</summary>
    public IReadOnlyList<HexCoordinates> SortedCoordinates => _sortedCoordinates;

    /// <summary>Raised when an entry was added or changed, including changes only visible through the live hex.</summary>
    public event Action<HexCoordinates>? HexUpdated;

    /// <summary>Raised when an entry was removed.</summary>
    public event Action<HexCoordinates>? HexRemoved;

    /// <summary>Raised when the highlights of an entry changed without a data change.</summary>
    public event Action<HexCoordinates>? HighlightsChanged;

    /// <summary>
    /// Replaces the data set. Entries for the same hex with the same edge/mask data are left
    /// untouched so their subscriptions remain in place. Vanished coordinates are removed.
    /// </summary>
    /// <param name="data">The complete render data for the board.</param>
    /// <param name="recreate">
    /// Rebuilds one entry from the live map. Used to refresh a hex and its neighbours when the
    /// hex reports a terrain change; pass null when the caller cannot rebuild entries.
    /// </param>
    public void SetHexData(IEnumerable<HexRenderData> data, Func<HexCoordinates, HexRenderData?>? recreate = null)
    {
        if (_disposed) return;
        _recreate = recreate;

        var incoming = new Dictionary<HexCoordinates, HexRenderData>();
        foreach (var item in data)
        {
            incoming[item.Hex.Coordinates] = item;
        }

        var changed = false;
        foreach (var coordinates in _hexData.Keys.Except(incoming.Keys).ToList())
        {
            Remove(coordinates);
            changed = true;
        }

        foreach (var (coordinates, item) in incoming)
        {
            if (_hexData.TryGetValue(coordinates, out var existing))
            {
                if (SameRenderData(existing, item)) continue;
                Update(coordinates, item);
            }
            else
            {
                Add(coordinates, item);
            }

            changed = true;
        }

        if (changed) _invalidate();
    }

    /// <summary>
    /// Replaces or inserts the supplied entries, even when the render data compares equal.
    /// Use this when the caller knows the hex state changed in a way the comparison cannot see.
    /// </summary>
    public void UpdateHexEntries(IEnumerable<HexRenderData> data)
    {
        if (_disposed) return;
        var changed = false;
        foreach (var item in data)
        {
            var coordinates = item.Hex.Coordinates;
            if (_hexData.ContainsKey(coordinates))
                Update(coordinates, item);
            else
                Add(coordinates, item);
            changed = true;
        }

        if (changed) _invalidate();
    }

    /// <summary>Removes entries whose coordinates are no longer on the board.</summary>
    public void RemoveHexEntries(IEnumerable<HexCoordinates> coordinates)
    {
        if (_disposed) return;
        var changed = false;
        foreach (var coordinate in coordinates.ToList())
        {
            if (!_hexData.ContainsKey(coordinate)) continue;
            Remove(coordinate);
            changed = true;
        }

        if (changed) _invalidate();
    }

    /// <summary>
    /// Drops every hex subscription without losing the data. Used when the renderer leaves the
    /// visual tree; <see cref="Resume"/> restores the subscriptions and refreshes stale entries.
    /// </summary>
    public void Suspend()
    {
        if (_disposed || _suspended) return;
        _suspended = true;
        DisposeSubscriptions();
    }

    /// <summary>
    /// Restores the subscriptions dropped by <see cref="Suspend"/> and recomputes the entries
    /// from the live map, because terrain may have changed while the renderer was detached.
    /// </summary>
    public void Resume()
    {
        if (_disposed || !_suspended) return;

        if (_recreate != null)
        {
            foreach (var coordinates in _hexData.Keys.ToList())
            {
                var fresh = _recreate(coordinates);
                if (fresh != null) Update(coordinates, fresh);
            }
        }

        _suspended = false;
        DisposeSubscriptions();
        foreach (var (coordinates, item) in _hexData)
        {
            _subscriptions[coordinates] = Subscribe(coordinates, item.Hex);
        }

        _invalidate();
    }

    private void Add(HexCoordinates coordinates, HexRenderData item)
    {
        _hexData[coordinates] = item;
        if (!_suspended) _subscriptions[coordinates] = Subscribe(coordinates, item.Hex);

        var index = _sortedCoordinates.BinarySearch(coordinates, HexRenderOrderComparer.Instance);
        if (index < 0) index = ~index;
        _sortedCoordinates.Insert(index, coordinates);

        HexUpdated?.Invoke(coordinates);
    }

    private void Update(HexCoordinates coordinates, HexRenderData item)
    {
        var previousHex = _hexData[coordinates].Hex;
        _hexData[coordinates] = item;

        if (!ReferenceEquals(previousHex, item.Hex))
        {
            if (_subscriptions.Remove(coordinates, out var subscription))
                subscription.Dispose();
            if (!_suspended) _subscriptions[coordinates] = Subscribe(coordinates, item.Hex);
        }

        HexUpdated?.Invoke(coordinates);
    }

    private void Remove(HexCoordinates coordinates)
    {
        _hexData.Remove(coordinates);
        if (_subscriptions.Remove(coordinates, out var subscription))
            subscription.Dispose();
        _sortedCoordinates.Remove(coordinates);
        HexRemoved?.Invoke(coordinates);
    }

    private IDisposable Subscribe(HexCoordinates coordinates, Hex hex)
    {
        var highlights = hex.HighlightsChanged
            .ObserveOn(_scheduler)
            .Subscribe(_ =>
            {
                HighlightsChanged?.Invoke(coordinates);
                _invalidate();
            });

        var terrains = hex.TerrainsChanged
            .ObserveOn(_scheduler)
            .Subscribe(_ => OnTerrainsChanged(coordinates));

        return new CompositeDisposable(highlights, terrains);
    }

    private void OnTerrainsChanged(HexCoordinates coordinates)
    {
        if (_recreate == null)
        {
            HexUpdated?.Invoke(coordinates);
            _invalidate();
            return;
        }

        if (_hexData.ContainsKey(coordinates) && _recreate(coordinates) is { } changed)
            Update(coordinates, changed);

        // A neighbour's elevation edge and road/water connectivity can change when this hex
        // changes, so refresh the six neighbours too and keep only the ones that differ.
        foreach (var neighbour in coordinates.GetAllNeighbours())
        {
            if (!_hexData.TryGetValue(neighbour, out var current)) continue;
            var fresh = _recreate(neighbour);
            if (fresh == null || SameRenderData(current, fresh)) continue;
            Update(neighbour, fresh);
        }

        _invalidate();
    }

    private void DisposeSubscriptions()
    {
        foreach (var subscription in _subscriptions.Values)
            subscription.Dispose();
        _subscriptions.Clear();
    }

    private static bool SameRenderData(HexRenderData first, HexRenderData second) =>
        ReferenceEquals(first.Hex, second.Hex)
        && Equals(first.WaterBitmask, second.WaterBitmask)
        && Equals(first.RoadBitmask, second.RoadBitmask)
        && first.Edges.SequenceEqual(second.Edges);

    /// <inheritdoc />
    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        DisposeSubscriptions();
        _hexData.Clear();
        _sortedCoordinates.Clear();
    }

    private sealed class HexRenderOrderComparer : IComparer<HexCoordinates>
    {
        public static readonly HexRenderOrderComparer Instance = new();

        public int Compare(HexCoordinates? x, HexCoordinates? y)
        {
            if (ReferenceEquals(x, y)) return 0;
            if (x is null) return -1;
            if (y is null) return 1;
            var vertical = x.V.CompareTo(y.V);
            return vertical != 0 ? vertical : x.H.CompareTo(y.H);
        }
    }
}
