using System.Buffers.Binary;
using System.IO.Compression;
using System.Text.Json;
using Sanet.MakaMek.Assets.Models.Units;

namespace Sanet.MakaMek.Assets.Services.PackageReaders;

/// <summary>
/// Reads the optional <c>unit-preview.png</c> / <c>unit-preview.json</c> pair from an MMUX archive.
/// Kept separate from <see cref="MmuxUnitPackageReader"/> so the preview's fallbacks stay in one place.
/// </summary>
/// <remarks>
/// A missing PNG means "no preview" and the UI falls back to <c>unit.png</c>; broken or mismatched
/// metadata keeps a usable PNG with a full-canvas rect. Neither case fails the unit.
/// </remarks>
internal static class MmuxPreviewReader
{
    private const string PreviewImageEntryName = "unit-preview.png";
    private const string PreviewMetadataEntryName = "unit-preview.json";

    /// <summary>Offset of the IHDR width/height pair: signature(8) + chunk length(4) + chunk type(4).</summary>
    private const int IhdrSizeOffset = 16;

    /// <summary>The eight-byte PNG signature.</summary>
    private static ReadOnlySpan<byte> PngSignature => [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

    /// <summary>Chunk type the PNG spec requires to come first, after its four-byte length.</summary>
    private static ReadOnlySpan<byte> IhdrChunkType => "IHDR"u8;

    /// <summary>Chunk type of the empty chunk that terminates the datastream.</summary>
    private static ReadOnlySpan<byte> IendChunkType => "IEND"u8;

    /// <summary>A chunk length of zero, as used by the IEND chunk.</summary>
    private static ReadOnlySpan<byte> EmptyChunkLength => [0x00, 0x00, 0x00, 0x00];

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

        if (!IsCompletePng(image))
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

            var (width, height) = ReadPngSize(image);
            if (sheet.Canvas!.Width != width || sheet.Canvas.Height != height)
            {
                return (new UnitPreviewData(image),
                    $"MMUX package preview image is {width}x{height} but unit-preview.json declares " +
                    $"{sheet.Canvas.Width}x{sheet.Canvas.Height}; using the full preview canvas as the " +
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

    /// <summary>
    /// True when the payload is a complete PNG datastream, not just its signature: signature first, an
    /// IHDR chunk next and an IEND chunk last. A truncated payload is not a preview.
    /// </summary>
    private static bool IsCompletePng(byte[] bytes)
    {
        const int minimumLength = 8 /* signature */ + 25 /* IHDR chunk */ + 12 /* IEND chunk */;
        if (bytes.Length < minimumLength)
        {
            return false;
        }

        return bytes.AsSpan(0, PngSignature.Length).SequenceEqual(PngSignature)
               && bytes.AsSpan(PngSignature.Length + 4, IhdrChunkType.Length).SequenceEqual(IhdrChunkType)
               && bytes.AsSpan(bytes.Length - 12, EmptyChunkLength.Length).SequenceEqual(EmptyChunkLength)
               && bytes.AsSpan(bytes.Length - 8, IendChunkType.Length).SequenceEqual(IendChunkType);
    }

    /// <summary>
    /// Canvas size declared by the IHDR chunk, which <see cref="IsCompletePng"/> guarantees comes first.
    /// </summary>
    private static (int Width, int Height) ReadPngSize(byte[] bytes) =>
        (BinaryPrimitives.ReadInt32BigEndian(bytes.AsSpan(IhdrSizeOffset)),
         BinaryPrimitives.ReadInt32BigEndian(bytes.AsSpan(IhdrSizeOffset + 4)));

    private static async Task<byte[]> ReadEntryBytes(ZipArchiveEntry entry, CancellationToken cancellationToken)
    {
        await using var stream = await entry.OpenAsync(cancellationToken);
        using var memoryStream = new MemoryStream();
        await stream.CopyToAsync(memoryStream, cancellationToken);
        return memoryStream.ToArray();
    }
}
