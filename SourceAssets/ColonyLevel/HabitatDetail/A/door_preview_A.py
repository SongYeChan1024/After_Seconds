# Blender preview of door_layout_A rules on a proxy leaf (same maths as HabitatDetailA.cs).
#   blender -b HabitatDetailA.blend -P door_preview_A.py -- <dir> <png> <w> <archHalf>
import bpy, bmesh, math, sys
from mathutils import Matrix, Vector
argv = sys.argv[sys.argv.index('--') + 1:]
sys.path.insert(0, argv[0])
import door_layout_A as D
png, w, ah = argv[1], float(argv[2]), float(argv[3])
C = Matrix(((-1, 0, 0, 0), (0, 0, -1, 0), (0, 1, 0, 0), (0, 0, 0, 1)))  # Unity -> Blender
def unity_trs(p, ry, rz, s):
    T = Matrix.Translation(Vector(p))
    R = Matrix.Rotation(math.radians(ry), 4, 'Y') @ Matrix.Rotation(math.radians(rz), 4, 'Z')
    S = Matrix.Diagonal((*s, 1))
    return T @ R @ S
for c in bpy.data.collections: c.hide_render = True
coll = bpy.data.collections.new('Preview'); bpy.context.scene.collection.children.link(coll)
kit = {o.name.split('__')[0]: [] for o in bpy.data.collections['HabitatDetailA_DoorKit'].objects}
for o in bpy.data.collections['HabitatDetailA_DoorKit'].objects: kit[o.name.split('__')[0]].append(o)
n = 0
for part, p, ry, rz, s in D.leaf(w, ah) + D.frame(w, ah):
    for src in kit[part]:
        o = bpy.data.objects.new(src.name + '_i', src.data); coll.objects.link(o)
        o.matrix_world = C @ unity_trs(p, ry, rz, s) @ C.inverted(); n += 1
# proxy leaf + jambs in plain grey (stand-in for VisionShutter / CF jamb)
sp, rise = D.arch_spring(ah), D.arch_rise(ah)
bm = bmesh.new()
def box(lo, hi):
    lo, hi = Vector(lo), Vector(hi)
    a = C @ lo; b = C @ hi
    m = Vector((min(a.x, b.x), min(a.y, b.y), min(a.z, b.z))); M = Vector((max(a.x, b.x), max(a.y, b.y), max(a.z, b.z)))
    r = bmesh.ops.create_cube(bm, size=1); 
    for v in r['verts']: v.co = Vector((m.x if v.co.x < 0 else M.x, m.y if v.co.y < 0 else M.y, m.z if v.co.z < 0 else M.z))
box((-w, -.025, -.08), (w, sp - .025, .08))
for i in range(8):
    a, b = i * math.pi / 8, (i + 1) * math.pi / 8
    x0, x1 = -w * math.cos(a), -w * math.cos(b)
    box((min(x0, x1), sp - .025, -.08), (max(x0, x1), sp + rise * max(math.sin(a), math.sin(b)) + .012, .08))
for s in (-1, 1): box((s * (w - .012) - .055, 0, -.155), (s * (w - .012) + .055, sp, .155))
me = bpy.data.meshes.new('proxy'); bm.to_mesh(me); po = bpy.data.objects.new('proxy', me); coll.objects.link(po)
pm = bpy.data.materials.new('proxy'); pm.diffuse_color = (.55, .4, .2, 1); me.materials.append(pm)
sc = bpy.context.scene
sc.render.engine = 'BLENDER_WORKBENCH'; sc.display.shading.light = 'STUDIO'; sc.display.shading.color_type = 'MATERIAL'
sc.display.shading.show_cavity = True; sc.render.resolution_x, sc.render.resolution_y = 1600, 1000
cam = bpy.data.objects.new('cam', bpy.data.cameras.new('cam')); sc.collection.objects.link(cam); sc.camera = cam
cam.data.lens = 28
def shot(eye, at, path):
    e, t = C @ Vector(eye), C @ Vector(at)
    cam.location = e; cam.rotation_euler = (t - e).to_track_quat('-Z', 'Y').to_euler()
    sc.render.filepath = path; bpy.ops.render.render(write_still=True)
shot((1.2, 1.4, -6.5), (0, 1.6, 0), png.replace('.png', '_room.png'))
shot((w * .5, .7, -1.3), (w * .45, .45, 0), png.replace('.png', '_plate.png'))
shot((-1.5, 1.4, 6.0), (0, 1.6, 0), png.replace('.png', '_tunnel.png'))
print('instances', n)
