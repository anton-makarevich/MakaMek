using System.IO.Compression;
using System.Text.Json;
using Sanet.MakaMek.Assets.Models.Units;

namespace Sanet.MakaMek.Assets.Services.PackageReaders;

/// <summary>
/// Reads the v2 destroyed-part mask payloads (top-down, preview and prone) and their single shared
/// package palette. Kept separate from <see cref="MmuxUnitPackageReader"/> so mask validation and
/// fallbacks stay together.
/// </summary>
internal static class MmuxPartMaskReader
{
    private const string PartMaskImageEntryName = "unit-parts.png";
    private const string PartMaskMetadataEntryName = "unit-parts.json";
    private const string PreviewPartMaskImageEntryName = "unit-preview-parts.png";
    private const string PreviewPartMaskMetadataEntryName = "unit-preview-parts.json";
    private const string PronePartMaskImageEntryName = "unit-prone-parts.png";
    private const string PronePartMaskMetadataEntryName = "unit-prone-parts.json";

    public static async Task<Result> ReadAsync(
        ZipArchive archive,
        JsonSerializerOptions jsonOptions,
        CancellationToken cancellationToken)
    {
        var (maskPalette, maskPaletteError) = await ReadMaskPalette(archive, cancellationToken);
        var (partMasks, partMaskError) = await ReadPartMasks(
            archive, PartMaskImageEntryName, PartMaskMetadataEntryName, "unit image",
            maskPalette, maskPaletteError, jsonOptions, cancellationToken);
        var (previewPartMasks, previewPartMaskError) = await ReadPartMasks(
            archive, PreviewPartMaskImageEntryName, PreviewPartMaskMetadataEntryName, "preview image",
            maskPalette, maskPaletteError, jsonOptions, cancellationToken);
        var (pronePartMasks, pronePartMaskError) = await ReadPartMasks(
            archive, PronePartMaskImageEntryName, PronePartMaskMetadataEntryName, "prone image",
            maskPalette, maskPaletteError, jsonOptions, cancellationToken);
        return new Result(
            partMasks, partMaskError,
            previewPartMasks, previewPartMaskError,
            pronePartMasks, pronePartMaskError);
    }

    private static async Task<(UnitMaskPalette? Palette, string? Error)> ReadMaskPalette(
        ZipArchive archive,
        CancellationToken cancellationToken)
    {
        if (!HasAnyMaskEntry(archive))
        {
            return (null, null);
        }

        var entries = archive.Entries
            .Where(entry => string.Equals(entry.FullName, UnitMaskPalette.EntryName,
                StringComparison.OrdinalIgnoreCase))
            .ToList();

        if (entries.Count == 0)
        {
            return (null, $"MMUX v2 package is missing {UnitMaskPalette.EntryName}");
        }

        if (entries.Count > 1)
        {
            return (null,
                $"MMUX v2 package contains duplicate {UnitMaskPalette.EntryName} entries; expected exactly one");
        }

        string json;
        try
        {
            await using var stream = await entries[0].OpenAsync(cancellationToken);
            using var reader = new StreamReader(stream);
            json = await reader.ReadToEndAsync(cancellationToken);
        }
        catch (InvalidDataException ex)
        {
            return (null,
                $"MMUX v2 package {UnitMaskPalette.EntryName} is unreadable ({ex.Message})");
        }

        if (!UnitMaskPalette.TryParse(json, out var palette, out var error))
        {
            return (null, $"MMUX v2 package has invalid {UnitMaskPalette.EntryName} ({error})");
        }

        return (palette, null);
    }

    private static bool HasAnyMaskEntry(ZipArchive archive) =>
        archive.Entries.Any(entry => IsMaskEntryName(entry.FullName));

    private static bool IsMaskEntryName(string name) =>
        name is PartMaskImageEntryName
            or PartMaskMetadataEntryName
            or PreviewPartMaskImageEntryName
            or PreviewPartMaskMetadataEntryName
            or PronePartMaskImageEntryName
            or PronePartMaskMetadataEntryName;

    private static async Task<(UnitPartMaskData? Masks, string? Error)> ReadPartMasks(
        ZipArchive archive,
        string imageEntryName,
        string metadataEntryName,
        string fallbackArt,
        UnitMaskPalette? palette,
        string? paletteError,
        JsonSerializerOptions jsonOptions,
        CancellationToken cancellationToken)
    {
        var imageEntry = archive.GetEntry(imageEntryName);
        var metadataEntry = archive.GetEntry(metadataEntryName);

        if (imageEntry is null && metadataEntry is null)
        {
            return (null, null);
        }

        var fallback = $"using the unmasked {fallbackArt}.";
        if (palette is null)
        {
            return (null, $"{paletteError}. Using the unmasked {fallbackArt}.");
        }

        if (imageEntry is null || metadataEntry is null)
        {
            var missing = imageEntry is null ? imageEntryName : metadataEntryName;
            return (null, $"MMUX v2 package is missing {missing}; {fallback}");
        }

        try
        {
            var atlas = await ReadEntryBytes(imageEntry, cancellationToken);

            UnitPartMaskSheet? sheet;
            await using (var metadataStream = await metadataEntry.OpenAsync(cancellationToken))
            {
                sheet = await JsonSerializer.DeserializeAsync<UnitPartMaskSheet>(
                    metadataStream, jsonOptions, cancellationToken);
            }

            if (sheet is null || !sheet.IsValid)
            {
                return (null, $"MMUX v2 package has invalid {metadataEntryName}; {fallback}");
            }

            return (new UnitPartMaskData(atlas, sheet, palette.Parts), null);
        }
        catch (JsonException ex)
        {
            return (null,
                $"MMUX v2 package has malformed {metadataEntryName} ({ex.Message}); {fallback}");
        }
        catch (InvalidDataException ex)
        {
            return (null,
                $"MMUX v2 package {metadataEntryName} part mask atlas is unreadable ({ex.Message}); {fallback}");
        }
    }

    private static async Task<byte[]> ReadEntryBytes(ZipArchiveEntry entry, CancellationToken cancellationToken)
    {
        await using var stream = await entry.OpenAsync(cancellationToken);
        using var memoryStream = new MemoryStream();
        await stream.CopyToAsync(memoryStream, cancellationToken);
        return memoryStream.ToArray();
    }

    internal sealed record Result(
        UnitPartMaskData? PartMasks,
        string? PartMaskError,
        UnitPartMaskData? PreviewPartMasks,
        string? PreviewPartMaskError,
        UnitPartMaskData? PronePartMasks,
        string? PronePartMaskError);
}
