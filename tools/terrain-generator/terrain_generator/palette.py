"""Colour parsing and palette-driven sprite recolouring."""

from __future__ import annotations

from functools import lru_cache
from PIL import Image

Color = tuple[int, int, int]
Rgba = tuple[int, int, int, int]


@lru_cache(maxsize=512)
def parse_hex(value: str) -> Color:
    text = value.strip().lstrip("#")
    if len(text) == 3:
        text = "".join(ch * 2 for ch in text)
    if len(text) != 6:
        raise ValueError(f"Invalid hex colour: {value!r}")
    return int(text[0:2], 16), int(text[2:4], 16), int(text[4:6], 16)


def palette_group(config: dict, group: str) -> dict[str, Color]:
    raw = config["palette"][group]
    return {name: parse_hex(value) for name, value in raw.items()}


def sprite_ramp(config: dict, set_name: str) -> list[Color]:
    raw = config["palette"]["spriteSets"][set_name]["ramp"]
    return [parse_hex(value) for value in raw]


def recolor_sprite(image: Image.Image, ramp: list[Color]) -> Image.Image:
    """Map a grayscale+alpha source sprite onto a palette ramp (dark -> light)."""
    source = image.convert("RGBA")
    pixels = source.load()
    width, height = source.size
    out = Image.new("RGBA", (width, height), (0, 0, 0, 0))
    target = out.load()
    last = len(ramp) - 1
    for y in range(height):
        for x in range(width):
            r, g, b, a = pixels[x, y]
            if a == 0:
                continue
            luminance = (r * 299 + g * 587 + b * 114) // 1000
            index = int(luminance * last / 255.0 + 0.5)
            cr, cg, cb = ramp[max(0, min(last, index))]
            target[x, y] = (cr, cg, cb, a)
    return out
