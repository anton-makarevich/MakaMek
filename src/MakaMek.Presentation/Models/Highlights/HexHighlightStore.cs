using System.Reactive.Linq;
using System.Reactive.Subjects;
using Sanet.MakaMek.Map.Models;

namespace Sanet.MakaMek.Presentation.Models.Highlights;

/// <summary>
/// Presentation-owned highlight overlay keyed by hex coordinates. Highlights are ephemeral UI state,
/// kept out of the gameplay map model. Mutations publish the coordinates that actually changed so a
/// renderer can invalidate just those hexes.
/// </summary>
public sealed class HexHighlightStore : IDisposable
{
    private readonly Dictionary<HexCoordinates, HashSet<IHexHighlightType>> _highlights = [];
    private readonly Subject<IReadOnlyCollection<HexCoordinates>> _changed = new();
    private bool _disposed;

    /// <summary>
    /// Emits the coordinates whose highlights changed in one mutation. Coordinates are emitted only
    /// when their highlight set actually changed.
    /// </summary>
    public IObservable<IReadOnlyCollection<HexCoordinates>> Changed => _changed.AsObservable();

    /// <summary>
    /// Coordinates that currently have at least one highlight.
    /// </summary>
    public IReadOnlyCollection<HexCoordinates> HighlightedCoordinates => [.. _highlights.Keys];

    /// <summary>
    /// Gets a snapshot of the active highlights at the coordinate.
    /// </summary>
    public IReadOnlyCollection<IHexHighlightType> Get(HexCoordinates coordinates) =>
        _highlights.TryGetValue(coordinates, out var highlights) ? [.. highlights] : [];

    /// <summary>
    /// Gets a snapshot of all active highlights keyed by coordinates.
    /// </summary>
    public IReadOnlyDictionary<HexCoordinates, IReadOnlyCollection<IHexHighlightType>> GetAll() =>
        _highlights.ToDictionary(
            pair => pair.Key,
            pair => (IReadOnlyCollection<IHexHighlightType>)[.. pair.Value]);

    /// <summary>
    /// Whether the coordinate has a highlight of the specified type.
    /// </summary>
    public bool Has<T>(HexCoordinates coordinates) where T : IHexHighlightType =>
        _highlights.TryGetValue(coordinates, out var highlights) && highlights.OfType<T>().Any();

    /// <summary>
    /// Whether the coordinate has this exact highlight.
    /// </summary>
    public bool Has(HexCoordinates coordinates, IHexHighlightType highlight) =>
        _highlights.TryGetValue(coordinates, out var highlights) && highlights.Contains(highlight);

    /// <summary>
    /// Whether every supplied coordinate has a highlight of the specified type. An empty set returns true.
    /// </summary>
    public bool HasAll<T>(IEnumerable<HexCoordinates> coordinates) where T : IHexHighlightType =>
        coordinates.All(Has<T>);

    /// <summary>
    /// Adds a highlight to a coordinate. Returns true when the highlight was not already present.
    /// </summary>
    public bool Add(HexCoordinates coordinates, IHexHighlightType highlight)
    {
        var added = AddCore(coordinates, highlight);
        if (added) Notify([coordinates]);
        return added;
    }

    /// <summary>
    /// Adds a highlight to every coordinate. Returns the coordinates whose highlight set changed.
    /// </summary>
    public IReadOnlyCollection<HexCoordinates> Add(
        IEnumerable<HexCoordinates> coordinates,
        IHexHighlightType highlight)
    {
        var changed = new List<HexCoordinates>();
        foreach (var coordinate in coordinates)
        {
            if (AddCore(coordinate, highlight))
                changed.Add(coordinate);
        }

        if (changed.Count > 0) Notify(changed);
        return changed;
    }

    /// <summary>
    /// Adds one highlight per coordinate. Returns the coordinates whose highlight set changed.
    /// </summary>
    public IReadOnlyCollection<HexCoordinates> Add(
        IReadOnlyDictionary<HexCoordinates, IHexHighlightType> perHexHighlights)
    {
        var changed = new List<HexCoordinates>();
        foreach (var (coordinates, highlight) in perHexHighlights)
        {
            if (AddCore(coordinates, highlight))
                changed.Add(coordinates);
        }

        if (changed.Count > 0) Notify(changed);
        return changed;
    }

    /// <summary>
    /// Removes every highlight of the specified type from a coordinate.
    /// </summary>
    public bool Remove<T>(HexCoordinates coordinates) where T : IHexHighlightType
    {
        var removed = RemoveCore<T>(coordinates);
        if (removed) Notify([coordinates]);
        return removed;
    }

    /// <summary>
    /// Removes every highlight of the specified type from the supplied coordinates. Returns the
    /// coordinates whose highlight set changed.
    /// </summary>
    public IReadOnlyCollection<HexCoordinates> Remove<T>(IEnumerable<HexCoordinates> coordinates)
        where T : IHexHighlightType
    {
        var changed = new List<HexCoordinates>();
        foreach (var coordinate in coordinates)
        {
            if (RemoveCore<T>(coordinate))
                changed.Add(coordinate);
        }

        if (changed.Count > 0) Notify(changed);
        return changed;
    }

    /// <summary>
    /// Clears every highlight from a single coordinate.
    /// </summary>
    public bool Clear(HexCoordinates coordinates)
    {
        if (_disposed) return false;
        if (!_highlights.Remove(coordinates)) return false;
        Notify([coordinates]);
        return true;
    }

    /// <summary>
    /// Clears every highlight from every coordinate. Returns the coordinates that were cleared.
    /// </summary>
    public IReadOnlyCollection<HexCoordinates> Clear()
    {
        if (_disposed) return [];
        if (_highlights.Count == 0) return [];

        var cleared = _highlights.Keys.ToArray();
        _highlights.Clear();
        Notify(cleared);
        return cleared;
    }

    private bool AddCore(HexCoordinates coordinates, IHexHighlightType highlight)
    {
        if (_disposed) return false;
        if (!_highlights.TryGetValue(coordinates, out var highlights))
        {
            highlights = [];
            _highlights[coordinates] = highlights;
        }

        return highlights.Add(highlight);
    }

    private bool RemoveCore<T>(HexCoordinates coordinates) where T : IHexHighlightType
    {
        if (_disposed) return false;
        if (!_highlights.TryGetValue(coordinates, out var highlights)) return false;

        var removed = highlights.RemoveWhere(highlight => highlight is T) > 0;
        if (highlights.Count == 0)
            _highlights.Remove(coordinates);
        return removed;
    }

    private void Notify(IReadOnlyCollection<HexCoordinates> coordinates)
    {
        if (_disposed) return;
        _changed.OnNext(coordinates);
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _changed.OnCompleted();
        _changed.Dispose();
        _highlights.Clear();
        GC.SuppressFinalize(this);
    }
}
