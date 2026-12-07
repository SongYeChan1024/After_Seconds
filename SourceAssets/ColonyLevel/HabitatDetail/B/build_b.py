# HabitatDetail B: H05-H08 interior walls + VARCO prop reconstructions.
# Run: blender -b --factory-startup --python build_b.py
# Coordinates in room specs are Unity room-local metres (x right, y up, z forward).
# Blender authoring frame = (bx, by, bz) = (-ux, -uz, uy); this matches the project's FBX export
# settings (forward -Z, up Y, bake_space_transform) so Unity sees the original Unity coordinates.
import bpy, bmesh, math, json, csv
from pathlib import Path
import tempfile
from mathutils import Vector, Matrix

REPO = Path(__file__).resolve().parents[4]
UNITY = REPO / "Unity/After_Seconds_Build_V0.01"
OUT = UNITY / "Assets/Afrer_Seconds/05.Model/Environment/Colony/HabitatDetail/B"
SRC = REPO / "SourceAssets/ColonyLevel/HabitatDetail/B"
WORK = Path(tempfile.gettempdir()) / "AS-Habitat-Detail-20261207" / "work"
SHOTS = Path(tempfile.gettempdir()) / "AS-Habitat-Detail-20261207" / "Screenshots"
PROPS = UNITY / "Assets/Afrer_Seconds/05.Model/Props"
for p in (OUT, SRC, SHOTS): p.mkdir(parents=True, exist_ok=True)

# Material slot name -> viewport colour, (roughness, metallic). Unity Apply maps names to project materials.
MATS = {
    "HD_WallPaint": ((0.62, 0.64, 0.60), 0.85, 0.0), "HD_WallTile": ((0.80, 0.82, 0.80), 0.25, 0.0),
    "HD_Base": ((0.05, 0.05, 0.05), 0.9, 0.0), "HD_Trim": ((0.70, 0.70, 0.72), 0.3, 1.0),
    "HD_Frame": ((0.30, 0.32, 0.34), 0.45, 0.8), "HD_Glass": ((0.6, 0.75, 0.8), 0.05, 0.0),
    "HD_Dark": ((0.08, 0.08, 0.09), 0.6, 0.2), "HD_Safety": ((0.85, 0.55, 0.05), 0.5, 0.0),
    "HD_Canvas": ((0.30, 0.32, 0.24), 0.95, 0.0), "HD_Webbing": ((0.35, 0.28, 0.17), 0.9, 0.0),
    "HD_Linen": ((0.85, 0.83, 0.78), 0.95, 0.0), "HD_Enamel": ((0.80, 0.86, 0.82), 0.25, 0.0),
    "HD_Teal": ((0.20, 0.45, 0.45), 0.35, 0.0), "HD_Cloth": ((0.30, 0.36, 0.42), 0.95, 0.0),
    "HD_CaseOchre": ((0.72, 0.50, 0.18), 0.45, 0.0), "HD_Rubber": ((0.04, 0.04, 0.04), 0.9, 0.0),
    "HD_Steel": ((0.72, 0.72, 0.74), 0.25, 1.0), "HD_Paper": ((0.88, 0.86, 0.80), 0.9, 0.0),
    "HD_Red": ((0.85, 0.25, 0.1), 0.4, 0.0), "HD_Brass": ((0.75, 0.6, 0.3), 0.3, 1.0),
    "HD_Cream": ((0.90, 0.85, 0.70), 0.3, 0.0),
    "HD_SoleDark": ((0.06, 0.06, 0.07), 0.85, 0.0), "HD_SlipLinen": ((0.78, 0.78, 0.74), 0.9, 0.0),
}

def mat(name):
    m = bpy.data.materials.get(name)
    if m: return m
    c, r, me = MATS[name]
    m = bpy.data.materials.new(name); m.use_nodes = True
    b = m.node_tree.nodes["Principled BSDF"]
    b.inputs["Base Color"].default_value = (*c, 1); b.inputs["Roughness"].default_value = r
    b.inputs["Metallic"].default_value = me
    m.diffuse_color = (*c, 1)
    return m

def reset():
    bpy.ops.wm.read_factory_settings(use_empty=True)

# ---------- geometry helpers (Blender frame) ----------
class Builder:
    def __init__(self, name):
        self.bm = bmesh.new(); self.name = name; self.slots = []
    def slot(self, m):
        if m not in self.slots: self.slots.append(m)
        return self.slots.index(m)
    def add_bm(self, src_bm, m, matrix=Matrix()):
        idx = self.slot(m); src_bm.transform(matrix)
        vmap = {}
        for v in src_bm.verts: vmap[v] = self.bm.verts.new(v.co)
        for f in src_bm.faces:
            try:
                nf = self.bm.faces.new([vmap[v] for v in f.verts]); nf.material_index = idx; nf.smooth = f.smooth
            except ValueError: pass
        src_bm.free()
    def box(self, lo, hi, m, bevel=0.0):
        bm = bmesh.new(); bmesh.ops.create_cube(bm, size=1.0)
        c = (Vector(lo) + Vector(hi)) / 2; s = Vector(hi) - Vector(lo)
        bmesh.ops.scale(bm, vec=s, verts=bm.verts); bmesh.ops.translate(bm, vec=c, verts=bm.verts)
        if bevel > 0:
            bmesh.ops.bevel(bm, geom=list(bm.edges), offset=min(bevel, min(s) * 0.45), segments=2, affect='EDGES', profile=0.5)
        self.add_bm(bm, m)
    def cyl(self, center, radius, depth, m, axis='Z', seg=24, r2=None, cap=True):
        bm = bmesh.new()
        bmesh.ops.create_cone(bm, cap_ends=cap, segments=seg, radius1=radius, radius2=radius if r2 is None else r2, depth=depth)
        rot = {'Z': Matrix(), 'X': Matrix.Rotation(math.pi / 2, 4, 'Y'), 'Y': Matrix.Rotation(math.pi / 2, 4, 'X')}[axis]
        self.add_bm(bm, m, Matrix.Translation(center) @ rot)
    def tube_path(self, pts, radius, m, seg=10):
        for a, b in zip(pts, pts[1:]):
            a, b = Vector(a), Vector(b); d = b - a
            bm = bmesh.new(); bmesh.ops.create_cone(bm, cap_ends=True, segments=seg, radius1=radius, radius2=radius, depth=d.length)
            q = Vector((0, 0, 1)).rotation_difference(d.normalized())
            self.add_bm(bm, m, Matrix.Translation((a + b) / 2) @ q.to_matrix().to_4x4())
            bm = bmesh.new(); bmesh.ops.create_uvsphere(bm, u_segments=seg, v_segments=6, radius=radius)
            self.add_bm(bm, m, Matrix.Translation(b))
    def finish(self, smooth_angle=None):
        bmesh.ops.remove_doubles(self.bm, verts=self.bm.verts, dist=1e-5)
        me = bpy.data.meshes.new(self.name); self.bm.to_mesh(me); self.bm.free()
        ob = bpy.data.objects.new(self.name, me); bpy.context.scene.collection.objects.link(ob)
        for m in self.slots: me.materials.append(m)
        box_uv(me)
        return ob

def box_uv(me, scale=1.0):
    bm = bmesh.new(); bm.from_mesh(me)
    uv = bm.loops.layers.uv.verify()
    for f in bm.faces:
        n = f.normal; ax = max(range(3), key=lambda i: abs(n[i]))
        a, b = [(1, 2), (0, 2), (0, 1)][ax]
        for l in f.loops: l[uv].uv = (l.vert.co[a] * scale, l.vert.co[b] * scale)
    bm.to_mesh(me); bm.free()

def U(x, y, z):  # Unity local -> Blender frame
    return (-x, -z, y)

def ubox(B, x0, x1, y0, y1, z0, z1, m):
    a = U(min(x0, x1), y0, min(z0, z1)); b = U(max(x0, x1), y1, max(z0, z1))
    B.box((min(a[0], b[0]), min(a[1], b[1]), a[2]), (max(a[0], b[0]), max(a[1], b[1]), b[2]), m)

def tris_of(ob):
    ob.data.calc_loop_triangles(); return len(ob.data.loop_triangles)

def export(objs, path):
    bpy.ops.object.select_all(action='DESELECT')
    for o in objs: o.select_set(True)
    bpy.context.view_layer.objects.active = objs[0]
    bpy.ops.export_scene.fbx(filepath=str(path), use_selection=True, object_types={'MESH'}, axis_forward='-Z', axis_up='Y',
                             apply_unit_scale=True, bake_space_transform=True, bake_anim=False, add_leaf_bones=False,
                             mesh_smooth_type='FACE', path_mode='STRIP')

# ---------- rooms ----------
def read_rooms():
    out = {}
    with open(WORK / "rooms-before.tsv", encoding="utf-8") as f:
        for r in csv.DictReader(f, delimiter="\t"):
            out[r["room"]] = [tuple(map(float, p.split(","))) for p in r["outlineLocalXZ"].split(";")]
    return out

def clip(poly, axis, c, near):
    """Outline intersections of the line (z=c if axis=='x' else x=c); returns the hit closest to 'near' along the run axis."""
    hits = []
    for (x0, z0), (x1, z1) in zip(poly, poly[1:] + poly[:1]):
        p0, q0, p1, q1 = (x0, z0, x1, z1) if axis == 'x' else (z0, x0, z1, x1)
        if (q0 - c) * (q1 - c) <= 0 and q0 != q1:
            hits.append(p0 + (c - q0) / (q1 - q0) * (p1 - p0))
    return min(hits, key=lambda h: abs(h - near))

H = 3.6; T = 0.16; DOOR_W = 1.4; DOOR_H = 2.4
# wall: (axis, c, a, b, openings, finish). a/b None = clip to dome outline. opening: (centre, width, sill, head, kind)
ROOMS = {
    "H05": [  # entry/locker hall north, two 2-bed sleeping rooms south split by a spine wall
        ('x', 1.30, None, None, [(-3.0, 1.2, 0, DOOR_H, 'door'), (3.0, 1.2, 0, DOOR_H, 'door')], 'paint'),
        ('z', 0.0, None, 1.30 + T / 2, [], 'paint'),
    ],
    "H06": [  # observer lobby north; controlled S-03 pod suite south behind glass, card pass hatch, single airlock door
        ('x', -0.79, -3.90 - T / 2, None, [(-1.484, 0.80, 0, 1.55, 'hatch'), (1.385, 2.49, 0, 3.072, 'glass')], 'tile'),
        ('z', -3.90, -1.60 - T / 2, -0.79 + T / 2, [], 'tile'),
        ('x', -1.60, None, -3.90, [(-7.6, 1.2, 0, DOOR_H, 'door')], 'tile'),
    ],
    "H07": [  # west wet corridor along showers to laundry, east toilet room, central basin wet wall
        ('z', -5.90, -6.20, 4.40, [], 'tile'),
        ('x', -1.45, 6.60 - T / 2, None, [], 'tile'),
        ('z', 6.60, -5.60, -1.45 + T / 2, [], 'tile'),
        ('x', 4.55, -3.40, 3.60, [], 'tile'),
    ],
    "H08": [  # west recovery room, central nurse corridor H01->H06, east treatment room
        ('z', -2.30, None, 4.60 + T / 2, [(-1.0, DOOR_W, 0, DOOR_H, 'door')], 'tile'),
        ('x', 4.60, None, -2.30, [], 'paint'),
        ('z', 6.40, -5.50 - T / 2, 7.00 + T / 2, [(0.6, DOOR_W, 0, DOOR_H, 'door')], 'tile'),
        ('x', -5.50, 6.40, None, [], 'paint'),
        ('x', 7.00, 6.40, None, [], 'paint'),
    ],
}

def wall(B, poly, axis, c, a, b, openings, finish, report):
    lo = a if a is not None else clip(poly, axis, c, -99) + 0.04
    hi = b if b is not None else clip(poly, axis, c, 99) - 0.04
    if a is None and b is not None: lo = clip(poly, axis, c, b - 50) + 0.04
    if b is None and a is not None: hi = clip(poly, axis, c, a + 50) - 0.04
    lo, hi = min(lo, hi), max(lo, hi)
    report.append(dict(axis=axis, c=c, start=round(lo, 3), end=round(hi, 3), length=round(hi - lo, 3), openings=[o[:2] + (o[4],) for o in openings]))
    paint, tile = mat("HD_WallPaint"), mat("HD_WallTile")
    base, trim, frame, dark, glass, safety = (mat(n) for n in ("HD_Base", "HD_Trim", "HD_Frame", "HD_Dark", "HD_Glass", "HD_Safety"))

    def piece(s0, s1, y0, y1, m, inset=0.0):  # s along run axis, thickness centred on c
        if s1 - s0 < 1e-3 or y1 - y0 < 1e-3: return
        t = T / 2 + inset
        if axis == 'x': ubox(B, s0, s1, y0, y1, c - t, c + t, m)
        else: ubox(B, c - t, c + t, y0, y1, s0, s1, m)

    ops = sorted(openings)
    cuts = [(o[0] - o[1] / 2, o[0] + o[1] / 2, o[2], o[3], o[4]) for o in ops]
    # solid core: columns between openings + spandrels above/below
    s = lo
    for (o0, o1, sill, head, kind) in cuts:
        piece(s, o0, 0, H, paint); piece(o0, o1, head, H, paint); piece(o0, o1, 0, sill, paint); s = o1
    piece(s, hi, 0, H, paint)
    # finishes on both faces: tile wainscot (1.2 m) in wet/clinical rooms, rubber skirting everywhere, steel top cap
    def faces(y0, y1, m, proud):
        s = lo
        for (o0, o1, sill, head, kind) in cuts:
            piece(s, o0 - 0.06, y0, y1, m, proud)
            if sill > y0: piece(o0, o1, y0, min(y1, sill), m, proud)
            if head < y1: piece(o0, o1, max(y0, head + 0.06), y1, m, proud)
            s = o1 + 0.06
        piece(s, hi, y0, y1, m, proud)
    if finish == 'tile': faces(0.12, 1.2, tile, 0.012)
    faces(0.0, 0.12, base, 0.018)
    piece(lo - 0.01, hi + 0.01, H, H + 0.06, trim, 0.02)
    # vertical panel joints every 1.2 m (steel battens) so long runs read as industrial panel walls
    n = int((hi - lo) / 1.2)
    for i in range(1, n + 1):
        j = lo + i * (hi - lo) / (n + 1)
        if any(o0 - 0.1 < j < o1 + 0.1 for (o0, o1, *_ ) in cuts): continue
        piece(j - 0.02, j + 0.02, 1.2 if finish == 'tile' else 0.12, H, frame, 0.008)
    # openings: steel frame (jambs + head + sill), threshold plate, sign plate, glass/hatch details
    for (o0, o1, sill, head, kind) in cuts:
        fw = 0.07
        piece(o0 - fw, o0, sill, head + fw, frame, 0.03); piece(o1, o1 + fw, sill, head + fw, frame, 0.03)
        piece(o0 - fw, o1 + fw, head, head + fw, frame, 0.03)
        if sill > 0: piece(o0 - fw, o1 + fw, sill - 0.03, sill, trim, 0.06)
        if kind == 'door':
            piece(o0, o1, 0, 0.012, dark, 0.06)  # threshold plate marks room vs corridor
            piece((o0 + o1) / 2 - 0.25, (o0 + o1) / 2 + 0.25, head + 0.15, head + 0.33, safety, 0.035)
        if kind == 'hatch':
            piece(o0, o1, head - 0.02, head, trim, 0.10)  # stainless hatch head shelf
        if kind == 'glass':
            m = (o0 + o1) / 2  # mullions around the existing observation glass, which stays in place
            piece(m - 0.03, m + 0.03, sill, head, frame, 0.02)
            piece(o0, o1, 1.05, 1.11, frame, 0.02)

SINKS_H07 = [(-0.587, 4.051), (0.813, 4.051)]  # room-local centres of '01 Basin row' and 'Basin row_Second'

def sink_supports(B):
    steel, frame = mat("HD_Trim"), mat("HD_Frame")
    wall_face = 4.55 - T / 2
    for cx, cz in SINKS_H07:
        front = cz - 0.20
        for sx in (-0.55, 0.55):  # tubular legs with floor flanges, wall brackets behind
            B.cyl(U(cx + sx, 0.40, front), 0.019, 0.80, steel, 'Z', 12)
            B.cyl(U(cx + sx, 0.006, front), 0.04, 0.012, frame, 'Z', 12)
            ubox(B, cx + sx - 0.02, cx + sx + 0.02, 0.74, 0.80, front, wall_face, frame)  # bracket arm to wet wall
            ubox(B, cx + sx - 0.04, cx + sx + 0.04, 0.66, 0.84, wall_face - 0.012, wall_face, frame)  # wall plate
        B.tube_path([U(cx - 0.55, 0.16, front), U(cx + 0.55, 0.16, front)], 0.014, steel, 10)  # foot rail
        for bx in (-0.32, 0.32):  # drain tail, P-trap, waste arm into the wall
            x = cx + bx
            B.tube_path([U(x, 0.80, cz), U(x, 0.52, cz), U(x, 0.44, cz + 0.06), U(x, 0.52, cz + 0.13), U(x, 0.56, wall_face)], 0.021, steel, 12)
            B.cyl(U(x, 0.80, cz), 0.034, 0.02, frame, 'Z', 16)  # slip nut under the bowl

def build_rooms():
    polys = read_rooms(); result = {}
    for rid, walls in ROOMS.items():
        reset(); B = Builder(f"HabitatDetailB_{rid}_Walls"); report = []
        for w in walls: wall(B, polys[rid], *w, report)
        if rid == "H07": sink_supports(B)
        ob = B.finish(); tri = tris_of(ob)
        dims = ob.dimensions; bb = [ob.matrix_world @ Vector(c) for c in ob.bound_box]
        mn = Vector((min(v[i] for v in bb) for i in range(3))); mx = Vector((max(v[i] for v in bb) for i in range(3)))
        cen = (mn + mx) / 2
        export([ob], OUT / f"HabitatDetailB_{rid}_Walls.fbx")
        bpy.ops.wm.save_as_mainfile(filepath=str(SRC / f"HabitatDetailB_{rid}_Walls.blend"))
        render_plan(rid, polys[rid], ob)
        # unity-local bounds centre, used by Apply to verify the axis conversion
        result[rid] = dict(triangles=tri, walls=report, unityBoundsCenter=[round(-cen.x, 3), round(cen.z, 3), round(-cen.y, 3)],
                           materials=[m.name for m in ob.data.materials])
        print("ROOM", rid, tri, result[rid]["unityBoundsCenter"], flush=True)
    return result

def context_boxes(rid):
    """Grey blocks for existing fixtures/doors from the anchor inventory (render only, never exported)."""
    rows = list(csv.DictReader(open(WORK / "anchors-before.tsv", encoding="utf-8"), delimiter="\t"))
    rooms = {r["room"]: r for r in csv.DictReader(open(WORK / "rooms-before.tsv", encoding="utf-8"), delimiter="\t")}
    o = list(map(float, rooms[rid]["worldOrigin"].split(",")))
    B = Builder("context"); m = mat("HD_Safety"); seen = set()
    for r in rows:
        if r["sectorGroup"] != rid or r["station"] not in ("Furnishings", "Interior rooms", "Activity islands", "Security doors", "Perimeter work bays", "Personal effects"): continue
        key = "/".join(r["hierarchy"].split("/")[:5])
        if key in seen: continue
        seen.add(key)
        c = list(map(float, r["boundsCenter"].split(","))); s = list(map(float, r["boundsSize"].split(",")))
        if s[0] * s[2] < 0.01 or s[0] > 9: continue
        x, z = c[0] - o[0], c[2] - o[2]
        ubox(B, x - s[0] / 2, x + s[0] / 2, 0, max(0.05, min(s[1], 2.5)), z - s[2] / 2, z + s[2] / 2, m)
    return B.finish()

def render_plan(rid, poly, ob):
    ctx = context_boxes(rid)
    pts = [Vector((*U(x, 0.02, z)[:2], 0.02)) for x, z in poly]
    me = bpy.data.meshes.new("floor"); me.from_pydata(pts, [], [list(range(len(pts)))])
    fl = bpy.data.objects.new("floor", me); bpy.context.scene.collection.objects.link(fl); fl.data.materials.append(mat("HD_Linen"))
    scn = bpy.context.scene; scn.render.engine = 'BLENDER_WORKBENCH'
    scn.display.shading.light = 'STUDIO'; scn.display.shading.color_type = 'MATERIAL'
    scn.display.shading.show_shadows = True; scn.display.shading.show_cavity = True
    scn.render.resolution_x, scn.render.resolution_y = 1400, 1000
    for name, loc, rot, ortho in (("plan", (0, 0, 40), (0, 0, 0), 30), ("persp", (18, -22, 16), (math.radians(58), 0, math.radians(40)), None)):
        cam = bpy.data.objects.new("cam", bpy.data.cameras.new("cam")); scn.collection.objects.link(cam)
        cam.location = loc; cam.rotation_euler = rot
        if ortho: cam.data.type = 'ORTHO'; cam.data.ortho_scale = ortho
        else: cam.data.lens = 24
        scn.camera = cam
        scn.render.filepath = str(SHOTS / f"B_{rid}_walls_{name}.png"); bpy.ops.render.render(write_still=True)
    for o in (ctx, fl): bpy.data.objects.remove(o)
    for o in [o for o in scn.objects if o.type == 'CAMERA']: bpy.data.objects.remove(o)

# ---------- VARCO props: selective hard-surface reconstruction fitted to the original bounds ----------
def duffel(B):
    canvas, web, zipm, linen = mat("HD_Canvas"), mat("HD_Webbing"), mat("HD_Rubber"), mat("HD_Linen")
    W, D, Hh = 0.58, 0.50, 0.30
    bm = bmesh.new(); bmesh.ops.create_cube(bm, size=1)
    bmesh.ops.scale(bm, vec=(W, D, Hh), verts=bm.verts); bmesh.ops.translate(bm, vec=(0, 0, Hh / 2), verts=bm.verts)
    top = [f for f in bm.faces if f.normal.z > 0.9][0]
    r = bmesh.ops.inset_region(bm, faces=[top], thickness=0.06); bmesh.ops.translate(bm, vec=(0, 0, -0.12), verts=top.verts)  # open mouth: real recess
    bmesh.ops.bevel(bm, geom=[e for e in bm.edges if e.calc_face_angle(0) > 1.2 and min(v.co.z for v in e.verts) < Hh - 0.07],
                    offset=0.07, segments=4, affect='EDGES', profile=0.6)
    for f in bm.faces: f.smooth = True
    B.add_bm(bm, canvas)
    for s in (-1, 1):  # zip tape around the mouth, end panels piping
        B.box((-W / 2 + 0.05, s * (D / 2 - 0.06) - 0.012, Hh - 0.01), (W / 2 - 0.05, s * (D / 2 - 0.06) + 0.012, Hh + 0.008), zipm)
        B.box((s * W / 2 - 0.012 * s - 0.006, -D / 2 + 0.08, 0.05), (s * W / 2 + 0.006 - 0.012 * s, D / 2 - 0.08, Hh - 0.05), web)
    for s in (-1, 1):  # two carry handles (webbing loops)
        B.tube_path([(-0.12, s * (D / 2 - 0.02), 0.16), (-0.10, s * (D / 2 + 0.03), Hh + 0.05), (0.10, s * (D / 2 + 0.03), Hh + 0.05), (0.12, s * (D / 2 - 0.02), 0.16)], 0.012, web, 8)
    B.cyl((-0.10, 0.0, Hh - 0.07), 0.07, 0.30, linen, 'Y', 16)  # rolled towels inside
    B.cyl((0.08, 0.02, Hh - 0.08), 0.065, 0.28, linen, 'Y', 16)

def wash_caddy(B):
    enamel, teal, cloth = mat("HD_Enamel"), mat("HD_Teal"), mat("HD_Cloth")
    W, D, Hh, t = 0.36, 0.25, 0.14, 0.006
    B.box((-W / 2, -D / 2, 0), (W / 2, D / 2, t), enamel, 0.004)  # floor
    for s in (-1, 1):  # true thin walls, hollow interior
        B.box((-W / 2, s * D / 2 - t / 2 - s * t / 2, 0), (W / 2, s * D / 2 + t / 2 - s * t / 2, Hh), enamel, 0.002)
        B.box((s * W / 2 - t / 2 - s * t / 2, -D / 2, 0), (s * W / 2 + t / 2 - s * t / 2, D / 2, Hh), enamel, 0.002)
    rim = [(-W / 2, -D / 2, Hh), (W / 2, -D / 2, Hh), (W / 2, D / 2, Hh), (-W / 2, D / 2, Hh), (-W / 2, -D / 2, Hh)]
    B.tube_path(rim, 0.008, teal, 8)
    B.box((-0.004, -D / 2, 0), (0.004, D / 2, 0.10), enamel)  # centre divider
    B.tube_path([(0, -0.07, 0.10), (0, -0.07, 0.29), (0, 0.07, 0.29), (0, 0.07, 0.10)], 0.012, teal, 10)  # handle arch
    B.box((0.06, -D / 2 - 0.012, 0.03), (0.15, -D / 2 - 0.004, Hh + 0.004), cloth)  # folded cloth over the rim
    B.box((0.06, -D / 2 - 0.004, Hh), (0.15, -D / 2 + 0.04, Hh + 0.01), cloth)
    B.cyl((-0.10, 0.04, 0.09), 0.045, 0.16, mat("HD_Cream"), 'Z', 16)  # bottle
    B.cyl((-0.10, 0.04, 0.18), 0.015, 0.03, teal, 'Z', 12)

def meter_case(B):
    case, foam, steel, rub, glass, paper = (mat(n) for n in ("HD_CaseOchre", "HD_Rubber", "HD_Steel", "HD_Rubber", "HD_Glass", "HD_Paper"))
    foam = mat("HD_Dark")
    W, D, Hb, t = 0.44, 0.30, 0.17, 0.008
    B.box((-W / 2, -D / 2, 0), (W / 2, D / 2, t), case, 0.004)
    for s in (-1, 1):
        B.box((-W / 2, s * D / 2 - t / 2 - s * t / 2, 0), (W / 2, s * D / 2 + t / 2 - s * t / 2, Hb), case, 0.003)
        B.box((s * W / 2 - t / 2 - s * t / 2, -D / 2, 0), (s * W / 2 + t / 2 - s * t / 2, D / 2, Hb), case, 0.003)
    B.box((-W / 2 + t, -D / 2 + t, 0.0), (W / 2 - t, D / 2 - t, Hb - 0.05), foam)  # foam bed
    B.box((-0.10, -0.06, Hb - 0.05), (0.10, 0.08, Hb - 0.01), steel, 0.004)  # meter body
    B.box((-0.085, -0.045, Hb - 0.01), (0.085, 0.065, Hb - 0.005), paper)
    B.box((-0.09, -0.05, Hb - 0.005), (0.09, 0.07, Hb - 0.002), glass)
    for x in (-0.16, 0.15): B.cyl((x, -0.05, Hb - 0.035), 0.022, 0.03, rub, 'Z', 16)  # knobs
    for x in (0.15, 0.17): B.cyl((x, 0.07, Hb - 0.045), 0.018, 0.02, steel, 'Z', 12)
    # lid hinged on the back edge, opened ~100 deg: standing up behind the base
    lid = Builder("tmp")
    lid.box((-W / 2, 0, 0), (W / 2, 0.06, D), case, 0.003); lid.box((-W / 2 + t, 0.0, t), (W / 2 - t, 0.04, D - t), foam)
    me = lid.bm; lid_bm = me
    rot = Matrix.Translation((0, D / 2 - 0.06, Hb)) @ Matrix.Rotation(math.radians(-10), 4, 'X')
    B.add_bm(lid_bm, case, rot)
    B.tube_path([(-0.07, -D / 2, 0.11), (-0.07, -D / 2 - 0.035, 0.11), (0.07, -D / 2 - 0.035, 0.11), (0.07, -D / 2, 0.11)], 0.009, rub, 8)  # handle
    for x in (-0.15, 0.15): B.box((x - 0.02, -D / 2 - 0.012, Hb - 0.04), (x + 0.02, -D / 2, Hb + 0.005), steel, 0.002)  # latches
    for sx in (-1, 1):
        for sy in (-1, 1): B.box((sx * W / 2 - 0.02, sy * D / 2 - 0.02, 0), (sx * W / 2 + 0.006 * sx + 0.02 * (sx < 0) * 0, sy * D / 2 + 0.006, 0.03), rub)

def dial_scale(B):
    enamel, base, rub, steel, glass, paper, red = (mat(n) for n in ("HD_Enamel", "HD_Dark", "HD_Rubber", "HD_Steel", "HD_Glass", "HD_Paper", "HD_Red"))
    W, D = 0.43, 0.332
    B.box((-W / 2 + 0.01, -D / 2 + 0.01, 0), (W / 2 - 0.01, D / 2 - 0.01, 0.035), base, 0.012)
    B.box((-W / 2, -D / 2, 0.035), (W / 2, D / 2 - 0.08, 0.075), enamel, 0.014)  # platform
    B.box((-0.13, D / 2 - 0.10, 0.035), (0.13, D / 2, 0.08), enamel, 0.03)  # dial head block
    B.cyl((0, D / 2 - 0.10, 0.08), 0.11, 0.018, enamel, 'Z', 32)
    B.cyl((0, D / 2 - 0.10, 0.09), 0.088, 0.006, steel, 'Z', 32)  # chrome bezel
    B.cyl((0, D / 2 - 0.10, 0.0915), 0.08, 0.002, paper, 'Z', 32)
    B.cyl((0, D / 2 - 0.10, 0.097), 0.08, 0.002, glass, 'Z', 32)
    B.box((-0.002, D / 2 - 0.10, 0.093), (0.002, D / 2 - 0.04, 0.095), red)  # needle
    for i in range(18):  # ribbed rubber tread: real ribs
        x = -W / 2 + 0.04 + i * (W - 0.08) / 17
        B.box((x - 0.005, -D / 2 + 0.03, 0.075), (x + 0.005, D / 2 - 0.12, 0.081), rub)
    B.box((-W / 2 + 0.035, -D / 2 + 0.025, 0.075), (W / 2 - 0.035, D / 2 - 0.115, 0.077), rub)

def ladle_stand(B):
    steel, cream, brass = mat("HD_Steel"), mat("HD_Cream"), mat("HD_Brass")
    W, D, Hh = 0.39, 0.218, 0.336
    B.box((-W / 2, -D / 2, 0), (W / 2, D / 2, 0.004), steel, 0.002)  # base plate
    B.box((-W / 2 + 0.03, -D / 2 + 0.02, 0.004), (W / 2 - 0.05, D / 2 - 0.02, 0.022), cream, 0.004)  # enamel tray
    B.box((-W / 2 + 0.036, -D / 2 + 0.026, 0.012), (W / 2 - 0.056, D / 2 - 0.026, 0.023), mat("HD_Enamel"))
    for s in (-1, 1):  # angle-section uprights
        x = s * (W / 2 - 0.025)
        B.box((x - 0.012, -0.02, 0.004), (x + 0.012, -0.016, Hh - 0.01), steel); B.box((x - 0.012, -0.02, 0.004), (x - 0.008, 0.004, Hh - 0.01), steel)
    B.cyl((0, -0.005, Hh - 0.012), 0.009, W - 0.04, steel, 'X', 16)  # top rail
    for i, (x, r) in enumerate(((-0.11, 0.045), (0.0, 0.055), (0.11, 0.065))):
        bm = bmesh.new(); bmesh.ops.create_uvsphere(bm, u_segments=20, v_segments=10, radius=r)
        bmesh.ops.delete(bm, geom=[v for v in bm.verts if v.co.z > 0.0001], context='VERTS')  # hemisphere bowl
        bmesh.ops.solidify(bm, geom=bm.faces[:], thickness=0.0025)
        for f in bm.faces: f.smooth = True
        z = 0.03 + r + 0.01 * i
        B.add_bm(bm, steel, Matrix.Translation((x, 0.0, z)))
        B.box((x - 0.007, -0.002, z), (x + 0.007, 0.002, Hh - 0.005), steel)  # flat handle
        B.box((x - 0.007, -0.016, Hh - 0.03), (x + 0.007, -0.002, Hh - 0.005), steel)  # hook over the rail
        B.box((x - 0.0075, -0.0025, Hh - 0.07), (x + 0.0075, 0.0025, Hh - 0.06), brass)  # brass band

def slippers(B):
    sole, linen = mat("HD_SoleDark"), mat("HD_SlipLinen")
    L, Wd = 0.27, 0.10
    def outline(n=20):
        pts = []
        for i in range(n):
            a = 2 * math.pi * i / n; y = L / 2 * math.sin(a)
            w = Wd / 2 * (0.82 + 0.18 * (y / (L / 2)))  # wider at the toe
            pts.append((w * math.cos(a), y))
        return pts
    for side in (-1, 1):
        ox = side * 0.065
        for (z0, z1, scale, m) in ((0.0, 0.022, 1.0, sole), (0.022, 0.030, 0.9, linen)):  # sole, then inset footbed
            bm = bmesh.new()
            vs = [bm.verts.new((ox + x * scale, y * scale, z0)) for x, y in outline()]
            f = bm.faces.new(vs); r = bmesh.ops.extrude_face_region(bm, geom=[f])
            bmesh.ops.translate(bm, vec=(0, 0, z1 - z0), verts=[v for v in r["geom"] if isinstance(v, bmesh.types.BMVert)])
            bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
            B.add_bm(bm, m)
        # open strap over the forefoot: thin arched band, real opening under it, open heel
        bm = bmesh.new(); seg = 10
        for k in range(seg + 1):
            a = math.pi * k / seg
            for y in (0.02, 0.085):
                for rr in (Wd * 0.47, Wd * 0.47 + 0.006):
                    bm.verts.new((ox + rr * math.cos(a), y, 0.026 + rr * 0.55 * math.sin(a)))
        bm.verts.ensure_lookup_table(); idx = lambda k, j, t: (k * 2 + j) * 2 + t
        for k in range(seg):
            for j, t in ((0, 0), (0, 1)):
                pass
            q = lambda a, b, c, d: bm.faces.new([bm.verts[a], bm.verts[b], bm.verts[c], bm.verts[d]])
            q(idx(k, 0, 1), idx(k + 1, 0, 1), idx(k + 1, 1, 1), idx(k, 1, 1))  # outer
            q(idx(k, 1, 0), idx(k + 1, 1, 0), idx(k + 1, 0, 0), idx(k, 0, 0))  # inner
            q(idx(k, 0, 0), idx(k + 1, 0, 0), idx(k + 1, 0, 1), idx(k, 0, 1))  # back edge
            q(idx(k, 1, 1), idx(k + 1, 1, 1), idx(k + 1, 1, 0), idx(k, 1, 0))  # front edge
        for f in bm.faces: f.smooth = True
        bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
        B.add_bm(bm, linen)

VARCO = {"Duffel": ("VarcoDaily", duffel), "WashCaddy": ("VarcoDaily", wash_caddy), "MeterCase": ("VarcoDaily", meter_case),
         "IntakeDialScale": ("SectorVarco", dial_scale), "PortionLadleStand": ("SectorVarco", ladle_stand),
         "S1_Slippers": ("B5", slippers)}

def world_bbox(objs):
    pts = [o.matrix_world @ Vector(c) for o in objs for c in o.bound_box]
    return Vector((min(p[i] for p in pts) for i in range(3))), Vector((max(p[i] for p in pts) for i in range(3)))

def build_props():
    result = {}
    for name, (folder, fn) in VARCO.items():
        reset()
        bpy.ops.import_scene.fbx(filepath=str(PROPS / folder / f"{name}.fbx"))
        orig = [o for o in bpy.context.scene.objects if o.type == 'MESH']
        omn, omx = world_bbox(orig); otri = sum(tris_of(o) for o in orig)
        B = Builder(f"{name}_B"); fn(B); ob = B.finish()
        for p in ob.data.polygons:
            if not p.use_smooth: pass
        nmn, nmx = world_bbox([ob])
        s = Vector(((omx[i] - omn[i]) / max(1e-6, nmx[i] - nmn[i]) for i in range(3)))
        ob.data.transform(Matrix.Translation(-(nmn + nmx) / 2 * Vector((1, 1, 0)) - Vector((0, 0, nmn.z))))
        ob.data.transform(Matrix.Diagonal((*s, 1)))
        ob.data.transform(Matrix.Translation(((omn.x + omx.x) / 2, (omn.y + omx.y) / 2, omn.z)))
        ob.data.update(); box_uv(ob.data, 4.0)
        ntri = tris_of(ob); nmn, nmx = world_bbox([ob])
        export([ob], OUT / f"{name}_B.fbx")
        render_compare(name, orig, ob)
        bpy.ops.wm.save_as_mainfile(filepath=str(SRC / f"{name}_B.blend"))
        result[name] = dict(sourceFolder=folder, beforeTriangles=otri, afterTriangles=ntri, fitScale=[round(v, 3) for v in s],
                            originalSize=[round(omx[i] - omn[i], 4) for i in range(3)], newSize=[round(nmx[i] - nmn[i], 4) for i in range(3)],
                            materials=[m.name for m in ob.data.materials])
        print("PROP", name, otri, ntri, result[name]["fitScale"], flush=True)
    return result

def render_compare(name, orig, ob):
    scn = bpy.context.scene; scn.render.engine = 'BLENDER_WORKBENCH'
    scn.display.shading.light = 'STUDIO'; scn.display.shading.show_cavity = True; scn.display.shading.show_shadows = True
    scn.render.resolution_x, scn.render.resolution_y = 1000, 800
    mn, mx = world_bbox(orig); size = max(mx - mn); c = (mn + mx) / 2
    cam = bpy.data.objects.new("cam", bpy.data.cameras.new("cam")); scn.collection.objects.link(cam); scn.camera = cam
    cam.data.lens = 50; d = size * 2.6
    cam.location = c + Vector((d * 0.6, -d * 0.75, d * 0.55)); cam.rotation_euler = (c - cam.location).to_track_quat('-Z', 'Y').to_euler()
    for tag, show_new, color in (("before", False, 'SINGLE'), ("after", True, 'MATERIAL')):
        scn.display.shading.color_type = color
        for o in orig: o.hide_render = show_new
        ob.hide_render = not show_new
        scn.render.filepath = str(SHOTS / f"B_VARCO_{name}_{tag}.png"); bpy.ops.render.render(write_still=True)
    bpy.data.objects.remove(cam)
    for o in orig: o.hide_render = False

if __name__ == "__main__":
    rooms = build_rooms()
    props = build_props()
    (WORK / "B-build-report.json").write_text(json.dumps(dict(rooms=rooms, props=props), indent=2))
    print("DONE", flush=True)
