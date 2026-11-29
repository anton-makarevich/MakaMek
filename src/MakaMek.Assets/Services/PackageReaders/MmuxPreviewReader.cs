using System.IO.Compression;
using System.Text.Json;
using Sanet.MakaMek.Assets.Models.Units;

namespace Sanet.MakaMek.Assets.Services.PackageReaders;

/// <summary>
/// Reads the optional <c>unit-preview.png</c> / <c>unit-preview.json</c> pair from an MMUX archive.
/// Kept separate from <see cref="MmuxUnitPackageReader"/> so the preview's fallbacks stay in one place.
/// </summary>
/// <remarks>
/// A missing PNG means "no preview" and the UI falls back to <c>unit.png</c>; broken metadata keeps a
/// usable PNG with a full-canvas rect. Neither case fails the unit.
/// </remarks>
internal static class MmuxPreviewReader
{
    private const string PreviewImageEntryName = "unit-preview.png";
    private const string PreviewMetadataEntryName = "unit-preview.json";

    /// <summary>The eight-byte PNG signature; a truncated or foreign payload is not a preview.</summary>
    private static ReadOnlySpan<byte> PngSignature => [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

    public static async Task<(UnitPreviewData? Preview, string? Error)> ReadAsync(
        ZipArchive archive,
        JsonSerializerOptions jsonOptions,
        CancellationToken cancellationToken)
    {
        var imageEntry = archive.GetEntry(PreviewImageEntryName);
        var metadataEntry = archive.GetEntry(PreviewMetadataEntryName);

        if (imageEntry is null && metadataEntry is null)
        {
            return (null, null);
        }

        if (imageEntry is null)
        {
            return (null,
                $"MMUX package is missing {PreviewImageEntryName}; using the static unit image.");
        }

        byte[] image;
        try
        {
            image = await ReadEntryBytes(imageEntry, cancellationToken);
        }
        catch (InvalidDataException ex)
        {
            return (null, $"MMUX package preview image is unreadable ({ex.Message}); " +
                          "using the static unit image.");
        }

        if (!HasPngSignature(image))
        {
            return (null, "MMUX package preview image is not a PNG; using the static unit image.");
        }

        if (metadataEntry is null)
        {
            return (new UnitPreviewData(image),
                $"MMUX package is missing {PreviewMetadataEntryName}; using the full preview canvas " +
                "as the unit rect.");
        }

        try
        {
            UnitPreviewSheet? sheet;
            await using (var metadataStream = await metadataEntry.OpenAsync(cancellationToken))
            {
                sheet = await JsonSerializer.DeserializeAsync<UnitPreviewSheet>(metadataStream, jsonOptions,
                    cancellationToken);
            }

            if (sheet is null || !sheet.IsValid)
            {
                return (new UnitPreviewData(image),
                    "MMUX package has invalid unit-preview.json; using the full preview canvas as the " +
                    "unit rect.");
            }

            return (new UnitPreviewData(image, sheet), null);
        }
        catch (JsonException ex)
        {
            return (new UnitPreviewData(image),
                $"MMUX package has malformed unit-preview.json ({ex.Message}); using the full preview " +
                "canvas as the unit rect.");
        }
        catch (InvalidDataException ex)
        {
            return (new UnitPreviewData(image),
                $"MMUX package preview metadata is unreadable ({ex.Message}); using the full preview " +
                "canvas as the unit rect.");
        }
    }

    private static bool HasPngSignature(byte[] bytes)
    {
        return bytes.Length >= PngSignature.Length
               && bytes.AsSpan(0, PngSignature.Length).SequenceEqual(PngSignature);
    }

    private static async Task<byte[]> ReadEntryBytes(ZipArchiveEntry entry, CancellationToken cancellationToken)
    {
        await using var stream = await entry.OpenAsync(cancellationToken);
        using var memoryStream = new MemoryStream();
        await stream.CopyToAsync(memoryStream, cancellationToken);
        return memoryStream.ToArray();
    }
}
