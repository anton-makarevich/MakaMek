"""Run one assigned batch through `run-variant.py` and write its result file.

A batch is a coordinator-written JSON file with a batch id and one row per variant:

    {"batch": "04", "variants": [{"variant": "HBK-4G", "scale": 6.71}, ...]}

The script never renders, packs or edits anything itself: it invokes `run-variant.py` once per variant
as a subprocess, so a crash in one variant cannot take the batch down, and it writes the collected
status rows to `<batch>-results.json` next to the batch file.

A variant failure (exit 1) is recorded and the batch continues. An environment failure (exit 3) stops
the batch immediately: the coordinator escalates instead of burning the remaining variants.

Usage:

    python tools/mw5-batch/run-batch.py --batch artifacts/mw5/batch/batches/b00.json --blender <path> \
        --blender-threads 3

Exit codes: 0 the batch ran to completion (variant failures are data, not a batch failure),
1 the batch file is invalid, 3 the environment is unusable.
"""

import argparse
import json
import os
import shutil
import subprocess
import sys
import time
from pathlib import Path

RUN_VARIANT = Path("tools/mw5-batch/run-variant.py")


def utc_now() -> str:
    return time.strftime("%Y-%m-%dT%H:%M:%SZ", time.gmtime())


def read_status_bytes(path: Path) -> bytes | None:
    """Snapshot status.json so a stale report cannot be mistaken for this child's report."""
    try:
        return path.read_bytes()
    except OSError:
        return None


def load_batch(path: Path) -> dict:
    batch = json.loads(path.read_text(encoding="utf-8"))
    if not batch.get("batch"):
        raise ValueError("batch file has no 'batch' id")
    variants = batch.get("variants") or []
    if not variants:
        raise ValueError("batch file has no variants")
    seen = set()
    for row in variants:
        variant = row.get("variant")
        if not variant:
            raise ValueError("a batch row has no variant")
        if variant in seen:
            raise ValueError(f"variant {variant!r} appears twice in the batch")
        seen.add(variant)
        scale = row.get("scale")
        if not isinstance(scale, (int, float)) or scale <= 0:
            raise ValueError(f"variant {variant!r} has no positive scale")
    return batch


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("--batch", required=True, help="batch JSON file")
    parser.add_argument("--repo", default=".", help="repository root (default: current directory)")
    parser.add_argument("--batch-root", default="artifacts/mw5/batch", help="batch work root")
    parser.add_argument("--packages-root", default="artifacts/mw5/packages/v2-root", help="package root")
    parser.add_argument("--blender", default=os.environ.get("BLENDER") or shutil.which("blender"),
                        help="Blender executable (default: $BLENDER, then PATH)")
    parser.add_argument("--pak-path", default=os.environ.get("MW5_PAKS_PATH"),
                        help="MW5 paks directory (default: $MW5_PAKS_PATH)")
    parser.add_argument("--blender-threads", type=int, default=0,
                        help="cap each Blender process with -t N (0 = all cores; use 3 with five agents)")
    parser.add_argument("--results", default=None, help="result file (default: <batch>-results.json)")
    parser.add_argument("--timeout-scale", type=float, default=1.0)
    parser.add_argument("--force", action="store_true")
    args = parser.parse_args()

    repo = Path(args.repo).resolve()
    batch_path = Path(args.batch)
    if not batch_path.is_absolute():
        batch_path = (repo / batch_path).resolve()
    try:
        batch = load_batch(batch_path)
    except (OSError, ValueError, json.JSONDecodeError) as ex:
        print(f"invalid batch: {ex}", file=sys.stderr)
        return 1

    results_path = Path(args.results) if args.results else batch_path.with_name(
        f"{batch_path.stem}-results.json")
    started = utc_now()
    clock = time.perf_counter()
    rows = []
    environment_failure = None

    for row in batch["variants"]:
        variant = row["variant"]
        command = [
            sys.executable, str(repo / RUN_VARIANT),
            "--variant", variant,
            "--scale", f"{row['scale']:g}",
            "--repo", str(repo),
            "--batch-root", args.batch_root,
            "--packages-root", args.packages_root,
            "--timeout-scale", f"{args.timeout_scale:g}",
        ]
        if args.blender:
            command.extend(["--blender", args.blender])
        if args.pak_path:
            command.extend(["--pak-path", args.pak_path])
        if args.blender_threads:
            command.extend(["--blender-threads", str(args.blender_threads)])
        if args.force:
            command.append("--force")

        status_path = repo / args.batch_root / variant / "status.json"
        status_before = read_status_bytes(status_path)

        print(f"[batch {batch['batch']}] {variant} ...", flush=True)
        completed = subprocess.run(command, cwd=repo)

        status_bytes = read_status_bytes(status_path)
        # run-variant.py returns 0 from its "already done" path without rewriting status.json, so a
        # successful exit may legitimately reuse the previous report. A nonzero exit may only use the
        # report when this invocation replaced it; otherwise it is an earlier run's failure and must
        # not decide whether the batch stops.
        status_is_current = status_bytes != status_before
        status: dict = {}
        if status_bytes is not None:
            try:
                decoded = json.loads(status_bytes)
            except json.JSONDecodeError as ex:
                print(f"[batch {batch['batch']}] {variant}: unreadable status report ({ex})",
                      file=sys.stderr)
            else:
                if isinstance(decoded, dict):
                    status = decoded
                else:
                    print(f"[batch {batch['batch']}] {variant}: status report is not a JSON object",
                          file=sys.stderr)

        if not (status_is_current or (completed.returncode == 0 and status.get("status") == "ok")):
            status = {}
        failure = status.get("failure")
        if not isinstance(failure, dict):
            failure = None
        failure_code = (failure or {}).get("code")

        if completed.returncode == 0 and status.get("status") == "ok":
            outcome = "ok"
        elif completed.returncode == 3 or failure_code == "E_ENVIRONMENT":
            outcome = "environment"
            environment_failure = failure if failure_code == "E_ENVIRONMENT" else {
                "code": "E_ENVIRONMENT",
                "message": f"script exited {completed.returncode} without an environment report",
            }
        else:
            outcome = "failed"

        rows.append({
            "variant": variant,
            "status": outcome,
            "scale": row["scale"],
            "durationS": status.get("durationS"),
            "steps": status.get("steps", []),
            "failure": failure,
            "package": status.get("package"),
        })
        print(f"[batch {batch['batch']}] {variant}: {outcome}", flush=True)
        if outcome == "environment":
            print(f"[batch {batch['batch']}] environment failure, stopping: {environment_failure}",
                  file=sys.stderr)
            break

    assigned = [row["variant"] for row in batch["variants"]]
    recorded = [row["variant"] for row in rows]
    report = {
        "schema": 1,
        "batch": batch["batch"],
        "batchFile": str(batch_path),
        "startedAt": started,
        "finishedAt": utc_now(),
        "durationS": round(time.perf_counter() - clock, 1),
        "status": "environment" if environment_failure else "ok",
        "environment": environment_failure,
        "assigned": assigned,
        "unrecorded": sorted(set(assigned) - set(recorded)),
        "variants": rows,
    }
    results_path.parent.mkdir(parents=True, exist_ok=True)
    results_path.write_text(json.dumps(report, indent=2) + "\n", encoding="utf-8")
    succeeded = sum(1 for row in rows if row["status"] == "ok")
    failed = sum(1 for row in rows if row["status"] == "failed")
    print(f"[batch {batch['batch']}] wrote {results_path}: {succeeded} ok, {failed} failed, "
          f"{len(report['unrecorded'])} unrecorded")
    return 3 if environment_failure else 0


if __name__ == "__main__":
    raise SystemExit(main())
