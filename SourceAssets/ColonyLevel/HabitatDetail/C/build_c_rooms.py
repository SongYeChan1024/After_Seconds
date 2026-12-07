# HabitatDetail C: H09, H10, X01, R01 interior architecture for SubjectHabitat.
# Run: blender -b --factory-startup --python build_c_rooms.py
# Reuses the wall kit of HabitatDetail B (build_b.py: Builder, wall, export) so A/B/C walls share one construction:
# painted/tiled panel core, rubber skirting, steel cap, 1.2 m panel battens, framed doors/hatches/glazing.
# Specs are Unity room-local metres (x right, z north); walls stop 0.04 m inside the dome outline.
# 3.6 m height stays under the dome spring (ColonyShell.Dome: max(3.68, crown + .62)).
import bpy, sys, json, csv, importlib.util
from pathlib import Path
from mathutils import Vector

HERE = Path(__file__).resolve().parent
spec = importlib.util.spec_from_file_location("build_b", HERE.parent / "B" / "build_b.py")
kit = importlib.util.module_from_spec(spec); spec.loader.exec_module(kit)
kit.H, kit.T = 3.6, 0.16
OUT = kit.UNITY / "Assets/Afrer_Seconds/05.Model/Environment/Colony/HabitatDetail/C"
OUT.mkdir(parents=True, exist_ok=True)
D, DH = 1.4, 2.4  # standard door leaf opening, head

# wall: (axis, c, a, b, [(centre, width, sill, head, kind)], finish)  -- same format as build_b.ROOMS
ROOMS = {
    "H09": [  # central prep hall; west cold store; east dish-wash room fed by a dirty-tray return hatch
        ('z', -8.0, -1.5, None, [(1.0, D, 0, DH, 'door')], 'tile'),                 # cold store front (x=-8)
        ('x', -1.5, None, -8.0 + kit.T / 2, [], 'tile'),                              # cold store south return
        ('z', 8.0, None, 2.0, [(-1.0, 1.6, 0.9, 2.0, 'hatch'), (-6.0, D, 0, DH, 'door')], 'tile'),  # wash room front
        ('x', 2.0, 8.0 - kit.T / 2, None, [(10.2, D, 0, DH, 'door')], 'tile'),        # wash room north return
    ],
    "H10": [  # soiled (west) / clean (east) barrier with a wide crossing and a pass-through; soiled intake room SW
        ('z', 3.0, None, None, [(0.0, 2.6, 0, 3.0, 'open'), (4.6, 1.6, 0.9, 2.0, 'hatch')], 'tile'),
        ('x', 0.6, None, -6.2 + kit.T / 2, [], 'paint'),                              # intake north wall
        ('z', -6.2, None, 0.6, [(-3.0, D, 0, DH, 'door')], 'paint'),                  # intake east wall
    ],
    "R01": [  # staff lockers SE off the X01->R02 route; glazed security desk NW overlooking the handoff desk
        ('x', -2.4, 3.2 - kit.T / 2, None, [], 'paint'),                              # locker room north wall
        ('z', 3.2, None, -2.4, [(-3.6, D, 0, DH, 'door')], 'paint'),                  # locker room west wall
        ('z', -8.3, 2.0, None, [(3.0, 1.2, 0, DH, 'door'), (5.8, 2.4, 1.0, 2.2, 'glass')], 'paint'),  # desk front
        ('x', 2.0, None, -8.3 + kit.T / 2, [], 'paint'),                              # desk south wall
    ],
    "X01": [
        # west control point: H01 entrants are held in a vestibule and released through one controlled door
        ('x', 1.0, None, -38.0, [], 'paint'),
        ('x', 12.0, None, -38.0, [], 'paint'),
        ('z', -38.0, 1.0 - kit.T / 2, 12.0 + kit.T / 2, [(6.5, 2.4, 0, 2.8, 'door'), (9.8, 1.2, 1.0, 2.2, 'glass')], 'paint'),
        # observation room around the staff deck: glazed toward the test floor, staff door on the east side
        ('x', 11.6, -5.0, 6.0, [(-2.6, 3.6, 1.0, 2.6, 'glass'), (2.2, 3.6, 1.0, 2.6, 'glass')], 'paint'),
        ('z', -5.0, 11.6, 18.8, [], 'paint'),
        ('z', 6.0, 11.6, 18.8, [(16.6, D, 0, DH, 'door')], 'paint'),
        ('x', 18.8, -5.0 - kit.T / 2, 6.0 + kit.T / 2, [], 'paint'),
        # east staff airlock in front of the R01 door
        ('x', 4.0, 34.0, None, [], 'paint'),
        ('z', 34.0, 4.0 - kit.T / 2, None, [(8.5, 2.4, 0, 2.8, 'door')], 'paint'),
    ],
}

def keepouts(rid, origin):
    """Existing fixture boxes (room-local) the solid wall parts must clear."""
    out = {}
    csv.field_size_limit(10 ** 9)
    for r in csv.DictReader(open(kit.WORK / "renderers-before.tsv", encoding="utf-8"), delimiter="\t"):
        h = r["hierarchy"].split("/")
        if r["sectorGroup"] != rid or len(h) < 5 or h[3] in ("Security doors", "Suspended luminaire", "Passage", "Shell"): continue
        c = list(map(float, r["boundsCenter"].split(","))); s = list(map(float, r["boundsSize"].split(",")))
        if max(s[0], s[2]) > 15: continue
        key = "/".join(h[3:5]) + ("@" + r["worldOrigin"] if h[3] == "Wall services" else "")
        lo = [c[i] - s[i] / 2 - origin[i] for i in (0, 1, 2)]; hi = [c[i] + s[i] / 2 - origin[i] for i in (0, 1, 2)]
        b = out.get(key)
        out[key] = [[min(b[0][i], lo[i]) for i in range(3)], [max(b[1][i], hi[i]) for i in range(3)]] if b else [lo, hi]
    return out

def doors(rid, origin):
    for d in csv.DictReader(open(kit.WORK / "doors-before.tsv", encoding="utf-8"), delimiter="\t"):
        if d["room"] != rid: continue
        c = list(map(float, d["actualCenter"].split(","))); s = list(map(float, d["sensorSize"].split(",")))
        r = max(s[0], s[2]) / 2 + 0.3  # sensor footprint radius around the security door
        yield d["to"], c[0] - origin[0], c[2] - origin[2], r

def check(rid, report, origin):
    """Self-check: solid wall spans must clear fixtures (0.08 m) and security-door sensors."""
    bad = []; T = kit.T / 2 + 0.08
    boxes = keepouts(rid, origin); door_list = list(doors(rid, origin))
    for w in report:
        cuts = [(o[0] - o[1] / 2, o[0] + o[1] / 2) for o in w["openings"] if o[2] in ("open", "door")]
        for name, (lo, hi) in boxes.items():
            if lo[1] > kit.H: continue
            if w["axis"] == 'x': run0, run1, n0, n1 = lo[0], hi[0], lo[2], hi[2]
            else: run0, run1, n0, n1 = lo[2], hi[2], lo[0], hi[0]
            if n1 < w["c"] - T or n0 > w["c"] + T: continue
            if run1 < w["start"] or run0 > w["end"]: continue
            if any(o0 <= run0 and run1 <= o1 for o0, o1 in cuts): continue
            bad.append((w["axis"], w["c"], name))
        for to, x, z, r in door_list:
            run, n = (x, z) if w["axis"] == 'x' else (z, x)
            if abs(n - w["c"]) < r and w["start"] - r < run < w["end"] + r: bad.append((w["axis"], w["c"], "door " + to))
    return bad

def render(rid, ob, poly):
    scn = bpy.context.scene; scn.render.engine = 'BLENDER_WORKBENCH'
    scn.display.shading.light = 'STUDIO'; scn.display.shading.color_type = 'MATERIAL'
    scn.display.shading.show_shadows = True; scn.display.shading.show_cavity = True
    scn.render.resolution_x, scn.render.resolution_y = 1600, 1000
    pts = [Vector((*kit.U(x, 0, z)[:2], 0)) for x, z in poly]
    me = bpy.data.meshes.new("floor"); me.from_pydata(pts, [], [list(range(len(pts)))])
    fl = bpy.data.objects.new("floor", me); scn.collection.objects.link(fl); me.materials.append(kit.mat("HD_Linen"))
    kit.context_boxes(rid)
    xs = [p.x for p in pts]; ys = [p.y for p in pts]; span = max(max(xs) - min(xs), max(ys) - min(ys))
    cam = bpy.data.objects.new("cam", bpy.data.cameras.new("cam")); scn.collection.objects.link(cam); scn.camera = cam
    for tag, loc in (("plan", Vector((0, 0, span * 1.25))), ("persp", Vector((span * .35, span * .62, span * .42)))):
        cam.location = loc; cam.rotation_euler = (Vector((0, 0, 0)) - loc).to_track_quat('-Z', 'Y').to_euler()
        scn.render.filepath = str(kit.SHOTS / "C" / f"C_{rid}_walls_{tag}.png"); bpy.ops.render.render(write_still=True)

def main():
    polys = kit.read_rooms(); origins = {}
    for r in csv.DictReader(open(kit.WORK / "rooms-before.tsv", encoding="utf-8"), delimiter="\t"):
        origins[r["room"]] = list(map(float, r["worldOrigin"].split(",")))
    result = {}; ok = True
    for rid, walls in ROOMS.items():
        kit.reset(); B = kit.Builder(f"HabitatDetailC_{rid}_Walls"); report = []
        for w in walls: kit.wall(B, polys[rid], *w, report)
        ob = B.finish(); tri = kit.tris_of(ob)
        bb = [ob.matrix_world @ Vector(c) for c in ob.bound_box]
        mn = Vector([min(v[i] for v in bb) for i in range(3)]); mx = Vector([max(v[i] for v in bb) for i in range(3)]); cen = (mn + mx) / 2
        kit.export([ob], OUT / f"HabitatDetailC_{rid}_Walls.fbx")
        bpy.ops.wm.save_as_mainfile(filepath=str(HERE / f"HabitatDetailC_{rid}_Walls.blend"))
        bad = check(rid, report, origins[rid]); ok &= not bad
        render(rid, ob, polys[rid])
        result[rid] = dict(triangles=tri, walls=report, clashes=bad, materials=[m.name for m in ob.data.materials],
                           unityBoundsCenter=[round(-cen.x, 3), round(cen.z, 3), round(-cen.y, 3)])
        print("ROOM", rid, tri, result[rid]["unityBoundsCenter"], "clashes", bad, flush=True)
    (kit.WORK / "C-build-report.json").write_text(json.dumps(result, indent=2))
    print("DONE", "OK" if ok else "CLASHES", flush=True)

if __name__ == "__main__":
    (kit.SHOTS / "C").mkdir(parents=True, exist_ok=True)
    main()
