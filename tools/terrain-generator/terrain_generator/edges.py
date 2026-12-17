"""Snow-capped cliff edge overlays for every hex direction.

Top and bottom images for a direction share the same support band. Across a shared
edge the high hex's top band and the low hex's bottom band both use a uniform rock
colour at the outer boundary and snow on their inner side, so the two tiles read as
one continuous slope from the high plateau down to the low snowfield.
"""

from __future__ import annotations

import math
from PIL import Image

from .config import BiomeConfig
from .geometry import (
    HEIGHT,
    WIDTH,
    edge_distance,
    edge_frame,
    edge_tangent_offset,
    pixel_center,
)
from .palette import palette_group
from .util import hash2


def generate_edge_tiles(config: BiomeConfig) -> list[tuple[str, Image.Image]]:
    recipe = config.tiles["edges"]
    colors = palette_group(config.data, "cliff")
    seed = config.seeds["edges"]
    results: list[tuple[str, Image.Image]] = []
    for direction in range(6):
        top, bottom = _generate_edge_pair(direction, recipe, colors, seed)
        results.append((f"edges/top-{direction}.png", top))
        results.append((f"edges/bottom-{direction}.png", bottom))
    return results


def _band_pixels(direction: int, recipe: dict, seed: int) -> list[tuple[int, int, float, float, float]]:
    base_depth = float(recipe.get("depth", 12.0))
    end_margin = float(recipe.get("endMargin", 0.0))
    min_depth = float(recipe.get("minDepth", 5.0))
    overdraw = float(recipe.get("overdraw", 2.5))
    _, _, _, half_len = edge_frame(direction)
    pixels: list[tuple[int, int, float, float, float]] = []
    for y in range(HEIGHT):
        for x in range(WIDTH):
            cx, cy = pixel_center(x, y)
            distance = edge_distance(cx, cy, direction)
            if distance < -overdraw:
                continue
            offset = edge_tangent_offset(cx, cy, direction)
            if abs(offset) > half_len - end_margin + overdraw:
                continue
            chunk = int(math.floor((offset + half_len) / 6.0))
            chunk_noise = hash2(seed ^ (direction * 0x45D9F3B), chunk, direction)
            wave1 = 0.5 + 0.5 * math.sin(offset * 0.26 + direction * 1.3)
            wave2 = 0.5 + 0.5 * math.sin(offset * 0.58 + chunk_noise * 3.1 + direction)
            depth_norm = 0.48 + 0.30 * wave1 + 0.24 * chunk_noise + 0.12 * wave2
            end_gap = half_len - abs(offset)
            end_scale = 0.68 + 0.32 * min(1.0, max(0.0, end_gap / 5.0))
            depth = max(min_depth, base_depth * depth_norm * end_scale)
            if distance <= depth:
                pixels.append((x, y, distance, offset, depth))
    return pixels


def _generate_edge_pair(
    direction: int,
    recipe: dict,
    colors: dict,
    seed: int,
) -> tuple[Image.Image, Image.Image]:
    band = _band_pixels(direction, recipe, seed)
    snow_cap_depth = float(recipe.get("snowCapDepth", 3.0))
    top = Image.new("RGBA", (WIDTH, HEIGHT), (0, 0, 0, 0))
    bottom = Image.new("RGBA", (WIDTH, HEIGHT), (0, 0, 0, 0))
    top_pixels = top.load()
    bottom_pixels = bottom.load()
    edge_key = min(direction, (direction + 3) % 6)
    rock_seed = seed ^ (edge_key * 0x9E3779B1)

    for x, y, distance, offset, depth in band:
        abs_offset = abs(offset)
        chunk = int(math.floor(abs_offset / 5.0))
        chunk_noise = hash2(rock_seed, chunk, edge_key)
        inner_lip = depth - distance
        snow_line = snow_cap_depth * (
            0.78
            + 0.34 * math.sin(abs_offset * 0.21 + edge_key * 1.3)
            + 0.24 * (chunk_noise - 0.5)
        )
        snow_line = max(1.4, snow_line)

        if inner_lip <= snow_line:
            top_color = colors["snowCap"] if inner_lip <= snow_line * 0.54 else colors["snowShade"]
            bottom_color = colors["snowCap"] if inner_lip <= snow_line * 0.46 else colors["snowShade"]
        else:
            # Irregular vertical rock striations: the colour varies continuously along the
            # edge (perpendicular to it) and is symmetric in tangent offset with one seed per
            # opposite-edge pair, so top and bottom bands meet with matching columns.
            stripe = (
                0.62 * math.sin(abs_offset * 0.86 + edge_key * 1.7 + chunk_noise * 1.9)
                + 0.26 * math.sin(abs_offset * 1.93 + edge_key * 0.8)
                + 0.12 * (chunk_noise * 2.0 - 1.0)
            )
            if stripe > 0.36:
                rock_color = colors["rockLight"]
            elif stripe < -0.34:
                rock_color = colors["rockDark"]
            else:
                rock_color = colors["rockMid"]
            top_color = rock_color
            bottom_color = rock_color
        top_pixels[x, y] = (*top_color, 255)
        bottom_pixels[x, y] = (*bottom_color, 255)

    return top, bottom
