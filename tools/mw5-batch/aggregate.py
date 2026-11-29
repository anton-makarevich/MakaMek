"""Aggregate batch result files into a ledger, a summary and a human report.

Every batch writes `<batch>-results.json`; this script is the single place that turns them into the
run's state. It never re-verifies packages (that is `verify-package.py --all`), it only collects what
the batches recorded and compares it with the frozen manifest:

* `ledger.json` — one row per variant: batch, status, scale, duration, failure, package;
* `summary.json` — counts, per-chassis matrix, failure clusters, time and disk;
* `report.md` — the human-readable version of the same facts;
* optionally `progress.md` — one short status block for the rolling window.

Usage:

    python tools/mw5-batch/aggregate.py --manifest artifacts/mw5/batch/manifest.json \
        --batches artifacts/mw5/batch/batches --ledger artifacts/mw5/batch/ledger.json \
        --summary artifacts/mw5/batch/summary.json --report artifacts/mw5/batch/report.md
"""

import argparse
import json
from pathlib import Path

FAILURE_LABELS = {
    "E_ASSEMBLE": "assembly failed",
    "E_CLIPS": "Walk/Run clip missing",
    "E_RENDER": "Blender render failed",
    "E_FRAMES": "rendered frames missing",
    "E_SHEET": "sprite sheet failed",
    "E_PREVIEW": "preview failed",
    "E_STAGE": "staging failed",
    "E_PACK": "packaging failed",
    "E_VERIFY_STRUCTURE": "verification failed",
    "E_VERIFY_CONTENT": "verification content check failed",
    "E_ENVIRONMENT": "environment unusable",
}


def load_json(path: Path) -> dict:
    return json.loads(path.read_text(encoding="utf-8"))


def collect_batches(batch_dir: Path) -> list[dict]:
    results = []
    for path in sorted(batch_dir.glob("*-results.json")):
        results.append(load_json(path))
    return results


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("--manifest", required=True)
    parser.add_argument("--batches", required=True)
    parser.add_argument("--ledger", default="artifacts/mw5/batch/ledger.json")
    parser.add_argument("--summary", default="artifacts/mw5/batch/summary.json")
    parser.add_argument("--report", default="artifacts/mw5/batch/report.md")
    parser.add_argument("--progress", default=None)
    parser.add_argument("--repo", default=".", help="repository root, for relative paths")
    args = parser.parse_args()

    repo = Path(args.repo).resolve()
    manifest = load_json(repo / args.manifest)
    rows = {row["variant"]: row for row in manifest["variants"]}
    batches = collect_batches(repo / args.batches)

    ledger: dict[str, dict] = {}
    order: list[str] = []
    for batch in batches:
        batch_id = batch["batch"]
        for result in batch.get("variants", []):
            variant = result["variant"]
            source = rows.get(variant)
            ledger[variant] = {
                "variant": variant,
                "chassis": source["chassis"] if source else None,
                "mw5Folder": source["mw5Folder"] if source else None,
                "tonnage": source["tonnage"] if source else None,
                "scale": result.get("scale") or (source["scale"] if source else None),
                "batch": batch_id,
                "status": result["status"],
                "durationS": result.get("durationS"),
                "failure": result.get("failure"),
                "package": result.get("package"),
            }
            if variant not in order:
                order.append(variant)

    assigned = set(ledger)
    missing = sorted(set(rows) - assigned)
    unknown = sorted(variant for variant in assigned if variant not in rows)
    succeeded = [row for row in ledger.values() if row["status"] == "ok"]
    failed = [row for row in ledger.values() if row["status"] == "failed"]
    environment = [row for row in ledger.values() if row["status"] == "environment"]

    clusters: dict[str, list[str]] = {}
    for row in failed + environment:
        code = (row.get("failure") or {}).get("code", "E_UNKNOWN")
        clusters.setdefault(code, []).append(row["variant"])

    chassis_matrix: dict[str, dict] = {}
    for row in rows.values():
        entry = chassis_matrix.setdefault(row["chassis"], {"ok": 0, "failed": 0, "remaining": 0,
                                                           "variants": []})
        entry["variants"].append(row["variant"])
        ledger_row = ledger.get(row["variant"])
        if ledger_row is None:
            entry["remaining"] += 1
        elif ledger_row["status"] == "ok":
            entry["ok"] += 1
        else:
            entry["failed"] += 1

    package_bytes = sum((row.get("package") or {}).get("bytes") or 0 for row in ledger.values())
    total_seconds = sum(row.get("durationS") or 0 for row in ledger.values())
    measured = len([row for row in ledger.values() if row.get("durationS")])

    summary = {
        "schema": 1,
        "manifest": {"variants": len(rows), "chassis": len(chassis_matrix)},
        "batches": [batch["batch"] for batch in batches],
        "counts": {
            "assigned": len(assigned),
            "ok": len(succeeded),
            "failed": len(failed),
            "environment": len(environment),
            "remaining": len(missing),
            "unknown": len(unknown),
        },
        "missing": missing,
        "unknown": unknown,
        "failureClusters": {code: sorted(variants) for code, variants in sorted(clusters.items())},
        "chassis": {code: {key: value for key, value in entry.items() if key != "variants"}
                    for code, entry in sorted(chassis_matrix.items())},
        "time": {"totalSeconds": round(total_seconds, 1),
                 "secondsPerVariant": round(total_seconds / measured, 1) if measured else None,
                 "measuredVariants": measured},
        "disk": {"packageBytes": package_bytes},
    }

    ledger_path = repo / args.ledger
    ledger_path.write_text(json.dumps({"schema": 1, "variants": dict(sorted(ledger.items()))}, indent=2)
                           + "\n", encoding="utf-8")
    summary_path = repo / args.summary
    summary_path.write_text(json.dumps(summary, indent=2) + "\n", encoding="utf-8")

    report = render_report(summary, ledger, rows, repo)
    (repo / args.report).write_text(report, encoding="utf-8")

    if args.progress:
        progress = (
            f"# Batch progress\n\n"
            f"- assigned **{summary['counts']['assigned']}** / {len(rows)}\n"
            f"- verified **{summary['counts']['ok']}**\n"
            f"- failed **{summary['counts']['failed']}**\n"
            f"- environment failures **{summary['counts']['environment']}**\n"
            f"- remaining **{summary['counts']['remaining']}**\n"
            f"- seconds per variant **{summary['time']['secondsPerVariant']}**\n"
            f"- package bytes **{package_bytes:,}**\n"
        )
        (repo / args.progress).write_text(progress, encoding="utf-8")

    print(f"ledger {ledger_path}: {len(ledger)} variants")
    print(f"summary {summary_path}")
    print(f"report {repo / args.report}")
    return 0


def render_report(summary: dict, ledger: dict, manifest_rows: dict, repo: Path) -> str:
    counts = summary["counts"]
    lines = [
        "# MW5 sprite batch — result report",
        "",
        f"- manifest: **{summary['manifest']['variants']}** variants across "
        f"**{summary['manifest']['chassis']}** chassis",
        f"- batches: {', '.join(summary['batches']) or 'none'}",
        f"- verified: **{counts['ok']}**",
        f"- failed: **{counts['failed']}**",
        f"- environment failures: **{counts['environment']}**",
        f"- remaining: **{counts['remaining']}**",
        f"- total render time: **{summary['time']['totalSeconds'] / 3600:.2f} h** "
        f"({summary['time']['secondsPerVariant']} s/variant over {summary['time']['measuredVariants']} variants)",
        f"- package bytes: **{summary['disk']['packageBytes']:,}**",
        "",
        "## Failures by code",
        "",
    ]
    if not summary["failureClusters"]:
        lines.append("None.")
    else:
        lines.append("| Code | Meaning | Variants |")
        lines.append("|---|---|---|")
        for code, variants in summary["failureClusters"].items():
            lines.append(f"| `{code}` | {FAILURE_LABELS.get(code, 'unknown')} | {', '.join(variants)} |")

    lines += ["", "## Per-chassis matrix", "",
              "| Chassis | Verified | Failed | Remaining |", "|---|---|---|---|"]
    for code, entry in summary["chassis"].items():
        lines.append(f"| {code} | {entry['ok']} | {entry['failed']} | {entry['remaining']} |")

    lines += ["", "## Failure detail", ""]
    if not summary["failureClusters"]:
        lines.append("None.")
    else:
        for variant, row in sorted(ledger.items()):
            failure = row.get("failure")
            if not failure:
                continue
            lines.append(f"### {variant} ({row['chassis']}, {row['tonnage']} t)")
            lines.append("")
            lines.append(f"- step: `{failure.get('step')}`")
            lines.append(f"- code: `{failure.get('code')}`")
            lines.append(f"- exit: {failure.get('exitCode')}")
            lines.append(f"- message: {failure.get('message')}")
            if failure.get("log"):
                try:
                    relative = Path(failure["log"]).resolve().relative_to(repo)
                except ValueError:
                    relative = failure["log"]
                lines.append(f"- log: `{relative}`")
            lines.append("")

    lines += ["## Packages", "",
              "| Variant | Scale | Bytes | SHA-256 |", "|---|---|---|---|"]
    for variant, row in sorted(ledger.items()):
        package = row.get("package") or {}
        if row["status"] != "ok":
            continue
        lines.append(f"| {variant} | {row['scale']} | {package.get('bytes', 0):,} | "
                     f"`{(package.get('sha256') or '')[:16]}` |")

    lines += [
        "",
        "## Reproduce one variant",
        "",
        "```powershell",
        "python tools/mw5-batch/run-variant.py --variant <VARIANT> --scale <SCALE> --blender <blender>",
        "```",
        "",
        "## Reproduce one batch",
        "",
        "```powershell",
        "python tools/mw5-batch/run-batch.py --batch artifacts/mw5/batch/batches/<BATCH>.json --blender <blender>",
        "```",
        "",
    ]
    return "\n".join(lines)


if __name__ == "__main__":
    raise SystemExit(main())
