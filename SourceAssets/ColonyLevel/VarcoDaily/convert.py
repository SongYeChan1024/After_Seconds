"""Convert VARCO daily-life GLBs (Duffel, WashCaddy, MeterCase) to metric Unity FBXs.

blender -b --factory-startup --python convert.py -- [ITEM ...]
Reads   Raw/<Item>/<Item>.glb  (VARCO_DAILY_DIR also accepts a download folder with <Item>/result.glb)
Writes  Assets/Afrer_Seconds/05.Model/Props/VarcoDaily/<Item>.fbx + <Item>_Albedo/_Normal/_MetallicGloss.png
        SourceAssets/ColonyLevel/VarcoDaily/review/<Item>_A.jpg, _B.jpg, <Item>.json
"""
import json
import math
import os
import sys
from pathlib import Path

import bmesh
import bpy
import numpy as np
from mathutils import Matrix, Vector

SOURCE = Path(__file__).resolve().parent
PROJECT = SOURCE.parents[2]
UNITY_OUT = Path(os.environ.get("VARCO_UNITY_OUT", PROJECT / "Unity/After_Seconds_Build_V0.01/Assets/Afrer_Seconds/05.Model/Props/VarcoDaily"))
REVIEW = Path(os.environ.get("VARCO_REVIEW", SOURCE / "review"))
RAW = Path(os.environ.get("VARCO_DAILY_DIR", SOURCE / "Raw"))

# Longest horizontal length in metres and triangle window.
SPECS = {"Duffel": 0.58, "WashCaddy": 0.36, "MeterCase": 0.44}
TRI_MIN, TRI_MAX, TRI_TARGET = 800, 2200, 2000
TEX = 1024
PRE_WELD = False  # weld UV seams before decimation (better for some organic shapes)


def mesh_points(mesh):
    co = np.empty(len(mesh.vertices) * 3)
    mesh.vertices.foreach_get("co", co)
    return co.reshape(-1, 3)


def triangles(mesh):
    mesh.calc_loop_triangles()
    return len(mesh.loop_triangles)


def clean(obj, weld):
    bm = bmesh.new()
    bm.from_mesh(obj.data)
    bmesh.ops.remove_doubles(bm, verts=bm.verts[:], dist=weld)
    bmesh.ops.triangulate(bm, faces=bm.faces[:])
    bmesh.ops.dissolve_degenerate(bm, edges=bm.edges[:], dist=weld * .1)
    loose = [v for v in bm.verts if not v.link_faces]
    if loose:
        bmesh.ops.delete(bm, geom=loose, context="VERTS")
    bm.normal_update()
    bm.to_mesh(obj.data)
    bm.free()


def image_from(socket):
    if not socket.is_linked:
        return None
    node = socket.links[0].from_node
    if node.type == "NORMAL_MAP":
        return image_from(node.inputs["Color"])
    if node.type in {"SEPARATE_COLOR", "SEPRGB", "SEPARATE_RGB"}:
        return image_from(node.inputs[0])
    return node.image if node.type == "TEX_IMAGE" else None


def pixels(image):
    """RGBA float array (h, w, 4) resized to TEX x TEX."""
    copy = image.copy()
    if copy.size[0] != TEX or copy.size[1] != TEX:
        copy.scale(TEX, TEX)
    arr = np.empty(TEX * TEX * 4, dtype=np.float32)
    copy.pixels.foreach_get(arr)
    bpy.data.images.remove(copy)
    return arr.reshape(TEX, TEX, 4)


def save_png(arr, path, non_color):
    img = bpy.data.images.new(path.stem, TEX, TEX, alpha=True, float_buffer=False)
    if non_color:
        img.colorspace_settings.name = "Non-Color"
    img.pixels.foreach_set(arr.astype(np.float32).ravel())
    img.filepath_raw = str(path)
    img.file_format = "PNG"
    img.save()
    bpy.data.images.remove(img)


def export_textures(obj, name):
    mats = [m for m in obj.data.materials if m]
    if len(mats) != 1:
        raise ValueError(f"{name}: expected one VARCO material, found {len(mats)}; atlas bake needed")
    mat = mats[0]
    mat.name = name
    bsdf = next(n for n in mat.node_tree.nodes if n.type == "BSDF_PRINCIPLED")
    out = {}
    albedo = image_from(bsdf.inputs["Base Color"])
    if albedo is None:
        raise ValueError(f"{name}: no baked albedo texture")
    save_png(pixels(albedo), UNITY_OUT / f"{name}_Albedo.png", False)
    out["Albedo"] = f"{name}_Albedo.png"
    normal = image_from(bsdf.inputs["Normal"])
    if normal is not None:
        normal.colorspace_settings.name = "Non-Color"
        save_png(pixels(normal), UNITY_OUT / f"{name}_Normal.png", True)
        out["Normal"] = f"{name}_Normal.png"
    # glTF metallicRoughness: G = roughness, B = metallic. Unity metallic map: R = metallic, A = smoothness.
    orm = image_from(bsdf.inputs["Roughness"]) or image_from(bsdf.inputs["Metallic"])
    if orm is not None:
        orm.colorspace_settings.name = "Non-Color"
        src = pixels(orm)
        packed = np.zeros_like(src)
        packed[..., 0] = src[..., 2] if bsdf.inputs["Metallic"].is_linked else bsdf.inputs["Metallic"].default_value
        packed[..., 3] = 1.0 - src[..., 1]
        save_png(packed, UNITY_OUT / f"{name}_MetallicGloss.png", True)
        out["MetallicGloss"] = f"{name}_MetallicGloss.png"
    out["roughnessDefault"] = bsdf.inputs["Roughness"].default_value
    out["metallicDefault"] = bsdf.inputs["Metallic"].default_value
    return out


def orient_and_scale(obj, length):
    """Long horizontal axis to X, scale that to `length`, pivot at bottom centre."""
    mesh = obj.data
    pts = mesh_points(mesh)
    # Smallest plan bounding box: PCA picked a diagonal on the duffel because its strap handles spread sideways.
    flat = pts[:, :2]
    def area(a):
        c, s = math.cos(a), math.sin(a)
        x = flat[:, 0] * c - flat[:, 1] * s
        y = flat[:, 0] * s + flat[:, 1] * c
        return (x.max() - x.min()) * (y.max() - y.min())
    angle = min((math.radians(d * .5) for d in range(180)), key=area)
    angle = (angle + math.pi / 4) % (math.pi / 2) - math.pi / 4
    # Snap near-axis results so authored boxes stay square to the grid.
    snapped = round(angle / (math.pi / 2)) * (math.pi / 2)
    if abs(angle - snapped) < math.radians(4):
        angle = snapped
    mesh.transform(Matrix.Rotation(angle, 4, "Z"))
    pts = mesh_points(mesh)
    low, high = pts.min(axis=0), pts.max(axis=0)
    if high[1] - low[1] > high[0] - low[0]:
        mesh.transform(Matrix.Rotation(math.pi / 2, 4, "Z"))
        pts = mesh_points(mesh)
        low, high = pts.min(axis=0), pts.max(axis=0)
    factor = length / (high[0] - low[0])
    origin = Vector(((low[0] + high[0]) / 2, (low[1] + high[1]) / 2, low[2]))
    mesh.transform(Matrix.Scale(factor, 4) @ Matrix.Translation(-origin))
    mesh.update()
    return math.degrees(angle)


def take_views(obj, name):
    scene = bpy.context.scene
    scene.render.engine = "CYCLES"
    scene.cycles.device = "CPU"
    scene.cycles.samples = 8
    scene.cycles.use_denoising = True
    scene.render.resolution_x, scene.render.resolution_y = 480, 400
    scene.render.image_settings.file_format = "JPEG"
    world = bpy.data.worlds.new("Review")
    scene.world = world
    world.use_nodes = True
    bg = world.node_tree.nodes["Background"]
    bg.inputs["Color"].default_value = (.35, .38, .42, 1)
    bg.inputs["Strength"].default_value = .9
    dims = obj.dimensions
    span = max(dims)
    center = Vector((0, 0, dims.z / 2))
    for offset, energy in [((2, -3, 4), 150), ((-3, 2, 2), 110), ((0, 2, -2), 50)]:
        light = bpy.data.lights.new("Softbox", "AREA")
        light.energy = energy * span * span
        light.size = 2.5 * span
        lamp = bpy.data.objects.new("Softbox", light)
        scene.collection.objects.link(lamp)
        lamp.location = center + Vector(offset) * span
        lamp.rotation_euler = (center - lamp.location).to_track_quat("-Z", "Y").to_euler()
    cam_data = bpy.data.cameras.new("Review")
    cam_data.type = "ORTHO"
    cam_data.ortho_scale = span * 1.35
    cam = bpy.data.objects.new("Review", cam_data)
    scene.collection.objects.link(cam)
    scene.camera = cam
    views = []
    for tag, direction in [("A", (1.0, -1.4, .8)), ("B", (-1.0, 1.4, .9)), ("Top", (0.001, 0, 1))]:
        cam.location = center + Vector(direction).normalized() * span * 3
        cam.rotation_euler = (center - cam.location).to_track_quat("-Z", "Y").to_euler()
        scene.render.filepath = str(REVIEW / f"{name}_{tag}.jpg")
        bpy.ops.render.render(write_still=True)
        views.append(scene.render.filepath)
    return views


def convert(name):
    glb = RAW / name / f"{name}.glb"
    if not glb.exists():
        glb = RAW / name / "result.glb"
    if not glb.exists():
        raise FileNotFoundError(glb)
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.gltf(filepath=str(glb))
    meshes = [o for o in bpy.context.scene.objects if o.type == "MESH"]
    bpy.ops.object.select_all(action="DESELECT")
    for o in meshes:
        o.select_set(True)
    obj = meshes[0]
    bpy.context.view_layer.objects.active = obj
    if len(meshes) > 1:
        bpy.ops.object.join()
    world = obj.matrix_world.copy()
    obj.parent = None
    obj.matrix_world = world
    bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)
    for o in list(bpy.context.scene.objects):
        if o is not obj:
            bpy.data.objects.remove(o, do_unlink=True)
    obj.name = obj.data.name = name
    source_tris = triangles(obj.data)
    # Decimate before welding by default: UV-seam splits keep the collapse from folding thin walls (WashCaddy broke when welded first).
    if PRE_WELD:
        clean(obj, 1e-6 * max(obj.dimensions))
    for _ in range(8):
        count = triangles(obj.data)
        if count <= TRI_MAX:
            break
        mod = obj.modifiers.new("Budget", "DECIMATE")
        mod.ratio = max(.5, TRI_TARGET / count)
        mod.use_collapse_triangulate = True
        bpy.ops.object.modifier_apply(modifier=mod.name)
        clean(obj, 1e-7 * max(obj.dimensions))
    turn = orient_and_scale(obj, SPECS[name])
    bpy.context.view_layer.update()
    tris = triangles(obj.data)
    if not obj.data.uv_layers.active:
        raise ValueError(f"{name}: no UVs")
    textures = export_textures(obj, name)
    bpy.ops.export_scene.fbx(filepath=str(UNITY_OUT / f"{name}.fbx"), use_selection=True, object_types={"MESH"},
                             axis_forward="-Z", axis_up="Y", apply_unit_scale=True, bake_space_transform=True,
                             bake_anim=False, add_leaf_bones=False, mesh_smooth_type="FACE", path_mode="STRIP")
    views = take_views(obj, name)
    d = obj.dimensions
    report = dict(id=name, source=f"Raw/{name}/{name}.glb", sourceTriangles=source_tris, triangles=tris,
                  inWindow=TRI_MIN <= tris <= TRI_MAX, vertices=len(obj.data.vertices),
                  dimensionsMetres=dict(length=round(d.x, 4), depth=round(d.y, 4), height=round(d.z, 4)),
                  yawAppliedDegrees=round(turn, 2), pivot="bottom centre", textures=textures,
                  fbx=f"{name}.fbx", views=[Path(view).name for view in views])
    (REVIEW / f"{name}.json").write_text(json.dumps(report, indent=2), encoding="utf-8")
    print("VARCO_READY", name, tris, report["dimensionsMetres"], flush=True)
    return report


if __name__ == "__main__":
    args = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    UNITY_OUT.mkdir(parents=True, exist_ok=True)
    REVIEW.mkdir(parents=True, exist_ok=True)
    failed = []
    for item in args or list(SPECS):
        try:
            convert(item)
        except Exception as error:  # report every item, then fail the run
            failed.append(item)
            print("VARCO_FAILED", item, repr(error), flush=True)
    sys.exit(1 if failed else 0)
