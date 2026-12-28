"""Assemble a rendered still's part-id mask into an MMUX view part-mask pair.

The driver's `--part-masks` pass writes flat part ids in the same invocation and camera as a still
(preview or prone). This script mode-downsamples that mask, dilates the erasable limbs the same way
`sheet.py` does for the top-down atlas, measures per-part rects in the shipped image's pixel space
and writes the pair plus the build-only palette evidence:

    unit-<view>-parts.png              # same dimensions as the beauty still, one part id per pixel
    unit-<view>-parts.json             # geometry only (rects, static cell); no palette
    unit-<view>-mask-palette.json      # build-only working palette from the render report

With --shared-palette it also writes unit-mask-palette.json for packaging, refusing to overwrite an
existing shared palette whose mapping differs.

Usage:

    python tools/blender/parts.py --kind preview \
        --mask-frame artifacts/.../frames-parts-preview/001.png \
        --report artifacts/.../render-report.json \
        --image artifacts/.../unit-preview.png \
        --out artifacts/... --name AS7-D
"""

import argparse
import json
import os
import sys

from PIL import Image

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))

import sheet  # noqa: E402

EXIT_OK = 0
EXIT_BAD_ARGS = 2
EXIT_MISSING_INPUT = 3
EXIT_INVALID = 4

SHARED_PALETTE_NAME = "unit-mask-palette.json"

VIEWS = {
    "preview": ("unit-preview-parts.png", "unit-preview-parts.json"),
    "prone": ("unit-prone-parts.png", "unit-prone-parts.json"),
}


def parse_args(argv):
    parser = argparse.ArgumentParser(
        prog="parts.py",
        description="Build unit-<view>-parts.png/json from a driver still part-mask frame.")
    parser.add_argument("--kind", required=True, choices=sorted(VIEWS),
                        help="which still product the mask belongs to")
    parser.add_argument("--mask-frame", required=True,
                        help="the driver's raw part-id mask frame (frames-parts-*/001.png)")
    parser.add_argument("--report", required=True,
                        help="the driver render report that rendered the mask")
    parser.add_argument("--image", required=True,
                        help="the shipped 1x beauty still (unit-preview.png / unit-prone.png)")
    parser.add_argument("--out", required=True, help="output directory for the mask pair")
    parser.add_argument("--name", default=None, help="model label recorded in the metadata")
    parser.add_argument("--mask-dilation", default=2, type=int,
                        help="grow each limb id into neighbouring pixels (default 2)")
    parser.add_argument("--downsample", default="auto",
                        help="downsample factor: 'auto' uses the report's supersample")
    parser.add_argument("--shared-palette", action="store_true",
                        help="also write unit-mask-palette.json for packaging, "
                             "refusing to overwrite a different existing mapping")
    return parser.parse_args(argv)


def load_json(path):
    with open(path, encoding="utf-8") as handle:
        return json.load(handle)


def palette_mapping(palette):
    """Validate a palette mapping for comparison without coercing its ids."""
    if not isinstance(palette, dict) or not palette:
        raise ValueError("palette is not a non-empty object")
    mapping = {}
    for name, value in palette.items():
        if not isinstance(name, str) or not name:
            raise ValueError("palette contains an invalid part name")
        if isinstance(value, bool) or not isinstance(value, int):
            raise ValueError(f"palette id for '{name}' is not an integer")
        if not 1 <= value <= 255:
            raise ValueError(f"palette id for '{name}' is outside 1..255")
        mapping[name] = value
    return mapping


def shared_palette_compatible(out_dir, palette):
    """Return whether the shared palette is absent or matches the render palette."""
    path = os.path.join(out_dir, SHARED_PALETTE_NAME)
    if not os.path.exists(path):
        return True
    try:
        document = load_json(path)
        existing = document["palette"]
        if not isinstance(existing, dict):
            raise ValueError("palette is not an object")
        if palette_mapping(existing) != palette_mapping(palette):
            print(f"existing {SHARED_PALETTE_NAME} has a different palette: {path}",
                  file=sys.stderr)
            return False
    except (OSError, json.JSONDecodeError, KeyError, TypeError, ValueError, OverflowError) as error:
        print(f"cannot verify existing {SHARED_PALETTE_NAME}: {error}", file=sys.stderr)
        return False
    return True


def promote_shared_palette(out_dir, palette):
    """Create the shared palette exclusively, or verify a concurrently created one."""
    try:
        sheet.write_mask_palette(out_dir, SHARED_PALETTE_NAME, palette, exclusive=True)
    except FileExistsError:
        return shared_palette_compatible(out_dir, palette)
    except OSError as error:
        print(f"cannot write {SHARED_PALETTE_NAME}: {error}", file=sys.stderr)
        return False
    return True


def main(argv):
    args = parse_args(argv)
    if not os.path.isfile(args.mask_frame):
        print(f"mask frame not found: {args.mask_frame}", file=sys.stderr)
        return EXIT_MISSING_INPUT
    if not os.path.isfile(args.report):
        print(f"render report not found: {args.report}", file=sys.stderr)
        return EXIT_MISSING_INPUT
    if not os.path.isfile(args.image):
        print(f"beauty image not found: {args.image}", file=sys.stderr)
        return EXIT_MISSING_INPUT

    try:
        report = load_json(args.report)
    except json.JSONDecodeError as error:
        print(f"invalid render report: {error}", file=sys.stderr)
        return EXIT_INVALID

    mask_report = report.get("partMasks") or {}
    if mask_report.get("skipped"):
        print(f"render report skipped the part mask pass: {mask_report['skipped']}", file=sys.stderr)
        return EXIT_INVALID
    palette = mask_report.get("palette")
    if not isinstance(palette, dict) or not palette:
        print("render report has no partMasks.palette", file=sys.stderr)
        return EXIT_INVALID
    required = mask_report.get("required") or []
    growable_ids = {int(palette[name]) for name in required if name in palette}

    if args.downsample == "auto":
        downsample = max(1, int(report.get("supersample", 1) or 1))
    else:
        try:
            downsample = max(1, int(args.downsample))
        except ValueError:
            print(f"--downsample must be a positive integer, got '{args.downsample}'", file=sys.stderr)
            return EXIT_BAD_ARGS

    image = Image.open(args.image).convert("RGBA")
    lookup = sheet.part_id_lookup(palette)
    raw = Image.open(args.mask_frame).convert("RGBA")
    mask = sheet.decode_mask_image(raw, downsample, lookup)
    if mask.size != image.size:
        print(f"mask is {mask.size[0]}x{mask.size[1]} after {downsample}x downsampling but the "
              f"beauty still is {image.size[0]}x{image.size[1]}", file=sys.stderr)
        return EXIT_INVALID

    mask = sheet.dilate_part_ids(mask, args.mask_dilation, growable_ids)
    rects = sheet.part_rects(mask, palette)
    missing = [name for name in required if name not in rects]
    if missing:
        print("part mask has no pixels for required part(s): " + ", ".join(missing), file=sys.stderr)
        return EXIT_INVALID

    width, height = image.size
    image_name, metadata_name = VIEWS[args.kind]
    document = {
        "version": 1,
        "model": args.name or os.path.splitext(os.path.basename(args.image))[0],
        "sheet": image_name,
        "cellWidth": width,
        "cellHeight": height,
        "padding": 0,
        "rects": rects,
        "animations": {},
        "static": {"x": 0, "y": 0, "width": width, "height": height},
    }

    os.makedirs(args.out, exist_ok=True)
    if args.shared_palette and not shared_palette_compatible(args.out, palette):
        return EXIT_INVALID
    mask_path = os.path.join(args.out, image_name)
    metadata_path = os.path.join(args.out, metadata_name)
    mask.save(mask_path, optimize=True)
    with open(metadata_path, "w", encoding="utf-8") as handle:
        json.dump(document, handle, indent=2)
        handle.write("\n")
    sheet.write_mask_palette(args.out, f"unit-{args.kind}-mask-palette.json", palette)
    if args.shared_palette and not promote_shared_palette(args.out, palette):
        return EXIT_INVALID

    print(json.dumps({
        "kind": args.kind,
        "model": document["model"],
        "image": os.path.abspath(mask_path),
        "metadata": os.path.abspath(metadata_path),
        "paletteFile": os.path.abspath(os.path.join(args.out, f"unit-{args.kind}-mask-palette.json")),
        "cell": [width, height],
        "rects": rects,
        "downsample": downsample,
        "dilation": args.mask_dilation,
    }))
    return EXIT_OK


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
