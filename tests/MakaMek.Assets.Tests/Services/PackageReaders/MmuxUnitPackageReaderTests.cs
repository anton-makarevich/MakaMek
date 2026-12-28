using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;
using System.Text.Json;
using Sanet.MakaMek.Assets.Models.Units;
using Sanet.MakaMek.Assets.Services.PackageReaders;
using Sanet.MakaMek.Core.Data.Serialization.Converters;
using Sanet.MakaMek.Core.Data.Units;
using Sanet.MakaMek.Core.Data.Units.Components;
using Sanet.MakaMek.Core.Models.Units;
using Sanet.MakaMek.Map.Models;
using Shouldly;

namespace Sanet.MakaMek.Assets.Tests.Services.PackageReaders;

public class MmuxUnitPackageReaderTests
{
    private readonly MmuxUnitPackageReader _sut = new();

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

    // A complete 1x1 PNG: the preview reader rejects payloads that are only the PNG signature.
    private static readonly byte[] DefaultImage = Convert.FromBase64String(
        "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mP8z8BQDwAEhQGAhKmMIQAAAABJRU5ErkJggg==");

    // A complete 128x128 PNG matching ValidPreviewMetadataJson's canvas.
    private static readonly byte[] ProneImage = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

    private static readonly byte[] PreviewImage = Convert.FromBase64String(
        "iVBORw0KGgoAAAANSUhEUgAAAIAAAACACAYAAADDPmHLAAAAVklEQVR42u3BMQEAAADCoPVPbQwfoAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAOBvAI8AAYr5gj4AAAAASUVORK5CYII=");

    private static readonly byte[] DefaultAtlas = [0x89, 0x50, 0x4E, 0x47, 0x0D];

    // Signature + IHDR chunk + IEND chunk: a structurally valid PNG datastream that carries no pixels.
    private static byte[] PngWithoutImageData()
    {
        var png = PreviewImage;
        return [.. png[..33], .. png[^12..]];
    }

    private const string ValidSpriteMetadataJson = """
        {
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

    private const string ValidMaskPaletteJson = """
        {
          "palette": {
            "LeftArm": 102,
            "RightArm": 119,
            "LeftLeg": 153,
            "RightLeg": 170,
            "LeftTorso": 17,
            "CenterTorso": 34,
            "RightTorso": 51
          }
        }
        """;

    private const string ValidStillMaskMetadataJson = """
        {
          "cellWidth": 128,
          "cellHeight": 128,
          "padding": 0,
          "rects": {
            "LeftArm": { "x": 1, "y": 2, "width": 4, "height": 5 },
            "RightArm": { "x": 6, "y": 2, "width": 4, "height": 5 },
            "LeftLeg": { "x": 2, "y": 8, "width": 4, "height": 6 },
            "RightLeg": { "x": 7, "y": 8, "width": 4, "height": 6 }
          },
          "animations": {},
          "static": { "x": 0, "y": 0, "width": 128, "height": 128 }
        }
        """;

    private const string ValidMaskMetadataJson = """
        {
          "cellWidth": 16,
          "cellHeight": 18,
          "padding": 2,
          "rects": {
            "LeftArm": { "x": 1, "y": 2, "width": 4, "height": 5 },
            "RightArm": { "x": 6, "y": 2, "width": 4, "height": 5 },
            "LeftLeg": { "x": 2, "y": 8, "width": 4, "height": 6 },
            "RightLeg": { "x": 7, "y": 8, "width": 4, "height": 6 }
          },
          "animations": { "Walk": { "row": 0, "frames": 2 } },
          "static": { "x": 2, "y": 2, "width": 16, "height": 18 }
        }
        """;

    private static string UnitJson(string model = "LCT-1V", string chassis = "Locust") =>
        JsonSerializer.Serialize(new UnitData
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
        }, JsonOptions);

    private static MemoryStream CreatePackage(
        string? manifestJson = null,
        bool includeUnitJson = true,
        string? unitJson = null,
        bool includeImage = true,
        bool includeProneImage = false,
        byte[]? proneImageBytes = null,
        bool storeProneImageUncompressed = false,
        bool includeSpriteImage = false,
        bool includeSpriteMetadata = false,
        string? spriteMetadataJson = null,
        bool includePartMaskImage = false,
        bool includePartMaskMetadata = false,
        string? partMaskMetadataJson = null,
        bool includePreviewImage = false,
        bool includePreviewMetadata = false,
        string? previewMetadataJson = null,
        byte[]? previewImageBytes = null,
        bool includePreviewPartMaskImage = false,
        bool includePreviewPartMaskMetadata = false,
        string? previewPartMaskMetadataJson = null,
        bool includePronePartMaskImage = false,
        bool includePronePartMaskMetadata = false,
        string? pronePartMaskMetadataJson = null,
        bool storeAtlasesUncompressed = false,
        bool storePreviewMetadataUncompressed = false,
        bool includeMaskPalette = true,
        string? maskPaletteJson = null,
        bool includeMaskPaletteWithoutMasks = false,
        bool duplicateMaskPalette = false)
    {
        var memoryStream = new MemoryStream();
        var hasAnyMaskEntry = includePartMaskImage || includePartMaskMetadata
                              || includePreviewPartMaskImage || includePreviewPartMaskMetadata
                              || includePronePartMaskImage || includePronePartMaskMetadata;

        using (var archive = new ZipArchive(memoryStream, ZipArchiveMode.Create, true))
        {
            if (manifestJson is not null)
            {
                AddTextEntry(archive, "manifest.json", manifestJson);
            }

            if (includeUnitJson)
            {
                AddTextEntry(archive, "unit.json", unitJson ?? UnitJson());
            }

            if (includeImage)
            {
                AddBinaryEntry(archive, "unit.png", DefaultImage);
            }

            if (includeProneImage)
            {
                AddBinaryEntry(archive, "unit-prone.png", proneImageBytes ?? ProneImage,
                    storeProneImageUncompressed);
            }

            if (includeSpriteImage)
            {
                AddBinaryEntry(archive, "unit-sprites.png", DefaultAtlas, storeAtlasesUncompressed);
            }

            if (includeSpriteMetadata)
            {
                AddTextEntry(archive, "unit-sprites.json", spriteMetadataJson ?? ValidSpriteMetadataJson);
            }

            if (includePartMaskImage)
            {
                AddBinaryEntry(archive, "unit-parts.png", DefaultAtlas, storeAtlasesUncompressed);
            }

            if (includePartMaskMetadata)
            {
                AddTextEntry(archive, "unit-parts.json", partMaskMetadataJson ?? ValidMaskMetadataJson);
            }

            if (includePreviewImage)
            {
                AddBinaryEntry(archive, "unit-preview.png",
                    previewImageBytes ?? PreviewImage, storeAtlasesUncompressed);
            }

            if (includePreviewMetadata)
            {
                AddTextEntry(archive, "unit-preview.json", previewMetadataJson ?? ValidPreviewMetadataJson,
                    storePreviewMetadataUncompressed);
            }

            if (includePreviewPartMaskImage)
            {
                AddBinaryEntry(archive, "unit-preview-parts.png", DefaultAtlas, storeAtlasesUncompressed);
            }

            if (includePreviewPartMaskMetadata)
            {
                AddTextEntry(archive, "unit-preview-parts.json",
                    previewPartMaskMetadataJson ?? ValidStillMaskMetadataJson);
            }

            if (includePronePartMaskImage)
            {
                AddBinaryEntry(archive, "unit-prone-parts.png", DefaultAtlas, storeAtlasesUncompressed);
            }

            if (includePronePartMaskMetadata)
            {
                AddTextEntry(archive, "unit-prone-parts.json",
                    pronePartMaskMetadataJson ?? ValidStillMaskMetadataJson);
            }

            if (includeMaskPalette && (hasAnyMaskEntry || includeMaskPaletteWithoutMasks))
            {
                AddTextEntry(archive, UnitMaskPalette.EntryName,
                    maskPaletteJson ?? ValidMaskPaletteJson);
                if (duplicateMaskPalette)
                {
                    AddTextEntry(archive, UnitMaskPalette.EntryName,
                        maskPaletteJson ?? ValidMaskPaletteJson);
                }
            }
        }

        memoryStream.Position = 0;
        return memoryStream;
    }

    private static void AddTextEntry(ZipArchive archive, string name, string content, bool stored = false)
    {
        var entry = archive.CreateEntry(
            name,
            stored ? CompressionLevel.NoCompression : CompressionLevel.Optimal);
        using var stream = entry.Open();
        using var writer = new StreamWriter(stream);
        writer.Write(content);
    }

    private static void AddBinaryEntry(
        ZipArchive archive,
        string name,
        byte[] content,
        bool stored = false)
    {
        var entry = archive.CreateEntry(
            name,
            stored ? CompressionLevel.NoCompression : CompressionLevel.Optimal);
        using var stream = entry.Open();
        stream.Write(content, 0, content.Length);
    }

    /// <summary>
    /// Flips one byte inside a stored entry's payload so the archive's CRC no longer matches,
    /// which is how a damaged optional atlas reaches the reader in the wild.
    /// </summary>
    private static MemoryStream CorruptEntryPayload(MemoryStream package, string entryName)
    {
        var bytes = package.ToArray();
        var nameBytes = Encoding.UTF8.GetBytes(entryName);
        var nameIndex = bytes.AsSpan().IndexOf(nameBytes);
        nameIndex.ShouldBeGreaterThanOrEqualTo(0, $"'{entryName}' must be present in the package");

        // Local file header: 30 fixed bytes (the last two are the extra-field length), then the
        // entry name, then the optional extra field, then the payload.
        var extraLength = BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(nameIndex - 2, 2));
        var payloadIndex = nameIndex + nameBytes.Length + extraLength;
        bytes[payloadIndex] ^= 0xFF;

        return new MemoryStream(bytes);
    }

    private static string Manifest(string version) => $$"""{"version":"{{version}}","unitId":"LCT-1V"}""";

    [Fact]
    public async Task Read_WithoutManifest_ReturnsV1PackageWithoutAnimation()
    {
        await using var package = CreatePackage();

        var result = await _sut.Read(package);

        result.Data.Model.ShouldBe("LCT-1V");
        result.Data.Chassis.ShouldBe("Locust");
        result.Image.ShouldBe(DefaultImage);
        result.Animation.ShouldBeNull();
        result.SpriteError.ShouldBeNull();
    }

    [Theory]
    [InlineData("1.0")]
    [InlineData("1.5")]
    public async Task Read_WithV1Manifest_IgnoresSpriteEntries(string version)
    {
        // v1 packages may still carry sprite entries; only the manifest major version decides.
        await using var package = CreatePackage(
            Manifest(version), includeSpriteImage: true, includeSpriteMetadata: true);

        var result = await _sut.Read(package);

        result.Animation.ShouldBeNull();
        result.SpriteError.ShouldBeNull();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("1.0")]
    [InlineData("2.0")]
    public async Task Read_WithProneImage_ReturnsItForEverySupportedManifest(string? manifest)
    {
        await using var package = CreatePackage(
            manifest is null ? null : Manifest(manifest), includeProneImage: true);

        var result = await _sut.Read(package);

        result.ProneImage.ShouldBe(ProneImage);
    }

    [Fact]
    public async Task Read_WithoutProneImage_ReturnsNull()
    {
        await using var package = CreatePackage(Manifest("2.0"));

        var result = await _sut.Read(package);

        result.ProneImage.ShouldBeNull();
    }

    [Fact]
    public async Task Read_WithCorruptProneImage_KeepsUnitWithoutProneArt()
    {
        // A CRC-damaged optional still must not take the unit down: unit.png and its marker take over.
        await using var package = CreatePackage(
            Manifest("2.0"), includeProneImage: true, storeProneImageUncompressed: true);
        using var corrupt = CorruptEntryPayload(package, "unit-prone.png");

        var result = await _sut.Read(corrupt);

        result.ProneImage.ShouldBeNull();
        result.Image.ShouldBe(DefaultImage);
        result.Data.Model.ShouldBe("LCT-1V");
    }

    [Fact]
    public async Task Read_WithV2ManifestAndSprites_ReturnsAnimation()
    {
        await using var package = CreatePackage(
            Manifest("2.0"), includeSpriteImage: true, includeSpriteMetadata: true);

        var result = await _sut.Read(package);

        result.Animation.ShouldNotBeNull();
        result.Animation.Atlas.ShouldBe(DefaultAtlas);
        result.Animation.Sheet.CellWidth.ShouldBe(16);
        result.Animation.Sheet.CellHeight.ShouldBe(18);
        result.Animation.Sheet.Padding.ShouldBe(2);
        result.Animation.Sheet.DistanceUnits.ShouldBe("spritePixels");
        result.Animation.Sheet.Animations["Walk"].DistancePerCycle.ShouldBe(21.5);
        result.Animation.Sheet.Animations["Run"].Row.ShouldBe(1);
        result.SpriteError.ShouldBeNull();
    }

    [Fact]
    public async Task Read_WithV2ManifestAndNoSpriteEntries_ReturnsNoAnimation()
    {
        await using var package = CreatePackage(Manifest("2.0"));

        var result = await _sut.Read(package);

        result.Animation.ShouldBeNull();
        result.SpriteError.ShouldBeNull();
    }

    [Fact]
    public async Task Read_WithV2ManifestAndOnlySpriteImage_ReportsMissingMetadata()
    {
        await using var package = CreatePackage(Manifest("2.0"), includeSpriteImage: true);

        var result = await _sut.Read(package);

        result.Animation.ShouldBeNull();
        result.SpriteError.ShouldNotBeNull();
        result.SpriteError.ShouldContain("unit-sprites.json");
        result.Data.Model.ShouldBe("LCT-1V");
    }

    [Fact]
    public async Task Read_WithV2ManifestAndOnlySpriteMetadata_ReportsMissingImage()
    {
        await using var package = CreatePackage(Manifest("2.0"), includeSpriteMetadata: true);

        var result = await _sut.Read(package);

        result.Animation.ShouldBeNull();
        result.SpriteError.ShouldNotBeNull();
        result.SpriteError.ShouldContain("unit-sprites.png");
        result.Data.Model.ShouldBe("LCT-1V");
    }

    [Fact]
    public async Task Read_WithV2ManifestAndMalformedSpriteMetadata_ReportsError()
    {
        await using var package = CreatePackage(
            Manifest("2.0"),
            includeSpriteImage: true,
            includeSpriteMetadata: true,
            spriteMetadataJson: "{ \"cellWidth\": 16, oops }");

        var result = await _sut.Read(package);

        result.Animation.ShouldBeNull();
        result.SpriteError.ShouldNotBeNull();
        result.SpriteError.ShouldContain("malformed unit-sprites.json");
        result.Data.Model.ShouldBe("LCT-1V");
    }

    [Fact]
    public async Task Read_WithCorruptSpriteAtlas_ReportsErrorAndKeepsUnit()
    {
        // A CRC-damaged optional atlas must not take the unit down: the static image stays usable.
        await using var package = CreatePackage(
            Manifest("2.0"),
            includeSpriteImage: true,
            includeSpriteMetadata: true,
            storeAtlasesUncompressed: true);
        using var corrupt = CorruptEntryPayload(package, "unit-sprites.png");

        var result = await _sut.Read(corrupt);

        result.Animation.ShouldBeNull();
        result.SpriteError.ShouldNotBeNull();
        result.SpriteError.ShouldContain("sprite atlas is unreadable");
        result.Image.ShouldBe(DefaultImage);
        result.Data.Model.ShouldBe("LCT-1V");
    }

    [Theory]
    [InlineData("""{ "cellWidth": 0, "cellHeight": 18, "animations": { "Walk": { "frames": 2 } } }""")]
    [InlineData("""{ "cellWidth": 16, "cellHeight": 18, "padding": -1, "animations": { "Walk": { "frames": 2 } } }""")]
    [InlineData("""{ "cellWidth": 16, "cellHeight": 18, "animations": {} }""")]
    [InlineData("""{ "cellWidth": 16, "cellHeight": 18, "animations": { "Walk": { "frames": 0 } } }""")]
    [InlineData("null")]
    public async Task Read_WithV2ManifestAndInvalidSpriteSheet_ReportsError(string spriteMetadataJson)
    {
        await using var package = CreatePackage(
            Manifest("2.0"),
            includeSpriteImage: true,
            includeSpriteMetadata: true,
            spriteMetadataJson: spriteMetadataJson);

        var result = await _sut.Read(package);

        result.Animation.ShouldBeNull();
        result.SpriteError.ShouldNotBeNull();
        result.SpriteError.ShouldContain("invalid unit-sprites.json");
        result.Data.Model.ShouldBe("LCT-1V");
    }

    [Fact]
    public async Task Read_WithV2ManifestAndPartMasksOnly_ReturnsMasksWithoutAnimation()
    {
        // A static-only package (P3 art) can ship masks before it ships animations.
        await using var package = CreatePackage(
            Manifest("2.0"), includePartMaskImage: true, includePartMaskMetadata: true);

        var result = await _sut.Read(package);

        result.Animation.ShouldBeNull();
        result.SpriteError.ShouldBeNull();
        result.PartMasks.ShouldNotBeNull();
        result.PartMasks.Atlas.ShouldBe(DefaultAtlas);
        result.PartMasks.Palette["LeftArm"].ShouldBe(102);
        result.PartMasks.Palette["CenterTorso"].ShouldBe(34);
        result.PartMasks.Sheet.Animations["Walk"].Frames.ShouldBe(2);
        result.PartMasks.Sheet.Static!.Width.ShouldBe(16);
        result.PartMasks.Sheet.Rects["LeftArm"].ShouldBe(
            new UnitPartMaskCell { X = 1, Y = 2, Width = 4, Height = 5 });
        result.PartMaskError.ShouldBeNull();
    }

    [Fact]
    public async Task Read_WithV2ManifestAndBothOptionalPairs_ReturnsBoth()
    {
        await using var package = CreatePackage(
            Manifest("2.0"),
            includeSpriteImage: true,
            includeSpriteMetadata: true,
            includePartMaskImage: true,
            includePartMaskMetadata: true);

        var result = await _sut.Read(package);

        result.Animation.ShouldNotBeNull();
        result.PartMasks.ShouldNotBeNull();
        result.SpriteError.ShouldBeNull();
        result.PartMaskError.ShouldBeNull();
    }

    [Fact]
    public async Task Read_WithV2ManifestAndOnlyMaskImage_ReportsMissingMaskMetadata()
    {
        await using var package = CreatePackage(
            Manifest("2.0"), includePartMaskImage: true);

        var result = await _sut.Read(package);

        result.PartMasks.ShouldBeNull();
        result.PartMaskError.ShouldNotBeNull();
        result.PartMaskError.ShouldContain("unit-parts.json");
        result.Data.Model.ShouldBe("LCT-1V");
    }

    [Fact]
    public async Task Read_WithV2ManifestAndOnlyMaskMetadata_ReportsMissingMaskImage()
    {
        await using var package = CreatePackage(
            Manifest("2.0"), includePartMaskMetadata: true);

        var result = await _sut.Read(package);

        result.PartMasks.ShouldBeNull();
        result.PartMaskError.ShouldNotBeNull();
        result.PartMaskError.ShouldContain("unit-parts.png");
        result.Data.Model.ShouldBe("LCT-1V");
    }

    [Fact]
    public async Task Read_WithV2ManifestAndMalformedMaskMetadata_ReportsError()
    {
        await using var package = CreatePackage(
            Manifest("2.0"),
            includePartMaskImage: true,
            includePartMaskMetadata: true,
            partMaskMetadataJson: "{ \"cellWidth\": 16, oops }");

        var result = await _sut.Read(package);

        result.PartMasks.ShouldBeNull();
        result.PartMaskError.ShouldNotBeNull();
        result.PartMaskError.ShouldContain("malformed unit-parts.json");
        result.Data.Model.ShouldBe("LCT-1V");
    }

    [Fact]
    public async Task Read_WithCorruptMaskAtlas_ReportsErrorAndKeepsUnit()
    {
        // A CRC-damaged mask atlas is optional: report it and keep the unmasked unit.
        await using var package = CreatePackage(
            Manifest("2.0"),
            includePartMaskImage: true,
            includePartMaskMetadata: true,
            storeAtlasesUncompressed: true);
        using var corrupt = CorruptEntryPayload(package, "unit-parts.png");

        var result = await _sut.Read(corrupt);

        result.PartMasks.ShouldBeNull();
        result.PartMaskError.ShouldNotBeNull();
        result.PartMaskError.ShouldContain("part mask atlas is unreadable");
        result.Image.ShouldBe(DefaultImage);
        result.Data.Model.ShouldBe("LCT-1V");
    }

    [Theory]
    [InlineData("""{ "cellWidth": 0, "cellHeight": 18, "static": { "x": 0, "y": 0, "width": 16, "height": 18 } }""")]
    [InlineData("""{ "cellWidth": 16, "cellHeight": 18, "padding": -1, "static": { "x": 0, "y": 0, "width": 16, "height": 18 } }""")]
    [InlineData("""{ "cellWidth": 16, "cellHeight": 18 }""")]
    [InlineData("""{ "cellWidth": 16, "cellHeight": 18, "animations": null }""")]
    [InlineData("null")]
    public async Task Read_WithV2ManifestAndInvalidMaskSheet_ReportsError(string partMaskMetadataJson)
    {
        await using var package = CreatePackage(
            Manifest("2.0"),
            includePartMaskImage: true,
            includePartMaskMetadata: true,
            partMaskMetadataJson: partMaskMetadataJson);

        var result = await _sut.Read(package);

        result.PartMasks.ShouldBeNull();
        result.PartMaskError.ShouldNotBeNull();
        result.PartMaskError.ShouldContain("invalid unit-parts.json");
        result.Data.Model.ShouldBe("LCT-1V");
    }

    [Fact]
    public async Task Read_WithV1Manifest_IgnoresMaskEntries()
    {
        await using var package = CreatePackage(
            Manifest("1.0"), includePartMaskImage: true, includePartMaskMetadata: true);

        var result = await _sut.Read(package);

        result.Animation.ShouldBeNull();
        result.PartMasks.ShouldBeNull();
        result.PartMaskError.ShouldBeNull();
    }

    [Fact]
    public async Task Read_WithV2ManifestAndViewPartMasks_ReturnsBoth()
    {
        await using var package = CreatePackage(
            Manifest("2.0"),
            includePreviewPartMaskImage: true,
            includePreviewPartMaskMetadata: true,
            includePronePartMaskImage: true,
            includePronePartMaskMetadata: true);

        var result = await _sut.Read(package);

        result.PreviewPartMasks.ShouldNotBeNull();
        result.PreviewPartMasks.Sheet.CellWidth.ShouldBe(128);
        result.PreviewPartMasks.Sheet.Static!.Width.ShouldBe(128);
        result.PreviewPartMasks.Sheet.Animations.ShouldBeEmpty();
        result.PreviewPartMasks.Palette["LeftArm"].ShouldBe(102);
        result.PreviewPartMaskError.ShouldBeNull();
        result.PronePartMasks.ShouldNotBeNull();
        result.PronePartMasks.Sheet.Rects["LeftArm"].Width.ShouldBe(4);
        result.PronePartMasks.Palette.ShouldBeSameAs(result.PreviewPartMasks.Palette);
        result.PronePartMaskError.ShouldBeNull();
    }

    [Fact]
    public async Task Read_WithV2ManifestAndOnlyPreviewPartMaskImage_ReportsError()
    {
        await using var package = CreatePackage(
            Manifest("2.0"), includePreviewPartMaskImage: true);

        var result = await _sut.Read(package);

        result.PreviewPartMasks.ShouldBeNull();
        result.PreviewPartMaskError.ShouldNotBeNull();
        result.PreviewPartMaskError.ShouldContain("unit-preview-parts.json");
        result.PronePartMaskError.ShouldBeNull();
    }

    [Fact]
    public async Task Read_WithV2ManifestAndMalformedPronePartMaskMetadata_ReportsError()
    {
        await using var package = CreatePackage(
            Manifest("2.0"),
            includePronePartMaskImage: true,
            includePronePartMaskMetadata: true,
            pronePartMaskMetadataJson: "{ \"cellWidth\": 128, oops }");

        var result = await _sut.Read(package);

        result.PronePartMasks.ShouldBeNull();
        result.PronePartMaskError.ShouldNotBeNull();
        result.PronePartMaskError.ShouldContain("malformed unit-prone-parts.json");
    }

    [Fact]
    public async Task Read_WithV1Manifest_IgnoresViewPartMasks()
    {
        await using var package = CreatePackage(
            Manifest("1.0"),
            includePreviewPartMaskImage: true,
            includePreviewPartMaskMetadata: true,
            includePronePartMaskImage: true,
            includePronePartMaskMetadata: true);

        var result = await _sut.Read(package);

        result.PreviewPartMasks.ShouldBeNull();
        result.PronePartMasks.ShouldBeNull();
        result.PreviewPartMaskError.ShouldBeNull();
        result.PronePartMaskError.ShouldBeNull();
    }

    [Fact]
    public async Task Read_WithV2ManifestAndAllMaskViews_SharesOnePaletteInstance()
    {
        await using var package = CreatePackage(
            Manifest("2.0"),
            includePartMaskImage: true,
            includePartMaskMetadata: true,
            includePreviewPartMaskImage: true,
            includePreviewPartMaskMetadata: true,
            includePronePartMaskImage: true,
            includePronePartMaskMetadata: true);

        var result = await _sut.Read(package);

        result.PartMasks.ShouldNotBeNull();
        result.PreviewPartMasks.ShouldNotBeNull();
        result.PronePartMasks.ShouldNotBeNull();
        result.PreviewPartMasks.Palette.ShouldBeSameAs(result.PartMasks.Palette);
        result.PronePartMasks.Palette.ShouldBeSameAs(result.PartMasks.Palette);
        result.PartMaskError.ShouldBeNull();
        result.PreviewPartMaskError.ShouldBeNull();
        result.PronePartMaskError.ShouldBeNull();
    }

    [Fact]
    public async Task Read_WithV2ManifestAndMissingMaskPalette_DisablesAllMasksAndKeepsBaseArt()
    {
        await using var package = CreatePackage(
            Manifest("2.0"),
            includeSpriteImage: true,
            includeSpriteMetadata: true,
            includePartMaskImage: true,
            includePartMaskMetadata: true,
            includePreviewPartMaskImage: true,
            includePreviewPartMaskMetadata: true,
            includePronePartMaskImage: true,
            includePronePartMaskMetadata: true,
            includeMaskPalette: false);

        var result = await _sut.Read(package);

        result.Data.Model.ShouldBe("LCT-1V");
        result.Image.ShouldBe(DefaultImage);
        result.Animation.ShouldNotBeNull();
        result.SpriteError.ShouldBeNull();
        result.PartMasks.ShouldBeNull();
        result.PreviewPartMasks.ShouldBeNull();
        result.PronePartMasks.ShouldBeNull();
        result.PartMaskError.ShouldNotBeNull();
        result.PartMaskError.ShouldContain(UnitMaskPalette.EntryName);
        result.PreviewPartMaskError.ShouldContain(UnitMaskPalette.EntryName);
        result.PronePartMaskError.ShouldContain(UnitMaskPalette.EntryName);
    }

    [Theory]
    [InlineData("""{ "palette": { "LeftArm": 1, "RightArm": 2, "LeftLeg": 3 } }""")]
    [InlineData("""{ "palette": { "LeftArm": 1, "RightArm": 2, "LeftLeg": 3, "RightLeg": 3 } }""")]
    [InlineData("""{ "palette": { "LeftArm": 0, "RightArm": 2, "LeftLeg": 3, "RightLeg": 4 } }""")]
    [InlineData("""{ "palette": { "LeftArm": 256, "RightArm": 2, "LeftLeg": 3, "RightLeg": 4 } }""")]
    [InlineData("""{ "palette": { "LeftArm": 1, "leftarm": 2, "RightArm": 3, "LeftLeg": 4, "RightLeg": 5 } }""")]
    [InlineData("""{ "palette": { "LeftArm": "1", "RightArm": 2, "LeftLeg": 3, "RightLeg": 4 } }""")]
    [InlineData("""{ "notPalette": { "LeftArm": 1, "RightArm": 2, "LeftLeg": 3, "RightLeg": 4 } }""")]
    [InlineData("""{ "palette": null }""")]
    [InlineData("""{ "palette": { "LeftArm": 1, "RightArm": 2, "LeftLeg": 3, "RightLeg": 4 }, "palette": { "LeftArm": 1, "RightArm": 2, "LeftLeg": 3, "RightLeg": 4 } }""")]
    [InlineData("null")]
    public async Task Read_WithV2ManifestAndInvalidMaskPalette_DisablesAllMasks(string paletteJson)
    {
        await using var package = CreatePackage(
            Manifest("2.0"),
            includePartMaskImage: true,
            includePartMaskMetadata: true,
            includePronePartMaskImage: true,
            includePronePartMaskMetadata: true,
            maskPaletteJson: paletteJson);

        var result = await _sut.Read(package);

        result.PartMasks.ShouldBeNull();
        result.PronePartMasks.ShouldBeNull();
        result.PartMaskError.ShouldNotBeNull();
        result.PartMaskError.ShouldContain(UnitMaskPalette.EntryName);
        result.PronePartMaskError.ShouldContain(UnitMaskPalette.EntryName);
        result.Image.ShouldBe(DefaultImage);
    }

    [Fact]
    public async Task Read_WithV2ManifestAndDuplicateMaskPaletteEntries_DisablesAllMasks()
    {
        await using var package = CreatePackage(
            Manifest("2.0"),
            includePartMaskImage: true,
            includePartMaskMetadata: true,
            duplicateMaskPalette: true);

        var result = await _sut.Read(package);

        result.PartMasks.ShouldBeNull();
        result.PartMaskError.ShouldNotBeNull();
        result.PartMaskError.ShouldContain("duplicate");
        result.PartMaskError.ShouldContain(UnitMaskPalette.EntryName);
    }

    [Fact]
    public async Task Read_WithV2ManifestAndOrphanMaskPalette_IgnoresIt()
    {
        await using var package = CreatePackage(
            Manifest("2.0"), includeMaskPaletteWithoutMasks: true);

        var result = await _sut.Read(package);

        result.PartMasks.ShouldBeNull();
        result.PartMaskError.ShouldBeNull();
        result.PreviewPartMasks.ShouldBeNull();
        result.PreviewPartMaskError.ShouldBeNull();
        result.PronePartMasks.ShouldBeNull();
        result.PronePartMaskError.ShouldBeNull();
        result.Data.Model.ShouldBe("LCT-1V");
    }

    [Fact]
    public async Task Read_WithCorruptManifest_TreatsPackageAsV1()
    {
        await using var package = CreatePackage("{ this is not json", includeSpriteImage: true,
            includeSpriteMetadata: true);

        var result = await _sut.Read(package);

        result.Animation.ShouldBeNull();
        result.SpriteError.ShouldBeNull();
        result.Data.Model.ShouldBe("LCT-1V");
    }

    [Theory]
    [InlineData("""{"unitId":"LCT-1V"}""")]
    [InlineData("""{"version":"","unitId":"LCT-1V"}""")]
    [InlineData("""{"version":"   ","unitId":"LCT-1V"}""")]
    [InlineData("""{"version":"vNext","unitId":"LCT-1V"}""")]
    [InlineData("""{"version":2,"unitId":"LCT-1V"}""")]
    [InlineData("""[1,2,3]""")]
    public async Task Read_WithUnusableManifestVersion_TreatsPackageAsV1(string manifestJson)
    {
        await using var package = CreatePackage(manifestJson, includeSpriteImage: true,
            includeSpriteMetadata: true);

        var result = await _sut.Read(package);

        result.Animation.ShouldBeNull();
        result.SpriteError.ShouldBeNull();
        result.Data.Model.ShouldBe("LCT-1V");
    }

    [Theory]
    [InlineData("0.9")]
    [InlineData("0.0")]
    public async Task Read_WithMajorVersionBelowOne_Throws(string version)
    {
        await using var package = CreatePackage(Manifest(version));

        var exception = await Should.ThrowAsync<InvalidOperationException>(() => _sut.Read(package));

        exception.Message.ShouldContain("Invalid MMUX manifest version");
        exception.Message.ShouldContain(version);
    }

    [Fact]
    public async Task Read_WithUnsupportedMajorVersion_Throws()
    {
        await using var package = CreatePackage(Manifest("3.0"));

        var exception = await Should.ThrowAsync<InvalidOperationException>(() => _sut.Read(package));

        exception.Message.ShouldContain("Unsupported MMUX manifest version");
        exception.Message.ShouldContain("1.x and 2.x");
    }

    [Fact]
    public async Task Read_WithoutUnitJson_Throws()
    {
        await using var package = CreatePackage(Manifest("2.0"), includeUnitJson: false);

        var exception = await Should.ThrowAsync<InvalidOperationException>(() => _sut.Read(package));

        exception.Message.ShouldBe("MMUX package missing unit.json");
    }

    [Fact]
    public async Task Read_WithoutUnitImage_Throws()
    {
        await using var package = CreatePackage(Manifest("2.0"), includeImage: false);

        var exception = await Should.ThrowAsync<InvalidOperationException>(() => _sut.Read(package));

        exception.Message.ShouldBe("MMUX package missing unit.png");
    }

    [Fact]
    public async Task Read_WithUnitJsonWithoutModel_Throws()
    {
        await using var package = CreatePackage(unitJson: UnitJson(model: string.Empty));

        var exception = await Should.ThrowAsync<InvalidOperationException>(() => _sut.Read(package));

        exception.Message.ShouldBe("Failed to deserialize unit.json");
    }

    [Fact]
    public async Task Read_WithPreviewPair_ReturnsPreviewForEveryManifestVersion()
    {
        await using var package = CreatePackage(
            Manifest("1.0"), includePreviewImage: true, includePreviewMetadata: true);

        var result = await _sut.Read(package);

        result.Preview.ShouldNotBeNull();
        result.Preview.Image.ShouldBe(PreviewImage);
        result.Preview.Sheet.ShouldNotBeNull();
        result.Preview.Sheet.Canvas!.Height.ShouldBe(128);
        result.Preview.Sheet.UnitRect!.X.ShouldBe(23);
        result.PreviewError.ShouldBeNull();
    }

    [Fact]
    public async Task Read_WithPreviewImageOnly_KeepsTheImageAndReportsMissingMetadata()
    {
        await using var package = CreatePackage(Manifest("2.0"), includePreviewImage: true);

        var result = await _sut.Read(package);

        result.Preview.ShouldNotBeNull();
        result.Preview.Image.ShouldBe(PreviewImage);
        result.Preview.Sheet.ShouldBeNull();
        result.PreviewError.ShouldNotBeNull();
        result.PreviewError.ShouldContain("unit-preview.json");
        result.Data.Model.ShouldBe("LCT-1V");
    }

    [Fact]
    public async Task Read_WithPreviewMetadataOnly_ReturnsNoPreview()
    {
        await using var package = CreatePackage(Manifest("2.0"), includePreviewMetadata: true);

        var result = await _sut.Read(package);

        result.Preview.ShouldBeNull();
        result.PreviewError.ShouldNotBeNull();
        result.PreviewError.ShouldContain("unit-preview.png");
        result.Data.Model.ShouldBe("LCT-1V");
    }

    [Fact]
    public async Task Read_WithMalformedPreviewMetadata_KeepsTheImageWithAFullCanvasFallback()
    {
        await using var package = CreatePackage(
            Manifest("2.0"),
            includePreviewImage: true,
            includePreviewMetadata: true,
            previewMetadataJson: "{ \"canvas\": { \"width\": 128, oops }");

        var result = await _sut.Read(package);

        result.Preview.ShouldNotBeNull();
        result.Preview.Image.ShouldBe(PreviewImage);
        result.Preview.Sheet.ShouldBeNull();
        result.PreviewError.ShouldNotBeNull();
        result.PreviewError.ShouldContain("malformed unit-preview.json");
    }

    [Theory]
    [InlineData("""{ "canvas": { "width": 0, "height": 128 }, "unitRect": { "x": 0, "y": 0, "width": 1, "height": 1 } }""")]
    [InlineData("""{ "canvas": { "width": 128, "height": 128 }, "unitRect": { "x": 90, "y": 0, "width": 40, "height": 10 } }""")]
    [InlineData("""{ "canvas": { "width": 128, "height": 128 }, "unitRect": { "x": 0, "y": 0, "width": 0, "height": 10 } }""")]
    [InlineData("""{ "unitRect": { "x": 0, "y": 0, "width": 10, "height": 10 } }""")]
    [InlineData("null")]
    public async Task Read_WithInvalidPreviewSheet_KeepsTheImageAndReportsTheFallback(string previewMetadataJson)
    {
        await using var package = CreatePackage(
            Manifest("2.0"),
            includePreviewImage: true,
            includePreviewMetadata: true,
            previewMetadataJson: previewMetadataJson);

        var result = await _sut.Read(package);

        result.Preview.ShouldNotBeNull();
        result.Preview.Sheet.ShouldBeNull();
        result.PreviewError.ShouldNotBeNull();
        result.PreviewError.ShouldContain("invalid unit-preview.json");
    }

    [Fact]
    public async Task Read_WithPreviewImageThatDoesNotMatchTheDeclaredCanvas_KeepsTheImageAndReportsTheFallback()
    {
        await using var package = CreatePackage(
            Manifest("2.0"),
            includePreviewImage: true,
            includePreviewMetadata: true,
            previewImageBytes: DefaultImage);

        var result = await _sut.Read(package);

        result.Preview.ShouldNotBeNull();
        result.Preview.Image.ShouldBe(DefaultImage);
        result.Preview.Sheet.ShouldBeNull();
        result.PreviewError.ShouldNotBeNull();
        result.PreviewError.ShouldContain("declares");
        result.PreviewError.ShouldContain("1x1");
        result.PreviewError.ShouldContain("128x128");
    }

    [Fact]
    public async Task Read_WithNonPngPreviewPayload_ReturnsNoPreview()
    {
        await using var package = CreatePackage(
            Manifest("2.0"),
            includePreviewImage: true,
            includePreviewMetadata: true,
            previewImageBytes: [0x00, 0x01, 0x02, 0x03]);

        var result = await _sut.Read(package);

        result.Preview.ShouldBeNull();
        result.PreviewError.ShouldNotBeNull();
        result.PreviewError.ShouldContain("not a PNG");
        result.Image.ShouldBe(DefaultImage);
    }

    [Fact]
    public async Task Read_WithPreviewPayloadContainingOnlyThePngSignature_ReturnsNoPreview()
    {
        await using var package = CreatePackage(
            Manifest("2.0"),
            includePreviewImage: true,
            includePreviewMetadata: true,
            previewImageBytes: [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]);

        var result = await _sut.Read(package);

        result.Preview.ShouldBeNull();
        result.PreviewError.ShouldNotBeNull();
        result.PreviewError.ShouldContain("not a PNG");
        result.Image.ShouldBe(DefaultImage);
    }

    [Fact]
    public async Task Read_WithPreviewPayloadWithoutImageData_ReturnsNoPreview()
    {
        await using var package = CreatePackage(
            Manifest("2.0"),
            includePreviewImage: true,
            includePreviewMetadata: true,
            previewImageBytes: PngWithoutImageData());

        var result = await _sut.Read(package);

        result.Preview.ShouldBeNull();
        result.PreviewError.ShouldNotBeNull();
        result.PreviewError.ShouldContain("not a PNG");
        result.Image.ShouldBe(DefaultImage);
    }

    [Fact]
    public async Task Read_WithCorruptPreviewPayload_ReturnsNoPreviewAndKeepsTheUnit()
    {
        await using var package = CreatePackage(
            Manifest("2.0"),
            includePreviewImage: true,
            includePreviewMetadata: true,
            storeAtlasesUncompressed: true);
        using var corrupt = CorruptEntryPayload(package, "unit-preview.png");

        var result = await _sut.Read(corrupt);

        result.Preview.ShouldBeNull();
        result.PreviewError.ShouldNotBeNull();
        result.PreviewError.ShouldContain("preview image is unreadable");
        result.Data.Model.ShouldBe("LCT-1V");
    }

    [Fact]
    public async Task Read_WithCorruptPreviewMetadata_KeepsTheImageAndReportsTheFallback()
    {
        // A CRC-damaged preview metadata entry must keep the usable PNG with a full-canvas rect:
        // the sheet metadata is an enhancement, not a prerequisite for showing the preview.
        await using var package = CreatePackage(
            Manifest("2.0"),
            includePreviewImage: true,
            includePreviewMetadata: true,
            storePreviewMetadataUncompressed: true);
        using var corrupt = CorruptEntryPayload(package, "unit-preview.json");

        var result = await _sut.Read(corrupt);

        result.Preview.ShouldNotBeNull();
        result.Preview.Image.ShouldBe(PreviewImage);
        result.Preview.Sheet.ShouldBeNull();
        result.PreviewError.ShouldNotBeNull();
        result.PreviewError.ShouldContain("preview metadata is unreadable");
        result.Data.Model.ShouldBe("LCT-1V");
    }

    [Fact]
    public async Task Read_WhenCancelled_Throws()
    {
        await using var package = CreatePackage();
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();

        await Should.ThrowAsync<OperationCanceledException>(() => _sut.Read(package, cancellation.Token));
    }
}
