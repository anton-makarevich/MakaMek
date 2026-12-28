using System.IO.Compression;
using System.Text.Json;
using Sanet.MakaMek.Assets.Models.Units;
using Sanet.MakaMek.Assets.Services.PackageReaders;

namespace MakaMek.Tools.MmuxPackager;

/// <summary>
/// Reads a produced <c>.mmux</c> back through <see cref="MmuxUnitPackageReader"/> and reports whether the
/// package loads without a sprite, part-mask or preview error.
/// </summary>
/// <remarks>
/// This is the "reader contract" half of package verification. The Python batch verifier owns the
/// independent structural checks (PNG dimensions, palette ids, positive <c>distancePerCycle</c>, frame
/// counts); this tool answers one question only: does the shipped reader accept the package, and which
/// optional payloads did it actually load.
/// </remarks>
internal static class MmuxVerifier
{
    /// <summary>Runs verification over one package file or every <c>*.mmux</c> in a directory.</summary>
    public static async Task<int> RunAsync(string path, bool requireComplete, bool json)
    {
        var files = ResolveFiles(path);
        if (files.Count == 0)
        {
            await Console.Error.WriteLineAsync($"No .mmux files found at '{path}'.");
            return 3;
        }

        var failures = 0;
        foreach (var file in files)
        {
            var result = await VerifyAsync(file, requireComplete);
            if (json)
            {
                Console.WriteLine(JsonSerializer.Serialize(result, JsonOptions));
            }
            else
            {
                WriteHuman(result);
            }

            if (!result.Ok)
            {
                failures++;
            }
        }

        if (failures > 0)
        {
            await Console.Error.WriteLineAsync($"{failures} of {files.Count} package(s) failed verification.");
            return 1;
        }

        return 0;
    }

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = false
    };

    private static List<string> ResolveFiles(string path)
    {
        if (File.Exists(path))
        {
            return [path];
        }

        if (Directory.Exists(path))
        {
            return Directory.GetFiles(path, "*.mmux", SearchOption.AllDirectories)
                .Order(StringComparer.Ordinal)
                .ToList();
        }

        return [];
    }

    private static async Task<VerificationResult> VerifyAsync(string file, bool requireComplete)
    {
        var problems = new List<string>();
        var warnings = new List<string>();
        var entries = new List<string>();
        var manifestVersion = "none";
        string? unitId = null;
        string? chassis = null;
        int? mass = null;
        long imageBytes = 0;
        var hasProneImage = false;
        var animationLoaded = false;
        var partMasksLoaded = false;
        var previewLoaded = false;
        string? spriteError = null;
        string? partMaskError = null;
        string? previewError = null;
        int? spriteCellWidth = null;
        int? spriteCellHeight = null;
        var spriteClipCount = 0;
        int? maskCellWidth = null;
        int? maskCellHeight = null;
        var maskPartCount = 0;
        int? previewWidth = null;
        int? previewHeight = null;
        int? previewRectWidth = null;
        int? previewRectHeight = null;
        var previewPartMasksLoaded = false;
        var pronePartMasksLoaded = false;
        string? previewPartMaskError = null;
        string? pronePartMaskError = null;
        int? previewPartMaskCellWidth = null;
        int? previewPartMaskCellHeight = null;
        int? pronePartMaskCellWidth = null;
        int? pronePartMaskCellHeight = null;
        var previewPartMaskPartCount = 0;
        var pronePartMaskPartCount = 0;

        try
        {
            await using var stream = File.OpenRead(file);
            using (var archive = new ZipArchive(stream, ZipArchiveMode.Read, leaveOpen: true))
            {
                entries.AddRange(archive.Entries.Select(entry => entry.FullName).Order(StringComparer.Ordinal));
                var paletteEntries = entries
                    .Where(entry => string.Equals(entry, UnitMaskPalette.EntryName,
                        StringComparison.OrdinalIgnoreCase))
                    .ToList();
                if (paletteEntries.Count > 1)
                {
                    problems.Add($"duplicate {UnitMaskPalette.EntryName} entries");
                }

                var hasAnyMaskEntry = entries.Any(IsMaskEntryName);
                if (paletteEntries.Count > 0 && !hasAnyMaskEntry)
                {
                    problems.Add($"orphan {UnitMaskPalette.EntryName} without any part-mask pair");
                }

                manifestVersion = ReadManifestVersion(archive);

                var dataEntry = archive.GetEntry("unit.json");
                if (dataEntry is null)
                {
                    problems.Add("missing unit.json");
                }

                var imageEntry = archive.GetEntry("unit.png");
                if (imageEntry is null)
                {
                    problems.Add("missing unit.png");
                }
                else
                {
                    imageBytes = imageEntry.Length;
                }

                hasProneImage = archive.GetEntry("unit-prone.png") is not null;

                var spritePair = PairState(archive, "unit-sprites.png", "unit-sprites.json");
                var maskPair = PairState(archive, "unit-parts.png", "unit-parts.json");
                var previewPair = PairState(archive, "unit-preview.png", "unit-preview.json");
                var previewPartsPair = PairState(archive, "unit-preview-parts.png", "unit-preview-parts.json");
                var pronePartsPair = PairState(archive, "unit-prone-parts.png", "unit-prone-parts.json");

                if (requireComplete)
                {
                    if (spritePair != Pair.Complete) problems.Add($"sprite pair incomplete ({spritePair})");
                    if (maskPair != Pair.Complete) problems.Add($"part-mask pair incomplete ({maskPair})");
                    if (previewPair != Pair.Complete) problems.Add($"preview pair incomplete ({previewPair})");
                    if (previewPartsPair != Pair.Complete)
                        problems.Add($"preview part-mask pair incomplete ({previewPartsPair})");
                    if (pronePartsPair != Pair.Complete)
                        problems.Add($"prone part-mask pair incomplete ({pronePartsPair})");
                    if (!hasProneImage)
                    {
                        // Optional: only mech tokens ship a prone still, so its absence is not a failure.
                        warnings.Add("unit-prone.png absent (optional; only mech tokens ship one)");
                    }
                }

                stream.Position = 0;
                var package = await new MmuxUnitPackageReader().Read(stream);

                unitId = package.Data.Model;
                chassis = package.Data.Chassis;
                mass = package.Data.Mass;
                imageBytes = package.Image.LongLength;
                animationLoaded = package.Animation is not null;
                spriteError = package.SpriteError;
                partMasksLoaded = package.PartMasks is not null;
                partMaskError = package.PartMaskError;
                previewLoaded = package.Preview is not null;
                previewError = package.PreviewError;
                previewPartMasksLoaded = package.PreviewPartMasks is not null;
                previewPartMaskError = package.PreviewPartMaskError;
                pronePartMasksLoaded = package.PronePartMasks is not null;
                pronePartMaskError = package.PronePartMaskError;

                if (package.Animation is not null)
                {
                    spriteCellWidth = package.Animation.Sheet.CellWidth;
                    spriteCellHeight = package.Animation.Sheet.CellHeight;
                    spriteClipCount = package.Animation.Sheet.Animations.Count;
                }

                if (package.PartMasks is not null)
                {
                    maskCellWidth = package.PartMasks.Sheet.CellWidth;
                    maskCellHeight = package.PartMasks.Sheet.CellHeight;
                    maskPartCount = package.PartMasks.Palette.Count;
                }

                if (package.PreviewPartMasks is not null)
                {
                    previewPartMaskCellWidth = package.PreviewPartMasks.Sheet.CellWidth;
                    previewPartMaskCellHeight = package.PreviewPartMasks.Sheet.CellHeight;
                    previewPartMaskPartCount = package.PreviewPartMasks.Palette.Count;
                }

                if (package.PronePartMasks is not null)
                {
                    pronePartMaskCellWidth = package.PronePartMasks.Sheet.CellWidth;
                    pronePartMaskCellHeight = package.PronePartMasks.Sheet.CellHeight;
                    pronePartMaskPartCount = package.PronePartMasks.Palette.Count;
                }

                if (package.Preview?.Sheet is not null)
                {
                    previewWidth = package.Preview.Sheet.Canvas?.Width;
                    previewHeight = package.Preview.Sheet.Canvas?.Height;
                    previewRectWidth = package.Preview.Sheet.UnitRect?.Width;
                    previewRectHeight = package.Preview.Sheet.UnitRect?.Height;
                }

                if (package.Image.Length == 0) problems.Add("unit.png is empty");
                if (package.SpriteError is not null) problems.Add($"sprite error: {package.SpriteError}");
                if (package.PartMaskError is not null) problems.Add($"part-mask error: {package.PartMaskError}");
                if (package.PreviewError is not null) problems.Add($"preview error: {package.PreviewError}");
                if (package.PreviewPartMaskError is not null)
                    problems.Add($"preview part-mask error: {package.PreviewPartMaskError}");
                if (package.PronePartMaskError is not null)
                    problems.Add($"prone part-mask error: {package.PronePartMaskError}");

                if (requireComplete)
                {
                    if (package.Animation is null) problems.Add("sprites did not load");
                    if (package.PartMasks is null) problems.Add("part masks did not load");
                    if (package.Preview is null) problems.Add("preview did not load");
                    if (package.PreviewPartMasks is null) problems.Add("preview part masks did not load");
                    if (package.PronePartMasks is null) problems.Add("prone part masks did not load");
                }
            }
        }
        catch (Exception ex) when (ex is InvalidOperationException or InvalidDataException or IOException
                                       or UnauthorizedAccessException or JsonException)
        {
            problems.Add($"package unreadable: {ex.Message}");
        }

        if (manifestVersion is not "2.0" && requireComplete)
        {
            problems.Add($"manifest version is '{manifestVersion}', expected 2.0 for a complete package");
        }

        return new VerificationResult(
            Path: Path.GetFullPath(file),
            Ok: problems.Count == 0,
            UnitId: unitId,
            Chassis: chassis,
            Mass: mass,
            ManifestVersion: manifestVersion,
            Bytes: new FileInfo(file).Length,
            Entries: entries,
            ImageBytes: imageBytes,
            HasProneImage: hasProneImage,
            Animation: new PayloadState(animationLoaded, spriteError, spriteCellWidth, spriteCellHeight, spriteClipCount),
            PartMasks: new PayloadState(partMasksLoaded, partMaskError, maskCellWidth, maskCellHeight, maskPartCount),
            Preview: new PreviewState(previewLoaded, previewError, previewWidth, previewHeight, previewRectWidth,
                previewRectHeight),
            PreviewPartMasks: new PayloadState(previewPartMasksLoaded, previewPartMaskError,
                previewPartMaskCellWidth, previewPartMaskCellHeight, previewPartMaskPartCount),
            PronePartMasks: new PayloadState(pronePartMasksLoaded, pronePartMaskError,
                pronePartMaskCellWidth, pronePartMaskCellHeight, pronePartMaskPartCount),
            Problems: problems,
            Warnings: warnings);
    }

    private static string ReadManifestVersion(ZipArchive archive)
    {
        var entry = archive.GetEntry("manifest.json");
        if (entry is null)
        {
            return "none";
        }

        using var stream = entry.Open();
        using var document = JsonDocument.Parse(stream);
        return document.RootElement.TryGetProperty("version", out var version) &&
               version.ValueKind == JsonValueKind.String
            ? version.GetString() ?? "none"
            : "none";
    }

    private static bool IsMaskEntryName(string name) =>
        name is "unit-parts.png"
            or "unit-parts.json"
            or "unit-preview-parts.png"
            or "unit-preview-parts.json"
            or "unit-prone-parts.png"
            or "unit-prone-parts.json";

    private enum Pair
    {
        Absent,
        Complete,
        ImageOnly,
        MetadataOnly
    }

    private static Pair PairState(ZipArchive archive, string imageName, string metadataName)
    {
        var image = archive.GetEntry(imageName) is not null;
        var metadata = archive.GetEntry(metadataName) is not null;
        return (image, metadata) switch
        {
            (false, false) => Pair.Absent,
            (true, true) => Pair.Complete,
            (true, false) => Pair.ImageOnly,
            _ => Pair.MetadataOnly
        };
    }

    private static void WriteHuman(VerificationResult result)
    {
        var status = result.Ok ? "ok" : "FAILED";
        Console.WriteLine($"{status} {Path.GetFileName(result.Path)}  ({result.ManifestVersion}, {result.Bytes} B)");
        Console.WriteLine($"  unit      {result.UnitId} ({result.Chassis}, {result.Mass} t)");
        Console.WriteLine($"  image     {result.ImageBytes} B, prone {(result.HasProneImage ? "yes" : "no")}");
        Console.WriteLine($"  sprites   {Describe(result.Animation)}");
        Console.WriteLine($"  parts     {Describe(result.PartMasks)}");
        Console.WriteLine($"  preview   {DescribePreview(result.Preview)}");
        Console.WriteLine($"  view parts preview {Describe(result.PreviewPartMasks)}; prone {Describe(result.PronePartMasks)}");
        foreach (var problem in result.Problems)
        {
            Console.WriteLine($"  problem   {problem}");
        }
        foreach (var warning in result.Warnings)
        {
            Console.WriteLine($"  warning   {warning}");
        }
    }

    private static string Describe(PayloadState payload) =>
        payload.Loaded
            ? $"loaded {payload.CellWidth}x{payload.CellHeight}, {payload.Count} item(s)"
            : payload.Error is null ? "absent" : $"error: {payload.Error}";

    private static string DescribePreview(PreviewState preview) =>
        preview.Loaded
            ? $"loaded {preview.Width}x{preview.Height}, rect {preview.RectWidth}x{preview.RectHeight}"
            : preview.Error is null ? "absent" : $"error: {preview.Error}";

    internal sealed record VerificationResult(
        string Path,
        bool Ok,
        string? UnitId,
        string? Chassis,
        int? Mass,
        string ManifestVersion,
        long Bytes,
        IReadOnlyList<string> Entries,
        long ImageBytes,
        bool HasProneImage,
        PayloadState Animation,
        PayloadState PartMasks,
        PreviewState Preview,
        PayloadState PreviewPartMasks,
        PayloadState PronePartMasks,
        IReadOnlyList<string> Problems,
        IReadOnlyList<string> Warnings);

    internal sealed record PayloadState(bool Loaded, string? Error, int? CellWidth, int? CellHeight, int Count);

    internal sealed record PreviewState(bool Loaded, string? Error, int? Width, int? Height, int? RectWidth,
        int? RectHeight);
}
