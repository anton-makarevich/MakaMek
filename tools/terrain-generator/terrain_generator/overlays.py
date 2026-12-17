"""Sprite-composited terrain overlays (woods, rough, rubble)."""

from __future__ import annotations

from PIL import Image, ImageDraw

from .config import BiomeConfig
from .geometry import (
    CENTER,
    HEIGHT,
    WIDTH,
    clip_alpha_to_hex,
    edge_distance,
    is_inside_hex,
    pixel_center,
)
from .palette import palette_group
from .sprites import SpriteLibrary
from .util import rng_for


def generate_overlay_variants(
    config: BiomeConfig,
    library: SpriteLibrary,
) -> list[tuple[str, Image.Image]]:
    results: list[tuple[str, Image.Image]] = []
    overlays = config.tiles["overlays"]
    for category, recipe in overlays.items():
        variant_count = int(recipe["variants"])
        base_seed = config.seeds[category]
        for variant in range(variant_count):
            name = f"{category}.png" if variant == 0 else f"{category}-{variant}.png"
            results.append(
                (
                    f"terrains/{name}",
                    _generate_overlay(config, recipe, library, base_seed, variant),
                )
            )
    return results


def _weighted_sprite(rng, sprites: list[dict]) -> dict:
    total = sum(float(sprite.get("weight", 1.0)) for sprite in sprites)
    pick = rng.uniform(0.0, total)
    cursor = 0.0
    for sprite in sprites:
        cursor += float(sprite.get("weight", 1.0))
        if pick <= cursor:
            return sprite
    return sprites[-1]


def _generate_overlay(
    config: BiomeConfig,
    recipe: dict,
    library: SpriteLibrary,
    base_seed: int,
    variant: int,
) -> Image.Image:
    rng = rng_for(base_seed, variant)
    sprites = recipe["sprites"]
    count_low, count_high = recipe.get("count", [3, 5])
    count = rng.randint(int(count_low), int(count_high))
    spread = float(recipe.get("spread", 0.72))
    shadow_enabled = bool(recipe.get("shadow", True))
    base_colors = palette_group(config.data, "base")
    shadow_color = (*base_colors["snowDeep"], 88)

    placements: list[tuple[int, int, Image.Image]] = []
    for _ in range(count):
        descriptor = _weighted_sprite(rng, sprites)
        sprite = library.load(descriptor["set"], descriptor["file"]).copy()
        width, height = sprite.size
        anchor = _choose_anchor(rng, spread, width, height, placements, descriptor.get("avoidOverlap", True))
        placements.append((anchor[0], anchor[1], sprite))

    # Back-to-front: higher anchors (closer to bottom) paint last.
    placements.sort(key=lambda item: item[1])

    canvas = Image.new("RGBA", (WIDTH, HEIGHT), (0, 0, 0, 0))
    shadow_layer = Image.new("RGBA", (WIDTH, HEIGHT), (0, 0, 0, 0))
    shadow_draw = ImageDraw.Draw(shadow_layer)
    for anchor_x, anchor_y, sprite in placements:
        width, height = sprite.size
        left = anchor_x - width // 2
        top = anchor_y - height // 2
        if shadow_enabled:
            shadow_box = (
                left + 1,
                top + 2,
                left + width - 1,
                top + height,
            )
            shadow_draw.ellipse(shadow_box, fill=shadow_color)
        canvas.alpha_composite(sprite, (left, top))

    result = Image.new("RGBA", (WIDTH, HEIGHT), (0, 0, 0, 0))
    result.alpha_composite(shadow_layer)
    result.alpha_composite(canvas)
    return clip_alpha_to_hex(result)


def _choose_anchor(
    rng,
    spread: float,
    sprite_width: int,
    sprite_height: int,
    existing: list[tuple[int, int, Image.Image]],
    avoid_overlap: bool,
) -> tuple[int, int]:
    half_w = max(2, sprite_width // 3)
    half_h = max(2, sprite_height // 3)
    min_x = int(CENTER[0] - 30 * spread)
    max_x = int(CENTER[0] + 30 * spread)
    min_y = int(CENTER[1] - 27 * spread)
    max_y = int(CENTER[1] + 27 * spread)

    best = (int(CENTER[0]), int(CENTER[1]))
    best_score = -1.0
    for _ in range(48):
        x = rng.randint(min_x, max_x)
        y = rng.randint(min_y, max_y)
        if not is_inside_hex(x, y):
            continue
        cx, cy = pixel_center(x, y)
        if min(edge_distance(cx, cy, d) for d in range(6)) < 4.0:
            continue
        # Keep sprites from hanging too far over the hex silhouette.
        corners = (
            (x - half_w, y - half_h),
            (x + half_w, y - half_h),
            (x - half_w, y + half_h),
            (x + half_w, y + half_h),
        )
        if not all(is_inside_hex(int(px), int(py)) for px, py in corners):
            continue
        if not avoid_overlap or not existing:
            return x, y
        closest = min(
            ((x - ox) ** 2 + (y - oy) ** 2) ** 0.5
            for ox, oy, _ in existing
        )
        if closest > best_score:
            best_score = closest
            best = (x, y)
        if closest >= (sprite_width + sprite_height) * 0.28:
            return x, y
    return best
