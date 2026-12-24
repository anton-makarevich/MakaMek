"""End-to-end terrain generation pipeline."""

from __future__ import annotations

from dataclasses import dataclass
import json
from pathlib import Path

from .base import generate_base_variants
from .bitmasks import generate_road_tiles, generate_water_tiles
from .config import BiomeConfig, REPO_ROOT, load_config
from .edges import generate_edge_tiles
from .overlays import generate_overlay_variants
from .packaging import write_mmtx_package, write_unpacked_tree
from .preview import build_contact_sheet, build_preview_map, write_preview_map_data
from .sprites import SpriteLibrary
from .validation import ValidationReport, validate_package


@dataclass
class GenerationResult:
    config: BiomeConfig
    package_path: Path
    assets_dir: Path
    preview_dir: Path
    contact_sheet_path: Path
    preview_map_path: Path
    preview_map_data_path: Path
    validation_report_path: Path
    validation: ValidationReport


def default_package_dir() -> Path:
    return REPO_ROOT / "artifacts" / "hexes" / "biomes"


def generate(
    config_path: Path,
    package_dir: Path | None = None,
    assets_dir: Path | None = None,
    preview_dir: Path | None = None,
) -> GenerationResult:
    config = load_config(config_path)
    workspace = REPO_ROOT / "artifacts" / "terrain-generator" / config.name
    package_dir = (package_dir or default_package_dir()).resolve()
    assets_dir = (assets_dir or workspace / "unpacked").resolve()
    preview_dir = (preview_dir or workspace / "preview").resolve()
    package_path = package_dir / config.package_file_name

    library = SpriteLibrary(config)
    supported = config.supported_terrains
    assets = []
    assets.extend(generate_base_variants(config))
    assets.extend(generate_overlay_variants(config, library))
    if supported is None or "water" in supported:
        assets.extend(generate_water_tiles(config))
    if supported is None or supported.intersection({"road", "pavement", "bridge"}):
        assets.extend(generate_road_tiles(config))
    assets.extend(generate_edge_tiles(config))

    names = [name for name, _ in assets]
    if len(names) != len(set(names)):
        raise ValueError("Duplicate asset paths generated")

    files = write_unpacked_tree(config, assets, assets_dir)
    # Stage the package so a failed write or validation never replaces the previous one.
    staged_path = package_path.with_name(package_path.name + ".tmp")
    write_mmtx_package(files, staged_path)

    preview_dir.mkdir(parents=True, exist_ok=True)
    contact_sheet_path = preview_dir / "contact-sheet.png"
    preview_map_path = preview_dir / "preview-map.png"
    preview_map_data_path = preview_dir / "preview-map.json"
    build_contact_sheet(files, contact_sheet_path)
    build_preview_map(config, files, preview_map_path)
    write_preview_map_data(config, preview_map_data_path)

    report = validate_package(staged_path)
    report.package = str(package_path)
    if report.ok:
        staged_path.replace(package_path)
    else:
        staged_path.unlink()
    report_path = preview_dir / "validation-report.json"
    payload = {
        "package": report.package,
        "ok": report.ok,
        "errors": report.errors,
        "warnings": report.warnings,
        "checks": report.checks,
    }
    report_path.write_text(json.dumps(payload, indent=2, sort_keys=True) + "\n", encoding="utf-8")

    return GenerationResult(
        config=config,
        package_path=package_path,
        assets_dir=assets_dir,
        preview_dir=preview_dir,
        contact_sheet_path=contact_sheet_path,
        preview_map_path=preview_map_path,
        preview_map_data_path=preview_map_data_path,
        validation_report_path=report_path,
        validation=report,
    )
