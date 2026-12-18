"""Seamless snowfield base tiles with deterministic variants.

The texture is statistically stationary: fine, low-contrast, wind-streaked grain that looks the
same everywhere in the tile, right up to the hex edge. Large features or a fade towards a flat
border colour would make every hex readable as a cell; a stationary texture lets neighbouring
variants meet without a visible seam, the same way the reference grassland texture does. The wind
direction is shared by all variants so streaks stay parallel across hexes.

The tile bleeds only into the neighbours drawn after it (which paint over the excess), so it never
covers content already drawn in the hexes above, such as their water, roads or cliff bands.
"""

from __future__ import annotations

import math
from PIL import Image

from .config import BiomeConfig
from .geometry import (
    HEIGHT,
    LATER_NEIGHBOUR_DIRECTIONS,
    WIDTH,
    clip_alpha_to_hex,
    edge_distance,
    is_inside_bleed,
    pixel_center,
)
from .palette import palette_group
from .util import hash2, rng_for, value_noise_2d


def generate_base_variants(config: BiomeConfig) -> list[tuple[str, Image.Image]]:
    recipe = config.tiles["base"]
    variant_count = int(recipe["variants"])
    base_seed = config.seeds["base"]
    results: list[tuple[str, Image.Image]] = []
    for variant in range(variant_count):
        name = "base.png" if variant == 0 else f"base-{variant}.png"
        results.append((name, _generate_base(config, recipe, base_seed, variant)))
    return results


def _generate_base(config: BiomeConfig, recipe: dict, base_seed: int, variant: int) -> Image.Image:
    colors = palette_group(config.data, "base")
    rng = rng_for(base_seed, variant)
    bleed = config.bleed
    wind = math.radians(float(recipe.get("windAngle", 18.0)))
    stretch = float(recipe.get("streakStretch", 2.6))
    coarse_scale = float(recipe.get("coarseScale", 9.0))
    fine_scale = float(recipe.get("fineScale", 3.2))
    jitter_amount = float(recipe.get("jitter", 0.18))
    shade_below = float(recipe.get("shadeBelow", 0.30))
    deep_below = float(recipe.get("deepBelow", 0.17))
    light_above = float(recipe.get("lightAbove", 0.72))
    sparkle_range = recipe.get("sparkleCount", [8, 18])

    cos_w = math.cos(wind)
    sin_w = math.sin(wind)
    seed = (base_seed + variant * 7919) & 0xFFFFFFFF
    coarse_seed = seed ^ 0x51ED270B
    fine_seed = seed ^ 0x2C1B3C6D

    image = Image.new("RGBA", (WIDTH, HEIGHT), (0, 0, 0, 0))
    pixels = image.load()
    for y in range(HEIGHT):
        for x in range(WIDTH):
            if not is_inside_bleed(x, y, bleed, LATER_NEIGHBOUR_DIRECTIONS):
                continue
            cx, cy = pixel_center(x, y)
            along = cx * cos_w + cy * sin_w
            across = -cx * sin_w + cy * cos_w
            coarse = value_noise_2d(coarse_seed, along / (coarse_scale * stretch), across / coarse_scale)
            fine = value_noise_2d(fine_seed, along / (fine_scale * stretch), across / fine_scale)
            jitter = hash2(seed, x, y) - 0.5
            value = 0.62 * coarse + 0.38 * fine + jitter * jitter_amount
            if value < deep_below:
                color = colors["snowDeep"]
            elif value < shade_below:
                color = colors["snowShade"]
            elif value > light_above:
                color = colors["snowLight"]
            else:
                color = colors["snow"]
            pixels[x, y] = (*color, 255)

    _add_sparkles(image, colors, rng, sparkle_range, bleed)
    return clip_alpha_to_hex(image, bleed, LATER_NEIGHBOUR_DIRECTIONS)


def _add_sparkles(image: Image.Image, colors: dict, rng, sparkle_range, bleed: float) -> None:
    low, high = int(sparkle_range[0]), int(sparkle_range[1])
    count = rng.randint(low, high)
    pixels = image.load()
    placed = 0
    attempts = 0
    while placed < count and attempts < count * 30:
        attempts += 1
        x = rng.randint(2, WIDTH - 3)
        y = rng.randint(2, HEIGHT - 3)
        cx, cy = pixel_center(x, y)
        if min(edge_distance(cx, cy, d) for d in range(6)) <= 2.0:
            continue
        if any(
            pixels[px, py][:3] == colors["sparkle"]
            for px, py in ((x - 1, y), (x + 1, y), (x, y - 1), (x, y + 1))
            if 0 <= px < WIDTH and 0 <= py < HEIGHT
        ):
            continue
        color = colors["sparkle"] if rng.random() < 0.25 else colors["snowLight"]
        pixels[x, y] = (*color, 255)
        if rng.random() < 0.28 and is_inside_bleed(x + 1, y, bleed, LATER_NEIGHBOUR_DIRECTIONS):
            pixels[x + 1, y] = (*colors["snowLight"], 255)
        placed += 1
