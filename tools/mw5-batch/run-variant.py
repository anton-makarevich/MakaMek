"""Render, sheet, preview and pack one variant through the exact MW5 sprite pipeline.

One variant, start to finish, with every step logged and every failure recorded as facts (step, exit
code, tool message, log path). The script never repairs an artefact and never touches a tracked file:
a failed step is written to `status.json` and the variant is abandoned for the coordinator to triage.

Pipeline (issue #1830 section 4.3):

    assemble (static + animated Walk/Run) -> render (board sprite + part masks) -> sheet
    -> prone still -> preview render -> preview.py -> stage -> MmuxPackager -> verify-package.py

Usage:

    python tools/mw5-batch/run-variant.py --variant AS7-D --scale 5.098
    python tools/mw5-batch/run-variant.py --variant LCT-1E --scale 7.217 --force

Exit codes: 0 the variant is verified, 1 a step failed (recorded in status.json), 2 bad arguments,
3 the environment is unusable (missing Blender, paks or a built tool).
"""

import argparse
import hashlib
import json
import math
import os
import shutil
import subprocess
import sys
import time
from pathlib import Path

BOARD_REF_SCALE = 5.098
PREVIEW_REF_SCALE = 5.39
PREVIEW_FACTOR = PREVIEW_REF_SCALE / BOARD_REF_SCALE

EXTRACTOR = Path("src/MakaMek.Tools/MW5Extractor/MW5Extractor.Cli/bin/Release/net11.0/MW5Extractor.Cli.dll")
PACKAGER = Path("src/MakaMek.Tools/MmuxPackager/bin/Release/net11.0/MmuxPackager.dll")
SHEET = Path("tools/blender/sheet.py")
PREVIEW_TOOL = Path("tools/blender/preview.py")
PARTS_TOOL = Path("tools/blender/parts.py")
RENDER = Path("tools/blender/render.py")
VERIFY = Path("tools/mw5-batch/verify-package.py")

BOARD_PRESET = Path("tools/blender/board-topdown.json")
PREVIEW_PRESET = Path("tools/blender/unit-preview.json")

# The preview product has a fixed canvas and an 8 px margin, so a tall chassis at its volume-corrected
# px/m can push the silhouette through the top edge. The preset has a readability *floor*
# (`minimumHeightCoverage`); this is the matching canvas *ceiling*: the preview scale is reduced just
# enough for the model's front projection to fit the usable height, and the reduction is recorded.
PREVIEW_MARGIN_PX = 8

CLIPS = ("Walk", "Run")
STATIC_POSE = "Idle"
TOP_DOWN_PACKAGE_OUTPUTS = ("unit-sprites.png", "unit-sprites.json", "unit-parts.png", "unit-parts.json")
PRONE_PACKAGE_OUTPUTS = ("unit-prone.png", "unit-prone-parts.png", "unit-prone-parts.json")
PREVIEW_PACKAGE_OUTPUTS = ("unit-preview.png", "unit-preview.json",
                           "unit-preview-parts.png", "unit-preview-parts.json")
SHEET_OUTPUTS = ("unit.png", *TOP_DOWN_PACKAGE_OUTPUTS, "unit-mask-palette.json")
PRONE_OUTPUTS = (*PRONE_PACKAGE_OUTPUTS, "unit-prone-mask-palette.json")
PREVIEW_OUTPUTS = (*PREVIEW_PACKAGE_OUTPUTS, "unit-preview-mask-palette.json")
SUPERSAMPLE = 4
MASK_DILATION = 2
PRONE_PITCH = 85.0
PRONE_VIEW = "prone"

DEFAULT_TIMEOUTS = {
    "assemble-static": 600,
    "assemble-animated": 600,
    "render": 3600,
    "sheet": 900,
    "prone": 900,
    "prone-parts": 300,
    "preview-render": 900,
    "preview": 300,
    "preview-parts": 300,
    "stage": 120,
    "pack": 300,
    "verify": 600,
}

FAILURE_CODES = {
    "assemble-static": "E_ASSEMBLE",
    "assemble-animated": "E_ASSEMBLE",
    "render": "E_RENDER",
    "sheet": "E_SHEET",
    "prone": "E_PRONE",
    "prone-parts": "E_PRONE",
    "preview-render": "E_PREVIEW",
    "preview": "E_PREVIEW",
    "preview-parts": "E_PREVIEW",
    "stage": "E_STAGE",
    "pack": "E_PACK",
    "verify": "E_VERIFY_STRUCTURE",
}


class StepFailed(Exception):
    def __init__(self, step: str, code: str, message: str, exit_code: int | None = None):
        super().__init__(message)
        self.step = step
        self.code = code
        self.message = message
        self.exit_code = exit_code


class EnvironmentProblem(Exception):
    pass


def utc_now() -> str:
    return time.strftime("%Y-%m-%dT%H:%M:%SZ", time.gmtime())


def sha256(path: Path) -> str:
    digest = hashlib.sha256()
    with path.open("rb") as handle:
        for block in iter(lambda: handle.read(1024 * 1024), b""):
            digest.update(block)
    return digest.hexdigest()


def render_yaw(model_space: str, view: str) -> float:
    """Return the model yaw for a product view.

    Canonical models face -Y, which is what both the top-down board camera and the preview/prone
    cameras expect. Board sprites face +Y on screen, while preview and prone use the canonical -Y
    facing. Animated MW5 models stay in source space facing +X, so the board needs +90 and the
    canonical preview/prone views need -90.
    """
    if view not in ("board", "preview", "prone"):
        raise ValueError(f"unknown render view: {view!r}")
    if model_space == "mw5-source":
        return 90.0 if view == "board" else -90.0
    if model_space == "canonical":
        return 0.0
    raise ValueError(f"unknown modelSpace: {model_space!r}")


def assembly_render_yaw(assembly: dict, view: str) -> float:
    """Resolve the yaw for an assembly report and product view."""
    model_space = assembly.get("modelSpace")
    yaw = render_yaw(model_space, view)
    if view == "board":
        reported = assembly.get("modelYawDegrees")
        if reported is not None:
            return float(reported)
    return yaw


def assembly_completeness_problem(assembly: dict) -> str | None:
    """Return why an assembly report is incomplete, or None when it is intact."""
    try:
        render_yaw(assembly.get("modelSpace"), "board")
        if assembly.get("modelYawDegrees") is not None:
            float(assembly["modelYawDegrees"])
    except (TypeError, ValueError) as error:
        return f"invalid assembly orientation: {error}"
    parts = assembly.get("parts")
    if not isinstance(parts, list):
        return "assembly report has no parts list"
    cockpits = [part for part in parts if isinstance(part, dict) and part.get("kind") == "cockpit"]
    if len(cockpits) != 1:
        return f"expected exactly one cockpit part, found {len(cockpits)}"
    cockpit = cockpits[0]
    if int(cockpit.get("vertexCount") or 0) <= 0 or int(cockpit.get("triangleCount") or 0) <= 0:
        return "cockpit part has no geometry"
    if not str(cockpit.get("bone") or "").strip():
        return "cockpit part has no bone"
    for warning in assembly.get("warnings") or []:
        text = str(warning).lower()
        if "part skipped" in text or ("bone '" in text and "not found" in text):
            return f"assembly warning indicates a missing part: {warning}"
    return None


def _compared_parts(report: dict) -> object:
    parts = report.get("parts")
    if not isinstance(parts, list):
        return parts
    return [
        {key: value for key, value in part.items() if key != "glbPath"}
        if isinstance(part, dict) else part
        for part in parts
    ]


def assembly_pair_problem(static: dict, animated: dict) -> str | None:
    """Return why the static and animated assembly reports diverge, or None when they match."""
    if _compared_parts(static) != _compared_parts(animated):
        return "static and animated part lists differ"
    for field in ("vertexCount", "triangleCount"):
        if static.get(field) != animated.get(field):
            return f"static and animated {field} differ"
    return None


def load_mask_palette_artifact(path: Path) -> dict:
    """Read the name-to-id mapping written by a mask generator."""
    with path.open(encoding="utf-8") as handle:
        document = json.load(handle)
    palette = document.get("palette") if isinstance(document, dict) else None
    if not isinstance(palette, dict) or not palette:
        raise ValueError(f"{path.name} has no palette object")
    return {str(name): int(value) for name, value in palette.items()}


def mask_palette_mismatch(view_palettes: dict[str, dict]) -> str | None:
    """Require every view to use the exact same name-to-id map, independent of property order."""
    if not view_palettes:
        return "no mask palette artifacts were supplied"
    reference_view, reference = next(iter(view_palettes.items()))
    for view, palette in view_palettes.items():
        if palette != reference:
            return (f"mask palette for {view} view differs from {reference_view} view: "
                    f"{view}={palette} expected={reference}")
    return None


class Runner:
    def __init__(self, args: argparse.Namespace):
        self.args = args
        self.repo = Path(args.repo).resolve()
        self.batch_root = (self.repo / args.batch_root).resolve()
        self.packages_root = (self.repo / args.packages_root).resolve()
        self.work = self.batch_root / args.variant
        self.logs = self.work / "logs"
        self.scale = float(args.scale)
        self.preview_scale = round(self.scale * PREVIEW_FACTOR, 4)
        self.preview_scale_applied = self.preview_scale
        self.preview_ceiling_applied = False
        self.correction = round(self.scale / BOARD_REF_SCALE, 6)
        self.steps: list[dict] = []
        preset = json.loads((self.repo / PREVIEW_PRESET).read_text(encoding="utf-8"))
        preview_view = preset.get("preview", {})
        view = preset.get("views", {}).get(preview_view.get("view", ""), {})
        self.preview_pitch = float(view.get("pitchDegrees", 10))
        self.preview_canvas = int(preset.get("output", {}).get("cellWidth", 128))
        self.preview_margin = int(preview_view.get("marginPx", PREVIEW_MARGIN_PX))

    # -- helpers ---------------------------------------------------------------------------------

    def log(self, message: str) -> None:
        print(f"[{self.args.variant}] {message}", flush=True)

    def run_command(self, step: str, command: list[str], timeout: int, env: dict | None = None) -> int:
        self.logs.mkdir(parents=True, exist_ok=True)
        log_path = self.logs / f"{step}.log"
        started = time.perf_counter()
        with log_path.open("w", encoding="utf-8", errors="replace") as handle:
            handle.write("$ " + " ".join(command) + "\n\n")
            handle.flush()
            try:
                completed = subprocess.run(
                    command,
                    cwd=self.repo,
                    stdout=handle,
                    stderr=subprocess.STDOUT,
                    timeout=timeout,
                    env=env,
                    text=True,
                )
                exit_code = completed.returncode
            except subprocess.TimeoutExpired:
                handle.write(f"\n[timeout after {timeout}s]\n")
                exit_code = 124
            except OSError as ex:
                handle.write(f"\n[could not start: {ex}]\n")
                exit_code = 127
        duration = round(time.perf_counter() - started, 1)
        self.steps.append({"name": step, "status": "ok" if exit_code == 0 else "failed",
                           "durationS": duration, "exitCode": exit_code, "log": str(log_path)})
        self.log(f"{step}: exit {exit_code} in {duration}s")
        return exit_code

    def require(self, step: str, condition: bool, code: str, message: str) -> None:
        if not condition:
            raise StepFailed(step, code, message)

    def step(self, name: str, command: list[str], env: dict | None = None) -> None:
        code = self.run_command(name, command, int(DEFAULT_TIMEOUTS[name] * self.args.timeout_scale), env)
        if code != 0:
            raise StepFailed(name, FAILURE_CODES[name], f"command exited {code}", code)

    def blender(self, script: Path) -> list[str]:
        """Blender headless invocation; `-t N` caps threads so five agents can share one host."""
        command = [self.args.blender, "-b"]
        if self.args.blender_threads > 0:
            command += ["-t", str(self.args.blender_threads)]
        return command + ["--factory-startup", "-noaudio", "--python-exit-code", "1", "-P", str(self.repo / script), "--"]

    def paths(self) -> dict:
        return {
            "assemble": self.work / "assemble",
            "render": self.work / "render",
            "sheet": self.work / "sheet",
            "preview": self.work / "preview",
            "stage": self.work / "stage",
            "package": self.packages_root / "units" / "mechs" / f"{self.args.variant}.mmux",
        }

    def reused(self, name: str) -> bool:
        """True when the step was served from cache in this run, so its outputs are still current."""
        return any(step["name"] == name and step["status"] == "skipped" for step in self.steps)

    def input_changed(self, step: str, source: Path, signature: str | None = None) -> bool:
        """True when the cached output of `step` came from a different input generation."""
        marker = self.work / f".{step}-input.sha256"
        current = signature if signature is not None else sha256(source)
        return not marker.is_file() or marker.read_text(encoding="utf-8").strip() != current

    def record_input(self, step: str, source: Path, signature: str | None = None) -> None:
        current = signature if signature is not None else sha256(source)
        (self.work / f".{step}-input.sha256").write_text(current + "\n", encoding="utf-8")

    @staticmethod
    def render_signature(source: Path, **settings) -> str:
        """Fingerprint a render input together with the settings that affect its orientation."""
        payload = json.dumps({"source": sha256(source), "settings": settings}, sort_keys=True)
        return hashlib.sha256(payload.encode("utf-8")).hexdigest()

    def read_assembly(self, paths: dict, variant: str, animated: bool) -> dict:
        suffix = ".animated.assembly.json" if animated else ".assembly.json"
        report = paths["assemble"] / f"{variant}{suffix}"
        return json.loads(report.read_text(encoding="utf-8"))

    def view_render_input(self, paths: dict, variant: str, view: str) -> tuple[Path, float, str]:
        animated = paths["assemble"] / f"{variant}.animated.glb"
        yaw = assembly_render_yaw(self.read_assembly(paths, variant, animated=True), view)
        if view == "board" and yaw == 90.0:
            return animated, yaw, sha256(animated)
        settings = {"view": view, "yaw": yaw}
        if view == PRONE_VIEW:
            settings["pitch"] = PRONE_PITCH
        return animated, yaw, self.render_signature(animated, **settings)

    def recorded_package_matches(self, package: Path) -> bool:
        status_path = self.work / "status.json"
        if not status_path.is_file() or not package.is_file():
            return False
        try:
            status = json.loads(status_path.read_text(encoding="utf-8"))
            recorded = status.get("package") or {}
            if Path(recorded.get("path") or "").resolve() != package.resolve():
                return False
            return recorded.get("sha256") == sha256(package)
        except (OSError, TypeError, ValueError, json.JSONDecodeError):
            return False

    def discard_sheet(self, paths: dict) -> None:
        """Drop the sheet outputs and everything derived from them, durably, before a rebuild."""
        for name in SHEET_OUTPUTS:
            (paths["sheet"] / name).unlink(missing_ok=True)
        self.discard(paths, "stage", package=True)

    def discard(self, paths: dict, *names: str, package: bool = False) -> None:
        """Drop cached artefacts whose upstream inputs changed, so a resume never mixes generations."""
        for name in names:
            shutil.rmtree(self.work / name, ignore_errors=True)
        if package:
            paths["package"].unlink(missing_ok=True)

    # -- pipeline --------------------------------------------------------------------------------

    def check_environment(self) -> None:
        if not (self.repo / EXTRACTOR).is_file():
            raise EnvironmentProblem(f"missing extractor build: {EXTRACTOR} (build it in Release)")
        if not (self.repo / PACKAGER).is_file():
            raise EnvironmentProblem(f"missing packager build: {PACKAGER} (build it in Release)")
        if not self.args.blender:
            raise EnvironmentProblem("Blender not found; pass --blender or set BLENDER")
        paks = self.args.pak_path or os.environ.get("MW5_PAKS_PATH")
        if not paks or not Path(paks).is_dir():
            raise EnvironmentProblem("MW5_PAKS_PATH / --pak-path does not point at the paks directory")
        self.paks = paks

    def step_assemble_static(self, paths: dict) -> None:
        variant = self.args.variant
        glb = paths["assemble"] / f"{variant}.glb"
        report = paths["assemble"] / f"{variant}.assembly.json"
        if glb.is_file() and report.is_file() and glb.stat().st_size > 0:
            assembly = json.loads(report.read_text(encoding="utf-8"))
            if assembly.get("variant") == variant and assembly.get("modelSpace") == "canonical":
                # A cached assembly is only reusable if it still passes the acceptance checks: a first
                # attempt can write both files and fail them, and a retry must not render that model.
                self.check_unmapped("assemble-static", assembly)
                self.steps.append({"name": "assemble-static", "status": "skipped", "durationS": 0})
                return
        self.step("assemble-static", [
            "dotnet", str(self.repo / EXTRACTOR), "assemble", variant,
            "--out", str(paths["assemble"]), "--paks", self.paks,
        ])
        self.require("assemble-static", glb.is_file() and glb.stat().st_size > 0, "E_ASSEMBLE",
                     f"{glb.name} was not written")
        assembly = json.loads(report.read_text(encoding="utf-8"))
        self.require("assemble-static", assembly.get("variant") == variant, "E_ASSEMBLE",
                     f"assembly variant is {assembly.get('variant')!r}")
        self.require("assemble-static", assembly.get("modelSpace") == "canonical", "E_ASSEMBLE",
                     f"static assembly is in {assembly.get('modelSpace')!r} space")
        self.check_unmapped("assemble-static", assembly)

    def step_assemble_animated(self, paths: dict) -> None:
        variant = self.args.variant
        glb = paths["assemble"] / f"{variant}.animated.glb"
        report = paths["assemble"] / f"{variant}.animated.assembly.json"
        if glb.is_file() and report.is_file() and glb.stat().st_size > 0:
            assembly = json.loads(report.read_text(encoding="utf-8"))
            names = {clip.get("name") for clip in assembly.get("animations", [])}
            if names >= set(CLIPS):
                for clip in assembly["animations"]:
                    if clip.get("name") in CLIPS:
                        self.require("assemble-animated", int(clip.get("sampledFrames") or 0) > 0,
                                     "E_CLIPS", f"clip {clip['name']} sampled no frames")
                self.check_unmapped("assemble-animated", assembly)
                self.steps.append({"name": "assemble-animated", "status": "skipped", "durationS": 0})
                return
        self.step("assemble-animated", [
            "dotnet", str(self.repo / EXTRACTOR), "assemble", variant,
            "--clips", *CLIPS,
            "--out", str(paths["assemble"]), "--paks", self.paks,
        ])
        self.require("assemble-animated", glb.is_file() and glb.stat().st_size > 0, "E_CLIPS",
                     f"{glb.name} was not written")
        assembly = json.loads(report.read_text(encoding="utf-8"))
        names = {clip.get("name") for clip in assembly.get("animations", [])}
        missing = sorted(set(CLIPS) - names)
        self.require("assemble-animated", not missing, "E_CLIPS",
                     f"animated assembly is missing clips: {', '.join(missing)}")
        for clip in assembly["animations"]:
            if clip.get("name") in CLIPS:
                self.require("assemble-animated", int(clip.get("sampledFrames") or 0) > 0, "E_CLIPS",
                             f"clip {clip['name']} sampled no frames")
        self.check_unmapped("assemble-animated", assembly)

    def check_unmapped(self, step: str, assembly: dict) -> None:
        unexpected = []
        for entry in assembly.get("unmapped", []):
            text = json.dumps(entry) if not isinstance(entry, str) else entry
            lowered = text.lower()
            if "melee" in lowered or "empty" in lowered or "no visual" in lowered:
                continue
            unexpected.append(text)
        self.require(step, not unexpected, "E_ASSEMBLE",
                     f"unexpected unmapped weapons: {'; '.join(unexpected)}")

    def check_assemblies(self, paths: dict) -> None:
        static = self.read_assembly(paths, self.args.variant, animated=False)
        animated = self.read_assembly(paths, self.args.variant, animated=True)
        problem = assembly_pair_problem(static, animated)
        for step, report in (("assemble-static", static), ("assemble-animated", animated)):
            problem = assembly_completeness_problem(report) or problem
        if problem is not None:
            self.discard(paths, "stage", package=True)
            self.require("assemble-static", False, "E_ASSEMBLE", problem)

    def step_render(self, paths: dict) -> None:
        variant = self.args.variant
        animated, yaw, signature = self.view_render_input(paths, variant, "board")
        if self.input_changed("render", animated, signature):
            # Frames from a different animated assembly generation cannot be reused, and every
            # artefact derived from those frames is stale too. The marker is only written after a
            # successful render, so an interruption keeps the invalidation across the resume.
            self.discard(paths, "render")
            self.discard_sheet(paths)
        report_path = paths["render"] / "report.json"
        if report_path.is_file() and self._render_outputs_ok(report_path):
            self.steps.append({"name": "render", "status": "skipped", "durationS": 0})
            return
        self.step("render", [
            *self.blender(RENDER),
            "--model", str(paths["assemble"] / f"{variant}.animated.glb"),
            "--preset", str(self.repo / BOARD_PRESET),
            "--scale", f"{self.scale:g}",
            "--model-yaw", f"{yaw:g}",
            "--fit", "--supersample", str(SUPERSAMPLE),
            "--clips", ",".join(CLIPS),
            "--static-pose", STATIC_POSE,
            "--part-masks",
            "--out", str(paths["render"]),
            "--report", str(report_path),
        ])
        self.require("render", report_path.is_file(), "E_RENDER", "render.py wrote no report")
        report = json.loads(report_path.read_text(encoding="utf-8"))
        applied = report.get("appliedScale")
        self.require("render", applied is not None and abs(float(applied) - self.scale) <= 1e-6, "E_RENDER",
                     f"appliedScale {applied!r} != requested {self.scale:g}")
        missing = self.missing_frames(report)
        self.require("render", not missing, "E_FRAMES", f"{len(missing)} frame(s) missing: {missing[:5]}")
        self.record_input("render", animated, signature)

    def missing_frames(self, report: dict) -> list[str]:
        missing = []
        frames = report.get("frames") or []
        frames_root = Path(frames[0]).parent.parent if frames else None
        for animation in report.get("animations", []):
            clip = animation["clip"]
            count = int(animation["frames"])
            for index in range(1, count + 1):
                candidate = frames_root / clip / f"{index:03d}.png" if frames_root else None
                if candidate is None or not candidate.is_file() or candidate.stat().st_size == 0:
                    missing.append(str(candidate))
        if report.get("staticFrame"):
            static = Path(report["staticFrame"])
            if not static.is_file() or static.stat().st_size == 0:
                missing.append(str(static))
        for frame in (report.get("partMasks") or {}).get("frames", []):
            candidate = Path(frame)
            if not candidate.is_file() or candidate.stat().st_size == 0:
                missing.append(str(candidate))
        static_mask = (report.get("partMasks") or {}).get("staticFrame")
        if static_mask and (not Path(static_mask).is_file() or Path(static_mask).stat().st_size == 0):
            missing.append(str(static_mask))
        return missing

    def _render_outputs_ok(self, report_path: Path) -> bool:
        try:
            report = json.loads(report_path.read_text(encoding="utf-8"))
        except json.JSONDecodeError:
            return False
        if report.get("appliedScale") is None or abs(float(report["appliedScale"]) - self.scale) > 1e-6:
            return False
        return not self.missing_frames(report)

    def step_sheet(self, paths: dict) -> None:
        sheet = paths["sheet"]
        if all((sheet / name).is_file() and (sheet / name).stat().st_size > 0 for name in SHEET_OUTPUTS):
            self.steps.append({"name": "sheet", "status": "skipped", "durationS": 0})
            return
        # The sheet is about to be rebuilt; drop its outputs and everything derived from them before
        # running, so a failure between the sheet and the next step cannot leave a stale stage.
        # `unit-prone.png` lives here too and comes from the static model, so it is kept.
        self.discard_sheet(paths)
        variant = self.args.variant
        yaw = assembly_render_yaw(self.read_assembly(paths, variant, animated=True), "board")
        self.step("sheet", [
            sys.executable, str(self.repo / SHEET),
            "--frames", str(paths["render"] / "frames"),
            "--frames-parts", str(paths["render"] / "frames-parts"),
            "--report", str(paths["render"] / "report.json"),
            "--assembly", str(paths["assemble"] / f"{variant}.animated.assembly.json"),
            "--preset", str(self.repo / BOARD_PRESET),
            "--out", str(sheet),
            "--frames-out", str(paths["render"] / "frames-1x"),
            "--name", variant,
            "--model-yaw", f"{yaw:g}",
            "--mask-dilation", str(MASK_DILATION),
        ])
        for name in SHEET_OUTPUTS:
            target = sheet / name
            self.require("sheet", target.is_file() and target.stat().st_size > 0, "E_SHEET",
                         f"{name} was not written")

    def stage_preview(self, paths: dict) -> None:
        """Decide the preview px/m: nominal correction, reduced only if the model would clip the canvas.

        The front projection is estimated as `height * cos(pitch) + 0.5 * depth * sin(pitch)`: the
        silhouette is dominated by height, and the half-depth term still keeps a deep torso from
        clipping the top without over-clamping (measured on AS7-D: 20.36 m estimated vs 19.86 m actual
        projection, so the Atlas keeps its reference 5.39 px/m).
        """
        assembly = json.loads((paths["assemble"] / f"{self.args.variant}.assembly.json").read_text(
            encoding="utf-8"))
        extent = (assembly.get("bounds") or {}).get("extent") or {}
        height = float(extent.get("y") or 0)
        depth = float(extent.get("z") or 0)
        if height <= 0:
            return
        pitch = math.radians(self.preview_pitch)
        projected = 2.0 * (height * math.cos(pitch) + 0.5 * depth * math.sin(pitch))
        usable = self.preview_canvas - 2 * self.preview_margin
        if projected <= 0 or usable <= 0:
            return
        ceiling = usable / projected
        if ceiling < self.preview_scale:
            self.preview_scale_applied = round(ceiling, 4)
            self.preview_ceiling_applied = True

    def step_prone(self, paths: dict) -> None:
        variant = self.args.variant
        out = self.work / "prone"
        targets = [paths["sheet"] / name for name in PRONE_OUTPUTS]
        animated, yaw, signature = self.view_render_input(paths, variant, PRONE_VIEW)
        if self.input_changed("prone", animated, signature):
            # The prone token is rendered from the animated assembly at the current scale; it carries
            # the skeleton vertex groups the part-mask pass classifies faces by. Its rest pose matches
            # the static assembly's canonical geometry.
            for target in targets:
                target.unlink(missing_ok=True)
            self.discard(paths, "stage", package=True)
        if all(target.is_file() and target.stat().st_size > 0 for target in targets):
            self.steps.append({"name": "prone", "status": "skipped", "durationS": 0})
            return
        for target in targets:
            target.unlink(missing_ok=True)
        self.discard(paths, "stage", package=True)
        shutil.rmtree(out, ignore_errors=True)
        report_path = out / "report.json"
        self.step("prone", [
            *self.blender(RENDER),
            "--model", str(animated),
            "--preset", str(self.repo / BOARD_PRESET),
            "--scale", f"{self.scale:g}",
            "--model-yaw", f"{yaw:g}",
            "--view", PRONE_VIEW,
            "--model-pitch", f"{PRONE_PITCH:g}",
            "--fit", "--supersample", str(SUPERSAMPLE),
            "--clips", "",
            "--static-pose", STATIC_POSE,
            "--part-masks",
            "--out", str(out),
            "--report", str(report_path),
        ])
        frame = out / "frames-static" / "001.png"
        mask_frame = out / "frames-parts-static" / "001.png"
        self.require("prone", frame.is_file() and frame.stat().st_size > 0, "E_PRONE",
                     "the prone static frame was not rendered")
        self.require("prone", mask_frame.is_file() and mask_frame.stat().st_size > 0, "E_PRONE",
                     "the prone static part mask was not rendered")
        from PIL import Image

        original = Image.open(frame).convert("RGBA")
        size = (max(1, original.width // SUPERSAMPLE), max(1, original.height // SUPERSAMPLE))
        target = targets[0]
        target.parent.mkdir(parents=True, exist_ok=True)
        original.resize(size, Image.BOX).save(target)
        self.step("prone-parts", [
            sys.executable, str(self.repo / PARTS_TOOL),
            "--kind", "prone",
            "--mask-frame", str(mask_frame),
            "--report", str(report_path),
            "--image", str(target),
            "--out", str(paths["sheet"]),
            "--name", variant,
            "--mask-dilation", str(MASK_DILATION),
        ])
        self.require("prone-parts", all(target.is_file() and target.stat().st_size > 0
                                        for target in targets), "E_PRONE",
                     "the prone part mask pair was not written")
        self.record_input("prone", animated, signature)

    def step_preview(self, paths: dict) -> None:
        preview = paths["preview"]
        variant = self.args.variant
        animated = paths["assemble"] / f"{variant}.animated.glb"
        png, metadata = preview / "unit-preview.png", preview / "unit-preview.json"
        outputs = [preview / name for name in PREVIEW_OUTPUTS]
        animated, yaw, signature = self.view_render_input(paths, variant, "preview")
        if self.input_changed("preview", animated, signature):
            # The preview scale is derived from the static model's bounds, and the render runs on the
            # animated assembly so the part-mask pass has the skeleton's vertex groups.
            self.discard(paths, "preview")
            self.discard(paths, "stage", package=True)
        self.stage_preview(paths)
        if all(path.is_file() and path.stat().st_size > 0 for path in outputs):
            try:
                sheet = json.loads(metadata.read_text(encoding="utf-8"))
                recorded = float((sheet.get("scale") or {}).get("pxPerMetre") or 0)
            except (json.JSONDecodeError, TypeError, ValueError):
                recorded = 0
            if abs(recorded - self.preview_scale_applied) <= 1e-3:
                self.steps.append({"name": "preview-render", "status": "skipped", "durationS": 0})
                self.steps.append({"name": "preview", "status": "skipped", "durationS": 0})
                return
        self.discard(paths, "preview", "stage", package=True)
        report_path = preview / "render-report.json"
        self.step("preview-render", [
            *self.blender(RENDER),
            "--model", str(animated),
            "--preset", str(self.repo / PREVIEW_PRESET),
            "--scale", f"{self.preview_scale_applied:g}",
            "--model-yaw", f"{yaw:g}",
            "--static-pose", STATIC_POSE,
            "--supersample", str(SUPERSAMPLE),
            "--preview",
            "--part-masks",
            "--out", str(preview),
            "--report", str(report_path),
        ])
        frame = preview / "frames-preview" / "001.png"
        mask_frame = preview / "frames-parts-preview" / "001.png"
        self.require("preview-render", frame.is_file() and frame.stat().st_size > 0, "E_PREVIEW",
                     "preview frame was not rendered")
        self.require("preview-render", mask_frame.is_file() and mask_frame.stat().st_size > 0, "E_PREVIEW",
                     "preview part mask frame was not rendered")
        self.step("preview", [
            sys.executable, str(self.repo / PREVIEW_TOOL),
            "--frame", str(frame),
            "--report", str(report_path),
            "--preset", str(self.repo / PREVIEW_PRESET),
            "--out", str(preview),
            "--name", variant,
            "--correction-scale", f"{self.correction:g}",
            "--px-per-metre", f"{self.preview_scale_applied:g}",
        ])
        self.step("preview-parts", [
            sys.executable, str(self.repo / PARTS_TOOL),
            "--kind", "preview",
            "--mask-frame", str(mask_frame),
            "--report", str(report_path),
            "--image", str(png),
            "--out", str(preview),
            "--name", variant,
            "--mask-dilation", str(MASK_DILATION),
        ])
        self.require("preview", all(path.is_file() and path.stat().st_size > 0 for path in outputs),
                     "E_PREVIEW", "unit-preview pair or part masks were not written")
        self.record_input("preview", animated, signature)

    def mask_palette_problem(self, paths: dict) -> str | None:
        artifacts = {
            "top-down": paths["sheet"] / "unit-mask-palette.json",
            "preview": paths["preview"] / "unit-preview-mask-palette.json",
            "prone": paths["sheet"] / "unit-prone-mask-palette.json",
        }
        palettes: dict[str, dict] = {}
        for view, path in artifacts.items():
            if not path.is_file() or path.stat().st_size == 0:
                return f"{view} mask palette artifact is missing: {path}"
            try:
                palettes[view] = load_mask_palette_artifact(path)
            except (OSError, json.JSONDecodeError, TypeError, ValueError, OverflowError) as error:
                return f"{view} mask palette artifact is unreadable: {error}"
        return mask_palette_mismatch(palettes)

    def step_stage(self, paths: dict) -> None:
        variant = self.args.variant
        stage = paths["stage"]
        unit_json = stage / "data" / f"{variant}.json"
        image = stage / "images" / f"{variant}.png"
        sprites = stage / "sprites" / variant
        required = [unit_json, image, sprites / "unit-sprites.png", sprites / "unit-sprites.json",
                    sprites / "unit-parts.png", sprites / "unit-parts.json",
                    sprites / "unit-mask-palette.json",
                    sprites / "unit-preview.png", sprites / "unit-preview.json",
                    sprites / "unit-preview-parts.png", sprites / "unit-preview-parts.json",
                    sprites / "unit-prone.png", sprites / "unit-prone-parts.png",
                    sprites / "unit-prone-parts.json"]
        palette_problem = self.mask_palette_problem(paths)
        if palette_problem is not None:
            self.discard(paths, "stage", package=True)
            self.require("stage", False, "E_STAGE", palette_problem)
        if not (self.reused("sheet") and self.reused("prone") and self.reused("preview")):
            # The stage copies every upstream product, so any regenerated one makes it and the
            # package built from it stale.
            self.discard(paths, "stage", package=True)
        if all(path.is_file() and path.stat().st_size > 0 for path in required):
            self.steps.append({"name": "stage", "status": "skipped", "durationS": 0})
            return
        # A partial/older stage (for example before the view mask pairs existed) is rebuilt from
        # scratch so no stale entry survives a failed copy.
        self.discard(paths, "stage", package=True)

        import zipfile

        source = self.repo / "data" / "units" / "mechs" / f"{variant}.mmux"
        self.require("stage", source.is_file(), "E_STAGE", f"shipped unit package not found: {source}")
        unit_json.parent.mkdir(parents=True, exist_ok=True)
        with zipfile.ZipFile(source) as archive:
            unit_json.write_bytes(archive.read("unit.json"))
        unit = json.loads(unit_json.read_text(encoding="utf-8"))
        self.require("stage", unit.get("model") == variant, "E_STAGE",
                     f"unit.json model is {unit.get('model')!r}, expected {variant}")

        image.parent.mkdir(parents=True, exist_ok=True)
        sheet = paths["sheet"]
        shutil.copy2(sheet / "unit.png", image)
        sprites.mkdir(parents=True, exist_ok=True)
        for name in TOP_DOWN_PACKAGE_OUTPUTS:
            shutil.copy2(sheet / name, sprites / name)
        # Only the one shared palette ships; the still build-only palettes are staging evidence.
        shutil.copy2(sheet / "unit-mask-palette.json", sprites / "unit-mask-palette.json")
        for name in PREVIEW_PACKAGE_OUTPUTS:
            shutil.copy2(paths["preview"] / name, sprites / name)
        for name in PRONE_PACKAGE_OUTPUTS:
            shutil.copy2(sheet / name, sprites / name)
        self.steps.append({"name": "stage", "status": "ok", "durationS": 0})

    def step_pack(self, paths: dict) -> None:
        stage = paths["stage"]
        package = paths["package"]
        if (self.reused("stage") and package.is_file() and package.stat().st_size > 0
                and self.recorded_package_matches(package)):
            result = self.verify(package)
            if result.get("ok"):
                self.steps.append({"name": "pack", "status": "skipped", "durationS": 0})
                self.steps.append({"name": "verify", "status": "skipped", "durationS": 0})
                return
        package.parent.mkdir(parents=True, exist_ok=True)
        self.step("pack", [
            "dotnet", str(self.repo / PACKAGER),
            "--data-source", str(stage / "data"),
            "--image-source", str(stage / "images"),
            "--sprites-source", str(stage / "sprites"),
            "--output", str(package.parent),
        ])
        self.require("pack", package.is_file() and package.stat().st_size > 0, "E_PACK",
                     f"{package.name} was not written")

        manifest = self.read_manifest(package)
        self.require("pack", manifest.get("version") == "2.0", "E_PACK",
                     f"manifest version is {manifest.get('version')!r}, expected 2.0")
        self.require("pack", manifest.get("unitId") == self.args.variant, "E_PACK",
                     f"manifest unitId is {manifest.get('unitId')!r}")

    def step_verify(self, paths: dict) -> None:
        if any(step["name"] == "verify" and step["status"] == "skipped" for step in self.steps):
            return
        result = self.verify(paths["package"])
        self.steps.append({"name": "verify", "status": "ok" if result.get("ok") else "failed",
                           "durationS": 0})
        if not result.get("ok"):
            message = "; ".join(f"{item['code']}: {item['message']}" for item in result.get("problems", []))
            raise StepFailed("verify", "E_VERIFY_STRUCTURE", message or "verification failed")

    def verify(self, package: Path) -> dict:
        command = [sys.executable, str(self.repo / VERIFY), "--package", str(package), "--json"]
        completed = subprocess.run(command, cwd=self.repo, capture_output=True, text=True, encoding="utf-8",
                                   errors="replace")
        for line in reversed(completed.stdout.splitlines()):
            line = line.strip()
            if line.startswith("{"):
                try:
                    return json.loads(line)
                except json.JSONDecodeError:
                    continue
        return {"ok": False, "problems": [{"code": "E_VERIFY_STRUCTURE",
                                           "message": "verify-package.py produced no JSON"}]}

    @staticmethod
    def read_manifest(package: Path) -> dict:
        import zipfile

        with zipfile.ZipFile(package) as archive:
            return json.loads(archive.read("manifest.json"))

    def invalidate_when_scale_changes(self, paths: dict) -> None:
        """Every downstream artefact is a function of the board scale, so a scale change re-renders.

        The scale is a frozen manifest input in the batch, but an ad-hoc `--scale` rerun must not hand a
        new scale to `status.json` while reusing images rendered at the old one.
        """
        marker = self.work / ".scale"
        current = f"{self.scale:g}"
        previous = marker.read_text(encoding="utf-8").strip() if marker.is_file() else None
        if previous is not None and previous != current:
            for name in ("render", "sheet", "prone", "preview", "stage", "assemble"):
                shutil.rmtree(self.work / name, ignore_errors=True)
            paths["package"].unlink(missing_ok=True)
            self.log(f"scale changed {previous} -> {current}; discarded cached artefacts")
        marker.write_text(current + "\n", encoding="utf-8")

    # -- orchestration ---------------------------------------------------------------------------

    def already_done(self) -> bool:
        paths = self.paths()
        status_path = self.work / "status.json"
        package = paths["package"]
        if not status_path.is_file() or not package.is_file():
            return False
        try:
            status = json.loads(status_path.read_text(encoding="utf-8"))
        except json.JSONDecodeError:
            return False
        if (status.get("status") != "ok" or not self.recorded_package_matches(package)
                or not self.verify(package).get("ok")):
            return False
        for step, view in (("render", "board"), ("prone", PRONE_VIEW), ("preview", "preview")):
            try:
                animated, _, signature = self.view_render_input(paths, self.args.variant, view)
            except (OSError, ValueError):
                return False
            if self.input_changed(step, animated, signature):
                return False
        return True

    def execute(self) -> int:
        paths = self.paths()
        if self.args.force:
            if self.work.exists():
                shutil.rmtree(self.work)
            # The package lives outside the work tree, so --force has to remove it explicitly or the
            # reuse check in step_pack would keep the old package and hash it as the new result.
            paths["package"].unlink(missing_ok=True)
        self.check_environment()

        self.work.mkdir(parents=True, exist_ok=True)
        self.invalidate_when_scale_changes(paths)

        if self.already_done():
            self.log("already done and still verifies; skipping (use --force to redo)")
            return 0

        started = utc_now()
        clock = time.perf_counter()
        failure = None
        try:
            self.step_assemble_static(paths)
            self.step_assemble_animated(paths)
            self.check_assemblies(paths)
            self.step_render(paths)
            self.step_sheet(paths)
            self.step_prone(paths)
            self.step_preview(paths)
            self.step_stage(paths)
            self.step_pack(paths)
            self.step_verify(paths)
        except StepFailed as ex:
            failure = {"step": ex.step, "code": ex.code, "exitCode": ex.exit_code,
                       "message": ex.message,
                       "log": str(self.logs / f"{ex.step}.log")}
        except EnvironmentProblem:
            raise

        duration = round(time.perf_counter() - clock, 1)
        package = paths["package"]
        success = failure is None
        report = {
            "schema": 1,
            "variant": self.args.variant,
            "scale": self.scale,
            "previewScale": self.preview_scale_applied,
            "previewScaleNominal": self.preview_scale,
            "previewCeilingApplied": self.preview_ceiling_applied,
            "correctionScale": self.correction,
            "status": "ok" if success else "failed",
            "startedAt": started,
            "finishedAt": utc_now(),
            "durationS": duration,
            "steps": self.steps,
            "failure": failure,
            "package": {
                "path": str(package),
                "bytes": package.stat().st_size if package.is_file() else 0,
                "sha256": sha256(package) if success and package.is_file() else None,
            },
        }
        (self.work / "status.json").write_text(json.dumps(report, indent=2) + "\n", encoding="utf-8")
        if success:
            self.log(f"verified {package} in {duration}s")
            return 0
        self.log(f"FAILED at {failure['step']} ({failure['code']}): {failure['message']}")
        return 1


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("--variant", required=True, help="variant id, e.g. AS7-D")
    parser.add_argument("--scale", required=True, type=float, help="board sprite px/metre from scales.json")
    parser.add_argument("--repo", default=".", help="repository root (default: current directory)")
    parser.add_argument("--batch-root", default="artifacts/mw5/batch", help="batch work root")
    parser.add_argument("--packages-root", default="artifacts/mw5/packages/v2-root", help="package root")
    parser.add_argument("--blender", default=os.environ.get("BLENDER") or shutil.which("blender"),
                        help="Blender executable (default: $BLENDER, then PATH)")
    parser.add_argument("--pak-path", default=None, help="MW5 paks directory (default: $MW5_PAKS_PATH)")
    parser.add_argument("--blender-threads", type=int, default=0,
                        help="cap Blender threads with -t N (0 = all cores; use 3 with five agents)")
    parser.add_argument("--timeout-scale", type=float, default=1.0, help="multiply every step timeout")
    parser.add_argument("--force", action="store_true", help="delete this variant's work tree and redo it")
    args = parser.parse_args()

    runner = Runner(args)
    try:
        return runner.execute()
    except EnvironmentProblem as ex:
        print(f"environment: {ex}", file=sys.stderr)
        status_dir = Path(args.repo).resolve() / args.batch_root / args.variant
        status_dir.mkdir(parents=True, exist_ok=True)
        (status_dir / "status.json").write_text(json.dumps({
            "schema": 1,
            "variant": args.variant,
            "status": "failed",
            "failure": {"step": "environment", "code": "E_ENVIRONMENT", "exitCode": None,
                        "message": str(ex), "log": None},
            "steps": [],
        }, indent=2) + "\n", encoding="utf-8")
        return 3


if __name__ == "__main__":
    raise SystemExit(main())
