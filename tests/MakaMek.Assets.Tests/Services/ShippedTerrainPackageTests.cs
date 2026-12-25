using Microsoft.Extensions.Logging;
using NSubstitute;
using Sanet.MakaMek.Assets.ResourceProviders;
using Sanet.MakaMek.Assets.Services;
using Sanet.MakaMek.Assets.Services.PackageReaders;
using Sanet.MakaMek.Map.Models;
using Sanet.MakaMek.Map.Models.Terrains;
using Shouldly;

namespace Sanet.MakaMek.Assets.Tests.Services;

public class ShippedTerrainPackageTests
{
    private readonly TerrainCachingService _sut;

    public ShippedTerrainPackageTests()
    {
        var loggerFactory = Substitute.For<ILoggerFactory>();
        loggerFactory.CreateLogger(Arg.Any<string>()).Returns(Substitute.For<ILogger>());
        _sut = new TerrainCachingService(
            [new LocalFolderResourceStreamProvider(HexesFolder(), "mmtx", "shipped-hexes")],
            loggerFactory,
            null,
            new TerrainImageResolver(),
            new TerrainPackageLoader(new MmtxTerrainPackageReader()));
    }

    private const string Grasslands = "makamek.biomes.grasslands";
    private const string Snow = "makamek.biomes.snow";
    private const string Desert = "makamek.biomes.desert";
    private const string Moon = "makamek.biomes.moon";

    [Fact]
    public async Task LoadedShippedBiomes_ShouldIncludeDesertAndMoonWithDeclaredCapabilitiesAndArt()
    {
        var loaded = (await _sut.GetLoadedBiomes()).ToList();
        loaded.ShouldContain(Desert);
        loaded.ShouldContain(Moon);

        var policy = new BiomeTerrainCompatibilityPolicy(_sut);
        foreach (var biomeId in new[] { Desert, Moon })
        {
            var manifest = (await _sut.GetBiomeManifest(biomeId)).ShouldNotBeNull();
            var manifestTerrains = manifest.SupportedTerrains.ShouldNotBeNull();
            var loadedTerrains = policy.GetSupportedTerrains(biomeId).ShouldNotBeNull();
            loadedTerrains.ShouldBe(manifestTerrains, ignoreOrder: true);
            manifest.PreviewColors.ShouldNotBeNull();

            (await _sut.GetBaseBiomeImage(biomeId, 0)).ShouldNotBeNull();
            (await _sut.GetTerrainOverlayImage(biomeId, "rough", 0)).ShouldNotBeNull();
            (await _sut.GetWaterTextureImage(biomeId, new CanonicalBitmaskResult(0, 0))).ShouldBeNull();
            (await _sut.GetRoadTextureImage(biomeId, new CanonicalBitmaskResult(0, 0))).ShouldBeNull();

            _sut.TryGetSupportedTerrains(biomeId, out var supported).ShouldBeTrue();
            supported.ShouldNotBeNull().ShouldBe(
                [MakaMekTerrains.Clear, MakaMekTerrains.Rough],
                ignoreOrder: true);
        }
    }

    [Fact]
    public void PolicyWithoutLoadedLookup_DoesNotAssumeShippedBiomes()
    {
        var policy = new BiomeTerrainCompatibilityPolicy();

        foreach (var biomeId in new[] { Grasslands, Snow, Desert, Moon })
        {
            policy.IsKnownBiome(biomeId).ShouldBeFalse();
            policy.GetSupportedTerrains(biomeId).ShouldBeNull();
        }
    }

    [Fact]
    public async Task LegacyShippedBiomes_ShouldStillLoadAndRemainUniversal()
    {
        foreach (var biomeId in new[] { Grasslands, Snow })
        {
            var manifest = (await _sut.GetBiomeManifest(biomeId)).ShouldNotBeNull();
            manifest.SupportedTerrains.ShouldBeNull();
            (await _sut.GetBaseBiomeImage(biomeId, 0)).ShouldNotBeNull();
            _sut.TryGetSupportedTerrains(biomeId, out var supported).ShouldBeTrue();
            supported.ShouldBeNull();
        }
    }

    private static string HexesFolder()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null)
        {
            var candidate = Path.Combine(directory.FullName, "data", "hexes", "biomes");
            if (Directory.Exists(candidate)) return candidate;
            directory = directory.Parent;
        }

        throw new DirectoryNotFoundException($"data/hexes/biomes not found above {AppContext.BaseDirectory}");
    }
}
