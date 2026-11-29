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

    /// <summary>A chunk's length and type fields, which precede its data and CRC.</summary>
    private const int ChunkHeaderLength = 8;

    /// <summary>A chunk's trailing CRC field.</summary>
    private const int ChunkCrcLength = 4;

    /// <summary>The IHDR chunk always carries exactly width, height, bit depth, colour type and three flags.</summary>
    private const int IhdrDataLength = 13;

    /// <summary>The eight-byte PNG signature.</summary>
    private static ReadOnlySpan<byte> PngSignature => [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

    /// <summary>Chunk type the PNG spec requires to come first, after its four-byte length.</summary>
    private static ReadOnlySpan<byte> IhdrChunkType => "IHDR"u8;

    /// <summary>Chunk type carrying the compressed image data; a PNG without one has no pixels.</summary>
    private static ReadOnlySpan<byte> IdatChunkType => "IDAT"u8;

    /// <summary>Chunk type of the empty chunk that terminates the datastream.</summary>
    private static ReadOnlySpan<byte> IendChunkType => "IEND"u8;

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

        if (!TryReadPngInfo(image, out var width, out var height))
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
    /// Reads the canvas size from a complete PNG datastream: the signature, an IHDR chunk first, at
    /// least one non-empty IDAT chunk and an empty IEND chunk at the very end. A truncated or image-less
    /// payload is not a preview.
    /// </summary>
    private static bool TryReadPngInfo(byte[] bytes, out int width, out int height)
    {
        width = 0;
        height = 0;

        if (!bytes.AsSpan(0, Math.Min(bytes.Length, PngSignature.Length)).SequenceEqual(PngSignature))
        {
            return false;
        }

        var hasImageData = false;
        var isFirstChunk = true;
        var position = PngSignature.Length;

        while (TryReadChunk(bytes, position, out var chunkType, out var chunkLength, out var nextPosition))
        {
            if (isFirstChunk && !TryReadCanvasSize(bytes, position, chunkType, chunkLength, out width, out height))
            {
                return false;
            }

            if (!isFirstChunk && chunkType.SequenceEqual(IdatChunkType))
            {
                hasImageData |= chunkLength > 0;
            }

            if (chunkType.SequenceEqual(IendChunkType))
            {
                // IEND must be empty and the last chunk of the stream; without IDAT there are no pixels.
                return chunkLength == 0 && nextPosition == bytes.Length && hasImageData;
            }

            isFirstChunk = false;
            position = nextPosition;
        }

        return false;
    }

    /// <summary>
    /// Reads the chunk that starts at <paramref name="position"/>: its type, data length and the position
    /// right after its CRC. Returns false when the remaining bytes cannot hold a complete chunk.
    /// </summary>
    private static bool TryReadChunk(
        byte[] bytes,
        int position,
        out ReadOnlySpan<byte> chunkType,
        out long chunkLength,
        out int nextPosition)
    {
        chunkType = default;
        chunkLength = 0;
        nextPosition = 0;

        if (position + ChunkHeaderLength > bytes.Length)
        {
            return false;
        }

        chunkLength = BinaryPrimitives.ReadUInt32BigEndian(bytes.AsSpan(position));
        var chunkEnd = position + ChunkHeaderLength + chunkLength + ChunkCrcLength;
        if (chunkEnd > bytes.Length)
        {
            return false;
        }

        chunkType = bytes.AsSpan(position + 4, 4);
        nextPosition = (int)chunkEnd;
        return true;
    }

    /// <summary>
    /// Reads width and height from a first IHDR chunk; returns false for any other size or a zero extent.
    /// </summary>
    private static bool TryReadCanvasSize(
        byte[] bytes,
        int chunkPosition,
        ReadOnlySpan<byte> chunkType,
        long chunkLength,
        out int width,
        out int height)
    {
        width = 0;
        height = 0;

        if (chunkLength != IhdrDataLength || !chunkType.SequenceEqual(IhdrChunkType))
        {
            return false;
        }

        var dataStart = chunkPosition + ChunkHeaderLength;
        width = BinaryPrimitives.ReadInt32BigEndian(bytes.AsSpan(dataStart));
        height = BinaryPrimitives.ReadInt32BigEndian(bytes.AsSpan(dataStart + 4));
        return width > 0 && height > 0;
    }

    private static async Task<byte[]> ReadEntryBytes(ZipArchiveEntry entry, CancellationToken cancellationToken)
    {
        await using var stream = await entry.OpenAsync(cancellationToken);
        using var memoryStream = new MemoryStream();
        await stream.CopyToAsync(memoryStream, cancellationToken);
        return memoryStream.ToArray();
    }
}
