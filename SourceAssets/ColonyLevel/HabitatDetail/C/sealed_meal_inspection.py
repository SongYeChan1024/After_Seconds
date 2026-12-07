"""Hero rebuild of the H02 sealed-meal inspection station (Blender 5.2, headless).

    blender -b --factory-startup -P sealed_meal_inspection.py

Replaces DetailLods/OD_SealedMealInspectionDetail.fbx, the mesh that the three H02
"Serving queue lane" stations actually render. The node name, mesh name and the eight
material slot names/order are kept, so the scene's mesh fileID and live materials stay.
Every H02 instance carries a uniform 1.3261 scale; the geometry is authored in true world
metres (0.92 m worktop, level with the adjacent serving ledge) and divided by that scale.
Hard-surface only: one-segment chamfers with hardened normals, no subdivision.
"""
import bpy, bmesh, math
from pathlib import Path
from mathutils import Vector, Matrix

ROOT = Path(__file__).resolve().parents[4]
DETAIL = ROOT / 'Unity/After_Seconds_Build_V0.01/Assets/Afrer_Seconds/05.Model/Environment/Colony/DetailLods/OD_SealedMealInspectionDetail.fbx'
HERE = Path(__file__).resolve().parent
K = 1.3261297  # H02 instance scale (SubjectHabitat, all three lanes)
STEEL, RUBBER, DARK, PAPER, TAG, COAT, SCREEN, LED = range(8)
TAG_UV = ((0.751, 0.876), (0.999, 0.999))

parts = []  # (object, material index, uv mode)

def _obj(bm, name, mat, bevel=0.0, uv='cube'):
    me = bpy.data.meshes.new(name); bm.to_mesh(me); bm.free()
    o = bpy.data.objects.new(name, me); bpy.context.collection.objects.link(o)
    if bevel:
        b = o.modifiers.new('chamfer', 'BEVEL'); b.width = bevel; b.segments = 1
        b.limit_method = 'ANGLE'; b.angle_limit = math.radians(40); b.harden_normals = True
    parts.append((o, mat, uv)); return o

def box(name, lo, hi, mat, bevel=0.0, top_scale=None, uv='cube'):
    bm = bmesh.new(); bmesh.ops.create_cube(bm, size=1)
    c = (Vector(lo) + Vector(hi)) / 2; s = Vector(hi) - Vector(lo)
    for v in bm.verts:
        if top_scale and v.co.z > 0: v.co.x *= top_scale[0]; v.co.y *= top_scale[1]
        v.co = Vector((v.co.x * s.x, v.co.y * s.y, v.co.z * s.z)) + c
    return _obj(bm, name, mat, bevel, uv)

def cyl(name, a, b, r, mat, seg=12, bevel=0.0, r2=None):
    """Capped cylinder (or cone with r2) from point a to point b."""
    a, b = Vector(a), Vector(b); bm = bmesh.new()
    bmesh.ops.create_cone(bm, cap_ends=True, segments=seg, radius1=r, radius2=r if r2 is None else r2, depth=(b - a).length)
    rot = Vector((0, 0, 1)).rotation_difference((b - a).normalized()).to_matrix().to_4x4()
    bmesh.ops.transform(bm, matrix=Matrix.Translation((a + b) / 2) @ rot, verts=bm.verts)
    return _obj(bm, name, mat, bevel)

def quad(name, corners, mat, uv=None):
    bm = bmesh.new(); vs = [bm.verts.new(c) for c in corners]; bm.faces.new(vs)
    return _obj(bm, name, mat, uv=uv or 'full')

def label(name, x0, x1, z0, z1, y, mat=TAG, facing=-1):
    pts = [(x0, y, z0), (x1, y, z0), (x1, y, z1), (x0, y, z1)]
    return quad(name, pts if facing < 0 else pts[::-1], mat, uv='tag' if mat == TAG else 'full')

def toplabel(name, x0, x1, y0, y1, z):
    return quad(name, [(x0, y0, z), (x1, y0, z), (x1, y1, z), (x0, y1, z)], TAG, uv='tag')

# ---------------------------------------------------------------- counter body
L, Y0, Y1, TOP = 1.60, -0.40, 0.42, 0.92     # half length, front/back of carcass, worktop height
box('Kick plate', (-L + .05, Y0 + .07, 0), (L - .05, Y1 - .02, .11), DARK)
for sx in (-1, 1):                              # leveling feet visible at the kick-plate ends
    for y in (Y0 + .12, Y1 - .08):
        cyl('Foot', (sx * (L - .09), y, .0), (sx * (L - .09), y, .012), .03, RUBBER, 10)
        cyl('Foot stem', (sx * (L - .09), y, .012), (sx * (L - .09), y, .11), .012, STEEL, 8)
box('Carcass left', (-L, Y0 + .02, .11), (-.52, Y1, TOP - .04), STEEL, .004)
box('Carcass centre', (-.52, Y0 + .02, .11), (.55, Y1, TOP - .04), STEEL, .004)
# open staging bay (right): real panels so the shelf reads hollow
box('Bay floor', (.55, Y0 + .02, .11), (L, Y1, .14), STEEL, .003)
box('Bay end', (L - .025, Y0 + .02, .14), (L, Y1, TOP - .04), STEEL, .003)
box('Bay back', (.55, Y1 - .02, .14), (L - .025, Y1, TOP - .04), STEEL)
box('Bay shelf', (.57, Y0 + .05, .47), (L - .03, Y1 - .02, .495), STEEL, .003)
box('Shelf lip', (.57, Y0 + .04, .495), (L - .03, Y0 + .055, .515), STEEL, .002)

# hinged doors (left bay): 3 mm reveals, barrel hinges, vertical bar pulls
for i, (x0, x1) in enumerate(((-L + .02, -1.065), (-1.059, -.54))):
    box('Door', (x0, Y0 - .002, .135), (x1, Y0 + .02, TOP - .065), STEEL, .003)
    hx = x0 + .012 if i == 0 else x1 - .012
    for z in (.21, .76):
        cyl('Hinge knuckle', (hx, Y0 - .008, z - .045), (hx, Y0 - .008, z + .045), .008, STEEL, 8)
    px = x1 - .06 if i == 0 else x0 + .06
    for z in (.48, .70):
        cyl('Pull stand', (px, Y0 - .002, z), (px, Y0 - .04, z), .007, STEEL, 8)
    cyl('Pull bar', (px, Y0 - .04, .47), (px, Y0 - .04, .71), .011, STEEL, 10)
label('Door print', -1.48, -1.18, .70, .76, Y0 - .003)

# drawer stack (centre): recessed channel pulls in a dark gasket line
for z0, z1 in ((.135, .36), (.366, .59), (.596, TOP - .065)):
    box('Drawer face', (-.50, Y0 - .004, z0), (.53, Y0 + .02, z1), STEEL, .003)
    box('Channel pull', (-.18, Y0 - .006, z1 - .045), (.21, Y0 + .005, z1 - .018), DARK)
    label('Drawer card', .30, .44, z0 + .05, z0 + .09, Y0 - .005)

# ---------------------------------------------------------------- worktop
box('Worktop', (-L - .02, Y0 - .03, TOP - .04), (L + .02, Y1 + .02, TOP), STEEL, .004)
cyl('Rolled front edge', (-L - .02, Y0 - .03, TOP - .02), (L + .02, Y0 - .03, TOP - .02), .021, STEEL, 12)
box('Upstand', (-L - .02, Y1 - .005, TOP), (L + .02, Y1 + .02, TOP + .16), STEEL, .003)
box('Cove fillet', (-L - .02, Y1 - .03, TOP), (L + .02, Y1 - .004, TOP + .012), STEEL, 0, top_scale=(1, .1))
for x in (-.20, .95):                           # twin sockets on the upstand
    box('Socket plate', (x - .07, Y1 - .014, TOP + .05), (x + .07, Y1 - .004, TOP + .12), COAT, .002)
    for dx in (-.032, .032):
        cyl('Socket face', (x + dx, Y1 - .016, TOP + .085), (x + dx, Y1 - .013, TOP + .085), .018, DARK, 12)
    box('Socket LED', (x - .06, Y1 - .017, TOP + .107), (x - .05, Y1 - .013, TOP + .113), LED)

# ---------------------------------------------------------------- sealed meal trays
def tray(name, cx, cy, z, sleeve=True, yaw=0.0):
    w, d, h = .30, .22, .045
    n0 = len(parts)
    box(name + ' well', (cx - w / 2 + .015, cy - d / 2 + .015, z), (cx + w / 2 - .015, cy + d / 2 - .015, z + h - .006), DARK, 0, top_scale=(1.1, 1.13))
    box(name + ' flange', (cx - w / 2, cy - d / 2, z + h - .006), (cx + w / 2, cy + d / 2, z + h - .002), DARK)
    box(name + ' film', (cx - w / 2 + .006, cy - d / 2 + .006, z + h - .002), (cx + w / 2 - .006, cy + d / 2 - .006, z + h), STEEL)
    for dx in (-.045,):                         # compartment seam heat-pressed into the film
        box(name + ' seam', (cx + dx - .003, cy - d / 2 + .02, z + h), (cx + dx + .003, cy + d / 2 - .02, z + h + .001), DARK)
    if sleeve:
        box(name + ' sleeve', (cx + .035, cy - d / 2 - .002, z + .004), (cx + .135, cy + d / 2 + .002, z + h + .0015), PAPER)
        toplabel(name + ' print', cx + .04, cx + .13, cy - .045, cy + .015, z + h + .0018)
    if yaw:
        R = Matrix.Translation((cx, cy, 0)) @ Matrix.Rotation(yaw, 4, 'Z') @ Matrix.Translation((-cx, -cy, 0))
        for o, _, _ in parts[n0:]: o.data.transform(R)
    return z + h

for i, (cx, cy) in enumerate(((.78, -.13), (1.17, -.10), (.98, .22))):   # staged on the worktop
    z = TOP
    for k in range(3 - (i == 2)): z = tray('Tray %d%d' % (i, k), cx, cy, z, sleeve=k == 2 - (i == 2), yaw=.04 * (k - 1))
for cx in (.76, 1.08, 1.40):                                             # shelf stock
    z = .495
    for k in range(4): z = tray('Shelf tray', cx, -.02, z, sleeve=k == 3)

# ---------------------------------------------------------------- checkweigher (left)
CX, CY = -1.12, -.02
box('Scale housing', (CX - .28, CY - .24, TOP), (CX + .28, CY + .24, TOP + .075), COAT, .008)
for sx in (-1, 1):
    for sy in (-1, 1):
        cyl('Scale foot', (CX + sx * .24, CY + sy * .20, TOP - .0), (CX + sx * .24, CY + sy * .20, TOP + .006), .018, RUBBER, 8)
cyl('Load cell post', (CX, CY, TOP + .075), (CX, CY, TOP + .09), .03, DARK, 10)
box('Weighing pan', (CX - .24, CY - .21, TOP + .09), (CX + .24, CY + .21, TOP + .102), STEEL, .004)
box('Pan lip', (CX - .24, CY - .21, TOP + .102), (CX + .24, CY - .205, TOP + .114), STEEL)
tray('Weighed tray', CX, CY - .01, TOP + .102, yaw=-.06)
label('Scale plate', CX - .10, CX + .10, TOP + .022, TOP + .052, CY - .2405)
# indicator column with a true clevis joint and tilt pin
PX, PY = CX, CY + .30
cyl('Column', (PX, PY, TOP), (PX, PY, TOP + .30), .02, STEEL, 12)
cyl('Column collar', (PX, PY, TOP), (PX, PY, TOP + .02), .032, STEEL, 12)
for sx in (-1, 1):
    box('Clevis cheek', (PX + sx * .028 - .006, PY - .02, TOP + .29), (PX + sx * .028 + .006, PY + .02, TOP + .36), STEEL, .002)
cyl('Tilt pin', (PX - .045, PY, TOP + .345), (PX + .045, PY, TOP + .345), .009, STEEL, 10)
cyl('Pin knob', (PX + .045, PY, TOP + .345), (PX + .07, PY, TOP + .345), .018, RUBBER, 12)
n0 = len(parts)
HZ = TOP + .345
box('Indicator housing', (PX - .19, PY - .075, HZ - .12), (PX + .19, PY - .02, HZ + .12), COAT, .006)
box('Display bezel', (PX - .165, PY - .079, HZ - .055), (PX + .165, PY - .074, HZ + .1), DARK)
quad('Indicator screen', [(PX - .15, PY - .0795, HZ - .045), (PX + .15, PY - .0795, HZ - .045),
                          (PX + .15, PY - .0795, HZ + .09), (PX - .15, PY - .0795, HZ + .09)], SCREEN)
for i in range(4):
    box('Key', (PX - .14 + i * .05, PY - .081, HZ - .105), (PX - .105 + i * .05, PY - .074, HZ - .08), RUBBER, .002)
box('Ready LED', (PX + .12, PY - .08, HZ - .1), (PX + .14, PY - .074, HZ - .085), LED)
T = Matrix.Translation((0, PY, HZ)) @ Matrix.Rotation(math.radians(-14), 4, 'X') @ Matrix.Translation((0, -PY, -HZ))
for o, _, _ in parts[n0:]: o.data.transform(T)

# ---------------------------------------------------------------- label printer + scanner + probe
LX, LY = -.42, .10
box('Printer body', (LX - .12, LY - .14, TOP), (LX + .12, LY + .16, TOP + .17), COAT, .012)
box('Printer lid seam', (LX - .121, LY - .02, TOP + .15), (LX + .121, LY - .016, TOP + .171), DARK)
box('Label exit slot', (LX - .07, LY - .143, TOP + .115), (LX + .07, LY - .139, TOP + .125), DARK)
quad('Issued label', [(LX - .055, LY - .142, TOP + .12), (LX + .055, LY - .142, TOP + .12),
                      (LX + .055, LY - .19, TOP + .085), (LX - .055, LY - .19, TOP + .085)], TAG, uv='tag')
box('Printer key', (LX + .06, LY - .141, TOP + .03), (LX + .095, LY - .136, TOP + .05), RUBBER)
box('Printer LED', (LX + .03, LY - .141, TOP + .036), (LX + .04, LY - .137, TOP + .044), LED)
# hand scanner resting in a cradle; cable runs back to the upstand
SX, SY = -.05, .14
box('Cradle', (SX - .05, SY - .06, TOP), (SX + .05, SY + .06, TOP + .03), DARK, .006)
n0 = len(parts)
box('Scanner head', (SX - .04, SY - .05, TOP + .03), (SX + .04, SY + .05, TOP + .075), DARK, .008)
box('Scan window', (SX - .03, SY - .052, TOP + .038), (SX + .03, SY - .049, TOP + .066), LED)
box('Scanner grip', (SX - .022, SY + .03, TOP + .04), (SX + .022, SY + .17, TOP + .075), RUBBER, .008)
T = Matrix.Translation((SX, SY, TOP + .03)) @ Matrix.Rotation(math.radians(10), 4, 'X') @ Matrix.Translation((-SX, -SY, -TOP - .03))
for o, _, _ in parts[n0:]: o.data.transform(T)
cyl('Scanner cable', (SX, SY + .19, TOP + .07), (SX, Y1 - .01, TOP + .06), .004, RUBBER, 6)
cyl('Probe body', (.28, -.20, TOP + .012), (.40, -.24, TOP + .012), .012, COAT, 10)
cyl('Probe stem', (.40, -.24, TOP + .012), (.56, -.29, TOP + .006), .0025, STEEL, 6, r2=.0012)
box('Glove box', (.22, Y1 - .16, TOP), (.47, Y1 - .03, TOP + .09), PAPER, .003)
box('Glove slot', (.27, Y1 - .12, TOP + .09), (.42, Y1 - .07, TOP + .0905), DARK)

# ---------------------------------------------------------------- finish
# take node transform, mesh name and slot materials from the shipped detail FBX
existing = set(bpy.data.objects)
bpy.ops.import_scene.fbx(filepath=str(DETAIL))
node = next(o for o in bpy.data.objects if o not in existing and o.type == 'MESH')
mats = [s.material for s in node.material_slots]
assert [m.name for m in mats] == ['RD_Steel', 'RD_Rubber', 'RD_Dark', 'RD_Paper', 'OD_Tag', 'RD_Coat', 'OD_Screen_Food', 'RD_Indicator'], mats
for o, mat, uv in parts:
    me = o.data
    for m in mats: me.materials.append(m)   # slots first: modifiers clamp indices to existing slots
    for p in me.polygons: p.material_index = mat
    uvl = me.uv_layers.new(name='UVMap')
    loops = uvl.data
    if uv in ('full', 'tag'):
        (u0, v0), (u1, v1) = ((0, 0), (1, 1)) if uv == 'full' else TAG_UV
        for p in me.polygons:
            for li, cu, cv in zip(p.loop_indices, (u0, u1, u1, u0), (v0, v0, v1, v1)): loops[li].uv = (cu, cv)
    else:  # metric box projection: 1 UV = 1 m, keeps the brushed steel/coat textures at real scale
        for p in me.polygons:
            n = p.normal; ax = max(range(3), key=lambda i: abs(n[i]))
            a, b = [(1, 2), (0, 2), (0, 1)][ax]
            for li in p.loop_indices:
                co = me.vertices[me.loops[li].vertex_index].co; loops[li].uv = (co[a], co[b])

ctx = bpy.context
for o, _, _ in parts:
    ctx.view_layer.objects.active = o
    for m in list(o.modifiers): bpy.ops.object.modifier_apply(modifier=m.name)
    o.data.transform(Matrix.Scale(1 / K, 4))
old_tris = len(node.data.polygons) and sum(len(p.vertices) - 2 for p in node.data.polygons)
bpy.ops.object.select_all(action='DESELECT')
bm = bmesh.new(); bm.to_mesh(node.data); bm.free()   # empty the old geometry, keep slots
for o, _, _ in parts: o.select_set(True)
node.select_set(True); ctx.view_layer.objects.active = node
bpy.ops.object.join()
me = node.data
bm = bmesh.new(); bm.from_mesh(me)
bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=1e-5)
bm.to_mesh(me); bm.free()
wn = node.modifiers.new('weighted', 'WEIGHTED_NORMAL'); wn.keep_sharp = True; wn.mode = 'FACE_AREA'
bpy.ops.object.modifier_apply(modifier=wn.name)
me.calc_loop_triangles(); new_tris = len(me.loop_triangles)
bpy.ops.wm.save_as_mainfile(filepath=str(HERE / 'OD_SealedMealInspection_C.blend'))
bpy.ops.object.select_all(action='DESELECT'); node.select_set(True)
bpy.ops.export_scene.fbx(filepath=str(DETAIL), use_selection=True, object_types={'MESH'}, add_leaf_bones=False,
    axis_forward='-Z', axis_up='Y', mesh_smooth_type='OFF', use_mesh_modifiers=True, apply_unit_scale=True, bake_anim=False)
lo = [min((node.matrix_world @ v.co)[i] for v in me.vertices) for i in range(3)]
hi = [max((node.matrix_world @ v.co)[i] for v in me.vertices) for i in range(3)]
print('RESULT old_tris', old_tris, 'new_tris', new_tris, 'world_m', [round((h - l) * K, 3) for l, h in zip(lo, hi)],
      'min', [round(x * K, 3) for x in lo], flush=True)
