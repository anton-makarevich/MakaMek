"""Assemble rendered frames into a sprite sheet, a labelled contact sheet, clip metadata and GIF previews.

This is stage-2 post-processing, deliberately separate from the Blender driver: Pillow does labelling and
atlas packing better than Blender's image API, and the artefacts are review documents, not renders.

    python tools/blender/sheet.py \
        --frames artifacts/mw5/anim/AS7-D/frames \
        --report artifacts/mw5/anim/AS7-D/report.json \
        --assembly artifacts/mw5/assemble/AS7-D/AS7-D.animated.assembly.json \
        --preset tools/blender/board-topdown.json \
        --out artifacts/mw5/anim/AS7-D \
        --frames-out artifacts/mw5/anim/AS7-D/frames-1x \
        --name AS7-D

Outputs (in --out): unit-sprites.png, unit-sprites.json, contact-sheet.png, clips.csv, clips.json and
preview-<clip>.gif. With --frames-parts it also writes unit-parts.png/unit-parts.json (same cell grid);
with --static-image <clip> it writes unit.png from that clip's first frame. Requires Pillow
(`pip install pillow`); exit codes match the Blender driver.
"""

import argparse
import csv
import json
import math
import os
import sys

from PIL import Image, ImageDraw, ImageFont

EXIT_OK = 0
EXIT_BAD_ARGS = 2
EXIT_MISSING_INPUT = 3
EXIT_INVALID = 4

PREVIEW_SCALE = 4
CONTACT_SCALE = 2
PADDING = 2
BACKGROUNDS = [
    ("neutral", (208, 208, 208, 255)),
    ("hex", (92, 122, 74, 255)),
]


def parse_args(argv):
    parser = argparse.ArgumentParser(prog="sheet.py", description="Build sprite sheets from rendered frames.")
    parser.add_argument("--frames", required=True, help="directory containing <clip>/<frame:03>.png")
    parser.add_argument("--frames-parts", default=None,
                        help="optional directory containing the driver's flat part-id masks "
                             "(frames-parts from the same render run); enables unit-parts.png/json")
    parser.add_argument("--mask-dilation", default=1, type=int,
                        help="grow each part id this many pixels into the transparent background so the "
                             "sprite's outline/AA fringe is erased with the limb (default 1)")
    parser.add_argument("--static-image", default=None, metavar="CLIP",
                        help="write unit.png from the first shipped frame of this clip (usually Idle), "
                             "matching the mask sheet's static cell")
    parser.add_argument("--out", required=True, help="output directory")
    parser.add_argument("--preset", required=True, help="render preset (clip fps/loop/hold)")
    parser.add_argument("--report", default=None, help="driver render report (source frames per clip)")
    parser.add_argument("--assembly", default=None, help="extractor assembly JSON (source clip assets)")
    parser.add_argument("--name", default=None, help="label for the sheets (default: frames' parent name)")
    parser.add_argument("--padding", default=PADDING, type=int, help="atlas gutter in pixels")
    parser.add_argument("--downsample", default="auto",
                        help="downsample factor before packing: 'auto' uses the report's supersample, "
                             "'1' keeps the rendered size; the shipped sheet is 1x")
    parser.add_argument("--frames-out", default=None,
                        help="optional directory to write the downsampled 1x frames (<clip>/<index:03>.png); "
                             "must not be the same directory as --frames")
    parser.add_argument("--distance-per-cycle", action="append", default=[], metavar="CLIP=PIXELS",
                        help="override the computed distance-per-cycle for one clip, in 1x sprite pixels "
                             "(repeatable: --distance-per-cycle Walk=43.9). Use after visual calibration.")
    parser.add_argument("--model-yaw", type=float, default=None,
                        help="yaw the frames were rendered with, for provenance. Defaults to the "
                             "assembly report's modelYawDegrees.")
    return parser.parse_args(argv)


def parse_distance_overrides(values):
    """Parses repeated CLIP=PIXELS arguments into a {clip: pixels} map."""
    overrides = {}
    for value in values:
        name, separator, raw = value.partition("=")
        if not separator or not name.strip():
            raise ValueError(f"expected CLIP=PIXELS, got '{value}'")
        try:
            pixels = float(raw)
        except ValueError:
            raise ValueError(f"distance-per-cycle for '{name}' is not a number: '{raw}'") from None
        if pixels <= 0:
            raise ValueError(f"distance-per-cycle for '{name}' must be positive, got {pixels}")
        overrides[name.strip()] = pixels
    return overrides


def load_json(path):
    with open(path, encoding="utf-8") as handle:
        return json.load(handle)


def font(size):
    try:
        return ImageFont.load_default(size=size)
    except TypeError:  # Pillow < 10.1
        return ImageFont.load_default()


def clip_directories(root, preset):
    if not os.path.isdir(root):
        raise FileNotFoundError(root)

    clips = []
    for name in sorted(os.listdir(root)):
        path = os.path.join(root, name)
        if not os.path.isdir(path):
            continue
        frames = sorted(file for file in os.listdir(path) if file.lower().endswith(".png"))
        if frames:
            clips.append((name, [os.path.join(path, frame) for frame in frames]))

    # Atlas rows follow the preset's `row`, so the sheet layout is stable and matches unit-sprites.json.
    clips.sort(key=lambda clip: ((preset["clips"].get(clip[0]) or {}).get("row", 999), clip[0]))
    return clips


def load_frames(clips, downsample=1):
    loaded = []
    for name, paths in clips:
        images = [Image.open(path).convert("RGBA") for path in paths]
        if downsample > 1:
            images = [downsample_image(image, downsample) for image in images]
        loaded.append((name, images))
    return loaded


def downsample_image(image, factor):
    """Box-downsample a supersampled frame, matching the pipeline's 4x -> 1x contract."""
    width = max(1, image.width // factor)
    height = max(1, image.height // factor)
    return image.resize((width, height), Image.BOX)


def cell_size(loaded):
    width = max(image.width for _, images in loaded for image in images)
    height = max(image.height for _, images in loaded for image in images)
    return width, height


def next_power_of_two(value):
    return 1 if value <= 1 else 2 ** math.ceil(math.log2(value))


def build_atlas(loaded, width, height, padding):
    rows = max(1, len(loaded))
    columns = max(1, max(len(images) for _, images in loaded))
    raw_width = columns * width + (columns + 1) * padding
    raw_height = rows * height + (rows + 1) * padding
    atlas = Image.new("RGBA", (next_power_of_two(raw_width), next_power_of_two(raw_height)), (0, 0, 0, 0))

    placements = {}
    for row, (name, images) in enumerate(loaded):
        placements[name] = []
        for column, image in enumerate(images):
            x = padding + column * (width + padding)
            y = padding + row * (height + padding)
            # Centre the frame in its cell so a per-clip canvas of a different size stays aligned.
            x += (width - image.width) // 2
            y += (height - image.height) // 2
            atlas.alpha_composite(image, (x, y))
            placements[name].append([column, row])

    return atlas, placements, raw_width, raw_height


def cell_rect(row, column, width, height, padding):
    """The cell rectangle in an atlas, shared by the sprite sheet and the mask sheet."""
    return [
        padding + column * (width + padding),
        padding + row * (height + padding),
        width,
        height,
    ]


def part_id_lookup(palette):
    """A 256-entry red-channel -> part id table; ids are spread out so nearest is unambiguous."""
    ids = sorted({int(value) for value in palette.values() if 0 < int(value) < 256})
    if not ids:
        raise ValueError("part palette has no ids")
    return [min(ids, key=lambda candidate: abs(candidate - value)) for value in range(256)]


def load_part_mask_frames(clips, downsample, palette):
    """Decode flat ID renders into part-id images and mode-downsample them (never average ids).

    The driver renders each pixel as ``(partId, 0, 0)`` with no anti-aliasing, so the red channel is
    the id. Supersampled blocks are reduced by the most frequent id: an averaged id would become a
    third part that no unit state can name.
    """
    lookup = part_id_lookup(palette)
    loaded = []
    for name, paths in clips:
        images = []
        for path in paths:
            source = Image.open(path).convert("RGBA")
            images.append(decode_mask_image(source, downsample, lookup))
        loaded.append((name, images))
    return loaded


def decode_mask_image(image, downsample, lookup):
    factor = max(1, downsample)
    width = max(1, image.width // factor)
    height = max(1, image.height // factor)
    raw = image.tobytes()
    stride = image.width * 4
    result = Image.new("RGBA", (width, height), (0, 0, 0, 0))
    out = []

    for y in range(height):
        for x in range(width):
            counts = {}
            for block_y in range(factor):
                row = (y * factor + block_y) * stride
                for block_x in range(factor):
                    offset = row + (x * factor + block_x) * 4
                    part_id = lookup[raw[offset]]
                    counts[part_id] = counts.get(part_id, 0) + 1
            part_id = min(counts.items(), key=lambda item: (-item[1], item[0]))[0]
            out.append((part_id, 0, 0, 255 if part_id else 0))

    result.putdata(out)
    return result


def dilate_part_ids(image, iterations, growable_ids=None):
    """Grow every erasable part id into its neighbouring pixels by N pixels.

    The beauty sprite carries an anti-aliased edge and a Freestyle stroke *outside* the flat part id.
    Cutting exactly on the id therefore leaves a ghost outline of the removed limb. Growth into the
    background covers the stroke over empty space; growth into the adjacent torso id also trims the
    seam pixels that visually belong to the removed limb. Torsos are only tint ids, so a one-pixel trim
    is invisible while the limb is intact.
    """
    if iterations <= 0:
        return image

    growable = set(growable_ids) if growable_ids else None
    width, height = image.size
    pixels = list(image.getdata())
    ids = [pixel[0] for pixel in pixels]

    for _ in range(iterations):
        grown = list(ids)
        for y in range(height):
            for x in range(width):
                index = y * width + x
                if growable is not None and ids[index] in growable:
                    continue
                if growable is None and ids[index]:
                    continue

                neighbours = {}
                for dy in (-1, 0, 1):
                    for dx in (-1, 0, 1):
                        nx = x + dx
                        ny = y + dy
                        if nx < 0 or ny < 0 or nx >= width or ny >= height:
                            continue
                        part_id = ids[ny * width + nx]
                        if not part_id:
                            continue
                        if growable is not None and part_id not in growable:
                            continue
                        neighbours[part_id] = neighbours.get(part_id, 0) + 1

                if neighbours:
                    grown[index] = min(neighbours.items(), key=lambda item: (-item[1], item[0]))[0]
        ids = grown

    result = Image.new("RGBA", (width, height), (0, 0, 0, 0))
    result.putdata([(part_id, 0, 0, 255 if part_id else 0) for part_id in ids])
    return result


def build_mask_atlas(loaded, width, height, padding):
    """Pack mask cells in the same grid as the sprite atlas. Mask ids must be copied, not blended."""
    rows = max(1, len(loaded))
    columns = max(1, max(len(images) for _, images in loaded))
    raw_width = columns * width + (columns + 1) * padding
    raw_height = rows * height + (rows + 1) * padding
    atlas = Image.new("RGBA", (next_power_of_two(raw_width), next_power_of_two(raw_height)), (0, 0, 0, 0))

    for row, (_, images) in enumerate(loaded):
        for column, image in enumerate(images):
            x, y, _, _ = cell_rect(row, column, width, height, padding)
            x += (width - image.width) // 2
            y += (height - image.height) // 2
            atlas.paste(image, (x, y))

    return atlas


def write_part_metadata(out_dir, name, loaded, width, height, padding, palette, static_clip="Idle"):
    animations = {}
    for row, (clip_name, images) in enumerate(loaded):
        animations[clip_name] = {"row": row, "frames": len(images)}

    static = None
    for row, (clip_name, images) in enumerate(loaded):
        if clip_name == static_clip and images:
            static = dict(zip(("x", "y", "width", "height"),
                              cell_rect(row, 0, width, height, padding)))
            break

    document = {
        "version": 1,
        "model": name,
        "sheet": "unit-parts.png",
        "cellWidth": width,
        "cellHeight": height,
        "padding": padding,
        "palette": palette,
        "animations": animations,
        "static": static,
    }

    with open(os.path.join(out_dir, "unit-parts.json"), "w", encoding="utf-8") as handle:
        json.dump(document, handle, indent=2)
        handle.write("\n")

    return document


def draw_hex(draw, box, colour):
    """A 100 x 86.6 board hexagon inside `box` (review-only grounding for the contact sheet)."""
    x0, y0, x1, y1 = box
    width = x1 - x0
    height = y1 - y0
    centre_x = (x0 + x1) / 2
    centre_y = (y0 + y1) / 2
    radius = min(width / 2, height / 2)
    points = []
    for index in range(6):
        angle = math.radians(60 * index - 30)
        points.append((centre_x + radius * math.cos(angle), centre_y + radius * math.sin(angle)))
    draw.polygon(points, outline=colour, width=max(1, round(radius / 40)))


def build_contact_sheet(loaded, preset, report, name):
    width, height = cell_size(loaded)
    scale = CONTACT_SCALE
    cell_w = width * scale
    cell_h = height * scale
    label_h = 22
    gap = 6
    header_h = 30
    title_h = 32

    columns = max(len(images) for _, images in loaded)
    rows = len(loaded)
    panel_w = 150 + columns * (cell_w + gap)
    panel_h = header_h + rows * (cell_h + label_h + gap)
    sheet_w = panel_w
    sheet_h = title_h + panel_h * len(BACKGROUNDS)

    sheet = Image.new("RGBA", (sheet_w, sheet_h), (28, 28, 28, 255))
    draw = ImageDraw.Draw(sheet)
    title_font = font(16)
    label_font = font(12)
    draw.text((8, 8), f"{name} — contact sheet ({scale}x, 1x cell {width}x{height})", fill=(240, 240, 240), font=title_font)

    for panel_index, (background_name, colour) in enumerate(BACKGROUNDS):
        panel_x = 0
        panel_y = title_h + panel_index * panel_h
        draw.rectangle([panel_x, panel_y, panel_x + panel_w - gap, panel_y + panel_h], fill=colour)
        draw.text((panel_x + 8, panel_y + 6), background_name, fill=(255, 255, 255), font=title_font)

        for row, (clip_name, images) in enumerate(loaded):
            row_y = panel_y + header_h + row * (cell_h + label_h + gap)
            draw.text((panel_x + 8, row_y + 4), clip_name, fill=(255, 255, 255), font=title_font)
            spec = preset["clips"].get(clip_name, {})
            draw.text(
                (panel_x + 8, row_y + 24),
                f"{spec.get('fps', '?')} fps {spec.get('frames', len(images))}f",
                fill=(230, 230, 230),
                font=label_font,
            )

            for column, image in enumerate(images):
                x = panel_x + 150 + column * (cell_w + gap)
                y = row_y
                cell = Image.new("RGBA", (cell_w, cell_h), (0, 0, 0, 0))
                if background_name == "hex":
                    hex_draw = ImageDraw.Draw(cell)
                    draw_hex(hex_draw, (0, 0, cell_w - 1, cell_h - 1), (220, 230, 210, 160))
                cell.alpha_composite(image.resize((cell_w, cell_h), Image.NEAREST), (0, 0))
                sheet.alpha_composite(cell, (x, y))

                source = ""
                frames = (report or {}).get("animations", [])
                for entry in frames:
                    if entry.get("clip") == clip_name and column < len(entry.get("sourceFrames", [])):
                        source = f" src {entry['sourceFrames'][column]:.1f}"
                draw.text((x, y + cell_h + 3), f"f{column + 1:02d}{source}", fill=(255, 255, 255), font=label_font)

    return sheet


def build_preview(images, path, fps):
    scaled = [image.resize((image.width * PREVIEW_SCALE, image.height * PREVIEW_SCALE), Image.NEAREST)
              for image in images]
    duration = max(10, round(1000 / max(1, fps)))
    scaled[0].save(path, save_all=True, append_images=scaled[1:], duration=duration, loop=0, disposal=2)


def write_metadata(out_dir, name, loaded, width, height, padding, preset, report, assembly,
                   distance_overrides=None, model_yaw=None):
    distance_overrides = distance_overrides or {}
    applied_scale = (report or {}).get("appliedScale")
    source_clips = {}
    if assembly:
        for entry in assembly.get("animations", []):
            source_clips[entry.get("name")] = entry

    rendered = {}
    if report:
        for entry in report.get("animations", []):
            rendered[entry.get("clip")] = entry

    animations = {}
    rows = []
    for row, (clip_name, images) in enumerate(loaded):
        spec = dict(preset["clips"].get(clip_name, {}))
        source = source_clips.get(clip_name, {})
        render = rendered.get(clip_name, {})

        # Prefer the sampled foot-contact stride; fall back to the root endpoint for clips without
        # foot contacts or older assemblies.
        gait = source.get("footGait") or {}
        foot_stride = gait.get("correctedStrideMeters")
        root_travel = source.get("rootEndpointDisplacementMeters")
        if root_travel is None or root_travel <= 0:
            root_travel = source.get("rootMotionMeters") or 0
        stride_meters = foot_stride if foot_stride is not None and foot_stride > 0 else root_travel
        computed_distance = round(stride_meters * applied_scale, 3) if applied_scale else 0
        distance_per_cycle = distance_overrides.get(clip_name, computed_distance)

        clip = {
            "row": row,
            "frames": len(images),
            "fps": spec.get("fps"),
            "loop": spec.get("loop", True),
            "hold": spec.get("hold"),
            "distancePerCycle": distance_per_cycle,
        }
        if source:
            clip["source"] = {
                "asset": source.get("assetPath"),
                "skeleton": source.get("skeleton"),
                "fps": source.get("fps"),
                "frames": source.get("frames"),
                "sampledFrames": source.get("sampledFrames"),
                "durationSeconds": source.get("durationSeconds"),
                "rootMotionMeters": source.get("rootMotionMeters"),
                "rootEndpointDisplacementMeters": source.get("rootEndpointDisplacementMeters"),
                "rootDisplacementXMeters": source.get("rootDisplacementXMeters"),
                "rootDisplacementZMeters": source.get("rootDisplacementZMeters"),
                "rootProgressMonotonic": source.get("rootProgressMonotonic"),
                "rootMaxLateralDeviationMeters": source.get("rootMaxLateralDeviationMeters"),
                "rootPathLengthMeters": source.get("rootPathLengthMeters"),
                "loopClosureDegrees": source.get("loopClosureDegrees"),
                "loopClosureMeters": source.get("loopClosureMeters"),
            }
            gait = source.get("footGait")
            if gait:
                gait = dict(gait)
                gait["suggestedDistancePerCycle"] = computed_distance
                clip["footGait"] = gait
        if render:
            clip["sourceFrames"] = render.get("sourceFrames")
            clip["sourceRange"] = render.get("sourceRange")

        animations[clip_name] = clip
        source_range = render.get("sourceRange") or [None, None]
        gait = source.get("footGait") or {}
        corrected_stride = gait.get("correctedStrideMeters")
        suggested_distance = (round(corrected_stride * applied_scale, 3)
                              if corrected_stride and applied_scale else None)
        rows.append({
            "name": clip_name,
            "asset": source.get("assetPath"),
            "sourceFrames": source.get("frames"),
            "sourceFps": source.get("fps"),
            "sourceFrameStart": source_range[0],
            "sourceFrameEnd": source_range[1],
            "sampledFrames": source.get("sampledFrames"),
            "shippedFrames": len(images),
            "shippedFps": spec.get("fps"),
            "durationSeconds": source.get("durationSeconds"),
            "loop": spec.get("loop", True),
            "hold": spec.get("hold"),
            "rootMotionMeters": source.get("rootMotionMeters"),
            "rootEndpointDisplacementMeters": source.get("rootEndpointDisplacementMeters"),
            "distancePerCycle": distance_per_cycle,
            "distanceOverridden": clip_name in distance_overrides,
            "correctedStrideMeters": corrected_stride,
            "suggestedDistancePerCycle": suggested_distance,
            "loopClosureDegrees": source.get("loopClosureDegrees"),
            "notes": "; ".join(source.get("warnings") or []),
        })

    document = {
        "version": 2,
        "model": name,
        "sheet": "unit-sprites.png",
        "cellWidth": width,
        "cellHeight": height,
        "padding": padding,
        "colorSpace": "luminance",
        "pivot": [0.5, 0.5],
        "distanceUnits": "spritePixels",
        "render": {
            "preset": (report or {}).get("preset"),
            "appliedScale": applied_scale,
            "supersample": (report or {}).get("supersample"),
            "modelYawDegrees": model_yaw if model_yaw is not None else (assembly or {}).get("modelYawDegrees"),
        },
        "animations": animations,
    }

    with open(os.path.join(out_dir, "unit-sprites.json"), "w", encoding="utf-8") as handle:
        json.dump(document, handle, indent=2)
        handle.write("\n")

    with open(os.path.join(out_dir, "clips.json"), "w", encoding="utf-8") as handle:
        json.dump({"model": name, "clips": rows}, handle, indent=2)
        handle.write("\n")

    fields = ["name", "asset", "sourceFrames", "sourceFps", "sourceFrameStart", "sourceFrameEnd",
              "sampledFrames", "shippedFrames", "shippedFps", "durationSeconds", "loop", "hold",
              "rootMotionMeters", "rootEndpointDisplacementMeters", "distancePerCycle", "distanceOverridden",
              "correctedStrideMeters", "suggestedDistancePerCycle",
              "loopClosureDegrees", "notes"]
    with open(os.path.join(out_dir, "clips.csv"), "w", encoding="utf-8", newline="") as handle:
        writer = csv.DictWriter(handle, fieldnames=fields)
        writer.writeheader()
        writer.writerows(rows)

    return document


def main(argv):
    args = parse_args(argv)
    if not os.path.isdir(args.frames):
        print(f"frames directory not found: {args.frames}", file=sys.stderr)
        return EXIT_MISSING_INPUT
    if not os.path.isfile(args.preset):
        print(f"preset not found: {args.preset}", file=sys.stderr)
        return EXIT_MISSING_INPUT
    if args.frames_out and os.path.abspath(args.frames_out) == os.path.abspath(args.frames):
        # Writing the 1x frames over the supersampled source would make the next run downsample twice.
        print("--frames-out must differ from --frames (it holds the downsampled 1x frames)", file=sys.stderr)
        return EXIT_BAD_ARGS

    try:
        preset = load_json(args.preset)
        report = load_json(args.report) if args.report and os.path.isfile(args.report) else None
        assembly = load_json(args.assembly) if args.assembly and os.path.isfile(args.assembly) else None
    except json.JSONDecodeError as error:
        print(f"invalid JSON input: {error}", file=sys.stderr)
        return EXIT_INVALID

    clips = clip_directories(args.frames, preset)
    if not clips:
        print(f"no frames found under {args.frames}", file=sys.stderr)
        return EXIT_MISSING_INPUT

    os.makedirs(args.out, exist_ok=True)
    name = args.name or os.path.basename(os.path.dirname(os.path.abspath(args.frames))) or "model"

    try:
        distance_overrides = parse_distance_overrides(args.distance_per_cycle)
    except ValueError as error:
        print(error, file=sys.stderr)
        return EXIT_BAD_ARGS

    downsample = 1
    if args.downsample == "auto":
        downsample = int((report or {}).get("supersample", 1) or 1)
    else:
        try:
            downsample = max(1, int(args.downsample))
        except ValueError:
            print(f"--downsample must be a positive integer or 'auto', got '{args.downsample}'", file=sys.stderr)
            return EXIT_BAD_ARGS

    loaded = load_frames(clips, downsample)
    width, height = cell_size(loaded)

    if args.static_image:
        static_clip = next((images for clip_name, images in loaded if clip_name == args.static_image), None)
        if not static_clip:
            print(f"--static-image clip '{args.static_image}' has no frames", file=sys.stderr)
            return EXIT_BAD_ARGS
        static_clip[0].save(os.path.join(args.out, "unit.png"))

    if args.frames_out:
        for clip_name, images in loaded:
            clip_dir = os.path.join(args.frames_out, clip_name)
            os.makedirs(clip_dir, exist_ok=True)
            for index, image in enumerate(images, start=1):
                image.save(os.path.join(clip_dir, f"{index:03d}.png"))

    atlas, placements, raw_width, raw_height = build_atlas(loaded, width, height, args.padding)
    atlas.save(os.path.join(args.out, "unit-sprites.png"))

    part_document = None
    if args.frames_parts:
        palette = ((report or {}).get("partMasks") or {}).get("palette")
        if not palette:
            print("--frames-parts needs a render report with a partMasks.palette", file=sys.stderr)
            return EXIT_INVALID
        required = ((report or {}).get("partMasks") or {}).get("required") or []
        growable_ids = {palette[name] for name in required if name in palette}

        mask_clips = clip_directories(args.frames_parts, preset)
        if [name for name, _ in mask_clips] != [name for name, _ in clips]:
            print("part mask clips do not match the sprite clips; "
                  f"sprites={[name for name, _ in clips]} masks={[name for name, _ in mask_clips]}",
                  file=sys.stderr)
            return EXIT_INVALID

        mask_loaded = load_part_mask_frames(mask_clips, downsample, palette)
        mask_cell = cell_size(mask_loaded)
        if mask_cell != (width, height):
            print(f"part mask cells are {mask_cell[0]}x{mask_cell[1]} but sprite cells are "
                  f"{width}x{height}; refusing to ship misaligned masks", file=sys.stderr)
            return EXIT_INVALID

        mask_loaded = [
            (clip_name, [dilate_part_ids(image, args.mask_dilation, growable_ids) for image in images])
            for clip_name, images in mask_loaded
        ]
        mask_atlas = build_mask_atlas(mask_loaded, width, height, args.padding)
        if mask_atlas.size != atlas.size:
            print(f"part mask atlas is {mask_atlas.size} but the sprite atlas is {atlas.size}; "
                  "refusing to ship misaligned masks", file=sys.stderr)
            return EXIT_INVALID

        mask_atlas.save(os.path.join(args.out, "unit-parts.png"))
        part_document = write_part_metadata(
            args.out, name, mask_loaded, width, height, args.padding, palette,
            static_clip=args.static_image or "Idle")

    sheet = build_contact_sheet(loaded, preset, report, name)
    sheet.save(os.path.join(args.out, "contact-sheet.png"))

    for clip_name, images in loaded:
        clip_fps = (preset["clips"].get(clip_name) or {}).get("fps", 12)
        build_preview(images, os.path.join(args.out, f"preview-{clip_name}.gif"), clip_fps)

    document = write_metadata(
        args.out, name, loaded, width, height, args.padding, preset, report, assembly,
        distance_overrides, args.model_yaw)

    print(json.dumps({
        "model": name,
        "clips": list(document["animations"].keys()),
        "cell": [width, height],
        "atlas": [atlas.width, atlas.height],
        "atlasContent": [raw_width, raw_height],
        "downsample": downsample,
        "frames": sum(len(images) for _, images in loaded),
        "partMasks": None if part_document is None else {
            "palette": part_document["palette"],
            "animations": part_document["animations"],
            "static": part_document["static"],
            "dilation": args.mask_dilation,
            "atlas": [mask_atlas.width, mask_atlas.height],
        },
        "distancePerCycle": {clip: spec["distancePerCycle"]
                             for clip, spec in document["animations"].items()},
        "out": os.path.abspath(args.out),
    }))
    return EXIT_OK


if __name__ == "__main__":
    sys.exit(main([arg for arg in sys.argv[1:]]))
