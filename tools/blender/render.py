"""Headless Blender driver: canonical mech model -> top-down board sprite frames.

This is the only supported entry point (docs/architecture/blender-render-driver.md, section 2):

    blender -b --factory-startup -noaudio --python-exit-code 1 \
            -P tools/blender/render.py -- \
            --model  <model.glb> \
            --preset tools/blender/board-topdown.json \
            --scale  <effectiveScale> \
            --out    <output directory> \
            [--clips Walk,Run] [--view prone] [--report render-report.json] \
            [--fit] [--supersample N] [--model-yaw 90]

The driver is a renderer, not a policy engine: it never reads manifests, tonnage, overrides or
coverage thresholds. `--scale` is the only scale input, and it is in pixel space - after it,
1 model unit == 1 pixel. `--part-masks` adds a flat destroyed-part id pass in the same invocation
(same camera, fit cell and frame schedule); see docs/architecture/blender-render-driver.md section 3.5.

Clips: when the model carries glTF animations, `--clips Walk` selects the action named `Walk` and the
preset's `frames`/`fps` decide the shipped sampling; each clip resets the pose first. Models without
animations render statically, exactly as before. Animated MW5 models are exported in source space, so
they need `--model-yaw 90` for board sprites (the assembly report prints `modelYawDegrees`) and
`--model-yaw -90` for canonical preview/prone views.

Views: `--view NAME` renders this run from a named `views` entry; a clip whose `clips.<clip>.view`
names another view is rejected. The driver renders one camera per invocation, so a package with prone
rows merges a standing run and a `--view prone` run. `--preview` uses `preview.view` instead.

Exit codes: 0 ok, 2 bad arguments, 3 missing input, 4 invalid preset / failed verification.
"""

import argparse
import json
import math
import os
import sys

import bpy

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))

import preset as preset_module  # noqa: E402
import scene as scene_module  # noqa: E402

# Blender major version the scene contract was written against. A mismatch is refused rather than
# rendered with a different default scene.
PINNED_BLENDER_MAJOR = 5

EXIT_OK = 0
EXIT_BAD_ARGS = 2
EXIT_MISSING_INPUT = 3
EXIT_INVALID = 4

_DEFAULT_CLIPS = "Walk"

# glTF stores animation times in seconds; Blender's importer lays them out as keyframes at the scene's fps.
# Pinning the import rate keeps the source frame == time * SOURCE_FPS, so a clip sampled at any output rate
# resolves to the same pose on every machine.
SOURCE_FPS = 30


def parse_args(argv):
    """Parse the driver's command line (everything after Blender's `--`)."""
    parser = argparse.ArgumentParser(
        prog="render.py",
        description="Render top-down board sprites from a glTF/GLB model with headless Blender.",
    )
    parser.add_argument("--model", required=True, help="model to render (.glb or .gltf)")
    parser.add_argument("--preset", required=True, help="render preset (JSON)")
    parser.add_argument("--scale", required=True, type=float,
                        help="effective scale in pixel space (1 model unit -> N pixels)")
    parser.add_argument("--out", required=True, help="output directory for the frames")
    parser.add_argument("--clips", default=_DEFAULT_CLIPS,
                        help=f"comma separated clip names from the preset (default: {_DEFAULT_CLIPS})")
    parser.add_argument("--view", default=None,
                        help="render this run from a named view in the preset's `views` block (for example "
                             "`prone`). The run uses that camera for every frame; one view per invocation")
    parser.add_argument("--report", default=None, help="write a JSON render report here")
    parser.add_argument("--samples", default=None, type=int, help="override the preset sample count")
    parser.add_argument("--resolution", default=None, type=int,
                        help="override the cell size with an NxN square (local inspection only)")
    parser.add_argument("--supersample", default=1, type=int,
                        help="render N x the cell size so the pipeline can downscale it to 1x "
                             "(--scale is still given in 1x pixel space)")
    parser.add_argument("--engine", default="cycles", choices=["cycles", "eevee"],
                        help="cycles (CI/reproducible) or eevee (local iteration only)")
    parser.add_argument("--lighting", default=None, choices=["lights", "ambient", "flat"],
                        help="override preset lighting.mode: 'lights' = camera lamp rig, "
                             "'ambient' = uniform world light (no cast shadows), 'flat' = emissive "
                             "material with no lighting at all (silhouette + outline only)")
    parser.add_argument("--device", default="cpu", choices=["cpu", "gpu"],
                        help="cycles device; cpu is the reproducible path")
    parser.add_argument("--frame", default=None, type=int, help="render a single frame per clip")
    parser.add_argument("--fit", action="store_true",
                        help="size the cell to this model's plan-view projection (+2 px margin at 1x) "
                             "instead of the preset's fixed cell - every unit gets its own canvas and is "
                             "meant to be drawn 1:1, centred in the hex")
    parser.add_argument("--no-outline", action="store_true", help="disable the Freestyle outline")
    parser.add_argument("--part-masks", action="store_true",
                        help="also render a flat per-part id mask per frame into frames-parts/ "
                             "(same camera, --fit cell and frame schedule as the beauty frames)")
    parser.add_argument("--part-palette", default=None,
                        help="bone-to-part table for --part-masks (default: part-palette.json next to this script)")
    parser.add_argument("--static-pose", default=None,
                        help="render one extra static frame from this clip's first pose (e.g. Idle) into "
                             "frames-static/001.png (and frames-parts-static/001.png with --part-masks); "
                             "the static frame is the shipped unit.png and is not part of the atlas")
    parser.add_argument("--preview", action="store_true",
                        help="render one non-board UI preview from the preset's preview block into "
                             "frames-preview/001.png; no clips, no atlas, --fit/--resolution are not "
                             "allowed. The idle pose is used automatically when the model is animated")
    parser.add_argument("--save-blend", default=None, help="save the generated scene for inspection")
    parser.add_argument("--model-yaw", default=0.0, type=float,
                        help="yaw for models exported in a different facing. Canonical static models need 0; "
                             "animated MW5 models are exported in source space and need 90 for board "
                             "sprites (modelYawDegrees in the assembly report) or -90 for canonical "
                             "preview/prone views.")
    parser.add_argument("--model-pitch", default=0.0, type=float,
                        help="static pose pitch about the model's side axis, applied after --model-yaw "
                             "before grounding. 85 is the accepted prone pose (face down); pair it with "
                             "--view prone. This is a pose, not an authored clip.")
    return parser.parse_args(argv)


def resolve_action(name, actions):
    """Find the action for a preset clip, tolerating Blender's `.001` suffix for duplicate names."""
    if name in actions:
        return actions[name]
    for action_name, value in actions.items():
        if action_name.lower() == name.lower():
            return value
    for action_name, value in sorted(actions.items()):
        if action_name.lower().startswith(name.lower() + "."):
            return value
    return None


def clip_schedule(preset, clips, actions, single_frame=None):
    """One entry per clip: output frame index -> source frame the pose is sampled from.

    Static models (no armature/actions) keep the historical behaviour: output frame N is scene frame N.
    Animated models spread the requested output frame count over the action's key range, so the preset's
    `frames`/`fps` decide the shipped rate and the source's native rate never leaks into the output.

    Loop clips sample the **full period excluding the endpoint**: stage 1 drops the duplicate closing key, so
    the action range is one source frame short of the period (0..59 for a 2 s / 60-frame walk). Sampling
    0..59 inclusively would leave a 1/30 s wrap interval and a visible hitch. Non-loop clips keep the
    inclusive endpoint so the final pose is rendered.
    """
    schedule = {}
    for clip in clips:
        spec = preset["clips"][clip]
        loop = bool(spec.get("loop", True))
        declared_frames = max(1, int(spec["frames"]))
        frames = 1 if single_frame is not None else declared_frames
        source = resolve_action(clip, actions) if actions else None

        entries = []
        for offset in range(frames):
            if single_frame is not None:
                index = min(max(1, single_frame), declared_frames)
                total = declared_frames
            else:
                index = offset + 1
                total = frames

            if total == 1:
                fraction = 0.0
            elif loop:
                fraction = (index - 1) / total
            else:
                fraction = (index - 1) / (total - 1)

            if source is None:
                entries.append((index, float(index)))
            else:
                action = source[1]
                start, end = action.frame_range
                # +1 source frame puts the loop's wrap interval back after stage 1 removed the closing key.
                span = (end - start) + (1.0 if loop else 0.0)
                entries.append((index, start + fraction * span))

        schedule[clip] = entries
    return schedule


def preview_pose(args, actions):
    """Resolve the single pose a preview uses: the requested clip, Idle, else the rest pose."""
    if not actions:
        return None

    if args.static_pose:
        # An explicit pose is authoritative: when the model has no such clip the preview keeps its
        # rest pose instead of substituting an unrelated animation clip.
        return resolve_action(args.static_pose, actions)

    for name in ["Idle", *sorted(actions)]:
        source = resolve_action(name, actions)
        if source is not None:
            return source
    return None


def alpha_bounds(path):
    """Alpha bounding box of a rendered frame, in image pixels (top-left origin) plus margins.

    Blender stores pixels bottom-up, so the image rows are flipped here. Returns `None` for an empty
    frame, which is a render failure rather than a small preview.
    """
    import numpy

    image = bpy.data.images.load(path)
    try:
        width, height = image.size
        pixels = numpy.array(image.pixels[:], dtype=numpy.float32).reshape(height, width, 4)
    finally:
        bpy.data.images.remove(image)

    alpha = pixels[:, :, 3] > 0.03
    rows = numpy.where(alpha.any(axis=1))[0]
    columns = numpy.where(alpha.any(axis=0))[0]
    if len(rows) == 0 or len(columns) == 0:
        return None

    bottom, top = int(rows[0]), int(rows[-1])
    left, right = int(columns[0]), int(columns[-1])
    return {
        "unitRect": {
            "x": left,
            "y": height - 1 - top,
            "width": right - left + 1,
            "height": top - bottom + 1,
        },
        "margins": {
            "left": left,
            "right": width - 1 - right,
            "top": height - 1 - top,
            "bottom": bottom,
        },
        "canvas": {"width": width, "height": height},
    }


def render_preview(args, preset, imported, actions, supersample, render_scale):
    """Render one non-board UI preview (front view, fixed canvas, luminance-only)."""
    preview_spec = preset["preview"]
    view = preset["views"][preview_spec["view"]]

    canvas_width = int(preset["output"]["cellWidth"])
    canvas_height = int(preset["output"]["cellHeight"])
    margin = int(preview_spec["marginPx"]) * supersample

    source = preview_pose(args, actions)
    scene_module.reset_pose(imported)
    if source is not None:
        scene_module.use_action(*source)
        scene_module.set_frame(source[1].frame_range[0])
        print(f"preview pose: {source[1].name} frame {source[1].frame_range[0]:.2f}",
              file=sys.stderr)
    elif actions:
        print("warning: no usable preview pose; rendering the rest pose", file=sys.stderr)

    scene_module.override_materials(imported, "lights")

    bpy.context.view_layer.update()
    minimum, maximum = scene_module.world_bounds(imported, bpy.context.evaluated_depsgraph_get())
    model_height_px = maximum.z - minimum.z
    scene_module.setup_preview_lighting(preset, model_height_px)

    camera = scene_module.add_preview_camera(preset, view)
    projected = scene_module.frame_preview_camera(imported, camera, canvas_height, margin)

    scene = bpy.context.scene
    part_mask_report = None
    part_mask_frame = None
    beauty_pixel_filter = None
    if args.part_masks:
        palette_path = args.part_palette or os.path.join(
            os.path.dirname(os.path.abspath(__file__)), "part-palette.json")
        try:
            palette = scene_module.load_part_palette(palette_path)
        except (OSError, ValueError) as error:
            print(f"invalid part palette: {error}", file=sys.stderr)
            return EXIT_INVALID

        stats, unmapped = scene_module.setup_part_materials(imported, palette)
        id_for_name = {name: part["id"] for name, part in palette["parts"].items()}
        missing_parts = [name for name in palette["required"]
                         if not stats.get(id_for_name[name], 0)]
        if missing_parts:
            print("warning: part classification produced no faces for "
                  + ", ".join(missing_parts) + "; skipping the mask pass", file=sys.stderr)
            part_mask_report = {
                "palette": id_for_name,
                "required": palette["required"],
                "skipped": "no faces for " + ", ".join(missing_parts),
                "unmappedBones": unmapped,
            }
        else:
            beauty_pixel_filter = scene_module.setup_mask_render(preset)
            mask_dir = os.path.join(os.path.abspath(args.out), "frames-parts-preview")
            os.makedirs(mask_dir, exist_ok=True)
            part_mask_frame = os.path.join(mask_dir, "001.png")
            if os.path.exists(part_mask_frame):
                os.remove(part_mask_frame)
            scene.render.filepath = part_mask_frame
            bpy.ops.render.render(write_still=True)
            if not os.path.isfile(part_mask_frame) or os.path.getsize(part_mask_frame) == 0:
                print(f"missing preview part mask frame: {part_mask_frame}", file=sys.stderr)
                return EXIT_INVALID
            print(f"rendered preview mask {part_mask_frame}", file=sys.stderr)
            part_mask_report = {
                "palette": id_for_name,
                "required": palette["required"],
                "faceCounts": {name: stats.get(id_for_name[name], 0) for name in id_for_name},
                "unmappedBones": unmapped,
                "staticFrame": os.path.abspath(part_mask_frame),
                "frames": [],
            }

    # Restore the beauty materials after the flat ID pass so the preview isn't rendered as ids.
    scene_module.override_materials(imported, "lights")
    scene_module.setup_freestyle(preset)
    scene_module.setup_render(preset, engine=args.engine, samples=args.samples, device=args.device,
                              pixel_filter=beauty_pixel_filter)

    if args.save_blend:
        os.makedirs(os.path.dirname(os.path.abspath(args.save_blend)), exist_ok=True)
        bpy.ops.wm.save_as_mainfile(filepath=os.path.abspath(args.save_blend))

    frame_dir = os.path.join(os.path.abspath(args.out), "frames-preview")
    os.makedirs(frame_dir, exist_ok=True)
    frame_path = os.path.join(frame_dir, "001.png")
    if os.path.exists(frame_path):
        os.remove(frame_path)

    scene.render.filepath = frame_path
    bpy.ops.render.render(write_still=True)
    print(f"rendered preview {frame_path}", file=sys.stderr)

    if not os.path.isfile(frame_path) or os.path.getsize(frame_path) == 0:
        print(f"missing preview frame: {frame_path}", file=sys.stderr)
        return EXIT_INVALID

    measured = alpha_bounds(frame_path)
    if measured is None:
        print(f"preview frame is empty (no silhouette): {frame_path}", file=sys.stderr)
        return EXIT_INVALID

    margins = {name: round(value / supersample, 2) for name, value in measured["margins"].items()}
    touching = [name for name, value in measured["margins"].items() if value < supersample]
    if touching:
        print(f"preview silhouette touches the canvas edge ({', '.join(touching)}): "
              f"margins at 1x {margins}; reduce --scale or increase the canvas",
              file=sys.stderr)
        return EXIT_INVALID

    rect = {name: int(round(value / supersample)) for name, value in measured["unitRect"].items()}
    report = {
        "appliedScale": args.scale,
        "supersample": supersample,
        "renderScale": render_scale,
        "preset": preset["name"],
        "model": os.path.abspath(args.model),
        "blender": bpy.app.version_string,
        "engine": scene.render.engine,
        "device": scene.cycles.device if scene.render.engine == "CYCLES" else "n/a",
        "samples": scene.cycles.samples if scene.render.engine == "CYCLES" else "n/a",
        "lighting": "preview",
        "cellWidth": scene.render.resolution_x,
        "cellHeight": scene.render.resolution_y,
        "outline": bool(scene.render.use_freestyle),
        "clips": [],
        "animations": [],
        "staticFrame": None,
        "frames": [frame_path],
        "metrics": {"heightPx": round(model_height_px / supersample, 2)},
        "partMasks": part_mask_report,
        "preview": {
            "view": preview_spec["view"],
            "pitchDegrees": view["pitchDegrees"],
            "yawDegrees": view["yawDegrees"],
            "pxPerMetre": args.scale,
            "canvas": {
                "width": canvas_width // supersample,
                "height": canvas_height // supersample,
            },
            "marginPx": preview_spec["marginPx"],
            "projectedWidthPx": round(projected["projectedWidthPx"] / supersample, 2),
            "projectedHeightPx": round(projected["projectedHeightPx"] / supersample, 2),
            "unitRect": {
                "x": rect["x"],
                "y": rect["y"],
                "width": rect["width"],
                "height": rect["height"],
            },
            "pivot": {"x": canvas_width / supersample / 2.0,
                      "y": rect["y"] + rect["height"]},
            "margins": margins,
            "volumeCorrection": None,
            "appliedFloor": None,
            "frame": frame_path,
        },
    }

    if args.report:
        os.makedirs(os.path.dirname(os.path.abspath(args.report)), exist_ok=True)
        with open(args.report, "w", encoding="utf-8") as handle:
            json.dump(report, handle, indent=2)
            handle.write("\n")

    print(json.dumps(report))
    return EXIT_OK


def main(argv):
    """Build the scene from arguments + preset, render, verify the frames and print the report."""
    args = parse_args(argv)

    if bpy.app.version[0] != PINNED_BLENDER_MAJOR:
        raise SystemExit(
            f"blender {bpy.app.version_string}: this driver targets Blender "
            f"{PINNED_BLENDER_MAJOR}.x; refusing to render with a different major version"
        )

    if not os.path.isfile(args.model):
        print(f"model not found: {args.model}", file=sys.stderr)
        return EXIT_MISSING_INPUT

    try:
        # The override is applied inside `load` so mode-dependent validation (a `lights` render needs
        # a non-empty rig) sees the mode the run will actually use.
        preset = preset_module.load(args.preset, lighting=args.lighting)
    except preset_module.PresetError as error:
        print(f"invalid preset: {error}", file=sys.stderr)
        return EXIT_INVALID

    clips = [name.strip() for name in args.clips.split(",") if name.strip()]
    # A preview renders a single pose and never ships an atlas, so clip selection does not apply.
    unknown = [name for name in clips if not args.preview and name not in preset["clips"]]
    if unknown:
        print(f"preset has no clip(s) {', '.join(unknown)}; known: {', '.join(preset['clips'])}",
              file=sys.stderr)
        return EXIT_INVALID

    if args.view is not None:
        views = preset.get("views") or {}
        if args.view not in views:
            print(f"preset has no view '{args.view}'; known: {', '.join(views) or 'none'}",
                  file=sys.stderr)
            return EXIT_INVALID
        # The camera is one of the named views for this run; the driver renders one camera per invocation.
        preset["camera"]["pitchDegrees"] = views[args.view]["pitchDegrees"]
        preset["camera"]["yawDegrees"] = views[args.view]["yawDegrees"]

    if args.resolution and args.fit:
        print("--resolution and --fit are mutually exclusive", file=sys.stderr)
        return EXIT_BAD_ARGS

    if args.preview and (args.fit or args.resolution):
        print("--preview uses the preset's fixed canvas; --fit and --resolution are not allowed",
              file=sys.stderr)
        return EXIT_BAD_ARGS

    if args.preview and "preview" not in preset:
        print(f"preset '{preset['name']}' has no preview block", file=sys.stderr)
        return EXIT_INVALID

    if args.preview and args.view is not None:
        print("--preview takes its camera from preview.view; --view is not allowed", file=sys.stderr)
        return EXIT_BAD_ARGS

    if args.resolution:
        preset["output"]["cellWidth"] = args.resolution
        preset["output"]["cellHeight"] = args.resolution

    if args.scale <= 0:
        print(f"--scale must be positive, got {args.scale}", file=sys.stderr)
        return EXIT_BAD_ARGS

    supersample = max(1, args.supersample)
    render_scale = args.scale * supersample
    preset["output"]["cellWidth"] *= supersample
    preset["output"]["cellHeight"] *= supersample
    # The rig is expressed in pixels, so the whole lighting setup scales with the cell (inverse-square
    # for power) - otherwise a supersampled render would be lit by a rig that sits inside the model.
    for light in preset["lights"]:
        light["position"] = [value * supersample for value in light["position"]]
        light["size"] *= supersample
        light["intensity"] *= supersample * supersample
    # Freestyle thickness is in pixels, so it has to scale with the render or the outline disappears
    # when the pipeline downsamples back to 1x.
    preset["styling"]["outline"]["width"] *= supersample

    # Freestyle is configured by whichever render path runs next, so apply the CLI override before the
    # preview dispatch instead of only in the sprite path.
    if args.no_outline:
        preset["styling"]["outline"]["enabled"] = False

    scene_module.reset()
    # Pin the import rate before the glTF importer creates actions: it lays keyframes out at scene fps, so
    # source frame == seconds * SOURCE_FPS for every clip.
    bpy.context.scene.render.fps = SOURCE_FPS
    bpy.context.scene.render.fps_base = 1.0
    imported = scene_module.import_model(args.model)
    actions = scene_module.actions_by_name(imported)
    # Measure from the bind pose, not from whatever frame the importer left the action on.
    scene_module.reset_pose(imported)
    _, metrics = scene_module.normalise(imported, render_scale, args.model_yaw, args.model_pitch)

    if args.preview:
        return render_preview(args, preset, imported, actions, supersample, render_scale)

    if actions:
        missing = [name for name in clips if resolve_action(name, actions) is None]
        if missing:
            print(
                f"model has no animation for {', '.join(missing)}; it contains: {', '.join(sorted(actions))}",
                file=sys.stderr)
            return EXIT_INVALID

    schedule = clip_schedule(preset, clips, actions, args.frame)

    # One static pose for unit.png: the first frame of a clip (normally Idle) is a still, not a shipped
    # animation. The atlas rows stay Walk/Run only.
    static_source = resolve_action(args.static_pose, actions) if (args.static_pose and actions) else None
    if args.static_pose and actions and static_source is None:
        print(f"warning: static pose clip '{args.static_pose}' not found; rendering the rest pose",
              file=sys.stderr)
    static_source_frame = static_source[1].frame_range[0] if static_source is not None else None

    # A pitched view has to be placed from the target (a rotate-in-place camera misses the model by
    # distance x tan(pitch)); the preview camera helper already does that. The fit below measures along
    # this camera's right/up axes when it is not the top-down board camera.
    view_spec = preset["views"][args.view] if args.view is not None else None
    use_view_camera = view_spec is not None and not (
        view_spec["pitchDegrees"] == 90 and view_spec["yawDegrees"] % 360 == 0)
    camera = (scene_module.add_preview_camera(preset, view_spec)
              if use_view_camera else scene_module.add_camera(preset))

    if args.fit:
        # Per-unit canvas: the projection plus a small margin so the 1 px outline is not clipped. At
        # 1x this is exactly the mech's own size, so the pipeline can draw it 1:1 and centred. The cell
        # is rounded up to a multiple of the supersample factor so the downsampled 1x size is integral.
        margin = 2 * supersample

        def _fit(value):
            return int(math.ceil((value + 2 * margin) / supersample)) * supersample

        # Measured over every frame this run renders, not just the pose `normalise` saw, so a limb
        # that swings past the rest footprint cannot be clipped by its own canvas. Each clip is measured
        # with its own action active. The top-down camera keeps looking at the world origin (the sprite
        # is drawn centred in the hex), so that canvas covers the largest extent on *either* side of the
        # origin; a view camera is re-centred on the projected bbox after the fit instead.
        minimum = maximum = projected = None

        def _include_projected(low_u, high_u, low_v, high_v):
            nonlocal projected
            if projected is None:
                projected = [low_u, high_u, low_v, high_v]
                return
            projected[0] = min(projected[0], low_u)
            projected[1] = max(projected[1], high_u)
            projected[2] = min(projected[2], low_v)
            projected[3] = max(projected[3], high_v)

        def _include(low, high):
            nonlocal minimum, maximum
            if minimum is None:
                minimum, maximum = low, high
                return
            for axis in range(3):
                minimum[axis] = min(minimum[axis], low[axis])
                maximum[axis] = max(maximum[axis], high[axis])

        for clip in clips:
            source = resolve_action(clip, actions) if actions else None
            scene_module.reset_pose(imported)
            if source is not None:
                scene_module.use_action(*source)
            frames = [frame for _, frame in schedule[clip]]
            if use_view_camera:
                for frame in frames:
                    scene_module.set_frame(frame)
                    _include_projected(*scene_module.projected_extents(imported, camera))
            else:
                _include(*scene_module.animated_bounds(imported, frames))

        if args.static_pose:
            # The static unit.png shares the atlas cell, so its pose must fit it too.
            scene_module.reset_pose(imported)
            if static_source is not None:
                scene_module.use_action(*static_source)
                if use_view_camera:
                    scene_module.set_frame(static_source_frame)
                    _include_projected(*scene_module.projected_extents(imported, camera))
                else:
                    _include(*scene_module.animated_bounds(imported, [static_source_frame]))
            elif use_view_camera:
                _include_projected(*scene_module.projected_extents(imported, camera))
            else:
                _include(*scene_module.world_bounds(imported))

        scene_module.reset_pose(imported)
        if use_view_camera:
            # A pitched view sees the body volume, not just the ground footprint: keeping the
            # footprint origin at the canvas centre pushes the silhouette forward in the hex.
            # Size to the projected bbox and centre the camera on it instead.
            preset["output"]["cellWidth"] = _fit(projected[1] - projected[0])
            preset["output"]["cellHeight"] = _fit(projected[3] - projected[2])
        else:
            preset["output"]["cellWidth"] = _fit(2 * max(-minimum.x, maximum.x))
            preset["output"]["cellHeight"] = _fit(2 * max(-minimum.y, maximum.y))

    # `add_camera`/`add_preview_camera` placed the camera and sized `ortho_scale` from the preset cell; a
    # fitted cell replaces both. Distance is clipping-only for an orthographic camera, but `clip_start` is
    # 1 px and the lamps are parented to the camera, so the placement has to follow the fitted size too.
    cell_width = float(preset["output"]["cellWidth"])
    cell_height = float(preset["output"]["cellHeight"])
    camera.data.ortho_scale = float(max(cell_width, cell_height))
    if use_view_camera:
        direction = scene_module.preview_orientation(
            view_spec["pitchDegrees"], view_spec["yawDegrees"])
        camera.location = direction * (3.0 * camera.data.ortho_scale)
        camera.data.clip_end = max(10000.0, camera.data.ortho_scale * 40.0)
        if args.fit:
            scene_module.centre_camera_on_projected(camera, *projected)
    else:
        # Board placement restored exactly as `add_camera` left it before the fit.
        camera.location = (0.0, 0.0, 3.0 * cell_width)
    scene_module.reset_pose(imported)

    out_dir = os.path.abspath(args.out)
    os.makedirs(out_dir, exist_ok=True)
    scene = bpy.context.scene
    part_mask_report = None
    part_mask_static_frame = None
    beauty_pixel_filter = None

    if args.part_masks:
        palette_path = args.part_palette or os.path.join(
            os.path.dirname(os.path.abspath(__file__)), "part-palette.json")
        try:
            palette = scene_module.load_part_palette(palette_path)
        except (OSError, ValueError) as error:
            print(f"invalid part palette: {error}", file=sys.stderr)
            return EXIT_INVALID

        stats, unmapped = scene_module.setup_part_materials(imported, palette)
        id_for_name = {name: part["id"] for name, part in palette["parts"].items()}
        missing_parts = [name for name in palette["required"]
                         if not stats.get(id_for_name[name], 0)]
        if missing_parts:
            # An unmapped skeleton would erase the wrong pixels; ship no masks and say why.
            print("warning: part classification produced no faces for "
                  + ", ".join(missing_parts) + "; skipping the mask pass", file=sys.stderr)
            part_mask_report = {
                "palette": id_for_name,
                "required": palette["required"],
                "skipped": "no faces for " + ", ".join(missing_parts),
                "unmappedBones": unmapped,
            }
        else:
            beauty_pixel_filter = scene_module.setup_mask_render(preset)
            if args.static_pose:
                static_dir = os.path.join(out_dir, "frames-parts-static")
                os.makedirs(static_dir, exist_ok=True)
                static_path = os.path.join(static_dir, "001.png")
                if os.path.exists(static_path):
                    os.remove(static_path)
                scene_module.reset_pose(imported)
                if static_source is not None:
                    scene_module.use_action(*static_source)
                    scene_module.set_frame(static_source_frame)
                scene.render.filepath = static_path
                bpy.ops.render.render(write_still=True)
                part_mask_static_frame = static_path
                print(f"rendered static mask {static_path}", file=sys.stderr)

            mask_expected = []
            for clip in clips:
                source = resolve_action(clip, actions) if actions else None
                clip_dir = os.path.join(out_dir, "frames-parts", clip)
                os.makedirs(clip_dir, exist_ok=True)

                scene_module.reset_pose(imported)
                if source is not None:
                    scene_module.use_action(*source)

                for index, frame in schedule[clip]:
                    path = os.path.join(clip_dir, f"{index:03d}.png")
                    if os.path.exists(path):
                        os.remove(path)
                    scene_module.set_frame(frame)
                    scene.render.filepath = path
                    bpy.ops.render.render(write_still=True)
                    mask_expected.append(path)
                    print(f"rendered mask {path} (source frame {frame:.2f})", file=sys.stderr)

            missing_masks = [path for path in mask_expected
                             if not os.path.isfile(path) or os.path.getsize(path) == 0]
            if missing_masks:
                print("missing part mask frames:\n  " + "\n  ".join(missing_masks), file=sys.stderr)
                return EXIT_INVALID

            # The static mask is written outside mask_expected; verify it separately so a missing or empty
            # file cannot let the driver report success before sheet.py rejects it.
            if part_mask_static_frame is not None and (
                    not os.path.isfile(part_mask_static_frame)
                    or os.path.getsize(part_mask_static_frame) == 0):
                print(f"missing part mask static frame: {part_mask_static_frame}", file=sys.stderr)
                return EXIT_INVALID

            part_mask_report = {
                "palette": id_for_name,
                "required": palette["required"],
                "faceCounts": {name: stats.get(id_for_name[name], 0) for name in id_for_name},
                "unmappedBones": unmapped,
                "staticFrame": os.path.abspath(part_mask_static_frame) if part_mask_static_frame else None,
                "frames": [os.path.abspath(path) for path in mask_expected],
            }

    scene_module.reset_pose(imported)
    scene_module.override_materials(imported, preset["lighting"]["mode"])
    scene_module.setup_lighting(preset, camera)

    scene_module.setup_freestyle(preset)
    scene_module.setup_render(preset, engine=args.engine, samples=args.samples, device=args.device,
                              pixel_filter=beauty_pixel_filter)

    if args.save_blend:
        os.makedirs(os.path.dirname(os.path.abspath(args.save_blend)), exist_ok=True)
        bpy.ops.wm.save_as_mainfile(filepath=os.path.abspath(args.save_blend))

    scene = bpy.context.scene
    static_frame_path = None
    if args.static_pose:
        static_dir = os.path.join(out_dir, "frames-static")
        os.makedirs(static_dir, exist_ok=True)
        static_frame_path = os.path.join(static_dir, "001.png")
        if os.path.exists(static_frame_path):
            os.remove(static_frame_path)
        scene_module.reset_pose(imported)
        if static_source is not None:
            scene_module.use_action(*static_source)
            scene_module.set_frame(static_source_frame)
        scene.render.filepath = static_frame_path
        bpy.ops.render.render(write_still=True)
        print(f"rendered static {static_frame_path}", file=sys.stderr)

    expected = []
    clip_report = []
    for clip in clips:
        spec = preset["clips"][clip]
        source = resolve_action(clip, actions) if actions else None
        clip_dir = os.path.join(out_dir, "frames", clip)
        os.makedirs(clip_dir, exist_ok=True)

        scene_module.reset_pose(imported)
        if source is not None:
            scene_module.use_action(*source)

        for index, frame in schedule[clip]:
            path = os.path.join(clip_dir, f"{index:03d}.png")
            # Remove the previous frame first: verification must only be able to pass on output this
            # run produced, never on a stale file from an earlier render.
            if os.path.exists(path):
                os.remove(path)
            scene_module.set_frame(frame)
            scene.render.filepath = path
            bpy.ops.render.render(write_still=True)
            expected.append(path)
            print(f"rendered {path} (source frame {frame:.2f})", file=sys.stderr)

        clip_report.append({
            "clip": clip,
            "frames": len(schedule[clip]),
            "fps": spec["fps"],
            "loop": spec.get("loop", True),
            "hold": spec.get("hold"),
            "action": source[1].name if source is not None else None,
            "sourceRange": [round(value, 4) for value in source[1].frame_range] if source is not None else None,
            "sourceFrames": [round(value, 4) for _, value in schedule[clip]],
        })

    scene_module.reset_pose(imported)

    # Blender can exit 0 with partial output, so verify every expected frame on disk.
    missing = [path for path in expected if not os.path.isfile(path) or os.path.getsize(path) == 0]
    if static_frame_path is not None and (
            not os.path.isfile(static_frame_path) or os.path.getsize(static_frame_path) == 0):
        missing.append(static_frame_path)
    if missing:
        print("missing output frames:\n  " + "\n  ".join(missing), file=sys.stderr)
        return EXIT_INVALID

    report = {
        "appliedScale": args.scale,
        "supersample": supersample,
        "renderScale": render_scale,
        "preset": preset["name"],
        "model": os.path.abspath(args.model),
        "blender": bpy.app.version_string,
        "engine": scene.render.engine,
        "device": scene.cycles.device if scene.render.engine == "CYCLES" else "n/a",
        "samples": scene.cycles.samples if scene.render.engine == "CYCLES" else "n/a",
        "lighting": preset["lighting"]["mode"],
        "view": args.view,
        "modelPitchDegrees": args.model_pitch,
        "camera": {
            "pitchDegrees": preset["camera"]["pitchDegrees"],
            "yawDegrees": preset["camera"]["yawDegrees"],
        },
        "cellWidth": scene.render.resolution_x,
        "cellHeight": scene.render.resolution_y,
        "outline": bool(scene.render.use_freestyle),
        "clips": [entry["clip"] for entry in clip_report],
        "animations": clip_report,
        "staticFrame": os.path.abspath(static_frame_path) if static_frame_path else None,
        "frames": [os.path.abspath(path) for path in expected],
        "metrics": metrics,
        "partMasks": part_mask_report,
    }

    if args.report:
        os.makedirs(os.path.dirname(os.path.abspath(args.report)), exist_ok=True)
        with open(args.report, "w", encoding="utf-8") as handle:
            json.dump(report, handle, indent=2)
            handle.write("\n")

    print(json.dumps(report))
    return EXIT_OK


if __name__ == "__main__":
    if "--" in sys.argv:
        script_args = sys.argv[sys.argv.index("--") + 1:]
    else:
        script_args = []
    try:
        sys.exit(main(script_args))
    except preset_module.PresetError as error:
        print(f"invalid preset: {error}", file=sys.stderr)
        sys.exit(EXIT_INVALID)
    except SystemExit:
        raise
    except Exception as error:  # Blender's own --python-exit-code already fails the run
        print(f"render failed: {error}", file=sys.stderr)
        raise
