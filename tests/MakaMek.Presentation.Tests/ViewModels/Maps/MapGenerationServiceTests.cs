using NSubstitute;
using Sanet.MakaMek.Assets.Models.Terrains;
using Sanet.MakaMek.Assets.Services;
using Sanet.MakaMek.Core.Services;
using Sanet.MakaMek.Map.Factories;
using Sanet.MakaMek.Map.Models;
using Sanet.MakaMek.Map.Models.Terrains;
using Sanet.MakaMek.Presentation.ViewModels.Maps;
using Sanet.MakaMek.Presentation;
using Shouldly;

namespace Sanet.MakaMek.Presentation.Tests.ViewModels.Maps;

public class MapGenerationServiceTests
{
    private readonly IBattleMapFactory _mapFactory = Substitute.For<IBattleMapFactory>();
    private readonly IMapPreviewRenderer _previewRenderer = Substitute.For<IMapPreviewRenderer>();
    private readonly ITerrainAssetService _terrainAssetService = Substitute.For<ITerrainAssetService>();

    private const string Grasslands = "makamek.biomes.grasslands";
    private const string Desert = "makamek.biomes.desert";

    [Fact]
    public async Task LoadBiomesAsync_ShouldReadTypedSupportAndNamesFromManifests()
    {
        var desertSupport = new HashSet<MakaMekTerrains> { MakaMekTerrains.Clear, MakaMekTerrains.Rough };
        var customSupport = new HashSet<MakaMekTerrains> { MakaMekTerrains.Clear, MakaMekTerrains.Road };
        _terrainAssetService.GetLoadedBiomes().Returns(
            Task.FromResult<IEnumerable<string>>(
            [
                Grasslands,
                Desert,
                "custom.restricted",
                "custom.legacy"
            ]));
        _terrainAssetService.GetBiomeManifest(Grasslands).Returns(
            Task.FromResult<BiomeManifest?>(new BiomeManifest { Id = Grasslands, Name = "Grasslands" }));
        _terrainAssetService.GetBiomeManifest(Desert).Returns(
            Task.FromResult<BiomeManifest?>
            (
                new BiomeManifest { Id = Desert, Name = "Desert", SupportedTerrains = desertSupport }
            ));
        _terrainAssetService.GetBiomeManifest("custom.restricted").Returns(
            Task.FromResult<BiomeManifest?>(new BiomeManifest
            {
                Id = "custom.restricted",
                Name = "Custom Restricted",
                SupportedTerrains = customSupport
            }));
        _terrainAssetService.GetBiomeManifest("custom.legacy").Returns(
            Task.FromResult<BiomeManifest?>(new BiomeManifest { Id = "custom.legacy", Name = "Custom Legacy" }));

        var sut = new MapGenerationService(_mapFactory, _previewRenderer, _terrainAssetService);

        var options = await sut.LoadBiomesAsync();

        options.Select(option => option.Name).ShouldBe(
            ["Grasslands", "Desert", "Custom Restricted", "Custom Legacy"]);
        options.Single(option => option.Id == Grasslands).SupportedTerrains.ShouldBeNull();
        options.Single(option => option.Id == Desert).SupportedTerrains
            .ShouldBe(desertSupport);
        options.Single(option => option.Id == "custom.restricted").SupportedTerrains
            .ShouldBe(customSupport);
        options.Single(option => option.Id == "custom.legacy").SupportedTerrains.ShouldBeNull();
    }
}
