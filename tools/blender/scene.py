"""Scene construction for the headless sprite driver.

Everything here is derived from the preset and the `--scale` value the pipeline passes in; nothing
in the scene is hand-edited between runs (see docs/architecture/blender-render-driver.md, section 3).

Scale contract: after normalisation 1 model unit == 1 pixel, because `ortho_scale` is set to the
larger of `output.cellWidth` and `output.cellHeight` (the dimension Blender maps it to). All preset
light distances and sizes are therefore expressed in pixels too, which keeps one rig valid for every
chassis regardless of how big the model is in metres.
"""

import math

import bpy
from mathutils import Matrix, Vector

BOARD_LOOK_MATERIAL = "board-look"


def hex_to_rgb(value):
    """'#RRGGBB' (sRGB, as authored in the preset) -> linear RGB, which is what Blender expects."""
    text = value.lstrip("#")
    if len(text) != 6:
        raise ValueError(f"expected #RRGGBB, got {value!r}")

    def to_linear(channel):
        srgb = int(channel, 16) / 255.0
        return srgb / 12.92 if srgb <= 0.04045 else ((srgb + 0.055) / 1.055) ** 2.4

    return tuple(to_linear(text[i : i + 2]) for i in (0, 2, 4))


def reset():
    """Start from an empty scene: no default cube, camera or light survives."""
    bpy.ops.wm.read_factory_settings(use_empty=True)


def import_model(path):
    """Import a glTF/GLB and return only the newly created model objects.

    Blender's glTF importer parks helper objects (bone shapes, gizmos) in a `glTF_not_exported`
    collection. They are not part of the model, must not be measured, shaded or rendered.
    """
    before = set(bpy.data.objects)
    bpy.ops.import_scene.gltf(filepath=path)
    imported = [obj for obj in bpy.data.objects if obj not in before]

    for obj in list(imported):
        if any(collection.name == "glTF_not_exported" for collection in obj.users_collection):
            imported.remove(obj)
            bpy.data.objects.remove(obj, do_unlink=True)

    for collection in list(bpy.data.collections):
        if collection.name == "glTF_not_exported" and not collection.objects:
            bpy.data.collections.remove(collection)

    meshes = [obj for obj in imported if obj.type == "MESH"]
    if not meshes:
        raise RuntimeError(f"{path}: import produced no mesh objects")
    return imported


def _mesh_objects(objects):
    """The renderable geometry of `objects` (measurement ignores empties and armatures)."""
    return [obj for obj in objects if obj.type == "MESH"]


def armatures(objects):
    """The armatures in the imported model. A static model has none, which keeps the old path intact."""
    return [obj for obj in objects if obj.type == "ARMATURE"]


def actions_by_name(objects):
    """Clip name -> (armature, action) for every action the glTF importer created on a bone rig.

    glTF animation names become action names; the extractor writes the canonical clip name, so the preset's
    `--clips Walk` finds the action named `Walk` without any mapping in the driver. Only one action is assigned
    to the armature at a time, so the remaining clips are picked up from `bpy.data.actions`.
    """
    rigs = armatures(objects)
    found = {}
    for obj in rigs:
        animation = obj.animation_data
        if animation is None or animation.action is None:
            continue
        found.setdefault(animation.action.name, (obj, animation.action))

    if rigs:
        for action in bpy.data.actions:
            found.setdefault(action.name, (rigs[0], action))

    return found


def reset_pose(objects):
    """Return every bone to its rest transform and detach any action.

    Without this, a clip that does not animate a bone would keep that bone's pose from the previously rendered
    clip, which makes the second clip in one invocation depend on the first.
    """
    for obj in armatures(objects):
        if obj.animation_data is not None:
            obj.animation_data.action = None
            for track in list(obj.animation_data.nla_tracks):
                obj.animation_data.nla_tracks.remove(track)

        for bone in obj.pose.bones:
            bone.location = (0.0, 0.0, 0.0)
            bone.rotation_mode = "QUATERNION"
            bone.rotation_quaternion = (1.0, 0.0, 0.0, 0.0)
            bone.rotation_euler = (0.0, 0.0, 0.0)
            bone.scale = (1.0, 1.0, 1.0)

    bpy.context.view_layer.update()


def use_action(obj, action):
    """Make `action` the active pose for one armature (handles Blender 4.4+ slotted actions)."""
    obj.animation_data_create()
    obj.animation_data.action = action
    if hasattr(obj.animation_data, "action_slot") and len(action.slots) > 0:
        obj.animation_data.action_slot = action.slots[0]

    bpy.context.view_layer.update()


def world_bounds(objects, depsgraph=None):
    """Axis-aligned world-space bounds over every mesh's evaluated vertices.

    Without `depsgraph` the bounds describe the rest geometry. Pass the evaluated depsgraph to measure
    the posed/deformed geometry after the armature modifier and animation have been applied: an object's
    `bound_box` is the *undeformed* mesh bounds, so it cannot see a skinned pose.
    """
    minimum = Vector((math.inf, math.inf, math.inf))
    maximum = Vector((-math.inf, -math.inf, -math.inf))
    for obj in _mesh_objects(objects):
        source = obj.evaluated_get(depsgraph) if depsgraph is not None else obj
        mesh = source.to_mesh()
        try:
            matrix = source.matrix_world
            for vertex in mesh.vertices:
                point = matrix @ vertex.co
                minimum.x = min(minimum.x, point.x)
                minimum.y = min(minimum.y, point.y)
                minimum.z = min(minimum.z, point.z)
                maximum.x = max(maximum.x, point.x)
                maximum.y = max(maximum.y, point.y)
                maximum.z = max(maximum.z, point.z)
        finally:
            source.to_mesh_clear()

    return minimum, maximum


def animated_bounds(objects, frames):
    """Union of the evaluated world-space bounds over every frame the run will render.

    `normalise` measures the rest geometry once, but an animation deforms it, so a limb that swings
    past the resting footprint would be clipped by a canvas fitted from that single pose. Evaluating
    the depsgraph per frame gives the extent the render will actually produce. Frames are floats so an
    animated clip can be sampled between keys (Blender interpolates the subframe).
    """
    scene = bpy.context.scene
    original_frame = scene.frame_current
    minimum = Vector((math.inf, math.inf, math.inf))
    maximum = Vector((-math.inf, -math.inf, -math.inf))
    for frame in frames:
        set_frame(frame)
        bpy.context.view_layer.update()
        low, high = world_bounds(objects, bpy.context.evaluated_depsgraph_get())
        minimum.x = min(minimum.x, low.x)
        minimum.y = min(minimum.y, low.y)
        minimum.z = min(minimum.z, low.z)
        maximum.x = max(maximum.x, high.x)
        maximum.y = max(maximum.y, high.y)
        maximum.z = max(maximum.z, high.z)
    scene.frame_set(original_frame)
    return minimum, maximum


def set_frame(frame):
    """Set the scene frame, including the fractional part (source clips are resampled)."""
    whole = math.floor(frame)
    bpy.context.scene.frame_set(whole, subframe=frame - whole)


def pitch_model(objects, degrees):
    """Tip the model about its side axis before normalisation re-grounds it.

    This is the static prone pose accepted in the #1832 spike (85 degrees, face down, head forward):
    a pose, not an authored clip. Applied to the root objects so `normalise` then puts the fallen body
    on the ground and keeps the footprint centred.
    """
    if not degrees:
        return
    rotation = Matrix.Rotation(math.radians(degrees), 4, "X")
    for obj in objects:
        if obj.parent is None:
            obj.matrix_world = rotation @ obj.matrix_world
    bpy.context.view_layer.update()


def normalise(objects, scale, model_yaw_deg=0.0, model_pitch_deg=0.0):
    """Scale/rotate the imported rig, put the footprint centre at the origin and the feet on z = 0.

    The model is never re-centred by its bounding-box *centre in 3D* - only the plan-view footprint
    is centred - so a tall pose change cannot move the sprite in the hex. The Z origin is the lowest
    vertex, i.e. the ground.

    ``--model-pitch`` is applied after the model yaw, about the canonical side axis: a source-space
    model rotated by ``--model-yaw`` must tip around the same axis as a canonical static model.
    """
    root = bpy.data.objects.new("ModelRoot", None)
    bpy.context.scene.collection.objects.link(root)
    for obj in objects:
        if obj.parent is None:
            obj.parent = root
            obj.matrix_parent_inverse.identity()

    root.scale = (scale, scale, scale)
    root.rotation_euler = (0.0, 0.0, math.radians(model_yaw_deg))
    bpy.context.view_layer.update()
    if model_pitch_deg:
        root.matrix_world = Matrix.Rotation(math.radians(model_pitch_deg), 4, "X") @ root.matrix_world
        bpy.context.view_layer.update()

    minimum, maximum = world_bounds(objects)
    size = maximum - minimum
    metrics = {
        "modelExtentMeters": [round(size.x / scale, 4), round(size.y / scale, 4), round(size.z / scale, 4)],
        "planViewMaxExtentMeters": round(max(size.x, size.y) / scale, 4),
        "heightMeters": round(size.z / scale, 4),
        "triangles": sum(len(obj.data.polygons) for obj in _mesh_objects(objects)),
    }

    centre_x = (minimum.x + maximum.x) / 2.0
    centre_y = (minimum.y + maximum.y) / 2.0
    root.location = (-centre_x, -centre_y, -minimum.z)
    bpy.context.view_layer.update()

    metrics["spriteExtentPx"] = [round(size.x, 2), round(size.y, 2)]
    return root, metrics


def add_camera(preset):
    """Orthographic, straight down, with `ortho_scale` sized to one model unit per pixel.

    An orthographic camera maps `ortho_scale` to the larger of the render's two dimensions, so
    scaling by `cellWidth` alone zooms a portrait cell (height > width) until a fitted sprite is
    clipped. Using the larger cell dimension keeps 1 unit == 1 px for every aspect ratio.
    """
    output = preset["output"]
    camera_data = bpy.data.cameras.new("board-camera")
    camera_data.type = "ORTHO"
    camera_data.ortho_scale = float(max(output["cellWidth"], output["cellHeight"]))
    camera_data.clip_start = 1.0
    camera_data.clip_end = 10000.0

    camera = bpy.data.objects.new("board-camera", camera_data)
    bpy.context.scene.collection.objects.link(camera)
    bpy.context.scene.camera = camera

    # A 90 degree pitch looks straight down -Z in Blender, which is already "top-down".
    pitch = math.radians(preset["camera"]["pitchDegrees"])
    yaw = math.radians(preset["camera"]["yawDegrees"])
    camera.rotation_euler = (pitch - math.pi / 2.0, 0.0, yaw)
    camera.location = (0.0, 0.0, 3.0 * float(output["cellWidth"]))

    # Orthographic: distance only affects clipping, never framing.
    return camera


def preview_orientation(pitch_degrees, yaw_degrees):
    """Unit vector from the model towards a non-board camera.

    The canonical model faces **-Y** in Blender space (glTF +Z forward imports as -Y), so yaw 0 is a
    straight front view and the camera sits at -Y looking towards +Y.
    """
    pitch = math.radians(pitch_degrees)
    yaw = math.radians(yaw_degrees)
    return Vector((
        -math.sin(yaw) * math.cos(pitch),
        -math.cos(yaw) * math.cos(pitch),
        math.sin(pitch),
    ))


def add_preview_camera(preset, view):
    """Orthographic camera for a named preview view, aimed at the model from that direction.

    The board camera only rotates around the origin; a tilted view aimed that way misses the model by
    ``distance * tan(pitch)``, so the preview camera is placed **from** the view direction and then
    framed by :func:`frame_preview_camera`.
    """
    size = float(max(preset["output"]["cellWidth"], preset["output"]["cellHeight"]))
    camera_data = bpy.data.cameras.new("preview-camera")
    camera_data.type = "ORTHO"
    camera_data.ortho_scale = size
    camera_data.clip_start = 1.0
    camera_data.clip_end = max(10000.0, size * 40.0)

    camera = bpy.data.objects.new("preview-camera", camera_data)
    bpy.context.scene.collection.objects.link(camera)
    bpy.context.scene.camera = camera

    direction = preview_orientation(view["pitchDegrees"], view["yawDegrees"])
    camera.location = direction * (3.0 * size)
    camera.rotation_euler = (-direction).to_track_quat("-Z", "Y").to_euler()
    bpy.context.view_layer.update()
    return camera


def projected_preview_bounds(objects, camera):
    """Evaluated model extents along the camera's right/up axes, in pixels (1 model unit == 1 px).

    Evaluated vertices, not `bound_box`: a skinned pose can reach outside the rest bounds, and the
    front silhouette is what the canvas has to hold.
    """
    bpy.context.view_layer.update()
    rotation = camera.matrix_world.to_3x3()
    right = rotation @ Vector((1.0, 0.0, 0.0))
    up = rotation @ Vector((0.0, 1.0, 0.0))
    depsgraph = bpy.context.evaluated_depsgraph_get()

    right_values = []
    up_values = []
    for obj in _mesh_objects(objects):
        source = obj.evaluated_get(depsgraph)
        mesh = source.to_mesh()
        try:
            matrix = source.matrix_world
            for vertex in mesh.vertices:
                point = matrix @ vertex.co
                right_values.append((point - camera.location).dot(right))
                up_values.append((point - camera.location).dot(up))
        finally:
            source.to_mesh_clear()

    if not right_values:
        raise ValueError("model has no mesh geometry to frame")
    return right_values, up_values


def projected_extents(objects, camera):
    """Evaluated model extents along the camera's right/up axes, relative to the world origin.

    Unlike :func:`projected_preview_bounds` the camera position is not subtracted: a board row is
    drawn centred on the footprint centre (the origin), so the fit must measure around that pivot.
    """
    bpy.context.view_layer.update()
    rotation = camera.matrix_world.to_3x3()
    right = rotation @ Vector((1.0, 0.0, 0.0))
    up = rotation @ Vector((0.0, 1.0, 0.0))
    depsgraph = bpy.context.evaluated_depsgraph_get()

    minimum_u = minimum_v = math.inf
    maximum_u = maximum_v = -math.inf
    for obj in _mesh_objects(objects):
        source = obj.evaluated_get(depsgraph)
        mesh = source.to_mesh()
        try:
            matrix = source.matrix_world
            for vertex in mesh.vertices:
                point = matrix @ vertex.co
                u = point.dot(right)
                v = point.dot(up)
                minimum_u = min(minimum_u, u)
                maximum_u = max(maximum_u, u)
                minimum_v = min(minimum_v, v)
                maximum_v = max(maximum_v, v)
        finally:
            source.to_mesh_clear()

    if minimum_u is math.inf:
        raise ValueError("model has no mesh geometry to fit")
    return minimum_u, maximum_u, minimum_v, maximum_v


def frame_preview_camera(objects, camera, cell_height, margin):
    """Put the lowest projected point ``margin`` pixels above the bottom of the canvas.

    Only the vertical axis is shifted: the footprint centre is already at the origin (stage 1), and
    keeping it on the canvas centre line is what makes previews comparable across chassis. Returns the
    projected extents after framing for the render report.
    """
    rotation = camera.matrix_world.to_3x3()
    up = rotation @ Vector((0.0, 1.0, 0.0))
    _, up_values = projected_preview_bounds(objects, camera)
    shift = min(up_values) + cell_height / 2.0 - margin
    camera.location = camera.location + up * shift
    bpy.context.view_layer.update()

    right_values, up_values = projected_preview_bounds(objects, camera)
    return {
        "projectedWidthPx": round(max(right_values) - min(right_values), 2),
        "projectedHeightPx": round(max(up_values) - min(up_values), 2),
    }


def centre_camera_on_projected(camera, low_u, high_u, low_v, high_v):
    """Shift a view camera so the projected bounding box sits at the canvas centre.

    A pitched view sees the body volume, not just the ground footprint, so keeping the footprint
    origin at the canvas centre pushes the silhouette forward in the hex. Centring the projected
    bbox keeps the rendered token visually centred like the top-down ``unit.png``.

    The extents come from :func:`projected_extents` and are measured relative to the world origin,
    so the shift is the current bbox centre along the camera's right/up axes.
    """
    rotation = camera.matrix_world.to_3x3()
    right = rotation @ Vector((1.0, 0.0, 0.0))
    up = rotation @ Vector((0.0, 1.0, 0.0))
    centre_u = (low_u + high_u) / 2.0
    centre_v = (low_v + high_v) / 2.0
    camera.location = camera.location + right * centre_u + up * centre_v
    bpy.context.view_layer.update()


def setup_preview_lighting(preset, model_height_px):
    """World-space three-point rig for a front view, plus a soft ambient world.

    The preset's board lamps are parented to the camera and sit behind it for a front view, so the
    preview carries its own rig. Positions/sizes are fractions of the rendered model height and the
    energy scales with its square, which keeps one rig valid for a Locust and an Atlas.
    """
    preview = preset["preview"]

    world = bpy.data.worlds.new("preview-world")
    world.use_nodes = True
    background = world.node_tree.nodes["Background"]
    background.inputs["Color"].default_value = (*hex_to_rgb(preview["ambient"]["color"]), 1.0)
    background.inputs["Strength"].default_value = float(preview["ambient"]["strength"])
    bpy.context.scene.world = world

    centre_z = model_height_px / 2.0
    for spec in preview["lights"]:
        light_data = bpy.data.lights.new(f"preview-light-{spec['name']}", type="AREA")
        light_data.color = hex_to_rgb(spec["color"])
        light_data.size = float(spec["size"]) * model_height_px
        light_data.energy = float(spec["intensity"]) * model_height_px * model_height_px

        light = bpy.data.objects.new(f"preview-light-{spec['name']}", light_data)
        bpy.context.scene.collection.objects.link(light)

        x, y, z = spec["position"]
        light.location = Vector((x * model_height_px, y * model_height_px,
                                 centre_z + z * model_height_px))
        direction = Vector((0.0, 0.0, centre_z)) - light.location
        light.rotation_euler = direction.to_track_quat("-Z", "Y").to_euler()


def setup_lighting(preset, camera):
    """Camera-parented lamp rig, uniform world light, or none at all (emissive flat look)."""
    mode = preset["lighting"]["mode"]
    if mode == "ambient":
        setup_world(preset["lighting"])
    elif mode == "lights":
        add_lights(preset, camera)


def setup_world(lighting):
    """Uniform environment light: no cast shadows, no directional shading, soft occlusion in creases.

    This is the "flat" experiment - the sprite is the silhouette plus the Freestyle outline, with only
    ambient occlusion providing any tonal variation.
    """
    world = bpy.data.worlds.new("board-world")
    world.use_nodes = True
    background = world.node_tree.nodes["Background"]
    background.inputs["Color"].default_value = (*hex_to_rgb(lighting["color"]), 1.0)
    background.inputs["Strength"].default_value = float(lighting["strength"])
    bpy.context.scene.world = world


def add_lights(preset, camera):
    """Neutral-white area lamps parented to the camera, aimed at the footprint origin.

    Parenting keeps the rig identical for every mech and frame. Positions and sizes are in pixel
    space (1 unit == 1 px), so the preset numbers describe the rig directly.

    The lights are children of the camera, so their `location` is camera-local while the model sits at
    the *world* origin - which is not the camera-local origin. The aim target therefore has to be the
    world origin transformed into camera space.
    """
    bpy.context.view_layer.update()
    target = camera.matrix_world.inverted() @ Vector((0.0, 0.0, 0.0))

    for index, spec in enumerate(preset["lights"]):
        light_data = bpy.data.lights.new(f"light-{index}", type=spec["type"].upper())
        light_data.color = hex_to_rgb(spec["color"])
        light_data.energy = spec["intensity"]
        if hasattr(light_data, "size"):
            light_data.size = spec["size"]

        light = bpy.data.objects.new(f"light-{index}", light_data)
        bpy.context.scene.collection.objects.link(light)
        light.parent = camera
        light.location = Vector(spec["position"])

        direction = target - light.location
        light.rotation_euler = direction.to_track_quat("-Z", "Y").to_euler()


def override_materials(objects, mode="lights"):
    """Replace every imported material with the flat `board-look` shader.

    Imported albedo, normal and mask maps are discarded on purpose: the sprite must be a
    luminance-only grey ramp so the runtime owner tint composites cleanly.

    In `flat` lighting mode the shader is emissive instead of diffuse, so the surface renders as one
    constant value - no shading and no occlusion at all, only the Freestyle outline.
    """
    material = bpy.data.materials.new(BOARD_LOOK_MATERIAL)
    material.use_nodes = True
    nodes = material.node_tree.nodes
    for node in list(nodes):
        if node.type != "OUTPUT_MATERIAL":
            nodes.remove(node)
    output = next(node for node in nodes if node.type == "OUTPUT_MATERIAL")

    if mode == "flat":
        shader = nodes.new("ShaderNodeEmission")
        shader.inputs["Color"].default_value = (0.80, 0.80, 0.80, 1.0)
        shader.inputs["Strength"].default_value = 1.0
        material.node_tree.links.new(shader.outputs["Emission"], output.inputs["Surface"])
    else:
        shader = nodes.new("ShaderNodeBsdfPrincipled")
        material.node_tree.links.new(shader.outputs["BSDF"], output.inputs["Surface"])

        shader.inputs["Base Color"].default_value = (0.90, 0.90, 0.90, 1.0)
        shader.inputs["Roughness"].default_value = 0.45
        shader.inputs["Metallic"].default_value = 0.0
        # Blender 4+/5 renamed "Specular"; keep the highlight low so creases read, not glints.
        for name in ("Specular IOR Level", "Specular"):
            if name in shader.inputs:
                shader.inputs[name].default_value = 0.25
                break

    material.diffuse_color = (0.90, 0.90, 0.90, 1.0)

    for obj in _mesh_objects(objects):
        obj.data.materials.clear()
        obj.data.materials.append(material)


def setup_freestyle(preset):
    """Silhouette plus crease outline - the replacement for the current hand-drawn line art."""
    outline = preset["styling"]["outline"]
    scene = bpy.context.scene
    if not outline["enabled"]:
        scene.render.use_freestyle = False
        return

    scene.render.use_freestyle = True
    scene.render.line_thickness_mode = "ABSOLUTE"
    scene.render.line_thickness = float(outline["width"])

    settings = bpy.context.view_layer.freestyle_settings
    settings.crease_angle = math.radians(120.0)
    line_set = settings.linesets[0] if settings.linesets else settings.linesets.new("board-outline")
    line_set.select_silhouette = True
    line_set.select_border = True
    line_set.select_crease = bool(outline.get("crease", True))
    line_set.select_contour = False
    line_set.select_external_contour = False
    line_set.select_material_boundary = False
    line_set.select_ridge_valley = False
    line_set.select_suggestive_contour = False

    line_style = line_set.linestyle
    if line_style is None:
        line_style = bpy.data.linestyles.new("board-outline")
        line_set.linestyle = line_style
    line_style.color = hex_to_rgb(outline["color"])
    # RenderSettings.line_thickness is the base thickness and LineStyle.thickness multiplies it, so
    # only the base carries the preset value - scaling both would square it under --supersample.
    line_style.thickness = 1.0


def load_part_palette(path):
    """Load and validate the canonical bone -> part table (``tools/blender/part-palette.json``).

    The table is data, not code: a new chassis with different bone names is a JSON edit, and the same
    palette is written into ``unit-parts.json`` for the runtime.
    """
    import json

    with open(path, encoding="utf-8") as handle:
        document = json.load(handle)

    parts = document.get("parts") or []
    if not parts:
        raise ValueError(f"{path}: no parts defined")

    by_name = {}
    for part in parts:
        name = part.get("name")
        part_id = part.get("id")
        bones = part.get("bones") or []
        if not name or not isinstance(part_id, int) or not 0 < part_id < 256:
            raise ValueError(f"{path}: every part needs a name and a 1..255 id")
        if part_id in {entry["id"] for entry in by_name.values()}:
            raise ValueError(f"{path}: duplicate part id {part_id}")
        if not bones:
            raise ValueError(f"{path}: part '{name}' has no bone patterns")
        by_name[name] = {"id": part_id, "bones": bones}

    required = document.get("required") or ["LeftArm", "RightArm", "LeftLeg", "RightLeg"]
    missing = [name for name in required if name not in by_name]
    if missing:
        raise ValueError(f"{path}: missing required part(s) {', '.join(missing)}")

    return {"parts": by_name, "required": required}


def _part_id_for_bone(bone_name, palette):
    """The part id for a bone, or 0 when it belongs to no part (head, cockpit, unmapped).

    Patterns are globs (``fnmatch``), so ``Toe*_Left*`` covers every MW5 toe/talon variant without
    enumerating skeleton-specific names.
    """
    import fnmatch

    name = bone_name.lower()
    for part in palette["parts"].values():
        for pattern in part["bones"]:
            if fnmatch.fnmatchcase(name, pattern.lower()):
                return part["id"]
    return 0


def _flat_part_material(material_name, part_id):
    """An unlit emission material whose rendered sRGB red channel is exactly ``part_id``.

    ``hex_to_rgb`` turns the sRGB byte into linear space and the preset's ``Standard`` view transform
    encodes it back, so the ID pass is a flat, exact colour with no lighting, anti-aliasing or outline.
    """
    material = bpy.data.materials.new(material_name)
    material.use_nodes = True
    nodes = material.node_tree.nodes
    for node in list(nodes):
        if node.type != "OUTPUT_MATERIAL":
            nodes.remove(node)
    output = next(node for node in nodes if node.type == "OUTPUT_MATERIAL")
    shader = nodes.new("ShaderNodeEmission")
    shader.inputs["Color"].default_value = (*hex_to_rgb(f"#{part_id:02x}0000"), 1.0)
    shader.inputs["Strength"].default_value = 1.0
    material.node_tree.links.new(shader.outputs["Emission"], output.inputs["Surface"])
    material.diffuse_color = (part_id / 255.0, 0.0, 0.0, 1.0)
    return material


def _point_in_triangle(px, py, a, b, c):
    """2D point-in-triangle test (sign of the three edge cross products)."""
    def cross(origin, first, second):
        return (first[0] - origin[0]) * (second[1] - origin[1]) \
               - (first[1] - origin[1]) * (second[0] - origin[0])

    d1 = cross(a, b, (px, py))
    d2 = cross(b, c, (px, py))
    d3 = cross(c, a, (px, py))
    has_negative = d1 < 0 or d2 < 0 or d3 < 0
    has_positive = d1 > 0 or d2 > 0 or d3 > 0
    return not (has_negative and has_positive)


def _restrict_arms_to_outside_torso(face_records, torso_ids, arm_ids):
    """Reclassify arm faces that project inside the torso silhouette as torso.

    A shoulder cap is physically part of the arm mesh but reads as torso from the board camera; keeping
    it in the arm id makes the erased limb swallow a torso-sized bite. The rule is geometric and general:
    an arm face belongs to the arm only when most of its projected vertices are *outside* the torso
    silhouette; otherwise it inherits the torso id under it. The torso footprint is rasterised once
    from the torso-classified faces in the same bind pose.
    """
    from collections import Counter

    if not torso_ids or not arm_ids:
        return []

    xs = []
    ys = []
    for record in face_records:
        for x, y in record["points"]:
            xs.append(x)
            ys.append(y)
    if not xs:
        return []

    cell = 1.0
    min_x = min(xs) - cell
    min_y = min(ys) - cell
    extent = max(max(xs) - min_x, max(ys) - min_y)
    # A 160-cell silhouette is plenty for a shoulder test; a per-pixel grid makes the raster pass
    # dominate a model's render time for no accuracy a 2-3 px arm cut can see.
    cell = max(1.0, extent / 160.0)
    width = int(math.ceil((max(xs) - min_x) / cell)) + 1
    height = int(math.ceil((max(ys) - min_y) / cell)) + 1
    while width * height > 2_000_000:
        cell *= 2.0
        width = int(math.ceil((max(xs) - min_x) / cell)) + 1
        height = int(math.ceil((max(ys) - min_y) / cell)) + 1

    occupancy = [0] * (width * height)

    def _index(px, py):
        ix = int((px - min_x) / cell)
        iy = int((py - min_y) / cell)
        if ix < 0 or iy < 0 or ix >= width or iy >= height:
            return -1
        return iy * width + ix

    def _id_at(px, py):
        index = _index(px, py)
        return occupancy[index] if index >= 0 else 0

    def _rasterise_triangle(a, b, c, part_id):
        min_tx = min(a[0], b[0], c[0])
        max_tx = max(a[0], b[0], c[0])
        min_ty = min(a[1], b[1], c[1])
        max_ty = max(a[1], b[1], c[1])
        start_x = max(0, int((min_tx - min_x) / cell))
        end_x = min(width - 1, int((max_tx - min_x) / cell) + 1)
        start_y = max(0, int((min_ty - min_y) / cell))
        end_y = min(height - 1, int((max_ty - min_y) / cell) + 1)
        for iy in range(start_y, end_y + 1):
            py = min_y + (iy + 0.5) * cell
            for ix in range(start_x, end_x + 1):
                px = min_x + (ix + 0.5) * cell
                if _point_in_triangle(px, py, a, b, c):
                    occupancy[iy * width + ix] = part_id

    for record in face_records:
        if record["part_id"] not in torso_ids:
            continue
        points = record["points"]
        for index in range(1, len(points) - 1):
            _rasterise_triangle(points[0], points[index], points[index + 1], record["part_id"])

    reclassified = []
    for record in face_records:
        if record["part_id"] not in arm_ids:
            continue
        points = record["points"]
        if not points:
            continue
        samples = list(points)
        if len(points) >= 3:
            samples.append((sum(point[0] for point in points) / len(points),
                            sum(point[1] for point in points) / len(points)))

        hits = Counter(part_id for part_id in (_id_at(x, y) for x, y in samples) if part_id)
        if not hits or sum(hits.values()) < (len(samples) + 1) // 2:
            continue

        torso_id = min(hits.items(), key=lambda item: (-item[1], item[0]))[0]
        reclassified.append((record, record["part_id"], torso_id))
        record["part_id"] = torso_id

    return reclassified


def setup_part_materials(objects, palette):
    """Classify every face by its dominant vertex group and give it that part's flat id material.

    Attachments are skinned rigidly to their mount joint (one bone at 100 %), so the same rule places
    a forearm weapon with the arm and a torso hardpoint with the torso. Arm faces that project inside
    the torso silhouette are then reclassified as torso, so erasing an arm never removes shoulder
    pixels that read as part of the body. Returns per-part face counts and the vertex groups that
    matched no part, so an incomplete classification is visible in the report.
    """
    from collections import Counter

    stats = Counter()
    unmapped_groups = set()
    face_records = []
    palette_ids = sorted({part["id"] for part in palette["parts"].values()} | {0})

    for obj in _mesh_objects(objects):
        mesh = obj.data
        group_ids = {group.index: group.name for group in obj.vertex_groups}

        # Dominant vertex group per vertex. Unweighted vertices carry no part and stay 0.
        vertex_part = [0] * len(mesh.vertices)
        for vertex in mesh.vertices:
            best_id = 0
            best_weight = 0.0
            for assignment in vertex.groups:
                if assignment.weight > best_weight:
                    best_weight = assignment.weight
                    part_id = _part_id_for_bone(group_ids.get(assignment.group, ""), palette)
                    best_id = part_id
                    if part_id == 0 and group_ids.get(assignment.group):
                        unmapped_groups.add(group_ids[assignment.group])
            vertex_part[vertex.index] = best_id

        # Every mesh gets a slot for every id so the outside-torso pass can reassign a face without
        # adding a material after the fact.
        mesh.materials.clear()
        slot_for_part = {}
        for slot, part_id in enumerate(palette_ids):
            mesh.materials.append(_flat_part_material(f"part-{part_id}", part_id))
            slot_for_part[part_id] = slot

        matrix = obj.matrix_world
        world_points = [(matrix @ vertex.co).to_2d().to_tuple() for vertex in mesh.vertices]
        for polygon in mesh.polygons:
            votes = Counter(vertex_part[index] for index in polygon.vertices)
            # Majority of the face's vertices; a tie keeps the lowest id so the output is deterministic.
            part_id = min(votes.items(), key=lambda item: (-item[1], item[0]))[0]
            polygon.material_index = slot_for_part[part_id]
            stats[part_id] += 1

            face_records.append({
                "polygon": polygon,
                "slots": slot_for_part,
                "part_id": part_id,
                "points": [world_points[vertex_index] for vertex_index in polygon.vertices],
            })

    torso_ids = {part["id"] for name, part in palette["parts"].items()
                 if name in ("LeftTorso", "CenterTorso", "RightTorso")}
    arm_ids = {part["id"] for name, part in palette["parts"].items()
               if name in ("LeftArm", "RightArm")}
    for record, old_id, new_id in _restrict_arms_to_outside_torso(face_records, torso_ids, arm_ids):
        record["polygon"].material_index = record["slots"][new_id]
        stats[old_id] -= 1
        stats[new_id] += 1

    return dict(stats), sorted(unmapped_groups)


def setup_mask_render(preset):
    """Flat ID pass settings: one sample, no filter, no denoise, no Freestyle, transparent background.

    The mask must be a per-pixel part id *of the visible surface*, so it reuses the beauty run's
    camera, frame schedule and --fit cell; only the shading is replaced. Anti-aliasing would blend ids,
    hence the 0.01 px box filter.

    Returns the pixel-filter settings that were in effect before the mask override so the caller can
    restore them for the beauty pass (setup_render's ``pixel_filter`` argument).
    """
    output = preset["output"]
    scene = bpy.context.scene

    beauty_pixel_filter = (
        getattr(scene.cycles, "pixel_filter_type", None),
        scene.cycles.filter_width,
    )

    scene.render.use_freestyle = False
    scene.render.use_motion_blur = False
    scene.render.film_transparent = True
    scene.render.engine = "CYCLES"
    scene.cycles.device = "CPU"
    scene.cycles.samples = 1
    scene.cycles.use_adaptive_sampling = False
    scene.cycles.use_denoising = False
    scene.cycles.max_bounces = 0
    scene.cycles.diffuse_bounces = 0
    scene.cycles.glossy_bounces = 0
    scene.cycles.transmission_bounces = 0
    scene.cycles.transparent_max_bounces = 0
    scene.cycles.seed = 0
    scene.cycles.use_animated_seed = False
    if hasattr(scene.cycles, "pixel_filter_type"):
        scene.cycles.pixel_filter_type = "BOX"
    scene.cycles.filter_width = 0.01

    scene.render.resolution_x = int(output["cellWidth"])
    scene.render.resolution_y = int(output["cellHeight"])
    scene.render.resolution_percentage = 100
    scene.render.pixel_aspect_x = 1.0
    scene.render.pixel_aspect_y = 1.0

    scene.display_settings.display_device = "sRGB"
    scene.view_settings.view_transform = "Standard"
    scene.view_settings.look = "None"
    scene.view_settings.exposure = 0.0
    scene.view_settings.gamma = 1.0

    scene.render.image_settings.file_format = "PNG"
    scene.render.image_settings.color_mode = "RGBA"
    scene.render.image_settings.color_depth = "8"
    scene.render.image_settings.compression = 15

    return beauty_pixel_filter


def setup_render(preset, engine=None, samples=None, device=None, threads=4, pixel_filter=None):
    """Pin every render setting that would otherwise vary between machines.

    ``pixel_filter`` is the ``(pixel_filter_type, filter_width)`` tuple captured by
    :func:`setup_mask_render` before it switched to the flat ID pass; restoring it keeps the beauty
    frames on the filter the scene had before the mask branch.
    """
    output = preset["output"]
    engine_spec = preset["engine"]
    requested = engine or engine_spec["name"]
    scene = bpy.context.scene

    if requested == "eevee":
        try:
            scene.render.engine = "BLENDER_EEVEE_NEXT"
        except TypeError:
            scene.render.engine = "BLENDER_EEVEE"
    else:
        scene.render.engine = "CYCLES"
        scene.cycles.device = "GPU" if (device or engine_spec["device"]) == "gpu" else "CPU"
        scene.cycles.samples = int(samples or engine_spec["samples"])
        scene.cycles.use_adaptive_sampling = False
        scene.cycles.use_denoising = engine_spec["denoise"] != "none"
        if scene.cycles.use_denoising:
            scene.cycles.denoiser = "OPENIMAGEDENOISE"
        scene.cycles.seed = 0
        scene.cycles.use_animated_seed = False
        scene.cycles.max_bounces = 2
        scene.cycles.diffuse_bounces = 2
        scene.cycles.glossy_bounces = 1
        scene.cycles.transmission_bounces = 0
        scene.cycles.transparent_max_bounces = 2

    if pixel_filter is not None:
        filter_type, filter_width = pixel_filter
        if filter_type is not None and hasattr(scene.cycles, "pixel_filter_type"):
            scene.cycles.pixel_filter_type = filter_type
        scene.cycles.filter_width = filter_width

    scene.render.threads_mode = "FIXED"
    scene.render.threads = threads
    scene.render.use_persistent_data = False
    scene.render.use_motion_blur = False

    scene.render.resolution_x = int(output["cellWidth"])
    scene.render.resolution_y = int(output["cellHeight"])
    scene.render.resolution_percentage = 100
    scene.render.pixel_aspect_x = 1.0
    scene.render.pixel_aspect_y = 1.0

    scene.render.film_transparent = output["background"] == "transparent"

    scene.display_settings.display_device = "sRGB"
    scene.view_settings.view_transform = output["viewTransform"]
    scene.view_settings.look = "None"
    scene.view_settings.exposure = 0.0
    scene.view_settings.gamma = 1.0

    scene.render.image_settings.file_format = "PNG"
    scene.render.image_settings.color_mode = "RGBA"
    scene.render.image_settings.color_depth = "8"
    scene.render.image_settings.compression = 15

    scene.frame_start = 1
    scene.frame_end = 1
    scene.frame_set(1)

    bpy.context.view_layer.update()
