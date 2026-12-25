using System.Text.Json;
using Microsoft.Extensions.Logging;
using NSubstitute;
using Sanet.MakaMek.Assets.ResourceProviders;
using Sanet.MakaMek.Assets.Services;
using Sanet.MakaMek.Assets.Services.PackageReaders;
using Sanet.MakaMek.Avalonia;
using Sanet.MakaMek.Map.Data;
using Sanet.MakaMek.Map.Factories;
using Sanet.MakaMek.Map.Models.Terrains;
using Shouldly;

namespace MakaMek.Avalonia.Tests.Resources;

public class MapsResourceTests
{
    private const string MoonBiome = "makamek.biomes.moon";

    [Fact]
    public async Task EmbeddedMaps_AreValidStandardMaps()
    {
        using var terrainAssets = await LoadShippedTerrainAssetsAsync();
        var policy = new BiomeTerrainCompatibilityPolicy(terrainAssets);
        var resourceNames = typeof(App).Assembly.GetManifestResourceNames()
            .Where(name => name.Contains(".Resources.Maps.", StringComparison.Ordinal)
                           && name.EndsWith(".json", StringComparison.OrdinalIgnoreCase))
            .ToList();

        resourceNames.ShouldNotBeEmpty();

        foreach (var resourceName in resourceNames)
        {
            using var stream = typeof(App).Assembly.GetManifestResourceStream(resourceName);
            stream.ShouldNotBeNull();
            var data = JsonSerializer.Deserialize<BattleMapData>(stream);
            data.ShouldNotBeNull(resourceName);
            data.Biome.ShouldNotBeNullOrWhiteSpace(resourceName);
            policy.IsKnownBiome(data.Biome).ShouldBeTrue(
                $"{resourceName}: declared biome {data.Biome} must be loaded from the shipped declarations");
            policy.IsCompatible(data.Biome, data.HexData)
                .ShouldBeTrue($"{resourceName}: declared biome {data.Biome} must support every terrain");
            data.Source.ShouldNotBeNullOrWhiteSpace(resourceName);
            data.Source.ShouldNotBe(BattleMapData.DefaultSource, resourceName);
            ValidateHexes(data.HexData, 1, 15, resourceName);
            if (data.JoinColumn is not null)
            {
                ValidateHexes(data.JoinColumn, 16, 16, resourceName + " JoinColumn");
            }

            var map = new BattleMapFactory(compatibilityPolicy: policy).CreateFromData(data);
            map.Width.ShouldBe(15, resourceName);
            map.Height.ShouldBe(17, resourceName);
            map.GetHexes().Count().ShouldBe(255, resourceName);
        }
    }

    [Theory]
    [InlineData("hills", "makamek.biomes.desert")]
    [InlineData("desert-mountain-1", "makamek.biomes.desert")]
    [InlineData("desert-mountain-2", "makamek.biomes.desert")]
    [InlineData("desert-sinkhole-1", "makamek.biomes.desert")]
    [InlineData("desert-sinkhole-2", "makamek.biomes.desert")]
    [InlineData("moonscape-1", MoonBiome)]
    [InlineData("moonscape-2", MoonBiome)]
    public async Task ThemedMaps_UseTheirDeclaredDesertOrMoonBiome(string mapName, string expectedBiome)
    {
        using var terrainAssets = await LoadShippedTerrainAssetsAsync();
        var policy = new BiomeTerrainCompatibilityPolicy(terrainAssets);
        var data = LoadEmbeddedMap(mapName);

        data.Biome.ShouldBe(expectedBiome);
        policy.IsKnownBiome(expectedBiome).ShouldBeTrue(
            $"shipped biome '{expectedBiome}' must be loaded");
        policy.IsCompatible(expectedBiome, data.HexData).ShouldBeTrue();
    }

    [Fact]
    public async Task MoonBiome_AcceptsClearAndRough_AndRejectsWater()
    {
        using var terrainAssets = await LoadShippedTerrainAssetsAsync();
        var policy = new BiomeTerrainCompatibilityPolicy(terrainAssets);

        policy.IsKnownBiome(MoonBiome).ShouldBeTrue();
        policy.IsCompatible(MoonBiome, SingleHex(MakaMekTerrains.Clear)).ShouldBeTrue();
        policy.IsCompatible(MoonBiome, SingleHex(MakaMekTerrains.Rough)).ShouldBeTrue();
        policy.IsCompatible(MoonBiome, SingleHex(MakaMekTerrains.Water, -1)).ShouldBeFalse();
    }

    [Theory]
    [InlineData("battletech")]
    [InlineData("4sw-woodland")]
    [InlineData("lake-area")]
    [InlineData("city-hills-residential-1")]
    [InlineData("river-valley")]
    public void TemperateMaps_RetainGrasslandsBiome(string mapName)
    {
        LoadEmbeddedMap(mapName).Biome.ShouldBe("makamek.biomes.grasslands");
    }

    private static async Task<TerrainCachingService> LoadShippedTerrainAssetsAsync()
    {
        var loggerFactory = Substitute.For<ILoggerFactory>();
        loggerFactory.CreateLogger(Arg.Any<string>()).Returns(Substitute.For<ILogger>());
        var service = new TerrainCachingService(
            [new LocalFolderResourceStreamProvider(BiomesFolder(), "mmtx", "shipped-hexes")],
            loggerFactory,
            null,
            new TerrainImageResolver(),
            new TerrainPackageLoader(new MmtxTerrainPackageReader()));
        (await service.GetLoadedBiomes()).ShouldNotBeEmpty();
        return service;
    }

    private static string BiomesFolder()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null)
        {
            var candidate = Path.Combine(directory.FullName, "data", "hexes", "biomes");
            if (Directory.Exists(candidate)) return candidate;
            directory = directory.Parent;
        }

        throw new DirectoryNotFoundException(
            $"data/hexes/biomes not found above {AppContext.BaseDirectory}");
    }

    private static List<HexData> SingleHex(MakaMekTerrains terrain, int? height = null) =>
    [
        new HexData
        {
            Coordinates = new HexCoordinateData(1, 1),
            Terrains = [new TerrainData { Type = terrain, Height = height }]
        }
    ];

    private static BattleMapData LoadEmbeddedMap(string mapName)
    {
        var resourceName = typeof(App).Assembly.GetManifestResourceNames()
            .Single(name => name.EndsWith($".Resources.Maps.{mapName}.json", StringComparison.Ordinal));
        using var stream = typeof(App).Assembly.GetManifestResourceStream(resourceName);
        stream.ShouldNotBeNull();
        return JsonSerializer.Deserialize<BattleMapData>(stream).ShouldNotBeNull();
    }

    private static void ValidateHexes(IReadOnlyList<HexData> hexes, int minQ, int maxQ, string context)
    {
        hexes.Count.ShouldBe((maxQ - minQ + 1) * 17, context);
        hexes.Select(hex => (hex.Coordinates.Q, hex.Coordinates.R)).Distinct().Count()
            .ShouldBe(hexes.Count, context);

        foreach (var hex in hexes)
        {
            hex.Coordinates.Q.ShouldBeInRange(minQ, maxQ, context);
            hex.Coordinates.R.ShouldBeInRange(1, 17, context);
            hex.Terrains.ShouldNotBeEmpty(context);
            hex.Terrains.Select(terrain => terrain.Type).Distinct().Count()
                .ShouldBe(hex.Terrains.Length, $"{context}: duplicate terrain at {hex.Coordinates.Q},{hex.Coordinates.R}");
            foreach (var terrain in hex.Terrains)
            {
                Enum.IsDefined(terrain.Type).ShouldBeTrue($"{context}: unknown terrain {terrain.Type}");
                terrain.Type.ShouldNotBe(MakaMekTerrains.Pavement,
                    $"{context}: pavement maps are excluded until pavement is fully supported");
                if (terrain.Type == MakaMekTerrains.Water)
                {
                    terrain.Height.ShouldNotBeNull($"{context}: water missing depth");
                    terrain.Height!.Value.ShouldBeLessThanOrEqualTo(0,
                        $"{context}: water height must be non-positive");
                }
                if (terrain.Type == MakaMekTerrains.Bridge)
                {
                    terrain.Height.ShouldNotBeNull($"{context}: bridge missing height");
                    terrain.ConstructionFactor.ShouldNotBeNull($"{context}: bridge missing CF");
                    terrain.ConstructionFactor!.Value.ShouldBeGreaterThan(0,
                        $"{context}: bridge CF must be positive");
                }
            }
        }
    }
}
