using System.CommandLine;
using System.Text.Json;
using Sanet.MakaMek.Core.Data.Serialization.Converters;
using Sanet.MakaMek.Core.Data.Units.Components;
using Sanet.MakaMek.Core.Data.Units;
using Sanet.MakaMek.Core.Models.Units;
using System.IO.Compression;
using Sanet.MakaMek.Assets.Models.Units;
using Sanet.MakaMek.Map.Models;

namespace MakaMek.Tools.MmuxPackager;

public class Program
{
    private const string ManifestVersion = "1.0";
    private const string ManifestVersionWithSprites = "2.0";
    private const string RequiredMakaMekVersion = "0.43.2";
    
    public static async Task<int> Main(string[] args)
    {
        var dataSourceOption = new Option<string>("--data-source", "-d")
        {
            Description = "Path to folder containing unit JSON files (required unless --verify is used)"
        };

        var imageSourceOption = new Option<string>("--image-source", "-i")
        {
            Description = "Path to folder containing unit PNG images (required unless --verify is used)"
        };

        var spritesSourceOption = new Option<string?>("--sprites-source", "-s")
        {
            Description = "Optional path to a folder containing <Model>/unit-sprites.png + " +
                          "<Model>/unit-sprites.json, <Model>/unit-parts.png + <Model>/unit-parts.json, " +
                          "<Model>/unit-preview-parts.png + <Model>/unit-preview-parts.json, " +
                          "<Model>/unit-prone-parts.png + <Model>/unit-prone-parts.json, " +
                          "<Model>/unit-mask-palette.json " +
                          "and/or <Model>/unit-preview.png + <Model>/unit-preview.json. " +
                          "Sprite and part-mask pairs make the package manifest 2.0; the preview pair is " +
                          "optional in every version. Any part-mask pair requires one shared " +
                          "unit-mask-palette.json; per-view masks must not carry a palette."
        };

        var outputOption = new Option<string>("--output", "-o")
        {
            Description = "Path to output folder for generated .mmux files (required unless --verify is used)"
        };

        var verifyOption = new Option<string?>("--verify")
        {
            Description = "Read a .mmux file (or every .mmux under a directory) back through " +
                          "MmuxUnitPackageReader and report whether it loads without a sprite, part-mask or " +
                          "preview error. Skips packaging when set."
        };

        var requireCompleteOption = new Option<bool>("--require-complete")
        {
            Description = "With --verify: also require manifest 2.0 plus sprite, part-mask and preview pairs."
        };

        var jsonOption = new Option<bool>("--json")
        {
            Description = "With --verify: print one JSON line per package."
        };

        var rootCommand = new RootCommand("MakaMek Unit Packager - Creates and verifies .mmux packages")
        {
            dataSourceOption,
            imageSourceOption,
            spritesSourceOption,
            outputOption,
            verifyOption,
            requireCompleteOption,
            jsonOption
        };

        rootCommand.SetAction(async (parseResult, _) =>
        {
            var verifyPath = parseResult.GetValue(verifyOption);
            if (!string.IsNullOrWhiteSpace(verifyPath))
            {
                return await MmuxVerifier.RunAsync(
                    verifyPath,
                    parseResult.GetValue(requireCompleteOption),
                    parseResult.GetValue(jsonOption));
            }

            var dataSourcePath = parseResult.GetValue(dataSourceOption);
            var imageSourcePath = parseResult.GetValue(imageSourceOption);
            var spritesSourcePath = parseResult.GetValue(spritesSourceOption);
            var outputPath = parseResult.GetValue(outputOption);
            if (string.IsNullOrWhiteSpace(dataSourcePath) || string.IsNullOrWhiteSpace(imageSourcePath) ||
                string.IsNullOrWhiteSpace(outputPath))
            {
                await Console.Error.WriteLineAsync(
                    "Missing required option: --data-source, --image-source and --output are required " +
                    "unless --verify is used.");
                return 2;
            }

            try
            {
                await PackageUnits(dataSourcePath, imageSourcePath, outputPath, spritesSourcePath);
            }
            catch (ArgumentException ex)
            {
                await Console.Error.WriteLineAsync($"Invalid argument: {ex.Message}");
                return 2;
            }
            catch (DirectoryNotFoundException ex)
            {
                await Console.Error.WriteLineAsync($"Directory not found: {ex.Message}");
                return 3;
            }
            catch (Exception ex)
            {
                await Console.Error.WriteLineAsync($"Error: {ex.Message}");
                return 1;
            }

            return 0;
        });

        var parseResult = rootCommand.Parse(args);
        return await parseResult.InvokeAsync();
    }

    static async Task PackageUnits(string dataSourcePath, string imageSourcePath, string outputPath,
        string? spritesSourcePath)
    {
        // Validate input paths
        if (!Directory.Exists(dataSourcePath))
        {
            throw new DirectoryNotFoundException($"Data source directory '{dataSourcePath}' does not exist.");
        }

        if (!Directory.Exists(imageSourcePath))
        {
            throw new DirectoryNotFoundException($"Image source directory '{imageSourcePath}' does not exist.");
        }

        if (!string.IsNullOrWhiteSpace(spritesSourcePath) && !Directory.Exists(spritesSourcePath))
        {
            throw new DirectoryNotFoundException($"Sprites source directory '{spritesSourcePath}' does not exist.");
        }

        // Create an output directory if it doesn't exist
        if (!Directory.Exists(outputPath))
        {
            Directory.CreateDirectory(outputPath);
            Console.WriteLine($"Created output directory: {outputPath}");
        }

        await ProcessJsonFiles(dataSourcePath, imageSourcePath, outputPath, spritesSourcePath);
    }

    static async Task ProcessJsonFiles(string dataSourcePath, string imageSourcePath, string outputPath,
        string? spritesSourcePath)
    {
        var jsonFiles = Directory.GetFiles(dataSourcePath, "*.json", SearchOption.TopDirectoryOnly);
        
        if (jsonFiles.Length == 0)
        {
            Console.WriteLine($"No JSON files found in directory: {dataSourcePath}");
            return;
        }

        Console.WriteLine($"Found {jsonFiles.Length} JSON file(s) to process.");

        var successCount = 0;
        var errorCount = 0;

        foreach (var jsonFilePath in jsonFiles)
        {
            try
            {
                await ProcessSingleUnit(jsonFilePath, imageSourcePath, outputPath, spritesSourcePath);
                successCount++;
            }
            catch (Exception ex)
            {
                await Console.Error.WriteLineAsync($"Error processing '{jsonFilePath}': {ex.Message}");
                errorCount++;
            }
        }

        Console.WriteLine($"Packaging completed. Success: {successCount}, Errors: {errorCount}");
        
        if (errorCount > 0)
        {
            Environment.Exit(1);
        }
    }

    static async Task ProcessSingleUnit(string jsonFilePath, string imageSourcePath, string outputPath,
        string? spritesSourcePath)
    {
        Console.WriteLine($"Processing: {jsonFilePath}");
        
        var jsonOptions = new JsonSerializerOptions
        {
            WriteIndented = true,
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            Converters =
            {
                new EnumConverter<MakaMekComponent>(),
                new EnumConverter<PartLocation>(),
                new EnumConverter<MovementType>(),
                new EnumConverter<WeightClass>()
            }
        };

        try
        {
            // Read and parse the JSON file
            var jsonContent = await File.ReadAllTextAsync(jsonFilePath);

            if (string.IsNullOrWhiteSpace(jsonContent))
            {
                throw new InvalidOperationException("JSON file is empty or contains only whitespace");
            }

            UnitData unitData;
            try
            {
                unitData = JsonSerializer.Deserialize<UnitData>(jsonContent, jsonOptions);
            }
            catch (JsonException ex)
            {
                throw new InvalidOperationException($"Invalid JSON format: {ex.Message}", ex);
            }

            // Validate required fields
            if (string.IsNullOrWhiteSpace(unitData.Chassis))
            {
                throw new InvalidOperationException("Unit data is missing required 'Chassis' field");
            }

            if (string.IsNullOrWhiteSpace(unitData.Model))
            {
                throw new InvalidOperationException("Unit data is missing required 'Model' field");
            }
            
            // Find corresponding image file
            var imageFilePath = FindImageFile(imageSourcePath, unitData.Chassis, unitData.Model);
            if (imageFilePath == null)
            {
                throw new FileNotFoundException($"No corresponding image file found for unit '{unitData.Chassis}' (Model: {unitData.Model})");
            }

            Console.WriteLine($"Found image: {Path.GetFileName(imageFilePath)}");

            // Optional v2 payloads, each a pair: sprites animate the unit, masks blacken destroyed limbs.
            // They are independent — a static-only package can ship masks and still be v2.
            var spritesDirectory = FindSpritesDirectory(spritesSourcePath, unitData.Model);
            var spriteImagePath = spritesDirectory is null
                ? null
                : Path.Combine(spritesDirectory, "unit-sprites.png");
            var spriteMetadataPath = spritesDirectory is null
                ? null
                : Path.Combine(spritesDirectory, "unit-sprites.json");

            var hasSprites = spriteImagePath is not null
                             && spriteMetadataPath is not null
                             && File.Exists(spriteImagePath)
                             && File.Exists(spriteMetadataPath);

            // Part-mask pairs are validated as a group before creating or replacing a package: every
            // pair must be complete and share one palette entry.
            var hasPartMasks = ValidateMaskPair(spritesDirectory, "unit-parts",
                out var partMaskImagePath, out var partMaskMetadataPath);
            var hasPreviewPartMasks = ValidateMaskPair(spritesDirectory, "unit-preview-parts",
                out var previewPartsImagePath, out var previewPartsMetadataPath);
            var hasPronePartMasks = ValidateMaskPair(spritesDirectory, "unit-prone-parts",
                out var pronePartsImagePath, out var pronePartsMetadataPath);
            var hasAnyPartMasks = hasPartMasks || hasPreviewPartMasks || hasPronePartMasks;
            var maskPalettePath = await ValidateSharedMaskPalette(spritesDirectory, hasAnyPartMasks);

            // Optional UI preview. The PNG is only copied together with its JSON (the JSON carries the
            // canvas and unit rect the UI anchors the tint overlay to), but neither entry makes the
            // package v2 or changes its manifest version.
            var previewImagePath = spritesDirectory is null
                ? null
                : Path.Combine(spritesDirectory, "unit-preview.png");
            var previewMetadataPath = spritesDirectory is null
                ? null
                : Path.Combine(spritesDirectory, "unit-preview.json");

            var previewImageExists = previewImagePath is not null && File.Exists(previewImagePath);
            var previewMetadataExists = previewMetadataPath is not null && File.Exists(previewMetadataPath);
            var hasPreview = previewImageExists && previewMetadataExists;

            // Optional standalone prone token. Like unit.png it is a single still image with no metadata,
            // so it neither needs a pair nor changes the manifest version.
            var proneImagePath = spritesDirectory is null
                ? null
                : Path.Combine(spritesDirectory, "unit-prone.png");
            var hasProneImage = proneImagePath is not null && File.Exists(proneImagePath);

            if (hasSprites)
            {
                Console.WriteLine($"Found sprite atlas: {spriteImagePath}");
            }

            if (hasPartMasks)
            {
                Console.WriteLine($"Found part mask atlas: {partMaskImagePath}");
            }

            if (hasPreviewPartMasks)
            {
                Console.WriteLine($"Found preview part mask: {previewPartsImagePath}");
            }

            if (hasPronePartMasks)
            {
                Console.WriteLine($"Found prone part mask: {pronePartsImagePath}");
            }

            if (hasProneImage)
            {
                Console.WriteLine($"Found prone image: {proneImagePath}");
            }

            if (hasPreview)
            {
                Console.WriteLine($"Found preview: {previewImagePath}");
            }
            else if (previewImageExists || previewMetadataExists)
            {
                var present = previewImageExists ? previewImagePath : previewMetadataPath;
                var missing = previewImageExists ? "unit-preview.json" : "unit-preview.png";
                await Console.Error.WriteLineAsync(
                    $"Warning: preview pair is incomplete ('{present}' present, {missing} missing); " +
                    "packaging without a preview.");
            }

            var hasOptionalPayload = hasSprites || hasAnyPartMasks;

            // Create manifest
            var manifest = new ManifestData(
                version: hasOptionalPayload ? ManifestVersionWithSprites : ManifestVersion,
                unitId: unitData.Model,
                requiredMakaMekVersion: RequiredMakaMekVersion,
                author: "", // Should be provided in the future
                source: "" // Should be provided in the future
            );

            // Create the .mmux package
            await CreateMmuxPackage(unitData, imageFilePath, manifest, outputPath, jsonOptions,
                hasSprites ? spriteImagePath : null,
                hasSprites ? spriteMetadataPath : null,
                hasPartMasks ? partMaskImagePath : null,
                hasPartMasks ? partMaskMetadataPath : null,
                hasPreview ? previewImagePath : null,
                hasPreview ? previewMetadataPath : null,
                hasProneImage ? proneImagePath : null,
                hasPreviewPartMasks ? previewPartsImagePath : null,
                hasPreviewPartMasks ? previewPartsMetadataPath : null,
                hasPronePartMasks ? pronePartsImagePath : null,
                hasPronePartMasks ? pronePartsMetadataPath : null,
                maskPalettePath);

            var extras = (hasSprites ? ", with sprites" : "")
                         + (hasPartMasks ? ", with part masks" : "")
                         + (hasPreview ? ", with preview" : "")
                         + (hasProneImage ? ", with prone image" : "")
                         + (hasPreviewPartMasks ? ", with preview part masks" : "")
                         + (hasPronePartMasks ? ", with prone part masks" : "");
            Console.WriteLine(hasOptionalPayload || hasPreview || hasProneImage
                ? $"Successfully created (v{manifest.Version}{extras}): {unitData.Model}.mmux"
                : $"Successfully created: {unitData.Model}.mmux");
        }
        catch (UnauthorizedAccessException ex)
        {
            throw new InvalidOperationException($"Access denied when processing file: {ex.Message}", ex);
        }
        catch (IOException ex)
        {
            throw new InvalidOperationException($"I/O error when processing file: {ex.Message}", ex);
        }
    }

    static string? FindImageFile(string imageSourcePath, string unitName, string model)
    {
        var pngFiles = Directory.GetFiles(imageSourcePath, "*.png", SearchOption.TopDirectoryOnly);

        if (pngFiles.Length == 0)
        {
            return null;
        }
        
        // Priority 0: Exact match - {Name}_{Model}.png
        var modelMatchPattern = $"{model}.png";
        var modelMatch = pngFiles.FirstOrDefault(file =>
            Path.GetFileName(file).Equals(modelMatchPattern, StringComparison.OrdinalIgnoreCase));
        if (modelMatch != null)
        {
            return modelMatch;
        }

        // Priority 1: Exact match - {Name}_{Model}.png
        var exactMatchPattern = $"{unitName}_{model}.png";
        var exactMatch = pngFiles.FirstOrDefault(file =>
            Path.GetFileName(file).Equals(exactMatchPattern, StringComparison.OrdinalIgnoreCase));
        if (exactMatch != null)
        {
            return exactMatch;
        }

        // Priority 2: Name only match - {Name}.png
        var nameMatchPattern = $"{unitName}.png";
        var nameMatch = pngFiles.FirstOrDefault(file =>
            Path.GetFileName(file).Equals(nameMatchPattern, StringComparison.OrdinalIgnoreCase));
        if (nameMatch != null)
        {
            return nameMatch;
        }

        // Priority 3: Prefix match - any PNG file starting with {Name}
        var prefixMatch = pngFiles.FirstOrDefault(file =>
            Path.GetFileName(file).StartsWith(unitName, StringComparison.OrdinalIgnoreCase) &&
            Path.GetFileName(file).EndsWith(".png", StringComparison.OrdinalIgnoreCase));

        return prefixMatch;
    }

    static bool ValidateMaskPair(
        string? spritesDirectory,
        string baseName,
        out string? imagePath,
        out string? metadataPath)
    {
        imagePath = spritesDirectory is null ? null : Path.Combine(spritesDirectory, $"{baseName}.png");
        metadataPath = spritesDirectory is null ? null : Path.Combine(spritesDirectory, $"{baseName}.json");

        var imageExists = imagePath is not null && File.Exists(imagePath);
        var metadataExists = metadataPath is not null && File.Exists(metadataPath);
        if (!imageExists && !metadataExists)
        {
            return false;
        }

        if (!imageExists || !metadataExists)
        {
            var present = imageExists ? $"{baseName}.png" : $"{baseName}.json";
            var missing = imageExists ? $"{baseName}.json" : $"{baseName}.png";
            throw new InvalidOperationException(
                $"Part-mask pair is incomplete: '{present}' is present but '{missing}' is missing.");
        }

        try
        {
            using var document = JsonDocument.Parse(File.ReadAllText(metadataPath!));
            if (document.RootElement.ValueKind != JsonValueKind.Object)
            {
                throw new InvalidOperationException(
                    $"Part-mask metadata '{baseName}.json' is not a JSON object.");
            }

            foreach (var property in document.RootElement.EnumerateObject())
            {
                if (string.Equals(property.Name, UnitMaskPalette.PalettePropertyName,
                        StringComparison.OrdinalIgnoreCase))
                {
                    throw new InvalidOperationException(
                        $"Part-mask metadata '{baseName}.json' must not carry a palette; " +
                        $"use '{UnitMaskPalette.EntryName}'.");
                }
            }
        }
        catch (JsonException ex)
        {
            throw new InvalidOperationException(
                $"Part-mask metadata '{baseName}.json' is not valid JSON: {ex.Message}", ex);
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or IOException)
        {
            throw new InvalidOperationException(
                $"Error reading '{baseName}.json': {ex.Message}", ex);
        }

        return true;
    }

    static async Task<string?> ValidateSharedMaskPalette(string? spritesDirectory, bool hasAnyPartMasks)
    {
        var palettePath = spritesDirectory is null
            ? null
            : Path.Combine(spritesDirectory, UnitMaskPalette.EntryName);
        var paletteExists = palettePath is not null && File.Exists(palettePath);

        if (hasAnyPartMasks && !paletteExists)
        {
            throw new InvalidOperationException(
                $"Part-mask pairs are present but '{UnitMaskPalette.EntryName}' is missing.");
        }

        if (!hasAnyPartMasks && paletteExists)
        {
            throw new InvalidOperationException(
                $"'{UnitMaskPalette.EntryName}' is present without any part-mask pair.");
        }

        if (!paletteExists)
        {
            return null;
        }

        string json;
        try
        {
            json = await File.ReadAllTextAsync(palettePath!);
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or IOException)
        {
            throw new InvalidOperationException(
                $"Error reading '{UnitMaskPalette.EntryName}': {ex.Message}", ex);
        }

        if (!UnitMaskPalette.TryParse(json, out _, out var error))
        {
            throw new InvalidOperationException(
                $"Invalid '{UnitMaskPalette.EntryName}': {error}");
        }

        return palettePath;
    }

    static string? FindSpritesDirectory(string? spritesSourcePath, string model)
    {
        if (string.IsNullOrWhiteSpace(spritesSourcePath) || !Directory.Exists(spritesSourcePath))
        {
            return null;
        }

        var direct = Path.Combine(spritesSourcePath, model);
        if (Directory.Exists(direct))
        {
            return direct;
        }

        // Case-insensitive fallback for model folders authored on a case-sensitive filesystem.
        return Directory
            .GetDirectories(spritesSourcePath)
            .FirstOrDefault(directory =>
                Path.GetFileName(directory).Equals(model, StringComparison.OrdinalIgnoreCase));
    }

    static async Task AddFileEntry(ZipArchive archive, string entryName, string sourcePath)
    {
        var entry = archive.CreateEntry(entryName);
        await using var entryStream = await entry.OpenAsync();
        try
        {
            await using var source = File.OpenRead(sourcePath);
            await source.CopyToAsync(entryStream);
        }
        catch (UnauthorizedAccessException ex)
        {
            throw new InvalidOperationException(
                $"Access denied reading file '{sourcePath}': {ex.Message}", ex);
        }
        catch (IOException ex)
        {
            throw new InvalidOperationException($"Error reading file '{sourcePath}': {ex.Message}", ex);
        }
    }

    // Keep the signature explicit; every optional payload is a root-level sibling of unit.png.
    static async Task CreateMmuxPackage(UnitData unitData, string imageFilePath, ManifestData manifest,
        string outputPath, JsonSerializerOptions jsonOptions, string? spriteImagePath = null,
        string? spriteMetadataPath = null, string? partMaskImagePath = null,
        string? partMaskMetadataPath = null, string? previewImagePath = null,
        string? previewMetadataPath = null, string? proneImagePath = null,
        string? previewPartsImagePath = null, string? previewPartsMetadataPath = null,
        string? pronePartsImagePath = null, string? pronePartsMetadataPath = null,
        string? maskPalettePath = null)
    {
        var mmuxFileName = $"{unitData.Model}.mmux";
        var mmuxFilePath = Path.Combine(outputPath, mmuxFileName);

        // Validate image file exists and is accessible
        if (!File.Exists(imageFilePath))
        {
            throw new FileNotFoundException($"Image file not found: {imageFilePath}");
        }

        // Create a temporary ZIP file first
        var tempZipPath = Path.Combine(Path.GetTempPath(), $"mmux_{Guid.NewGuid()}.tmp");

        try
        {
            await using (var archive = await ZipFile.OpenAsync(tempZipPath, ZipArchiveMode.Create))
            {
                // Add unit.json
                var unitJsonEntry = archive.CreateEntry("unit.json");
                await using (var entryStream = await unitJsonEntry.OpenAsync())
                await using (var writer = new StreamWriter(entryStream))
                {
                    var unitJson = JsonSerializer.Serialize(unitData, jsonOptions);
                    await writer.WriteAsync(unitJson);
                }

                // Add unit.png
                var unitPngEntry = archive.CreateEntry("unit.png");
                await using (var entryStream = await unitPngEntry.OpenAsync())
                {
                    try
                    {
                        await using var imageStream = File.OpenRead(imageFilePath);
                        await imageStream.CopyToAsync(entryStream);
                    }
                    catch (UnauthorizedAccessException ex)
                    {
                        throw new InvalidOperationException(
                            $"Access denied reading image file '{imageFilePath}': {ex.Message}", ex);
                    }
                    catch (IOException ex)
                    {
                        throw new InvalidOperationException($"Error reading image file '{imageFilePath}': {ex.Message}",
                            ex);
                    }
                }

                // Add manifest.json
                var manifestEntry = archive.CreateEntry("manifest.json");
                await using (var entryStream = await manifestEntry.OpenAsync())
                await using (var writer = new StreamWriter(entryStream))
                {
                    var manifestJson = JsonSerializer.Serialize(manifest, jsonOptions);
                    await writer.WriteAsync(manifestJson);
                }

                // Add the optional v2 sprite atlas. Both entries are root-level siblings of unit.png so
                // an older reader that ignores them still finds the static unit.
                if (spriteImagePath is not null)
                {
                    await AddFileEntry(archive, "unit-sprites.png", spriteImagePath);
                }

                if (spriteMetadataPath is not null)
                {
                    await AddFileEntry(archive, "unit-sprites.json", spriteMetadataPath);
                }

                // Optional destroyed-part mask pair. Root-level siblings like the sprite pair, so old
                // readers that ignore both still find the static unit.
                if (partMaskImagePath is not null)
                {
                    await AddFileEntry(archive, "unit-parts.png", partMaskImagePath);
                }

                if (partMaskMetadataPath is not null)
                {
                    await AddFileEntry(archive, "unit-parts.json", partMaskMetadataPath);
                }

                if (previewPartsImagePath is not null)
                {
                    await AddFileEntry(archive, "unit-preview-parts.png", previewPartsImagePath);
                }

                if (previewPartsMetadataPath is not null)
                {
                    await AddFileEntry(archive, "unit-preview-parts.json", previewPartsMetadataPath);
                }

                if (pronePartsImagePath is not null)
                {
                    await AddFileEntry(archive, "unit-prone-parts.png", pronePartsImagePath);
                }

                if (pronePartsMetadataPath is not null)
                {
                    await AddFileEntry(archive, "unit-prone-parts.json", pronePartsMetadataPath);
                }

                if (maskPalettePath is not null)
                {
                    await AddFileEntry(archive, UnitMaskPalette.EntryName, maskPalettePath);
                }

                // Optional preview pair. Root-level siblings of unit.png like the other optional
                // payloads, so a reader that ignores them still finds the static unit.
                if (previewImagePath is not null)
                {
                    await AddFileEntry(archive, "unit-preview.png", previewImagePath);
                }

                if (previewMetadataPath is not null)
                {
                    await AddFileEntry(archive, "unit-preview.json", previewMetadataPath);
                }

                // Optional standalone prone token: a root-level sibling of unit.png, with no metadata.
                if (proneImagePath is not null)
                {
                    await AddFileEntry(archive, "unit-prone.png", proneImagePath);
                }
            }

            // Move the temporary ZIP file to the final .mmux location
            if (File.Exists(mmuxFilePath))
            {
                try
                {
                    File.Delete(mmuxFilePath);
                }
                catch (UnauthorizedAccessException ex)
                {
                    throw new InvalidOperationException(
                        $"Cannot overwrite existing file '{mmuxFilePath}': {ex.Message}", ex);
                }
            }

            try
            {
                File.Move(tempZipPath, mmuxFilePath);
            }
            catch (UnauthorizedAccessException ex)
            {
                throw new InvalidOperationException($"Cannot create output file '{mmuxFilePath}': {ex.Message}", ex);
            }
            catch (IOException ex)
            {
                throw new InvalidOperationException($"Error creating output file '{mmuxFilePath}': {ex.Message}", ex);
            }
        }
        finally
        {
            // Clean up temporary file 
            if (File.Exists(tempZipPath))
            {
                try
                {
                    File.Delete(tempZipPath);
                }
                catch
                {
                    // Ignore cleanup errors
                }
            }
        }
    }
}
