"""Automated validation for generated MMTX terrain packages."""

from __future__ import annotations

from dataclasses import dataclass, field
import io
import json
import math
from pathlib import Path
import re
import zipfile

from PIL import Image, ImageDraw, ImageFilter

from .geometry import (
    CANONICAL_MASKS,
    CENTER,
    HEIGHT,
    WIDTH,
    active_directions,
    bleed_mask_bytes,
    edge_distance,
    edge_endpoints,
    edge_frame,
    hex_mask,
    hex_mask_bytes,
    is_inside_hex,
    mask_name,
    pixel_center,
)
from .manifest import find_duplicate_manifest_fields, find_manifest_fields

EDGE_OVERDRAW_PIXELS = 3
TILE_BLEED_PIXELS = 2
WATER_PROFILE_SAMPLES = 50
WATER_PROFILE_INSET = 1.0
WATER_PROFILE_TOLERANCE = 1
# Shore bands crossing a seam: a sub-pixel shift of the steep wet-edge gradient on slanted edges
# is tolerated, a visibly different band is not.
WATER_COLOR_MAX_DIFF = 48.0
WATER_COLOR_MEAN_DIFF = 6.0
ROAD_SPILL_OFFSET = 21.0
ROAD_PROFILE_INSET = 1.4
ROAD_PROFILE_STEP = 0.5
ROAD_PROFILE_MEAN_DIFF = 12.0

SEMVER_RE = re.compile(r"^\d+\.\d+\.\d+(?:[-+][0-9A-Za-z.-]+)?$")
ID_RE = re.compile(r"^[a-z0-9][a-z0-9._-]*$")
LABELS_COLOR_RE = re.compile(r"^#[0-9A-Fa-f]{6}\Z")
BASE_RE = re.compile(r"^base(?:-([1-9]\d*))?\.png\Z")
# Native MegaMek hex art size; overlays at this size are imported verbatim from existing packages.
IMPORTED_OVERLAY_SIZE = (84, 72)
IMPORTED_OVERLAY_TOLERANCE = 1
IMPORTED_OVERLAY_ASPECT_TOLERANCE = 0.02
OVERLAY_RE = re.compile(r"^terrains/([a-z0-9]+)(?:-([1-9]\d*))?\.png\Z")
BITMASK_RE = re.compile(r"^terrains/(water|road)/([01]{6})\.png\Z")
EDGE_RE = re.compile(r"^edges/(top|bottom)-([0-5])(?:-([1-9]\d*))?\.png\Z")
REQUIRED_OVERLAYS = ("lightwoods", "heavywoods", "rough", "rubble")
SUPPORTED_TERRAIN_NAMES = (
    "clear",
    "lightwoods",
    "heavywoods",
    "rough",
    "water",
    "road",
    "pavement",
    "bridge",
    "rubble",
)
ROAD_TERRAIN_NAMES = ("road", "pavement", "bridge")
GRASSLANDS_ID = "makamek.biomes.grasslands"


@dataclass
class ValidationReport:
    package: str
    errors: list[str] = field(default_factory=list)
    warnings: list[str] = field(default_factory=list)
    checks: dict[str, object] = field(default_factory=dict)

    @property
    def ok(self) -> bool:
        return not self.errors

    def error(self, message: str) -> None:
        self.errors.append(message)

    def warn(self, message: str) -> None:
        self.warnings.append(message)


def load_package_files(package_path: Path) -> dict[str, bytes]:
    if package_path.is_dir():
        files: dict[str, bytes] = {}
        for path in sorted(package_path.rglob("*")):
            if path.is_file():
                files[path.relative_to(package_path).as_posix()] = path.read_bytes()
        return files
    if not package_path.is_file():
        raise FileNotFoundError(f"Package not found: {package_path}")
    files = {}
    with zipfile.ZipFile(package_path, "r") as archive:
        for info in archive.infolist():
            if info.is_dir():
                continue
            name = info.filename
            if name.startswith("/") or ".." in Path(name).parts:
                raise ValueError(f"Unsafe archive entry: {name}")
            if name in files:
                raise ValueError(f"Duplicate archive entry: {name}")
            files[name] = archive.read(info)
    return files


def validate_package(package_path: Path) -> ValidationReport:
    report = ValidationReport(package=str(package_path))
    files = load_package_files(package_path)

    _validate_manifest(files, report)
    supported = _read_supported_terrains(files)
    categories = _classify_entries(files, report)
    images = _load_and_validate_pngs(files, report)

    base_variants = categories["base"]
    if 0 not in base_variants:
        report.error("base.png (variant 0) is missing")
    if len(base_variants) < 2:
        report.error("expected base.png plus at least one numbered base variant")

    overlays = categories["overlays"]
    required_overlays = (
        REQUIRED_OVERLAYS
        if supported is None
        else tuple(category for category in REQUIRED_OVERLAYS if category in supported)
    )
    for category in required_overlays:
        variants = overlays.get(category, {})
        if len(variants) < 3:
            report.error(f"overlay {category!r} needs at least 3 variants, found {len(variants)}")
    if supported is not None:
        for category in sorted(overlays):
            if category not in required_overlays:
                report.error(f"overlay {category!r} is not declared in supportedTerrains")

    bitmasks = categories["bitmasks"]
    expected_masks = {mask_name(mask) for mask in CANONICAL_MASKS}
    required_bitmask_kinds = {"water", "road"} if supported is None else set()
    if supported is not None:
        if "water" in supported:
            required_bitmask_kinds.add("water")
        if any(name in supported for name in ROAD_TERRAIN_NAMES):
            required_bitmask_kinds.add("road")
    for kind in ("water", "road"):
        found = set(bitmasks[kind])
        if kind in required_bitmask_kinds:
            missing = sorted(expected_masks - found)
            if missing:
                report.error(f"terrains/{kind} is missing canonical masks: {', '.join(missing)}")
        elif found:
            report.error(f"terrains/{kind} is not declared in supportedTerrains")
        extra = sorted(found - expected_masks)
        if extra:
            report.error(f"terrains/{kind} contains non-canonical masks: {', '.join(extra)}")

    edges = categories["edges"]
    for edge_type in ("top", "bottom"):
        for direction in range(6):
            if 0 not in edges.get((edge_type, direction), {}):
                report.error(f"edges/{edge_type}-{direction}.png is missing")

    _validate_base_and_overlays(images, base_variants, overlays, report)
    _validate_bitmask_tiles(images, bitmasks, report)
    _validate_edges(images, edges, report)

    report.checks["fileCount"] = len(files)
    report.checks["baseVariants"] = sorted(base_variants)
    report.checks["overlays"] = {name: sorted(variants) for name, variants in sorted(overlays.items())}
    report.checks["waterMasks"] = len(bitmasks["water"])
    report.checks["roadMasks"] = len(bitmasks["road"])
    report.checks["edgeFiles"] = sum(len(variants) for variants in edges.values())
    if supported is not None:
        report.checks["supportedTerrains"] = sorted(supported)
    return report


def _validate_manifest(files: dict[str, bytes], report: ValidationReport) -> None:
    raw = files.get("manifest.json")
    if raw is None:
        report.error("manifest.json is missing")
        return
    try:
        manifest = json.loads(raw.decode("utf-8"))
    except Exception as exc:  # noqa: BLE001 - report the parse failure
        report.error(f"manifest.json is not valid JSON: {exc}")
        return
    if not isinstance(manifest, dict):
        report.error("manifest.json must be a JSON object")
        return
    for keys in find_duplicate_manifest_fields(manifest):
        report.error(
            f"manifest.json declares conflicting case variants for field {keys[0]!r}: "
            f"{', '.join(repr(key) for key in keys)}"
        )
    for key in ("id", "name", "version", "requiredMakaMekVersion", "description", "author", "provenance"):
        matches = find_manifest_fields(manifest, key)
        if len(matches) != 1:
            if not matches:
                report.error(f"manifest.json field {key!r} must be a non-empty string")
            continue
        value = matches[0][1]
        if not isinstance(value, str) or not value.strip():
            report.error(f"manifest.json field {key!r} must be a non-empty string")
    version_matches = find_manifest_fields(manifest, "version")
    version = version_matches[0][1] if len(version_matches) == 1 else None
    if isinstance(version, str) and not SEMVER_RE.match(version):
        report.error(f"manifest.json version {version!r} is not semver")
    id_matches = find_manifest_fields(manifest, "id")
    identifier = id_matches[0][1] if len(id_matches) == 1 else None
    if isinstance(identifier, str) and not ID_RE.match(identifier):
        report.error(f"manifest.json id {identifier!r} has invalid characters")
    for key, labels_color in manifest.items():
        if not isinstance(key, str) or key.lower() != "labelscolor":
            continue
        if not isinstance(labels_color, str) or not LABELS_COLOR_RE.match(labels_color):
            report.error(
                f"manifest.json {key} {labels_color!r} must be an opaque #RRGGBB string"
            )
    for key, preview_colors in manifest.items():
        if not isinstance(key, str) or key.lower() != "previewcolors":
            continue
        if not isinstance(preview_colors, dict):
            report.error(f"manifest.json {key} must be a JSON object")
            continue
        for color_key, color in preview_colors.items():
            if not isinstance(color, str) or not LABELS_COLOR_RE.match(color):
                report.error(
                    f"manifest.json {key}.{color_key} {color!r} must be an opaque #RRGGBB string"
                )
    for key, supported in manifest.items():
        if not isinstance(key, str) or key.lower() != "supportedterrains":
            continue
        parsed = _validate_supported_terrains(supported, key, report)
        if parsed is not None:
            if identifier == GRASSLANDS_ID and parsed != set(SUPPORTED_TERRAIN_NAMES):
                report.error(
                    f"manifest.json {key} must not restrict reserved universal biome {GRASSLANDS_ID!r}"
                )
            if "clear" not in parsed:
                report.error(f"manifest.json {key} must include 'clear'")
    report.checks["manifest"] = manifest


def _validate_supported_terrains(value, key: str, report: ValidationReport) -> set[str] | None:
    if not isinstance(value, list):
        report.error(f"manifest.json {key} must be a non-empty array of terrain identifiers")
        return None
    if not value:
        report.error(f"manifest.json {key} must not be empty")
        return None
    valid = True
    seen: set[str] = set()
    for item in value:
        if not isinstance(item, str) or item not in SUPPORTED_TERRAIN_NAMES:
            report.error(
                f"manifest.json {key} contains unknown terrain identifier {item!r}; "
                f"expected one of {', '.join(SUPPORTED_TERRAIN_NAMES)}"
            )
            valid = False
            continue
        if item in seen:
            report.error(f"manifest.json {key} contains duplicate terrain identifier {item!r}")
            valid = False
            continue
        seen.add(item)
    return seen if valid else None


def _read_supported_terrains(files: dict[str, bytes]) -> set[str] | None:
    raw = files.get("manifest.json")
    if raw is None:
        return None
    try:
        manifest = json.loads(raw.decode("utf-8"))
    except Exception:  # noqa: BLE001 - manifest validation reports the parse failure
        return None
    if not isinstance(manifest, dict):
        return None
    matches = find_manifest_fields(manifest, "supportedTerrains")
    if not matches:
        return None
    value = matches[0][1]
    if not isinstance(value, list) or not value:
        return None
    if any(not isinstance(item, str) or item not in SUPPORTED_TERRAIN_NAMES for item in value):
        return None
    if len(set(value)) != len(value):
        return None
    return set(value)


def _classify_entries(files: dict[str, bytes], report: ValidationReport) -> dict:
    categories = {
        "base": {},
        "overlays": {},
        "bitmasks": {"water": {}, "road": {}},
        "edges": {},
    }
    for name in sorted(files):
        if name == "manifest.json":
            continue
        match = BASE_RE.match(name)
        if match:
            variant = int(match.group(1) or 0)
            categories["base"][variant] = name
            continue
        match = BITMASK_RE.match(name)
        if match:
            kind, mask = match.groups()
            categories["bitmasks"][kind][mask] = name
            continue
        match = OVERLAY_RE.match(name)
        if match:
            category = match.group(1)
            variant = int(match.group(2) or 0)
            categories["overlays"].setdefault(category, {})[variant] = name
            continue
        match = EDGE_RE.match(name)
        if match:
            edge_type, direction, variant = match.groups()
            key = (edge_type, int(direction))
            categories["edges"].setdefault(key, {})[int(variant or 0)] = name
            continue
        report.error(f"unexpected entry with non-canonical name: {name}")
    return categories


def _png_size(data: bytes) -> tuple[int, int]:
    return int.from_bytes(data[16:20], "big"), int.from_bytes(data[20:24], "big")


def _is_imported_overlay(name: str, data: bytes) -> bool:
    """Overlay tiles imported from MegaMek-derived packages keep the native 84x72 art, either
    verbatim (original size and PNG colour type) or centred on a larger transparent canvas with the
    same aspect ratio (``scale`` < 1); the engine scales every tile into the hex rect."""
    if not OVERLAY_RE.match(name) or len(data) < 24:
        return False
    width, height = _png_size(data)
    if (width, height) == (WIDTH, HEIGHT):
        return False
    native_width, native_height = IMPORTED_OVERLAY_SIZE
    if width < native_width or height < native_height:
        return False
    return abs(width / height - native_width / native_height) <= IMPORTED_OVERLAY_ASPECT_TOLERANCE


def _parse_png_header(name: str, data: bytes, report: ValidationReport) -> Image.Image | None:
    if len(data) < 33 or data[:8] != b"\x89PNG\r\n\x1a\n":
        report.error(f"{name}: not a PNG file")
        return None
    chunk_type = data[12:16]
    if chunk_type != b"IHDR":
        report.error(f"{name}: missing IHDR chunk")
        return None
    width = int.from_bytes(data[16:20], "big")
    height = int.from_bytes(data[20:24], "big")
    bit_depth = data[24]
    color_type = data[25]
    imported = _is_imported_overlay(name, data)
    expected_size = _png_size(data) if imported else (WIDTH, HEIGHT)
    if (width, height) != expected_size:
        report.error(f"{name}: expected {WIDTH}x{HEIGHT}, got {width}x{height}")
    if imported:
        if bit_depth != 8 or color_type not in (3, 6):
            report.error(f"{name}: imported overlay must be an 8-bit RGBA or palette PNG")
    elif bit_depth != 8 or color_type != 6:
        report.error(f"{name}: expected 8-bit RGBA PNG (bit depth {bit_depth}, colour type {color_type})")
    try:
        with Image.open(io.BytesIO(data)) as probe:
            probe.verify()
        image = Image.open(io.BytesIO(data))
        image.load()
    except Exception as exc:  # noqa: BLE001
        report.error(f"{name}: invalid PNG data: {exc}")
        return None
    if image.mode != "RGBA" and not imported:
        report.error(f"{name}: expected RGBA mode, got {image.mode}")
    if image.size != expected_size:
        report.error(f"{name}: decoded size mismatch {image.size}")
    return image.convert("RGBA")


def _load_and_validate_pngs(files: dict[str, bytes], report: ValidationReport) -> dict[str, Image.Image]:
    images: dict[str, Image.Image] = {}
    mask = hex_mask_bytes()
    expanded_mask = hex_mask().filter(ImageFilter.MaxFilter(EDGE_OVERDRAW_PIXELS * 2 + 1)).tobytes()
    tile_bleed_mask = bleed_mask_bytes(TILE_BLEED_PIXELS)
    for name, data in sorted(files.items()):
        if not name.endswith(".png"):
            continue
        image = _parse_png_header(name, data, report)
        if image is not None and _is_imported_overlay(name, data):
            # Hand-drawn source art is allowed to touch the hex outline by up to one pixel.
            imported_mask = (
                Image.frombytes("L", image.size, _hex_mask_bytes_for(image.size))
                .filter(ImageFilter.MaxFilter(IMPORTED_OVERLAY_TOLERANCE * 2 + 1))
                .tobytes()
            )
            alpha = image.getchannel("A").tobytes()
            if any(alpha[i] != 0 and imported_mask[i] == 0 for i in range(len(alpha))):
                report.error(f"{name}: non-transparent pixels outside the canonical hex mask")
            images[name] = image
            report.checks.setdefault("importedOverlays", []).append(name)
            continue
        if image is None or image.size != (WIDTH, HEIGHT):
            continue
        rgba = image.tobytes()
        if name.startswith("edges/"):
            allowed_mask = expanded_mask
        elif BASE_RE.match(name) or BITMASK_RE.match(name):
            allowed_mask = tile_bleed_mask
        else:
            allowed_mask = mask
        outside_leak = False
        for index in range(WIDTH * HEIGHT):
            if allowed_mask[index] == 0 and rgba[index * 4 + 3] != 0:
                outside_leak = True
                break
        if outside_leak:
            report.error(f"{name}: non-transparent pixels outside the canonical hex mask")
        images[name] = image
    return images


def _hex_mask_bytes_for(size: tuple[int, int]) -> bytes:
    if size == (WIDTH, HEIGHT):
        return hex_mask_bytes()
    width, height = size
    mask = Image.new("L", size, 0)
    corners = [(0, height / 2), (width / 4, height), (width * 3 / 4, height), (width, height / 2), (width * 3 / 4, 0), (width / 4, 0)]
    ImageDraw.Draw(mask).polygon(corners, fill=255)
    return mask.tobytes()


def _inside_alpha(image: Image.Image) -> list[int]:
    alpha = image.getchannel("A").tobytes()
    mask = _hex_mask_bytes_for(image.size)
    return [alpha[i] for i in range(len(alpha)) if mask[i]]


def _validate_base_and_overlays(
    images: dict[str, Image.Image],
    base_variants: dict[int, str],
    overlays: dict[str, dict[int, str]],
    report: ValidationReport,
) -> None:
    for name in base_variants.values():
        image = images.get(name)
        if image is None:
            continue
        alpha = _inside_alpha(image)
        if any(value != 255 for value in alpha):
            report.error(f"{name}: base tile must be fully opaque inside the hex mask")
    for category, variants in overlays.items():
        for name in variants.values():
            image = images.get(name)
            if image is None:
                continue
            alpha = _inside_alpha(image)
            transparent = sum(1 for value in alpha if value == 0)
            feature = sum(1 for value in alpha if value >= 200)
            if feature == 0:
                report.error(f"{name}: overlay has no visible feature pixels")
            if transparent == 0:
                report.error(f"{name}: overlay must have a transparent background")
            if transparent < len(alpha) * 0.08:
                report.error(f"{name}: overlay background is not transparent enough ({transparent}/{len(alpha)})")


def _sample_pixel(image: Image.Image, x: float, y: float):
    px = int(math.floor(x))
    py = int(math.floor(y))
    if not is_inside_hex(px, py):
        return None
    return image.getpixel((px, py))


def _road_edge_profile(image: Image.Image, direction: int) -> list[float]:
    """Premultiplied luminance across the road just inside an active edge, centred on its midpoint."""
    mid, tangent, inward, half_length = edge_frame(direction)
    values = []
    offset = -(half_length - 4.0)
    while offset <= half_length - 4.0:
        x = mid[0] + inward[0] * ROAD_PROFILE_INSET + tangent[0] * offset
        y = mid[1] + inward[1] * ROAD_PROFILE_INSET + tangent[1] * offset
        r, g, b, a = _sample_bilinear(image, x, y)
        values.append(0.299 * r + 0.587 * g + 0.114 * b)
        offset += ROAD_PROFILE_STEP
    return values


def _water_edge_profile(image: Image.Image, direction: int, seam_color) -> str:
    """Seam-colour coverage along an active edge, sampled just inside it."""
    start, end = edge_endpoints(direction)
    _, _, inward, _ = edge_frame(direction)
    profile = []
    for index in range(WATER_PROFILE_SAMPLES):
        t = (index + 0.5) / WATER_PROFILE_SAMPLES
        x = start[0] + (end[0] - start[0]) * t + inward[0] * WATER_PROFILE_INSET
        y = start[1] + (end[1] - start[1]) * t + inward[1] * WATER_PROFILE_INSET
        sample = image.getpixel((min(WIDTH - 1, max(0, int(x))), min(HEIGHT - 1, max(0, int(y)))))
        profile.append("#" if sample == seam_color else ".")
    return "".join(profile)


def _water_edge_colors(image: Image.Image, direction: int) -> list[tuple[float, float, float, float]]:
    """Premultiplied colour along an active edge, sampled just inside it (shore bands included)."""
    start, end = edge_endpoints(direction)
    _, _, inward, _ = edge_frame(direction)
    samples = []
    for index in range(WATER_PROFILE_SAMPLES):
        t = (index + 0.5) / WATER_PROFILE_SAMPLES
        x = start[0] + (end[0] - start[0]) * t + inward[0] * WATER_PROFILE_INSET
        y = start[1] + (end[1] - start[1]) * t + inward[1] * WATER_PROFILE_INSET
        samples.append(_sample_bilinear(image, x, y))
    return samples


def _color_profile_difference(first, second) -> tuple[float, float]:
    """(max, mean) of the per-sample largest channel difference."""
    diffs = [max(abs(a - b) for a, b in zip(u, v)) for u, v in zip(first, second)]
    return max(diffs), sum(diffs) / len(diffs)


def _profile_difference(first: str, second: str) -> int:
    return sum(1 for a, b in zip(first, second) if a != b)


def _validate_water_profiles(
    profiles: dict[tuple[bool, bool], list[tuple[str, str, list]]],
    report: ValidationReport,
) -> None:
    """Water must cross a shared edge identically from both sides.

    An edge's profile depends only on whether the two hexes at its ends are water, which both tiles
    see (mirrored), so every edge with the same adjacent-edge pattern must share one profile and the
    profile for (prev, next) must be the reverse of the one for (next, prev).
    """
    distinct = {}
    worst_max = 0.0
    worst_mean = 0.0

    def compare_colors(name: str, other_name: str, first, second, relation: str) -> None:
        nonlocal worst_max, worst_mean
        largest, mean = _color_profile_difference(first, second)
        worst_max = max(worst_max, largest)
        worst_mean = max(worst_mean, mean)
        if largest > WATER_COLOR_MAX_DIFF or mean > WATER_COLOR_MEAN_DIFF:
            report.error(
                f"{name} and {other_name}: shore colours {relation} differ "
                f"(max {largest:.1f}, mean {mean:.1f})"
            )

    for key, entries in sorted(profiles.items()):
        reference_name, reference, reference_colors = entries[0]
        distinct[f"{int(key[0])}{int(key[1])}"] = reference
        for name, profile, colors in entries[1:]:
            if _profile_difference(profile, reference) > WATER_PROFILE_TOLERANCE:
                report.error(f"{name}: water seam profile differs from {reference_name} for the same neighbours")
            compare_colors(name, reference_name, colors, reference_colors, "for the same neighbours")
    for (prev, nxt), entries in profiles.items():
        mirrored = profiles.get((nxt, prev))
        if not mirrored:
            continue
        name, profile, colors = entries[0]
        other_name, other, other_colors = mirrored[0]
        if _profile_difference(profile, other[::-1]) > WATER_PROFILE_TOLERANCE:
            report.error(f"{name} and {other_name}: water seam profiles do not mirror across the shared edge")
        compare_colors(name, other_name, colors, other_colors[::-1], "across the shared edge")
    report.checks["waterSeamProfiles"] = distinct
    report.checks["waterShoreColorWorst"] = {"max": round(worst_max, 2), "mean": round(worst_mean, 2)}


def _validate_bitmask_tiles(
    images: dict[str, Image.Image],
    bitmasks: dict[str, dict[str, str]],
    report: ValidationReport,
) -> None:
    water_seam_colors: set[tuple[int, int, int, int]] = set()
    water_profiles: dict[tuple[bool, bool], list[tuple[str, str, list]]] = {}
    road_edge_profiles: list[tuple[str, list[float]]] = []
    for kind in ("water", "road"):
        for mask_text, name in sorted(bitmasks[kind].items()):
            image = images.get(name)
            if image is None:
                continue
            mask = int(mask_text, 2)
            active = set(active_directions(mask))
            alpha = image.getchannel("A").tobytes()
            if not any(alpha[i] for i in range(WIDTH * HEIGHT)):
                report.error(f"{name}: tile is empty")
                continue

            for direction in range(6):
                mid, tangent, inward, half_len = edge_frame(direction)
                if direction not in active:
                    for y in range(HEIGHT):
                        for x in range(WIDTH):
                            if is_inside_hex(x, y):
                                cx, cy = pixel_center(x, y)
                                if edge_distance(cx, cy, direction) <= 0.75 and alpha[y * WIDTH + x] != 0:
                                    report.error(f"{name}: mask bit {direction} is 0 but pixels reach the edge")
                                    break
                        else:
                            continue
                        break
                    continue

                if kind == "water":
                    sample = _sample_pixel(image, mid[0] + inward[0] * 1.4, mid[1] + inward[1] * 1.4)
                    if sample is None or sample[3] != 255:
                        report.error(f"{name}: active water edge {direction} is not opaque at the seam")
                    else:
                        water_seam_colors.add(sample)
                        key = (bool(mask & (1 << ((direction - 1) % 6))), bool(mask & (1 << ((direction + 1) % 6))))
                        water_profiles.setdefault(key, []).append(
                            (
                                f"{name}@{direction}",
                                _water_edge_profile(image, direction, sample),
                                _water_edge_colors(image, direction),
                            )
                        )
                else:
                    center = _sample_pixel(image, mid[0] + inward[0] * 1.4, mid[1] + inward[1] * 1.4)
                    if center is None or center[3] != 255:
                        report.error(f"{name}: active road edge {direction} does not reach the seam")
                    for offset in (-3.0, 3.0):
                        sx = mid[0] + inward[0] * 1.4 + tangent[0] * offset
                        sy = mid[1] + inward[1] * 1.4 + tangent[1] * offset
                        sample = _sample_pixel(image, sx, sy)
                        if sample is None or sample[3] != 255:
                            report.error(f"{name}: road track is broken near edge {direction}")
                    for offset in (-ROAD_SPILL_OFFSET, ROAD_SPILL_OFFSET):
                        sx = mid[0] + inward[0] * 1.4 + tangent[0] * offset
                        sy = mid[1] + inward[1] * 1.4 + tangent[1] * offset
                        sample = _sample_pixel(image, sx, sy)
                        if sample is not None and sample[3] != 0:
                            report.error(f"{name}: road spills outside its track near edge {direction}")
                    road_edge_profiles.append((f"{name}@{direction}", _road_edge_profile(image, direction)))

    _validate_water_profiles(water_profiles, report)
    if len(water_seam_colors) > 1:
        report.error(f"water seam colours differ across active edges: {sorted(water_seam_colors)}")
    worst_road = 0.0
    if road_edge_profiles:
        reference_name, reference = road_edge_profiles[0]
        for profile_name, profile in road_edge_profiles[1:]:
            difference = sum(abs(a - b) for a, b in zip(reference, profile)) / len(reference)
            worst_road = max(worst_road, difference)
            if difference > ROAD_PROFILE_MEAN_DIFF:
                report.error(
                    f"{profile_name}: road seam cross-section differs from {reference_name} (mean diff {difference:.1f})"
                )
                break
    report.checks["waterSeamColors"] = len(water_seam_colors)
    report.checks["roadSeamComparisons"] = max(0, len(road_edge_profiles) - 1)
    report.checks["roadSeamWorstMeanDiff"] = round(worst_road, 2)


EDGE_SEAM_SAMPLE_OFFSETS = (-1.0, 0.0, 1.0)
EDGE_SEAM_END_CLEARANCE = 1.5
EDGE_SEAM_MAX_DIFF = 48.0
EDGE_SEAM_MEAN_DIFF = 6.0
EDGE_VERTEX_RADII = (1.5, 3.0, 4.5)
EDGE_VERTEX_MAX_DIFF = 24.0


def _validate_edges(
    images: dict[str, Image.Image],
    edges: dict[tuple[str, int], dict[int, str]],
    report: ValidationReport,
) -> None:
    # Every numbered variant can be selected by the app, so each one is checked.
    tops: dict[int, list[tuple[str, Image.Image]]] = {}
    bottoms: dict[int, list[tuple[str, Image.Image]]] = {}
    for direction in range(6):
        for edge_type, bucket in (("top", tops), ("bottom", bottoms)):
            for _, name in sorted(edges.get((edge_type, direction), {}).items()):
                image = images.get(name)
                if image is None:
                    continue
                bucket.setdefault(direction, []).append((name[len("edges/"):-len(".png")], image))
                _validate_edge_hugs(image, name, direction, report)

    seam_stats = {}
    for direction in range(6):
        opposite = (direction + 3) % 6
        for top_label, top in tops.get(direction, []):
            for bottom_label, bottom in bottoms.get(opposite, []):
                seam_stats[f"{top_label}/{bottom_label}"] = _validate_edge_seam(
                    top, bottom, direction, top_label, bottom_label, report
                )
    report.checks["edgeSeams"] = seam_stats
    report.checks["edgeVertexSpread"] = {
        "top": _validate_edge_vertices(tops, "top", report),
        "bottom": _validate_edge_vertices(bottoms, "bottom", report),
    }


def _validate_edge_hugs(image: Image.Image, name: str, direction: int, report: ValidationReport) -> None:
    alpha = image.getchannel("A").tobytes()
    support = [i for i in range(WIDTH * HEIGHT) if alpha[i] >= 200]
    if not support:
        report.error(f"{name}: edge overlay has no opaque pixels")
        return
    near_edge = 0
    min_distance = 999.0
    for index in support:
        cx, cy = pixel_center(index % WIDTH, index // WIDTH)
        distance = edge_distance(cx, cy, direction)
        min_distance = min(min_distance, distance)
        if abs(distance) <= 2.0:
            near_edge += 1
    if min_distance > 2.0 or near_edge < 10:
        report.error(f"{name}: cliff band does not hug hex edge {direction}")


def _sample_bilinear(image: Image.Image, x: float, y: float) -> tuple[float, float, float, float]:
    """Premultiplied bilinear sample at continuous pixel coordinates (pixel centres at +0.5)."""
    pixels = image.load()
    fx = x - 0.5
    fy = y - 0.5
    x0 = int(math.floor(fx))
    y0 = int(math.floor(fy))
    tx = fx - x0
    ty = fy - y0
    accum = [0.0, 0.0, 0.0, 0.0]
    for dy, wy in ((0, 1.0 - ty), (1, ty)):
        for dx, wx in ((0, 1.0 - tx), (1, tx)):
            px = min(WIDTH - 1, max(0, x0 + dx))
            py = min(HEIGHT - 1, max(0, y0 + dy))
            r, g, b, a = pixels[px, py]
            weight = wx * wy
            premultiplied = a / 255.0
            accum[0] += r * premultiplied * weight
            accum[1] += g * premultiplied * weight
            accum[2] += b * premultiplied * weight
            accum[3] += a * weight
    return accum[0], accum[1], accum[2], accum[3]


def _sample_difference(first, second) -> float:
    return max(abs(a - b) for a, b in zip(first, second))


def _validate_edge_seam(
    top: Image.Image,
    bottom: Image.Image,
    direction: int,
    top_label: str,
    bottom_label: str,
    report: ValidationReport,
) -> dict:
    """``top-D`` on the high hex must paint what ``bottom-(D+3)`` paints at the same map points."""
    mid, tangent, inward, half_length = edge_frame(direction)
    shift_x = 2.0 * (CENTER[0] - mid[0])
    shift_y = 2.0 * (CENTER[1] - mid[1])
    differences: list[float] = []
    offset = -half_length + EDGE_SEAM_END_CLEARANCE
    while offset <= half_length - EDGE_SEAM_END_CLEARANCE:
        for normal in EDGE_SEAM_SAMPLE_OFFSETS:
            x = mid[0] + tangent[0] * offset + inward[0] * normal
            y = mid[1] + tangent[1] * offset + inward[1] * normal
            high = _sample_bilinear(top, x, y)
            low = _sample_bilinear(bottom, x + shift_x, y + shift_y)
            differences.append(_sample_difference(high, low))
            if normal == 0.0 and (high[3] < 250 or low[3] < 250):
                differences[-1] = max(differences[-1], 255.0)
        offset += 0.5
    worst = max(differences)
    mean = sum(differences) / len(differences)
    if worst > EDGE_SEAM_MAX_DIFF or mean > EDGE_SEAM_MEAN_DIFF:
        report.error(
            f"edges/{top_label}.png and edges/{bottom_label}.png do not match across the shared edge "
            f"(max diff {worst:.1f}, mean {mean:.2f})"
        )
    return {"max": round(worst, 2), "mean": round(mean, 3)}


def _validate_edge_vertices(
    tiles: dict[int, list[tuple[str, Image.Image]]],
    edge_type: str,
    report: ValidationReport,
) -> float:
    """Every band must look the same around a shared vertex, measured along the adjacent edges."""
    worst = 0.0
    for radius in EDGE_VERTEX_RADII:
        samples: list[tuple[str, tuple[float, float, float, float]]] = []
        for direction, variants in tiles.items():
            start, end = edge_endpoints(direction)
            for label, image in variants:
                for vertex, adjacent in ((start, (direction - 1) % 6), (end, (direction + 1) % 6)):
                    adjacent_mid, _, adjacent_inward, _ = edge_frame(adjacent)
                    along_x = adjacent_mid[0] - vertex[0]
                    along_y = adjacent_mid[1] - vertex[1]
                    length = math.hypot(along_x, along_y)
                    x = vertex[0] + along_x / length * radius + adjacent_inward[0] * 0.5
                    y = vertex[1] + along_y / length * radius + adjacent_inward[1] * 0.5
                    samples.append((label, _sample_bilinear(image, x, y)))
        for index, (first_name, first) in enumerate(samples):
            for second_name, second in samples[index + 1:]:
                difference = _sample_difference(first, second)
                worst = max(worst, difference)
                if difference > EDGE_VERTEX_MAX_DIFF:
                    report.error(
                        f"edges/{first_name}.png and edges/{second_name}.png disagree at a shared vertex "
                        f"(radius {radius}, diff {difference:.1f})"
                    )
                    return round(worst, 2)
    return round(worst, 2)
