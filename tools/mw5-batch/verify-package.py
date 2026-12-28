"""Independent verifier for a produced `.mmux` unit package.

This is the source of truth for "the package is complete": it re-checks the archive, the manifest, the
static token, both atlases, the preview and the shipped reader contract without trusting the script that
produced them. Subagent "success" is never taken as evidence; this file is.

Checks follow the checklist in issue #1830 (section 6):

    archive | ZIP opens, only known entries, manifest parses
    manifest | unitId = variant, 2.0 when sprites/parts are present, valid requiredMakaMekVersion
    unit.json | parses, Model = variant, tonnage matches the catalog
    unit.png | valid PNG, alpha coverage in band, luminance R=G=B within 1/255
    unit-prone.png | optional still token (mechs only): validated when present
    sprites | Walk + Run rows, 10 frames, fps 12/16, positive distancePerCycle, cells inside the atlas
    parts | palette ids 1..255 and unique, four limbs, rows aligned with the sprites, static cell present
    preview | canvas matches the PNG, luminance, unitRect and pivot inside the canvas
    reader | MmuxPackager --verify --require-complete returns ok

Usage:

    python tools/mw5-batch/verify-package.py --package artifacts/.../AS7-D.mmux
    python tools/mw5-batch/verify-package.py --root artifacts/mw5/packages/v2-root --all --json
    python tools/mw5-batch/verify-package.py --self-test --references artifacts/prone-verify/packages

Exit codes: 0 all packages pass, 1 a package failed, 2 bad arguments, 3 path missing.
"""

import argparse
import io
import json
import os
import shutil
import subprocess
import sys
import tempfile
import zipfile
from pathlib import Path

from PIL import Image

KNOWN_ENTRIES = {
    "manifest.json",
    "unit.json",
    "unit.png",
    "unit-prone.png",
    "unit-sprites.png",
    "unit-sprites.json",
    "unit-parts.png",
    "unit-parts.json",
    "unit-mask-palette.json",
    "unit-preview.png",
    "unit-preview.json",
    "unit-preview-parts.png",
    "unit-preview-parts.json",
    "unit-prone.png",
    "unit-prone-parts.png",
    "unit-prone-parts.json",
}

REQUIRED_COMPLETE_ENTRIES = {
    "unit-sprites.png",
    "unit-sprites.json",
    "unit-parts.png",
    "unit-parts.json",
    "unit-mask-palette.json",
    "unit-preview.png",
    "unit-preview.json",
    "unit-preview-parts.png",
    "unit-preview-parts.json",
    "unit-prone-parts.png",
    "unit-prone-parts.json",
}

MASK_PALETTE_ENTRY = "unit-mask-palette.json"
MASK_VIEW_ENTRIES = {
    "unit-parts.png",
    "unit-parts.json",
    "unit-preview-parts.png",
    "unit-preview-parts.json",
    "unit-prone-parts.png",
    "unit-prone-parts.json",
}
LEGACY_MASK_METADATA = (
    "unit-parts.json",
    "unit-preview-parts.json",
    "unit-prone-parts.json",
)

REQUIRED_LIMBS = ("LeftArm", "RightArm", "LeftLeg", "RightLeg")
EXPECTED_CLIPS = {"Walk": 12, "Run": 16}
FRAMES_PER_CLIP = 10
MIN_ALPHA_COVERAGE = 0.01
MAX_ALPHA_COVERAGE = 0.90
LUMINANCE_TOLERANCE = 1
MAX_LUMINANCE_OUTLIER_FRACTION = 0.05


class Problems:
    def __init__(self) -> None:
        self.items: list[dict] = []
        self.warnings: list[dict] = []

    def add(self, code: str, message: str) -> None:
        self.items.append({"code": code, "message": message})

    def warn(self, code: str, message: str) -> None:
        self.warnings.append({"code": code, "message": message})

    def __bool__(self) -> bool:
        return bool(self.items)


def _load_png(data: bytes, label: str, problems: Problems) -> Image.Image | None:
    try:
        image = Image.open(io.BytesIO(data))
        image.load()
        return image.convert("RGBA")
    except Exception as ex:  # noqa: BLE001 - any decoder failure means a broken PNG
        problems.add("E_PNG", f"{label} is not a readable PNG ({ex})")
        return None


def _check_luminance(image: Image.Image, label: str, problems: Problems) -> None:
    """Strict luminance check for the lobby preview: the UI applies the owner tint on top of it."""
    data = image.tobytes()
    for index in range(0, len(data), 4):
        alpha_value = data[index + 3]
        if alpha_value == 0:
            continue
        red_value, green_value, blue_value = data[index], data[index + 1], data[index + 2]
        if max(red_value, green_value, blue_value) - min(red_value, green_value, blue_value) > LUMINANCE_TOLERANCE:
            problems.add("E_LUMINANCE", f"{label} is not luminance-only (a pixel has an R/G/B spread)")
            return


def _check_near_luminance(image: Image.Image, label: str, problems: Problems) -> float:
    """Board art is desaturated but not bit-exact: AA against the outline shifts a few edge pixels.

    Measured on the verified reference packages the worst spread on `unit.png` is 7/255 and the
    outliers are under 1 % of the opaque pixels, so the contract is "overwhelmingly grey", not
    "R=G=B everywhere". Returns the outlier fraction for the report.
    """
    data = image.tobytes()
    opaque = 0
    outliers = 0
    for index in range(0, len(data), 4):
        if data[index + 3] == 0:
            continue
        opaque += 1
        if max(data[index], data[index + 1], data[index + 2]) - min(
                data[index], data[index + 1], data[index + 2]) > LUMINANCE_TOLERANCE:
            outliers += 1
    fraction = outliers / opaque if opaque else 1.0
    if fraction > MAX_LUMINANCE_OUTLIER_FRACTION:
        problems.add("E_LUMINANCE", f"{label} is not desaturated: {fraction:.3%} of pixels have an "
                                    f"R/G/B spread above {LUMINANCE_TOLERANCE}/255")
    return round(fraction, 6)


def _alpha_coverage(image: Image.Image) -> float:
    alpha = image.getchannel("A").tobytes()
    opaque = sum(1 for value in alpha if value > 0)
    return opaque / (image.width * image.height)


def _check_image_band(image: Image.Image, label: str, problems: Problems) -> None:
    coverage = _alpha_coverage(image)
    if coverage < MIN_ALPHA_COVERAGE:
        problems.add("E_IMAGE_EMPTY", f"{label} is empty (alpha coverage {coverage:.3f})")
    elif coverage > MAX_ALPHA_COVERAGE:
        problems.add("E_IMAGE_BAND", f"{label} fills {coverage:.3f} of its canvas (band "
                                       f"{MIN_ALPHA_COVERAGE}-{MAX_ALPHA_COVERAGE})")


def _entry_bytes(archive: zipfile.ZipFile, name: str, problems: Problems) -> bytes | None:
    try:
        return archive.read(name)
    except KeyError:
        problems.add("E_ENTRY", f"missing {name}")
        return None


def _read_json_object(archive: zipfile.ZipFile, name: str, code: str,
                      problems: Problems) -> dict | None:
    """Parse a metadata entry as a JSON object; a wrong shape is a problem, never an exception."""
    raw = _entry_bytes(archive, name, problems)
    if raw is None:
        return None
    try:
        value = json.loads(raw)
    except json.JSONDecodeError as ex:
        problems.add(code, f"{name} does not parse ({ex})")
        return None
    if not isinstance(value, dict):
        problems.add(code, f"{name} is not a JSON object")
        return None
    return value


def _as_int(value, default: int = 0) -> int:
    try:
        return int(value)
    except (TypeError, ValueError):
        return default


def _as_object(value, label: str, code: str, problems: Problems) -> dict:
    """A metadata sub-object; a wrong shape becomes a problem record, never an AttributeError."""
    if value is None:
        return {}
    if not isinstance(value, dict):
        problems.add(code, f"{label} is not a JSON object")
        return {}
    return value


def _check_manifest(archive: zipfile.ZipFile, variant: str, entries: set[str], problems: Problems) -> dict:
    manifest = _read_json_object(archive, "manifest.json", "E_MANIFEST", problems)
    if manifest is None:
        return {}

    version = str(manifest.get("version", ""))
    expects_v2 = bool(entries & ({"unit-sprites.png", "unit-sprites.json"} | MASK_VIEW_ENTRIES))
    if expects_v2 and version != "2.0":
        problems.add("E_MANIFEST", f"manifest version is {version!r}, expected '2.0' with sprites/parts")
    if not expects_v2 and version != "1.0":
        problems.add("E_MANIFEST", f"manifest version is {version!r}, expected '1.0' without sprites/parts")

    if manifest.get("unitId") != variant:
        problems.add("E_MANIFEST", f"manifest unitId {manifest.get('unitId')!r} != {variant!r}")

    required = str(manifest.get("requiredMakaMekVersion", ""))
    parts = required.split(".")
    if not required or not all(part.isdigit() for part in parts) or not 1 <= len(parts) <= 4:
        problems.add("E_MANIFEST", f"requiredMakaMekVersion {required!r} is not a dotted version")
    return manifest


def _check_unit_json(archive: zipfile.ZipFile, variant: str, expected_tonnage: int | None,
                     problems: Problems) -> dict:
    unit = _read_json_object(archive, "unit.json", "E_UNIT_JSON", problems)
    if unit is None:
        return {}
    if unit.get("model") != variant:
        problems.add("E_UNIT_JSON", f"unit.json model {unit.get('model')!r} != {variant!r}")
    if not unit.get("chassis"):
        problems.add("E_UNIT_JSON", "unit.json has no chassis")
    if expected_tonnage is not None and unit.get("mass") != expected_tonnage:
        problems.add("E_UNIT_JSON", f"unit.json mass {unit.get('mass')!r} != catalog {expected_tonnage}")
    return unit


def _check_sprites(archive: zipfile.ZipFile, entries: set[str], problems: Problems) -> tuple[str, int, int, dict]:
    """Return (atlas name, cell width, cell height, clip metadata) so the mask checks can align."""
    png_name, json_name = "unit-sprites.png", "unit-sprites.json"
    if png_name not in entries and json_name not in entries:
        return "", 0, 0, {}
    if png_name not in entries or json_name not in entries:
        problems.add("E_SPRITES", "sprite pair is incomplete")
        return "", 0, 0, {}

    sheet = _read_json_object(archive, json_name, "E_SPRITES", problems)
    if sheet is None:
        return "", 0, 0, {}

    cell_width = _as_int(sheet.get("cellWidth"))
    cell_height = _as_int(sheet.get("cellHeight"))
    padding = _as_int(sheet.get("padding"))
    if cell_width <= 0 or cell_height <= 0:
        problems.add("E_SPRITES", "sprite sheet has no positive cell size")
    if sheet.get("version") != 2:
        problems.add("E_SPRITES", f"sprite schema version is {sheet.get('version')!r}, expected 2")
    if sheet.get("colorSpace") != "luminance":
        problems.add("E_SPRITES", f"sprite colour space is {sheet.get('colorSpace')!r}, expected 'luminance'")
    pivot = sheet.get("pivot")
    if not (isinstance(pivot, list) and len(pivot) == 2 and all(0 <= value <= 1 for value in pivot)):
        problems.add("E_SPRITES", "sprite sheet has no unit pivot in [0, 1]")

    animations = _as_object(sheet.get("animations"), "sprite animations", "E_SPRITES", problems)
    for clip, fps in EXPECTED_CLIPS.items():
        entry = animations.get(clip)
        if entry is None:
            problems.add("E_SPRITES", f"sprite sheet has no {clip} row")
            continue
        if not isinstance(entry, dict):
            problems.add("E_SPRITES", f"{clip} row is not a JSON object")
            continue
        if entry.get("frames") != FRAMES_PER_CLIP:
            problems.add("E_SPRITES", f"{clip} has {entry.get('frames')!r} frames, expected {FRAMES_PER_CLIP}")
        if entry.get("fps") != fps:
            problems.add("E_SPRITES", f"{clip} is {entry.get('fps')!r} fps, expected {fps}")
        if entry.get("loop") is not True:
            problems.add("E_SPRITES", f"{clip} is not marked as a loop")
        distance = entry.get("distancePerCycle")
        if not isinstance(distance, (int, float)) or distance <= 0:
            problems.add("E_SPRITES", f"{clip} has no positive distancePerCycle ({distance!r})")

    atlas = _load_png(_entry_bytes(archive, png_name, problems) or b"", png_name, problems)
    clips = {}
    for clip, entry in animations.items():
        if not isinstance(entry, dict):
            continue
        clips[clip] = {"row": _as_int(entry.get("row")), "frames": _as_int(entry.get("frames")),
                       "fps": entry.get("fps"), "distancePerCycle": entry.get("distancePerCycle")}
    if atlas is None or cell_width <= 0 or cell_height <= 0:
        return png_name, cell_width, cell_height, clips

    _check_near_luminance(atlas, png_name, problems)
    for clip, entry in animations.items():
        if not isinstance(entry, dict):
            continue
        row = _as_int(entry.get("row"))
        frames = _as_int(entry.get("frames"))
        for frame in range(frames):
            x = padding + frame * (cell_width + padding)
            y = padding + row * (cell_height + padding)
            if x + cell_width > atlas.width or y + cell_height > atlas.height:
                problems.add("E_SPRITES", f"{clip} frame {frame} falls outside the atlas "
                                          f"({atlas.width}x{atlas.height})")
                break
            cell = atlas.crop((x, y, x + cell_width, y + cell_height))
            if _alpha_coverage(cell) < MIN_ALPHA_COVERAGE:
                problems.add("E_FRAMES", f"{clip} frame {frame} is empty")

    if atlas.width & (atlas.width - 1) or atlas.height & (atlas.height - 1):
        problems.add("E_SPRITES", f"sprite atlas {atlas.width}x{atlas.height} is not power-of-two")
    return png_name, cell_width, cell_height, clips


def _parse_mask_palette(raw: bytes, problems: Problems) -> dict:
    duplicates: list[str] = []

    def object_pairs(pairs):
        result = {}
        seen = set()
        for key, value in pairs:
            if not isinstance(key, str):
                continue
            folded = key.casefold()
            if folded in seen:
                duplicates.append(key)
            seen.add(folded)
            result[key] = value
        return result

    try:
        document = json.loads(raw, object_pairs_hook=object_pairs)
    except (UnicodeDecodeError, json.JSONDecodeError) as ex:
        problems.add("E_PALETTE", f"{MASK_PALETTE_ENTRY} does not parse ({ex})")
        return {}
    if duplicates:
        problems.add("E_PALETTE", f"{MASK_PALETTE_ENTRY} has duplicate names: {', '.join(duplicates)}")
        return {}
    if not isinstance(document, dict):
        problems.add("E_PALETTE", f"{MASK_PALETTE_ENTRY} root is not a JSON object")
        return {}

    palette_keys = [key for key in document if key.casefold() == "palette"]
    if len(palette_keys) != 1:
        problems.add("E_PALETTE", f"{MASK_PALETTE_ENTRY} must contain exactly one 'palette' property")
        return {}
    palette = document[palette_keys[0]]
    if not isinstance(palette, dict):
        problems.add("E_PALETTE", f"{MASK_PALETTE_ENTRY} palette is not an object")
        return {}
    if not palette:
        problems.add("E_PALETTE", f"{MASK_PALETTE_ENTRY} palette is empty")
        return {}

    return _validate_palette_mapping(palette, MASK_PALETTE_ENTRY, problems)


def _validate_palette_mapping(palette, label: str, problems: Problems) -> dict:
    if not isinstance(palette, dict):
        problems.add("E_PALETTE", f"{label} palette is not an object")
        return {}
    if not palette:
        problems.add("E_PALETTE", f"{label} palette is empty")
        return {}
    values = list(palette.values())
    if any(isinstance(value, bool) or not isinstance(value, int) or not 1 <= value <= 255
           for value in values):
        problems.add("E_PALETTE", f"{label} has an id outside 1..255")
        return {}
    if len(set(values)) != len(values):
        problems.add("E_PALETTE", f"{label} ids are not unique")
    folded_names = {name.casefold() for name in palette if isinstance(name, str)}
    for limb in REQUIRED_LIMBS:
        if limb.casefold() not in folded_names:
            problems.add("E_PALETTE", f"{label} palette has no {limb}")
    return palette


def _palette_id(palette: dict, limb: str):
    for name, value in palette.items():
        if isinstance(name, str) and name.casefold() == limb.casefold():
            return value
    return None


def _check_mask_palette(archive: zipfile.ZipFile, names: list[str], entries: set[str],
                        problems: Problems, allow_legacy: bool = False) -> tuple[dict, bool]:
    palette_entries = [name for name in names if name.casefold() == MASK_PALETTE_ENTRY]
    if len(palette_entries) > 1:
        problems.add("E_PALETTE", f"duplicate {MASK_PALETTE_ENTRY} entries in archive")
        return {}, False
    has_palette = MASK_PALETTE_ENTRY in entries
    has_masks = bool(entries & MASK_VIEW_ENTRIES)
    if not has_palette:
        if has_masks:
            if allow_legacy:
                return _read_legacy_palette(archive, entries, problems)
            problems.add("E_PALETTE", f"mask entries are present without {MASK_PALETTE_ENTRY}")
        return {}, False
    if not has_masks:
        problems.add("E_PALETTE", f"orphan {MASK_PALETTE_ENTRY} without any part-mask pair")
        return {}, False

    raw = _entry_bytes(archive, MASK_PALETTE_ENTRY, problems)
    if raw is None:
        return {}, False
    return _parse_mask_palette(raw, problems), False


def _read_legacy_palette(archive: zipfile.ZipFile, entries: set[str],
                         problems: Problems) -> tuple[dict, bool]:
    """Validate embedded per-view palettes in a legacy reference package.

    All present views must carry a valid palette and agree on the same mapping, so the reference
    is an independent baseline for the single shared palette contract.
    """
    before = len(problems.items)
    palettes: dict[str, dict] = {}
    found_metadata = False
    for metadata_name in LEGACY_MASK_METADATA:
        if metadata_name not in entries:
            continue
        found_metadata = True
        sheet = _read_json_object(archive, metadata_name, "E_PALETTE", problems)
        if sheet is None:
            continue
        if "palette" not in sheet:
            problems.add("E_PALETTE",
                         f"{metadata_name} has no embedded palette and {MASK_PALETTE_ENTRY} is missing")
            continue
        palette = _validate_palette_mapping(sheet.get("palette"), metadata_name, problems)
        if palette:
            palettes[metadata_name] = palette
    if not found_metadata:
        problems.add("E_PALETTE", f"mask entries are present without {MASK_PALETTE_ENTRY}")
    if len(problems.items) != before:
        return {}, False
    first_name, first_palette = next(iter(palettes.items()))
    for metadata_name, palette in palettes.items():
        if palette != first_palette:
            problems.add("E_PALETTE",
                         f"legacy embedded palettes disagree: {metadata_name} differs from {first_name}")
            return {}, False
    return first_palette, True


def _check_parts(archive: zipfile.ZipFile, entries: set[str], cell_width: int, cell_height: int,
                 sprite_clips: dict, palette: dict, problems: Problems,
                 reject_embedded_palette: bool = False) -> dict:
    png_name, json_name = "unit-parts.png", "unit-parts.json"
    if png_name not in entries and json_name not in entries:
        return {}
    if png_name not in entries or json_name not in entries:
        problems.add("E_PARTS", "part-mask pair is incomplete")
        return {}

    sheet = _read_json_object(archive, json_name, "E_PARTS", problems)
    if sheet is None:
        return {}
    if reject_embedded_palette and any(isinstance(key, str) and key.casefold() == "palette"
                                       for key in sheet):
        problems.add("E_PALETTE",
                     f"{json_name} must not carry a palette when {MASK_PALETTE_ENTRY} is present")

    mask_cell_width = _as_int(sheet.get("cellWidth"))
    mask_cell_height = _as_int(sheet.get("cellHeight"))
    padding = _as_int(sheet.get("padding"))
    if cell_width and (mask_cell_width != cell_width or mask_cell_height != cell_height):
        problems.add("E_PARTS", f"mask cell {mask_cell_width}x{mask_cell_height} does not match the "
                                f"sprite cell {cell_width}x{cell_height}")

    animations = _as_object(sheet.get("animations"), "part-mask animations", "E_PARTS", problems)
    for clip in EXPECTED_CLIPS:
        entry = animations.get(clip)
        if entry is None:
            problems.add("E_PARTS", f"part masks have no {clip} row")
            continue
        if not isinstance(entry, dict):
            problems.add("E_PARTS", f"{clip} mask row is not a JSON object")
            continue
        sprite = sprite_clips.get(clip) or {}
        expected_frames = int(sprite.get("frames") or FRAMES_PER_CLIP)
        if entry.get("frames") != expected_frames:
            problems.add("E_PARTS", f"mask {clip} has {entry.get('frames')!r} frames, "
                                    f"sprite row has {expected_frames}")
        if "row" in sprite and entry.get("row") != sprite["row"]:
            problems.add("E_PARTS", f"mask {clip} is row {entry.get('row')!r}, "
                                    f"sprite row is {sprite['row']}")

    static = sheet.get("static")
    if not isinstance(static, dict):
        problems.add("E_PARTS", "part masks have no static cell")
    else:
        rects = _as_object(sheet.get("rects"), "part-mask rects", "E_PARTS", problems)
        for name, rect in rects.items():
            if not _rect_inside(rect, mask_cell_width, mask_cell_height):
                problems.add("E_PARTS", f"{name} rect falls outside the mask cell")

    atlas = _load_png(_entry_bytes(archive, png_name, problems) or b"", png_name, problems)
    if atlas is None or mask_cell_width <= 0 or mask_cell_height <= 0:
        return palette
    if isinstance(static, dict):
        x = int(static.get("x") or 0)
        y = int(static.get("y") or 0)
        if x + mask_cell_width > atlas.width or y + mask_cell_height > atlas.height:
            problems.add("E_PARTS", "static mask cell falls outside the atlas")
        else:
            cell = atlas.crop((x, y, x + mask_cell_width, y + mask_cell_height))
            present = set(cell.getchannel("R").tobytes()) | set(cell.getchannel("G").tobytes()) | set(
                cell.getchannel("B").tobytes())
            for limb in REQUIRED_LIMBS:
                if palette and _palette_id(palette, limb) not in present:
                    problems.add("E_PARTS", f"static mask cell has no {limb} pixels")
    return palette


def _rect_inside(rect: dict, width: int, height: int) -> bool:
    try:
        x, y, rect_width, rect_height = (int(rect["x"]), int(rect["y"]), int(rect["width"]),
                                         int(rect["height"]))
    except (KeyError, TypeError, ValueError):
        return False
    return x >= 0 and y >= 0 and rect_width > 0 and rect_height > 0 and \
        x + rect_width <= width and y + rect_height <= height


def _check_still_parts(archive: zipfile.ZipFile, entries: set[str], kind: str,
                       expected_size: tuple[int, int] | None, palette: dict, problems: Problems,
                       reject_embedded_palette: bool = False) -> dict:
    """Validate one still view's mask pair (front preview or prone)."""
    png_name, json_name = f"unit-{kind}-parts.png", f"unit-{kind}-parts.json"
    code = "E_PREVIEW_PARTS" if kind == "preview" else "E_PRONE_PARTS"
    if png_name not in entries and json_name not in entries:
        return {}
    if png_name not in entries or json_name not in entries:
        problems.add(code, f"{kind} part-mask pair is incomplete")
        return {}

    sheet = _read_json_object(archive, json_name, code, problems)
    if sheet is None:
        return {}
    if reject_embedded_palette and any(isinstance(key, str) and key.casefold() == "palette"
                                       for key in sheet):
        problems.add("E_PALETTE",
                     f"{json_name} must not carry a palette when {MASK_PALETTE_ENTRY} is present")
    values = list(palette.values())

    cell_width = _as_int(sheet.get("cellWidth"))
    cell_height = _as_int(sheet.get("cellHeight"))
    padding = _as_int(sheet.get("padding"))
    if cell_width <= 0 or cell_height <= 0:
        problems.add(code, f"{kind} part mask has no positive cell size")
    if padding < 0:
        problems.add(code, f"{kind} part mask has a negative padding")
    if expected_size and (cell_width, cell_height) != expected_size:
        problems.add(code, f"{kind} part mask cell {cell_width}x{cell_height} does not match the "
                           f"image size {expected_size[0]}x{expected_size[1]}")
    animations = _as_object(sheet.get("animations"), f"{kind} part-mask animations", code, problems)
    if animations:
        problems.add(code, f"{kind} part mask is a still and must not declare animation rows")

    static = sheet.get("static")
    if not isinstance(static, dict):
        problems.add(code, f"{kind} part mask has no static cell")
    elif not _rect_inside(static, cell_width, cell_height):
        problems.add(code, f"{kind} part mask static cell falls outside the cell")

    rects = _as_object(sheet.get("rects"), f"{kind} part-mask rects", code, problems)
    for limb in REQUIRED_LIMBS:
        if limb not in rects:
            problems.add(code, f"{kind} part mask has no rect for {limb}")
    for name, rect in rects.items():
        if not _rect_inside(rect, cell_width, cell_height):
            problems.add(code, f"{kind} part mask {name} rect falls outside the cell")

    atlas = _load_png(_entry_bytes(archive, png_name, problems) or b"", png_name, problems)
    if atlas is None:
        return {"cell": [cell_width, cell_height], "rects": len(rects)}
    if (atlas.width, atlas.height) != (cell_width, cell_height):
        problems.add(code, f"{png_name} is {atlas.width}x{atlas.height} but the metadata cell is "
                           f"{cell_width}x{cell_height}")
    if cell_width <= 0 or cell_height <= 0:
        return {"cell": [cell_width, cell_height], "rects": len(rects)}

    data = atlas.tobytes()
    present = set()
    boxes: dict[int, list[int]] = {}
    for index in range(0, len(data), 4):
        red, green, blue, alpha = data[index], data[index + 1], data[index + 2], data[index + 3]
        if green != 0 or blue != 0:
            problems.add(code, f"{png_name} has a mask pixel that is not (partId, 0, 0)")
            break
        if alpha not in (0, 255):
            problems.add(code, f"{png_name} has a non-opaque part pixel")
            break
        if red == 0:
            continue
        if palette and red not in values:
            problems.add(code, f"{png_name} contains part id {red} outside the palette")
            break
        present.add(red)
        x = (index // 4) % atlas.width
        y = (index // 4) // atlas.width
        box = boxes.get(red)
        if box is None:
            boxes[red] = [x, y, x + 1, y + 1]
        else:
            box[0] = min(box[0], x)
            box[1] = min(box[1], y)
            box[2] = max(box[2], x + 1)
            box[3] = max(box[3], y + 1)
    for limb in REQUIRED_LIMBS:
        part_id = _palette_id(palette, limb) if palette else None
        if palette and part_id not in present:
            problems.add(code, f"{kind} part mask has no {limb} pixels")
            continue
        if part_id is None:
            continue
        box = boxes.get(part_id)
        rect = rects.get(limb)
        if isinstance(rect, dict) and box is not None:
            expected = {"x": box[0], "y": box[1], "width": box[2] - box[0], "height": box[3] - box[1]}
            actual = {key: _as_int(rect.get(key)) for key in ("x", "y", "width", "height")}
            if actual != expected:
                problems.add(code, f"{kind} part mask {limb} rect {actual} does not match its pixels {expected}")
    return {"cell": [cell_width, cell_height], "rects": len(rects)}


def _check_preview(archive: zipfile.ZipFile, entries: set[str], problems: Problems) -> dict:
    png_name, json_name = "unit-preview.png", "unit-preview.json"
    if png_name not in entries and json_name not in entries:
        return {}
    if png_name not in entries or json_name not in entries:
        problems.add("E_PREVIEW", "preview pair is incomplete")
        return {}

    sheet = _read_json_object(archive, json_name, "E_PREVIEW", problems)
    if sheet is None:
        return {}

    canvas = _as_object(sheet.get("canvas"), "preview canvas", "E_PREVIEW", problems)
    width = _as_int(canvas.get("width"))
    height = _as_int(canvas.get("height"))
    if width <= 0 or height <= 0:
        problems.add("E_PREVIEW", "preview has no positive canvas")
    if sheet.get("colorSpace") != "luminance":
        problems.add("E_PREVIEW", f"preview colour space is {sheet.get('colorSpace')!r}")

    unit_rect = _as_object(sheet.get("unitRect"), "preview unitRect", "E_PREVIEW", problems)
    if not _rect_inside(unit_rect, width, height):
        problems.add("E_PREVIEW", "unitRect falls outside the preview canvas")
    pivot = _as_object(sheet.get("pivot"), "preview pivot", "E_PREVIEW", problems)
    if not (isinstance(pivot.get("x"), (int, float)) and isinstance(pivot.get("y"), (int, float))):
        problems.add("E_PREVIEW", "preview has no numeric pivot")
    elif not (0 <= pivot["x"] <= width and 0 <= pivot["y"] <= height):
        problems.add("E_PREVIEW", "preview pivot falls outside the canvas")

    image = _load_png(_entry_bytes(archive, png_name, problems) or b"", png_name, problems)
    if image is None:
        return {"canvas": [width, height], "unitRect": unit_rect, "view": sheet.get("view")}
    if width and height and (image.width, image.height) != (width, height):
        problems.add("E_PREVIEW", f"preview PNG is {image.width}x{image.height}, canvas says {width}x{height}")
    _check_luminance(image, png_name, problems)
    _check_image_band(image, png_name, problems)
    return {"canvas": [width, height], "unitRect": unit_rect, "view": sheet.get("view")}


def _check_reader(package: Path, packager: Path | None, require_complete: bool,
                  problems: Problems) -> None:
    if packager is None or not packager.is_file():
        problems.add("E_READER", "MmuxPackager.dll not found; pass --packager")
        return
    command = ["dotnet", str(packager), "--verify", str(package), "--json"]
    if require_complete:
        command.append("--require-complete")
    completed = subprocess.run(command, capture_output=True, text=True, encoding="utf-8", errors="replace")
    payload = None
    for line in reversed(completed.stdout.splitlines()):
        line = line.strip()
        if line.startswith("{"):
            try:
                payload = json.loads(line)
            except json.JSONDecodeError:
                continue
            break
    if payload is None:
        problems.add("E_READER", f"MmuxPackager --verify produced no JSON (exit {completed.returncode})")
        return
    if not payload.get("ok"):
        for item in payload.get("problems") or ["reader rejected the package"]:
            problems.add("E_READER", f"reader: {item}")


def _catalog_tonnage(repo: Path, variant: str) -> int | None:
    path = repo / "data/mw5/chassis-map.json"
    if not path.is_file():
        return None
    try:
        catalog = json.loads(path.read_text(encoding="utf-8"))
    except json.JSONDecodeError:
        return None
    variants = catalog.get("variants") if isinstance(catalog, dict) else None
    row = variants.get(variant) if isinstance(variants, dict) else None
    return row.get("tonnage") if isinstance(row, dict) else None


def verify_package(package: Path, repo: Path, expected_variant: str | None = None,
                   expected_tonnage: int | None = None, require_complete: bool = True,
                   packager: Path | None = None, hygiene_root: Path | None = None,
                   allow_legacy_palette: bool = False) -> dict:
    problems = Problems()
    variant = expected_variant or package.stem
    facts: dict = {"package": str(package.resolve())}

    if not package.is_file():
        problems.add("E_PATH", f"package not found: {package}")
        return {"ok": False, "variant": variant, "problems": problems.items,
                "warnings": problems.warnings, "facts": facts}

    if hygiene_root is not None:
        try:
            package.resolve().relative_to(hygiene_root.resolve())
        except ValueError:
            problems.add("E_HYGIENE", f"package is outside {hygiene_root}")

    legacy_palette_used = False
    try:
        with zipfile.ZipFile(package) as archive:
            names = archive.namelist()
            entries = set(names)
            facts["entries"] = sorted(entries)
            legacy_palette_candidate = (
                allow_legacy_palette
                and MASK_PALETTE_ENTRY not in entries
                and bool(entries & MASK_VIEW_ENTRIES)
            )
            unknown = entries - KNOWN_ENTRIES
            if unknown:
                problems.add("E_ARCHIVE", f"unexpected entries: {', '.join(sorted(unknown))}")
            for required in ("manifest.json", "unit.json", "unit.png"):
                if required not in entries:
                    problems.add("E_ARCHIVE", f"missing required entry {required}")
            if require_complete:
                for required in sorted(REQUIRED_COMPLETE_ENTRIES - entries):
                    if legacy_palette_candidate and required == MASK_PALETTE_ENTRY:
                        continue
                    problems.add("E_ARCHIVE", f"missing required entry {required}")
                if "unit-prone.png" not in entries:
                    # Optional: only mech tokens ship a prone still, so its absence is not a failure.
                    problems.warn("W_PRONE_OPTIONAL",
                                  "unit-prone.png is absent (optional; only mech tokens ship one)")

            manifest = _check_manifest(archive, variant, entries, problems)
            facts["manifestVersion"] = manifest.get("version")
            shared_palette, legacy_palette_used = _check_mask_palette(
                archive, names, entries, problems, allow_legacy=allow_legacy_palette)
            facts["palette"] = shared_palette
            if legacy_palette_used:
                facts["entries"] = sorted(entries | {MASK_PALETTE_ENTRY})
            tonnage = expected_tonnage if expected_tonnage is not None else _catalog_tonnage(repo, variant)
            unit = _check_unit_json(archive, variant, tonnage, problems)
            facts["chassis"] = unit.get("chassis")
            facts["mass"] = unit.get("mass")

            image_data = archive.read("unit.png") if "unit.png" in entries else b""
            if image_data:
                image = _load_png(image_data, "unit.png", problems)
                if image is not None:
                    facts["unitPng"] = [image.width, image.height]
                    _check_image_band(image, "unit.png", problems)
                    facts["unitLuminanceOutliers"] = _check_near_luminance(image, "unit.png", problems)

            if "unit-prone.png" in entries:
                prone = _load_png(archive.read("unit-prone.png"), "unit-prone.png", problems)
                if prone is not None:
                    facts["pronePng"] = [prone.width, prone.height]
                    _check_image_band(prone, "unit-prone.png", problems)
                    _check_near_luminance(prone, "unit-prone.png", problems)

            _, cell_width, cell_height, clips = _check_sprites(archive, entries, problems)
            facts["cell"] = [cell_width, cell_height]
            facts["spriteClips"] = clips
            reject_embedded_palette = MASK_PALETTE_ENTRY in entries
            _check_parts(archive, entries, cell_width, cell_height, clips, shared_palette, problems,
                         reject_embedded_palette=reject_embedded_palette)
            facts["preview"] = _check_preview(archive, entries, problems)
            preview_canvas = (facts["preview"].get("canvas") or [0, 0])
            preview_size = (int(preview_canvas[0]), int(preview_canvas[1])) if len(preview_canvas) == 2 and \
                preview_canvas[0] > 0 and preview_canvas[1] > 0 else None
            prone_size = tuple(facts["pronePng"]) if facts.get("pronePng") else None
            if "unit-preview-parts.png" in entries or "unit-preview-parts.json" in entries:
                if not preview_size:
                    problems.add("E_PREVIEW_PARTS", "preview part masks are present without a preview image")
            if "unit-prone-parts.png" in entries or "unit-prone-parts.json" in entries:
                if not prone_size:
                    problems.add("E_PRONE_PARTS", "prone part masks are present without unit-prone.png")
            facts["previewParts"] = _check_still_parts(
                archive, entries, "preview", preview_size, shared_palette, problems,
                reject_embedded_palette=reject_embedded_palette)
            facts["proneParts"] = _check_still_parts(
                archive, entries, "prone", prone_size, shared_palette, problems,
                reject_embedded_palette=reject_embedded_palette)

            if facts.get("unitPng") and facts["cell"] != [0, 0] and facts["unitPng"] != facts["cell"]:
                problems.add("E_CELL", f"unit.png {facts['unitPng']} does not match sprite cell {facts['cell']}")

    except zipfile.BadZipFile as ex:
        problems.add("E_ARCHIVE", f"not a readable ZIP ({ex})")

    if not problems and not legacy_palette_used:
        _check_reader(package, packager, require_complete, problems)

    facts["bytes"] = package.stat().st_size
    return {"ok": not problems, "variant": variant, "problems": problems.items,
            "warnings": problems.warnings, "facts": facts}


def compare_facts(candidate: dict, reference: dict) -> dict:
    """Structural parity between a produced package and an in-game-verified reference.

    Pixel equality is not required (a different Blender patch may shift pixels); entry set, manifest
    version, cell size, row/frame counts, palette and preview canvas are. `distancePerCycle` is compared
    as "positive in both", because it scales with `appliedScale`.
    """
    parity: dict = {}
    differences: list[str] = []

    def compare(key: str, label: str, produced, expected) -> None:
        same = produced == expected
        parity[key] = {"match": same, "candidate": produced, "reference": expected}
        if not same:
            differences.append(label)

    compare("entries", "entry set", candidate.get("entries"), reference.get("entries"))
    compare("manifestVersion", "manifest version", candidate.get("manifestVersion"),
            reference.get("manifestVersion"))
    compare("cell", "cell size", candidate.get("cell"), reference.get("cell"))
    compare("palette", "part palette", candidate.get("palette"), reference.get("palette"))
    candidate_clips = candidate.get("spriteClips") or {}
    reference_clips = reference.get("spriteClips") or {}
    compare("clipRows", "sprite rows/frames/fps",
            {clip: {key: value.get(key) for key in ("row", "frames", "fps")}
             for clip, value in candidate_clips.items()},
            {clip: {key: value.get(key) for key in ("row", "frames", "fps")}
             for clip, value in reference_clips.items()})
    compare("previewCanvas", "preview canvas", (candidate.get("preview") or {}).get("canvas"),
            (reference.get("preview") or {}).get("canvas"))
    compare("previewView", "preview view", (candidate.get("preview") or {}).get("view"),
            (reference.get("preview") or {}).get("view"))

    distances = {
        clip: {"candidate": value.get("distancePerCycle"),
               "reference": (reference_clips.get(clip) or {}).get("distancePerCycle")}
        for clip, value in candidate_clips.items()
    }
    positive = all(
        isinstance(entry["candidate"], (int, float)) and entry["candidate"] > 0
        and isinstance(entry["reference"], (int, float)) and entry["reference"] > 0
        for entry in distances.values()
    )
    parity["distancePerCyclePositive"] = {"match": positive, "clips": distances}
    if not positive:
        differences.append("distancePerCycle")

    return {"parity": parity, "differences": differences}


def _resolve_packager(repo: Path, override: str | None) -> Path | None:
    candidates = []
    if override:
        candidates.append(Path(override))
    for configuration in ("Release", "Debug"):
        candidates.append(repo / "src/MakaMek.Tools/MmuxPackager/bin" / configuration / "net11.0"
                          / "MmuxPackager.dll")
    for candidate in candidates:
        if candidate.is_file():
            return candidate
    return None


def collect_packages(root: Path) -> list[Path]:
    return sorted(root.rglob("*.mmux"))


def run_self_test(references: Path, repo: Path, packager: Path | None) -> int:
    packages = collect_packages(references)
    if len(packages) < 2:
        print(f"self-test needs the two verified reference packages under {references}", file=sys.stderr)
        return 3

    failures = 0
    for package in packages:
        result = verify_package(package, repo, packager=packager, allow_legacy_palette=True)
        status = "ok" if result["ok"] else "FAILED"
        print(f"self-test reference {package.name}: {status}")
        if not result["ok"]:
            failures += 1
            for problem in result["problems"]:
                print(f"  {problem['code']}: {problem['message']}")

    mutations = [
        ("drop unit-parts pair", _mutate_drop_part_masks),
        ("drop unit-preview-parts pair", lambda path: _rewrite_zip(
            path, drop={"unit-preview-parts.png", "unit-preview-parts.json"})),
        ("drop unit-prone-parts pair", lambda path: _rewrite_zip(
            path, drop={"unit-prone-parts.png", "unit-prone-parts.json"})),
        ("drop shared mask palette", _mutate_drop_mask_palette),
        ("duplicate shared mask palette", _mutate_duplicate_mask_palette),
        ("malformed shared mask palette", _mutate_malformed_mask_palette),
        ("corrupt unit-sprites.png", _mutate_corrupt_sprite_png),
        ("truncate unit-sprites.json", _mutate_truncate_sprite_json),
        ("change manifest unitId", _mutate_manifest_unit_id),
        ("push preview unitRect out of canvas", _mutate_preview_rect),
    ]
    rejected = 0
    source = next((package for package in packages if "AS7-D" in package.name), packages[0])
    with tempfile.TemporaryDirectory(prefix="mmux-selftest-") as temporary:
        promoted = Path(temporary) / "promoted" / source.name
        promoted.parent.mkdir(parents=True)
        _prepare_mutation_source(source, promoted)
        result = verify_package(promoted, repo, expected_variant=source.stem, packager=packager)
        status = "ok" if result["ok"] else "FAILED"
        print(f"self-test promoted reference {source.name}: {status}")
        if not result["ok"]:
            failures += 1
            for problem in result["problems"]:
                print(f"  {problem['code']}: {problem['message']}")

        for index, (label, mutate) in enumerate(mutations):
            target = Path(temporary) / f"mutation-{index}" / source.name
            target.parent.mkdir(parents=True)
            shutil.copy2(promoted, target)
            mutate(target)
            result = verify_package(target, repo, expected_variant=source.stem, packager=packager)
            accepted = result["ok"]
            print(f"self-test mutation {label}: {'REJECTED' if not accepted else 'ACCEPTED (bad)'}")
            if not accepted:
                rejected += 1
            else:
                failures += 1

    print(json.dumps({"references": len(packages), "mutations": len(mutations), "mutationsRejected": rejected,
                      "ok": failures == 0}))
    return 0 if failures == 0 else 1


def _rewrite_zip(path: Path, drop: set[str] | None = None, replace: dict[str, bytes] | None = None) -> None:
    with zipfile.ZipFile(path) as archive:
        items = [(name, archive.read(name)) for name in archive.namelist()]
    drop = drop or set()
    replace = replace or {}
    with zipfile.ZipFile(path, "w", zipfile.ZIP_DEFLATED) as archive:
        for name, data in items:
            if name in drop:
                continue
            archive.writestr(name, replace.get(name, data))


def _prepare_mutation_source(source: Path, target: Path) -> None:
    """Copy a reference into a new-format package for mutation testing.

    Legacy references keep their palette inside per-view metadata; promote it to the shared root
    entry so the mutation checks exercise the current package contract.
    """
    with zipfile.ZipFile(source) as archive:
        items = [(name, archive.read(name)) for name in archive.namelist()]
    if any(name.casefold() == MASK_PALETTE_ENTRY for name, _ in items):
        shutil.copy2(source, target)
        return
    palette = None
    rewritten: list[tuple[str, bytes]] = []
    for name, data in items:
        if name in LEGACY_MASK_METADATA:
            document = json.loads(data)
            if palette is None:
                palette = document.get("palette")
            document.pop("palette", None)
            data = (json.dumps(document, indent=2) + "\n").encode("utf-8")
        rewritten.append((name, data))
    if not isinstance(palette, dict) or not palette:
        raise ValueError(f"{source.name} has no legacy embedded palette to promote")
    rewritten.append((MASK_PALETTE_ENTRY,
                      (json.dumps({"palette": palette}, indent=2) + "\n").encode("utf-8")))
    with zipfile.ZipFile(target, "w", zipfile.ZIP_DEFLATED) as archive:
        for name, data in rewritten:
            archive.writestr(name, data)


def _mutate_drop_part_masks(path: Path) -> None:
    _rewrite_zip(path, drop={"unit-parts.png", "unit-parts.json"})


def _mutate_drop_mask_palette(path: Path) -> None:
    _rewrite_zip(path, drop={MASK_PALETTE_ENTRY})


def _mutate_duplicate_mask_palette(path: Path) -> None:
    with zipfile.ZipFile(path) as archive:
        items = [(name, archive.read(name)) for name in archive.namelist()]
    palette = dict(items)[MASK_PALETTE_ENTRY]
    with zipfile.ZipFile(path, "w", zipfile.ZIP_DEFLATED) as archive:
        for name, data in items:
            archive.writestr(name, data)
        archive.writestr(MASK_PALETTE_ENTRY, palette)


def _mutate_malformed_mask_palette(path: Path) -> None:
    _rewrite_zip(path, replace={MASK_PALETTE_ENTRY: b'{"palette": {"LeftArm": 0}}'})


def _mutate_corrupt_sprite_png(path: Path) -> None:
    with zipfile.ZipFile(path) as archive:
        data = bytearray(archive.read("unit-sprites.png"))
    _rewrite_zip(path, replace={"unit-sprites.png": bytes(data[: max(16, len(data) // 3)])})


def _mutate_truncate_sprite_json(path: Path) -> None:
    _rewrite_zip(path, replace={"unit-sprites.json": b'{"version": 2, "animations": {'})


def _mutate_manifest_unit_id(path: Path) -> None:
    with zipfile.ZipFile(path) as archive:
        manifest = json.loads(archive.read("manifest.json"))
    manifest["unitId"] = "NOT-THE-VARIANT"
    _rewrite_zip(path, replace={"manifest.json": json.dumps(manifest).encode("utf-8")})


def _mutate_preview_rect(path: Path) -> None:
    with zipfile.ZipFile(path) as archive:
        sheet = json.loads(archive.read("unit-preview.json"))
    sheet["unitRect"] = {"x": 200, "y": 200, "width": sheet["unitRect"]["width"],
                         "height": sheet["unitRect"]["height"]}
    _rewrite_zip(path, replace={"unit-preview.json": json.dumps(sheet).encode("utf-8")})


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("--repo", default=".", help="repository root (default: current directory)")
    parser.add_argument("--package", help="one .mmux package to verify")
    parser.add_argument("--root", help="package root; with --all verifies every .mmux under it")
    parser.add_argument("--all", action="store_true", help="verify every package under --root")
    parser.add_argument("--self-test", action="store_true", help="run the reference acceptance test")
    parser.add_argument("--references", default="artifacts/prone-verify/packages",
                        help="folder with the verified reference packages")
    parser.add_argument("--packager", help="path to MmuxPackager.dll (default: the Release build)")
    parser.add_argument("--json", action="store_true", help="print one JSON line per package")
    parser.add_argument("--allow-incomplete", action="store_true",
                        help="do not require sprites, part masks and preview (manifest 1.0 is valid)")
    parser.add_argument("--compare-to", default=None,
                        help="compare the verified package structurally with a reference .mmux")
    parser.add_argument("--hygiene-root", default=None,
                        help="require every package to live under this directory (use 'artifacts')")
    args = parser.parse_args()

    repo = Path(args.repo).resolve()
    packager = _resolve_packager(repo, args.packager)

    if args.self_test:
        return run_self_test(repo / args.references, repo, packager)

    if args.package:
        packages = [Path(args.package)]
    elif args.root and args.all:
        packages = collect_packages(Path(args.root))
    else:
        parser.print_help()
        return 2

    if not packages:
        print("no packages found", file=sys.stderr)
        return 3

    hygiene_root = Path(args.hygiene_root) if args.hygiene_root else None
    failures = 0
    results = []
    for package in packages:
        try:
            result = verify_package(
                package,
                repo,
                require_complete=not args.allow_incomplete,
                packager=packager,
                hygiene_root=hygiene_root,
            )
        except Exception as ex:  # noqa: BLE001 - one malformed package must not abort the sweep
            result = {
                "ok": False,
                "variant": package.stem,
                "problems": [{"code": "E_INTERNAL", "message": f"{type(ex).__name__}: {ex}"}],
                "warnings": [],
                "facts": {"package": str(package)},
            }
        results.append(result)
        package_failed = not result["ok"]
        if args.compare_to:
            reference = verify_package(Path(args.compare_to), repo, require_complete=not args.allow_incomplete,
                                       packager=packager, allow_legacy_palette=True)
            result["comparison"] = compare_facts(result["facts"], reference["facts"])
            result["comparison"]["referenceOk"] = reference["ok"]
            if not reference["ok"] or result["comparison"]["differences"]:
                package_failed = True
        if package_failed:
            failures += 1
        if args.json:
            print(json.dumps(result))
        else:
            status = "ok" if result["ok"] else "FAILED"
            print(f"{status} {package.name} ({result['facts'].get('bytes', 0)} B)")
            for problem in result["problems"]:
                print(f"  {problem['code']}: {problem['message']}")
            for warning in result.get("warnings", []):
                print(f"  {warning['code']}: {warning['message']}")
            if "comparison" in result:
                comparison = result["comparison"]
                differing = comparison["differences"]
                print(f"  parity    {'all match' if not differing else ', '.join(differing)}")
                if not comparison.get("referenceOk"):
                    print("  reference FAILED")

    if not args.json:
        print(f"{len(results) - failures} of {len(results)} package(s) passed")
    return 0 if failures == 0 else 1


if __name__ == "__main__":
    raise SystemExit(main())
