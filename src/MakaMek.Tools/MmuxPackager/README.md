# MmuxPackager

A CLI tool for packaging MakaMek unit data into distributable .mmux files (which are renamed ZIP archives).

## Overview

The MmuxPackager tool creates .mmux packages that combine serialized unit data, images, and metadata into a single distributable file. Each .mmux file is essentially a ZIP archive with a specific structure.

## Package Structure

Each .mmux file contains:
```text
Model.mmux (ZIP archive with .mmux extension)
├── unit.json          # Serialized UnitData
├── unit.png           # Unit image file
├── unit-prone.png     # optional: standalone prone still (mechs only)
├── manifest.json      # Package metadata
├── unit-sprites.png   # optional v2: animation atlas
├── unit-sprites.json  # optional v2: atlas rows/frames/distance per clip
├── unit-mask-palette.json   # optional v2: one shared part-id palette for every mask view
├── unit-parts.png     # optional v2: destroyed-part id atlas (same cells as unit-sprites.png)
├── unit-parts.json    # optional v2: geometry (rects, rows and the static unit.png cell); no palette
├── unit-preview.png   # optional: lobby/tile preview image
├── unit-preview.json  # optional: preview canvas, unitRect and pivot
├── unit-preview-parts.png   # optional v2: front-preview destroyed-part id mask
├── unit-preview-parts.json  # optional v2: preview rects and full static cell; no palette
├── unit-prone-parts.png     # optional v2: prone destroyed-part id mask
└── unit-prone-parts.json    # optional v2: prone rects and full static cell; no palette
```

## Manifest Format

The manifest.json file contains metadata about the package:
```json
{
  "version": "1.0",
  "unitId": "{Model}",
  "author": "FASA", 
  "source": "TRO-3025",  
  "requiredMakaMekVersion": "0.43.2"
}
```

## Usage

```bash
MmuxPackager --data-source <path> --image-source <path> --output <path> [--sprites-source <path>]
```

### Parameters

- `--data-source` or `-d`: Path to folder containing unit JSON files
- `--image-source` or `-i`: Path to folder containing unit PNG images  
- `--output` or `-o`: Path to output folder for generated .mmux files
- `--sprites-source` or `-s`: Optional folder with `<Model>/unit-sprites.png` + `.json`,
  `<Model>/unit-parts.png` + `.json`, `<Model>/unit-preview-parts.png` + `.json`,
  `<Model>/unit-prone-parts.png` + `.json` and the shared `<Model>/unit-mask-palette.json`
  (`{ "palette": { ... } }`). Units with any pair are written as manifest `2.0`; the pairs are
  independent, so a static-only unit can ship masks, but every mask pair requires exactly one shared
  palette entry and per-view metadata contains geometry only. The packager rejects incomplete mask pairs
  and missing/orphan/malformed shared palettes. The same folder
  may also contain `<Model>/unit-preview.png` + `.json` and `<Model>/unit-prone.png`; both are optional
  and do not change the manifest version. The still-mask pairs use the same geometry schema as
  `unit-parts.json` with `animations: {}` and one full-cell `static` rect; build-only
  `unit-preview-mask-palette.json` / `unit-prone-mask-palette.json` evidence files are ignored.

### Example

```bash
MmuxPackager -d "C:\Units\Json" -i "C:\Units\Images" -o "C:\Output"
```

## Image File Matching

The tool uses a priority system to find corresponding image files:

1. **Exact match**: `{Name}_{Model}.png` (e.g., "Atlas_AS7-D.png")
2. **Name match**: `{Name}.png` (e.g., "Atlas.png")  
3. **Prefix match**: Any PNG file starting with `{Name}` (e.g., "Atlas_variant.png")

Where `{Name}` is a unit Chassis from the unit data.

## Processing Logic

For each unit JSON file:
1. Parse the JSON to extract unit `Name` and `Model` properties
2. Search for corresponding image file using the priority system
3. If no image found: print error message and continue to next file
4. If image found: generate manifest.json with appropriate metadata
5. Create ZIP archive containing unit.json, unit.png, and manifest.json
6. Rename ZIP file to have .mmux extension
7. Save as `{Model}.mmux` in the output folder

## Error Handling

The tool provides comprehensive error handling for:
- Missing or inaccessible directories
- Invalid JSON files
- Missing image files
- File system permission errors
- Invalid characters in model names

## Exit Codes

- `0`: Success
- `1`: General error
- `2`: Invalid argument
- `3`: File/directory not found
