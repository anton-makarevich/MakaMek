namespace Sanet.MakaMek.Map.Models;

/// <summary>
/// Narrow read-only map access required by terrain bitmask and render-data queries.
/// </summary>
public interface IHexMapReader
{
    /// <summary>
    /// Gets the hex at <paramref name="coordinates"/>, or <c>null</c> when no hex exists there.
    /// </summary>
    Hex? GetHex(HexCoordinates coordinates);

    /// <summary>
    /// Gets the edge information for all 6 edges of a hex.
    /// </summary>
    /// <param name="coordinates">The coordinates of the hex.</param>
    /// <returns>
    /// A list of <see cref="HexEdge"/> objects for all 6 directions. Returns an empty list if the hex doesn't exist.
    /// </returns>
    IReadOnlyList<HexEdge> GetHexEdges(HexCoordinates coordinates);
}
