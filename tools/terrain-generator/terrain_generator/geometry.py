"""Shared hex geometry for every generated terrain tile.

The engine renders a 100 x 86.6025 logical hex into a 100 x 87 PNG canvas using
HexagonGeometry.GetCorners(): a flat-topped hexagon with vertices at
(0, H/2), (W/4, H), (3W/4, H), (W, H/2), (3W/4, 0), (W/4, 0).
Direction 0 is the top edge and directions proceed clockwise, matching
HexDirection (Top, TopRight, BottomRight, Bottom, BottomLeft, TopLeft).
"""

from __future__ import annotations

from functools import lru_cache
import math
from typing import Iterable

from PIL import Image, ImageDraw, ImageChops

WIDTH = 100
HEIGHT = 87
LOGICAL_HEIGHT = 100.0 * math.sin(math.pi / 3.0)

CENTER = (WIDTH / 2.0, HEIGHT / 2.0)
# Clockwise winding starting from the left vertex, matching HexagonGeometry.
CORNERS: list[tuple[float, float]] = [
    (0.0, HEIGHT / 2.0),
    (WIDTH * 0.25, float(HEIGHT)),
    (WIDTH * 0.75, float(HEIGHT)),
    (float(WIDTH), HEIGHT / 2.0),
    (WIDTH * 0.75, 0.0),
    (WIDTH * 0.25, 0.0),
]

# Canonical 6-bit masks: the lowest numeric rotation of every orbit.
CANONICAL_MASKS: list[int] = [
    0b000000,
    0b000001,
    0b000011,
    0b000101,
    0b000111,
    0b001001,
    0b001011,
    0b001101,
    0b001111,
    0b010101,
    0b010111,
    0b011011,
    0b011111,
    0b111111,
]


def mask_name(mask: int) -> str:
    return f"{mask:06b}"


def rotate_mask(mask: int, steps: int) -> int:
    """Rotate a 6-bit mask clockwise by steps directions, as the engine does."""
    steps %= 6
    if steps == 0:
        return mask & 0x3F
    return ((mask << steps) | (mask >> (6 - steps))) & 0x3F


def canonicalize_mask(mask: int) -> tuple[int, int]:
    best = mask & 0x3F
    steps = 0
    for step in range(1, 6):
        rotated = rotate_mask(mask, step)
        if rotated < best:
            best = rotated
            steps = step
    return best, steps


def active_directions(mask: int) -> list[int]:
    return [direction for direction in range(6) if mask & (1 << direction)]


@lru_cache(maxsize=1)
def hex_mask() -> Image.Image:
    """Binary L-mode hex silhouette shared by every tile type."""
    supersample = 8
    big = Image.new("L", (WIDTH * supersample, HEIGHT * supersample), 0)
    draw = ImageDraw.Draw(big)
    draw.polygon(
        [(x * supersample, y * supersample) for x, y in CORNERS],
        fill=255,
    )
    reduced = big.resize((WIDTH, HEIGHT), Image.Resampling.BOX)
    return reduced.point(lambda value: 255 if value >= 128 else 0)


@lru_cache(maxsize=1)
def hex_mask_bytes() -> bytes:
    return hex_mask().tobytes()


def is_inside_hex(x: int, y: int) -> bool:
    return 0 <= x < WIDTH and 0 <= y < HEIGHT and hex_mask_bytes()[y * WIDTH + x] != 0


def pixel_center(x: int, y: int) -> tuple[float, float]:
    return x + 0.5, y + 0.5


def edge_corner_indices(direction: int) -> tuple[int, int]:
    return ((5 - direction + 6) % 6, (4 - direction + 6) % 6)


def edge_endpoints(direction: int) -> tuple[tuple[float, float], tuple[float, float]]:
    start, end = edge_corner_indices(direction)
    return CORNERS[start], CORNERS[end]


def edge_frame(direction: int) -> tuple[tuple[float, float], tuple[float, float], tuple[float, float], float]:
    """Return (midpoint, tangent, inward normal, half length) for a hex edge."""
    start, end = edge_endpoints(direction)
    mid = ((start[0] + end[0]) / 2.0, (start[1] + end[1]) / 2.0)
    dx = end[0] - start[0]
    dy = end[1] - start[1]
    length = math.hypot(dx, dy)
    tangent = (dx / length, dy / length)
    nx = CENTER[0] - mid[0]
    ny = CENTER[1] - mid[1]
    nlen = math.hypot(nx, ny)
    inward = (nx / nlen, ny / nlen)
    return mid, tangent, inward, length / 2.0


def edge_distance(x: float, y: float, direction: int) -> float:
    """Distance inward from the edge line (0 on the edge, positive inside)."""
    mid, _, inward, _ = edge_frame(direction)
    return (x - mid[0]) * inward[0] + (y - mid[1]) * inward[1]


def edge_tangent_offset(x: float, y: float, direction: int) -> float:
    mid, tangent, _, _ = edge_frame(direction)
    return (x - mid[0]) * tangent[0] + (y - mid[1]) * tangent[1]


def logical_radial_distance(x: float, y: float) -> float:
    """Distance from the hex centre in engine (aspect-corrected) coordinates."""
    dx = x - CENTER[0]
    dy = (y - CENTER[1]) * (LOGICAL_HEIGHT / HEIGHT)
    return math.hypot(dx, dy)


ALL_DIRECTIONS: tuple[int, ...] = (0, 1, 2, 3, 4, 5)
# The engine draws hexes top to bottom, so the neighbours across edges 2, 3 and 4 are drawn after
# a hex and paint over anything it bleeds into them.
LATER_NEIGHBOUR_DIRECTIONS: tuple[int, ...] = (2, 3, 4)


@lru_cache(maxsize=16)
def bleed_mask(bleed: float, directions: tuple[int, ...] = ALL_DIRECTIONS) -> Image.Image:
    """Hex silhouette grown outward by ``bleed`` pixels across the given edges.

    The engine draws tiles unclipped at fractional positions, so a tile clipped exactly to the hex
    leaves an anti-aliased hairline at every seam through which the layer below shows. Painting a
    small bleed past the edge covers it.
    """
    if bleed <= 0.0:
        return hex_mask()
    mask = Image.new("L", (WIDTH, HEIGHT), 0)
    pixels = mask.load()
    for y in range(HEIGHT):
        for x in range(WIDTH):
            cx, cy = pixel_center(x, y)
            if all(
                edge_distance(cx, cy, direction) >= (-bleed if direction in directions else 0.0)
                for direction in range(6)
            ):
                pixels[x, y] = 255
    return ImageChops.lighter(mask, hex_mask())


@lru_cache(maxsize=16)
def bleed_mask_bytes(bleed: float, directions: tuple[int, ...] = ALL_DIRECTIONS) -> bytes:
    return bleed_mask(bleed, directions).tobytes()


def is_inside_bleed(x: int, y: int, bleed: float, directions: tuple[int, ...] = ALL_DIRECTIONS) -> bool:
    return 0 <= x < WIDTH and 0 <= y < HEIGHT and bleed_mask_bytes(bleed, directions)[y * WIDTH + x] != 0


def clip_alpha_to_hex(
    image: Image.Image,
    bleed: float = 0.0,
    directions: tuple[int, ...] = ALL_DIRECTIONS,
) -> Image.Image:
    """Multiply an RGBA image's alpha by the hex mask, optionally grown by ``bleed`` pixels."""
    rgba = image.convert("RGBA")
    alpha = ImageChops.multiply(rgba.getchannel("A"), bleed_mask(bleed, directions))
    rgba.putalpha(alpha)
    return rgba


def iter_mask_pixels() -> Iterable[tuple[int, int]]:
    data = hex_mask_bytes()
    for y in range(HEIGHT):
        row = y * WIDTH
        for x in range(WIDTH):
            if data[row + x]:
                yield x, y
