namespace Sanet.MakaMek.Map.Models;

/// <summary>
/// Shared map-bounds predicate for coordinates on a 1-based hex grid.
/// </summary>
public static class HexCoordinatesBoundsExtensions
{
    extension(HexCoordinates coordinates)
    {
        /// <summary>
        /// Returns <c>true</c> when the coordinates lie on a map of the given dimensions.
        /// Valid coordinates have Q in [1, width] and R in [1, height].
        /// </summary>
        public bool IsWithinBounds(int width, int height) =>
            coordinates.Q >= 1 && coordinates.Q <= width &&
            coordinates.R >= 1 && coordinates.R <= height;
    }
}
