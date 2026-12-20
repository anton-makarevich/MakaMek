using Sanet.MakaMek.Map.Data;
using Sanet.MakaMek.Map.Models;
using Sanet.MakaMek.Map.Models.Terrains;

namespace Sanet.MakaMek.Map.Services;

/// <inheritdoc />
public class TerrainBitmaskService : ITerrainBitmaskService
{
    /// <inheritdoc />
    public byte ComputeRawBitmask(IHexMapReader map, HexCoordinates coordinates, MakaMekTerrains terrainType, Func<Hex, Hex, bool>? neighborFilter = null)
    {
        var currentHex = map.GetHex(coordinates);
        return ComputeMask(coordinates, neighborCoords =>
        {
            var neighborHex = map.GetHex(neighborCoords);
            if (neighborHex == null || !neighborHex.HasTerrain(terrainType)) return false;
            if (neighborFilter == null) return true;
            return currentHex != null && neighborFilter(currentHex, neighborHex);
        });
    }

    /// <inheritdoc />
    public byte ComputeBoundaryMask(HexCoordinates coordinates, IReadOnlySet<HexCoordinates> coordinatesSet)
    {
        return ComputeBoundaryMask(coordinates, coordinatesSet.Contains);
    }

    /// <inheritdoc />
    public byte ComputeBoundaryMask(HexCoordinates coordinates, Func<HexCoordinates, bool> containsCoordinate)
    {
        return ComputeMask(coordinates, neighborCoords => !containsCoordinate(neighborCoords));
    }

    private static byte ComputeMask(HexCoordinates coordinates, Func<HexCoordinates, bool> includesNeighbor)
    {
        byte mask = 0;
        var directions = HexDirectionExtensions.AllDirections;

        for (var i = 0; i < directions.Length; i++)
        {
            var neighborCoords = coordinates.GetNeighbour(directions[i]);
            if (includesNeighbor(neighborCoords))
            {
                mask |= (byte)(1 << i);
            }
        }

        return mask;
    }

    /// <inheritdoc />
    public CanonicalBitmaskResult ComputeCanonicalBitmask(IHexMapReader map, HexCoordinates coordinates, MakaMekTerrains terrainType, Func<Hex, Hex, bool>? neighborFilter = null)
    {
        var raw = ComputeRawBitmask(map, coordinates, terrainType, neighborFilter);
        return Canonicalize(raw);
    }

    /// <inheritdoc />
    public CanonicalBitmaskResult CanonicalizeRawMask(byte rawMask)
    {
        return Canonicalize(rawMask);
    }

    /// <summary>
    /// Rotates a 6-bit bitmask by <paramref name="steps"/> positions clockwise.
    /// Each step shifts each bit from direction N to direction (N+1) mod 6.
    /// </summary>
    private static byte RotateMask(byte mask, int steps)
    {
        steps = (steps % 6 + 6) % 6;
        // Rotate within the lower 6 bits
        return (byte)(((mask << steps) | (mask >> (6 - steps))) & 0x3F);
    }

    /// <summary>
    /// Returns the canonical (lowest-value) rotation of the 6-bit bitmask,
    /// along with the number of clockwise rotation steps required.
    /// </summary>
    private static CanonicalBitmaskResult Canonicalize(byte mask)
    {
        var canonical = mask;
        var rotationSteps = 0;

        for (var step = 1; step < 6; step++)
        {
            var rotated = RotateMask(mask, step);
            if (rotated >= canonical) continue;
            canonical = rotated;
            rotationSteps = step;
        }

        return new CanonicalBitmaskResult(canonical, rotationSteps);
    }

    /// <inheritdoc />
    public HexRenderData CreateHexRenderData(IHexMapReader map, HexCoordinates coordinates)
    {
        var hex = map.GetHex(coordinates)
            ?? throw new ArgumentException($"No hex found at {coordinates}.", nameof(coordinates));

        var edges = map.GetHexEdges(coordinates);

        CanonicalBitmaskResult? waterBitmask = null;
        if (hex.HasTerrain(MakaMekTerrains.Water))
        {
            waterBitmask = ComputeCanonicalBitmask(map, coordinates, MakaMekTerrains.Water);
        }

        CanonicalBitmaskResult? roadBitmask = null;
        if (!hex.HasTerrain(MakaMekTerrains.Road) && !hex.HasTerrain(MakaMekTerrains.Bridge))
            return new HexRenderData(hex, edges, waterBitmask, roadBitmask);
        roadBitmask = CanonicalizeRawMask(ComputeRoadConnectivityMask(map, coordinates));

        return new HexRenderData(hex, edges, waterBitmask, roadBitmask);
    }

    /// <inheritdoc />
    public byte ComputeRoadConnectivityMask(IHexMapReader map, HexCoordinates coordinates)
    {
        var currentHex = map.GetHex(coordinates);
        return ComputeMask(coordinates, neighborCoords =>
        {
            var neighborHex = map.GetHex(neighborCoords);
            if (neighborHex == null || currentHex == null) return false;
            if (!neighborHex.HasTerrain(MakaMekTerrains.Road) && !neighborHex.HasTerrain(MakaMekTerrains.Bridge))
                return false;
            return currentHex.CanRoadConnectTo(neighborHex);
        });
    }
}
