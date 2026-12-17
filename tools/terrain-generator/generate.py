#!/usr/bin/env -S uv run --script
# /// script
# requires-python = ">=3.10"
# dependencies = ["pillow>=10"]
# ///
"""Generate a style-driven terrain biome package and preview assets.

Usage:
    uv run --script tools/terrain-generator/generate.py \
        --config tools/terrain-generator/configs/snow.json
"""

from __future__ import annotations

import argparse
from pathlib import Path
import sys

from terrain_generator.config import REPO_ROOT, load_config
from terrain_generator.pipeline import default_package_dir, generate


def _resolve_config(value: str) -> Path:
    path = Path(value)
    if path.is_file():
        return path.resolve()
    tool_relative = REPO_ROOT / "tools" / "terrain-generator" / "configs" / value
    if not tool_relative.is_file() and not value.endswith(".json"):
        tool_relative = tool_relative.with_suffix(".json")
    if tool_relative.is_file():
        return tool_relative.resolve()
    raise FileNotFoundError(f"Config not found: {value}")


def main(argv: list[str] | None = None) -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument(
        "--config",
        default="snow.json",
        help="Path to a biome style config (default: snow.json from configs/)",
    )
    parser.add_argument(
        "--package-dir",
        type=Path,
        default=None,
        help="Directory for the .mmtx package (default: artifacts/hexes/biomes)",
    )
    parser.add_argument(
        "--assets-dir",
        type=Path,
        default=None,
        help="Directory for the unpacked asset tree (default: artifacts/terrain-generator/<name>/unpacked)",
    )
    parser.add_argument(
        "--preview-dir",
        type=Path,
        default=None,
        help="Directory for previews and validation report (default: artifacts/terrain-generator/<name>/preview)",
    )
    args = parser.parse_args(argv)
    try:
        config_path = _resolve_config(args.config)
        result = generate(
            config_path,
            package_dir=args.package_dir,
            assets_dir=args.assets_dir,
            preview_dir=args.preview_dir,
        )
    except Exception as exc:  # noqa: BLE001 - CLI reports any generation/validation failure
        print(f"error: {exc}", file=sys.stderr)
        return 1

    print(f"config:       {result.config.path}")
    print(f"package:      {result.package_path}")
    print(f"unpacked:     {result.assets_dir}")
    print(f"contact:      {result.contact_sheet_path}")
    print(f"preview map:  {result.preview_map_path}")
    print(f"preview data: {result.preview_map_data_path}")
    print(f"validation:   {result.validation_report_path}")
    if not result.validation.ok:
        for error in result.validation.errors:
            print(f"validation error: {error}", file=sys.stderr)
        return 1
    print(f"validation:   ok ({result.validation.checks.get('fileCount', 0)} entries)")
    if args.package_dir is None:
        print(f"filesystem provider root for Hexes: {default_package_dir().parent.parent}")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
