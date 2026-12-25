"""Contact-sheet and synthetic map previews for visual QA."""

from __future__ import annotations

from dataclasses import dataclass
import hashlib
import io
import json
import math
from pathlib import Path

from PIL import Image, ImageDraw, ImageFont

from .config import BiomeConfig
from .geometry import WIDTH, HEIGHT, LOGICAL_HEIGHT, canonicalize_mask, mask_name
from .manifest import require_manifest_field

LOGICAL_WIDTH = 100.0
PREVIEW_SCALE = 2.0
PREVIEW_MARGIN = 20.0
PREVIEW_BACKGROUND = (18, 25, 31, 255)
# Mirrors HexRenderControl.DrawRotatedBitmap: water and road tiles overdraw by ~1 px per side.
ROTATED_TILE_OVERSCAN = 1.0 + 2.0 / LOGICAL_WIDTH

EVEN_ROW_NEIGHBORS = [(0, -1), (1, 0), (1, 1), (0, 1), (-1, 1), (-1, 0)]
ODD_ROW_NEIGHBORS = [(0, -1), (1, -1), (1, 0), (0, 1), (-1, 0), (-1, -1)]

TERRAIN_TYPE = {
    "clear": 0,
    "lightwoods": 1,
    "heavywoods": 2,
    "rough": 3,
    "water": 4,
    "road": 5,
    "rubble": 8,
}


def _font(size: int = 10):
    for candidate in ("DejaVuSans.ttf", "/System/Library/Fonts/Supplemental/Arial.ttf"):
        try:
            return ImageFont.truetype(candidate, size)
        except OSError:
            continue
    return ImageFont.load_default()


def _decode_images(files: dict[str, bytes]) -> dict[str, Image.Image]:
    images = {}
    for name, data in files.items():
        if name.endswith(".png"):
            images[name] = Image.open(io.BytesIO(data)).convert("RGBA")
    return images


def build_contact_sheet(
    files: dict[str, bytes],
    output_path: Path,
) -> None:
    images = _decode_images(files)
    names = sorted(images)
    columns = 5
    cell_width = 126
    cell_height = 126
    rows = (len(names) + columns - 1) // columns
    padding = 12
    sheet = Image.new("RGBA", (columns * cell_width + padding, rows * cell_height + padding), (28, 38, 46, 255))
    draw = ImageDraw.Draw(sheet)
    font = _font(9)
    for index, name in enumerate(names):
        col = index % columns
        row = index // columns
        origin_x = padding + col * cell_width
        origin_y = padding + row * cell_height
        _draw_checkerboard(draw, origin_x, origin_y, WIDTH, HEIGHT)
        image = images[name]
        if image.size != (WIDTH, HEIGHT):
            # Imported tiles keep their own size; show them as the engine does, stretched to the hex.
            image = image.convert("RGBa").resize((WIDTH, HEIGHT), Image.Resampling.BILINEAR).convert("RGBA")
        sheet.alpha_composite(image, (origin_x, origin_y))
        label = name.rsplit("/", 1)[-1]
        draw.text((origin_x + 2, origin_y + HEIGHT + 3), label, fill=(226, 236, 242, 255), font=font)
    output_path.parent.mkdir(parents=True, exist_ok=True)
    sheet.convert("RGB").save(output_path, format="PNG", optimize=False, compress_level=9)


def _draw_checkerboard(draw: ImageDraw.ImageDraw, x: int, y: int, width: int, height: int) -> None:
    step = 10
    for cy in range(0, height, step):
        for cx in range(0, width, step):
            shade = (74, 86, 95, 255) if ((cx // step) + (cy // step)) % 2 == 0 else (58, 69, 77, 255)
            draw.rectangle((x + cx, y + cy, x + min(width, cx + step) - 1, y + min(height, cy + step) - 1), fill=shade)


def select_variant(variants: list[int], biome_id: str, asset_name: str, q: int, r: int) -> int:
    if len(variants) == 1:
        return variants[0]
    seed = q + r * 31
    combined = f"{biome_id}-{asset_name}-{seed}".encode("utf-8")
    digest = hashlib.sha256(combined).digest()
    value = int.from_bytes(digest[:4], "little")
    return variants[value % len(variants)]


def _neighbors(q: int, r: int) -> list[tuple[int, int]]:
    offsets = EVEN_ROW_NEIGHBORS if q % 2 == 0 else ODD_ROW_NEIGHBORS
    return [(q + dq, r + dr) for dq, dr in offsets]


def _raw_mask(coord: tuple[int, int], members: set[tuple[int, int]]) -> int:
    mask = 0
    for direction, neighbor in enumerate(_neighbors(*coord)):
        if neighbor in members:
            mask |= 1 << direction
    return mask


@dataclass(frozen=True)
class PreviewLayout:
    grid: list[tuple[int, int]]
    water: set[tuple[int, int]]
    road: set[tuple[int, int]]
    levels: dict[tuple[int, int], int]
    overlays: dict[tuple[int, int], str]


def _preview_layout(supported: frozenset[str] | None = None) -> PreviewLayout:
    """Synthetic map exercising seams: a lake feeding a river (straight and bent river segments,
    two road crossings) that ends in a pond under a cliff, an isolated pond, road junctions,
    plateaus with convex and concave cliff corners, a two-level step and woods clusters.
    Terrains outside an explicit supported set are replaced with clear in both preview outputs."""
    grid = [(q, r) for q in range(1, 12) for r in range(1, 9)]
    lake = {(8, 1), (8, 2), (7, 2), (7, 3), (8, 3), (9, 3), (7, 4)}
    river = {(7, 5), (6, 5), (5, 6), (4, 5), (3, 6), (3, 7)}
    water = lake | river | {(10, 6)}
    road = {
        (1, 3), (2, 2), (3, 3), (4, 3), (5, 4), (6, 4), (7, 5), (8, 5), (9, 6), (10, 5), (11, 6),
        (5, 3), (5, 2), (5, 1), (4, 4), (4, 5), (4, 6), (4, 7),
    }
    levels = {
        (1, 6): 1, (2, 5): 1, (1, 7): 1, (2, 6): 1, (1, 8): 1, (2, 7): 2, (2, 4): 1,
        (10, 1): 1, (11, 1): 1, (10, 2): 1, (11, 2): 1, (11, 3): 1,
    }
    overlays: dict[tuple[int, int], str] = {}
    for coord in [(1, 1), (1, 2), (2, 1), (3, 1), (3, 2), (9, 8), (10, 7), (11, 7), (11, 8)]:
        overlays[coord] = "heavywoods"
    for coord in [(1, 4), (1, 5), (2, 3), (3, 4), (4, 1), (8, 6), (9, 7), (10, 4), (11, 5)]:
        overlays[coord] = "lightwoods"
    for coord in [(9, 4), (9, 5), (10, 3)]:
        overlays[coord] = "rough"
    for coord in [(6, 6), (6, 7), (7, 7), (7, 8)]:
        overlays[coord] = "rubble"
    if supported is not None:
        if "water" not in supported:
            water = set()
        if "road" not in supported:
            road = set()
        overlays = {coord: category for coord, category in overlays.items() if category in supported}
    return PreviewLayout(grid, water, road, levels, overlays)


class _EngineCompositor:
    """Composites tiles the way HexRenderControl does: layers draw in canonical order across
    the whole board, each PNG is scaled into the logical 100 x 86.6 hex rect at fractional map
    positions, bitmask tiles are rotated by ``-steps * 60`` degrees around the hex centre with
    the same slight overscan as the renderer, and sampling is bilinear so the preview shows the
    same anti-aliased seams as the app."""

    def __init__(self, grid: list[tuple[int, int]], scale: float):
        self.scale = scale
        min_x = min(_hex_origin(q, r)[0] for q, r in grid) - PREVIEW_MARGIN
        min_y = min(_hex_origin(q, r)[1] for q, r in grid) - PREVIEW_MARGIN
        max_x = max(_hex_origin(q, r)[0] for q, r in grid) + LOGICAL_WIDTH + PREVIEW_MARGIN
        max_y = max(_hex_origin(q, r)[1] for q, r in grid) + LOGICAL_HEIGHT + PREVIEW_MARGIN
        self.origin = (min_x, min_y)
        size = (int(math.ceil((max_x - min_x) * scale)), int(math.ceil((max_y - min_y) * scale)))
        self.canvas = Image.new("RGBA", size, PREVIEW_BACKGROUND)

    def draw(self, image: Image.Image, q: int, r: int, angle_degrees: float = 0.0,
             overscan: float = 1.0) -> None:
        hex_x, hex_y = _hex_origin(q, r)
        scale = self.scale
        left = (hex_x - self.origin[0]) * scale
        top = (hex_y - self.origin[1]) * scale
        radius = LOGICAL_WIDTH * 0.5 * scale * max(1.0, overscan) + 2.0
        center_x = left + LOGICAL_WIDTH * 0.5 * scale
        center_y = top + LOGICAL_HEIGHT * 0.5 * scale
        box_left = int(math.floor(center_x - radius))
        box_top = int(math.floor(center_y - radius))
        box_size = int(math.ceil(radius * 2.0)) + 1

        angle = math.radians(angle_degrees)
        cos_a = math.cos(angle)
        sin_a = math.sin(angle)
        scale_x = LOGICAL_WIDTH / image.width * scale * overscan
        scale_y = LOGICAL_HEIGHT / image.height * scale * overscan
        half_w = LOGICAL_WIDTH * 0.5 * scale * overscan
        half_h = LOGICAL_HEIGHT * 0.5 * scale * overscan
        m00, m01 = cos_a * scale_x, -sin_a * scale_y
        m10, m11 = sin_a * scale_x, cos_a * scale_y
        tx = -cos_a * half_w + sin_a * half_h + center_x - box_left
        ty = -sin_a * half_w - cos_a * half_h + center_y - box_top
        determinant = m00 * m11 - m01 * m10
        i00, i01 = m11 / determinant, -m01 / determinant
        i10, i11 = -m10 / determinant, m00 / determinant
        coefficients = (i00, i01, -(i00 * tx + i01 * ty), i10, i11, -(i10 * tx + i11 * ty))

        layer = image.convert("RGBa").transform(
            (box_size, box_size),
            Image.Transform.AFFINE,
            coefficients,
            resample=Image.Resampling.BILINEAR,
        )
        self.canvas.alpha_composite(layer.convert("RGBA"), (box_left, box_top))


def _hex_origin(q: int, r: int) -> tuple[float, float]:
    return q * LOGICAL_WIDTH * 0.75, r * LOGICAL_HEIGHT - (0.0 if q % 2 == 0 else LOGICAL_HEIGHT * 0.5)


def _variants(images: dict[str, Image.Image], prefix: str) -> list[int]:
    found = [0] if f"{prefix}.png" in images else []
    variant = 1
    while f"{prefix}-{variant}.png" in images:
        found.append(variant)
        variant += 1
    return found


def _variant_name(prefix: str, variant: int) -> str:
    return f"{prefix}.png" if variant == 0 else f"{prefix}-{variant}.png"


def build_preview_map(
    config: BiomeConfig,
    files: dict[str, bytes],
    output_path: Path,
    scale: float = PREVIEW_SCALE,
) -> None:
    images = _decode_images(files)
    biome_id = require_manifest_field(config.manifest, "id")
    layout = _preview_layout(config.supported_terrains)
    grid_set = set(layout.grid)
    compositor = _EngineCompositor(layout.grid, scale)
    base_variants = _variants(images, "base")
    order = sorted(layout.grid, key=lambda coord: (_hex_origin(*coord)[1], _hex_origin(*coord)[0]))

    # Ground
    for q, r in order:
        base_variant = select_variant(base_variants, biome_id, "base", q, r)
        compositor.draw(images[_variant_name("base", base_variant)], q, r)

    # WaterSurface
    for q, r in order:
        coord = (q, r)
        if coord in layout.water:
            canonical, steps = canonicalize_mask(_raw_mask(coord, layout.water))
            compositor.draw(images[f"terrains/water/{mask_name(canonical)}.png"], q, r,
                            -steps * 60.0, overscan=ROTATED_TILE_OVERSCAN)

    # ElevationEdges
    for q, r in order:
        coord = (q, r)
        level = layout.levels.get(coord, 0)
        for direction, neighbor in enumerate(_neighbors(q, r)):
            if neighbor not in grid_set:
                continue
            difference = level - layout.levels.get(neighbor, 0)
            if difference == 0:
                continue
            edge_type = "top" if difference > 0 else "bottom"
            edge = images.get(f"edges/{edge_type}-{direction}.png")
            if edge is not None:
                compositor.draw(edge, q, r)

    # Overlays
    for q, r in order:
        coord = (q, r)
        category = layout.overlays.get(coord)
        if category:
            prefix = f"terrains/{category}"
            variants = _variants(images, prefix)
            if variants:
                variant = select_variant(variants, biome_id, category, q, r)
                compositor.draw(images[_variant_name(prefix, variant)], q, r)

    # RoadSurface (BridgeDeck is reserved; rubble suppresses the road layer)
    for q, r in order:
        coord = (q, r)
        if coord in layout.road and layout.overlays.get(coord) != "rubble":
            canonical, steps = canonicalize_mask(_raw_mask(coord, layout.road))
            compositor.draw(images[f"terrains/road/{mask_name(canonical)}.png"], q, r,
                            -steps * 60.0, overscan=ROTATED_TILE_OVERSCAN)

    output_path.parent.mkdir(parents=True, exist_ok=True)
    compositor.canvas.convert("RGB").save(output_path, format="PNG", optimize=False, compress_level=9)


def build_preview_map_data(config: BiomeConfig) -> dict:
    layout = _preview_layout(config.supported_terrains)
    hex_data = []
    for q, r in layout.grid:
        coord = (q, r)
        terrains: list[dict] = []
        if coord in layout.water:
            terrains.append({"Type": TERRAIN_TYPE["water"], "Height": -1})
        if coord in layout.road:
            terrains.append({"Type": TERRAIN_TYPE["road"]})
        category = layout.overlays.get(coord)
        if category:
            terrains.append({"Type": TERRAIN_TYPE[category]})
        if not terrains:
            terrains.append({"Type": TERRAIN_TYPE["clear"]})
        hex_data.append(
            {
                "Coordinates": {"Q": q, "R": r},
                "Terrains": terrains,
                "Level": layout.levels.get(coord, 0),
            }
        )
    return {"Biome": require_manifest_field(config.manifest, "id"), "HexData": hex_data}


def write_preview_map_data(config: BiomeConfig, output_path: Path) -> None:
    output_path.parent.mkdir(parents=True, exist_ok=True)
    output_path.write_text(
        json.dumps(build_preview_map_data(config), indent=2) + "\n",
        encoding="utf-8",
    )
