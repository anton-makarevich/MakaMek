using Sanet.MakaMek.Map.Models;
using Sanet.MakaMek.Map.Models.Highlights;
using Sanet.MakaMek.Map.Services;
using Sanet.MakaMek.Presentation.Models.Highlights;

namespace Sanet.MakaMek.Presentation.Models.Presentation;

/// <summary>
/// Computes and caches the boundary outlines for the currently highlighted hexes. Every mutating
/// method reports whether the outline dictionary changed, so the owning view model can raise a
/// single property change for the board to redraw.
/// </summary>
public sealed class HighlightBoundaryOutlineTracker
{
    private const double OutlineThickness = 2;

    private readonly ITerrainBitmaskService? _terrainBitmaskService;
    private Dictionary<HexCoordinates, HighlightBoundaryOutline> _outlines = [];

    public HighlightBoundaryOutlineTracker(ITerrainBitmaskService? terrainBitmaskService)
    {
        _terrainBitmaskService = terrainBitmaskService;
    }

    public IReadOnlyDictionary<HexCoordinates, HighlightBoundaryOutline> Outlines => _outlines;

    /// <summary>
    /// Recomputes the outlines for one highlight group and merges them into the cached dictionary.
    /// A missing bitmask service clears the outlines because no mask can be computed.
    /// </summary>
    public bool UpdateFor(IReadOnlySet<HexCoordinates> coordinates, IHexHighlightType highlightType)
    {
        if (_terrainBitmaskService == null) return Clear();

        var newOutlines = BuildFor(coordinates, highlightType);
        var merged = new Dictionary<HexCoordinates, HighlightBoundaryOutline>(_outlines);
        foreach (var (coordinatesKey, outline) in newOutlines)
            merged[coordinatesKey] = outline;
        _outlines = merged;
        return true;
    }

    /// <summary>
    /// Rebuilds the outlines for a set of per-hex highlights. Coordinates are grouped by highlight
    /// type first because a boundary only exists between hexes of the same group.
    /// </summary>
    public bool BuildForRegions(IReadOnlyDictionary<HexCoordinates, IHexHighlightType> perHexHighlights)
    {
        if (_terrainBitmaskService == null) return Clear();

        var groups = new Dictionary<Type, (IHexHighlightType Highlight, HashSet<HexCoordinates> Coords)>();
        foreach (var (coordinates, highlight) in perHexHighlights)
        {
            var highlightType = highlight.GetType();
            if (!groups.TryGetValue(highlightType, out _))
                groups[highlightType] = (highlight, []);
            groups[highlightType].Coords.Add(coordinates);
        }

        var merged = new Dictionary<HexCoordinates, HighlightBoundaryOutline>();
        foreach (var (highlight, coordinates) in groups.Values)
        {
            var outlines = BuildFor(coordinates, highlight);
            // Sets are disjoint per type, so simple addition is safe
            foreach (var (coordinatesKey, outline) in outlines)
                merged[coordinatesKey] = outline;
        }

        _outlines = merged;
        return true;
    }

    /// <summary>
    /// Drops the outlines for the given coordinates.
    /// </summary>
    public bool RemoveFor(IReadOnlySet<HexCoordinates> coordinates)
    {
        if (_outlines.Count == 0) return false;

        _outlines = _outlines
            .Where(item => !coordinates.Contains(item.Key))
            .ToDictionary(item => item.Key, item => item.Value);
        return true;
    }

    public bool Clear()
    {
        if (_outlines.Count == 0) return false;
        _outlines = [];
        return true;
    }

    private Dictionary<HexCoordinates, HighlightBoundaryOutline> BuildFor(
        IReadOnlySet<HexCoordinates> coordinates,
        IHexHighlightType highlightType)
    {
        return coordinates
            .Select(coordinatesKey => new
            {
                Coordinates = coordinatesKey,
                Mask = _terrainBitmaskService!.ComputeBoundaryMask(coordinatesKey, coordinates)
            })
            .Where(item => item.Mask != 0)
            .ToDictionary(
                item => item.Coordinates,
                item => new HighlightBoundaryOutline(item.Mask, highlightType, OutlineThickness));
    }
}
