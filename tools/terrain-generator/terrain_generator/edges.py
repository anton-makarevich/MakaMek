"""Cliff edge overlays for every hex direction.

The engine draws ``top-D`` on the high hex and ``bottom-(D+3)`` on its low neighbour, so those
two tiles meet across one shared hex edge. Both are generated from a single cross-section
profile ``C(s, n)`` defined in a frame shared by the pair:

* ``s`` is the tangent offset along the shared edge measured in a canonical direction, so the
  same map point has the same ``s`` in both tiles;
* ``n`` is the signed distance from the edge line, positive on the high side.

The top tile paints ``n`` in ``[-overdraw, topDepth(s)]`` and the bottom tile paints ``n`` in
``[-bottomDepth(s), overdraw]``. Where they overlap they paint identical colours, so the seam is
invisible whatever the draw order is.

Bands are capsules around the edge segment: past each vertex the band continues as a round cap
whose colour depends only on the radial distance from that vertex. All along-edge variation
(depth noise, striations) fades out before the vertices, and every edge uses the same depth at
its endpoints, so bands from different edges and different hexes join cleanly at shared
vertices.
"""

from __future__ import annotations

from dataclasses import dataclass
import math

from PIL import Image

from .config import BiomeConfig
from .geometry import HEIGHT, WIDTH, edge_distance, edge_frame, edge_tangent_offset
from .palette import palette_group
from .util import hash2

Color = tuple[int, int, int]

_SEAM_TONE = -0.45


@dataclass(frozen=True)
class CliffProfile:
    top_vertex_depth: float
    top_amplitude: float
    bottom_vertex_depth: float
    bottom_amplitude: float
    lip_width: float
    shadow_fraction: float
    shadow_alpha: int
    end_fade: float
    overdraw: float
    side_overdraw: float
    stripe_scale: float
    supersample: int

    @property
    def max_top_depth(self) -> float:
        return self.top_vertex_depth + self.top_amplitude

    @property
    def max_bottom_depth(self) -> float:
        return self.bottom_vertex_depth + self.bottom_amplitude

    @staticmethod
    def from_recipe(recipe: dict) -> "CliffProfile":
        return CliffProfile(
            top_vertex_depth=float(recipe.get("topVertexDepth", 4.5)),
            top_amplitude=float(recipe.get("topAmplitude", 2.5)),
            bottom_vertex_depth=float(recipe.get("bottomVertexDepth", 5.0)),
            bottom_amplitude=float(recipe.get("bottomAmplitude", 3.0)),
            lip_width=float(recipe.get("lipWidth", 1.6)),
            shadow_fraction=float(recipe.get("shadowFraction", 0.5)),
            shadow_alpha=int(recipe.get("shadowAlpha", 150)),
            end_fade=float(recipe.get("endFade", 8.0)),
            overdraw=float(recipe.get("overdraw", 2.0)),
            side_overdraw=float(recipe.get("sideOverdraw", 0.75)),
            stripe_scale=float(recipe.get("stripeScale", 2.6)),
            supersample=max(1, int(recipe.get("supersample", 4))),
        )


def generate_edge_tiles(config: BiomeConfig) -> list[tuple[str, Image.Image]]:
    profile = CliffProfile.from_recipe(config.tiles["edges"])
    colors = palette_group(config.data, "cliff")
    seed = config.seeds["edges"]
    results: list[tuple[str, Image.Image]] = []
    for direction in range(6):
        results.append((f"edges/top-{direction}.png", _render_edge(direction, True, profile, colors, seed)))
        results.append((f"edges/bottom-{direction}.png", _render_edge(direction, False, profile, colors, seed)))
    return results


def axis_key(direction: int) -> int:
    """Shared identifier for edge ``direction`` and the opposite edge of the neighbour."""
    return min(direction, (direction + 3) % 6)


def canonical_offset(x: float, y: float, direction: int) -> float:
    """Tangent offset along edge ``direction`` that matches the neighbour's opposite edge."""
    offset = edge_tangent_offset(x, y, direction)
    return offset if direction == axis_key(direction) else -offset


def _smoothstep(edge0: float, edge1: float, value: float) -> float:
    if edge1 == edge0:
        return 1.0 if value >= edge1 else 0.0
    t = max(0.0, min(1.0, (value - edge0) / (edge1 - edge0)))
    return t * t * (3.0 - 2.0 * t)


def _value_noise(seed: int, key: int, position: float, wavelength: float) -> float:
    """Smooth deterministic 1D noise in [0, 1)."""
    scaled = position / wavelength
    cell = math.floor(scaled)
    frac = scaled - cell
    a = hash2(seed, int(cell), key)
    b = hash2(seed, int(cell) + 1, key)
    t = frac * frac * (3.0 - 2.0 * frac)
    return a + (b - a) * t


class _EdgeField:
    """Evaluates the shared cliff cross-section for one edge axis."""

    def __init__(self, direction: int, profile: CliffProfile, colors: dict[str, Color], seed: int):
        self.direction = direction
        self.key = axis_key(direction)
        self.profile = profile
        self.colors = colors
        self.seed = seed ^ (self.key * 0x9E3779B1 & 0xFFFFFFFF)
        self.half_length = edge_frame(direction)[3]

    def fade(self, s: float) -> float:
        return _smoothstep(0.0, self.profile.end_fade, self.half_length - abs(s))

    def top_depth(self, s: float) -> float:
        noise = 0.65 * _value_noise(self.seed, 1, s, 7.0) + 0.35 * _value_noise(self.seed, 2, s, 3.0)
        return self.profile.top_vertex_depth + self.profile.top_amplitude * noise * self.fade(s)

    def bottom_depth(self, s: float) -> float:
        noise = 0.6 * _value_noise(self.seed, 3, s, 6.0) + 0.4 * _value_noise(self.seed, 4, s, 2.6)
        return self.profile.bottom_vertex_depth + self.profile.bottom_amplitude * noise * self.fade(s)

    def stripe(self, s: float) -> float:
        """Signed striation value; zero (neutral rock) near the vertices."""
        raw = (
            0.7 * (_value_noise(self.seed, 5, s, self.profile.stripe_scale) * 2.0 - 1.0)
            + 0.3 * (_value_noise(self.seed, 6, s, self.profile.stripe_scale * 0.45) * 2.0 - 1.0)
        )
        return raw * self.fade(s)

    def sample(self, s: float, n: float, radial: float | None) -> tuple[Color, int] | None:
        """Colour and alpha at signed distance ``n`` (or cap radius) and canonical offset ``s``.

        ``radial`` is the signed distance from the nearest vertex inside an end cap, in which case
        the profile is evaluated without along-edge variation.
        """
        in_cap = radial is not None
        distance = radial if in_cap else n
        stripe = 0.0 if in_cap else self.stripe(s)
        colors = self.colors

        if distance >= 0.0:
            depth = self.profile.top_vertex_depth if in_cap else self.top_depth(s)
            if distance > depth:
                return None
            # Lit plateau rim fading towards the darker face at the seam. The gradient vanishes
            # near vertices so overlapping bands of two edges agree in colour there.
            gradient = 0.0 if in_cap else self.fade(s) * 0.9 * (distance / depth)
            tone = stripe * 0.8 + _SEAM_TONE + gradient
            color = self._rock_tone(tone, colors["rockLight"], colors["rockMid"], colors["rockDark"])
            return color, self._inner_alpha(depth - distance)

        depth = self.profile.bottom_vertex_depth if in_cap else self.bottom_depth(s)
        below = -distance
        if below > depth:
            return None
        rock_extent = depth * (1.0 - self.profile.shadow_fraction)
        if below <= rock_extent:
            tone = stripe * 0.8 + _SEAM_TONE
            return self._rock_tone(tone, colors["rockLight"], colors["rockMid"], colors["rockDark"]), 255
        fade = 1.0 - (below - rock_extent) / max(0.001, depth - rock_extent)
        return colors["shadow"], int(round(self.profile.shadow_alpha * fade))

    @staticmethod
    def _rock_tone(value: float, light: Color, mid: Color, dark: Color) -> Color:
        if value > 0.3:
            return light
        if value < -0.35:
            return dark
        return mid

    def _inner_alpha(self, gap: float) -> int:
        """Soft inner edge: a partially transparent rock rim over another band stays rock."""
        if gap >= self.profile.lip_width:
            return 255
        return int(round(255 * max(0.0, gap) / self.profile.lip_width))


def _render_edge(
    direction: int,
    is_top: bool,
    profile: CliffProfile,
    colors: dict[str, Color],
    seed: int,
) -> Image.Image:
    field = _EdgeField(direction, profile, colors, seed)
    half_length = field.half_length
    other_edges = [d for d in range(6) if d != direction]
    sign = 1.0 if is_top else -1.0
    near = profile.overdraw
    far = profile.max_top_depth if is_top else profile.max_bottom_depth
    samples = profile.supersample
    sample_weight = 1.0 / (samples * samples)

    image = Image.new("RGBA", (WIDTH, HEIGHT), (0, 0, 0, 0))
    pixels = image.load()
    for y in range(HEIGHT):
        for x in range(WIDTH):
            center_distance = edge_distance(x + 0.5, y + 0.5, direction)
            if center_distance < -near - 1.0 or center_distance > far + 1.0:
                continue
            red = green = blue = alpha = 0.0
            for sy in range(samples):
                py = y + (sy + 0.5) / samples
                for sx in range(samples):
                    px = x + (sx + 0.5) / samples
                    painted = _sample_tile(field, px, py, direction, other_edges, sign, profile, half_length)
                    if painted is None:
                        continue
                    (r, g, b), a = painted
                    weight = a * sample_weight
                    red += r * weight
                    green += g * weight
                    blue += b * weight
                    alpha += weight
            if alpha <= 0.0:
                continue
            pixels[x, y] = (
                int(round(red / alpha)),
                int(round(green / alpha)),
                int(round(blue / alpha)),
                int(round(alpha)),
            )
    return image


def _sample_tile(
    field: _EdgeField,
    px: float,
    py: float,
    direction: int,
    other_edges: list[int],
    sign: float,
    profile: CliffProfile,
    half_length: float,
) -> tuple[Color, int] | None:
    if any(edge_distance(px, py, other) < -profile.side_overdraw for other in other_edges):
        return None
    inward = edge_distance(px, py, direction)
    if inward < -profile.overdraw:
        return None
    n = inward * sign
    s = canonical_offset(px, py, direction)
    beyond = abs(s) - half_length
    if beyond <= 0.0:
        return field.sample(s, n, None)
    radius = math.hypot(beyond, n)
    return field.sample(s, n, math.copysign(radius, n) if n != 0.0 else radius * sign)
