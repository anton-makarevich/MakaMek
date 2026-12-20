using Sanet.MakaMek.Map.Models;
using Sanet.MakaMek.Map.Models.Terrains;

namespace Sanet.MakaMek.Map.Services;

/// <summary>
/// Service for computing 6-bit neighbor bitmasks for hex terrain types.
/// Each bit corresponds to a neighbor in HexDirection order
/// (bit 0 = Top, bit 1 = TopRight, … bit 5 = TopLeft).
/// </summary>
public interface ITerrainBitmaskService
{
    /// <summary>
    /// Computes the raw 6-bit bitmask for the neighbors of the hex at
    /// <paramref name="coordinates"/> that contain <paramref name="terrainType"/>.
    /// Bit N is set when the neighbor in direction N has the terrain.
    /// Out-of-bounds neighbors are treated as not having the terrain.
    /// </summary>
    /// <param name="neighborFilter">
    /// Optional predicate evaluated against (currentHex, neighborHex).
    /// When non-null, a direction bit is only set if the filter returns true.
    /// </param>
    byte ComputeRawBitmask(IHexMapReader map, HexCoordinates coordinates, MakaMekTerrains terrainType, Func<Hex, Hex, bool>? neighborFilter = null);

    /// <summary>
    /// Computes the 6-bit boundary mask for a hex within a set of coordinates.
    /// Bit N is set when the neighbor in direction N is not part of the set.
    /// </summary>
    byte ComputeBoundaryMask(HexCoordinates coordinates, IReadOnlySet<HexCoordinates> coordinatesSet);

    /// <summary>
    /// Computes the 6-bit boundary mask for a hex using a membership predicate.
    /// Bit N is set when the neighbor in direction N is not accepted by the predicate.
    /// </summary>
    byte ComputeBoundaryMask(HexCoordinates coordinates, Func<HexCoordinates, bool> containsCoordinate);

    /// <summary>
    /// Computes the raw bitmask and then canonicalizes it by rotating across all
    /// 6 possible 60° orientations, selecting the lowest numeric value.
    /// </summary>
    /// <param name="neighborFilter">
    /// Optional predicate evaluated against (currentHex, neighborHex).
    /// When non-null, a direction bit is only set if the filter returns true.
    /// </param>
    CanonicalBitmaskResult ComputeCanonicalBitmask(IHexMapReader map, HexCoordinates coordinates, MakaMekTerrains terrainType, Func<Hex, Hex, bool>? neighborFilter = null);

    /// <summary>
    /// Canonicalizes a precomputed 6-bit raw bitmask by rotating across all 6 possible 60° orientations,
    /// selecting the lowest numeric value.
    /// </summary>
    CanonicalBitmaskResult CanonicalizeRawMask(byte rawMask);

    /// <summary>
    /// Computes the raw 6-bit road connectivity mask for the hex at <paramref name="coordinates"/>.
    /// Road, pavement and bridge surfaces all count, and a direction only connects when the current
    /// hex and neighbour both have a road surface less than two levels apart.
    /// </summary>
    byte ComputeRoadConnectivityMask(IHexMapReader map, HexCoordinates coordinates);

    /// <summary>
    /// Computes a <see cref="HexRenderData"/> for the hex at <paramref name="coordinates"/>,
    /// including edge data, water bitmask, and road/pavement/bridge bitmask.
    /// </summary>
    /// <exception cref="ArgumentException">Thrown when no hex exists at <paramref name="coordinates"/>.</exception>
    HexRenderData CreateHexRenderData(IHexMapReader map, HexCoordinates coordinates);
}
