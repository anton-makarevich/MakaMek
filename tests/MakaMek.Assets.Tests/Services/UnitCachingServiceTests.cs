using System.IO.Compression;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using NSubstitute;
using Sanet.MakaMek.Assets.ResourceProviders;
using Sanet.MakaMek.Assets.Services;
using Sanet.MakaMek.Assets.Services.PackageReaders;
using Sanet.MakaMek.Core.Data.Serialization.Converters;
using Sanet.MakaMek.Core.Data.Units;
using Sanet.MakaMek.Core.Data.Units.Components;
using Sanet.MakaMek.Core.Models.Units;
using Sanet.MakaMek.Map.Models;
using Shouldly;

namespace Sanet.MakaMek.Assets.Tests.Services;

public class UnitCachingServiceTests
{
    private readonly IResourceStreamProvider _resourceProvider = Substitute.For<IResourceStreamProvider>();
    private readonly ILoggerFactory _loggerFactory = Substitute.For<ILoggerFactory>();
    private readonly ILogger<UnitCachingService> _logger = Substitute.For<ILogger<UnitCachingService>>();
    
    public UnitCachingServiceTests()
    {
        _loggerFactory.CreateLogger<UnitCachingService>().Returns(_logger);
    }
    
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true,
        Converters =
        {
            new EnumConverter<MakaMekComponent>(),
            new EnumConverter<PartLocation>(),
            new EnumConverter<MovementType>(),
            new EnumConverter<WeightClass>()
        }
    };

    // A complete 128x128 PNG matching ValidPreviewMetadataJson's canvas: the reader rejects payloads
    // that are only the PNG signature and sheets whose canvas does not match the image.
    private static readonly byte[] PreviewPng = Convert.FromBase64String(
        "iVBORw0KGgoAAAANSUhEUgAAAIAAAACACAYAAADDPmHLAAAAVklEQVR42u3BMQEAAADCoPVPbQwfoAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAOBvAI8AAYr5gj4AAAAASUVORK5CYII=");

    private UnitCachingService CreateServiceWithMockProvider(string unitId, Stream mmuxStream)
    {
        _resourceProvider.GetAvailableResourceIds().Returns([unitId]);
        _resourceProvider.GetResourceStream(unitId).Returns(mmuxStream);
        _resourceProvider.ClearReceivedCalls();

        return new UnitCachingService([_resourceProvider], _loggerFactory, new MmuxUnitPackageReader());
    }

    private static Stream CreateTestMmuxStream(
        string model, string chassis, byte[]? imageBytes = null, byte[]? proneImageBytes = null)
    {
        var memoryStream = new MemoryStream();
        
        using (var archive = new ZipArchive(memoryStream, ZipArchiveMode.Create, true))
        {
            // Create unit.json
            var unitData = new UnitData
            {
                Model = model,
                Chassis = chassis,
                Mass = 20,
                EngineRating = 160,
                EngineType = "Standard",
                ArmorValues = new Dictionary<PartLocation, ArmorLocation>(),
                Equipment = new List<ComponentData>(),
                AdditionalAttributes = new Dictionary<string, string>(),
                Quirks = new Dictionary<string, string>()
            };

            var unitJsonEntry = archive.CreateEntry("unit.json");
            using (var entryStream = unitJsonEntry.Open())
            using (var writer = new StreamWriter(entryStream))
            {
                var json = JsonSerializer.Serialize(unitData, JsonOptions);
                writer.Write(json);
            }

            // Create unit.png (minimal PNG data)
            var unitImageEntry = archive.CreateEntry("unit.png");
            using (var entryStream = unitImageEntry.Open())
            {
                // Write a minimal PNG header (not a valid image, but sufficient for testing)
                var pngHeader = imageBytes ?? new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A };
                entryStream.Write(pngHeader, 0, pngHeader.Length);
            }

            if (proneImageBytes is not null)
            {
                var proneEntry = archive.CreateEntry("unit-prone.png");
                using var entryStream = proneEntry.Open();
                entryStream.Write(proneImageBytes, 0, proneImageBytes.Length);
            }
        }

        memoryStream.Position = 0;
        return memoryStream;
    }

    private const string ValidSpriteMetadataJson = """
        {
          "version": 2,
          "cellWidth": 16,
          "cellHeight": 18,
          "padding": 2,
          "pivot": [0.5, 0.5],
          "distanceUnits": "spritePixels",
          "animations": {
            "Walk": { "row": 0, "frames": 2, "fps": 12, "loop": true, "distancePerCycle": 21.5 },
            "Run": { "row": 1, "frames": 2, "fps": 16, "loop": true, "distancePerCycle": 43.0 }
          }
        }
        """;

    private const string ValidPartMaskMetadataJson = """
        {
          "cellWidth": 16,
          "cellHeight": 18,
          "padding": 2,
          "palette": { "LeftArm": 102, "RightArm": 119, "LeftLeg": 153, "RightLeg": 170 },
          "rects": { "LeftArm": { "x": 1, "y": 2, "width": 4, "height": 5 } },
          "animations": { "Walk": { "row": 0, "frames": 2 } },
          "static": { "x": 2, "y": 2, "width": 16, "height": 18 }
        }
        """;

    private const string ValidPreviewMetadataJson = """
        {
          "version": 1,
          "image": "unit-preview.png",
          "canvas": { "width": 128, "height": 128 },
          "unitRect": { "x": 23, "y": 12, "width": 82, "height": 108 },
          "pivot": { "x": 64, "y": 120 },
          "colorSpace": "luminance",
          "view": { "name": "preview", "pitchDegrees": 10, "yawDegrees": 0 },
          "scale": { "pxPerMetre": 5.39, "correctionScale": 1.0 }
        }
        """;

    private static Stream CreateMmuxStreamWithManifest(
        string model,
        string chassis,
        string? manifestVersion,
        bool includeSpriteImage = false,
        bool includeSpriteMetadata = false,
        string? spriteMetadataJson = null,
        bool includePartMaskImage = false,
        bool includePartMaskMetadata = false,
        bool includePreviewImage = false,
        bool includePreviewMetadata = false,
        string? previewMetadataJson = null,
        byte[]? previewImageBytes = null,
        bool includePreviewPartMaskImage = false,
        bool includePreviewPartMaskMetadata = false,
        bool includePronePartMaskImage = false,
        bool includePronePartMaskMetadata = false)
    {
        var memoryStream = new MemoryStream();
        using (var archive = new ZipArchive(memoryStream, ZipArchiveMode.Create, true))
        {
            var unitData = new UnitData
            {
                Model = model,
                Chassis = chassis,
                Mass = 20,
                EngineRating = 160,
                EngineType = "Standard",
                ArmorValues = new Dictionary<PartLocation, ArmorLocation>(),
                Equipment = new List<ComponentData>(),
                AdditionalAttributes = new Dictionary<string, string>(),
                Quirks = new Dictionary<string, string>()
            };

            AddTextEntry(archive, "unit.json", JsonSerializer.Serialize(unitData, JsonOptions));
            AddBinaryEntry(archive, "unit.png", new byte[] { 0x89, 0x50, 0x4E, 0x47 });

            if (manifestVersion is not null)
            {
                AddTextEntry(archive, "manifest.json",
                    $"{{\"version\":\"{manifestVersion}\",\"unitId\":\"{model}\"}}");
            }

            if (includeSpriteImage)
            {
                AddBinaryEntry(archive, "unit-sprites.png", [0x89, 0x50, 0x4E, 0x47, 0x0D]);
            }

            if (includeSpriteMetadata)
            {
                AddTextEntry(archive, "unit-sprites.json", spriteMetadataJson ?? ValidSpriteMetadataJson);
            }

            if (includePartMaskImage)
            {
                AddBinaryEntry(archive, "unit-parts.png", [0x89, 0x50, 0x4E, 0x47, 0x0D]);
            }

            if (includePartMaskMetadata)
            {
                AddTextEntry(archive, "unit-parts.json", ValidPartMaskMetadataJson);
            }

            if (includePreviewImage)
            {
                AddBinaryEntry(archive, "unit-preview.png", previewImageBytes ?? PreviewPng);
            }

            if (includePreviewMetadata)
            {
                AddTextEntry(archive, "unit-preview.json",
                    previewMetadataJson ?? ValidPreviewMetadataJson);
            }

            if (includePreviewPartMaskImage)
            {
                AddBinaryEntry(archive, "unit-preview-parts.png", [0x89, 0x50, 0x4E, 0x47, 0x0D]);
            }

            if (includePreviewPartMaskMetadata)
            {
                AddTextEntry(archive, "unit-preview-parts.json", ValidPartMaskMetadataJson);
            }

            if (includePronePartMaskImage)
            {
                AddBinaryEntry(archive, "unit-prone-parts.png", [0x89, 0x50, 0x4E, 0x47, 0x0D]);
            }

            if (includePronePartMaskMetadata)
            {
                AddTextEntry(archive, "unit-prone-parts.json", ValidPartMaskMetadataJson);
            }
        }

        memoryStream.Position = 0;
        return memoryStream;
    }

    private static void AddTextEntry(ZipArchive archive, string name, string content)
    {
        var entry = archive.CreateEntry(name);
        using var stream = entry.Open();
        using var writer = new StreamWriter(stream);
        writer.Write(content);
    }

    private static void AddBinaryEntry(ZipArchive archive, string name, byte[] content)
    {
        var entry = archive.CreateEntry(name);
        using var stream = entry.Open();
        stream.Write(content, 0, content.Length);
    }

    private static Stream CreateMmuxStreamMissingUnitJson()
    {
        var memoryStream = new MemoryStream();
        using (var archive = new ZipArchive(memoryStream, ZipArchiveMode.Create, true))
        {
            // Only create unit.png, no unit.json
            var unitImageEntry = archive.CreateEntry("unit.png");
            using (var entryStream = unitImageEntry.Open())
            {
                var pngHeader = new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A };
                entryStream.Write(pngHeader, 0, pngHeader.Length);
            }
        }
        memoryStream.Position = 0;
        return memoryStream;
    }

    private static Stream CreateMmuxStreamMissingImage(string model, string chassis)
    {
        var memoryStream = new MemoryStream();
        using (var archive = new ZipArchive(memoryStream, ZipArchiveMode.Create, true))
        {
            // Create unit.json only
            var unitData = new UnitData
            {
                Model = model,
                Chassis = chassis,
                Mass = 20,
                EngineRating = 160,
                EngineType = "Standard",
                ArmorValues = new Dictionary<PartLocation, ArmorLocation>(),
                Equipment = new List<ComponentData>(),
                AdditionalAttributes = new Dictionary<string, string>(),
                Quirks = new Dictionary<string, string>()
            };

            var unitJsonEntry = archive.CreateEntry("unit.json");
            using (var entryStream = unitJsonEntry.Open())
            using (var writer = new StreamWriter(entryStream))
            {
                var json = JsonSerializer.Serialize(unitData, JsonOptions);
                writer.Write(json);
            }
        }
        memoryStream.Position = 0;
        return memoryStream;
    }

    private static Stream CreateMmuxStreamWithInvalidUnitJson()
    {
        var memoryStream = new MemoryStream();
        using (var archive = new ZipArchive(memoryStream, ZipArchiveMode.Create, true))
        {
            // Create unit.json with a missing Model property (deserializes to UnitData with null Model)
            var unitData = new UnitData
            {
                Model = "",
                Chassis = "Test",
                Mass = 20,
                EngineRating = 160,
                EngineType = "Standard",
                ArmorValues = new Dictionary<PartLocation, ArmorLocation>(),
                Equipment = new List<ComponentData>(),
                AdditionalAttributes = new Dictionary<string, string>(),
                Quirks = new Dictionary<string, string>()
            };
            var unitJsonEntry = archive.CreateEntry("unit.json");
            using (var entryStream = unitJsonEntry.Open())
            using (var writer = new StreamWriter(entryStream))
            {
                writer.Write(JsonSerializer.Serialize(unitData, JsonOptions));
            }
        }
        memoryStream.Position = 0;
        return memoryStream;
    }

    [Fact]
    public async Task GetAvailableModels_ShouldReturnModels_WhenInitialized()
    {
        // Arrange
        await using var mmuxStream = CreateTestMmuxStream("LCT-1V", "Locust");
        var sut = CreateServiceWithMockProvider("LCT-1V", mmuxStream);

        // Act
        var models =(await sut.GetAvailableModels()).ToList();

        // Assert
        models.ShouldNotBeNull();
        models.ShouldContain("LCT-1V");
    }

    [Fact]
    public async Task GetUnitData_ShouldReturnUnitData_WhenModelExists()
    {
        // Arrange
        await using var mmuxStream = CreateTestMmuxStream("LCT-1V", "Locust");
        var sut = CreateServiceWithMockProvider("LCT-1V", mmuxStream);

        // Act
        var unitData = await sut.GetUnitData("LCT-1V");

        // Assert
        unitData.ShouldNotBeNull();
        unitData.Value.Model.ShouldBe("LCT-1V");
        unitData.Value.Chassis.ShouldBe("Locust");
    }

    [Fact]
    public async Task GetUnitImage_ShouldReturnImageBytes_WhenModelExists()
    {
        // Arrange
        await using var mmuxStream = CreateTestMmuxStream("LCT-1V", "Locust");
        var sut = CreateServiceWithMockProvider("LCT-1V", mmuxStream);

        // Act
        var imageBytes = await sut.GetUnitImage("LCT-1V");

        // Assert
        imageBytes.ShouldNotBeNull();
        imageBytes.Length.ShouldBeGreaterThan(0);
    }

    [Fact]
    public async Task GetUnitProneImage_ShouldReturnBytes_WhenPackageHasTheImage()
    {
        byte[] prone = [1, 2, 3];
        await using var mmuxStream = CreateTestMmuxStream("LCT-1V", "Locust", proneImageBytes: prone);
        var sut = CreateServiceWithMockProvider("LCT-1V", mmuxStream);

        var proneImage = await sut.GetUnitProneImage("LCT-1V");

        proneImage.ShouldBe(prone);
    }

    [Fact]
    public async Task GetUnitProneImage_ShouldReturnNull_WhenPackageHasNoImage()
    {
        await using var mmuxStream = CreateTestMmuxStream("LCT-1V", "Locust");
        var sut = CreateServiceWithMockProvider("LCT-1V", mmuxStream);

        var proneImage = await sut.GetUnitProneImage("LCT-1V");

        proneImage.ShouldBeNull();
    }

    [Fact]
    public async Task GetUnitAnimation_ShouldReturnNull_WhenV1PackageHasNoManifest()
    {
        // Arrange
        await using var mmuxStream = CreateTestMmuxStream("LCT-1V", "Locust");
        var sut = CreateServiceWithMockProvider("LCT-1V", mmuxStream);

        // Act
        var animation = await sut.GetUnitAnimation("LCT-1V");

        // Assert
        animation.ShouldBeNull();
        (await sut.GetUnitData("LCT-1V")).ShouldNotBeNull();
    }

    [Fact]
    public async Task GetUnitAnimation_ShouldReturnNull_WhenV1ManifestHasNoSprites()
    {
        // Arrange
        await using var mmuxStream = CreateMmuxStreamWithManifest("LCT-1V", "Locust", "1.0");
        var sut = CreateServiceWithMockProvider("LCT-1V", mmuxStream);

        // Act
        var animation = await sut.GetUnitAnimation("LCT-1V");

        // Assert
        animation.ShouldBeNull();
        (await sut.GetUnitData("LCT-1V")).ShouldNotBeNull();
    }

    [Fact]
    public async Task GetUnitAnimation_ShouldReturnSpriteData_WhenV2PackageHasSprites()
    {
        // Arrange
        await using var mmuxStream = CreateMmuxStreamWithManifest(
            "LCT-1V", "Locust", "2.0", includeSpriteImage: true, includeSpriteMetadata: true);
        var sut = CreateServiceWithMockProvider("LCT-1V", mmuxStream);

        // Act
        var animation = await sut.GetUnitAnimation("LCT-1V");

        // Assert
        animation.ShouldNotBeNull();
        animation.Atlas.ShouldNotBeEmpty();
        animation.Sheet.CellWidth.ShouldBe(16);
        animation.Sheet.CellHeight.ShouldBe(18);
        animation.Sheet.Padding.ShouldBe(2);
        animation.Sheet.DistanceUnits.ShouldBe("spritePixels");
        animation.Sheet.Animations.ShouldContainKey("Walk");
        animation.Sheet.Animations["Walk"].DistancePerCycle.ShouldBe(21.5);
        animation.Sheet.Animations["Run"].Row.ShouldBe(1);
        (await sut.GetUnitData("LCT-1V")).ShouldNotBeNull();
    }

    [Fact]
    public async Task GetUnitViewPartMasks_ShouldReturnEachPairIndependently_WhenV2PackageHasThem()
    {
        await using var mmuxStream = CreateMmuxStreamWithManifest(
            "LCT-1V", "Locust", "2.0",
            includePreviewPartMaskImage: true, includePreviewPartMaskMetadata: true,
            includePronePartMaskImage: true, includePronePartMaskMetadata: true);
        var sut = CreateServiceWithMockProvider("LCT-1V", mmuxStream);

        var previewMasks = await sut.GetUnitPreviewPartMasks("LCT-1V");
        var proneMasks = await sut.GetUnitPronePartMasks("LCT-1V");

        previewMasks.ShouldNotBeNull();
        previewMasks.Sheet.Palette["LeftArm"].ShouldBe(102);
        proneMasks.ShouldNotBeNull();
        proneMasks.Sheet.Static.ShouldNotBeNull();
        (await sut.GetUnitPartMasks("LCT-1V")).ShouldBeNull();
    }

    [Fact]
    public async Task GetUnitPreviewPartMasks_ShouldLogWarning_WhenPreviewMaskPairIsIncomplete()
    {
        // A v2 package with only half of the preview mask pair must keep the unit loadable but
        // report the unusable preview mask data so the packaging error is visible in the logs.
        await using var mmuxStream = CreateMmuxStreamWithManifest(
            "LCT-1V", "Locust", "2.0", includePreviewPartMaskImage: true);
        var sut = CreateServiceWithMockProvider("LCT-1V", mmuxStream);

        var masks = await sut.GetUnitPreviewPartMasks("LCT-1V");

        masks.ShouldBeNull();
        (await sut.GetUnitData("LCT-1V")).ShouldNotBeNull();
        _logger.Received(1).Log(
            LogLevel.Warning,
            Arg.Any<EventId>(),
            Arg.Is<object>(state => state.ToString()!.Contains("unit-preview-parts.json")),
            Arg.Any<Exception?>(),
            Arg.Any<Func<object, Exception?, string>>());
    }

    [Fact]
    public async Task GetUnitPronePartMasks_ShouldLogWarning_WhenProneMaskPairIsIncomplete()
    {
        // A v2 package with only half of the prone mask pair must keep the unit loadable but
        // report the unusable prone mask data so the packaging error is visible in the logs.
        await using var mmuxStream = CreateMmuxStreamWithManifest(
            "LCT-1V", "Locust", "2.0", includePronePartMaskImage: true);
        var sut = CreateServiceWithMockProvider("LCT-1V", mmuxStream);

        var masks = await sut.GetUnitPronePartMasks("LCT-1V");

        masks.ShouldBeNull();
        (await sut.GetUnitData("LCT-1V")).ShouldNotBeNull();
        _logger.Received(1).Log(
            LogLevel.Warning,
            Arg.Any<EventId>(),
            Arg.Is<object>(state => state.ToString()!.Contains("unit-prone-parts.json")),
            Arg.Any<Exception?>(),
            Arg.Any<Func<object, Exception?, string>>());
    }

    [Fact]
    public async Task GetUnitPronePartMasks_ShouldBeDropped_WhenAnOverwritingPackageHasNone()
    {
        var provider1 = Substitute.For<IResourceStreamProvider>();
        provider1.GetAvailableResourceIds().Returns(["LCT-1V"]);
        provider1.GetResourceStream("LCT-1V").Returns(CreateMmuxStreamWithManifest(
            "LCT-1V", "Locust", "2.0",
            includePronePartMaskImage: true, includePronePartMaskMetadata: true));

        var provider2 = Substitute.For<IResourceStreamProvider>();
        provider2.GetAvailableResourceIds().Returns(["LCT-1V"]);
        provider2.GetResourceStream("LCT-1V").Returns(CreateMmuxStreamWithManifest(
            "LCT-1V", "Locust", "2.0"));

        var sut = new UnitCachingService([provider1, provider2], _loggerFactory, new MmuxUnitPackageReader());

        (await sut.GetUnitPronePartMasks("LCT-1V")).ShouldBeNull();
    }

    [Fact]
    public async Task GetUnitPartMasks_ShouldReturnMaskData_WhenV2PackageHasThePair()
    {
        // Arrange
        await using var mmuxStream = CreateMmuxStreamWithManifest(
            "LCT-1V", "Locust", "2.0", includePartMaskImage: true, includePartMaskMetadata: true);
        var sut = CreateServiceWithMockProvider("LCT-1V", mmuxStream);

        // Act
        var masks = await sut.GetUnitPartMasks("LCT-1V");

        // Assert
        masks.ShouldNotBeNull();
        masks.Atlas.ShouldNotBeEmpty();
        masks.Sheet.CellWidth.ShouldBe(16);
        masks.Sheet.Palette["LeftArm"].ShouldBe(102);
        masks.Sheet.Static.ShouldNotBeNull();
        (await sut.GetUnitData("LCT-1V")).ShouldNotBeNull();
    }

    [Fact]
    public async Task GetUnitPartMasks_ShouldBeIndependent_FromSpriteEntries()
    {
        // A static-only package can ship masks without an animation atlas.
        await using var mmuxStream = CreateMmuxStreamWithManifest(
            "LCT-1V", "Locust", "2.0", includePartMaskImage: true, includePartMaskMetadata: true);
        var sut = CreateServiceWithMockProvider("LCT-1V", mmuxStream);

        (await sut.GetUnitAnimation("LCT-1V")).ShouldBeNull();
        (await sut.GetUnitPartMasks("LCT-1V")).ShouldNotBeNull();
    }

    [Fact]
    public async Task GetUnitPartMasks_ShouldLogWarning_WhenMaskPairIsIncomplete()
    {
        // A v2 package with only half of the optional mask pair keeps the unit loadable but must
        // report the unusable mask data so the packaging error is visible in the logs.
        await using var mmuxStream = CreateMmuxStreamWithManifest(
            "LCT-1V", "Locust", "2.0", includePartMaskImage: true);
        var sut = CreateServiceWithMockProvider("LCT-1V", mmuxStream);

        // Act
        var masks = await sut.GetUnitPartMasks("LCT-1V");

        // Assert
        masks.ShouldBeNull();
        (await sut.GetUnitData("LCT-1V")).ShouldNotBeNull();
        _logger.Received(1).Log(
            LogLevel.Warning,
            Arg.Any<EventId>(),
            Arg.Is<object>(state => state.ToString()!.Contains("unusable destroyed-part mask data")),
            Arg.Any<Exception?>(),
            Arg.Any<Func<object, Exception?, string>>());
    }

    [Fact]
    public async Task GetUnitPartMasks_ShouldBeNull_WhenV1ManifestOverwritesV2()
    {
        // Arrange
        await using var v2Stream = CreateMmuxStreamWithManifest(
            "LCT-1V", "Locust", "2.0", includePartMaskImage: true, includePartMaskMetadata: true);
        var v2Service = CreateServiceWithMockProvider("LCT-1V", v2Stream);
        (await v2Service.GetUnitPartMasks("LCT-1V")).ShouldNotBeNull();

        await using var v1Stream = CreateMmuxStreamWithManifest("LCT-1V", "Locust", "1.0");
        var provider = Substitute.For<IResourceStreamProvider>();
        provider.Id.Returns("test");
        provider.GetAvailableResourceIds().Returns(Task.FromResult<IEnumerable<string>>(["LCT-1V"]));
        provider.GetResourceStream("LCT-1V").Returns(Task.FromResult<Stream?>(v1Stream));

        // Act
        await v2Service.SetProviders([provider]);

        // Assert
        (await v2Service.GetUnitPartMasks("LCT-1V")).ShouldBeNull();
        (await v2Service.GetUnitData("LCT-1V")).ShouldNotBeNull();
    }

    [Fact]
    public async Task GetUnitAnimation_ShouldReturnNull_WhenV2PackageHasNoSpriteEntries()
    {
        // Arrange
        await using var mmuxStream = CreateMmuxStreamWithManifest("LCT-1V", "Locust", "2.0");
        var sut = CreateServiceWithMockProvider("LCT-1V", mmuxStream);

        // Act
        var animation = await sut.GetUnitAnimation("LCT-1V");

        // Assert
        animation.ShouldBeNull();
        (await sut.GetUnitData("LCT-1V")).ShouldNotBeNull();
    }

    [Fact]
    public async Task GetUnitData_ShouldReturnNull_WhenManifestMajorVersionIsUnsupported()
    {
        // Arrange
        await using var mmuxStream = CreateMmuxStreamWithManifest("LCT-1V", "Locust", "3.0");
        var sut = CreateServiceWithMockProvider("LCT-1V", mmuxStream);

        // Act
        var unitData = await sut.GetUnitData("LCT-1V");

        // Assert
        unitData.ShouldBeNull();
        _logger.ReceivedCalls().Any(call =>
                call.GetMethodInfo().Name == "Log" &&
                call.GetArguments().Length > 0 &&
                call.GetArguments()[0] is LogLevel.Error)
            .ShouldBeTrue("the unsupported version must be logged before the unit is skipped");
    }

    [Fact]
    public async Task GetUnitAnimation_ShouldReturnNull_WhenSpriteMetadataIsMalformed()
    {
        // Arrange
        await using var mmuxStream = CreateMmuxStreamWithManifest(
            "LCT-1V", "Locust", "2.0",
            includeSpriteImage: true,
            includeSpriteMetadata: true,
            spriteMetadataJson: "{ \"cellWidth\": 16, oops }");
        var sut = CreateServiceWithMockProvider("LCT-1V", mmuxStream);

        // Act
        var animation = await sut.GetUnitAnimation("LCT-1V");

        // Assert
        animation.ShouldBeNull();
        (await sut.GetUnitData("LCT-1V")).ShouldNotBeNull();
    }

    [Fact]
    public async Task GetUnitAnimation_ShouldReturnNull_WhenOnlyOneSpriteEntryExists()
    {
        // Arrange
        await using var mmuxStream = CreateMmuxStreamWithManifest(
            "LCT-1V", "Locust", "2.0", includeSpriteImage: true);
        var sut = CreateServiceWithMockProvider("LCT-1V", mmuxStream);

        // Act
        var animation = await sut.GetUnitAnimation("LCT-1V");

        // Assert
        animation.ShouldBeNull();
        (await sut.GetUnitData("LCT-1V")).ShouldNotBeNull();
    }

    [Fact]
    public async Task GetUnitAnimation_ShouldDropStaleAtlas_WhenV1PackageOverwritesV2()
    {
        // Arrange
        var v2Provider = Substitute.For<IResourceStreamProvider>();
        var v1Provider = Substitute.For<IResourceStreamProvider>();
        await using var v2Stream = CreateMmuxStreamWithManifest(
            "LCT-1V", "Locust", "2.0", includeSpriteImage: true, includeSpriteMetadata: true);
        await using var v1Stream = CreateTestMmuxStream("LCT-1V", "Locust");

        v2Provider.GetAvailableResourceIds().Returns(["LCT-1V"]);
        v2Provider.GetResourceStream("LCT-1V").Returns(v2Stream);
        v1Provider.GetAvailableResourceIds().Returns(["LCT-1V"]);
        v1Provider.GetResourceStream("LCT-1V").Returns(v1Stream);

        var sut = new UnitCachingService([v2Provider, v1Provider], _loggerFactory, new MmuxUnitPackageReader());

        // Act
        var animation = await sut.GetUnitAnimation("LCT-1V");

        // Assert
        animation.ShouldBeNull();
        (await sut.GetUnitData("LCT-1V")).ShouldNotBeNull();
    }

    [Fact]
    public async Task GetAllUnits_ShouldReturnAllUnits_WhenInitialized()
    {
        // Arrange
        await using var mmuxStream = CreateTestMmuxStream("LCT-1V", "Locust");
        var sut = CreateServiceWithMockProvider("LCT-1V", mmuxStream);

        // Act
        var units = (await sut.GetAllUnits()).ToList();

        // Assert
        units.ShouldNotBeEmpty();
        units.ShouldContain(u => u.Model == "LCT-1V");
    }

    [Fact]
    public async Task ClearCache_ShouldForceReinitialization()
    {
        // Arrange
        await using var mmuxStream1 = CreateTestMmuxStream("LCT-1V", "Locust");
        await using var mmuxStream2 = CreateTestMmuxStream("LCT-1V", "Locust");
        var sut = CreateServiceWithMockProvider("LCT-1V", mmuxStream1);
        // Return a fresh stream for the second initialization after ClearCache
        _resourceProvider.GetResourceStream("LCT-1V").Returns(mmuxStream1, mmuxStream2);
        
        // Ensure the cache is initialized
        var initialModels = (await sut.GetAvailableModels()).ToList();
        initialModels.ShouldNotBeEmpty();

        // Act
        await sut.ClearCache();
        var modelsAfterClear = (await sut.GetAvailableModels()).ToList();

        // Assert
        modelsAfterClear.ShouldNotBeEmpty();
        await _resourceProvider.Received(2).GetAvailableResourceIds();
    }
    
    [Fact]
    public async Task GetAvailableModels_ShouldReturnedCachedData_OnSecondInvocation()
    {
        // Arrange
        await using var mmuxStream = CreateTestMmuxStream("LCT-1V", "Locust");
        _resourceProvider.GetResourceStream("LCT-1V").Returns(mmuxStream);
        var sut = CreateServiceWithMockProvider("LCT-1V", mmuxStream);
        
        // Ensure the cache is initialized
        var initialModels = (await sut.GetAvailableModels()).ToList();
        initialModels.ShouldNotBeEmpty();

        // Act
        var modelsAfterClear = (await sut.GetAvailableModels()).ToList();

        // Assert
        modelsAfterClear.ShouldNotBeEmpty();
        await _resourceProvider.Received(1).GetAvailableResourceIds();
    }

    [Fact]
    public async Task Service_ShouldHandleMultipleProviders()
    {
        // Arrange
        var mockProvider1 = Substitute.For<IResourceStreamProvider>();
        mockProvider1.GetAvailableResourceIds().Returns(["LCT-1V"]);
        await using var mmuxStream1 = CreateTestMmuxStream("LCT-1V", "Locust");
        mockProvider1.GetResourceStream("LCT-1V").Returns(mmuxStream1);

        var mockProvider2 = Substitute.For<IResourceStreamProvider>();
        mockProvider2.GetAvailableResourceIds().Returns(["SHD-2D"]);
        await using var mmuxStream2 = CreateTestMmuxStream("SHD-2D", "Shadowhawk");
        mockProvider2.GetResourceStream("SHD-2D").Returns(mmuxStream2);

        var sut = new UnitCachingService([mockProvider1, mockProvider2], _loggerFactory, new MmuxUnitPackageReader());

        // Act
        var models = (await sut.GetAvailableModels()).ToList();

        // Assert
        models.ShouldContain("LCT-1V");
        models.ShouldContain("SHD-2D");
        models.Count.ShouldBe(2);
    }

    [Fact]
    public async Task GetCachedCount_ShouldReturnCountForProvider()
    {
        // Arrange
        _resourceProvider.Id.Returns("provider-a");
        await using var mmuxStream = CreateTestMmuxStream("LCT-1V", "Locust");
        var sut = CreateServiceWithMockProvider("LCT-1V", mmuxStream);

        // Act
        await sut.GetAvailableModels();
        var count = await sut.GetCachedCount("provider-a");

        // Assert
        count.ShouldBe(1);
    }

    [Fact]
    public async Task GetCachedCount_ShouldCountMultipleModelsFromSameProvider()
    {
        // Arrange
        var provider = Substitute.For<IResourceStreamProvider>();
        provider.Id.Returns("provider-a");
        provider.GetAvailableResourceIds().Returns(["LCT-1V", "SHD-2D"]);
        provider.GetResourceStream(Arg.Any<string>())
            .Returns(ci => CreateTestMmuxStream((string)ci[0], "Test"));

        var sut = new UnitCachingService([provider], _loggerFactory, new MmuxUnitPackageReader());

        // Act
        await sut.GetAvailableModels();

        // Assert
        (await sut.GetCachedCount("provider-a")).ShouldBe(2);
    }

    [Fact]
    public async Task GetCachedCount_WhenDuplicateModelOverwritten_AttributesToOverwritingProvider()
    {
        // Arrange — provider1 serves LCT-1V first; provider2 (lower in list) overwrites it
        var provider1 = Substitute.For<IResourceStreamProvider>();
        provider1.Id.Returns("a");
        provider1.GetAvailableResourceIds().Returns(["LCT-1V"]);
        provider1.GetResourceStream("LCT-1V").Returns(CreateTestMmuxStream("LCT-1V", "Locust-A"));

        var provider2 = Substitute.For<IResourceStreamProvider>();
        provider2.Id.Returns("b");
        provider2.GetAvailableResourceIds().Returns(["LCT-1V"]);
        provider2.GetResourceStream("LCT-1V").Returns(CreateTestMmuxStream("LCT-1V", "Locust-B"));

        var sut = new UnitCachingService([provider1, provider2], _loggerFactory, new MmuxUnitPackageReader());

        // Act
        await sut.GetAvailableModels();

        // Assert — the overwriting provider owns the model
        (await sut.GetCachedCount("a")).ShouldBe(0);
        (await sut.GetCachedCount("b")).ShouldBe(1);
        (await sut.GetCachedCount("unknown")).ShouldBe(0);
    }

    [Fact]
    public async Task GetCachedCount_WhenProviderIdNullOrEmpty_ReturnsZero()
    {
        // Arrange
        var sut = new UnitCachingService([], _loggerFactory, new MmuxUnitPackageReader());

        // Act & Assert — no initialization is triggered for null/empty provider ids
        (await sut.GetCachedCount(null!)).ShouldBe(0);
        (await sut.GetCachedCount(string.Empty)).ShouldBe(0);
    }

    [Fact]
    public async Task Service_ShouldHandleEmptyProviders()
    {
        // Arrange
        var sut = new UnitCachingService([], _loggerFactory, new MmuxUnitPackageReader());

        // Act
        var models = await sut.GetAvailableModels();

        // Assert
        models.ShouldBeEmpty();
    }

    [Fact]
    public async Task LoadUnitsFromStreamProviders_ShouldContinueOnResourceAndProviderErrors()
    {
        // Arrange
        var mockProvider1 = Substitute.For<IResourceStreamProvider>();
        // Provider1 returns two IDs: one good and one bad that will throw when fetching a stream
        mockProvider1.GetAvailableResourceIds().Returns(["GOOD", "BAD"]);
        await using var goodStream = CreateTestMmuxStream("LCT-1V", "Locust");
        mockProvider1.GetResourceStream("GOOD").Returns(goodStream);
        mockProvider1.GetResourceStream("BAD")
            .Returns(Task.FromException<Stream?>(new Exception("bad resource error")));

        var mockProvider2 = Substitute.For<IResourceStreamProvider>();
        // Provider2 will throw when listing resources to trigger provider-level catch
        mockProvider2.GetAvailableResourceIds()
            .Returns(Task.FromException<IEnumerable<string>>(new Exception("provider enumeration failed")));

        var sut = new UnitCachingService([mockProvider1, mockProvider2], _loggerFactory, new MmuxUnitPackageReader());

        // Act
        var models = (await sut.GetAvailableModels()).ToList();

        // Assert: a valid model from GOOD should be present; BAD should not stop processing
        models.ShouldContain("LCT-1V");
        models.ShouldNotContain("BAD");

        // Verify that LogError was called
        _logger.Received(1).Log(
            LogLevel.Error,
            Arg.Any<EventId>(),
            Arg.Any<object>(),
            Arg.Is<Exception>(ex => ex.Message == "bad resource error"),
            Arg.Any<Func<object, Exception?, string>>());
    }

    [Fact]
    public async Task LoadUnitsFromStreamProviders_ShouldLogAndSkip_WhenUnitJsonMissing()
    {
        // Arrange
        var mockProvider = Substitute.For<IResourceStreamProvider>();
        mockProvider.GetAvailableResourceIds().Returns(["MISSING_JSON"]);
        await using var badStream = CreateMmuxStreamMissingUnitJson();
        mockProvider.GetResourceStream("MISSING_JSON").Returns(badStream);

        var sut = new UnitCachingService([mockProvider], _loggerFactory, new MmuxUnitPackageReader());

        // Act
        var models = (await sut.GetAvailableModels()).ToList();

        // Assert: no models added
        models.ShouldBeEmpty();

        // Verify that LogError was called
        _logger.Received(1).Log(
            LogLevel.Error,
            Arg.Any<EventId>(),
            Arg.Any<object>(),
            Arg.Is<Exception>(ex => ex.Message == "MMUX package missing unit.json"),
            Arg.Any<Func<object, Exception?, string>>());
    }

    [Fact]
    public async Task LoadUnitsFromStreamProviders_ShouldLogAndSkip_WhenUnitPngMissing()
    {
        // Arrange
        var mockProvider = Substitute.For<IResourceStreamProvider>();
        mockProvider.GetAvailableResourceIds().Returns(["MISSING_PNG"]);
        await using var badStream = CreateMmuxStreamMissingImage("ABC-1", "Test");
        mockProvider.GetResourceStream("MISSING_PNG").Returns(badStream);

        var sut = new UnitCachingService([mockProvider], _loggerFactory, new MmuxUnitPackageReader());

        // Act
        var models = (await sut.GetAvailableModels()).ToList();

        // Assert: model should not be added because image missing causes an exception
        models.ShouldBeEmpty();

        // Verify that LogError was called
        _logger.Received(1).Log(
            LogLevel.Error,
            Arg.Any<EventId>(),
            Arg.Any<object>(),
            Arg.Is<Exception>(ex => ex.Message == "MMUX package missing unit.png"),
            Arg.Any<Func<object, Exception?, string>>());
    }

    [Fact]
    public async Task LoadUnitsFromStreamProviders_ShouldLogAndSkip_WhenUnitJsonInvalidModel()
    {
        // Arrange
        var mockProvider = Substitute.For<IResourceStreamProvider>();
        mockProvider.GetAvailableResourceIds().Returns(["INVALID_UNIT_JSON"]);
        await using var badStream = CreateMmuxStreamWithInvalidUnitJson();
        mockProvider.GetResourceStream("INVALID_UNIT_JSON").Returns(badStream);

        var sut = new UnitCachingService([mockProvider], _loggerFactory, new MmuxUnitPackageReader());

        // Act
        var models = (await sut.GetAvailableModels()).ToList();

        // Assert: no models added due to invalid unit.json (missing/empty Model)
        models.ShouldBeEmpty();

        // Verify that LogError was called
        _logger.Received(1).Log(
            LogLevel.Error,
            Arg.Any<EventId>(),
            Arg.Any<object>(),
            Arg.Is<Exception>(ex => ex.Message == "Failed to deserialize unit.json"),
            Arg.Any<Func<object, Exception?, string>>());
    }

    [Fact]
    public async Task LoadUnits_ShouldRaiseLoadProgressEvents_WithIncreasingCounts()
    {
        // Arrange
        const int unitCount = 5;
        var unitIds = Enumerable.Range(1, unitCount).Select(i => $"UNIT-{i}").ToArray();
        var provider = Substitute.For<IResourceStreamProvider>();
        provider.GetAvailableResourceIds().Returns(unitIds);
        provider.GetResourceStream(Arg.Any<string>())
            .Returns(ci => CreateTestMmuxStream((string)ci[0], "Test"));

        var sut = new UnitCachingService([provider], _loggerFactory, new MmuxUnitPackageReader());
        var progressEvents = new List<ResourceLoadProgressEventArgs>();
        sut.LoadProgress += (_, e) => progressEvents.Add(e);

        // Act
        var models = (await sut.GetAvailableModels()).ToList();

        // Assert
        progressEvents.ShouldNotBeEmpty();
        progressEvents[0].LoadedCount.ShouldBe(0);
        progressEvents[0].TotalCount.ShouldBe(unitCount);
        progressEvents[^1].LoadedCount.ShouldBe(unitCount);
        progressEvents[^1].TotalCount.ShouldBe(unitCount);
        progressEvents.Select(e => e.LoadedCount).ShouldBeInOrder();
        models.Count.ShouldBe(unitCount);
    }

    [Fact]
    public async Task LoadUnits_ShouldKeepTotalCountStable_AcrossMultipleProviders()
    {
        // Arrange
        var provider1 = Substitute.For<IResourceStreamProvider>();
        provider1.GetAvailableResourceIds().Returns(["LCT-1V"]);
        provider1.GetResourceStream("LCT-1V").Returns(CreateTestMmuxStream("LCT-1V", "Locust"));

        var provider2 = Substitute.For<IResourceStreamProvider>();
        provider2.GetAvailableResourceIds().Returns(["SHD-2D", "WVR-6R"]);
        provider2.GetResourceStream(Arg.Any<string>())
            .Returns(ci => CreateTestMmuxStream((string)ci[0], "Test"));

        var sut = new UnitCachingService([provider1, provider2], _loggerFactory, new MmuxUnitPackageReader());
        var progressEvents = new List<ResourceLoadProgressEventArgs>();
        sut.LoadProgress += (_, e) => progressEvents.Add(e);

        // Act
        var models = (await sut.GetAvailableModels()).ToList();

        // Assert
        models.Count.ShouldBe(3);
        progressEvents.ShouldNotBeEmpty();
        // The total is finalized up front (3) and never changes while loading
        progressEvents.Select(e => e.TotalCount).Distinct().ShouldHaveSingleItem();
        progressEvents[0].TotalCount.ShouldBe(3);
        progressEvents[^1].LoadedCount.ShouldBe(3);
        // Reported progress (loaded/total) never decreases
        var normalized = progressEvents.Select(e => (double)e.LoadedCount / e.TotalCount).ToList();
        for (var i = 1; i < normalized.Count; i++)
            normalized[i].ShouldBeGreaterThanOrEqualTo(normalized[i - 1]);
    }

    [Fact]
    public async Task LoadUnits_ShouldAdvanceProgress_WhenLaterTaskCompletesBeforeDelayedEarlierTask()
    {
        // Arrange
        var provider = Substitute.For<IResourceStreamProvider>();
        // DELAYED comes first in the batch but is blocked; FAST completes first
        provider.GetAvailableResourceIds().Returns(["DELAYED", "FAST"]);

        var delayedGate = new TaskCompletionSource<Stream?>(TaskCreationOptions.RunContinuationsAsynchronously);
        provider.GetResourceStream("DELAYED").Returns(delayedGate.Task);
        provider.GetResourceStream("FAST").Returns(CreateTestMmuxStream("FAST", "Fast"));

        var sut = new UnitCachingService([provider], _loggerFactory, new MmuxUnitPackageReader());
        var progressEvents = new List<ResourceLoadProgressEventArgs>();
        sut.LoadProgress += (_, e) => progressEvents.Add(e);

        // Act - start loading; FAST completes while DELAYED is still blocked
        var loadTask = sut.GetAvailableModels();

        // Progress must advance past zero as soon as FAST completes, without waiting on DELAYED
        var advancedBeforeRelease = await Task.Run(async () =>
        {
            for (var i = 0; i < 100; i++)
            {
                if (progressEvents.Any(e => e.LoadedCount > 0)) return true;
                await Task.Delay(10);
            }
            return false;
        });

        // Assert - progress reports 1/2 (FAST done) while DELAYED is still pending
        advancedBeforeRelease.ShouldBeTrue();
        progressEvents.Any(e => e.LoadedCount == 1 && e.TotalCount == 2).ShouldBeTrue();

        // Release the delayed task and finish
        delayedGate.SetResult(CreateTestMmuxStream("DELAYED", "Delayed"));
        await loadTask;

        progressEvents[^1].LoadedCount.ShouldBe(2);
        progressEvents[^1].TotalCount.ShouldBe(2);
    }

    [Fact]
    public async Task SetProviders_ShouldReplaceProviderSet_AndForceReinitialization()
    {
        // Arrange
        await using var streamA = CreateTestMmuxStream("LCT-1V", "Locust");
        var providerA = Substitute.For<IResourceStreamProvider>();
        providerA.GetAvailableResourceIds().Returns(["LCT-1V"]);
        providerA.GetResourceStream("LCT-1V").Returns(streamA);

        await using var streamB = CreateTestMmuxStream("SHD-2D", "Shadowhawk");
        var providerB = Substitute.For<IResourceStreamProvider>();
        providerB.GetAvailableResourceIds().Returns(["SHD-2D"]);
        providerB.GetResourceStream("SHD-2D").Returns(streamB);

        var sut = new UnitCachingService([providerA], _loggerFactory, new MmuxUnitPackageReader());

        // Act
        var modelsBefore = (await sut.GetAvailableModels()).ToList();
        await sut.SetProviders([providerB]);
        var modelsAfter = (await sut.GetAvailableModels()).ToList();

        // Assert
        modelsBefore.ShouldContain("LCT-1V");
        modelsAfter.ShouldContain("SHD-2D");
        modelsAfter.ShouldNotContain("LCT-1V");
    }

    [Fact]
    public async Task LoadUnits_RepeatedProviderPositions_AreProcessedSeparately_WithFinalOccurrenceAuthoritative()
    {
        // Arrange - the same provider instance appears at positions 0 and 2, with B between
        // them. All three produce the same model; A's second (position 2) occurrence must be
        // authoritative even though B is a different provider in between.
        var providerA = Substitute.For<IResourceStreamProvider>();
        providerA.GetAvailableResourceIds().Returns(["LCT-1V"]);
        providerA.GetResourceStream("LCT-1V")
            .Returns(CreateTestMmuxStream("LCT-1V", "Locust-A"),
                     CreateTestMmuxStream("LCT-1V", "Locust-A-Last"));

        var providerB = Substitute.For<IResourceStreamProvider>();
        providerB.GetAvailableResourceIds().Returns(["LCT-1V"]);
        providerB.GetResourceStream("LCT-1V").Returns(CreateTestMmuxStream("LCT-1V", "Locust-B"));

        var sut = new UnitCachingService([providerA, providerB, providerA], _loggerFactory, new MmuxUnitPackageReader());

        // Act
        var unitData = await sut.GetUnitData("LCT-1V");

        // Assert - position 2 (the final 'A') loads last and therefore overwrites both the
        // position 0 'A' and the middle 'B'.
        unitData.ShouldNotBeNull();
        unitData.Value.Chassis.ShouldBe("Locust-A-Last");
    }

    [Fact]
    public async Task Service_LaterProviderShouldOverwriteEarlier_WhenSameModel()
    {
        // Arrange — provider1 serves "LCT-1V" with chassis "Locust-1" and image bytes [1];
        // provider2 (lower in list) serves the same model with chassis "Locust-2" and image
        // bytes [2]. The later provider must win for both chassis and image.
        var provider1Image = new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0x01 };
        var provider2Image = new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0x02 };
        var provider1 = Substitute.For<IResourceStreamProvider>();
        provider1.GetAvailableResourceIds().Returns(["LCT-1V"]);
        provider1.GetResourceStream("LCT-1V")
            .Returns(CreateTestMmuxStream("LCT-1V", "Locust-1", provider1Image));

        var provider2 = Substitute.For<IResourceStreamProvider>();
        provider2.GetAvailableResourceIds().Returns(["LCT-1V"]);
        provider2.GetResourceStream("LCT-1V")
            .Returns(CreateTestMmuxStream("LCT-1V", "Locust-2", provider2Image));

        var sut = new UnitCachingService([provider1, provider2], _loggerFactory, new MmuxUnitPackageReader());

        // Act
        var models = (await sut.GetAvailableModels()).ToList();
        var unitData = await sut.GetUnitData("LCT-1V");
        var image = await sut.GetUnitImage("LCT-1V");

        // Assert — only one unit, chassis and image reflect provider2 (later/lower in list)
        models.Count.ShouldBe(1);
        models.ShouldContain("LCT-1V");
        unitData.ShouldNotBeNull();
        unitData.Value.Chassis.ShouldBe("Locust-2");
        image.ShouldNotBeNull();
        image.ShouldBe(provider2Image);
    }

    [Fact]
    public async Task Service_UniqueAssetsFromBothProviders_ShouldAllBePresent()
    {
        // Arrange — provider1 serves LCT-1V, provider2 serves SHD-2D and WVR-6R
        var provider1 = Substitute.For<IResourceStreamProvider>();
        provider1.GetAvailableResourceIds().Returns(["LCT-1V"]);
        provider1.GetResourceStream("LCT-1V")
            .Returns(CreateTestMmuxStream("LCT-1V", "Locust"));

        var provider2 = Substitute.For<IResourceStreamProvider>();
        provider2.GetAvailableResourceIds().Returns(["SHD-2D", "WVR-6R"]);
        provider2.GetResourceStream(Arg.Any<string>())
            .Returns(ci => CreateTestMmuxStream((string)ci[0], "Test"));

        var sut = new UnitCachingService([provider1, provider2], _loggerFactory, new MmuxUnitPackageReader());

        // Act
        var models = (await sut.GetAvailableModels()).ToList();

        // Assert — all three unique units from both providers are present
        models.Count.ShouldBe(3);
        models.ShouldContain("LCT-1V");
        models.ShouldContain("SHD-2D");
        models.ShouldContain("WVR-6R");
    }

    [Fact]
    public async Task ReloadProviders_ShouldReinitialize_FromCurrentProviders()
    {
        // Arrange
        await using var stream1 = CreateTestMmuxStream("LCT-1V", "Locust");
        await using var stream2 = CreateTestMmuxStream("LCT-1V", "Locust");
        var provider = Substitute.For<IResourceStreamProvider>();
        provider.GetAvailableResourceIds().Returns(["LCT-1V"]);
        provider.GetResourceStream("LCT-1V").Returns(stream1, stream2);

        var sut = new UnitCachingService([provider], _loggerFactory, new MmuxUnitPackageReader());
        await sut.GetAvailableModels();

        // Act
        await sut.ReloadProviders();

        // Assert - reload re-enumerates the provider
        await provider.Received(2).GetAvailableResourceIds();
    }

    [Fact]
    public async Task ConcurrentReloadAndAccess_ShouldNotCorruptState()
    {
        // Arrange
        const int unitCount = 5;
        var provider = Substitute.For<IResourceStreamProvider>();
        provider.GetAvailableResourceIds().Returns(
            Enumerable.Range(1, unitCount).Select(i => $"UNIT-{i}").ToArray());
        provider.GetResourceStream(Arg.Any<string>())
            .Returns(ci => CreateTestMmuxStream((string)ci[0], "Test"));

        var sut = new UnitCachingService([provider], _loggerFactory, new MmuxUnitPackageReader());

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
                await sut.GetAvailableModels();
            }
        });

        await Task.WhenAll(reloadTask, readTask);

        // Assert - state is consistent after concurrent operations
        var models = (await sut.GetAvailableModels()).ToList();
        models.Count.ShouldBe(unitCount);
    }

    [Fact]
    public async Task GetUnitPreview_ShouldReturnPreviewAndMetadata_WhenPackageHasThePair()
    {
        // A preview is optional in a v1 package too, so it must not require a manifest bump.
        await using var mmuxStream = CreateMmuxStreamWithManifest(
            "LCT-1V", "Locust", manifestVersion: null,
            includePreviewImage: true, includePreviewMetadata: true);
        var sut = CreateServiceWithMockProvider("LCT-1V", mmuxStream);

        var preview = await sut.GetUnitPreview("LCT-1V");

        preview.ShouldNotBeNull();
        preview.Image.ShouldNotBeEmpty();
        preview.Sheet.ShouldNotBeNull();
        preview.Sheet.IsValid.ShouldBeTrue();
        preview.Sheet.Canvas!.Width.ShouldBe(128);
        preview.Sheet.UnitRect!.Width.ShouldBe(82);
        preview.Sheet.Pivot!.Y.ShouldBe(120);
        preview.Sheet.View!.PitchDegrees.ShouldBe(10);
    }

    [Fact]
    public async Task GetUnitPreview_ShouldReturnNull_WhenPackageHasNoPreview()
    {
        await using var mmuxStream = CreateMmuxStreamWithManifest(
            "LCT-1V", "Locust", manifestVersion: "2.0");
        var sut = CreateServiceWithMockProvider("LCT-1V", mmuxStream);

        var preview = await sut.GetUnitPreview("LCT-1V");

        preview.ShouldBeNull();
    }

    [Fact]
    public async Task GetUnitPreview_ShouldKeepTheImageWithAFullCanvasFallback_WhenMetadataIsInvalid()
    {
        await using var mmuxStream = CreateMmuxStreamWithManifest(
            "LCT-1V", "Locust", manifestVersion: "2.0",
            includePreviewImage: true,
            includePreviewMetadata: true,
            previewMetadataJson: """{ "canvas": { "width": 128, "height": 128 } }""");
        var sut = CreateServiceWithMockProvider("LCT-1V", mmuxStream);

        var preview = await sut.GetUnitPreview("LCT-1V");

        preview.ShouldNotBeNull();
        preview.Image.ShouldNotBeEmpty();
        preview.Sheet.ShouldBeNull();
        (await sut.GetUnitData("LCT-1V")).ShouldNotBeNull();
    }

    [Fact]
    public async Task GetUnitPreview_ShouldReturnNull_WhenThePreviewPayloadIsNotAPng()
    {
        await using var mmuxStream = CreateMmuxStreamWithManifest(
            "LCT-1V", "Locust", manifestVersion: "2.0",
            includePreviewImage: true,
            includePreviewMetadata: true,
            previewImageBytes: [0x00, 0x01, 0x02, 0x03]);
        var sut = CreateServiceWithMockProvider("LCT-1V", mmuxStream);

        var preview = await sut.GetUnitPreview("LCT-1V");

        preview.ShouldBeNull();
        (await sut.GetUnitImage("LCT-1V")).ShouldNotBeNull();
    }

    [Fact]
    public async Task GetUnitPreview_ShouldDropThePreviousPreview_WhenAnOverwritingPackageHasNone()
    {
        var provider1 = Substitute.For<IResourceStreamProvider>();
        provider1.GetAvailableResourceIds().Returns(["LCT-1V"]);
        provider1.GetResourceStream("LCT-1V").Returns(CreateMmuxStreamWithManifest(
            "LCT-1V", "Locust-1", "2.0",
            includePreviewImage: true, includePreviewMetadata: true));

        var provider2 = Substitute.For<IResourceStreamProvider>();
        provider2.GetAvailableResourceIds().Returns(["LCT-1V"]);
        provider2.GetResourceStream("LCT-1V").Returns(CreateMmuxStreamWithManifest(
            "LCT-1V", "Locust-2", "2.0"));

        var sut = new UnitCachingService([provider1, provider2], _loggerFactory, new MmuxUnitPackageReader());

        var preview = await sut.GetUnitPreview("LCT-1V");

        preview.ShouldBeNull("a package without a preview must not inherit the previous package's art");
        var unitData = await sut.GetUnitData("LCT-1V");
        unitData.ShouldNotBeNull();
        unitData.GetValueOrDefault().Chassis.ShouldBe("Locust-2");
    }

    [Fact]
    public async Task GetUnitPreviewPartMasks_ShouldLogWarning_WhenPreviewMaskPairIsIncomplete()
    {
        await using var mmuxStream = CreateMmuxStreamWithManifest(
            "LCT-1V", "Locust", "2.0", includePreviewPartMaskImage: true);
        var sut = CreateServiceWithMockProvider("LCT-1V", mmuxStream);

        var masks = await sut.GetUnitPreviewPartMasks("LCT-1V");

        masks.ShouldBeNull();
        (await sut.GetUnitData("LCT-1V")).ShouldNotBeNull();
        _logger.Received(1).Log(
            LogLevel.Warning,
            Arg.Any<EventId>(),
            Arg.Is<object>(state =>
                state.ToString()!.Contains("unusable destroyed-part mask data") &&
                state.ToString()!.Contains("unit-preview-parts.json")),
            Arg.Any<Exception?>(),
            Arg.Any<Func<object, Exception?, string>>());
    }

    [Fact]
    public async Task GetUnitPronePartMasks_ShouldLogWarning_WhenProneMaskPairIsIncomplete()
    {
        await using var mmuxStream = CreateMmuxStreamWithManifest(
            "LCT-1V", "Locust", "2.0", includePronePartMaskImage: true);
        var sut = CreateServiceWithMockProvider("LCT-1V", mmuxStream);

        var masks = await sut.GetUnitPronePartMasks("LCT-1V");

        masks.ShouldBeNull();
        (await sut.GetUnitData("LCT-1V")).ShouldNotBeNull();
        _logger.Received(1).Log(
            LogLevel.Warning,
            Arg.Any<EventId>(),
            Arg.Is<object>(state =>
                state.ToString()!.Contains("unusable destroyed-part mask data") &&
                state.ToString()!.Contains("unit-prone-parts.json")),
            Arg.Any<Exception?>(),
            Arg.Any<Func<object, Exception?, string>>());
    }
}
