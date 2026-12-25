using Sanet.MakaMek.Assets.Models.Terrains;
using Sanet.MakaMek.Map.Factories;
using Sanet.MakaMek.Map.Models.Terrains;

namespace Sanet.MakaMek.Assets.Services.PackageReaders;

/// <summary>
/// Validates the optional declared terrain support of an MMTX manifest and the artwork required
/// to render every declared terrain.
/// </summary>
internal static class MmtxDeclaredTerrainValidator
{
    private static readonly IReadOnlyList<string> CanonicalBitmaskNames =
    [
        "000000", "000001", "000011", "000101", "000111",
        "001001", "001011", "001101", "001111", "010101",
        "010111", "011011", "011111", "111111"
    ];

    private static readonly IReadOnlyDictionary<MakaMekTerrains, string> OverlayAssetNames =
        new Dictionary<MakaMekTerrains, string>
        {
            [MakaMekTerrains.LightWoods] = "lightwoods",
            [MakaMekTerrains.HeavyWoods] = "heavywoods",
            [MakaMekTerrains.Rough] = "rough",
            [MakaMekTerrains.Rubble] = "rubble"
        };

    public static void ValidateManifest(BiomeManifest manifest)
    {
        if (manifest.SupportedTerrains is null) return;

        if (manifest.Id == BattleMapFactory.DefaultBiome &&
            !MakaMekTerrainsExtensions.AllTerrains.All(manifest.SupportedTerrains.Contains))
        {
            throw new InvalidOperationException(
                $"Reserved biome '{BattleMapFactory.DefaultBiome}' must remain universal and cannot declare a restricted supportedTerrains list");
        }

        if (!manifest.SupportedTerrains.Contains(MakaMekTerrains.Clear))
        {
            throw new InvalidOperationException(
                $"Biome '{manifest.Id}' must declare 'clear' terrain support in supportedTerrains");
        }
    }

    public static void ValidateArtwork(BiomeManifest manifest, List<TerrainAssetEntry> assets)
    {
        var supported = manifest.SupportedTerrains;
        if (supported is null) return;

        if (!assets.Any(asset => asset.AssetType == TerrainAssetType.Base &&
                                 asset.AssetName.Equals("base", StringComparison.OrdinalIgnoreCase)))
        {
            throw new InvalidOperationException($"Biome '{manifest.Id}' declares supportedTerrains but has no base art");
        }

        foreach (var (terrain, assetName) in OverlayAssetNames)
        {
            if (supported.Contains(terrain) &&
                !assets.Any(asset => asset.AssetType == TerrainAssetType.Overlay &&
                                     asset.AssetName.Equals(assetName, StringComparison.OrdinalIgnoreCase)))
            {
                throw new InvalidOperationException(
                    $"Biome '{manifest.Id}' declares '{terrain.ToTerrainId()}' but has no '{assetName}' overlay art");
            }
        }

        if (supported.Contains(MakaMekTerrains.Water))
        {
            EnsureCanonicalBitmasks(manifest.Id, assets, TerrainAssetType.Water, "water");
        }

        if (supported.Contains(MakaMekTerrains.Road) ||
            supported.Contains(MakaMekTerrains.Pavement) ||
            supported.Contains(MakaMekTerrains.Bridge))
        {
            EnsureCanonicalBitmasks(manifest.Id, assets, TerrainAssetType.Road, "road");
        }
    }

    private static void EnsureCanonicalBitmasks(
        string biomeId,
        List<TerrainAssetEntry> assets,
        TerrainAssetType assetType,
        string kind)
    {
        var available = assets
            .Where(asset => asset.AssetType == assetType)
            .Select(asset => asset.AssetName)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        if (CanonicalBitmaskNames.All(available.Contains)) return;

        throw new InvalidOperationException(
            $"Biome '{biomeId}' declares {kind} support but is missing canonical {kind} masks");
    }
}
