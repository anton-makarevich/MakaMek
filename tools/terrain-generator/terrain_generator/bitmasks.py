"""Bitmask terrain tiles: liquid water and snowy road/bridge textures."""

from __future__ import annotations

import math
from PIL import Image

from .config import BiomeConfig
from .geometry import (
    CENTER,
    CANONICAL_MASKS,
    HEIGHT,
    WIDTH,
    active_directions,
    clip_alpha_to_hex,
    edge_distance,
    edge_frame,
    edge_tangent_offset,
    is_inside_hex,
    mask_name,
    pixel_center,
)
from .palette import palette_group
from .util import hash2, rng_for


def _segment_distance(
    px: float,
    py: float,
    ax: float,
    ay: float,
    bx: float,
    by: float,
) -> float:
    """Return the distance from a point to a line segment (rounded endpoints)."""
    dx = bx - ax
    dy = by - ay
    length_sq = dx * dx + dy * dy
    if length_sq == 0:
        return math.hypot(px - ax, py - ay)
    t = max(0.0, min(1.0, ((px - ax) * dx + (py - ay) * dy) / length_sq))
    qx = ax + dx * t
    qy = ay + dy * t
    return math.hypot(px - qx, py - qy)


def generate_water_tiles(config: BiomeConfig) -> list[tuple[str, Image.Image]]:
    recipe = config.tiles["water"]
    colors = palette_group(config.data, "water")
    base_colors = palette_group(config.data, "base")
    seed = config.seeds["water"]
    results = []
    for mask in CANONICAL_MASKS:
        image = _generate_water_tile(mask, recipe, colors, base_colors, seed)
        results.append((f"terrains/water/{mask_name(mask)}.png", image))
    return results


def _mix(a: tuple[int, int, int], b: tuple[int, int, int], amount: float) -> tuple[int, int, int]:
    return (
        int(round(a[0] + (b[0] - a[0]) * amount)),
        int(round(a[1] + (b[1] - a[1]) * amount)),
        int(round(a[2] + (b[2] - a[2]) * amount)),
    )


def _softmin_pair(first: float, second: float, softness: float) -> float:
    smaller = min(first, second)
    larger = max(first, second)
    return smaller - math.log1p(math.exp(-softness * (larger - smaller))) / softness


def _generate_water_tile(
    mask: int,
    recipe: dict,
    colors: dict,
    base_colors: dict,
    seed: int,
) -> Image.Image:
    active = set(active_directions(mask))
    inactive = [direction for direction in range(6) if direction not in active]
    shore_inset = float(recipe.get("shoreInset", 6.5))
    shore_amplitude = float(recipe.get("shoreAmplitude", 1.9))
    shore_taper = float(recipe.get("shoreTaper", 12.0))
    minimum_shore = float(recipe.get("minimumShore", 2.4))
    corner_bump = float(recipe.get("cornerBump", 3.5))
    corner_softness = float(recipe.get("cornerSoftness", 0.35))
    channel_half_width = float(recipe.get("channelHalfWidth", 16.0))
    channel_length = float(recipe.get("channelLength", 14.0))
    seam_width = float(recipe.get("seamWidth", 3.0))
    rim_width = float(recipe.get("rimWidth", 1.4))
    bank_width = float(recipe.get("bankWidth", 1.4))
    seam_color = colors["seam"]
    image = Image.new("RGBA", (WIDTH, HEIGHT), (0, 0, 0, 0))
    pixels = image.load()

    shore_rng = rng_for(seed, mask * 13 + 7)
    shore_phases = [
        (shore_rng.uniform(0.0, math.tau), shore_rng.uniform(0.0, math.tau))
        for _ in range(6)
    ]
    half_lengths = [edge_frame(direction)[3] for direction in range(6)]

    for y in range(HEIGHT):
        for x in range(WIDTH):
            if not is_inside_hex(x, y):
                continue
            cx, cy = pixel_center(x, y)
            distances = [edge_distance(cx, cy, direction) for direction in range(6)]
            active_edge_distance = min(
                (distances[direction] for direction in active),
                default=999.0,
            )

            margins: list[float] = []
            for direction in range(6):
                distance = distances[direction]
                if direction in active:
                    margins.append(distance)
                    continue
                offset = edge_tangent_offset(cx, cy, direction)
                p1, p2 = shore_phases[direction]
                wave = (
                    shore_amplitude * math.sin(offset * 0.19 + p1)
                    + shore_amplitude * 0.45 * math.sin(offset * 0.10 + p2)
                    + shore_amplitude * 0.25 * math.sin(offset * 0.31 + p1 * 0.7 + p2)
                )
                # The inset grows near edge endpoints so the coast curves into the water
                # around a connected edge's shoulders (centred in the land/outside the water),
                # and both tiles share the same rounded corner shape.
                end_gap = half_lengths[direction] - abs(offset)
                ramp = min(1.0, max(0.0, end_gap / shore_taper))
                ramp = ramp * ramp * (3.0 - 2.0 * ramp)
                threshold = shore_inset + corner_bump * (1.0 - ramp) + wave * ramp
                threshold = max(minimum_shore, threshold)
                margins.append(distance - threshold)

            # Straight connection channels perpendicular to each active edge. They merge into
            # the rounded water body deeper inside the tile and give connected tiles a straight
            # shoreline across the shared edge.
            channel_water = False
            channel_bank_distance = 999.0
            for direction in active:
                distance = distances[direction]
                abs_offset = abs(edge_tangent_offset(cx, cy, direction))
                if distance >= 0.0 and distance <= channel_length and abs_offset <= channel_half_width:
                    channel_water = True
                if distance >= 0.0:
                    side_excess = max(0.0, abs_offset - channel_half_width)
                    end_excess = max(0.0, distance - channel_length)
                    bank_distance = math.hypot(side_excess, end_excess)
                    channel_bank_distance = min(channel_bank_distance, bank_distance)

            ordered = sorted(range(6), key=lambda direction: margins[direction])
            first_edge, second_edge = ordered[0], ordered[1]
            if first_edge in active and second_edge in active:
                limiting_margin = margins[first_edge]
            else:
                limiting_margin = _softmin_pair(
                    margins[first_edge],
                    margins[second_edge],
                    corner_softness,
                )

            if not channel_water and limiting_margin < 0.0:
                bank_distance = -limiting_margin
                draw_bank = bank_distance <= bank_width
                if channel_bank_distance <= bank_width:
                    draw_bank = True
                    bank_distance = min(bank_distance, channel_bank_distance)
                if draw_bank:
                    bank_color = (
                        base_colors["snowLight"]
                        if bank_distance <= bank_width * 0.62
                        else base_colors["snowShade"]
                    )
                    pixels[x, y] = (*bank_color, 255)
                continue

            if active and active_edge_distance <= seam_width:
                pixels[x, y] = (*seam_color, 255)
                continue

            min_inactive_margin = min(
                (margins[direction] for direction in inactive),
                default=999.0,
            )
            if not channel_water and min_inactive_margin <= rim_width:
                pixels[x, y] = (*colors["shallow"], 255)
                continue

            # Flat, rotation-safe water with only a very subtle fine grain, matching the
            # reference grassland water instead of a directional pattern.
            grain = hash2(seed, x, y)
            base = colors["mid"]
            if grain < 0.22:
                amount = 0.08
                if active:
                    amount *= max(0.0, min(1.0, (active_edge_distance - seam_width) / 4.0))
                color = _mix(base, colors["shallow"], amount)
            elif grain > 0.78:
                amount = 0.08
                if active:
                    amount *= max(0.0, min(1.0, (active_edge_distance - seam_width) / 4.0))
                color = _mix(base, colors["deep"], amount)
            else:
                color = base
            pixels[x, y] = (*color, 255)

    return clip_alpha_to_hex(image)


def generate_road_tiles(config: BiomeConfig) -> list[tuple[str, Image.Image]]:
    recipe = config.tiles["road"]
    colors = palette_group(config.data, "road")
    seed = config.seeds["road"]
    results = []
    for mask in CANONICAL_MASKS:
        image = _generate_road_tile(mask, recipe, colors, seed)
        results.append((f"terrains/road/{mask_name(mask)}.png", image))
    return results


def _edge_midpoint_extended(direction: int) -> tuple[float, float]:
    mid, _, inward, _ = edge_frame(direction)
    return mid[0] - inward[0] * 4.0, mid[1] - inward[1] * 4.0


def _road_segments(active: list[int]) -> list[tuple[float, float, float, float]]:
    if len(active) == 2:
        # A quadratic Bezier through the hex centre rounds both edges of a turn while
        # meeting each shared edge perpendicularly at its midpoint.
        dir_a, dir_b = active
        mid_a, _, _, _ = edge_frame(dir_a)
        mid_b, _, _, _ = edge_frame(dir_b)
        start = _edge_midpoint_extended(dir_a)
        end = _edge_midpoint_extended(dir_b)
        points: list[tuple[float, float]] = [start]
        samples = 24
        for index in range(samples + 1):
            t = index / samples
            one_minus = 1.0 - t
            x = one_minus * one_minus * mid_a[0] + 2 * one_minus * t * CENTER[0] + t * t * mid_b[0]
            y = one_minus * one_minus * mid_a[1] + 2 * one_minus * t * CENTER[1] + t * t * mid_b[1]
            points.append((x, y))
        points.append(end)
        return [(points[i][0], points[i][1], points[i + 1][0], points[i + 1][1]) for i in range(len(points) - 1)]
    return [(CENTER[0], CENTER[1], *_edge_midpoint_extended(direction)) for direction in active]


def _generate_road_tile(mask: int, recipe: dict, colors: dict, seed: int) -> Image.Image:
    active = active_directions(mask)
    half_width = float(recipe.get("halfWidth", 5.6))
    rut_inner = float(recipe.get("rutInner", 1.15))
    rut_outer = float(recipe.get("rutOuter", 3.0))
    shoulder = float(recipe.get("shoulder", 1.2))
    interior_clearance = float(recipe.get("interiorClearance", 9.0))

    if not active:
        return _generate_road_turnpad(recipe, colors, seed)

    segments = _road_segments(active)
    image = Image.new("RGBA", (WIDTH, HEIGHT), (0, 0, 0, 0))
    pixels = image.load()
    for y in range(HEIGHT):
        for x in range(WIDTH):
            if not is_inside_hex(x, y):
                continue
            cx, cy = pixel_center(x, y)
            best_distance = 999.0
            for ax, ay, bx, by in segments:
                distance = _segment_distance(cx, cy, ax, ay, bx, by)
                if distance < best_distance:
                    best_distance = distance
            if best_distance > half_width:
                continue

            absolute_offset = best_distance
            if absolute_offset >= half_width - shoulder:
                color = colors["edge"]
            elif rut_inner <= absolute_offset <= rut_outer:
                if (rut_inner + rut_outer) * 0.5 - 0.35 <= absolute_offset <= (rut_inner + rut_outer) * 0.5 + 0.35:
                    color = colors["rutDark"]
                else:
                    color = colors["rut"]
            elif absolute_offset <= 1.0:
                color = colors["packedLight"]
            else:
                color = colors["packed"]

            edge_gap = min(edge_distance(cx, cy, direction) for direction in active)
            if edge_gap > interior_clearance:
                # Small deterministic snow chips only in the interior, never at a seam.
                if color == colors["packed"] and hash2(seed ^ mask, x, y) < 0.05:
                    color = colors["packedLight"]
                elif color == colors["rut"] and hash2(seed ^ (mask * 13), x, y) < 0.08:
                    color = colors["rutDark"]
            pixels[x, y] = (*color, 255)

    return clip_alpha_to_hex(image)


def _generate_road_turnpad(recipe: dict, colors: dict, seed: int) -> Image.Image:
    radius_outer = float(recipe.get("turnpadRadius", 10.0))
    image = Image.new("RGBA", (WIDTH, HEIGHT), (0, 0, 0, 0))
    pixels = image.load()
    for y in range(HEIGHT):
        for x in range(WIDTH):
            if not is_inside_hex(x, y):
                continue
            cx, cy = pixel_center(x, y)
            radius = math.hypot(cx - CENTER[0], cy - CENTER[1])
            if radius > radius_outer:
                continue
            if radius >= radius_outer - 1.0:
                color = colors["edge"]
            elif radius <= 3.0:
                color = colors["packedLight"] if hash2(seed, x, y) < 0.7 else colors["packed"]
            elif 4.3 <= radius <= 6.4:
                color = colors["rutDark"] if 5.1 <= radius <= 5.7 else colors["rut"]
            else:
                color = colors["packed"]
            pixels[x, y] = (*color, 255)
    return clip_alpha_to_hex(image)
