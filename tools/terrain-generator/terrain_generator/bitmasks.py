"""Bitmask terrain tiles: liquid water and snowy road/bridge textures."""

from __future__ import annotations

from dataclasses import dataclass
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
    is_inside_bleed,
    mask_name,
    pixel_center,
)
from .palette import palette_group, parse_hex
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
        image = _generate_water_tile(mask, recipe, colors, base_colors, seed, config.bleed)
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


_OPEN_MARGIN = 999.0


def river_edges(mask: int) -> set[int]:
    """Active edges whose neighbouring edges are both inactive.

    Both hexes at the ends of such an edge are land, which the neighbour across the edge sees too,
    so every tile uses the same narrow river cross-section there and the seams still match.
    """
    return {
        direction
        for direction in active_directions(mask)
        if not mask & (1 << ((direction - 1) % 6)) and not mask & (1 << ((direction + 1) % 6))
    }


def is_river_mask(mask: int) -> bool:
    """Exactly two connections on non-adjacent edges: a river or canal segment."""
    active = active_directions(mask)
    return len(active) == 2 and river_edges(mask) == set(active)


@dataclass(frozen=True)
class _WaterShape:
    shore_inset: float
    shore_amplitude: float
    shore_taper: float
    minimum_shore: float
    corner_bump: float
    corner_softness: float
    channel_half_width: float
    channel_length: float
    river_half_width: float
    river_meander: float
    river_wobble: float
    river_end_fade: float

    @staticmethod
    def from_recipe(recipe: dict) -> "_WaterShape":
        return _WaterShape(
            shore_inset=float(recipe.get("shoreInset", 6.5)),
            shore_amplitude=float(recipe.get("shoreAmplitude", 1.9)),
            shore_taper=float(recipe.get("shoreTaper", 12.0)),
            minimum_shore=float(recipe.get("minimumShore", 2.4)),
            corner_bump=float(recipe.get("cornerBump", 3.5)),
            corner_softness=float(recipe.get("cornerSoftness", 0.35)),
            channel_half_width=float(recipe.get("channelHalfWidth", 16.0)),
            channel_length=float(recipe.get("channelLength", 30.0)),
            river_half_width=float(recipe.get("riverHalfWidth", 16.0)),
            river_meander=float(recipe.get("riverMeander", 0.1)),
            river_wobble=float(recipe.get("riverWobble", 2.2)),
            river_end_fade=float(recipe.get("riverEndFade", 9.0)),
        )


def _body_field(
    cx: float,
    cy: float,
    distances: list[float],
    open_edges: set[int],
    shape: _WaterShape,
    shore_phases: list[tuple[float, float]],
    half_lengths: list[float],
) -> float:
    """Signed distance to the rounded lake body (positive inside water)."""
    margins: list[float] = []
    for direction in range(6):
        if direction in open_edges:
            margins.append(_OPEN_MARGIN)
            continue
        offset = edge_tangent_offset(cx, cy, direction)
        p1, p2 = shore_phases[direction]
        amplitude = shape.shore_amplitude
        wave = (
            amplitude * math.sin(offset * 0.19 + p1)
            + amplitude * 0.45 * math.sin(offset * 0.10 + p2)
            + amplitude * 0.25 * math.sin(offset * 0.31 + p1 * 0.7 + p2)
        )
        # The inset grows near edge endpoints and the wave fades there, so the coast meets an
        # adjacent connected edge at a position that does not depend on the mask.
        end_gap = half_lengths[direction] - abs(offset)
        ramp = min(1.0, max(0.0, end_gap / shape.shore_taper))
        ramp = ramp * ramp * (3.0 - 2.0 * ramp)
        threshold = shape.shore_inset + shape.corner_bump * (1.0 - ramp) + wave * ramp
        margins.append(distances[direction] - max(shape.minimum_shore, threshold))
    ordered = sorted(margins)
    if ordered[1] >= _OPEN_MARGIN:
        return ordered[0]
    return _softmin_pair(ordered[0], ordered[1], shape.corner_softness)


def _channel_field(cx: float, cy: float, distance: float, direction: int, half_width: float, length: float) -> float:
    """Signed distance to a straight channel running from an edge into the tile."""
    abs_offset = abs(edge_tangent_offset(cx, cy, direction))
    side = abs_offset - half_width
    end = distance - length
    if side <= 0.0 and end <= 0.0:
        return min(-side, -end)
    return -math.hypot(max(0.0, side), max(0.0, end))


def _river_path(mask: int, shape: _WaterShape, seed: int, bleed: float) -> list[tuple[float, float, float]]:
    """Polyline ``(x, y, half_width)`` of a river between its two edge midpoints.

    Straight segments meet the edges perpendicularly at their midpoints with the nominal width;
    the meander and width variation fade in only away from the edges.
    """
    dir_a, dir_b = active_directions(mask)
    mid_a, _, inward_a, _ = edge_frame(dir_a)
    mid_b, _, inward_b, _ = edge_frame(dir_b)
    straight = (dir_b - dir_a) % 6 == 3
    rng = rng_for(seed, mask * 31 + 5)
    phase_wobble = rng.uniform(0.0, math.tau)
    phase_width = rng.uniform(0.0, math.tau)
    samples = 48
    base: list[tuple[float, float]] = []
    for index in range(samples + 1):
        t = index / samples
        if straight:
            x = mid_a[0] + (mid_b[0] - mid_a[0]) * t
            y = mid_a[1] + (mid_b[1] - mid_a[1]) * t
        else:
            u = 1.0 - t
            x = u * u * mid_a[0] + 2 * u * t * CENTER[0] + t * t * mid_b[0]
            y = u * u * mid_a[1] + 2 * u * t * CENTER[1] + t * t * mid_b[1]
        base.append((x, y))
    lengths = [0.0]
    for index in range(1, len(base)):
        lengths.append(lengths[-1] + math.hypot(base[index][0] - base[index - 1][0], base[index][1] - base[index - 1][1]))
    total = lengths[-1]

    path: list[tuple[float, float, float]] = []
    extension = bleed + 3.0
    path.append((mid_a[0] - inward_a[0] * extension, mid_a[1] - inward_a[1] * extension, shape.river_half_width))
    for index, (x, y) in enumerate(base):
        along = lengths[index]
        fade_in = min(along, total - along) / shape.river_end_fade
        fade = 0.0 if fade_in <= 0.0 else min(1.0, fade_in) ** 2 * (3.0 - 2.0 * min(1.0, fade_in))
        previous = base[max(0, index - 1)]
        following = base[min(len(base) - 1, index + 1)]
        tx = following[0] - previous[0]
        ty = following[1] - previous[1]
        tlen = math.hypot(tx, ty) or 1.0
        nx, ny = -ty / tlen, tx / tlen
        cycles = along / total
        wobble = shape.river_wobble * fade * math.sin(cycles * math.tau + phase_wobble)
        width = shape.river_half_width * (1.0 + shape.river_meander * fade * math.sin(cycles * math.tau * 2.0 + phase_width))
        path.append((x + nx * wobble, y + ny * wobble, width))
    path.append((mid_b[0] - inward_b[0] * extension, mid_b[1] - inward_b[1] * extension, shape.river_half_width))
    return path


def _river_field(cx: float, cy: float, path: list[tuple[float, float, float]]) -> float:
    best = -_OPEN_MARGIN
    for index in range(len(path) - 1):
        ax, ay, aw = path[index]
        bx, by, bw = path[index + 1]
        dx = bx - ax
        dy = by - ay
        length_sq = dx * dx + dy * dy
        t = 0.0 if length_sq == 0 else max(0.0, min(1.0, ((cx - ax) * dx + (cy - ay) * dy) / length_sq))
        distance = math.hypot(cx - (ax + dx * t), cy - (ay + dy * t))
        best = max(best, aw + (bw - aw) * t - distance)
    return best


# Signed shore distance (negative = land side) -> colour stops. Land: a light snow lip that
# fades into the base, a shaded slope and a dark wet edge at the waterline; water: a dark band
# under the bank, bright shallows, then a smooth blend into open water.
_DEFAULT_BANK_PROFILE = [
    [-4.0, "base.snowLight", 0],
    [-3.0, "base.snowLight"],
    [-1.8, "base.snowShade"],
    [-0.7, "base.snowDeep"],
    [0.0, "water.bank"],
    [1.3, "water.deep"],
    [3.0, "water.shallow"],
    [7.5, "water.mid"],
]


def _bank_profile(recipe: dict, colors: dict, base_colors: dict) -> list[tuple[float, tuple[int, int, int], int]]:
    groups = {"water": dict(colors), "base": base_colors}
    # Older palettes have no wet-edge colour: derive one by darkening deep water.
    groups["water"].setdefault("bank", _mix(colors["deep"], (0, 0, 0), 0.3))
    stops = []
    for stop in recipe.get("bankProfile", _DEFAULT_BANK_PROFILE):
        distance, reference = float(stop[0]), str(stop[1])
        alpha = int(stop[2]) if len(stop) > 2 else 255
        if reference.startswith("#"):
            color = parse_hex(reference)
        else:
            group, _, name = reference.partition(".")
            color = groups[group][name]
        stops.append((distance, color, alpha))
    stops.sort(key=lambda item: item[0])
    if stops[-1][0] <= 0.0 or stops[0][0] >= 0.0:
        raise ValueError("water.bankProfile must span the shoreline (negative and positive distances)")
    return stops


def _sample_bank_profile(stops, field: float) -> tuple[tuple[int, int, int], int]:
    for (d0, c0, a0), (d1, c1, a1) in zip(stops, stops[1:]):
        if field <= d1:
            t = (field - d0) / (d1 - d0)
            t = t * t * (3.0 - 2.0 * t)
            return _mix(c0, c1, t), int(round(a0 + (a1 - a0) * t))
    return stops[-1][1], stops[-1][2]


def _generate_water_tile(
    mask: int,
    recipe: dict,
    colors: dict,
    base_colors: dict,
    seed: int,
    bleed: float,
) -> Image.Image:
    shape = _WaterShape.from_recipe(recipe)
    active = set(active_directions(mask))
    rivers = river_edges(mask)
    open_edges = active - rivers
    inactive = [direction for direction in range(6) if direction not in active]
    river_tile = is_river_mask(mask)
    seam_width = float(recipe.get("seamWidth", 3.0))
    seam_color = colors["seam"]
    bank_stops = _bank_profile(recipe, colors, base_colors)
    bank_start = bank_stops[0][0]
    bank_end = bank_stops[-1][0]
    image = Image.new("RGBA", (WIDTH, HEIGHT), (0, 0, 0, 0))
    pixels = image.load()

    shore_rng = rng_for(seed, mask * 13 + 7)
    shore_phases = [
        (shore_rng.uniform(0.0, math.tau), shore_rng.uniform(0.0, math.tau))
        for _ in range(6)
    ]
    half_lengths = [edge_frame(direction)[3] for direction in range(6)]
    path = _river_path(mask, shape, seed, bleed) if river_tile else None

    for y in range(HEIGHT):
        for x in range(WIDTH):
            if not is_inside_bleed(x, y, bleed):
                continue
            cx, cy = pixel_center(x, y)
            distances = [edge_distance(cx, cy, direction) for direction in range(6)]
            if path is not None:
                field = _river_field(cx, cy, path)
            else:
                field = _body_field(cx, cy, distances, open_edges, shape, shore_phases, half_lengths)
                for direction in active:
                    half_width = shape.river_half_width if direction in rivers else shape.channel_half_width
                    field = max(field, _channel_field(cx, cy, distances[direction], direction, half_width, shape.channel_length))

            if field < bank_end:
                # Bank and shoreline: colour depends only on the signed shore distance, so it is
                # isotropic (rotation-safe) and continues unchanged across seams where the shore
                # field matches from both sides.
                if field >= bank_start:
                    color, alpha = _sample_bank_profile(bank_stops, field)
                    if field < 0.0 and inactive:
                        # Keep the land-side lip off edges shared with land neighbours.
                        clearance = min(distances[direction] for direction in inactive)
                        alpha = int(round(alpha * max(0.0, min(1.0, (clearance - 0.75) / 1.5))))
                    if alpha:
                        pixels[x, y] = (*color, alpha)
                continue

            active_edge_distance = min((distances[direction] for direction in active), default=_OPEN_MARGIN)
            if active and active_edge_distance <= seam_width:
                pixels[x, y] = (*seam_color, 255)
                continue

            # Flat, rotation-safe water with only a very subtle fine grain, matching the
            # reference grassland water instead of a directional pattern.
            grain = hash2(seed, x, y)
            amount = 0.08
            if active:
                amount *= max(0.0, min(1.0, (active_edge_distance - seam_width) / 4.0))
            if grain < 0.22:
                color = _mix(colors["mid"], colors["shallow"], amount)
            elif grain > 0.78:
                color = _mix(colors["mid"], colors["deep"], amount)
            else:
                color = colors["mid"]
            pixels[x, y] = (*color, 255)

    return clip_alpha_to_hex(image, bleed)


def generate_road_tiles(config: BiomeConfig) -> list[tuple[str, Image.Image]]:
    recipe = config.tiles["road"]
    colors = palette_group(config.data, "road")
    seed = config.seeds["road"]
    results = []
    for mask in CANONICAL_MASKS:
        image = _generate_road_tile(mask, recipe, colors, seed, config.bleed)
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


@dataclass(frozen=True)
class _RoadProfile:
    """Symmetric cross-section of a snowy road, a function of distance from the centreline only,
    so it is rotation-invariant and identical across every connected edge."""

    half_width: float
    shoulder: float
    ruts: tuple[tuple[float, float], ...]
    rut_dark_half: float
    centre_light: float
    interior_clearance: float
    turnpad_radius: float

    @staticmethod
    def from_recipe(recipe: dict) -> "_RoadProfile":
        return _RoadProfile(
            half_width=float(recipe.get("halfWidth", 12.5)),
            shoulder=float(recipe.get("shoulder", 2.4)),
            ruts=tuple((float(inner), float(outer)) for inner, outer in recipe.get("ruts", [[2.6, 5.0], [7.0, 9.4]])),
            rut_dark_half=float(recipe.get("rutDarkHalf", 0.5)),
            centre_light=float(recipe.get("centreLight", 1.0)),
            interior_clearance=float(recipe.get("interiorClearance", 9.0)),
            turnpad_radius=float(recipe.get("turnpadRadius", 15.0)),
        )

    def boundaries(self) -> list[float]:
        values = [self.half_width, self.half_width - self.shoulder, self.centre_light]
        for inner, outer in self.ruts:
            middle = (inner + outer) * 0.5
            values.extend((inner, outer, middle - self.rut_dark_half, middle + self.rut_dark_half))
        return values

    def color(self, offset: float, colors: dict) -> tuple[int, int, int] | None:
        if offset > self.half_width:
            return None
        if offset >= self.half_width - self.shoulder:
            return colors["edge"]
        for inner, outer in self.ruts:
            if inner <= offset <= outer:
                middle = (inner + outer) * 0.5
                return colors["rutDark"] if abs(offset - middle) <= self.rut_dark_half else colors["rut"]
        if offset <= self.centre_light:
            return colors["packedLight"]
        return colors["packed"]


_AA_SAMPLES = 4
_AA_REACH = 0.75


def _supersample(sample, x: int, y: int) -> tuple[int, int, int, int] | None:
    """Average ``sample(px, py) -> colour | None`` over a grid of sub-pixel positions."""
    red = green = blue = 0.0
    hits = 0
    for sy in range(_AA_SAMPLES):
        py = y + (sy + 0.5) / _AA_SAMPLES
        for sx in range(_AA_SAMPLES):
            color = sample(x + (sx + 0.5) / _AA_SAMPLES, py)
            if color is None:
                continue
            red += color[0]
            green += color[1]
            blue += color[2]
            hits += 1
    if hits == 0:
        return None
    alpha = int(round(255 * hits / (_AA_SAMPLES * _AA_SAMPLES)))
    return int(round(red / hits)), int(round(green / hits)), int(round(blue / hits)), alpha


def _generate_road_tile(mask: int, recipe: dict, colors: dict, seed: int, bleed: float) -> Image.Image:
    active = active_directions(mask)
    profile = _RoadProfile.from_recipe(recipe)
    if not active:
        return _generate_road_turnpad(profile, colors, seed, bleed)

    segments = _road_segments(active)
    boundaries = profile.boundaries()
    image = Image.new("RGBA", (WIDTH, HEIGHT), (0, 0, 0, 0))
    pixels = image.load()
    for y in range(HEIGHT):
        for x in range(WIDTH):
            if not is_inside_bleed(x, y, bleed):
                continue
            cx, cy = pixel_center(x, y)

            def offset_at(px: float, py: float) -> float:
                return min(_segment_distance(px, py, ax, ay, bx, by) for ax, ay, bx, by in segments)

            offset = offset_at(cx, cy)
            if offset > profile.half_width + _AA_REACH:
                continue
            if any(abs(offset - boundary) <= _AA_REACH for boundary in boundaries):
                # Anti-alias profile boundaries so ruts and shoulders stay smooth when the engine
                # rotates the tile; the colour still depends only on the centreline distance.
                pixel = _supersample(lambda px, py: profile.color(offset_at(px, py), colors), x, y)
                if pixel is not None:
                    pixels[x, y] = pixel
                continue
            color = profile.color(offset, colors)
            if color is None:
                continue
            edge_gap = min(edge_distance(cx, cy, direction) for direction in active)
            if edge_gap > profile.interior_clearance:
                # Small deterministic snow chips only in the interior, never at a seam.
                if color == colors["packed"] and hash2(seed ^ mask, x, y) < 0.05:
                    color = colors["packedLight"]
                elif color == colors["rut"] and hash2(seed ^ (mask * 13), x, y) < 0.08:
                    color = colors["rutDark"]
            pixels[x, y] = (*color, 255)

    return clip_alpha_to_hex(image, bleed)


def _generate_road_turnpad(profile: _RoadProfile, colors: dict, seed: int, bleed: float) -> Image.Image:
    radius_outer = profile.turnpad_radius
    image = Image.new("RGBA", (WIDTH, HEIGHT), (0, 0, 0, 0))
    pixels = image.load()
    for y in range(HEIGHT):
        for x in range(WIDTH):
            cx, cy = pixel_center(x, y)
            radius = math.hypot(cx - CENTER[0], cy - CENTER[1])
            if radius > radius_outer:
                continue
            relative = radius / radius_outer
            if radius >= radius_outer - profile.shoulder:
                color = colors["edge"]
            elif relative <= 0.3:
                color = colors["packedLight"] if hash2(seed, x, y) < 0.7 else colors["packed"]
            elif 0.43 <= relative <= 0.64:
                color = colors["rutDark"] if 0.51 <= relative <= 0.57 else colors["rut"]
            else:
                color = colors["packed"]
            pixels[x, y] = (*color, 255)
    return clip_alpha_to_hex(image, bleed)
