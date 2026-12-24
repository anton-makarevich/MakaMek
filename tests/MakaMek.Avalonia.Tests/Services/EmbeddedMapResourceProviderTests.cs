using System.Text;
using Microsoft.Extensions.Logging;
using NSubstitute;
using Sanet.MakaMek.Assets.ResourceProviders;
using Sanet.MakaMek.Map.Data;
using Sanet.MakaMek.Services.Avalonia;
using Shouldly;

namespace MakaMek.Avalonia.Tests.Services;

public class EmbeddedMapResourceProviderTests
{
    [Fact]
    public async Task GetAvailableMapsAsync_ReadsSourceAndJoinColumnFromEmbeddedJson()
    {
        const string mapJson = """
                               {
                                 "Biome": "makamek.biomes.grasslands",
                                 "Source": "  Map Set 2  ",
                                 "HexData": [
                                   {
                                     "Coordinates": { "Q": 1, "R": 1 },
                                     "Terrains": [{ "Type": 0 }],
                                     "Level": 0
                                   }
                                 ],
                                 "JoinColumn": [
                                   {
                                     "Coordinates": { "Q": 16, "R": 1 },
                                     "Terrains": [{ "Type": 0 }],
                                     "Level": 0
                                   }
                                 ]
                               }
                               """;
        var streamProvider = CreateProvider(("Test.Resources.Maps.sample.json", mapJson));
        var sut = new EmbeddedMapResourceProvider(Substitute.For<ILogger<EmbeddedMapResourceProvider>>(), streamProvider);

        var maps = await sut.GetAvailableMapsAsync();

        var map = maps.ShouldHaveSingleItem();
        map.Name.ShouldBe("sample");
        map.MapData.Source.ShouldBe("Map Set 2");
        map.MapData.JoinColumn.ShouldNotBeNull();
        map.MapData.JoinColumn.ShouldHaveSingleItem().Coordinates.ShouldBe(new HexCoordinateData(16, 1));
    }

    [Fact]
    public async Task GetAvailableMapsAsync_WithoutMetadata_UsesDefaults()
    {
        const string mapJson = """
                               {
                                 "HexData": [
                                   {
                                     "Coordinates": { "Q": 1, "R": 1 },
                                     "Terrains": [{ "Type": 0 }],
                                     "Level": 0
                                   }
                                 ]
                               }
                               """;
        var streamProvider = CreateProvider(("Test.Resources.Maps.old.json", mapJson));
        var sut = new EmbeddedMapResourceProvider(Substitute.For<ILogger<EmbeddedMapResourceProvider>>(), streamProvider);

        var maps = await sut.GetAvailableMapsAsync();

        var map = maps.ShouldHaveSingleItem();
        map.MapData.Source.ShouldBe("custom");
        map.MapData.JoinColumn.ShouldBeNull();
    }

    private static IResourceStreamProvider CreateProvider(params (string Id, string Json)[] resources)
    {
        var provider = Substitute.For<IResourceStreamProvider>();
        provider.GetAvailableResourceIds()
            .Returns(Task.FromResult<IEnumerable<string>>(resources.Select(resource => resource.Id)));
        foreach (var (id, json) in resources)
        {
            provider.GetResourceStream(id)
                .Returns(_ => Task.FromResult<Stream?>(new MemoryStream(Encoding.UTF8.GetBytes(json))));
        }

        return provider;
    }
}
