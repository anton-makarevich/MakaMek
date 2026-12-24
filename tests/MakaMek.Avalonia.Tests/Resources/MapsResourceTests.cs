using System.Text.Json;
using Sanet.MakaMek.Avalonia;
using Sanet.MakaMek.Map.Data;
using Sanet.MakaMek.Map.Factories;
using Sanet.MakaMek.Map.Models.Terrains;
using Shouldly;

namespace MakaMek.Avalonia.Tests.Resources;

public class MapsResourceTests
{
    [Fact]
    public void EmbeddedMaps_AreValidStandardMaps()
    {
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
            data.Source.ShouldNotBeNullOrWhiteSpace(resourceName);
            data.Source.ShouldNotBe(BattleMapData.DefaultSource, resourceName);
            ValidateHexes(data.HexData, 1, 15, resourceName);
            if (data.JoinColumn is not null)
            {
                ValidateHexes(data.JoinColumn, 16, 16, resourceName + " JoinColumn");
            }

            var map = new BattleMapFactory().CreateFromData(data);
            map.Width.ShouldBe(15, resourceName);
            map.Height.ShouldBe(17, resourceName);
            map.GetHexes().Count().ShouldBe(255, resourceName);
        }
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
