using Sanet.MakaMek.Assets.Models.Terrains;
using Sanet.MakaMek.Assets.Services.PackageReaders;
using Sanet.MakaMek.Map.Factories;
using Sanet.MakaMek.Map.Models.Terrains;
using Shouldly;

namespace Sanet.MakaMek.Assets.Tests.Services.PackageReaders;

public class MmtxDeclaredTerrainValidatorTests
{
    [Fact]
    public void ValidateManifest_WhenReservedBiomeDeclaresAllTerrains_DoesNotThrow()
    {
        var manifest = new BiomeManifest
        {
            Id = BattleMapFactory.DefaultBiome,
            SupportedTerrains = new HashSet<MakaMekTerrains>(MakaMekTerrainsExtensions.AllTerrains)
        };

        Should.NotThrow(() => MmtxDeclaredTerrainValidator.ValidateManifest(manifest));
    }

    [Fact]
    public void ValidateManifest_WhenReservedBiomeDeclaresSubset_ThrowsWithReservedBiomeMessage()
    {
        var manifest = new BiomeManifest
        {
            Id = BattleMapFactory.DefaultBiome,
            SupportedTerrains = new HashSet<MakaMekTerrains> { MakaMekTerrains.Clear }
        };

        var exception = Should.Throw<InvalidOperationException>(
            () => MmtxDeclaredTerrainValidator.ValidateManifest(manifest));
        exception.Message.ShouldContain("Reserved biome");
        exception.Message.ShouldContain(BattleMapFactory.DefaultBiome);
    }

    [Fact]
    public void ValidateManifest_WhenRestrictedDeclarationOmitsClear_ThrowsWithClearMessage()
    {
        var manifest = new BiomeManifest
        {
            Id = "test.biome",
            SupportedTerrains = new HashSet<MakaMekTerrains> { MakaMekTerrains.Rough }
        };

        var exception = Should.Throw<InvalidOperationException>(
            () => MmtxDeclaredTerrainValidator.ValidateManifest(manifest));
        exception.Message.ShouldContain("clear");
    }

    [Fact]
    public void ValidateManifest_WhenCustomBiomeDeclaresClearAndRough_DoesNotThrow()
    {
        var manifest = new BiomeManifest
        {
            Id = "test.biome",
            SupportedTerrains = new HashSet<MakaMekTerrains> { MakaMekTerrains.Clear, MakaMekTerrains.Rough }
        };

        Should.NotThrow(() => MmtxDeclaredTerrainValidator.ValidateManifest(manifest));
    }

    [Fact]
    public void ValidateArtwork_WhenSupportedTerrainsIsNull_DoesNotRequireArt()
    {
        var manifest = new BiomeManifest { Id = "legacy.biome" };

        Should.NotThrow(() => MmtxDeclaredTerrainValidator.ValidateArtwork(manifest, []));
    }

    [Fact]
    public void ValidateArtwork_WhenBaseAssetNameIsNotCanonicalBase_ThrowsWithMissingBaseMessage()
    {
        var manifest = new BiomeManifest
        {
            Id = "test.biome",
            SupportedTerrains = new HashSet<MakaMekTerrains> { MakaMekTerrains.Clear }
        };
        List<TerrainAssetEntry> assets =
        [
            new(TerrainAssetType.Base, "thumbnail", 0, [])
        ];

        var exception = Should.Throw<InvalidOperationException>(
            () => MmtxDeclaredTerrainValidator.ValidateArtwork(manifest, assets));
        exception.Message.ShouldContain("no base art");
    }

    [Fact]
    public void ValidateArtwork_WhenOverlayAssetNameDiffersByCase_AcceptsDeclaredTerrain()
    {
        var manifest = new BiomeManifest
        {
            Id = "test.biome",
            SupportedTerrains = new HashSet<MakaMekTerrains> { MakaMekTerrains.Clear, MakaMekTerrains.Rough }
        };
        List<TerrainAssetEntry> assets =
        [
            new(TerrainAssetType.Base, "base", 0, []),
            new(TerrainAssetType.Overlay, "ROUGH", 0, [])
        ];

        Should.NotThrow(() => MmtxDeclaredTerrainValidator.ValidateArtwork(manifest, assets));
    }

    [Fact]
    public void ValidateArtwork_WhenCanonicalWaterMasksDifferByCase_AcceptsWaterSupport()
    {
        var manifest = new BiomeManifest
        {
            Id = "test.biome",
            SupportedTerrains = new HashSet<MakaMekTerrains> { MakaMekTerrains.Clear, MakaMekTerrains.Water }
        };
        List<TerrainAssetEntry> assets =
        [
            new(TerrainAssetType.Base, "base", 0, [])
        ];
        string[] canonicalMasks =
        [
            "000000", "000001", "000011", "000101", "000111",
            "001001", "001011", "001101", "001111", "010101",
            "010111", "011011", "011111", "111111"
        ];
        assets.AddRange(canonicalMasks.Select(mask =>
            new TerrainAssetEntry(TerrainAssetType.Water, mask.ToUpperInvariant(), 0, [])));

        Should.NotThrow(() => MmtxDeclaredTerrainValidator.ValidateArtwork(manifest, assets));
    }
}
