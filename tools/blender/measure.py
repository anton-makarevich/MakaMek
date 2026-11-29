"""Measure an assembled mech's volume for the tonnage-volume scale correction.

Pinned method: **solid voxel, fixed 128 x 128 ray columns** (see
`docs/analysis/unit-preview-render-spike.md` section 3.2). The mesh is voxelised by casting one ray
per column along Blender +Z, sorting the even-odd hits and summing the filled spans. This is the
single source of truth for `volume.modelCubicMeters`; the other methods in the report are diagnostics
only and must never feed the scale chain.

The input is a static assembly in canonical space (`<VARIANT>.glb`, metres, Y-up, facing +Z). Blender
imports glTF as Z-up, so +Z is the model's vertical axis after import.

Usage:

    blender -b --factory-startup -noaudio --python-exit-code 1 \
        -P tools/blender/measure.py -- \
        --model artifacts/mw5/assemble/AS7-D/AS7-D.glb \
        --out   artifacts/mw5/batch/volumes/AS7-D.json

Exit codes: 0 ok, 1 measurement failed (missing model, no mesh, empty volume), 2 bad arguments.
"""

import json
import os
import sys

import bmesh
import bpy
from mathutils import Vector
from mathutils.bvhtree import BVHTree

METHOD = "voxel-solid-ray-columns"
DEFAULT_RESOLUTION = 128


def _fail(message: str, code: int = 1) -> None:
    print(f"error: {message}", file=sys.stderr)
    raise SystemExit(code)


def _parse_args(argv: list[str]) -> dict:
    args = {"model": None, "out": None, "resolution": DEFAULT_RESOLUTION}
    index = 0
    while index < len(argv):
        token = argv[index]
        if token in ("--model", "--out", "--resolution"):
            if index + 1 >= len(argv):
                _fail(f"{token} needs a value", 2)
            value = argv[index + 1]
            key = token[2:]
            if key == "resolution":
                try:
                    args[key] = int(value)
                except ValueError:
                    _fail(f"--resolution must be an integer, got {value!r}", 2)
            else:
                args[key] = value
            index += 2
            continue
        _fail(f"unknown argument {token!r}", 2)
    if not args["model"] or not args["out"]:
        _fail("--model and --out are required", 2)
    if args["resolution"] < 16:
        _fail("--resolution must be at least 16", 2)
    return args


def _import_model(path: str) -> None:
    if not os.path.isfile(path):
        _fail(f"model not found: {path}")
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.gltf(filepath=path)
    # glTF importer recreates the exporter-only collection; drop it like the render driver does.
    for obj in list(bpy.data.objects):
        if any(collection.name == "glTF_not_exported" for collection in obj.users_collection):
            bpy.data.objects.remove(obj, do_unlink=True)
    for collection in list(bpy.data.collections):
        if collection.name == "glTF_not_exported" and not collection.objects:
            bpy.data.collections.remove(collection)


def _collect_geometry() -> tuple[list[Vector], list[list[int]]]:
    """World-space triangles/polygons from the evaluated meshes (modifiers applied)."""
    depsgraph = bpy.context.evaluated_depsgraph_get()
    vertices: list[Vector] = []
    polygons: list[list[int]] = []
    for obj in bpy.context.scene.objects:
        if obj.type != "MESH":
            continue
        evaluated = obj.evaluated_get(depsgraph)
        mesh = evaluated.to_mesh()
        try:
            matrix = evaluated.matrix_world
            offset = len(vertices)
            vertices.extend(matrix @ vertex.co for vertex in mesh.vertices)
            polygons.extend([offset + index for index in polygon.vertices] for polygon in mesh.polygons)
        finally:
            evaluated.to_mesh_clear()
    return vertices, polygons


def _mesh_volume(bm: bmesh.types.BMesh) -> float:
    """Signed volume of a triangle fan per face; absolute value for possibly inverted shells."""
    volume = 0.0
    for face in bm.faces:
        points = [vert.co for vert in face.verts]
        origin = points[0]
        for index in range(1, len(points) - 1):
            volume += origin.dot(points[index].cross(points[index + 1])) / 6.0
    return abs(volume)


def _diagnostic_volumes(vertices: list[Vector], polygons: list[list[int]]) -> dict:
    bm = bmesh.new()
    bm_verts = [bm.verts.new(vertex) for vertex in vertices]
    bm.verts.ensure_lookup_table()
    for polygon in polygons:
        try:
            bm.faces.new([bm_verts[index] for index in polygon])
        except ValueError:
            continue
    bmesh_volume = _mesh_volume(bm)

    # Game meshes are open shells (feet, leg bottoms), which breaks signed volume; fill them first.
    filled_bm = bm.copy()
    bmesh.ops.remove_doubles(filled_bm, verts=list(filled_bm.verts), dist=1e-4)
    boundary = [edge for edge in filled_bm.edges if edge.is_boundary]
    bmesh.ops.holes_fill(filled_bm, edges=boundary, sides=0)
    bmesh.ops.recalc_face_normals(filled_bm, faces=list(filled_bm.faces))
    filled_volume = _mesh_volume(filled_bm)
    filled_bm.free()

    hull_bm = bmesh.new()
    # Vertices only: copying the source mesh would keep its faces and make the hull volume count the
    # original shells as well (Blender's convex_hull adds the hull without removing existing geometry).
    hull_verts = [hull_bm.verts.new(vertex) for vertex in vertices]
    bmesh.ops.convex_hull(hull_bm, input=hull_verts, use_existing_faces=False)
    hull_volume = _mesh_volume(hull_bm)
    hull_bm.free()
    bm.free()

    return {
        "bmeshVolume": round(bmesh_volume, 4),
        "filledVolume": round(filled_volume, 4),
        "hullVolume": round(hull_volume, 4),
    }


def _voxel_volume(
    vertices: list[Vector],
    polygons: list[list[int]],
    minimum: Vector,
    size: Vector,
    resolution: int,
) -> dict:
    """One ray per column along +Z; fill between sorted even-odd hit pairs."""
    tree = BVHTree.FromPolygons([tuple(vertex) for vertex in vertices], polygons, all_triangles=False)
    cell_x = size.x / resolution
    cell_y = size.y / resolution
    cell_area = cell_x * cell_y
    total = 0.0
    columns = 0
    filled_columns = 0
    unpaired = 0
    for ix in range(resolution):
        x = minimum.x + (ix + 0.5) * cell_x
        for iy in range(resolution):
            y = minimum.y + (iy + 0.5) * cell_y
            cursor = Vector((x, y, minimum.z - 0.01))
            hits = []
            for _ in range(64):
                location, _normal, _index, _distance = tree.ray_cast(cursor, Vector((0, 0, 1)))
                if location is None:
                    break
                hits.append(location.z)
                cursor = location + Vector((0, 0, 1e-4))
            columns += 1
            if not hits:
                continue
            filled_columns += 1
            if len(hits) % 2:
                unpaired += 1
            if len(hits) < 2:
                continue
            for index in range(0, len(hits) - 1, 2):
                span = hits[index + 1] - hits[index]
                if span > 0:
                    total += span * cell_area
    return {
        "voxelVolume": round(total, 4),
        "voxelColumns": columns,
        "voxelFilledColumns": filled_columns,
        "voxelUnpairedColumns": unpaired,
    }


def main() -> None:
    args = _parse_args(sys.argv[sys.argv.index("--") + 1:])
    _import_model(args["model"])
    vertices, polygons = _collect_geometry()
    if not vertices or not polygons:
        _fail("no mesh geometry found in the model")

    xs = [vertex.x for vertex in vertices]
    ys = [vertex.y for vertex in vertices]
    zs = [vertex.z for vertex in vertices]
    minimum = Vector((min(xs), min(ys), min(zs)))
    maximum = Vector((max(xs), max(ys), max(zs)))
    size = maximum - minimum

    voxel = _voxel_volume(vertices, polygons, minimum, size, args["resolution"])
    if voxel["voxelVolume"] <= 0:
        _fail("voxel measurement produced zero volume")

    report = {
        "method": METHOD,
        "model": os.path.abspath(args["model"]),
        "resolution": args["resolution"],
        "blenderVersion": bpy.app.version_string,
        "boundsMin": [round(value, 4) for value in minimum],
        "boundsMax": [round(value, 4) for value in maximum],
        "sizeMeters": [round(value, 4) for value in size],
        "bboxVolume": round(size.x * size.y * size.z, 4),
        "vertices": len(vertices),
        "polygons": len(polygons),
        **voxel,
        **(_diagnostic_volumes(vertices, polygons)),
    }

    out_path = args["out"]
    directory = os.path.dirname(os.path.abspath(out_path))
    os.makedirs(directory, exist_ok=True)
    with open(out_path, "w", encoding="utf-8") as handle:
        json.dump(report, handle, indent=2)
        handle.write("\n")
    print(json.dumps(report))


if __name__ == "__main__":
    main()
