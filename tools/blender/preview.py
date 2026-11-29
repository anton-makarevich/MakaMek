"""Assemble the driver's preview frame into the shipped `unit-preview.png` + `unit-preview.json`.

This is stage-2 post-processing for a non-board UI preview, deliberately separate from the Blender
driver: Blender writes raw frames and nothing else. The script

    python tools/blender/preview.py \
        --frame artifacts/mw5/preview/AS7-D/frames-preview/001.png \
        --report artifacts/mw5/preview/AS7-D/render-report.json \
        --preset tools/blender/unit-preview.json \
        --out artifacts/mw5/preview/AS7-D \
        --name AS7-D \
        --correction-scale 1.0

box-downsamples the supersampled frame to the preset canvas, converts it to luminance
(`L = 0.2126R + 0.7152G + 0.0722B`, R = G = B), measures the alpha bounding box and writes
`unit-preview.json` (canvas, unitRect, pivot, view, scale). A silhouette touching the canvas edge
fails the run: the preview must never be a silent crop.

Requires Pillow (`pip install pillow`); exit codes match the Blender driver.
"""

import argparse
import json
import os
import sys

from PIL import Image, ImageChops

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))

import preset as preset_module  # noqa: E402

EXIT_OK = 0
EXIT_BAD_ARGS = 2
EXIT_MISSING_INPUT = 3
EXIT_INVALID = 4

# Alpha at or below this (of 255) is AA/rounding noise, not part of the silhouette.
ALPHA_THRESHOLD = 8

# The luminance contract tolerates one 8-bit level of rounding; any larger R/G/B spread means a hue
# survived the render (see docs/architecture/blender-render-driver.md, "luminance-only").
MAX_CHANNEL_DELTA = 1
# Edge pixels anti-alias against the transparent background and the denoiser adds a level or two, so the
# contract is "the silhouette is overwhelmingly neutral", not "every pixel is bit-exact". Measured on the
# verified AS7-D / LCT-1E renders: worst spread 4/255 on 0.13-0.40 % of the silhouette pixels.
MAX_OUTLIER_FRACTION = 0.01


def parse_args(argv):
    parser = argparse.ArgumentParser(prog="preview.py",
                                     description="Build unit-preview.png/json from a driver preview frame.")
    parser.add_argument("--frame", required=True,
                        help="the driver's preview frame (frames-preview/001.png)")
    parser.add_argument("--preset", required=True, help="render preset (canvas, view, preview block)")
    parser.add_argument("--out", required=True, help="output directory (unit-preview.png/json)")
    parser.add_argument("--report", default=None,
                        help="driver render report; supplies the supersample factor and is updated "
                             "with the measured preview metadata")
    parser.add_argument("--name", default=None, help="label for the output log (default: --out folder)")
    parser.add_argument("--downsample", default="auto",
                        help="downsample factor: 'auto' uses the report's supersample, '1' keeps the "
                             "rendered size")
    parser.add_argument("--correction-scale", default=None, type=float,
                        help="volume correction applied to this chassis at export (1.0 = reference). "
                             "Recorded in unit-preview.json and, when given, in the report")
    parser.add_argument("--px-per-metre", default=None, type=float,
                        help="effective scale used for the render; defaults to the report's preview "
                             "pxPerMetre")
    parser.add_argument("--applied-floor", action="store_true",
                        help="record that the readability floor raised this chassis's scale")
    return parser.parse_args(argv)


def load_json(path):
    with open(path, "r", encoding="utf-8") as handle:
        return json.load(handle)


def to_luminance(image):
    """R = G = B = 0.2126R + 0.7152G + 0.0722B; alpha stays the silhouette."""
    rgba = image.convert("RGBA")
    alpha = rgba.getchannel("A")
    # The matrix form only accepts RGB (PIL has no RGBA matrix converter).
    luma = rgba.convert("RGB").convert("L", (0.2126, 0.7152, 0.0722, 0))
    return Image.merge("RGBA", (luma, luma, luma, alpha))


def channel_spread(image):
    """Worst R/G/B spread and the fraction of off-neutral silhouette pixels, in 8-bit levels."""
    rgba = image.convert("RGBA")
    red, green, blue, alpha = rgba.split()
    spread = ImageChops.difference(red, green)
    spread = ImageChops.lighter(spread, ImageChops.difference(red, blue))
    spread = ImageChops.lighter(spread, ImageChops.difference(green, blue))
    spread_data = spread.tobytes()
    alpha_data = alpha.tobytes()
    opaque = 0
    outliers = 0
    worst = 0
    for index, value in enumerate(spread_data):
        if alpha_data[index] == 0:
            continue
        opaque += 1
        if value > worst:
            worst = value
        if value > MAX_CHANNEL_DELTA:
            outliers += 1
    return worst, (outliers / opaque if opaque else 1.0)


def measure_unit_rect(image):
    """Alpha bounding box (x, y, width, height) after downsampling, top-left origin."""
    alpha = image.getchannel("A").point(lambda value: 255 if value > ALPHA_THRESHOLD else 0)
    box = alpha.getbbox()
    if box is None:
        return None
    left, top, right, bottom = box
    return {"x": left, "y": top, "width": right - left, "height": bottom - top}


def resolve_downsample(value, report):
    if value == "auto":
        return max(1, int((report or {}).get("supersample", 1) or 1))
    try:
        return max(1, int(value))
    except ValueError:
        raise ValueError(f"--downsample must be a positive integer or 'auto', got '{value}'")


def main(argv):
    args = parse_args(argv)

    if not os.path.isfile(args.frame):
        print(f"preview frame not found: {args.frame}", file=sys.stderr)
        return EXIT_MISSING_INPUT
    if not os.path.isfile(args.preset):
        print(f"preset not found: {args.preset}", file=sys.stderr)
        return EXIT_MISSING_INPUT

    try:
        preset = preset_module.load(args.preset)
    except preset_module.PresetError as error:
        print(f"invalid preset: {error}", file=sys.stderr)
        return EXIT_INVALID

    if "preview" not in preset:
        print(f"preset '{preset['name']}' has no preview block", file=sys.stderr)
        return EXIT_INVALID

    report = None
    if args.report:
        if not os.path.isfile(args.report):
            print(f"render report not found: {args.report}", file=sys.stderr)
            return EXIT_MISSING_INPUT
        try:
            report = load_json(args.report)
        except json.JSONDecodeError as error:
            print(f"invalid render report: {error}", file=sys.stderr)
            return EXIT_INVALID

    try:
        downsample = resolve_downsample(args.downsample, report)
    except ValueError as error:
        print(error, file=sys.stderr)
        return EXIT_BAD_ARGS

    preview_spec = preset["preview"]
    view = preset["views"][preview_spec["view"]]
    canvas_width = int(preset["output"]["cellWidth"])
    canvas_height = int(preset["output"]["cellHeight"])

    try:
        frame = Image.open(args.frame).convert("RGBA")
    except OSError as error:
        print(f"cannot read preview frame: {error}", file=sys.stderr)
        return EXIT_INVALID

    delta, off_neutral = channel_spread(frame)
    if off_neutral > MAX_OUTLIER_FRACTION:
        print(f"preview frame is not neutral ({off_neutral:.2%} of silhouette pixels exceed an R/G/B "
              f"spread of {MAX_CHANNEL_DELTA}/255, worst {delta}/255); "
              f"the material override or the view transform was not applied",
              file=sys.stderr)
        return EXIT_INVALID

    if downsample > 1:
        # Box-downsample, matching the sprite pipeline's 4x -> 1x contract.
        frame = frame.resize((frame.width // downsample, frame.height // downsample), Image.BOX)
    if frame.size != (canvas_width, canvas_height):
        print(f"preview frame is {frame.size[0]}x{frame.size[1]} after downsampling but the preset "
              f"canvas is {canvas_width}x{canvas_height}; check --downsample and the report",
              file=sys.stderr)
        return EXIT_INVALID

    preview_image = to_luminance(frame)
    rect = measure_unit_rect(preview_image)
    if rect is None:
        print("preview frame has no silhouette; refusing to write an empty unit-preview.png",
              file=sys.stderr)
        return EXIT_INVALID

    margins = {
        "left": rect["x"],
        "top": rect["y"],
        "right": canvas_width - (rect["x"] + rect["width"]),
        "bottom": canvas_height - (rect["y"] + rect["height"]),
    }
    touching = [name for name, value in margins.items() if value < 1]
    if touching:
        print(f"preview silhouette touches the canvas edge ({', '.join(touching)}): "
              f"margins {margins}; reduce --scale or increase the canvas", file=sys.stderr)
        return EXIT_INVALID

    report_preview = (report or {}).get("preview") or {}
    px_per_metre = args.px_per_metre or report_preview.get("pxPerMetre")
    if px_per_metre is None:
        print("--px-per-metre is required when the render report has no preview.pxPerMetre",
              file=sys.stderr)
        return EXIT_BAD_ARGS

    correction = args.correction_scale
    if correction is None:
        correction = float((report_preview.get("volumeCorrection") or 1.0))

    pivot = {"x": canvas_width / 2.0, "y": rect["y"] + rect["height"]}
    document = {
        "version": 1,
        "image": preview_spec["file"],
        "canvas": {"width": canvas_width, "height": canvas_height},
        "unitRect": rect,
        "pivot": pivot,
        "colorSpace": "luminance",
        "view": {
            "name": preview_spec["view"],
            "pitchDegrees": view["pitchDegrees"],
            "yawDegrees": view["yawDegrees"],
        },
        "scale": {
            "pxPerMetre": round(float(px_per_metre), 4),
            "correctionScale": round(float(correction), 4),
        },
    }

    os.makedirs(args.out, exist_ok=True)
    image_path = os.path.join(args.out, preview_spec["file"])
    metadata_path = os.path.join(args.out, "unit-preview.json")
    preview_image.save(image_path, optimize=True)
    with open(metadata_path, "w", encoding="utf-8") as handle:
        json.dump(document, handle, indent=2)
        handle.write("\n")

    if report is not None:
        # The report stays the single self-describing record of a sprite directory.
        report["preview"] = {
            **report_preview,
            "view": document["view"]["name"],
            "pitchDegrees": view["pitchDegrees"],
            "yawDegrees": view["yawDegrees"],
            "pxPerMetre": document["scale"]["pxPerMetre"],
            "canvas": document["canvas"],
            "unitRect": rect,
            "pivot": pivot,
            "margins": margins,
            "volumeCorrection": document["scale"]["correctionScale"],
            "appliedFloor": True if args.applied_floor else None,
            "file": os.path.abspath(image_path),
        }
        with open(args.report, "w", encoding="utf-8") as handle:
            json.dump(report, handle, indent=2)
            handle.write("\n")

    print(json.dumps({
        "model": args.name or os.path.basename(os.path.abspath(args.out)) or "model",
        "image": os.path.abspath(image_path),
        "metadata": os.path.abspath(metadata_path),
        "canvas": document["canvas"],
        "unitRect": rect,
        "pivot": pivot,
        "margins": margins,
        "downsample": downsample,
        "bytes": os.path.getsize(image_path),
    }))
    return EXIT_OK


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
