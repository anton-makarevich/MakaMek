"""Configuration loading and stable project paths."""

from __future__ import annotations

from dataclasses import dataclass
import json
from pathlib import Path

from .manifest import MISSING, get_manifest_field

TOOL_ROOT = Path(__file__).resolve().parent.parent
REPO_ROOT = TOOL_ROOT.parent.parent


@dataclass(frozen=True)
class BiomeConfig:
    path: Path
    data: dict

    @property
    def name(self) -> str:
        return self.data["name"]

    @property
    def package_file_name(self) -> str:
        return self.data["packageFile"]

    @property
    def manifest(self) -> dict:
        return self.data["manifest"]

    @property
    def sprite_library_root(self) -> Path:
        return TOOL_ROOT / "sprites" / self.data["spriteLibrary"]

    @property
    def seeds(self) -> dict[str, int]:
        return self.data["seeds"]

    @property
    def tiles(self) -> dict:
        return self.data["tiles"]

    @property
    def supported_terrains(self) -> frozenset[str] | None:
        """Declared terrain set, or None for legacy configs that emit every terrain family."""
        value = get_manifest_field(self.manifest, "supportedTerrains")
        if value is MISSING:
            return None
        if not isinstance(value, list) or not value:
            raise ValueError("manifest.supportedTerrains must be a non-empty array of terrain identifiers")
        if any(not isinstance(item, str) for item in value):
            raise ValueError("manifest.supportedTerrains entries must be strings")
        return frozenset(value)

    @property
    def bleed(self) -> float:
        """Pixels painted past the hex edge by base, water and road tiles to hide seam hairlines."""
        return float(self.data["tiles"].get("bleed", 1.5))


def load_config(path: Path) -> BiomeConfig:
    resolved = path.resolve()
    with resolved.open("r", encoding="utf-8") as handle:
        data = json.load(handle)
    for required in ("name", "packageFile", "spriteLibrary", "manifest", "seeds", "palette", "tiles"):
        if required not in data:
            raise ValueError(f"{resolved}: missing required config key {required!r}")
    return BiomeConfig(path=resolved, data=data)
