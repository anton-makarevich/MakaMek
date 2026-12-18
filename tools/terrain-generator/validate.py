#!/usr/bin/env -S uv run --script
# /// script
# requires-python = ">=3.10"
# dependencies = ["pillow>=10"]
# ///
"""Validate a generated MMTX terrain package or unpacked asset tree.

Usage:
    uv run --script tools/terrain-generator/validate.py \
        --package artifacts/hexes/biomes/snow.mmtx
"""

from __future__ import annotations

import argparse
import json
from pathlib import Path
import sys

from terrain_generator.validation import validate_package


def main(argv: list[str] | None = None) -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--package", type=Path, required=True, help="Path to a .mmtx archive or unpacked directory")
    parser.add_argument("--json", action="store_true", help="Print the full JSON report")
    args = parser.parse_args(argv)
    try:
        report = validate_package(args.package)
    except Exception as exc:  # noqa: BLE001 - CLI wrapper
        if args.json:
            failure = {"package": str(args.package), "ok": False, "errors": [str(exc)], "warnings": [], "checks": {}}
            print(json.dumps(failure, indent=2, sort_keys=True))
        print(f"error: {exc}", file=sys.stderr)
        return 1
    payload = {
        "package": report.package,
        "ok": report.ok,
        "errors": report.errors,
        "warnings": report.warnings,
        "checks": report.checks,
    }
    if args.json:
        print(json.dumps(payload, indent=2, sort_keys=True))
    else:
        print(f"package: {report.package}")
        print(f"entries: {report.checks.get('fileCount', 0)}")
        print(f"base variants: {report.checks.get('baseVariants')}")
        print(f"overlays: {report.checks.get('overlays')}")
        print(f"water masks: {report.checks.get('waterMasks')}")
        print(f"road masks: {report.checks.get('roadMasks')}")
        print(f"edge files: {report.checks.get('edgeFiles')}")
        for warning in report.warnings:
            print(f"warning: {warning}", file=sys.stderr)
        for error in report.errors:
            print(f"error: {error}", file=sys.stderr)
        if report.ok:
            print("validation: ok")
    return 0 if report.ok else 1


if __name__ == "__main__":
    raise SystemExit(main())
