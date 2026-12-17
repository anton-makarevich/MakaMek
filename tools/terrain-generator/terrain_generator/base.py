"""Seamless snowfield base tiles with deterministic variants."""

from __future__ import annotations

import math
from PIL import Image

from .config import BiomeConfig
from .geometry import (
    HEIGHT,
    WIDTH,
    clip_alpha_to_hex,
    edge_distance,
    is_inside_hex,
    pixel_center,
)
from .palette import palette_group
from .util import hash2, rng_for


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
    angle1 = rng.uniform(0.0, math.tau)
    angle2 = rng.uniform(0.0, math.tau)
    phase1 = rng.uniform(0.0, math.tau)
    phase2 = rng.uniform(0.0, math.tau)
    freq1 = rng.uniform(1.2, 2.2)
    freq2 = rng.uniform(2.2, 3.6)
    bands = max(2, int(recipe.get("duneBands", 5)))
    strength = float(recipe.get("driftStrength", 0.8))
    clearance = float(recipe.get("borderClearance", 1.5))
    blend_width = float(recipe.get("edgeBlend", 10.0))
    sparkle_range = recipe.get("sparkleCount", [8, 18])

    image = Image.new("RGBA", (WIDTH, HEIGHT), (0, 0, 0, 0))
    pixels = image.load()
    seed = base_seed + variant * 7919
    for y in range(HEIGHT):
        for x in range(WIDTH):
            if not is_inside_hex(x, y):
                continue
            cx, cy = pixel_center(x, y)
            edge_gap = min(edge_distance(cx, cy, direction) for direction in range(6))

            nx = (cx - WIDTH / 2.0) / (WIDTH / 2.0)
            ny = (cy - HEIGHT / 2.0) / (HEIGHT / 2.0)
            p1 = nx * math.cos(angle1) + ny * math.sin(angle1)
            p2 = nx * math.cos(angle2) + ny * math.sin(angle2)
            field = math.sin(p1 * freq1 * math.pi + phase1)
            field += 0.55 * math.sin(p2 * freq2 * math.pi + phase2)
            field += 0.25 * math.sin((nx - ny) * 3.0 + phase1 * 0.5)
            jitter = (hash2(seed, x, y) - 0.5) * 0.12
            value = ((field / 1.8) + jitter) * strength

            # Gentle fade to the main snow colour keeps tile edges indistinguishable
            # without painting a contrasting border around every hex.
            blend = max(0.0, min(1.0, (edge_gap - clearance) / blend_width))
            value = max(-1.0, min(1.0, value * blend))
            level = int(math.floor((value * 0.5 + 0.5) * bands))
            level = max(0, min(bands - 1, level))
            if level <= 0:
                color = colors["snowDeep"]
            elif level == 1:
                color = colors["snowShade"]
            elif level <= bands - 2:
                color = colors["snow"]
            else:
                color = colors["snowLight"]
            pixels[x, y] = (*color, 255)

    _add_sparkles(image, colors, rng, sparkle_range, clearance + 3.0)
    return clip_alpha_to_hex(image)


def _add_sparkles(image: Image.Image, colors: dict, rng, sparkle_range, clearance: float) -> None:
    low, high = int(sparkle_range[0]), int(sparkle_range[1])
    count = rng.randint(low, high)
    pixels = image.load()
    placed = 0
    attempts = 0
    while placed < count and attempts < count * 30:
        attempts += 1
        x = rng.randint(18, WIDTH - 18)
        y = rng.randint(12, HEIGHT - 12)
        if not is_inside_hex(x, y):
            continue
        cx, cy = pixel_center(x, y)
        if min(edge_distance(cx, cy, d) for d in range(6)) <= clearance:
            continue
        if any(
            pixels[px, py][:3] == colors["sparkle"]
            for px, py in ((x - 1, y), (x + 1, y), (x, y - 1), (x, y + 1))
            if 0 <= px < WIDTH and 0 <= py < HEIGHT
        ):
            continue
        color = colors["sparkle"] if rng.random() < 0.25 else colors["snowLight"]
        pixels[x, y] = (*color, 255)
        if rng.random() < 0.28 and x + 1 < WIDTH and is_inside_hex(x + 1, y):
            pixels[x + 1, y] = (*colors["snowLight"], 255)
        placed += 1
