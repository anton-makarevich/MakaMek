"""Automated validation for generated MMTX terrain packages."""

from __future__ import annotations

from collections import Counter
from dataclasses import dataclass, field
import io
import json
import math
from pathlib import Path
import re
import zipfile

from PIL import Image, ImageFilter

from .geometry import (
    CANONICAL_MASKS,
    HEIGHT,
    WIDTH,
    active_directions,
    edge_distance,
    edge_frame,
    edge_tangent_offset,
    hex_mask,
    hex_mask_bytes,
    is_inside_hex,
    mask_name,
    pixel_center,
)

EDGE_OVERDRAW_PIXELS = 3

SEMVER_RE = re.compile(r"^\d+\.\d+\.\d+(?:[-+][0-9A-Za-z.-]+)?$")
ID_RE = re.compile(r"^[a-z0-9][a-z0-9._-]*$")
BASE_RE = re.compile(r"^base(?:-([1-9]\d*))?\.png$")
OVERLAY_RE = re.compile(r"^terrains/([a-z0-9]+)(?:-([1-9]\d*))?\.png$")
BITMASK_RE = re.compile(r"^terrains/(water|road)/([01]{6})\.png$")
EDGE_RE = re.compile(r"^edges/(top|bottom)-([0-5])(?:-([1-9]\d*))?\.png$")
REQUIRED_OVERLAYS = ("lightwoods", "heavywoods", "rough", "rubble")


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
            files[name] = archive.read(info)
    return files


def validate_package(package_path: Path) -> ValidationReport:
    report = ValidationReport(package=str(package_path))
    files = load_package_files(package_path)

    _validate_manifest(files, report)
    categories = _classify_entries(files, report)
    images = _load_and_validate_pngs(files, report)

    base_variants = categories["base"]
    if 0 not in base_variants:
        report.error("base.png (variant 0) is missing")
    if len(base_variants) < 2:
        report.error("expected base.png plus at least one numbered base variant")

    overlays = categories["overlays"]
    for category in REQUIRED_OVERLAYS:
        variants = overlays.get(category, {})
        if len(variants) < 3:
            report.error(f"overlay {category!r} needs at least 3 variants, found {len(variants)}")

    bitmasks = categories["bitmasks"]
    expected_masks = {mask_name(mask) for mask in CANONICAL_MASKS}
    for kind in ("water", "road"):
        found = set(bitmasks[kind])
        missing = sorted(expected_masks - found)
        extra = sorted(found - expected_masks)
        if missing:
            report.error(f"terrains/{kind} is missing canonical masks: {', '.join(missing)}")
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
    report.checks["edgeFiles"] = len(images) - len(base_variants) - sum(len(v) for v in overlays.values()) - len(bitmasks["water"]) - len(bitmasks["road"])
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
    for key in ("id", "name", "version", "requiredMakaMekVersion", "description", "author", "provenance"):
        value = manifest.get(key)
        if not isinstance(value, str) or not value.strip():
            report.error(f"manifest.json field {key!r} must be a non-empty string")
    version = manifest.get("version")
    if isinstance(version, str) and not SEMVER_RE.match(version):
        report.error(f"manifest.json version {version!r} is not semver")
    identifier = manifest.get("id")
    if isinstance(identifier, str) and not ID_RE.match(identifier):
        report.error(f"manifest.json id {identifier!r} has invalid characters")
    report.checks["manifest"] = manifest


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
    if (width, height) != (WIDTH, HEIGHT):
        report.error(f"{name}: expected {WIDTH}x{HEIGHT}, got {width}x{height}")
    if bit_depth != 8 or color_type != 6:
        report.error(f"{name}: expected 8-bit RGBA PNG (bit depth {bit_depth}, colour type {color_type})")
    try:
        with Image.open(io.BytesIO(data)) as probe:
            probe.verify()
        image = Image.open(io.BytesIO(data))
        image.load()
    except Exception as exc:  # noqa: BLE001
        report.error(f"{name}: invalid PNG data: {exc}")
        return None
    if image.mode != "RGBA":
        report.error(f"{name}: expected RGBA mode, got {image.mode}")
    if image.size != (WIDTH, HEIGHT):
        report.error(f"{name}: decoded size mismatch {image.size}")
    return image.convert("RGBA")


def _load_and_validate_pngs(files: dict[str, bytes], report: ValidationReport) -> dict[str, Image.Image]:
    images: dict[str, Image.Image] = {}
    mask = hex_mask_bytes()
    expanded_mask = hex_mask().filter(ImageFilter.MaxFilter(EDGE_OVERDRAW_PIXELS * 2 + 1)).tobytes()
    for name, data in sorted(files.items()):
        if not name.endswith(".png"):
            continue
        image = _parse_png_header(name, data, report)
        if image is None or image.size != (WIDTH, HEIGHT):
            continue
        rgba = image.tobytes()
        allowed_mask = expanded_mask if name.startswith("edges/") else mask
        outside_leak = False
        for index in range(WIDTH * HEIGHT):
            if allowed_mask[index] == 0 and rgba[index * 4 + 3] != 0:
                outside_leak = True
                break
        if outside_leak:
            report.error(f"{name}: non-transparent pixels outside the canonical hex mask")
        images[name] = image
    return images


def _inside_alpha(image: Image.Image) -> list[int]:
    alpha = image.getchannel("A").tobytes()
    mask = hex_mask_bytes()
    return [alpha[i] for i in range(WIDTH * HEIGHT) if mask[i]]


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


def _validate_bitmask_tiles(
    images: dict[str, Image.Image],
    bitmasks: dict[str, dict[str, str]],
    report: ValidationReport,
) -> None:
    water_seam_colors: set[tuple[int, int, int, int]] = set()
    road_edge_histograms: list[Counter] = []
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
                            if mask and is_inside_hex(x, y):
                                cx, cy = pixel_center(x, y)
                                if edge_distance(cx, cy, direction) <= 0.75 and alpha[y * WIDTH + x] != 0:
                                    report.error(f"{name}: mask bit {direction} is 0 but pixels reach the edge")
                                    break
                        else:
                            continue
                        break
                    continue

                if kind == "water":
                    for offset in (-10.0, -5.0, 0.0, 5.0, 10.0):
                        sx = mid[0] + inward[0] * 1.4 + tangent[0] * offset
                        sy = mid[1] + inward[1] * 1.4 + tangent[1] * offset
                        sample = _sample_pixel(image, sx, sy)
                        if sample is None or sample[3] != 255:
                            report.error(f"{name}: active water edge {direction} is not opaque at the seam")
                            break
                        water_seam_colors.add(sample)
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
                    for offset in (-8.0, 8.0):
                        sx = mid[0] + inward[0] * 1.4 + tangent[0] * offset
                        sy = mid[1] + inward[1] * 1.4 + tangent[1] * offset
                        sample = _sample_pixel(image, sx, sy)
                        if sample is not None and sample[3] != 0:
                            report.error(f"{name}: road spills outside its track near edge {direction}")
                    histogram: Counter = Counter()
                    for y in range(HEIGHT):
                        for x in range(WIDTH):
                            if not is_inside_hex(x, y):
                                continue
                            cx, cy = pixel_center(x, y)
                            if edge_distance(cx, cy, direction) > 2.2:
                                continue
                            if abs(edge_tangent_offset(cx, cy, direction)) > half_len - 5.0:
                                continue
                            pixel = image.getpixel((x, y))
                            if pixel[3] >= 200:
                                histogram[pixel[:3]] += 1
                    if not histogram:
                        report.error(f"{name}: active road edge {direction} has no visible track at the seam")
                    else:
                        road_edge_histograms.append(histogram)

    if len(water_seam_colors) > 1:
        report.error(f"water seam colours differ across active edges: {sorted(water_seam_colors)}")
    if road_edge_histograms:
        reference = road_edge_histograms[0]
        reference_total = sum(reference.values())
        for histogram in road_edge_histograms[1:]:
            total = sum(histogram.values())
            overlap = sum(min(reference[color] / reference_total, histogram[color] / total) for color in set(reference) | set(histogram))
            if overlap < 0.72:
                report.error(f"road seam cross-section differs between active edges (overlap {overlap:.2f})")
                break
    report.checks["waterSeamColors"] = len(water_seam_colors)
    report.checks["roadSeamComparisons"] = max(0, len(road_edge_histograms) - 1)


def _validate_edges(
    images: dict[str, Image.Image],
    edges: dict[tuple[str, int], dict[int, str]],
    report: ValidationReport,
) -> None:
    for direction in range(6):
        top_name = edges.get(("top", direction), {}).get(0)
        bottom_name = edges.get(("bottom", direction), {}).get(0)
        if not top_name or not bottom_name:
            continue
        top = images.get(top_name)
        bottom = images.get(bottom_name)
        if top is None or bottom is None:
            continue
        top_alpha = top.getchannel("A").tobytes()
        bottom_alpha = bottom.getchannel("A").tobytes()
        top_support = {i for i in range(WIDTH * HEIGHT) if top_alpha[i] >= 200}
        bottom_support = {i for i in range(WIDTH * HEIGHT) if bottom_alpha[i] >= 200}
        if not top_support:
            report.error(f"{top_name}: edge overlay has no opaque pixels")
        if top_support != bottom_support:
            report.error(f"{top_name} and {bottom_name}: top/bottom cliff geometry is not paired")
        near_edge = 0
        min_distance = 999.0
        for index in top_support:
            x = index % WIDTH
            y = index // WIDTH
            cx, cy = pixel_center(x, y)
            distance = edge_distance(cx, cy, direction)
            min_distance = min(min_distance, distance)
            if distance <= 2.0:
                near_edge += 1
        if min_distance > 2.0 or near_edge < 10:
            report.error(f"{top_name}: cliff band does not hug hex edge {direction}")
