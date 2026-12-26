using System.IO.Compression;
using System.Text.Json;
using Sanet.MakaMek.Assets.Models.Units;
using Sanet.MakaMek.Core.Data.Serialization.Converters;
using Sanet.MakaMek.Core.Data.Units;
using Sanet.MakaMek.Core.Data.Units.Components;
using Sanet.MakaMek.Core.Models.Units;
using Sanet.MakaMek.Map.Models;

namespace Sanet.MakaMek.Assets.Services.PackageReaders;

/// <summary>
/// Format-specific reader for MMUX unit packages (<c>unit.json</c> + <c>unit.png</c>, plus the optional
/// <c>unit-sprites.png</c> / <c>unit-sprites.json</c> and <c>unit-parts.png</c> / <c>unit-parts.json</c>
/// pairs in manifest version 2, and the optional <c>unit-preview.png</c> / <c>unit-preview.json</c> pair
/// in any supported version).
/// </summary>
/// <remarks>
/// v2 is additive: the static entries stay authoritative and older readers can ignore the manifest and
/// keep loading the unit. A missing manifest or a <c>1.x</c> version is read exactly as before. The
/// optional pairs are independent: any, all or none may be present, and a broken pair only disables its
/// own feature. The preview pair is optional in both <c>1.x</c> and <c>2.x</c> packages, so shipping a
/// preview never forces a manifest bump.
/// </remarks>
public class MmuxUnitPackageReader
{
    private const string ManifestEntryName = "manifest.json";
    private const string UnitJsonEntryName = "unit.json";
    private const string UnitImageEntryName = "unit.png";
    private const string ProneImageEntryName = "unit-prone.png";
    private const string SpriteSheetImageEntryName = "unit-sprites.png";
    private const string SpriteSheetMetadataEntryName = "unit-sprites.json";
    private const string PartMaskImageEntryName = "unit-parts.png";
    private const string PartMaskMetadataEntryName = "unit-parts.json";
    private const string PreviewPartMaskImageEntryName = "unit-preview-parts.png";
    private const string PreviewPartMaskMetadataEntryName = "unit-preview-parts.json";
    private const string PronePartMaskImageEntryName = "unit-prone-parts.png";
    private const string PronePartMaskMetadataEntryName = "unit-prone-parts.json";

    /// <summary>Highest manifest major version this reader understands.</summary>
    private const int SupportedMajorVersion = 2;

    private readonly JsonSerializerOptions _jsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true,
        PropertyNameCaseInsensitive = true,
        Converters =
        {
            new EnumConverter<MakaMekComponent>(),
            new EnumConverter<PartLocation>(),
            new EnumConverter<MovementType>(),
            new EnumConverter<WeightClass>()
        }
    };

    /// <summary>
    /// Reads an MMUX unit package stream.
    /// </summary>
    /// <param name="mmuxStream">Stream containing the MMUX package data.</param>
    /// <param name="cancellationToken">Optional cancellation token propagated to all async I/O.</param>
    /// <returns>The parsed unit package.</returns>
    /// <exception cref="InvalidOperationException">
    /// Thrown when the package is missing required entries, its manifest major version is unsupported, or the
    /// unit data is invalid.
    /// </exception>
    public async Task<UnitPackage> Read(Stream mmuxStream, CancellationToken cancellationToken = default)
    {
        await using var archive = new ZipArchive(mmuxStream, ZipArchiveMode.Read);

        var majorVersion = await ReadManifestMajorVersion(archive, cancellationToken);

        var unitJsonEntry = archive.GetEntry(UnitJsonEntryName)
                            ?? throw new InvalidOperationException("MMUX package missing unit.json");

        UnitData unitData;
        await using (var unitJsonStream = await unitJsonEntry.OpenAsync(cancellationToken))
        using (var reader = new StreamReader(unitJsonStream))
        {
            var jsonContent = await reader.ReadToEndAsync(cancellationToken);
            unitData = JsonSerializer.Deserialize<UnitData>(jsonContent, _jsonOptions);
            if (string.IsNullOrEmpty(unitData.Model))
            {
                throw new InvalidOperationException("Failed to deserialize unit.json");
            }
        }

        var unitImageEntry = archive.GetEntry(UnitImageEntryName)
                             ?? throw new InvalidOperationException("MMUX package missing unit.png");
        var imageBytes = await ReadEntryBytes(unitImageEntry, cancellationToken);

        // The prone token is an optional still image like unit.png, not a sprite-atlas row, so it is read
        // for every manifest version. A missing entry is the fallback to unit.png + the downed marker.
        var proneImageEntry = archive.GetEntry(ProneImageEntryName);
        var proneImageBytes = await ReadOptionalEntryBytes(proneImageEntry, cancellationToken);

        // The preview pair is optional in every supported manifest version, so it is read before the
        // v1/v2 split: a v1 package that carries only a preview still shows it in the UI.
        var (preview, previewError) =
            await MmuxPreviewReader.ReadAsync(archive, _jsonOptions, cancellationToken);

        if (majorVersion < 2)
        {
            return new UnitPackage(unitData, imageBytes, proneImageBytes,
                Preview: preview, PreviewError: previewError);
        }

        var (animation, spriteError) = await ReadSprites(archive, cancellationToken);
        var (partMasks, partMaskError) = await ReadPartMasks(
            archive, PartMaskImageEntryName, PartMaskMetadataEntryName, "unit image", cancellationToken);
        var (previewPartMasks, previewPartMaskError) = await ReadPartMasks(
            archive, PreviewPartMaskImageEntryName, PreviewPartMaskMetadataEntryName, "preview image", cancellationToken);
        var (pronePartMasks, pronePartMaskError) = await ReadPartMasks(
            archive, PronePartMaskImageEntryName, PronePartMaskMetadataEntryName, "prone image", cancellationToken);
        return new UnitPackage(unitData, imageBytes, proneImageBytes,
            Animation: animation, SpriteError: spriteError,
            PartMasks: partMasks, PartMaskError: partMaskError,
            Preview: preview, PreviewError: previewError,
            PreviewPartMasks: previewPartMasks, PreviewPartMaskError: previewPartMaskError,
            PronePartMasks: pronePartMasks, PronePartMaskError: pronePartMaskError);
    }

    /// <summary>
    /// Reads the manifest and returns the major version it declares. A missing or unparsable manifest is
    /// treated as v1 so packages written before the manifest existed keep loading.
    /// </summary>
    private static async Task<int> ReadManifestMajorVersion(
        ZipArchive archive,
        CancellationToken cancellationToken)
    {
        var entry = archive.GetEntry(ManifestEntryName);
        if (entry is null) return 1;

        string json;
        await using (var stream = await entry.OpenAsync(cancellationToken))
        using (var reader = new StreamReader(stream))
        {
            json = await reader.ReadToEndAsync(cancellationToken);
        }

        string? version;
        try
        {
            using var document = JsonDocument.Parse(json);
            version = document.RootElement is { ValueKind: JsonValueKind.Object } root
                      && root.TryGetProperty("version", out var versionElement)
                      && versionElement.ValueKind == JsonValueKind.String
                ? versionElement.GetString()
                : null;
        }
        catch (JsonException)
        {
            // A corrupt manifest must not make the unit unloadable; the v1 entries are self-sufficient.
            return 1;
        }

        if (string.IsNullOrWhiteSpace(version)) return 1;

        var majorText = version.Split('.', 2)[0];
        if (!int.TryParse(majorText, out var major)) return 1;

        if (major < 1)
        {
            throw new InvalidOperationException($"Invalid MMUX manifest version '{version}'.");
        }

        if (major > SupportedMajorVersion)
        {
            throw new InvalidOperationException(
                $"Unsupported MMUX manifest version '{version}'. " +
                $"This reader supports versions 1.x and 2.x.");
        }

        return major;
    }

    /// <summary>
    /// Reads the optional v2 sprite atlas. A broken or incomplete payload never fails the unit: it is
    /// reported through <see cref="UnitPackage.SpriteError"/> and the static image is used instead.
    /// </summary>
    private async Task<(UnitAnimationData? Animation, string? Error)> ReadSprites(
        ZipArchive archive,
        CancellationToken cancellationToken)
    {
        var imageEntry = archive.GetEntry(SpriteSheetImageEntryName);
        var metadataEntry = archive.GetEntry(SpriteSheetMetadataEntryName);

        if (imageEntry is null && metadataEntry is null)
        {
            return (null, null);
        }

        if (imageEntry is null || metadataEntry is null)
        {
            var missing = imageEntry is null ? SpriteSheetImageEntryName : SpriteSheetMetadataEntryName;
            return (null, $"MMUX v2 package is missing {missing}; using the static unit image.");
        }

        try
        {
            var atlas = await ReadEntryBytes(imageEntry, cancellationToken);

            UnitSpriteSheet? sheet;
            await using (var metadataStream = await metadataEntry.OpenAsync(cancellationToken))
            {
                sheet = await JsonSerializer.DeserializeAsync<UnitSpriteSheet>(metadataStream, _jsonOptions,
                    cancellationToken);
            }

            if (sheet is null || !sheet.IsValid)
            {
                return (null, "MMUX v2 package has invalid unit-sprites.json; using the static unit image.");
            }

            return (new UnitAnimationData(atlas, sheet), null);
        }
        catch (JsonException ex)
        {
            return (null, $"MMUX v2 package has malformed unit-sprites.json ({ex.Message}); using the static unit image.");
        }
        catch (InvalidDataException ex)
        {
            return (null, $"MMUX v2 package sprite atlas is unreadable ({ex.Message}); using the static unit image.");
        }
    }

    /// <summary>
    /// Reads an optional v2 destroyed-part mask atlas. It is independent from the sprite pair: a
    /// static-only package can ship masks, and a broken mask pair never fails the unit — it is reported
    /// through the matching error property and today's art is used instead.
    /// </summary>
    private async Task<(UnitPartMaskData? Masks, string? Error)> ReadPartMasks(
        ZipArchive archive,
        string imageEntryName,
        string metadataEntryName,
        string fallbackArt,
        CancellationToken cancellationToken)
    {
        var imageEntry = archive.GetEntry(imageEntryName);
        var metadataEntry = archive.GetEntry(metadataEntryName);

        if (imageEntry is null && metadataEntry is null)
        {
            return (null, null);
        }

        if (imageEntry is null || metadataEntry is null)
        {
            var missing = imageEntry is null ? imageEntryName : metadataEntryName;
            return (null, $"MMUX v2 package is missing {missing}; using the unmasked {fallbackArt}.");
        }

        try
        {
            var atlas = await ReadEntryBytes(imageEntry, cancellationToken);

            UnitPartMaskSheet? sheet;
            await using (var metadataStream = await metadataEntry.OpenAsync(cancellationToken))
            {
                sheet = await JsonSerializer.DeserializeAsync<UnitPartMaskSheet>(metadataStream, _jsonOptions,
                    cancellationToken);
            }

            if (sheet is null || !sheet.IsValid)
            {
                return (null, $"MMUX v2 package has invalid {metadataEntryName}; using the unmasked {fallbackArt}.");
            }

            return (new UnitPartMaskData(atlas, sheet), null);
        }
        catch (JsonException ex)
        {
            return (null, $"MMUX v2 package has malformed {metadataEntryName} ({ex.Message}); using the unmasked {fallbackArt}.");
        }
        catch (InvalidDataException ex)
        {
            return (null, $"MMUX v2 package {metadataEntryName} part mask atlas is unreadable ({ex.Message}); using the unmasked {fallbackArt}.");
        }
    }

    private static async Task<byte[]> ReadEntryBytes(ZipArchiveEntry entry, CancellationToken cancellationToken)
    {
        await using var stream = await entry.OpenAsync(cancellationToken);
        using var memoryStream = new MemoryStream();
        await stream.CopyToAsync(memoryStream, cancellationToken);
        return memoryStream.ToArray();
    }

    /// <summary>
    /// Reads an optional entry, treating an unreadable payload as absent>
    /// raises <see cref="InvalidDataException"/> for corrupt compressed data, and an optional entry must never
    /// make an otherwise valid package unloadable. Cancellation is propagated unchanged.
    /// </summary>
    private static async Task<byte[]?> ReadOptionalEntryBytes(
        ZipArchiveEntry? entry,
        CancellationToken cancellationToken)
    {
        if (entry is null) return null;

        try
        {
            return await ReadEntryBytes(entry, cancellationToken);
        }
        catch (InvalidDataException)
        {
            return null;
        }
    }
}
