using Sanet.MakaMek.Map.Models;
using Sanet.MakaMek.Presentation.ViewModels;
using Shouldly;

namespace Sanet.MakaMek.Presentation.Tests.ViewModels;

public class MapPreviewItemTests
{
    [Fact]
    public void DefaultBiome_ReturnsMapBiome()
    {
        const string biome = "makamek.biomes.snow";
        var sut = new MapPreviewItem
        {
            Name = "Snow Map",
            Map = new BattleMap(2, 2, biome)
        };

        sut.DefaultBiome.ShouldBe(biome);
        sut.DefaultBiomeName.ShouldBe(biome);
    }
}
