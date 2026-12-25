"""Deterministic unpacked tree and MMTX archive writer."""

from __future__ import annotations

import io
import json
from pathlib import Path
import shutil
import zipfile

from PIL import Image

from .config import BiomeConfig
from .manifest import MISSING, get_manifest_field, require_manifest_field

FIXED_ZIP_TIME = (1980, 1, 1, 0, 0, 0)


def _png_bytes(image: Image.Image) -> bytes:
    buffer = io.BytesIO()
    image.save(buffer, format="PNG", optimize=False, compress_level=9)
    return buffer.getvalue()


def _manifest_bytes(config: BiomeConfig) -> bytes:
    manifest = dict(config.manifest)
    ordered = {
        "id": require_manifest_field(manifest, "id"),
        "name": require_manifest_field(manifest, "name"),
        "version": require_manifest_field(manifest, "version"),
        "requiredMakaMekVersion": require_manifest_field(manifest, "requiredMakaMekVersion"),
        "description": get_manifest_field(manifest, "description", ""),
        "author": get_manifest_field(manifest, "author", ""),
    }
    for field in ("labelsColor", "previewColors", "supportedTerrains"):
        value = get_manifest_field(manifest, field)
        if value is not MISSING:
            ordered[field] = value
    ordered["provenance"] = get_manifest_field(manifest, "provenance", "")
    return (json.dumps(ordered, indent=2, ensure_ascii=False) + "\n").encode("utf-8")


def write_unpacked_tree(
    config: BiomeConfig,
    assets: list[tuple[str, Image.Image | bytes]],
    output_dir: Path,
) -> dict[str, bytes]:
    if output_dir.exists():
        if any(output_dir.iterdir()) and not (output_dir / "manifest.json").is_file():
            raise ValueError(f"Refusing to delete non-empty directory not written by the generator: {output_dir}")
        shutil.rmtree(output_dir)
    output_dir.mkdir(parents=True, exist_ok=True)

    files: dict[str, bytes] = {"manifest.json": _manifest_bytes(config)}
    for arcname, image in assets:
        # Raw bytes are imported assets that must be packaged verbatim.
        files[arcname] = image if isinstance(image, bytes) else _png_bytes(image)

    for arcname in sorted(files):
        path = output_dir / arcname
        path.parent.mkdir(parents=True, exist_ok=True)
        path.write_bytes(files[arcname])
    return files


def write_mmtx_package(
    files: dict[str, bytes],
    package_path: Path,
) -> None:
    package_path.parent.mkdir(parents=True, exist_ok=True)
    names = sorted(files, key=lambda name: (name != "manifest.json", name))
    with zipfile.ZipFile(package_path, "w", compression=zipfile.ZIP_DEFLATED, compresslevel=9) as archive:
        for arcname in names:
            info = zipfile.ZipInfo(arcname, date_time=FIXED_ZIP_TIME)
            info.compress_type = zipfile.ZIP_DEFLATED
            info.create_system = 0
            info.external_attr = (0o644 & 0xFFFF) << 16
            archive.writestr(info, files[arcname])
