using System.IO.Compression;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using Sanet.MakaMek.Assets.Models.Terrains;
using Sanet.MakaMek.Assets.ResourceProviders;
using Sanet.MakaMek.Assets.Services;
using Sanet.MakaMek.Assets.Services.PackageReaders;
using Sanet.MakaMek.Map.Models;
using Sanet.MakaMek.Map.Models.Terrains;
using Shouldly;

namespace Sanet.MakaMek.Assets.Tests.Services;

public class TerrainCachingServiceTests
{
    private readonly ILoggerFactory _loggerFactory= Substitute.For<ILoggerFactory>();
    private readonly TerrainCachingService _sut;

    public TerrainCachingServiceTests()
    {
        _loggerFactory.CreateLogger(Arg.Any<string>())
            .Returns(Substitute.For<ILogger>());
        _sut = CreateService([]);
    }

    [Fact]
    public async Task LoadTerrainFromMmtxStream_ShouldLoadManifest()
    {
        // Arrange
        using var mmtxStream = CreateMmtxPackage();

        // Act
        var manifest = await _sut.LoadTerrainFromMmtxStream(mmtxStream);

        // Assert
        manifest.ShouldNotBeNull();
        manifest.Id.ShouldBe("test-biome");
        manifest.Name.ShouldBe("Test Biome");
        manifest.Version.ShouldBe("1.0.0");
        manifest.LabelsColor.ShouldBeNull();
    }

    [Fact]
    public async Task LoadTerrainFromMmtxStream_ShouldPreserveLabelsColor_WhenPresent()
    {
        // Arrange
        using var mmtxStream = CreateMmtxPackage(labelsColor: "#123aBc");

        // Act
        var manifest = await _sut.LoadTerrainFromMmtxStream(mmtxStream);

        // Assert
        manifest.ShouldNotBeNull();
        manifest.LabelsColor.ShouldBe("#123aBc");
    }

    [Theory]
    [InlineData("LabelsColor")]
    [InlineData("labelsColor")]
    [InlineData("LABELSCOLOR")]
    public async Task LoadTerrainFromMmtxStream_ShouldReadLabelsColor_CaseInsensitive(string propertyName)
    {
        // Arrange
        using var mmtxStream = CreateMmtxPackage(labelsColor: "#000000", labelsColorPropertyName: propertyName);

        // Act
        var manifest = await _sut.LoadTerrainFromMmtxStream(mmtxStream);

        // Assert
        manifest.ShouldNotBeNull();
        manifest.LabelsColor.ShouldBe("#000000");
    }

    [Theory]
    [InlineData(42)]
    [InlineData(true)]
    [InlineData(false)]
    public async Task LoadTerrainFromMmtxStream_ShouldIgnoreNonStringLabelsColor(object labelsColor)
    {
        // Arrange
        using var mmtxStream = CreateMmtxPackage(labelsColor: labelsColor);

        // Act
        var manifest = await _sut.LoadTerrainFromMmtxStream(mmtxStream);

        // Assert
        manifest.ShouldNotBeNull();
        manifest.LabelsColor.ShouldBeNull();
    }

    [Fact]
    public async Task LoadTerrainFromMmtxStream_ShouldReturnNull_WhenMissingManifest()
    {
        // Arrange
        using var mmtxStream = CreateMmtxPackageWithoutManifest();

        // Act
        var manifest = await _sut.LoadTerrainFromMmtxStream(mmtxStream);

        // Assert
        manifest.ShouldBeNull();
    }

    [Fact]
    public async Task LoadTerrainFromMmtxStream_ShouldReturnNull_WhenMissingBiomeId()
    {
        // Arrange
        using var mmtxStream = CreateMmtxPackage("");

        // Act
        var manifest = await _sut.LoadTerrainFromMmtxStream(mmtxStream);

        // Assert
        manifest.ShouldBeNull();
    }

    [Fact]
    public async Task LoadTerrainFromMmtxStream_ShouldReturnNull_WhenStreamIsNotValidZip()
    {
        // Arrange — random bytes are not a valid zip archive
        using var corruptStream = new MemoryStream([0x00, 0x01, 0x02, 0xFF, 0xFE]);

        // Act
        var manifest = await _sut.LoadTerrainFromMmtxStream(corruptStream);

        // Assert
        manifest.ShouldBeNull();
    }

    [Fact]
    public async Task LoadTerrainFromMmtxStream_ShouldLoadBaseTerrain()
    {
        // Arrange
        using var mmtxStream = CreateMmtxPackage(builder: MmtxPackageBuilder.Create().WithBaseTerrain(1));

        // Act
        await _sut.LoadTerrainFromMmtxStream(mmtxStream);
        var variants = await _sut.GetAvailableVariants("test-biome", TerrainAssetType.Base, "base");

        // Assert
        variants.Count.ShouldBe(1);
        variants.ShouldContain(1);
    }

    [Fact]
    public async Task LoadTerrainFromMmtxStream_ShouldLoadTerrainOverlays()
    {
        // Arrange
        using var mmtxStream = CreateMmtxPackage(builder: MmtxPackageBuilder.Create()
            .WithOverlay("lightwoods", 1)
            .WithOverlay("heavywoods", 1)
            .WithOverlay("rough", 0));

        // Act
        await _sut.LoadTerrainFromMmtxStream(mmtxStream);
        var lightwoodsVariants = await _sut.GetAvailableVariants("test-biome", TerrainAssetType.Overlay, "lightwoods");
        var heavyWoodsVariants = await _sut.GetAvailableVariants("test-biome", TerrainAssetType.Overlay, "heavywoods");
        var roughVariants = await _sut.GetAvailableVariants("test-biome", TerrainAssetType.Overlay, "rough");

        // Assert
        lightwoodsVariants.Count.ShouldBe(1);
        heavyWoodsVariants.Count.ShouldBe(1);
        roughVariants.Count.ShouldBe(1);
        roughVariants.ShouldContain(0); // rough.png has no suffix → variant 0
    }

    [Fact]
    public async Task LoadTerrainFromMmtxStream_ShouldLoadEdgeImages()
    {
        // Arrange
        using var mmtxStream = CreateMmtxPackage(builder: MmtxPackageBuilder.Create()
            .WithEdge("top", "0", 1)
            .WithEdge("bottom", "3", 1));

        // Act
        await _sut.LoadTerrainFromMmtxStream(mmtxStream);
        var topEdgeVariants = await _sut.GetAvailableVariants("test-biome", TerrainAssetType.EdgeTop, "0");
        var bottomEdgeVariants = await _sut.GetAvailableVariants("test-biome", TerrainAssetType.EdgeBottom, "3");

        // Assert
        topEdgeVariants.Count.ShouldBe(1);
        bottomEdgeVariants.Count.ShouldBe(1);
    }

    [Fact]
    public async Task LoadTerrainFromMmtxStream_ShouldSkipMalformedEdgeFiles()
    {
        // Arrange — edge entries with malformed names must be skipped, valid ones still loaded
        using var mmtxStream = CreateMmtxPackage(builder: MmtxPackageBuilder.Create()
            .WithRawEntry("edges/top.png", PngHeader())          // too few parts (no direction)
            .WithRawEntry("edges/top-0-1-2.png", PngHeader())    // too many parts
            .WithRawEntry("edges/side-0.png", PngHeader())       // invalid edge type
            .WithRawEntry("edges/top-abc.png", PngHeader())      // non-integer direction
            .WithEdge("top", "0", 1));                           // valid edge still loads

        // Act
        await _sut.LoadTerrainFromMmtxStream(mmtxStream);
        var topVariants = await _sut.GetAvailableVariants("test-biome", TerrainAssetType.EdgeTop, "0");
        var sideVariants = await _sut.GetAvailableVariants("test-biome", TerrainAssetType.EdgeTop, "side-0");
        var topNameVariants = await _sut.GetAvailableVariants("test-biome", TerrainAssetType.EdgeTop, "top");

        // Assert — malformed edge files are ignored entirely, valid edge is cached
        topVariants.Count.ShouldBe(1);
        topVariants.ShouldContain(1);
        sideVariants.Count.ShouldBe(0);
        topNameVariants.Count.ShouldBe(0);
    }

    [Fact]
    public async Task LoadTerrainFromMmtxStream_ShouldTreatOptionalAssetVariantsAsOneBased()
    {
        // Arrange
        using var mmtxStream = CreateMmtxPackage(builder: MmtxPackageBuilder.Create()
            .WithBaseTerrain(0, 1)
            .WithOverlay("lightwoods", 0, 2));

        // Act
        await _sut.LoadTerrainFromMmtxStream(mmtxStream);
        var baseVariants = await _sut.GetAvailableVariants("test-biome", TerrainAssetType.Base, "base");
        var lightwoodsVariants = await _sut.GetAvailableVariants("test-biome", TerrainAssetType.Overlay, "lightwoods");

        // Assert
        baseVariants.Count.ShouldBe(2);
        baseVariants.ShouldContain(0);
        baseVariants.ShouldContain(1);

        lightwoodsVariants.Count.ShouldBe(2);
        lightwoodsVariants.ShouldContain(0);
        lightwoodsVariants.ShouldContain(2);
    }

    [Fact]
    public async Task LoadTerrainFromMmtxStream_ShouldTreatOptionalEdgeVariantsAsOneBased()
    {
        // Arrange
        using var mmtxStream = CreateMmtxPackage(builder: MmtxPackageBuilder.Create()
            .WithEdge("top", "0", 0, 1)
            .WithEdge("bottom", "3", 2));

        // Act
        await _sut.LoadTerrainFromMmtxStream(mmtxStream);
        var topEdgeVariants = await _sut.GetAvailableVariants("test-biome", TerrainAssetType.EdgeTop, "0");
        var bottomEdgeVariants = await _sut.GetAvailableVariants("test-biome", TerrainAssetType.EdgeBottom, "3");

        // Assert
        topEdgeVariants.Count.ShouldBe(2);
        topEdgeVariants.ShouldContain(0);
        topEdgeVariants.ShouldContain(1);

        bottomEdgeVariants.Count.ShouldBe(1);
        bottomEdgeVariants.ShouldContain(2);
    }

    [Fact]
    public async Task LoadTerrainFromMmtxStream_ShouldLoadMultipleVariants()
    {
        // Arrange
        using var mmtxStream = CreateMmtxPackage(builder: MmtxPackageBuilder.Create().WithBaseTerrain(1, 2, 3));

        // Act
        await _sut.LoadTerrainFromMmtxStream(mmtxStream);
        var variants = await _sut.GetAvailableVariants("test-biome", TerrainAssetType.Base, "base");

        // Assert
        variants.Count.ShouldBe(3);
        variants.ShouldContain(1);
        variants.ShouldContain(2);
        variants.ShouldContain(3);
    }

    [Fact]
    public async Task GetBaseTerrainImage_ShouldReturnImage_WhenLoaded()
    {
        // Arrange
        using var mmtxStream = CreateMmtxPackage(builder: MmtxPackageBuilder.Create().WithBaseTerrain(1));
        await _sut.LoadTerrainFromMmtxStream(mmtxStream);

        // Act
        var image = await _sut.GetBaseBiomeImage("test-biome");

        // Assert
        image.ShouldNotBeNull();
        image.Length.ShouldBeGreaterThan(0);
    }

    [Fact]
    public async Task GetBaseTerrainImage_ShouldReturnNull_WhenBiomeNotLoaded()
    {
        // Act
        var image = await _sut.GetBaseBiomeImage("nonexistent-biome");

        // Assert
        image.ShouldBeNull();
    }

    [Fact]
    public async Task GetTerrainOverlayImage_ShouldReturnImage_WhenExists()
    {
        // Arrange
        using var mmtxStream = CreateMmtxPackage(builder: MmtxPackageBuilder.Create().WithOverlay("lightwoods", 1));
        await _sut.LoadTerrainFromMmtxStream(mmtxStream);

        // Act
        var image = await _sut.GetTerrainOverlayImage("test-biome", "lightwoods");

        // Assert
        image.ShouldNotBeNull();
    }

    [Fact]
    public async Task GetTerrainOverlayImage_ShouldReturnNull_WhenNotExists()
    {
        // Arrange
        using var mmtxStream = CreateMmtxPackage(builder: MmtxPackageBuilder.Create().WithOverlay("lightwoods", 1));
        await _sut.LoadTerrainFromMmtxStream(mmtxStream);

        // Act
        var image = await _sut.GetTerrainOverlayImage("test-biome", "nonexistent");

        // Assert
        image.ShouldBeNull();
    }

    [Fact]
    public async Task GetTerrainOverlayImage_ShouldReturnImage_ForRoughTerrain()
    {
        // Arrange — rough.png is a variant-0 asset (no suffix)
        using var mmtxStream = CreateMmtxPackage(builder: MmtxPackageBuilder.Create().WithOverlay("rough", 0));
        await _sut.LoadTerrainFromMmtxStream(mmtxStream);

        // Act
        var image = await _sut.GetTerrainOverlayImage("test-biome", "rough");

        // Assert
        image.ShouldNotBeNull();
        image.Length.ShouldBeGreaterThan(0);
    }

    [Fact]
    public async Task GetEdgeImage_ShouldReturnImage_WhenExists()
    {
        // Arrange
        using var mmtxStream = CreateMmtxPackage(builder: MmtxPackageBuilder.Create()
            .WithEdge("top", "0", 1)
            .WithEdge("bottom", "3", 1));
        await _sut.LoadTerrainFromMmtxStream(mmtxStream);
        var coordinates = new HexCoordinates(0, 0);

        // Act
        var image = await _sut.GetEdgeImage("test-biome", HexDirection.Top, TerrainAssetType.EdgeTop, coordinates);

        // Assert
        image.ShouldNotBeNull();
    }

    [Fact]
    public async Task GetEdgeImage_ShouldReturnNull_WhenInvalidEdgeType()
    {
        // Arrange
        using var mmtxStream = CreateMmtxPackage(builder: MmtxPackageBuilder.Create()
            .WithEdge("top", "0", 1)
            .WithEdge("bottom", "3", 1));
        await _sut.LoadTerrainFromMmtxStream(mmtxStream);
        var coordinates = new HexCoordinates(0, 0);

        // Act
        var image = await _sut.GetEdgeImage("test-biome", HexDirection.Top, TerrainAssetType.Base, coordinates);

        // Assert
        image.ShouldBeNull();
    }

    [Fact]
    public async Task GetEdgeImage_ShouldReturnConsistentVariant_ForSameCoordinates()
    {
        // Arrange
        using var mmtxStream = CreateMmtxPackage(builder: MmtxPackageBuilder.Create()
            .WithEdgeUniqueContent("top", "0", 1, 2, 3));
        await _sut.LoadTerrainFromMmtxStream(mmtxStream);
        var coordinates = new HexCoordinates(5, 10);

        // Act - Get the same edge twice
        var image1 = await _sut.GetEdgeImage("test-biome", HexDirection.Top, TerrainAssetType.EdgeTop, coordinates);
        var image2 = await _sut.GetEdgeImage("test-biome", HexDirection.Top, TerrainAssetType.EdgeTop, coordinates);

        // Assert - Should return the same variant (deterministic)
        image1.ShouldBe(image2);
    }

    [Fact]
    public async Task GetEdgeImage_ShouldUseMultipleVariants_AcrossDifferentCoordinates()
    {
        // Arrange
        using var mmtxStream = CreateMmtxPackage(builder: MmtxPackageBuilder.Create()
            .WithEdgeUniqueContent("top", "0", 1, 2, 3));
        await _sut.LoadTerrainFromMmtxStream(mmtxStream);

        // Act
        var distinctImages = new HashSet<string>();
        for (var i = 0; i < 32; i++)
        {
            var image = await _sut.GetEdgeImage(
                "test-biome",
                HexDirection.Top,
                TerrainAssetType.EdgeTop,
                new HexCoordinates(i, i * 7));
            image.ShouldNotBeNull();
            distinctImages.Add(Convert.ToHexString(image));
        }

        // Assert
        distinctImages.Count.ShouldBeGreaterThan(1);
    }

    [Fact]
    public async Task GetLoadedBiomes_ShouldReturnEmpty_WhenNothingLoaded()
    {
        // Act
        var biomes = await _sut.GetLoadedBiomes();

        // Assert
        biomes.ShouldBeEmpty();
    }

    [Fact]
    public async Task GetLoadedBiomes_ShouldReturnLoadedBiomes()
    {
        // Arrange
        using var mmtxStream1 = CreateMmtxPackage("biome1", "Biome 1");
        using var mmtxStream2 = CreateMmtxPackage("biome2", "Biome 2");
        await _sut.LoadTerrainFromMmtxStream(mmtxStream1);
        await _sut.LoadTerrainFromMmtxStream(mmtxStream2);

        // Act
        var biomes = (await _sut.GetLoadedBiomes()).ToList();

        // Assert
        biomes.Count.ShouldBe(2);
        biomes.ShouldContain("biome1");
        biomes.ShouldContain("biome2");
    }

    [Fact]
    public async Task GetBiomeManifest_ShouldReturnManifest_WhenLoaded()
    {
        // Arrange
        using var mmtxStream = CreateMmtxPackage("test-biome", "Test Biome", "2.0.0");
        await _sut.LoadTerrainFromMmtxStream(mmtxStream);

        // Act
        var manifest = await _sut.GetBiomeManifest("test-biome");

        // Assert
        manifest.ShouldNotBeNull();
        manifest.Version.ShouldBe("2.0.0");
    }

    [Fact]
    public async Task GetBiomeManifest_ShouldReturnNull_WhenNotLoaded()
    {
        // Act
        var manifest = await _sut.GetBiomeManifest("nonexistent");

        // Assert
        manifest.ShouldBeNull();
    }

    [Fact]
    public async Task ClearCache_ShouldClearAllData()
    {
        // Arrange
        using var mmtxStream = CreateMmtxPackage(builder: MmtxPackageBuilder.Create().WithBaseTerrain(1));
        await _sut.LoadTerrainFromMmtxStream(mmtxStream);

        // Act
        await _sut.ClearCache();
        var biomes = await _sut.GetLoadedBiomes();

        // Assert
        biomes.ShouldBeEmpty();
    }

    [Fact]
    public async Task LoadTerrainFromMmtxStream_ShouldIgnoreAssetWithNonIntegerVariant()
    {
        // Arrange
        using var mmtxStream = CreateMmtxPackage(builder: MmtxPackageBuilder.Create()
            .WithRawEntry("base-abc.png", PngHeader())
            .WithRawEntry("base.png", PngHeader()));

        // Act
        await _sut.LoadTerrainFromMmtxStream(mmtxStream);
        var variants = await _sut.GetAvailableVariants("test-biome", TerrainAssetType.Base, "base");
        var invalidVariants = await _sut.GetAvailableVariants("test-biome", TerrainAssetType.Base, "base-abc");

        // Assert - base-abc.png is skipped entirely; only base.png (variant 0) is loaded
        variants.Count.ShouldBe(1);
        variants.ShouldContain(0);
        invalidVariants.Count.ShouldBe(0);
    }

    [Fact]
    public async Task LoadTerrainFromMmtxStream_ShouldOverwriteDuplicateBiomeId()
    {
        // Arrange
        using var firstStream = CreateMmtxPackage(builder: MmtxPackageBuilder.Create().WithBaseTerrain(1));
        using var secondStream = CreateMmtxPackage(builder: MmtxPackageBuilder.Create().WithBaseTerrain(2));

        // Act - Load the first biome successfully
        var firstManifest = await _sut.LoadTerrainFromMmtxStream(firstStream);
        firstManifest.ShouldNotBeNull();

        // Attempt to load the duplicate biome (lower in the load order)
        var secondManifest = await _sut.LoadTerrainFromMmtxStream(secondStream);

        // Assert - the later package overwrites the earlier one (consistent duplicate policy)
        secondManifest.ShouldNotBeNull();

        // Verify only one biome is loaded
        var loadedBiomes = (await _sut.GetLoadedBiomes()).ToList();
        loadedBiomes.Count.ShouldBe(1);
        loadedBiomes.ShouldContain("test-biome");

        // Verify variants reflect the last loaded package
        var variants = await _sut.GetAvailableVariants("test-biome", TerrainAssetType.Base, "base");
        variants.Count.ShouldBe(1);
        variants.ShouldContain(2);
    }

    [Fact]
    public async Task GetWaterTextureImage_ShouldReturnImage_WhenExists()
    {
        // Arrange
        using var mmtxStream = CreateMmtxPackage(builder: MmtxPackageBuilder.Create()
            .WithWaterTexture("000001", 1));
        await _sut.LoadTerrainFromMmtxStream(mmtxStream);
        var canonicalBitmask = new CanonicalBitmaskResult(0b000001, 0);

        // Act
        var image = await _sut.GetWaterTextureImage("test-biome", canonicalBitmask);

        // Assert
        image.ShouldNotBeNull();
        image.Length.ShouldBeGreaterThan(0);
    }

    [Fact]
    public async Task GetWaterTextureImage_ShouldReturnNull_WhenBiomeNotLoaded()
    {
        // Arrange
        var canonicalBitmask = new CanonicalBitmaskResult(0b000001, 0);

        // Act
        var image = await _sut.GetWaterTextureImage("nonexistent-biome", canonicalBitmask);

        // Assert
        image.ShouldBeNull();
    }

    [Fact]
    public async Task GetWaterTextureImage_ShouldReturnNull_WhenNoWaterTextureForBitmask()
    {
        // Arrange
        using var mmtxStream = CreateMmtxPackage(builder: MmtxPackageBuilder.Create()
            .WithWaterTexture("000001", 1));
        await _sut.LoadTerrainFromMmtxStream(mmtxStream);
        var canonicalBitmask = new CanonicalBitmaskResult(0b111111, 0);

        // Act
        var image = await _sut.GetWaterTextureImage("test-biome", canonicalBitmask);

        // Assert
        image.ShouldBeNull();
    }

    [Fact]
    public async Task GetWaterTextureImage_ShouldLoadMultipleBitmasks()
    {
        // Arrange
        using var mmtxStream = CreateMmtxPackage(builder: MmtxPackageBuilder.Create()
            .WithWaterTexture("000001", 1)
            .WithWaterTexture("000011", 1));
        await _sut.LoadTerrainFromMmtxStream(mmtxStream);
        // Act
        var imageForMask1 = await _sut.GetWaterTextureImage("test-biome", new CanonicalBitmaskResult(0b000001, 0));
        var imageForMask3 = await _sut.GetWaterTextureImage("test-biome", new CanonicalBitmaskResult(0b000011, 0));
        // Assert
        imageForMask1.ShouldNotBeNull();
        imageForMask3.ShouldNotBeNull();
        imageForMask1.Length.ShouldBeGreaterThan(0);
        imageForMask3.Length.ShouldBeGreaterThan(0);
    }

    [Fact]
    public async Task GetRoadTextureImage_ShouldReturnImage_WhenExists()
    {
        // Arrange
        using var mmtxStream = CreateMmtxPackage(builder: MmtxPackageBuilder.Create()
            .WithRoadTexture("000001", 1));
        await _sut.LoadTerrainFromMmtxStream(mmtxStream);
        var canonicalBitmask = new CanonicalBitmaskResult(0b000001, 0);

        // Act
        var image = await _sut.GetRoadTextureImage("test-biome", canonicalBitmask);

        // Assert
        image.ShouldNotBeNull();
        image.Length.ShouldBeGreaterThan(0);
    }

    [Fact]
    public async Task GetRoadTextureImage_ShouldReturnNull_WhenBiomeNotLoaded()
    {
        // Arrange
        var canonicalBitmask = new CanonicalBitmaskResult(0b000001, 0);

        // Act
        var image = await _sut.GetRoadTextureImage("nonexistent-biome", canonicalBitmask);

        // Assert
        image.ShouldBeNull();
    }

    [Fact]
    public async Task GetRoadTextureImage_ShouldReturnNull_WhenNoRoadTextureForBitmask()
    {
        // Arrange
        using var mmtxStream = CreateMmtxPackage(builder: MmtxPackageBuilder.Create()
            .WithRoadTexture("000001", 1));
        await _sut.LoadTerrainFromMmtxStream(mmtxStream);
        var canonicalBitmask = new CanonicalBitmaskResult(0b111111, 0);

        // Act
        var image = await _sut.GetRoadTextureImage("test-biome", canonicalBitmask);

        // Assert
        image.ShouldBeNull();
    }

    [Fact]
    public async Task GetRoadTextureImage_ShouldLoadMultipleBitmasks()
    {
        // Arrange
        using var mmtxStream = CreateMmtxPackage(builder: MmtxPackageBuilder.Create()
            .WithRoadTexture("000001", 1)
            .WithRoadTexture("000011", 1));
        await _sut.LoadTerrainFromMmtxStream(mmtxStream);

        // Act
        var imageForMask1 = await _sut.GetRoadTextureImage("test-biome", new CanonicalBitmaskResult(0b000001, 0));
        var imageForMask3 = await _sut.GetRoadTextureImage("test-biome", new CanonicalBitmaskResult(0b000011, 0));

        // Assert
        imageForMask1.ShouldNotBeNull();
        imageForMask3.ShouldNotBeNull();
        imageForMask1.Length.ShouldBeGreaterThan(0);
        imageForMask3.Length.ShouldBeGreaterThan(0);
    }

    [Fact]
    public async Task StreamProvider_ShouldLoadBiome_WhenProviderReturnsValidMmtxStream()
    {
        // Arrange
        using var mmtxStream = CreateMmtxPackage("provider-biome", "Provider Biome",
            builder: MmtxPackageBuilder.Create().WithBaseTerrain(1));
        var provider = Substitute.For<IResourceStreamProvider>();
        provider.GetAvailableResourceIds().Returns(["resource1"]);
        provider.GetResourceStream("resource1").Returns(mmtxStream);
        var sut = CreateService([provider]);

        // Act
        var biomes = (await sut.GetLoadedBiomes()).ToList();

        // Assert
        biomes.Count.ShouldBe(1);
        biomes.ShouldContain("provider-biome");
        var variants = await sut.GetAvailableVariants("provider-biome", TerrainAssetType.Base, "base");
        variants.ShouldContain(1);
    }

    [Fact]
    public async Task StreamProvider_ShouldSkipGracefully_WhenGetResourceStreamReturnsNull()
    {
        // Arrange
        var provider = Substitute.For<IResourceStreamProvider>();
        provider.GetAvailableResourceIds().Returns(["resource1"]);
        provider.GetResourceStream("resource1").Returns((Stream?)null);
        var sut = CreateService([provider]);

        // Act
        var biomes = (await sut.GetLoadedBiomes()).ToList();

        // Assert
        biomes.ShouldBeEmpty();
    }

    [Fact]
    public async Task StreamProvider_ShouldLogErrorAndContinue_WhenGetResourceStreamThrows()
    {
        // Arrange
        using var validStream = CreateMmtxPackage("valid-biome", "Valid Biome",
            builder: MmtxPackageBuilder.Create().WithBaseTerrain(1));
        var failingProvider = Substitute.For<IResourceStreamProvider>();
        failingProvider.GetAvailableResourceIds().Returns(["bad-resource"]);
        failingProvider.GetResourceStream("bad-resource")
            .ThrowsAsync(new InvalidOperationException("corrupt package"));

        var validProvider = Substitute.For<IResourceStreamProvider>();
        validProvider.GetAvailableResourceIds().Returns(["valid-resource"]);
        validProvider.GetResourceStream("valid-resource").Returns(validStream);

        var sut = CreateService([failingProvider, validProvider]);

        // Act
        var biomes = (await sut.GetLoadedBiomes()).ToList();

        // Assert — the failing provider did not block the valid one
        biomes.Count.ShouldBe(1);
        biomes.ShouldContain("valid-biome");
    }

    [Fact]
    public async Task StreamProvider_ShouldHandleMultipleResources_SomeFailing()
    {
        // Arrange
        using var validStream = CreateMmtxPackage("ok-biome", "OK Biome",
            builder: MmtxPackageBuilder.Create().WithBaseTerrain(1));
        var provider = Substitute.For<IResourceStreamProvider>();
        provider.GetAvailableResourceIds().Returns(["bad", "good"]);
        provider.GetResourceStream("bad")
            .ThrowsAsync(new InvalidOperationException("bad resource"));
        provider.GetResourceStream("good").Returns(validStream);

        var sut = CreateService([provider]);

        // Act
        var biomes = (await sut.GetLoadedBiomes()).ToList();

        // Assert
        biomes.Count.ShouldBe(1);
        biomes.ShouldContain("ok-biome");
    }

    [Fact]
    public async Task StreamProvider_ShouldContinue_WhenGetAvailableResourceIdsThrows()
    {
        // Arrange
        using var validStream = CreateMmtxPackage("valid-biome", "Valid Biome",
            builder: MmtxPackageBuilder.Create().WithBaseTerrain(1));
        var failingProvider = Substitute.For<IResourceStreamProvider>();
        failingProvider.GetAvailableResourceIds()
            .ThrowsAsync(new InvalidOperationException("provider enumeration failed"));

        var validProvider = Substitute.For<IResourceStreamProvider>();
        validProvider.GetAvailableResourceIds().Returns(["valid-resource"]);
        validProvider.GetResourceStream("valid-resource").Returns(validStream);

        var sut = CreateService([failingProvider, validProvider]);

        // Act — the failing provider must not block enumeration of the valid one
        var biomes = (await sut.GetLoadedBiomes()).ToList();

        // Assert
        biomes.Count.ShouldBe(1);
        biomes.ShouldContain("valid-biome");
    }

    [Fact]
    public async Task StreamProvider_LaterProviderShouldOverwriteEarlier_WhenSameBiomeId()
    {
        // Arrange — provider1 serves biome "shared" with variant 1; provider2 (lower in list)
        // serves the same biome id with variant 2. The later provider must win.
        using var stream1 = CreateMmtxPackage("shared", "Biome Shared",
            builder: MmtxPackageBuilder.Create().WithBaseTerrain(1));
        var provider1 = Substitute.For<IResourceStreamProvider>();
        provider1.GetAvailableResourceIds().Returns(["resource1"]);
        provider1.GetResourceStream("resource1").Returns(stream1);

        using var stream2 = CreateMmtxPackage("shared", "Biome Shared Override",
            builder: MmtxPackageBuilder.Create().WithBaseTerrain(2));
        var provider2 = Substitute.For<IResourceStreamProvider>();
        provider2.GetAvailableResourceIds().Returns(["resource2"]);
        provider2.GetResourceStream("resource2").Returns(stream2);

        var sut = CreateService([provider1, provider2]);

        // Act
        var biomes = (await sut.GetLoadedBiomes()).ToList();
        var variants = await sut.GetAvailableVariants("shared", TerrainAssetType.Base, "base");
        var manifest = await sut.GetBiomeManifest("shared");

        // Assert — only one biome loaded, variant reflects the later (provider2) package
        biomes.Count.ShouldBe(1);
        biomes.ShouldContain("shared");
        variants.Count.ShouldBe(1);
        variants.ShouldContain(2);
        manifest.ShouldNotBeNull();
        manifest.Name.ShouldBe("Biome Shared Override");
        manifest.Version.ShouldBe("1.0.0"); // default version from CreateMmtxPackage
    }

    [Fact]
    public async Task GetCachedCount_ShouldReturnCountForProvider()
    {
        // Arrange
        using var stream1 = CreateMmtxPackage("biome-alpha", "Biome Alpha",
            builder: MmtxPackageBuilder.Create().WithBaseTerrain(1));
        var provider1 = Substitute.For<IResourceStreamProvider>();
        provider1.Id.Returns("alpha-provider");
        provider1.GetAvailableResourceIds().Returns(["resource1"]);
        provider1.GetResourceStream("resource1").Returns(stream1);

        using var stream2 = CreateMmtxPackage("biome-beta", "Biome Beta",
            builder: MmtxPackageBuilder.Create().WithBaseTerrain(1));
        var provider2 = Substitute.For<IResourceStreamProvider>();
        provider2.Id.Returns("beta-provider");
        provider2.GetAvailableResourceIds().Returns(["resource2"]);
        provider2.GetResourceStream("resource2").Returns(stream2);

        var sut = CreateService([provider1, provider2]);

        // Act
        await sut.GetLoadedBiomes();

        // Assert
        (await sut.GetCachedCount("alpha-provider")).ShouldBe(1);
        (await sut.GetCachedCount("beta-provider")).ShouldBe(1);
    }

    [Fact]
    public async Task GetCachedCount_WhenDuplicateBiomeOverwritten_AttributesToOverwritingProvider()
    {
        // Arrange — provider1 serves biome "shared" first; provider2 (lower in list) overwrites it
        using var stream1 = CreateMmtxPackage("shared", "Biome Shared",
            builder: MmtxPackageBuilder.Create().WithBaseTerrain(1));
        var provider1 = Substitute.For<IResourceStreamProvider>();
        provider1.Id.Returns("a");
        provider1.GetAvailableResourceIds().Returns(["resource1"]);
        provider1.GetResourceStream("resource1").Returns(stream1);

        using var stream2 = CreateMmtxPackage("shared", "Biome Shared Override",
            builder: MmtxPackageBuilder.Create().WithBaseTerrain(2));
        var provider2 = Substitute.For<IResourceStreamProvider>();
        provider2.Id.Returns("b");
        provider2.GetAvailableResourceIds().Returns(["resource2"]);
        provider2.GetResourceStream("resource2").Returns(stream2);

        var sut = CreateService([provider1, provider2]);

        // Act
        await sut.GetLoadedBiomes();

        // Assert — the overwriting provider owns the biome
        (await sut.GetCachedCount("a")).ShouldBe(0);
        (await sut.GetCachedCount("b")).ShouldBe(1);
        (await sut.GetCachedCount("unknown")).ShouldBe(0);
    }

    [Fact]
    public async Task GetCachedCount_WhenProviderIdNullOrEmpty_ReturnsZero()
    {
        // Arrange
        var sut = CreateService([]);

        // Act & Assert — no initialization is triggered for null/empty provider ids
        (await sut.GetCachedCount(null!)).ShouldBe(0);
        (await sut.GetCachedCount(string.Empty)).ShouldBe(0);
    }

    [Fact]
    public async Task GetCachedCount_WhenBiomeLoadedFromStream_IsNotAttributedToAnyProvider()
    {
        // Arrange — a stream-loaded biome has no provider id and must not contribute to any count
        using var mmtxStream = CreateMmtxPackage(builder: MmtxPackageBuilder.Create().WithBaseTerrain(1));
        var sut = CreateService([]);
        await sut.LoadTerrainFromMmtxStream(mmtxStream);

        // Act & Assert
        (await sut.GetCachedCount("any-provider")).ShouldBe(0);
    }

    [Fact]
    public async Task GetCachedCount_WhenProviderReplacedByStreamLoad_DoesNotAttributeOwnershipToOldProvider()
    {
        // Arrange — provider loads the biome, then a direct stream load replaces it
        using var stream1 = CreateMmtxPackage("biome-x", "Biome X",
            builder: MmtxPackageBuilder.Create().WithBaseTerrain(1));
        var provider = Substitute.For<IResourceStreamProvider>();
        provider.Id.Returns("old-provider");
        provider.GetAvailableResourceIds().Returns(["resource1"]);
        provider.GetResourceStream("resource1").Returns(stream1);

        var sut = CreateService([provider]);
        await sut.GetLoadedBiomes(); // triggers provider load

        // Act — replace the provider-loaded biome via direct stream (no provider id)
        using var stream2 = CreateMmtxPackage("biome-x", "Biome X Replaced",
            builder: MmtxPackageBuilder.Create().WithBaseTerrain(2));
        await sut.LoadTerrainFromMmtxStream(stream2);

        // Assert — old provider no longer owns the replaced biome
        (await sut.GetCachedCount("old-provider")).ShouldBe(0);
        var variants = await sut.GetAvailableVariants("biome-x", TerrainAssetType.Base, "base");
        variants.ShouldContain(2);
    }

    [Fact]
    public async Task StreamProvider_UniqueBiomesFromBothProviders_ShouldAllBePresent()
    {
        // Arrange — provider1 serves "biome-alpha", provider2 serves "biome-beta"
        using var stream1 = CreateMmtxPackage("biome-alpha", "Biome Alpha",
            builder: MmtxPackageBuilder.Create().WithBaseTerrain(1));
        var provider1 = Substitute.For<IResourceStreamProvider>();
        provider1.GetAvailableResourceIds().Returns(["resource1"]);
        provider1.GetResourceStream("resource1").Returns(stream1);

        using var stream2 = CreateMmtxPackage("biome-beta", "Biome Beta",
            builder: MmtxPackageBuilder.Create().WithBaseTerrain(1));
        var provider2 = Substitute.For<IResourceStreamProvider>();
        provider2.GetAvailableResourceIds().Returns(["resource2"]);
        provider2.GetResourceStream("resource2").Returns(stream2);

        var sut = CreateService([provider1, provider2]);

        // Act
        var biomes = (await sut.GetLoadedBiomes()).ToList();

        // Assert — both unique biomes from both providers are present
        biomes.Count.ShouldBe(2);
        biomes.ShouldContain("biome-alpha");
        biomes.ShouldContain("biome-beta");
    }

    [Fact]
    public async Task LoadTerrain_ShouldRaiseLoadProgressEvents_WithIncreasingCounts()
    {
        // Arrange
        const int biomeCount = 4;
        var resourceIds = Enumerable.Range(1, biomeCount).Select(i => $"resource-{i}").ToArray();
        var provider = Substitute.For<IResourceStreamProvider>();
        provider.GetAvailableResourceIds().Returns(resourceIds);
        provider.GetResourceStream(Arg.Any<string>())
            .Returns(ci => CreateMmtxPackage($"biome-{ci[0]}", $"Biome {ci[0]}"));

        var sut = CreateService([provider]);
        var progressEvents = new List<ResourceLoadProgressEventArgs>();
        sut.LoadProgress += (_, e) => progressEvents.Add(e);

        // Act
        var biomes = (await sut.GetLoadedBiomes()).ToList();

        // Assert
        progressEvents.ShouldNotBeEmpty();
        progressEvents[0].LoadedCount.ShouldBe(0);
        progressEvents[0].TotalCount.ShouldBe(biomeCount);
        progressEvents[^1].LoadedCount.ShouldBe(biomeCount);
        progressEvents[^1].TotalCount.ShouldBe(biomeCount);
        progressEvents.Select(e => e.LoadedCount).ShouldBeInOrder();
        biomes.Count.ShouldBe(biomeCount);
    }

    [Fact]
    public async Task SetProviders_ShouldReplaceProviderSet_AndForceReinitialization()
    {
        // Arrange
        using var streamA = CreateMmtxPackage("biome-a", "Biome A", builder: MmtxPackageBuilder.Create().WithBaseTerrain(1));
        var providerA = Substitute.For<IResourceStreamProvider>();
        providerA.GetAvailableResourceIds().Returns(["resourceA"]);
        providerA.GetResourceStream("resourceA").Returns(streamA);

        using var streamB = CreateMmtxPackage("biome-b", "Biome B", builder: MmtxPackageBuilder.Create().WithBaseTerrain(1));
        var providerB = Substitute.For<IResourceStreamProvider>();
        providerB.GetAvailableResourceIds().Returns(["resourceB"]);
        providerB.GetResourceStream("resourceB").Returns(streamB);

        var sut = CreateService([providerA]);

        // Act
        var biomesBefore = (await sut.GetLoadedBiomes()).ToList();
        await sut.SetProviders([providerB]);
        var biomesAfter = (await sut.GetLoadedBiomes()).ToList();

        // Assert
        biomesBefore.ShouldContain("biome-a");
        biomesAfter.ShouldContain("biome-b");
        biomesAfter.ShouldNotContain("biome-a");
    }

    [Fact]
    public async Task ReloadProviders_ShouldReinitialize_FromCurrentProviders()
    {
        // Arrange
        using var stream1 = CreateMmtxPackage("biome-a", "Biome A", builder: MmtxPackageBuilder.Create().WithBaseTerrain(1));
        using var stream2 = CreateMmtxPackage("biome-a", "Biome A", builder: MmtxPackageBuilder.Create().WithBaseTerrain(1));
        var provider = Substitute.For<IResourceStreamProvider>();
        provider.GetAvailableResourceIds().Returns(["resourceA"]);
        provider.GetResourceStream("resourceA").Returns(stream1, stream2);

        var sut = CreateService([provider]);
        await sut.GetLoadedBiomes();

        // Act
        await sut.ReloadProviders();

        // Assert - reload re-enumerates the provider
        await provider.Received(2).GetAvailableResourceIds();
    }

    [Fact]
    public async Task ConcurrentReloadAndAccess_ShouldNotCorruptState()
    {
        // Arrange
        const int biomeCount = 5;
        var provider = Substitute.For<IResourceStreamProvider>();
        provider.GetAvailableResourceIds().Returns(
            Enumerable.Range(1, biomeCount).Select(i => $"resource-{i}").ToArray());
        provider.GetResourceStream(Arg.Any<string>())
            .Returns(ci => CreateMmtxPackage($"biome-{ci[0]}", $"Biome {ci[0]}"));

        var sut = CreateService([provider]);

        // Act - hammer reloads and reads concurrently
        var reloadTask = Task.Run(async () =>
        {
            for (var i = 0; i < 25; i++)
            {
                await sut.ReloadProviders();
            }
        });

        var readTask = Task.Run(async () =>
        {
            for (var i = 0; i < 25; i++)
            {
                await sut.GetLoadedBiomes();
            }
        });

        await Task.WhenAll(reloadTask, readTask);

        // Assert - state is consistent after concurrent operations
        var biomes = (await sut.GetLoadedBiomes()).ToList();
        biomes.Count.ShouldBe(biomeCount);
    }

    [Fact]
    public async Task GetBaseBiomeImage_ShouldReturnRequestedVariant_WhenVariantIsSpecified()
    {
        // Arrange — two base variants with distinguishable content
        byte[] variantOneImage = [.. PngHeader(), 0x01];
        byte[] variantTwoImage = [.. PngHeader(), 0x02];
        using var mmtxStream = CreateMmtxPackage(builder: MmtxPackageBuilder.Create()
            .WithRawEntry("base-1.png", variantOneImage)
            .WithRawEntry("base-2.png", variantTwoImage));
        await _sut.LoadTerrainFromMmtxStream(mmtxStream);

        // Act
        var image = await _sut.GetBaseBiomeImage("test-biome", variant: 2);

        // Assert — the explicitly requested variant wins over deterministic selection
        image.ShouldBe(variantTwoImage);
    }

    [Fact]
    public async Task LoadTerrainFromMmtxStream_ShouldOverwriteDuplicateAssetWithLastEntry()
    {
        // Arrange — packages may carry the same asset twice (e.g. entries differing only by case),
        // which both normalize to the same cache key
        byte[] firstImage = [.. PngHeader(), 0x01];
        byte[] lastImage = [.. PngHeader(), 0x02];
        using var mmtxStream = CreateMmtxPackage(builder: MmtxPackageBuilder.Create()
            .WithRawEntry("base.png", firstImage)
            .WithRawEntry("Base.png", lastImage));

        // Act
        await _sut.LoadTerrainFromMmtxStream(mmtxStream);
        var image = await _sut.GetBaseBiomeImage("test-biome");

        // Assert — the later entry overwrites the earlier one instead of being dropped
        image.ShouldBe(lastImage);
    }

    [Fact]
    public async Task Constructor_WithLazyProviders_ShouldResolveProvidersOnFirstAccessOnly()
    {
        // Arrange
        using var mmtxStream = CreateMmtxPackage("lazy-biome", "Lazy Biome",
            builder: MmtxPackageBuilder.Create().WithBaseTerrain(1));
        var provider = Substitute.For<IResourceStreamProvider>();
        provider.GetAvailableResourceIds().Returns(["resource1"]);
        provider.GetResourceStream("resource1").Returns(mmtxStream);

        var factoryCalls = 0;
        var sut = CreateService([], () =>
        {
            factoryCalls++;
            return Task.FromResult<IReadOnlyList<IResourceStreamProvider>>([provider]);
        });

        // Act & Assert — construction must not resolve providers
        factoryCalls.ShouldBe(0);

        var biomes = (await sut.GetLoadedBiomes()).ToList();
        biomes.ShouldContain("lazy-biome");
        factoryCalls.ShouldBe(1);

        // subsequent access reuses the resolved provider list
        await sut.GetLoadedBiomes();
        factoryCalls.ShouldBe(1);
    }

    [Fact]
    public async Task LoadTerrainFromMmtxStream_ShouldUseInjectedImageResolver()
    {
        // Arrange — the injected resolver redirects base requests to the loaded overlay asset;
        // the default resolver would look for a "base" asset that the package does not contain
        using var mmtxStream = CreateMmtxPackage(builder: MmtxPackageBuilder.Create()
            .WithOverlay("lightwoods", 1));
        var resolver = Substitute.For<ITerrainImageResolver>();
        resolver.ResolveBase(Arg.Any<int?>())
            .Returns(new TerrainImageRequest(TerrainAssetType.Overlay, "lightwoods"));

        var sut = new TerrainCachingService(
            [],
            _loggerFactory,
            null,
            resolver,
            new TerrainPackageLoader(new MmtxTerrainPackageReader()));

        // Act
        await sut.LoadTerrainFromMmtxStream(mmtxStream);
        var image = await sut.GetBaseBiomeImage("test-biome");

        // Assert
        image.ShouldNotBeNull();
    }

    [Fact]
    public async Task LoadTerrainFromMmtxStream_WithExplicitSupportedTerrains_ShouldExposeDeclaredCapabilities()
    {
        using var mmtxStream = CreateMmtxPackage(
            builder: MmtxPackageBuilder.Create().WithBaseTerrain(0).WithOverlay("rough", 0),
            supportedTerrains: new[] { "clear", "rough" });

        var manifest = await _sut.LoadTerrainFromMmtxStream(mmtxStream);

        manifest.ShouldNotBeNull();
        manifest.SupportedTerrains.ShouldNotBeNull();
        manifest.SupportedTerrains.ShouldBe(
            [MakaMekTerrains.Clear, MakaMekTerrains.Rough],
            ignoreOrder: true);
        _sut.TryGetSupportedTerrains("test-biome", out var supported).ShouldBeTrue();
        supported.ShouldNotBeNull();
        supported.ShouldBe([MakaMekTerrains.Clear, MakaMekTerrains.Rough], ignoreOrder: true);
    }

    [Fact]
    public async Task TryGetSupportedTerrains_WithLegacyPackage_ShouldReturnLoadedWithUniversalSupport()
    {
        using var mmtxStream = CreateMmtxPackage(builder: MmtxPackageBuilder.Create().WithBaseTerrain(0));

        await _sut.LoadTerrainFromMmtxStream(mmtxStream);

        _sut.TryGetSupportedTerrains("test-biome", out var supported).ShouldBeTrue();
        supported.ShouldBeNull();
        _sut.TryGetSupportedTerrains("missing", out var missing).ShouldBeFalse();
        missing.ShouldBeNull();
    }

    [Fact]
    public async Task LoadTerrainFromMmtxStream_WhenDeclaredTerrainsMissingArt_ShouldFailWithoutReplacingCachedBiome()
    {
        using var originalStream = CreateMmtxPackage(builder: MmtxPackageBuilder.Create().WithBaseTerrain(0));
        await _sut.LoadTerrainFromMmtxStream(originalStream);

        using var invalidStream = CreateMmtxPackage(
            builder: MmtxPackageBuilder.Create().WithBaseTerrain(0),
            supportedTerrains: new[] { "clear", "water" });

        var manifest = await _sut.LoadTerrainFromMmtxStream(invalidStream);

        manifest.ShouldBeNull();
        (await _sut.GetBiomeManifest("test-biome")).ShouldNotBeNull().SupportedTerrains.ShouldBeNull();
        (await _sut.GetBaseBiomeImage("test-biome", 0)).ShouldNotBeNull();
        _sut.TryGetSupportedTerrains("test-biome", out var supported).ShouldBeTrue();
        supported.ShouldBeNull();
    }

    [Theory]
    [InlineData("rough")]
    [InlineData("lightwoods")]
    [InlineData("heavywoods")]
    [InlineData("rubble")]
    public async Task LoadTerrainFromMmtxStream_WhenDeclaredOverlayMissing_ShouldFail(string overlay)
    {
        using var mmtxStream = CreateMmtxPackage(
            builder: MmtxPackageBuilder.Create().WithBaseTerrain(0),
            supportedTerrains: new[] { "clear", overlay });

        var manifest = await _sut.LoadTerrainFromMmtxStream(mmtxStream);

        manifest.ShouldBeNull();
        (await _sut.GetLoadedBiomes()).ShouldBeEmpty();
    }

    [Fact]
    public async Task LoadTerrainFromMmtxStream_WhenDeclaredWaterOrRoadMissingMasks_ShouldFail()
    {
        using var waterStream = CreateMmtxPackage(
            builder: MmtxPackageBuilder.Create().WithBaseTerrain(0),
            supportedTerrains: new[] { "clear", "water" });
        using var roadStream = CreateMmtxPackage(
            builder: MmtxPackageBuilder.Create().WithBaseTerrain(0),
            supportedTerrains: new[] { "clear", "bridge" });
        using var missingBaseStream = CreateMmtxPackage(
            builder: MmtxPackageBuilder.Create().WithOverlay("rough", 0),
            supportedTerrains: new[] { "clear", "rough" });

        (await _sut.LoadTerrainFromMmtxStream(waterStream)).ShouldBeNull();
        (await _sut.LoadTerrainFromMmtxStream(roadStream)).ShouldBeNull();
        (await _sut.LoadTerrainFromMmtxStream(missingBaseStream)).ShouldBeNull();
    }

    [Fact]
    public async Task LoadTerrainFromMmtxStream_WithCompleteDeclaredWaterAndRoadArt_ShouldLoad()
    {
        using var mmtxStream = CreateMmtxPackage(
            builder: MmtxPackageBuilder.Create()
                .WithBaseTerrain(0)
                .WithCanonicalWaterMasks()
                .WithCanonicalRoadMasks(),
            supportedTerrains: new[] { "clear", "water", "road", "pavement", "bridge", "lightwoods" });

        // Lightwoods is declared without its overlay: the reader must reject the incomplete package.
        var manifest = await _sut.LoadTerrainFromMmtxStream(mmtxStream);

        manifest.ShouldBeNull();

        using var validStream = CreateMmtxPackage(
            builder: MmtxPackageBuilder.Create()
                .WithBaseTerrain(0)
                .WithOverlay("lightwoods", 0)
                .WithCanonicalWaterMasks()
                .WithCanonicalRoadMasks(),
            supportedTerrains: new[] { "clear", "water", "road", "pavement", "bridge", "lightwoods" });

        var validManifest = await _sut.LoadTerrainFromMmtxStream(validStream);

        validManifest.ShouldNotBeNull();
        _sut.TryGetSupportedTerrains("test-biome", out var supported).ShouldBeTrue();
        supported.ShouldNotBeNull().ShouldBe(
            [
                MakaMekTerrains.Clear,
                MakaMekTerrains.Water,
                MakaMekTerrains.Road,
                MakaMekTerrains.Pavement,
                MakaMekTerrains.Bridge,
                MakaMekTerrains.LightWoods
            ],
            ignoreOrder: true);
    }

    [Fact]
    public async Task LoadTerrainFromMmtxStream_WhenGrasslandsDeclaresExplicitSupport_ShouldLoad()
    {
        using var mmtxStream = CreateMmtxPackage(
            biomeId: "makamek.biomes.grasslands",
            builder: MmtxPackageBuilder.Create().WithBaseTerrain(0).WithOverlay("rough", 0),
            supportedTerrains: new[] { "clear", "rough" });

        var manifest = await _sut.LoadTerrainFromMmtxStream(mmtxStream);

        manifest.ShouldNotBeNull();
        manifest.SupportedTerrains.ShouldNotBeNull().ShouldBe(
            [MakaMekTerrains.Clear, MakaMekTerrains.Rough],
            ignoreOrder: true);
    }

    [Fact]
    public async Task LoadTerrainFromMmtxStream_WhenRequiredManifestFieldsMissing_ShouldStillAcceptLegacyShape()
    {
        using var mmtxStream = CreateMmtxPackage(
            builder: MmtxPackageBuilder.Create().WithBaseTerrain(0).WithOverlay("rough", 0));

        var manifest = await _sut.LoadTerrainFromMmtxStream(mmtxStream);

        manifest.ShouldNotBeNull();
        manifest.SupportedTerrains.ShouldBeNull();
    }

    /// <summary>
    /// Builds the service with the same stateless collaborators the composition root wires,
    /// so tests exercise the real dependency graph instead of defaults created inside the service.
    /// </summary>
    private TerrainCachingService CreateService(
        IEnumerable<IResourceStreamProvider> providers,
        Func<Task<IReadOnlyList<IResourceStreamProvider>>>? lazyProviders = null)
    {
        return new TerrainCachingService(
            providers,
            _loggerFactory,
            lazyProviders,
            new TerrainImageResolver(),
            new TerrainPackageLoader(new MmtxTerrainPackageReader()));
    }

    private static MemoryStream CreateMmtxPackage(
        string biomeId = "test-biome",
        string name = "Test Biome",
        string version = "1.0.0",
        MmtxPackageBuilder? builder = null,
        object? labelsColor = null,
        string labelsColorPropertyName = "labelsColor",
        object? supportedTerrains = null,
        bool includeSupportedTerrains = false)
    {
        var stream = new MemoryStream();
        using (var archive = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            var manifestEntry = archive.CreateEntry("manifest.json");
            using (var entryStream = manifestEntry.Open())
            using (var writer = new StreamWriter(entryStream))
            {
                var manifest = new Dictionary<string, object?>
                {
                    ["id"] = biomeId,
                    ["name"] = name,
                    ["version"] = version
                };
                if (labelsColor != null)
                {
                    manifest[labelsColorPropertyName] = labelsColor;
                }
                if (includeSupportedTerrains || supportedTerrains != null)
                {
                    manifest["supportedTerrains"] = supportedTerrains;
                }
                writer.Write(JsonSerializer.Serialize(manifest));
            }

            builder?.AddEntries(archive);
        }
        stream.Position = 0;
        return stream;
    }

    private static MemoryStream CreateMmtxPackageWithoutManifest()
    {
        var stream = new MemoryStream();
        using (var archive = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            var dummyEntry = archive.CreateEntry("dummy.txt");
            using (var entryStream = dummyEntry.Open())
            using (var writer = new StreamWriter(entryStream))
            {
                writer.Write("dummy content");
            }
        }
        stream.Position = 0;
        return stream;
    }

    private static byte[] PngHeader() => [0x89, 0x50, 0x4E, 0x47];

    private sealed class MmtxPackageBuilder
    {
        private static readonly string[] CanonicalBitmaskNames =
        [
            "000000", "000001", "000011", "000101", "000111",
            "001001", "001011", "001101", "001111", "010101",
            "010111", "011011", "011111", "111111"
        ];

        private readonly List<(string Path, byte[] Content)> _entries = new();

        public static MmtxPackageBuilder Create() => new();

        public MmtxPackageBuilder WithBaseTerrain(params int[] variants) =>
            AddVariantEntries(variants, v => v == 0 ? "base.png" : $"base-{v}.png");

        public MmtxPackageBuilder WithOverlay(string name, params int[] variants) =>
            AddVariantEntries(variants, v => v == 0 ? $"terrains/{name}.png" : $"terrains/{name}-{v}.png");

        public MmtxPackageBuilder WithEdge(string edgeType, string direction, params int[] variants) =>
            AddVariantEntries(variants, v => v == 0 ? $"edges/{edgeType}-{direction}.png" : $"edges/{edgeType}-{direction}-{v}.png");

        public MmtxPackageBuilder WithEdgeUniqueContent(string edgeType, string direction, params int[] variants) =>
            AddVariantEntries(
                variants,
                v => v == 0 ? $"edges/{edgeType}-{direction}.png" : $"edges/{edgeType}-{direction}-{v}.png",
                v => v == 0 ? PngHeader() : [.. PngHeader(), (byte)v]);

        public MmtxPackageBuilder WithWaterTexture(string bitmask, params int[] variants) =>
            AddVariantEntries(variants, v => v == 0 ? $"terrains/water/{bitmask}.png" : $"terrains/water/{bitmask}-{v}.png");

        public MmtxPackageBuilder WithRoadTexture(string bitmask, params int[] variants) =>
            AddVariantEntries(variants, v => v == 0 ? $"terrains/road/{bitmask}.png" : $"terrains/road/{bitmask}-{v}.png");

        public MmtxPackageBuilder WithCanonicalWaterMasks() => WithCanonicalMasks(WithWaterTexture);

        public MmtxPackageBuilder WithCanonicalRoadMasks() => WithCanonicalMasks(WithRoadTexture);

        private MmtxPackageBuilder WithCanonicalMasks(Func<string, int[], MmtxPackageBuilder> add)
        {
            foreach (var mask in CanonicalBitmaskNames)
            {
                add(mask, [0]);
            }

            return this;
        }

        private MmtxPackageBuilder AddVariantEntries(
            int[] variants,
            Func<int, string> pathFormatter,
            Func<int, byte[]>? contentFactory = null)
        {
            var content = contentFactory ?? (_ => PngHeader());
            foreach (var v in variants)
            {
                _entries.Add((pathFormatter(v), content(v)));
            }
            return this;
        }

        public MmtxPackageBuilder WithRawEntry(string path, byte[] content)
        {
            _entries.Add((path, content));
            return this;
        }

        public void AddEntries(ZipArchive archive)
        {
            foreach (var (path, content) in _entries)
            {
                var entry = archive.CreateEntry(path);
                using var entryStream = entry.Open();
                entryStream.Write(content, 0, content.Length);
            }
        }
    }
}
