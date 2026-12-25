using Sanet.MakaMek.Map.Data;
using Sanet.MakaMek.Map.Factories;
using Sanet.MakaMek.Map.Models;
using Sanet.MakaMek.Map.Models.Terrains;
using Shouldly;

namespace Sanet.MakaMek.Map.Tests.Models.Terrains;

public class BiomeTerrainCompatibilityPolicyTests
{
    private const string Grasslands = "makamek.biomes.grasslands";
    private const string Snow = "makamek.biomes.snow";
    private const string Desert = "makamek.biomes.desert";
    private const string Moon = "makamek.biomes.moon";

    private static readonly IReadOnlySet<MakaMekTerrains> ClearAndRough =
        new HashSet<MakaMekTerrains> { MakaMekTerrains.Clear, MakaMekTerrains.Rough };

    private static readonly IReadOnlySet<MakaMekTerrains> CustomClearOnly =
        new HashSet<MakaMekTerrains> { MakaMekTerrains.Clear };

    private readonly BiomeTerrainCompatibilityPolicy _sut =
        new(new StubLookup(
            (Grasslands, null),
            (Snow, null),
            (Desert, ClearAndRough),
            (Moon, ClearAndRough)));

    [Fact]
    public void PolicyWithoutLookup_DoesNotAssumeAnyBiomeIsKnownOrRestricted()
    {
        var policy = new BiomeTerrainCompatibilityPolicy();

        foreach (var biomeId in new[] { Grasslands, Snow, Desert, Moon, "custom.missing" })
        {
            policy.IsKnownBiome(biomeId).ShouldBeFalse();
            policy.GetSupportedTerrains(biomeId).ShouldBeNull();
        }

        policy.IsCompatible(Desert, Data(MakaMekTerrains.Water)).ShouldBeTrue();
    }

    [Fact]
    public void PolicyWithoutLookup_AllowsExplicitTarget()
    {
        var policy = new BiomeTerrainCompatibilityPolicy();
        var source = new BattleMapFactory().CreateEmpty(2, 2, Grasslands);

        Should.NotThrow(() => policy.EnsureCompatibleTarget(source, "custom.any"));
    }

    [Fact]
    public void EnsureCompatibleTarget_WhenBiomeIsWhitespace_Throws()
    {
        var source = new BattleMapFactory().CreateEmpty(2, 2, Grasslands);

        Should.Throw<ArgumentException>(() => _sut.EnsureCompatibleTarget(source, " "));
    }

    [Fact]
    public void LoadedManifests_DriveCapabilities()
    {
        _sut.IsKnownBiome(Desert).ShouldBeTrue();
        _sut.IsKnownBiome(Moon).ShouldBeTrue();
        _sut.IsKnownBiome(Grasslands).ShouldBeTrue();
        _sut.IsKnownBiome("custom.missing").ShouldBeFalse();

        _sut.GetSupportedTerrains(Desert).ShouldBe(ClearAndRough, ignoreOrder: true);
        _sut.GetSupportedTerrains(Moon).ShouldBe(ClearAndRough, ignoreOrder: true);
        _sut.GetSupportedTerrains(Grasslands).ShouldBeNull();
        _sut.GetSupportedTerrains(Snow).ShouldBeNull();
    }

    [Fact]
    public void LoadedManifestLookup_IsUsedForCustomBiomes_AndOmittedListIsUniversal()
    {
        var lookup = new StubLookup(
            ("custom.restricted", CustomClearOnly),
            ("custom.unrestricted", null));
        var policy = new BiomeTerrainCompatibilityPolicy(lookup);

        policy.IsKnownBiome("custom.restricted").ShouldBeTrue();
        policy.IsKnownBiome("custom.unrestricted").ShouldBeTrue();
        policy.GetSupportedTerrains("custom.restricted").ShouldBe(CustomClearOnly);
        policy.GetSupportedTerrains("custom.unrestricted").ShouldBeNull();
        policy.GetSupportedTerrains("custom.unknown").ShouldBeNull();
    }

    [Theory]
    [InlineData(MakaMekTerrains.Clear)]
    [InlineData(MakaMekTerrains.Rough)]
    public void DesertAndMoon_SupportClearAndRough(MakaMekTerrains terrain)
    {
        _sut.IsCompatible(Desert, Data(terrain)).ShouldBeTrue();
        _sut.IsCompatible(Moon, Data(terrain)).ShouldBeTrue();
    }

    [Theory]
    [InlineData(MakaMekTerrains.LightWoods)]
    [InlineData(MakaMekTerrains.HeavyWoods)]
    [InlineData(MakaMekTerrains.Water)]
    [InlineData(MakaMekTerrains.Road)]
    [InlineData(MakaMekTerrains.Pavement)]
    [InlineData(MakaMekTerrains.Bridge)]
    [InlineData(MakaMekTerrains.Rubble)]
    public void MoonRejectsWoodsWaterAndOtherTerrains(MakaMekTerrains terrain)
    {
        _sut.IsCompatible(Moon, Data(terrain)).ShouldBeFalse();
    }

    [Fact]
    public void Compatibility_ChecksEveryTerrainIncludingDepthZeroWaterAndMixedHexLayers()
    {
        var mixed = new HexData
        {
            Coordinates = new HexCoordinateData(1, 1),
            Terrains =
            [
                new TerrainData { Type = MakaMekTerrains.Clear },
                new TerrainData { Type = MakaMekTerrains.Rough },
                new TerrainData { Type = MakaMekTerrains.Water, Height = 0 }
            ]
        };

        _sut.IsCompatible(Desert, [mixed]).ShouldBeFalse();
        _sut.IsCompatible(Moon, [mixed]).ShouldBeFalse();
    }

    [Fact]
    public void ElevationAndHeights_DoNotIntroduceSeparateCapabilityFlags()
    {
        var hex = new Hex(new HexCoordinates(1, 1), 4);
        hex.AddTerrain(new ClearTerrain());
        hex.AddTerrain(new RoughTerrain());
        var map = new BattleMapFactory().CreateEmpty(2, 2, Grasslands);
        ((BattleMap)map).AddHex(hex);

        _sut.IsCompatible(Desert, map).ShouldBeTrue();
        _sut.IsCompatible(Moon, map).ShouldBeTrue();
    }

    [Fact]
    public void ResolveEffectiveBiome_NormalizesKnownIncompatibleBiomeToLoadedGrasslands_ButPreservesUnknown()
    {
        var water = Data(MakaMekTerrains.Water);

        _sut.ResolveEffectiveBiome(Desert, water).ShouldBe(Grasslands);
        _sut.ResolveEffectiveBiome(Moon, water).ShouldBe(Grasslands);
        _sut.ResolveEffectiveBiome("custom.unknown", water).ShouldBe("custom.unknown");
        _sut.ResolveEffectiveBiome(Desert, Data(MakaMekTerrains.Rough)).ShouldBe(Desert);
    }

    [Fact]
    public void ResolveEffectiveBiome_DoesNotAssumeGrasslandsFallbackIsAvailable()
    {
        var policy = new BiomeTerrainCompatibilityPolicy(new StubLookup((Desert, ClearAndRough)));

        policy.ResolveEffectiveBiome(Desert, Data(MakaMekTerrains.Water)).ShouldBe(Desert);
    }

    [Fact]
    public void ResolveEffectiveBiome_DoesNotUseIncompatibleFallback()
    {
        var policy = new BiomeTerrainCompatibilityPolicy(new StubLookup(
            (Desert, ClearAndRough),
            (Grasslands, CustomClearOnly)));

        policy.ResolveEffectiveBiome(Desert, Data(MakaMekTerrains.Water)).ShouldBe(Desert);
    }

    [Fact]
    public void ResolveEffectiveBiome_UsesCompatibleRestrictedFallback()
    {
        var roughOnly = new HashSet<MakaMekTerrains> { MakaMekTerrains.Rough };
        var policy = new BiomeTerrainCompatibilityPolicy(new StubLookup(
            (Desert, roughOnly),
            (Grasslands, CustomClearOnly)));

        policy.ResolveEffectiveBiome(Desert, Data(MakaMekTerrains.Clear)).ShouldBe(Grasslands);
    }

    [Fact]
    public void CreateFromData_NormalizesIncompatibleDesertBiome_PreservingSparseData()
    {
        var factory = new BattleMapFactory(compatibilityPolicy: _sut);
        var mapData = new BattleMapData
        {
            Biome = Desert,
            HexData =
            [
                new HexData
                {
                    Coordinates = new HexCoordinateData(1, 1),
                    Level = 2,
                    Terrains = [new TerrainData { Type = MakaMekTerrains.Rough }]
                },
                new HexData
                {
                    Coordinates = new HexCoordinateData(8, 7),
                    Level = 1,
                    Terrains =
                    [
                        new TerrainData { Type = MakaMekTerrains.Water, Height = 0 },
                        new TerrainData { Type = MakaMekTerrains.Bridge, Height = 3, ConstructionFactor = 25 }
                    ]
                }
            ]
        };

        var map = factory.CreateFromData(mapData);

        map.Width.ShouldBe(8);
        map.Height.ShouldBe(7);
        map.Biome.ShouldBe(Grasslands);
        map.GetHexes().Count().ShouldBe(2);

        var first = map.GetHex(new HexCoordinates(1, 1)).ShouldNotBeNull();
        first.Biome.ShouldBe(Grasslands);
        first.Level.ShouldBe(2);
        first.GetTerrain(MakaMekTerrains.Rough).ShouldNotBeNull();

        var second = map.GetHex(new HexCoordinates(8, 7)).ShouldNotBeNull();
        second.Biome.ShouldBe(Grasslands);
        second.Level.ShouldBe(1);
        second.GetTerrain(MakaMekTerrains.Water).ShouldNotBeNull().Height.ShouldBe(0);
        var bridge = second.GetTerrain(MakaMekTerrains.Bridge).ShouldNotBeNull();
        bridge.Height.ShouldBe(3);
        second.ToData().Terrains.Single(t => t.Type == MakaMekTerrains.Bridge)
            .ConstructionFactor.ShouldBe(25);
    }

    [Fact]
    public void CreateFromData_KeepsCompatibleDeclaredBiome_AndStampsHexes()
    {
        var factory = new BattleMapFactory(compatibilityPolicy: _sut);
        var mapData = new BattleMapData
        {
            Biome = Moon,
            HexData = Data(MakaMekTerrains.Rough)
        };

        var map = factory.CreateFromData(mapData);

        map.Biome.ShouldBe(Moon);
        map.GetHex(new HexCoordinates(1, 1)).ShouldNotBeNull().Biome.ShouldBe(Moon);
    }

    [Fact]
    public void CreateFromData_PreservesUnloadedDeclaredBiome()
    {
        var factory = new BattleMapFactory(compatibilityPolicy: _sut);
        var mapData = new BattleMapData
        {
            Biome = "custom.unknown",
            HexData = Data(MakaMekTerrains.Water)
        };

        factory.CreateFromData(mapData).Biome.ShouldBe("custom.unknown");
    }

    [Fact]
    public void CreateWithBiome_RejectsUnknownTarget_BeforeCopying()
    {
        var source = new BattleMapFactory().CreateEmpty(3, 3, Grasslands);
        var sut = new BattleMapFactory(compatibilityPolicy: _sut);

        var exception = Should.Throw<ArgumentException>(() => sut.CreateWithBiome(source, "custom.missing"));

        exception.ParamName.ShouldBe("biomeId");
    }

    [Fact]
    public void CreateWithBiome_RejectsIncompatibleTarget_BeforeCopying()
    {
        var source = new BattleMapFactory().CreateEmpty(3, 3, Grasslands);
        ((BattleMap)source).AddHex(HexWith(new HexCoordinates(1, 1), new WaterTerrain(0)));
        var sut = new BattleMapFactory(compatibilityPolicy: _sut);

        Should.Throw<InvalidOperationException>(() => sut.CreateWithBiome(source, Moon));
        source.Biome.ShouldBe(Grasslands);
    }

    [Fact]
    public void CreateWithBiome_AllowsRestrictedTarget_WhenMapOnlyUsesSupportedTerrains()
    {
        var source = new BattleMapFactory().CreateEmpty(3, 3, Grasslands);
        ((BattleMap)source).AddHex(HexWith(new HexCoordinates(1, 1), new ClearTerrain(), new RoughTerrain()));
        var sut = new BattleMapFactory(compatibilityPolicy: _sut);

        var copy = sut.CreateWithBiome(source, Desert);

        copy.Biome.ShouldBe(Desert);
        copy.GetHex(new HexCoordinates(1, 1)).ShouldNotBeNull().Biome.ShouldBe(Desert);
        copy.GetHex(new HexCoordinates(1, 1))!.HasTerrain(MakaMekTerrains.Rough).ShouldBeTrue();
    }

    [Fact]
    public void NormalizeBiome_ReturnsSameMapWhenCompatibleOrUnloaded_AndCopyWhenIncompatible()
    {
        var sut = new BattleMapFactory(compatibilityPolicy: _sut);
        var compatible = sut.CreateEmpty(2, 2, Desert);
        sut.NormalizeBiome(compatible).ShouldBeSameAs(compatible);

        var unloaded = sut.CreateEmpty(2, 2, "custom.unknown");
        sut.NormalizeBiome(unloaded).ShouldBeSameAs(unloaded);

        var incompatible = sut.CreateEmpty(2, 2, Desert);
        ((BattleMap)incompatible).AddHex(HexWith(new HexCoordinates(1, 1), new LightWoodsTerrain()));

        var normalized = sut.NormalizeBiome(incompatible);

        normalized.ShouldNotBeSameAs(incompatible);
        normalized.Biome.ShouldBe(Grasslands);
        normalized.GetHex(new HexCoordinates(1, 1)).ShouldNotBeNull().Biome.ShouldBe(Grasslands);
        incompatible.Biome.ShouldBe(Desert);
    }

    private static List<HexData> Data(MakaMekTerrains terrain) =>
    [
        new HexData
        {
            Coordinates = new HexCoordinateData(1, 1),
            Terrains = [new TerrainData { Type = terrain }]
        }
    ];

    private static Hex HexWith(HexCoordinates coordinates, params Terrain[] terrains)
    {
        var hex = new Hex(coordinates);
        foreach (var terrain in terrains)
        {
            hex.AddTerrain(terrain);
        }

        return hex;
    }

    private sealed class StubLookup : IBiomeTerrainSupportLookup
    {
        private readonly Dictionary<string, IReadOnlySet<MakaMekTerrains>?> _decks;

        public StubLookup(params (string Id, IReadOnlySet<MakaMekTerrains>? Supported)[] entries)
        {
            _decks = entries.ToDictionary(entry => entry.Id, entry => entry.Supported);
        }

        public bool TryGetSupportedTerrains(
            string biomeId,
            out IReadOnlySet<MakaMekTerrains>? supportedTerrains) =>
            _decks.TryGetValue(biomeId, out supportedTerrains);
    }
}
