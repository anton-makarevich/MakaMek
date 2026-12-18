"""Small deterministic helpers shared by generators."""

from __future__ import annotations

import math
import random


def splitmix32(value: int) -> int:
    value = (value + 0x9E3779B9) & 0xFFFFFFFF
    value = ((value ^ (value >> 16)) * 0x85EBCA6B) & 0xFFFFFFFF
    value = ((value ^ (value >> 13)) * 0xC2B2AE35) & 0xFFFFFFFF
    return (value ^ (value >> 16)) & 0xFFFFFFFF


def hash2(seed: int, x: int, y: int) -> float:
    """Deterministic value in [0, 1) for a seed and integer pixel coordinate."""
    h = splitmix32(seed ^ ((x * 0x1F123BB5) & 0xFFFFFFFF))
    h = splitmix32(h ^ ((y * 0x5F356495) & 0xFFFFFFFF))
    return h / 4294967296.0


def variant_seed(base_seed: int, variant: int) -> int:
    return splitmix32(base_seed + variant * 0x9E3779B1)


def rng_for(base_seed: int, variant: int) -> random.Random:
    return random.Random(variant_seed(base_seed, variant))


def _smooth(t: float) -> float:
    return t * t * (3.0 - 2.0 * t)


def value_noise_2d(seed: int, x: float, y: float) -> float:
    """Smooth deterministic 2D value noise in [0, 1) on a unit lattice."""
    x0 = math.floor(x)
    y0 = math.floor(y)
    tx = _smooth(x - x0)
    ty = _smooth(y - y0)
    ix = int(x0)
    iy = int(y0)
    a = hash2(seed, ix, iy)
    b = hash2(seed, ix + 1, iy)
    c = hash2(seed, ix, iy + 1)
    d = hash2(seed, ix + 1, iy + 1)
    top = a + (b - a) * tx
    bottom = c + (d - c) * tx
    return top + (bottom - top) * ty
