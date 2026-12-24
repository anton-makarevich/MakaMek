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

    [Fact]
    public async Task LoadBiomesAsync_ShouldReadTypedSupportAndNames()
    {
        var customSupport = new HashSet<MakaMekTerrains> { MakaMekTerrains.Clear, MakaMekTerrains.Road };
        _terrainAssetService.GetLoadedBiomes().Returns(
            Task.FromResult<IEnumerable<string>>(
            [
                BiomeIds.Grasslands,
                BiomeIds.Desert,
                "custom.restricted",
                "custom.legacy"
            ]));
        _terrainAssetService.GetBiomeManifest(BiomeIds.Grasslands).Returns(
            Task.FromResult<BiomeManifest?>(new BiomeManifest { Id = BiomeIds.Grasslands, Name = "Grasslands" }));
        _terrainAssetService.GetBiomeManifest(BiomeIds.Desert).Returns(
            Task.FromResult<BiomeManifest?>(new BiomeManifest { Id = BiomeIds.Desert, Name = "Desert" }));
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
        options.Single(option => option.Id == BiomeIds.Grasslands).SupportedTerrains.ShouldBeNull();
        options.Single(option => option.Id == BiomeIds.Desert).SupportedTerrains
            .ShouldNotBeNull().ShouldBe(
                [MakaMekTerrains.Clear, MakaMekTerrains.Rough],
                ignoreOrder: true);
        options.Single(option => option.Id == "custom.restricted").SupportedTerrains
            .ShouldBe(customSupport);
        options.Single(option => option.Id == "custom.legacy").SupportedTerrains.ShouldBeNull();
    }
}
