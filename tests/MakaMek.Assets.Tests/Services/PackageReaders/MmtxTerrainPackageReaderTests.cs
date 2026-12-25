using System.IO.Compression;
using Sanet.MakaMek.Assets.Models.Terrains;
using Sanet.MakaMek.Assets.Services.PackageReaders;
using Sanet.MakaMek.Map.Factories;
using Shouldly;

namespace Sanet.MakaMek.Assets.Tests.Services.PackageReaders;

public class MmtxTerrainPackageReaderTests
{
    private readonly MmtxTerrainPackageReader _sut = new();

    [Fact]
    public async Task Read_WhenManifestIsNullLiteral_ThrowsInvalidOperationException()
    {
        using var stream = CreatePackage("null");

        var exception = await Should.ThrowAsync<InvalidOperationException>(
            () => _sut.Read(stream));
        exception.Message.ShouldBe("Failed to deserialize manifest.json");
    }

    [Fact]
    public async Task Read_WhenEdgeVariantSuffixIsNotPositiveInteger_SkipsInvalidEdgesAndKeepsValidOnes()
    {
        using var stream = CreatePackage(
            ManifestJson("test.biome"),
            ("base.png", PngHeader()),
            ("edges/top-0-abc.png", PngHeader()),
            ("edges/top-0-0.png", PngHeader()),
            ("edges/top-0.png", PngHeader()));

        var package = await _sut.Read(stream);

        package.Assets.Count(a => a.AssetType == TerrainAssetType.EdgeTop).ShouldBe(1);
        package.Assets.ShouldContain(a =>
            a.AssetType == TerrainAssetType.EdgeTop &&
            a.AssetName == "0" &&
            a.Variant == 0);
    }

    [Fact]
    public async Task Read_WhenDeclaredTerrainArtworkIsMissing_ThrowsInvalidOperationException()
    {
        using var stream = CreatePackage(
            ManifestJson("test.biome", "[\"clear\", \"water\"]"),
            ("base.png", PngHeader()));

        var exception = await Should.ThrowAsync<InvalidOperationException>(
            () => _sut.Read(stream));
        exception.Message.ShouldContain("missing canonical water masks");
    }

    [Fact]
    public async Task Read_WhenDeclaredTerrainSupportOmitsClear_ThrowsInvalidOperationException()
    {
        using var stream = CreatePackage(
            ManifestJson("test.biome", "[\"rough\"]"),
            ("base.png", PngHeader()));

        var exception = await Should.ThrowAsync<InvalidOperationException>(
            () => _sut.Read(stream));
        exception.Message.ShouldContain("clear");
    }

    [Fact]
    public async Task Read_WhenDeclaredTerrainArtworkHasOnlyNonBaseRootPng_ThrowsInvalidOperationException()
    {
        using var stream = CreatePackage(
            ManifestJson("test.biome", "[\"clear\"]"),
            ("thumbnail.png", PngHeader()));

        var exception = await Should.ThrowAsync<InvalidOperationException>(
            () => _sut.Read(stream));
        exception.Message.ShouldContain("no base art");
    }

    [Fact]
    public async Task Read_WhenReservedBiomeDeclaresRestrictedSupport_ThrowsInvalidOperationException()
    {
        using var stream = CreatePackage(
            ManifestJson(BattleMapFactory.DefaultBiome, "[\"clear\"]"),
            ("base.png", PngHeader()));

        var exception = await Should.ThrowAsync<InvalidOperationException>(
            () => _sut.Read(stream));
        exception.Message.ShouldContain("Reserved biome");
    }

    private static string ManifestJson(string id, string? supportedTerrains = null) =>
        supportedTerrains is null
            ? $$"""
               {
                 "id": "{{id}}",
                 "name": "Test Biome",
                 "version": "1.0.0"
               }
               """
            : $$"""
               {
                 "id": "{{id}}",
                 "name": "Test Biome",
                 "version": "1.0.0",
                 "supportedTerrains": {{supportedTerrains}}
               }
               """;

    private static MemoryStream CreatePackage(string manifestJson, params (string Path, byte[] Content)[] entries)
    {
        var stream = new MemoryStream();
        using (var archive = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            using (var manifestStream = archive.CreateEntry("manifest.json").Open())
            using (var writer = new StreamWriter(manifestStream))
            {
                writer.Write(manifestJson);
            }

            foreach (var (path, content) in entries)
            {
                using var entryStream = archive.CreateEntry(path).Open();
                entryStream.Write(content, 0, content.Length);
            }
        }

        stream.Position = 0;
        return stream;
    }

    private static byte[] PngHeader() => [0x89, 0x50, 0x4E, 0x47];
}
