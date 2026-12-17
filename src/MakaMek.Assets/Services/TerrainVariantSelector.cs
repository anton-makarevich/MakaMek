using System.Security.Cryptography;
using System.Text;
using Sanet.MakaMek.Map.Models;

namespace Sanet.MakaMek.Assets.Services;

/// <summary>
/// Deterministically selects one of the available variants for a terrain asset using the biome,
/// asset name and a per-hex seed, so the same hex always renders the same variant.
/// </summary>
public static class TerrainVariantSelector
{
    /// <summary>Row factor used to spread hex-coordinate seeds across rows.</summary>
    public const int SelectionSeedRowFactor = 31;

    /// <summary>
    /// Builds the stable per-hex selection seed from coordinates.
    /// </summary>
    public static int GetSelectionSeed(HexCoordinates coordinates) =>
        coordinates.Q + coordinates.R * SelectionSeedRowFactor;

    /// <summary>
    /// Selects a variant for the given coordinates.
    /// </summary>
    public static int SelectVariant(IReadOnlyList<int> variants, string biomeId, string assetName,
        HexCoordinates coordinates) =>
        SelectVariant(variants, biomeId, assetName, GetSelectionSeed(coordinates));

    /// <summary>
    /// Selects a variant for an explicit seed.
    /// </summary>
    public static int SelectVariant(IReadOnlyList<int> variants, string biomeId, string assetName, int selectionSeed)
    {
        if (variants.Count == 0) return 0;
        if (variants.Count == 1) return variants[0];

        var combined = $"{biomeId}-{assetName}-{selectionSeed}";
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(combined));
        var hashValue = BitConverter.ToUInt32(hash, 0);

        var index = (int)(hashValue % (uint)variants.Count);
        return variants[index];
    }
}
