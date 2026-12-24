"""Sprite-composited terrain overlays (woods, rough, rubble)."""

from __future__ import annotations

import io
import math
import zipfile

from PIL import Image, ImageChops, ImageDraw, ImageFilter

from .config import REPO_ROOT, BiomeConfig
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
) -> list[tuple[str, Image.Image | bytes]]:
    results: list[tuple[str, Image.Image | bytes]] = []
    overlays = config.tiles["overlays"]
    supported = config.supported_terrains
    for category, recipe in overlays.items():
        if supported is not None and category not in supported:
            continue
        variant_count = int(recipe["variants"])
        if recipe.get("layout") == "import":
            results.extend(_import_overlay_variants(category, recipe, variant_count))
            continue
        base_seed = config.seeds[category]
        for variant in range(variant_count):
            name = _variant_name(category, variant)
            results.append(
                (
                    f"terrains/{name}",
                    _LAYOUTS[recipe.get("layout", "scatter")](config, recipe, library, base_seed, variant),
                )
            )
    return results


def _variant_name(prefix: str, variant: int) -> str:
    return f"{prefix}.png" if variant == 0 else f"{prefix}-{variant}.png"


def _import_overlay_variants(category: str, recipe: dict, variant_count: int) -> list[tuple[str, Image.Image | bytes]]:
    """Import overlay tiles from an existing MMTX package (e.g. the grasslands rough and rubble art).

    Third-party pixels are never resampled or edited. With ``scale`` 1 (default) the PNG bytes are
    copied verbatim. A smaller ``scale`` centres the untouched source pixels on a proportionally
    larger transparent canvas; the engine draws every tile into the same hex rect, so the feature
    renders smaller and the scaling is done by the renderer, exactly as for the original tile."""
    source = REPO_ROOT / recipe["source"]
    prefix = recipe.get("sourceName", category)
    scale = float(recipe.get("scale", 1.0))
    if not 0.0 < scale <= 1.0:
        raise ValueError(f"overlay {category!r}: import scale must be in (0, 1], got {scale}")
    results: list[tuple[str, Image.Image | bytes]] = []
    with zipfile.ZipFile(source) as archive:
        available = set(archive.namelist())
        for variant in range(variant_count):
            source_name = f"terrains/{_variant_name(prefix, variant)}"
            if source_name not in available:
                raise ValueError(f"{source}: overlay {category!r} import is missing {source_name}")
            data = archive.read(source_name)
            if scale < 1.0:
                data = _pad_to_scale(data, scale)
            results.append((f"terrains/{_variant_name(category, variant)}", data))
    return results


def _pad_to_scale(data: bytes, scale: float) -> Image.Image:
    with Image.open(io.BytesIO(data)) as source_image:
        source = source_image.convert("RGBA")  # lossless: palette PNGs expand to identical pixels
    width, height = source.size
    # Even padding keeps the source centred on whole pixels; the aspect ratio is preserved so the
    # engine's stretch into the hex rect is the same as for the original tile.
    canvas_width = width + 2 * round((width / scale - width) / 2)
    canvas_height = height + 2 * round((canvas_width * height / width - height) / 2)
    canvas = Image.new("RGBA", (canvas_width, canvas_height), (0, 0, 0, 0))
    canvas.paste(source, ((canvas_width - width) // 2, (canvas_height - height) // 2))
    return canvas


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


_TRANSPOSES = (
    None,
    Image.Transpose.ROTATE_90,
    Image.Transpose.ROTATE_180,
    Image.Transpose.ROTATE_270,
    Image.Transpose.FLIP_LEFT_RIGHT,
    Image.Transpose.FLIP_TOP_BOTTOM,
    Image.Transpose.TRANSPOSE,
    Image.Transpose.TRANSVERSE,
)


def _generate_forest_overlay(
    config: BiomeConfig,
    recipe: dict,
    library: SpriteLibrary,
    base_seed: int,
    variant: int,
) -> Image.Image:
    """Coverage-driven woods: trees are added where they overlap existing canopy least until a
    target share of the hex is covered, so heavy and light woods differ by density rather than by
    a fixed tree count, and the canopy spreads over the whole hex instead of a central cluster.

    Top-down canopies are radial, so sprites are varied by lossless 90-degree rotations and flips.
    Shadows follow each tree's silhouette, offset down-right; an optional forest-floor tint darkens
    the ground under dense canopy.
    """
    rng = rng_for(base_seed, variant)
    sprites = recipe["sprites"]
    coverage_target = float(recipe.get("coverage", 0.5))
    max_overlap = float(recipe.get("maxOverlap", 0.3))
    edge_margin = float(recipe.get("edgeMargin", 1.0))
    max_trees = int(recipe.get("maxTrees", 14))
    attempts = int(recipe.get("attempts", 60))
    centre_bias = float(recipe.get("centreBias", 0.0))
    shadow_offset = recipe.get("shadowOffset", [2, 3])
    shadow_alpha = int(recipe.get("shadowAlpha", 90))
    floor_alpha = int(recipe.get("floorAlpha", 0))
    base_colors = palette_group(config.data, "base")

    hex_alpha = _hex_area_mask()
    hex_area = sum(1 for value in hex_alpha.tobytes() if value)
    canopy = Image.new("L", (WIDTH, HEIGHT), 0)
    placements: list[tuple[int, int, Image.Image]] = []
    smallest = min(sprites, key=lambda descriptor: library.load(descriptor["set"], descriptor["file"]).size[0])

    while len(placements) < max_trees and _coverage(canopy, hex_alpha, hex_area) < coverage_target:
        descriptor = _weighted_sprite(rng, sprites)
        placed = _place_tree(rng, library, descriptor, canopy, edge_margin, max_overlap, attempts, centre_bias)
        if placed is None and descriptor is not smallest:
            placed = _place_tree(rng, library, smallest, canopy, edge_margin, max_overlap, attempts, centre_bias)
        if placed is None:
            break
        left, top, sprite = placed
        canopy.paste(255, (left, top), sprite.getchannel("A").point(lambda value: 255 if value >= 128 else 0))
        placements.append(placed)

    placements.sort(key=lambda item: item[1] + item[2].size[1])
    result = Image.new("RGBA", (WIDTH, HEIGHT), (0, 0, 0, 0))
    if floor_alpha > 0 and placements:
        floor_mask = canopy.filter(ImageFilter.BoxBlur(1))
        floor = Image.new("RGBA", (WIDTH, HEIGHT), (*base_colors["snowShade"], 0))
        floor.putalpha(floor_mask.point(lambda value: value * floor_alpha // 255))
        result.alpha_composite(floor)
    shadow_layer = Image.new("RGBA", (WIDTH, HEIGHT), (0, 0, 0, 0))
    for left, top, sprite in placements:
        silhouette = Image.new("RGBA", sprite.size, (*base_colors["snowDeep"], 0))
        silhouette.putalpha(sprite.getchannel("A").point(lambda value: shadow_alpha if value >= 128 else 0))
        shadow_layer.alpha_composite(silhouette, (left + int(shadow_offset[0]), top + int(shadow_offset[1])))
    result.alpha_composite(shadow_layer)
    for left, top, sprite in placements:
        result.alpha_composite(sprite, (left, top))
    return clip_alpha_to_hex(result)


def _hex_area_mask() -> Image.Image:
    mask = Image.new("L", (WIDTH, HEIGHT), 0)
    pixels = mask.load()
    for y in range(HEIGHT):
        for x in range(WIDTH):
            if is_inside_hex(x, y):
                pixels[x, y] = 255
    return mask


def _coverage(canopy: Image.Image, hex_alpha: Image.Image, hex_area: int) -> float:
    covered = ImageChops.multiply(canopy, hex_alpha)
    return sum(1 for value in covered.tobytes() if value) / hex_area


def _place_tree(
    rng,
    library: SpriteLibrary,
    descriptor: dict,
    canopy: Image.Image,
    edge_margin: float,
    max_overlap: float,
    attempts: int,
    centre_bias: float,
) -> tuple[int, int, Image.Image] | None:
    """Best of ``attempts`` random spots, scored by canopy overlap plus a pull towards the hex centre
    (``centre_bias`` per half hex width); pure overlap minimisation pushes trees to the rim and
    leaves an empty middle."""
    source = library.load(descriptor["set"], descriptor["file"])
    transpose = _TRANSPOSES[rng.randrange(len(_TRANSPOSES))]
    sprite = source.transpose(transpose) if transpose is not None else source.copy()
    width, height = sprite.size
    radius = min(width, height) * 0.5 * 0.8
    sprite_alpha = sprite.getchannel("A").point(lambda value: 255 if value >= 128 else 0)
    sprite_area = sum(1 for value in sprite_alpha.tobytes() if value) or 1

    best = None
    best_overlap = math.inf
    best_score = math.inf
    for _ in range(attempts):
        cx = rng.uniform(radius * 0.6, WIDTH - radius * 0.6)
        cy = rng.uniform(radius * 0.6, HEIGHT - radius * 0.6)
        if min(edge_distance(cx, cy, direction) for direction in range(6)) < radius + edge_margin:
            continue
        left = int(round(cx - width / 2))
        top = int(round(cy - height / 2))
        region = canopy.crop((left, top, left + width, top + height))
        overlap = sum(1 for value in ImageChops.multiply(region, sprite_alpha).tobytes() if value) / sprite_area
        if overlap > max_overlap:
            continue
        score = overlap + centre_bias * math.hypot(cx - CENTER[0], cy - CENTER[1]) / (WIDTH * 0.5)
        if score < best_score:
            best_score = score
            best_overlap = overlap
            best = (left, top, sprite)
    if best is None or best_overlap > max_overlap:
        return None
    return best


_LAYOUTS = {
    "scatter": _generate_overlay,
    "forest": _generate_forest_overlay,
}
