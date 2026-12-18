"""Committed source sprite library loader."""

from __future__ import annotations

from functools import lru_cache
from pathlib import Path

from PIL import Image

from .config import BiomeConfig
from .palette import recolor_sprite, sprite_ramp


class SpriteLibrary:
    def __init__(self, config: BiomeConfig):
        self._config = config
        self._root = config.sprite_library_root
        if not self._root.is_dir():
            raise FileNotFoundError(f"Sprite library not found: {self._root}")

    def resolve_path(self, set_name: str, file_name: str) -> Path:
        if set_name not in self._config.data["palette"]["spriteSets"]:
            raise KeyError(f"Unknown sprite set {set_name!r}")
        path = self._root / file_name
        if not path.is_file():
            raise FileNotFoundError(f"Sprite not found: {path}")
        return path

    @lru_cache(maxsize=128)
    def load(self, set_name: str, file_name: str) -> Image.Image:
        path = self.resolve_path(set_name, file_name)
        with Image.open(path) as source:
            source.load()
            return recolor_sprite(source, sprite_ramp(self._config.data, set_name))
