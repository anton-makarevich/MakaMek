using Sanet.MakaMek.Map.Data;
using Sanet.MakaMek.Map.Factories;
using Sanet.MakaMek.Map.Models;
using Sanet.MakaMek.Map.Models.Terrains;
using Shouldly;

namespace Sanet.MakaMek.Map.Tests.Models.Terrains;

public class BiomeTerrainCompatibilityPolicyTests
{
    private static readonly IReadOnlySet<MakaMekTerrains> ClearAndRough =
        new HashSet<MakaMekTerrains> { MakaMekTerrains.Clear, MakaMekTerrains.Rough };

    private static readonly IReadOnlySet<MakaMekTerrains> CustomClearOnly =
        new HashSet<MakaMekTerrains> { MakaMekTerrains.Clear };

    private readonly BiomeTerrainCompatibilityPolicy _sut = new();

    [Fact]
    public void BuiltInSupport_DesertAndMoonAllowOnlyClearAndRough_AndGrasslandsIsUniversal()
    {
        _sut.IsKnownBiome(BiomeIds.Desert).ShouldBeTrue();
        _sut.IsKnownBiome(BiomeIds.Moon).ShouldBeTrue();
        _sut.IsKnownBiome(BiomeIds.Grasslands).ShouldBeTrue();
        _sut.IsKnownBiome("custom.missing").ShouldBeFalse();

        _sut.GetSupportedTerrains(BiomeIds.Desert).ShouldBe(ClearAndRough, ignoreOrder: true);
        _sut.GetSupportedTerrains(BiomeIds.Moon).ShouldBe(ClearAndRough, ignoreOrder: true);
        _sut.GetSupportedTerrains(BiomeIds.Grasslands).ShouldBeNull();
        _sut.GetSupportedTerrains(BiomeIds.Snow).ShouldBeNull();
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
        _sut.IsCompatible(BiomeIds.Desert, Data(terrain)).ShouldBeTrue();
        _sut.IsCompatible(BiomeIds.Moon, Data(terrain)).ShouldBeTrue();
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
        _sut.IsCompatible(BiomeIds.Moon, Data(terrain)).ShouldBeFalse();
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

        _sut.IsCompatible(BiomeIds.Desert, [mixed]).ShouldBeFalse();
        _sut.IsCompatible(BiomeIds.Moon, [mixed]).ShouldBeFalse();
    }

    [Fact]
    public void ElevationAndHeights_DoNotIntroduceSeparateCapabilityFlags()
    {
        var hex = new Hex(new HexCoordinates(1, 1), 4);
        hex.AddTerrain(new ClearTerrain());
        hex.AddTerrain(new RoughTerrain());
        var map = new BattleMapFactory().CreateEmpty(2, 2, BiomeIds.Grasslands);
        ((BattleMap)map).AddHex(hex);

        _sut.IsCompatible(BiomeIds.Desert, map).ShouldBeTrue();
        _sut.IsCompatible(BiomeIds.Moon, map).ShouldBeTrue();
    }

    [Fact]
    public void ResolveEffectiveBiome_NormalizesKnownIncompatibleBiomeToGrasslands_ButPreservesUnknown()
    {
        var water = Data(MakaMekTerrains.Water);

        _sut.ResolveEffectiveBiome(BiomeIds.Desert, water).ShouldBe(BiomeIds.Grasslands);
        _sut.ResolveEffectiveBiome(BiomeIds.Moon, water).ShouldBe(BiomeIds.Grasslands);
        _sut.ResolveEffectiveBiome("custom.unknown", water).ShouldBe("custom.unknown");
        _sut.ResolveEffectiveBiome(BiomeIds.Desert, Data(MakaMekTerrains.Rough)).ShouldBe(BiomeIds.Desert);
    }

    [Fact]
    public void CreateFromData_NormalizesIncompatibleDesertBiome_PreservingSparseData()
    {
        var mapData = new BattleMapData
        {
            Biome = BiomeIds.Desert,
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

        var map = new BattleMapFactory().CreateFromData(mapData);

        map.Width.ShouldBe(8);
        map.Height.ShouldBe(7);
        map.Biome.ShouldBe(BiomeIds.Grasslands);
        map.GetHexes().Count().ShouldBe(2);

        var first = map.GetHex(new HexCoordinates(1, 1)).ShouldNotBeNull();
        first.Biome.ShouldBe(BiomeIds.Grasslands);
        first.Level.ShouldBe(2);
        first.GetTerrain(MakaMekTerrains.Rough).ShouldNotBeNull();

        var second = map.GetHex(new HexCoordinates(8, 7)).ShouldNotBeNull();
        second.Biome.ShouldBe(BiomeIds.Grasslands);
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
        var mapData = new BattleMapData
        {
            Biome = BiomeIds.Moon,
            HexData = Data(MakaMekTerrains.Rough)
        };

        var map = new BattleMapFactory().CreateFromData(mapData);

        map.Biome.ShouldBe(BiomeIds.Moon);
        map.GetHex(new HexCoordinates(1, 1)).ShouldNotBeNull().Biome.ShouldBe(BiomeIds.Moon);
    }

    [Fact]
    public void CreateWithBiome_RejectsUnknownTarget_BeforeCopying()
    {
        var source = new BattleMapFactory().CreateEmpty(3, 3, BiomeIds.Grasslands);
        var sut = new BattleMapFactory();

        var exception = Should.Throw<ArgumentException>(() => sut.CreateWithBiome(source, "custom.missing"));

        exception.ParamName.ShouldBe("biomeId");
    }

    [Fact]
    public void CreateWithBiome_RejectsIncompatibleTarget_BeforeCopying()
    {
        var source = new BattleMapFactory().CreateEmpty(3, 3, BiomeIds.Grasslands);
        ((BattleMap)source).AddHex(HexWith(new HexCoordinates(1, 1), new WaterTerrain(0)));
        var sut = new BattleMapFactory();

        Should.Throw<InvalidOperationException>(() => sut.CreateWithBiome(source, BiomeIds.Moon));
        source.Biome.ShouldBe(BiomeIds.Grasslands);
    }

    [Fact]
    public void CreateWithBiome_AllowsRestrictedTarget_WhenMapOnlyUsesSupportedTerrains()
    {
        var source = new BattleMapFactory().CreateEmpty(3, 3, BiomeIds.Grasslands);
        ((BattleMap)source).AddHex(HexWith(new HexCoordinates(1, 1), new ClearTerrain(), new RoughTerrain()));
        var sut = new BattleMapFactory();

        var copy = sut.CreateWithBiome(source, BiomeIds.Desert);

        copy.Biome.ShouldBe(BiomeIds.Desert);
        copy.GetHex(new HexCoordinates(1, 1)).ShouldNotBeNull().Biome.ShouldBe(BiomeIds.Desert);
        copy.GetHex(new HexCoordinates(1, 1))!.HasTerrain(MakaMekTerrains.Rough).ShouldBeTrue();
    }

    [Fact]
    public void NormalizeBiome_ReturnsSameMapWhenCompatible_AndCopyWhenIncompatible()
    {
        var sut = new BattleMapFactory();
        var compatible = sut.CreateEmpty(2, 2, BiomeIds.Desert);
        sut.NormalizeBiome(compatible).ShouldBeSameAs(compatible);

        var incompatible = sut.CreateEmpty(2, 2, BiomeIds.Desert);
        ((BattleMap)incompatible).AddHex(HexWith(new HexCoordinates(1, 1), new LightWoodsTerrain()));

        var normalized = sut.NormalizeBiome(incompatible);

        normalized.ShouldNotBeSameAs(incompatible);
        normalized.Biome.ShouldBe(BiomeIds.Grasslands);
        normalized.GetHex(new HexCoordinates(1, 1)).ShouldNotBeNull().Biome.ShouldBe(BiomeIds.Grasslands);
        incompatible.Biome.ShouldBe(BiomeIds.Desert);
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
