"""Build the MW5 chassis catalog and the batch manifest.

Sources, in order:

* `data/units/mechs/*.mmux` — the variant ids, chassis names and tonnages we ship (tracked);
* the local `MW5Extractor discovery-report` — the MW5 folder that owns each variant asset
  (gitignored, machine-local: `artifacts/mw5/discovery-report.json`).

A variant is *available* only when MW5 ships its `<VARIANT>_Loadout` asset, because `assemble` needs it.
Everything is derived, nothing is hand-typed: the MW5 folder, the chassis code and the tonnage all come
from the two sources above.

Usage:

    python tools/mw5-batch/catalog.py                       # write data/mw5/chassis-map.json
    python tools/mw5-batch/catalog.py --check               # fail if the committed file is stale
    python tools/mw5-batch/catalog.py --manifest out.json --scales scales.json

The manifest is a batch input, not a tracked file: it lives under `artifacts/` and carries one row per
available variant with its resolved scale.
"""

import argparse
import csv
import json
import sys
import zipfile
from pathlib import Path

CLIPS = ["Walk", "Run"]
CHASSIS_MAP_PATH = Path("data/mw5/chassis-map.json")
DEFAULT_DISCOVERY = Path("artifacts/mw5/discovery-report.json")
DEFAULT_UNITS = Path("data/units/mechs")


def read_units(units_dir: Path, repo: Path) -> dict[str, dict]:
    """variant -> {chassis (name), mass, path} from the shipped packages."""
    units: dict[str, dict] = {}
    for path in sorted(units_dir.glob("*.mmux")):
        with zipfile.ZipFile(path) as archive:
            unit = json.loads(archive.read("unit.json"))
        variant = unit["model"]
        if variant in units:
            raise SystemExit(f"duplicate variant {variant!r} in {units_dir}")
        units[variant] = {
            "chassis": unit["chassis"],
            "tonnage": int(unit["mass"]),
            "path": path.resolve().relative_to(repo).as_posix(),
        }
    return units


def read_discovery(discovery: Path) -> dict[str, dict]:
    """variant id -> {folder, loadout} from the local MW5 discovery report."""
    report = json.loads(discovery.read_text(encoding="utf-8"))
    index: dict[str, dict] = {}
    for chassis in report["chassis"]:
        for variant in chassis.get("variants", []):
            variant_id = variant["id"]
            loadout = variant.get("loadout")
            if variant_id in index:
                # Scenario/DLC duplicates resolve to the first chassis folder that owns them.
                continue
            index[variant_id] = {"folder": chassis["folder"], "loadout": loadout}
    return index


def chassis_code(variant: str) -> str:
    """MakaMek chassis code is the variant prefix before the first dash (AS7-D -> AS7, BL-7-KNT -> BL)."""
    return variant.split("-", 1)[0]


def build(units: dict[str, dict], discovery: dict[str, dict]) -> dict:
    chassis: dict[str, dict] = {}
    variant_rows: dict[str, dict] = {}
    for variant, unit in units.items():
        found = discovery.get(variant)
        if not found or not found.get("loadout"):
            continue
        code = chassis_code(variant)
        folder = found["folder"]
        entry = chassis.setdefault(
            code,
            {"chassis": code, "name": unit["chassis"], "mw5Folder": folder, "variants": []},
        )
        if entry["mw5Folder"] != folder:
            raise SystemExit(f"chassis {code} spans MW5 folders {entry['mw5Folder']} and {folder}")
        entry["variants"].append({"variant": variant, "tonnage": unit["tonnage"],
                                  "unitPackage": unit["path"]})
        variant_rows[variant] = {
            "variant": variant,
            "chassis": code,
            "mw5Folder": folder,
            "tonnage": unit["tonnage"],
            "unitPackage": unit["path"],
        }

    for entry in chassis.values():
        entry["variants"].sort(key=lambda row: row["variant"])
        entry["canonicalVariant"] = entry["variants"][0]["variant"]

    ordered = sorted(chassis.values(), key=lambda entry: entry["chassis"])
    return {
        "schema": 1,
        "source": {
            "units": DEFAULT_UNITS.as_posix(),
            "discovery": "MW5Extractor discovery-report (MW5 Mercs + DLC, UE 4.26)",
        },
        "summary": {
            "chassis": len(ordered),
            "variants": len(variant_rows),
        },
        "chassis": ordered,
        "variants": dict(sorted(variant_rows.items())),
    }


def build_manifest(catalog: dict, scales: dict | None) -> dict:
    rows = []
    for variant, row in catalog["variants"].items():
        scale = None
        if scales:
            scale = scales.get("variants", {}).get(variant, {}).get("scale")
            if scale is None:
                raise SystemExit(f"scales.json has no entry for {variant}")
        rows.append({
            "variant": variant,
            "chassis": row["chassis"],
            "mw5Folder": row["mw5Folder"],
            "tonnage": row["tonnage"],
            "scale": scale,
            "clips": CLIPS,
            "unitJson": row["unitPackage"],
        })
    rows.sort(key=lambda item: (item["chassis"], item["variant"]))
    return {
        "schema": 1,
        "counts": {"variants": len(rows), "chassis": len(catalog["chassis"])},
        "variants": rows,
    }


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("--repo", default=".", help="repository root (default: current directory)")
    parser.add_argument("--discovery", default=str(DEFAULT_DISCOVERY), help="strict discovery report")
    parser.add_argument("--units", default=str(DEFAULT_UNITS), help="shipped unit package folder")
    parser.add_argument("--out", default=str(CHASSIS_MAP_PATH), help="chassis map output path")
    parser.add_argument("--manifest", help="also write the batch manifest here")
    parser.add_argument("--scales", help="scales.json used to fill the manifest scale column")
    parser.add_argument("--check", action="store_true", help="fail when the committed map is stale")
    args = parser.parse_args()

    repo = Path(args.repo).resolve()
    units = read_units(repo / args.units, repo)
    discovery = read_discovery(repo / args.discovery)
    catalog = build(units, discovery)

    text = json.dumps(catalog, indent=2, ensure_ascii=False) + "\n"
    out_path = repo / args.out
    if args.check:
        if not out_path.exists():
            print(f"missing {out_path}", file=sys.stderr)
            return 1
        if out_path.read_text(encoding="utf-8") != text:
            print(f"{out_path} is stale; run python tools/mw5-batch/catalog.py", file=sys.stderr)
            return 1
        print(f"{out_path} is up to date")
        return 0

    out_path.parent.mkdir(parents=True, exist_ok=True)
    out_path.write_text(text, encoding="utf-8")
    print(f"wrote {out_path}: {catalog['summary']['variants']} variants across "
          f"{catalog['summary']['chassis']} chassis")

    if args.manifest:
        scales = json.loads((repo / args.scales).read_text(encoding="utf-8")) if args.scales else None
        manifest = build_manifest(catalog, scales)
        manifest_path = repo / args.manifest
        manifest_path.parent.mkdir(parents=True, exist_ok=True)
        manifest_path.write_text(json.dumps(manifest, indent=2, ensure_ascii=False) + "\n", encoding="utf-8")
        print(f"wrote {manifest_path}: {manifest['counts']['variants']} variants")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
