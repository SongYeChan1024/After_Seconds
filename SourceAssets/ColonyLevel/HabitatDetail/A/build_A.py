# HabitatDetail A - Blender 5.x headless builder.
#   blender -b --factory-startup -P build_A.py -- <layout dir> <unity out dir> <blend out> [<screenshot dir>]
# Builds H01-H04 interior partition walls (room-local, one FBX per room) and the security-door detail kit.
# Authoring space is Unity room-local (x right, y up, z north). Blender gets (-x, -z, y); Blender FBX
# (-Z forward, Y up, baked space) plus Unity's X flip on import returns the original Unity coordinates.
# AXIS_PROBE (0.2 m cube at Unity (1,2,3)) lets HabitatDetailA.Apply prove that mapping before placing anything.
import bpy, bmesh, math, os, sys
from mathutils import Vector

argv = sys.argv[sys.argv.index('--') + 1:]
LAYOUT, OUT, BLEND = argv[0], argv[1], argv[2]
SHOTS = argv[3] if len(argv) > 3 else None
sys.path.insert(0, LAYOUT)
from layout_A import WALLS, HEIGHT, THICK

SKIRT, DADO, RAIL, CAP = 0.15, 1.20, 0.05, 0.10
SEAM = 1.2  # formliner panel module


def to_b(p):
    return Vector((-p[0], -p[2], p[1]))


def reset():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.context.scene.unit_settings.system = 'METRIC'
    bpy.context.scene.unit_settings.scale_length = 1.0


MATS = {}


def mat(key, rgb, rough=0.6, metal=0.0):
    if key in MATS: return MATS[key]
    m = bpy.data.materials.new(key)
    m.diffuse_color = (*rgb, 1)
    m.use_nodes = True
    b = m.node_tree.nodes.get('Principled BSDF')
    if b:
        b.inputs['Base Color'].default_value = (*rgb, 1)
        b.inputs['Roughness'].default_value = rough
        b.inputs['Metallic'].default_value = metal
    MATS[key] = m
    return m


# Unity-side keys; HabitatDetailA.cs maps the object-name suffix to project materials.
PALETTE = {
    'concrete': ((.46, .45, .42), .85, 0), 'paint': ((.30, .36, .34), .55, 0), 'wallsteel': ((.42, .44, .44), .45, .8),
    'dark': ((.06, .06, .065), .7, .2), 'orange': ((.75, .32, .05), .5, 0), 'steel': ((.62, .64, .64), .35, 1),
    'rubber': ((.03, .03, .03), .9, 0), 'worn': ((.36, .34, .31), .75, .6),
}


class Builder:
    """Collects quads per material in Unity space, converts once, and UVs at 1 UV = 1 m."""

    def __init__(self):
        self.faces = {}

    def quad(self, m, a, b, c, d):
        self.faces.setdefault(m, []).append([to_b(p) for p in (a, b, c, d)])

    def box(self, m, lo, hi, skip=()):
        x0, y0, z0 = lo; x1, y1, z1 = hi
        if x1 - x0 < 1e-4 or y1 - y0 < 1e-4 or z1 - z0 < 1e-4: return
        P = lambda x, y, z: (x, y, z)
        # outward winding in Unity (left-handed) space == clockwise seen from outside
        f = {
            '-z': (P(x0, y0, z0), P(x0, y1, z0), P(x1, y1, z0), P(x1, y0, z0)),
            '+z': (P(x1, y0, z1), P(x1, y1, z1), P(x0, y1, z1), P(x0, y0, z1)),
            '-x': (P(x0, y0, z1), P(x0, y1, z1), P(x0, y1, z0), P(x0, y0, z0)),
            '+x': (P(x1, y0, z0), P(x1, y1, z0), P(x1, y1, z1), P(x1, y0, z1)),
            '+y': (P(x0, y1, z0), P(x0, y1, z1), P(x1, y1, z1), P(x1, y1, z0)),
            '-y': (P(x0, y0, z1), P(x0, y0, z0), P(x1, y0, z0), P(x1, y0, z1)),
        }
        for k, q in f.items():
            if k not in skip: self.quad(m, *q)

    def emit(self, name, collection, chamfer=None):
        objs = []
        for m, quads in self.faces.items():
            bm = bmesh.new()
            for q in quads:
                vs = [bm.verts.new(p) for p in q]
                bm.faces.new(vs)
            bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=1e-5)
            if chamfer and m in chamfer:
                edges = [e for e in bm.edges if len(e.link_faces) == 2 and e.calc_face_angle(0) > 1.2]
                bmesh.ops.bevel(bm, geom=edges, offset=chamfer[m], segments=1, affect='EDGES', profile=0.5)
            bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
            uv = bm.loops.layers.uv.new('UVMap')
            for f in bm.faces:
                n = f.normal; ax = max(range(3), key=lambda i: abs(n[i]))
                for l in f.loops:
                    co = l.vert.co
                    l[uv].uv = (co.y, co.z) if ax == 0 else (co.x, co.z) if ax == 1 else (co.x, co.y)
            me = bpy.data.meshes.new(f'{name}__{m}')
            bm.to_mesh(me); bm.free()
            for p in me.polygons: p.use_smooth = False
            me.materials.append(mat(m, *PALETTE[m]))
            ob = bpy.data.objects.new(f'{name}__{m}', me)
            collection.objects.link(ob)
            objs.append(ob)
        self.faces = {}
        return objs


def wall_frame(a, b):
    L = math.dist(a, b)
    d = ((b[0] - a[0]) / L, (b[1] - a[1]) / L)
    n = (d[1], -d[0])  # = up x dir in Unity's left-handed frame, matches layout side +1
    return L, d, n


def segment_box(B, m, a, d, n, s0, s1, y0, y1, t0, t1):
    """Box along the wall: s0..s1 along d, y0..y1 up, t0..t1 along n. Walls are axis aligned."""
    pts = [(a[0] + d[0] * s + n[0] * t, a[1] + d[1] * s + n[1] * t) for s in (s0, s1) for t in (t0, t1)]
    xs = [p[0] for p in pts]; zs = [p[1] for p in pts]
    B.box(m, (min(xs), y0, min(zs)), (max(xs), y1, max(zs)))


def build_wall(B, C, wall):
    name, a, b, ops, label = wall
    L, d, n = wall_frame(a, b)
    h = THICK / 2
    ops = sorted(ops)
    solids = []
    s = 0.0
    for s0, s1, sill, head, kind in ops:
        if s0 > s: solids.append((s, s0, 0.0, HEIGHT))
        if sill > 0: solids.append((s0, s1, 0.0, sill))
        solids.append((s0, s1, head, HEIGHT)); s = s1
    if s < L: solids.append((s, L, 0.0, HEIGHT))
    for s0, s1, y0, y1 in solids:
        # banded core: steel skirting / painted dado / formliner concrete / steel cap
        def band(m, lo, hi, t):
            lo2, hi2 = max(lo, y0), min(hi, y1)
            if hi2 > lo2: segment_box(B, m, a, d, n, s0, s1, lo2, hi2, -t, t)
        band('wallsteel', 0, SKIRT, h + .012)
        band('paint', SKIRT, DADO, h)
        band('wallsteel', DADO, DADO + RAIL, h + .015)
        band('concrete', DADO + RAIL, HEIGHT - CAP, h)
        band('wallsteel', HEIGHT - CAP, HEIGHT, h + .02)
        # formliner seams on both faces (dark recessed reveal lines, 4 mm proud of the face to avoid z-fight)
        k = math.ceil(s0 / SEAM + 1e-6)
        while k * SEAM < s1 - .05:
            for side in (-1, 1):
                t = side * (h + .004)
                lo2, hi2 = max(DADO + RAIL, y0), min(HEIGHT - CAP, y1)
                if hi2 > lo2: segment_box(B, 'dark', a, d, n, k * SEAM - .008, k * SEAM + .008, lo2, hi2, min(t, side * h), max(t, side * h))
            k += 1
        C.append((s0, s1, y0, y1))
    # opening casings: steel jamb/head returns, safety-striped guards on wide openings, hatch shelf
    for s0, s1, sill, head, kind in ops:
        w = .07
        for sj, sgn in ((s0, -1), (s1, 1)):
            segment_box(B, 'wallsteel', a, d, n, sj - (w if sgn < 0 else 0), sj + (w if sgn > 0 else 0), sill, head, -h - .025, h + .025)
            if kind == 'open':
                for side in (-1, 1):
                    segment_box(B, 'orange', a, d, n, sj - .045 * (sgn < 0) - .002, sj + .045 * (sgn > 0) + .002, .05, 1.25,
                                min(side * (h + .026), side * (h + .040)), max(side * (h + .026), side * (h + .040)))
        segment_box(B, 'wallsteel', a, d, n, s0 - w, s1 + w, head - .02, head + (.22 if kind == 'open' else .10), -h - .03, h + .03)
        if kind == 'hatch':
            segment_box(B, 'steel', a, d, n, s0 - .05, s1 + .05, sill - .03, sill + .02, -h - .30, h + .30)
        if label and s0 <= label[0] <= s1:
            side = label[2 - 1]
            t = side * (h + .03)
            segment_box(B, 'dark', a, d, n, label[0] - .9, label[0] + .9, head + .32, head + .64, min(side * (h + .002), t), max(side * (h + .002), t))
    if label and not any(s0 <= label[0] <= s1 for s0, s1, *_ in ops):
        side = label[1]; t = side * (h + .03)
        segment_box(B, 'dark', a, d, n, label[0] - .9, label[0] + .9, 2.55, 2.87, min(side * (h + .002), t), max(side * (h + .002), t))
    # end posts at both ends meet the shell / the other wall without a visible slot
    for sp in (0.0, L):
        segment_box(B, 'wallsteel', a, d, n, sp - .06, sp + .06, 0, HEIGHT, -h - .03, h + .03)
    return solids, L, d, n


def col_box(C_objs, coll, name, lo, hi):
    me = bpy.data.meshes.new(name)
    bm = bmesh.new()
    B = Builder(); B.box('dark', lo, hi)
    for q in B.faces['dark']:
        bm.faces.new([bm.verts.new(p) for p in q])
    bm.to_mesh(me); bm.free()
    ob = bpy.data.objects.new(name, me); coll.objects.link(ob); C_objs.append(ob)


def probe(coll):
    col_box([], coll, 'AXIS_PROBE', (0.9, 1.9, 2.9), (1.1, 2.1, 3.1))


def export(coll, path):
    for ob in bpy.context.view_layer.objects: ob.select_set(False)
    for ob in coll.objects: ob.select_set(True)
    bpy.context.view_layer.objects.active = coll.objects[0]
    bpy.ops.export_scene.fbx(filepath=path, use_selection=True, axis_forward='-Z', axis_up='Y', bake_space_transform=True,
                             apply_unit_scale=True, apply_scale_options='FBX_SCALE_UNITS', object_types={'MESH'},
                             mesh_smooth_type='FACE', use_mesh_modifiers=True, add_leaf_bones=False, bake_anim=False,
                             use_tspace=False, path_mode='STRIP')


def tris(objs):
    return sum(sum(len(p.vertices) - 2 for p in o.data.polygons) for o in objs if not o.name.startswith(('COL_', 'AXIS_')))


report = []


def build_rooms():
    for room, walls in WALLS.items():
        coll = bpy.data.collections.new('HabitatDetailA_' + room)
        bpy.context.scene.collection.children.link(coll)
        objs = []
        for i, wall in enumerate(walls):
            B = Builder(); solids = []
            sol, L, d, n = build_wall(B, solids, wall)
            tag = f'{room}_W{i + 1:02d} {wall[0]}'
            objs += B.emit(tag, coll, chamfer={'wallsteel': .006, 'steel': .004})
            for j, (s0, s1, y0, y1) in enumerate(sol):
                pts = [(wall[1][0] + d[0] * s + n[0] * t, wall[1][1] + d[1] * s + n[1] * t) for s in (s0, s1) for t in (-THICK / 2, THICK / 2)]
                xs = [p[0] for p in pts]; zs = [p[1] for p in pts]
                col_box(objs, coll, f'COL_{room}_W{i + 1:02d}_{j:02d}', (min(xs), y0, min(zs)), (max(xs), y1, max(zs)))
        probe(coll)
        path = os.path.join(OUT, f'HabitatDetailA_Walls_{room}.fbx')
        export(coll, path)
        report.append(f'{room}: walls={len(walls)} renderTris={tris(objs)} colliders={sum(o.name.startswith("COL_") for o in objs)} -> {path}')


# ---------- door detail kit (unit parts; HabitatDetailA.cs scales the long axis and combines per door) ----------

def extrude_profile(B, m, prof, axis, a0, a1):
    """prof: list of (u, v) in the plane normal to axis; axis 'x','y'. Builds side quads + fan caps (convex parts only)."""
    def P(u, v, a):
        return (a, u, v) if axis == 'x' else (u, a, v)
    n = len(prof)
    for i in range(n):
        u0, v0 = prof[i]; u1, v1 = prof[(i + 1) % n]
        B.quad(m, P(u0, v0, a0), P(u1, v1, a0), P(u1, v1, a1), P(u0, v0, a1))
    for a in (a0, a1):
        for i in range(1, n - 1):
            tri = [P(*prof[0], a), P(*prof[i], a), P(*prof[i + 1], a)]
            B.faces.setdefault(m, []).append([to_b(p) for p in tri])


def kit():
    coll = bpy.data.collections.new('HabitatDetailA_DoorKit')
    bpy.context.scene.collection.children.link(coll)
    objs = []
    def part(name, fn, chamfer=None):
        B = Builder(); fn(B); objs.extend(B.emit(name, coll, chamfer))
    # folded edge: 50 mm leaf return with rolled outer corners, 1 m along +y, proud along +z
    part('FoldedEdge', lambda B: extrude_profile(B, 'steel', [(-.025, 0), (.025, 0), (.025, .007), (.019, .013), (-.019, .013), (-.025, .007)], 'y', 0, 1))
    # pressed stiffener rib, 1 m along x centred
    part('Rib', lambda B: extrude_profile(B, 'steel', [(-.018, 0), (.018, 0), (.010, .007), (-.010, .007)], 'x', -.5, .5))
    # recessed fastener: dark counterbore + hex head
    def fastener(B):
        hexp = [(math.cos(k * math.pi / 3) * .0085, math.sin(k * math.pi / 3) * .0085) for k in range(6)]
        for i in range(6):
            (x0, y0), (x1, y1) = hexp[i], hexp[(i + 1) % 6]
            B.quad('steel', (x0, y0, 0), (x1, y1, 0), (x1, y1, .0045), (x0, y0, .0045))
        for i in range(1, 5):
            B.faces.setdefault('steel', []).append([to_b((*hexp[0], .0045)), to_b((*hexp[i + 1], .0045)), to_b((*hexp[i], .0045))])
        ring = [(math.cos(k * math.pi / 4) * .014, math.sin(k * math.pi / 4) * .014) for k in range(8)]
        for i in range(1, 7):
            B.faces.setdefault('dark', []).append([to_b((*ring[0], .0006)), to_b((*ring[i + 1], .0006)), to_b((*ring[i], .0006))])
    part('Fastener', fastener)
    # service access plate with dark shadow gap and quarter-turn latch slot
    def plate(B):
        B.box('steel', (-.22, -.16, 0), (.22, .16, .008))
        B.box('dark', (-.226, -.166, 0), (.226, .166, .0008))
        B.box('dark', (-.02, -.003, .008), (.02, .003, .0095))
    part('AccessPlate', plate, chamfer={'steel': .003})
    # bottom gasket sweep, 1 m along x centred, lip faces +z
    part('Gasket', lambda B: extrude_profile(B, 'rubber', [(0, 0), (.06, 0), (.06, .012), (.05, .012), (.012, .024), (0, .02)], 'x', -.5, .5))
    # track guide face plate: symmetric C lips, 1 m along +y
    part('TrackGuide', lambda B: (
        B.box('wallsteel', (-.07, 0, 0), (.07, 1, .010)),
        B.box('wallsteel', (-.07, 0, .010), (-.056, 1, .022)),
        B.box('wallsteel', (.056, 0, .010), (.07, 1, .022))), chamfer={'wallsteel': .002})
    # abrasion / grime patch: single quad facing +z
    part('WearPatch', lambda B: B.quad('worn', (-.5, -.5, 0), (-.5, .5, 0), (.5, .5, 0), (.5, -.5, 0)))
    probe(coll)
    path = os.path.join(OUT, 'HabitatDetailA_DoorKit.fbx')
    export(coll, path)
    report.append('DoorKit parts: ' + ', '.join(f'{o.name}={tris([o])}' for o in objs) + f' -> {path}')


def shots():
    """Workbench clay+material-colour renders of each room's walls (context blocks are not available in Blender)."""
    import csv
    sc = bpy.context.scene
    sc.render.engine = 'BLENDER_WORKBENCH'
    sc.display.shading.light = 'STUDIO'; sc.display.shading.color_type = 'MATERIAL'
    sc.display.shading.show_shadows = True; sc.display.shading.show_cavity = True
    sc.render.resolution_x, sc.render.resolution_y = 1600, 900
    cam = bpy.data.objects.new('cam', bpy.data.cameras.new('cam')); sc.collection.objects.link(cam); sc.camera = cam
    cam.data.lens = 18
    views = {'H01': ((0, 1.7, -7.2), (0, 1.8, 4)), 'H02': ((14, 1.7, -2), (-14, 2, 2)),
             'H03': ((-8, 1.7, -8), (8, 1.6, 2)), 'H04': ((8, 1.7, 1), (-10, 1.8, -4)), 'Kit': ((0, .2, -1.2), (0, .1, 0))}
    for key, (eye, at) in views.items():
        for c in bpy.data.collections:
            c.hide_render = not c.name.endswith(key)
        e, t = to_b(eye), to_b(at)
        cam.location = e
        cam.rotation_euler = (t - e).to_track_quat('-Z', 'Y').to_euler()
        sc.render.filepath = os.path.join(SHOTS, f'A_{key}_blender_clay.png')
        bpy.ops.render.render(write_still=True)


reset()
os.makedirs(OUT, exist_ok=True)
build_rooms()
kit()
bpy.ops.wm.save_as_mainfile(filepath=BLEND)
if SHOTS:
    os.makedirs(SHOTS, exist_ok=True)
    # lay kit parts out side by side for the kit shot
    for i, ob in enumerate(o for o in bpy.data.collections['HabitatDetailA_DoorKit'].objects if not o.name.startswith('AXIS')):
        ob.location.x = -(i - 4) * .18
    for ob in bpy.data.objects:
        if ob.name.startswith(('COL_', 'AXIS_')): ob.hide_render = True
    shots()
print('\n'.join(report))
