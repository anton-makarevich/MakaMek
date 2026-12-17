"""Contact-sheet and synthetic map previews for visual QA."""

from __future__ import annotations

import hashlib
import io
import json
from pathlib import Path

from PIL import Image, ImageDraw, ImageFont

from .config import BiomeConfig
from .geometry import WIDTH, HEIGHT, CENTER, canonicalize_mask, mask_name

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
        sheet.alpha_composite(images[name], (origin_x, origin_y))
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


def _preview_layout():
    grid = [(q, r) for q in range(1, 7) for r in range(1, 6)]
    water_cells = {(3, 1), (4, 1), (5, 1), (4, 2), (5, 2), (6, 2)}
    road_cells = {(1, 3), (2, 3), (3, 3), (4, 3), (5, 3), (6, 3)}
    elevated = {(1, 1), (2, 1), (1, 2), (2, 2)}
    overlay_cells = {
        (3, 2): "rough",
        (1, 4): "heavywoods",
        (2, 4): "lightwoods",
        (3, 4): "rough",
        (4, 4): "rubble",
        (5, 4): "rough",
        (6, 4): "rubble",
        (1, 5): "heavywoods",
        (2, 5): "lightwoods",
        (3, 5): "rough",
        (4, 5): "rubble",
        (5, 5): "heavywoods",
        (6, 5): "lightwoods",
    }
    return grid, water_cells, road_cells, elevated, overlay_cells


def build_preview_map(
    config: BiomeConfig,
    files: dict[str, bytes],
    output_path: Path,
) -> None:
    images = _decode_images(files)
    biome_id = config.manifest["id"]
    overlays = config.tiles["overlays"]
    grid, water_cells, road_cells, elevated, overlay_cells = _preview_layout()

    min_x = min(q * 75 for q, _ in grid) - 55
    min_y = min(r * 86.6025403784 - (43.3012701892 if q % 2 else 0.0) for q, r in grid) - 50
    max_x = max(q * 75 + 75 for q, _ in grid) + 55
    max_y = max(r * 86.6025403784 - (43.3012701892 if q % 2 else 0.0) + 87 for q, r in grid) + 55
    canvas = Image.new("RGBA", (int(max_x - min_x), int(max_y - min_y)), (18, 25, 31, 255))

    base_variants = [0, 1, 2, 3]
    overlay_variants = {name: list(range(int(recipe["variants"]))) for name, recipe in overlays.items()}

    def paste_tile(image: Image.Image, q: int, r: int) -> None:
        x = int(round(q * 75 - min_x))
        y = int(round(r * 86.6025403784 - (43.3012701892 if q % 2 else 0.0) - min_y))
        canvas.alpha_composite(image, (x, y))

    for q, r in grid:
        variant = select_variant(base_variants, biome_id, "base", q, r)
        name = "base.png" if variant == 0 else f"base-{variant}.png"
        paste_tile(images[name], q, r)

    for q, r in grid:
        coord = (q, r)
        high = coord in elevated
        for direction, neighbor in enumerate(_neighbors(q, r)):
            if high and neighbor not in elevated:
                paste_tile(images[f"edges/top-{direction}.png"], q, r)
            if not high and neighbor in elevated:
                paste_tile(images[f"edges/bottom-{direction}.png"], q, r)

        if coord in water_cells:
            raw = _raw_mask(coord, water_cells)
            canonical, steps = canonicalize_mask(raw)
            tile = images[f"terrains/water/{mask_name(canonical)}.png"]
            if steps:
                tile = tile.rotate(steps * 60, resample=Image.Resampling.NEAREST, center=CENTER)
            paste_tile(tile, q, r)

        category = overlay_cells.get(coord)
        if category and category in overlays:
            variant = select_variant(overlay_variants[category], biome_id, category, q, r)
            filename = f"terrains/{category}.png" if variant == 0 else f"terrains/{category}-{variant}.png"
            paste_tile(images[filename], q, r)

        if coord in road_cells:
            raw = _raw_mask(coord, road_cells)
            canonical, steps = canonicalize_mask(raw)
            tile = images[f"terrains/road/{mask_name(canonical)}.png"]
            if steps:
                tile = tile.rotate(steps * 60, resample=Image.Resampling.NEAREST, center=CENTER)
            paste_tile(tile, q, r)

    output_path.parent.mkdir(parents=True, exist_ok=True)
    canvas.convert("RGB").save(output_path, format="PNG", optimize=False, compress_level=9)


def build_preview_map_data(config: BiomeConfig) -> dict:
    grid, water_cells, road_cells, elevated, overlay_cells = _preview_layout()
    hex_data = []
    for q, r in grid:
        coord = (q, r)
        terrains: list[dict] = []
        if coord in water_cells:
            terrains.append({"Type": TERRAIN_TYPE["water"], "Height": -1})
        if coord in road_cells:
            terrains.append({"Type": TERRAIN_TYPE["road"]})
        category = overlay_cells.get(coord)
        if category:
            terrains.append({"Type": TERRAIN_TYPE[category]})
        if not terrains:
            terrains.append({"Type": TERRAIN_TYPE["clear"]})
        hex_data.append(
            {
                "Coordinates": {"Q": q, "R": r},
                "Terrains": terrains,
                "Level": 1 if coord in elevated else 0,
            }
        )
    return {"Biome": config.manifest["id"], "HexData": hex_data}


def write_preview_map_data(config: BiomeConfig, output_path: Path) -> None:
    output_path.parent.mkdir(parents=True, exist_ok=True)
    output_path.write_text(
        json.dumps(build_preview_map_data(config), indent=2) + "\n",
        encoding="utf-8",
    )
