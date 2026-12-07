# Checks the A wall layout against the saved-scene inventory: prop/fixture overlap, door sensor zones,
# and walkability (door-to-door and door-to-every-station) on a 0.2 m grid. Run with Blender's python -I.
import csv, math, sys, collections, os, tempfile
from pathlib import Path
sys.path.insert(0, sys.argv[1] if len(sys.argv) > 1 else '.')
from layout_A import WALLS, HEIGHT, THICK
csv.field_size_limit(10**9)
W = str(Path(os.environ.get('AFTER_SECONDS_HABITAT_WORK', Path(tempfile.gettempdir()) / 'AS-Habitat-Detail-20261207' / 'work'))) + '/'
V = lambda s: [float(x) for x in s.split(',')]
SKIP = ('Vault and slab', 'Suspended luminaire', 'Security doors')
FLOOR = ('Activity islands', 'Furnishings', 'Interior rooms', 'Perimeter work bays', 'Personal effects', 'Work islands', 'Sector fit')
rooms = {}
for r in csv.DictReader(open(W + 'rooms-before.tsv', encoding='utf-8'), delimiter='\t'):
    if r['room'] in WALLS:
        rooms[r['room']] = dict(o=V(r['worldOrigin']), poly=[V(p) for p in r['outlineLocalXZ'].split(';')], props=[], doors=[])
for r in csv.DictReader(open(W + 'renderers-before.tsv', encoding='utf-8'), delimiter='\t'):
    rm = rooms.get(r['sectorGroup']); h = r['hierarchy'].split('/')
    if not rm or len(h) < 5 or h[3] in SKIP: continue
    o = rm['o']; c = V(r['boundsCenter']); s = V(r['boundsSize'])
    lo = [c[i] - s[i] / 2 - o[i] for i in range(3)]; hi = [c[i] + s[i] / 2 - o[i] for i in range(3)]
    rm['props'].append(('/'.join(h[3:6]), h[3], lo, hi))
for r in csv.DictReader(open(W + 'doors-before.tsv', encoding='utf-8'), delimiter='\t'):
    rm = rooms.get(r['room'])
    if not rm: continue
    c = V(r['actualCenter']); d = V(r['direction']); sz = V(r['sensorSize']); o = rm['o']
    rm['doors'].append((r['room'] + '-' + r['to'], (c[0] - o[0], c[2] - o[2]), (d[0], d[2]), sz[0] / 2, sz[2] / 2))

def pieces(wall):
    name, a, b, ops, _ = wall
    L = math.dist(a, b); d = ((b[0] - a[0]) / L, (b[1] - a[1]) / L)
    out = []; s = 0.0
    for s0, s1, sill, head, kind in sorted(ops):
        if s0 > s: out.append((s, s0, 0, HEIGHT))
        if sill > 0: out.append((s0, s1, 0, sill))
        out.append((s0, s1, head, HEIGHT)); s = s1
    if s < L: out.append((s, L, 0, HEIGHT))
    return [(a[0] + d[0] * s0, a[1] + d[1] * s0, a[0] + d[0] * s1, a[1] + d[1] * s1, y0, y1) for s0, s1, y0, y1 in out], d

def seg_box_hit(x0, z0, x1, z1, half, lo, hi, margin):
    # axis-aligned walls only (asserted below)
    bx0, bx1 = min(x0, x1) - half, max(x0, x1) + half
    bz0, bz1 = min(z0, z1) - half, max(z0, z1) + half
    return bx0 < hi[0] + margin and bx1 > lo[0] - margin and bz0 < hi[2] + margin and bz1 > lo[2] - margin

def inside(poly, x, z):
    c = False
    for i in range(len(poly)):
        (ax, az), (bx, bz) = poly[i], poly[(i + 1) % len(poly)]
        if (az > z) != (bz > z) and x < ax + (z - az) * (bx - ax) / (bz - az): c = not c
    return c

problems = 0; report = []
for room, walls in WALLS.items():
    rm = rooms[room]; solid = []
    for w in walls:
        ps, d = pieces(w)
        assert abs(d[0]) < 1e-6 or abs(d[1]) < 1e-6, w[0] + ' must be axis aligned'
        for x0, z0, x1, z1, y0, y1 in ps:
            solid.append((w[0], x0, z0, x1, z1, y0, y1))
            for nm, grp, lo, hi in rm['props']:
                if lo[1] < y1 and hi[1] > y0 and seg_box_hit(x0, z0, x1, z1, THICK / 2, lo, hi, 0.05):
                    problems += 1; report.append(f'OVERLAP {room} {w[0]} y{y0}-{y1} with {nm} x{lo[0]:.2f}..{hi[0]:.2f} z{lo[2]:.2f}..{hi[2]:.2f}')
            for did, c, dd, hw, hd in rm['doors']:
                rx, rz = dd[1], -dd[0]
                for t in [i / 20 for i in range(21)]:
                    px, pz = x0 + (x1 - x0) * t, z0 + (z1 - z0) * t
                    u = (px - c[0]) * rx + (pz - c[1]) * rz; v = -((px - c[0]) * dd[0] + (pz - c[1]) * dd[1])
                    if abs(u) < hw + THICK / 2 and -0.3 < v < hd:
                        problems += 1; report.append(f'DOORZONE {room} {w[0]} enters {did} sensor at ({px:.2f},{pz:.2f})'); break
    # walkability
    G = 0.2; R = 0.30
    xs = [p[0] for p in rm['poly']]; zs = [p[1] for p in rm['poly']]
    nx = int((max(xs) - min(xs)) / G) + 1; nz = int((max(zs) - min(zs)) / G) + 1
    X0, Z0 = min(xs), min(zs)
    def blocked(x, z, with_walls):
        if not inside(rm['poly'], x, z): return True
        for nm, grp, lo, hi in rm['props']:
            if grp in FLOOR and lo[1] < 1.6 and hi[1] > 0.12 and lo[0] - R < x < hi[0] + R and lo[2] - R < z < hi[2] + R: return True
        if with_walls:
            for _, x0, z0, x1, z1, y0, y1 in solid:
                if y0 < 1.9 and min(x0, x1) - THICK / 2 - R < x < max(x0, x1) + THICK / 2 + R and min(z0, z1) - THICK / 2 - R < z < max(z0, z1) + THICK / 2 + R: return True
        return False
    for with_walls in (False, True):
        free = [[not blocked(X0 + i * G, Z0 + j * G, with_walls) for j in range(nz)] for i in range(nx)]
        def cell(x, z): return int(round((x - X0) / G)), int(round((z - Z0) / G))
        starts = []
        for did, c, dd, hw, hd in rm['doors']:
            starts.append((did, cell(c[0] - dd[0] * 1.6, c[1] - dd[1] * 1.6)))
        comp = {}; label = 0
        for did, (i, j) in starts:
            if (i, j) in comp: continue
            if not free[i][j]: comp[(i, j)] = -1; continue
            label += 1; q = collections.deque([(i, j)]); comp[(i, j)] = label
            while q:
                a, b = q.popleft()
                for da, db in ((1, 0), (-1, 0), (0, 1), (0, -1)):
                    p = (a + da, b + db)
                    if 0 <= p[0] < nx and 0 <= p[1] < nz and free[p[0]][p[1]] and p not in comp: comp[p] = label; q.append(p)
        ids = {did: comp.get(c, -1) for did, c in starts}
        ok_doors = len(set(ids.values())) == 1 and -1 not in ids.values()
        # every floor station needs a reachable cell within 0.9 m of its footprint
        unreachable = []
        main = next(iter(ids.values()))
        stations = {}
        for nm, grp, lo, hi in rm['props']:
            if grp in FLOOR and lo[1] < 1.0:
                k = '/'.join(nm.split('/')[:2]); b = stations.get(k)
                stations[k] = (lo, hi) if not b else ([min(b[0][i], lo[i]) for i in range(3)], [max(b[1][i], hi[i]) for i in range(3)])
        for k, (lo, hi) in stations.items():
            found = False
            for (i, j), lab in comp.items():
                if lab != main: continue
                x, z = X0 + i * G, Z0 + j * G
                if lo[0] - 0.9 < x < hi[0] + 0.9 and lo[2] - 0.9 < z < hi[2] + 0.9: found = True; break
            if not found: unreachable.append(k)
        tag = 'with A walls' if with_walls else 'baseline'
        report.append(f'WALK {room} {tag}: doors {ids} connected={ok_doors} stations={len(stations)} unreachable={unreachable}')
        if with_walls and (not ok_doors or unreachable): problems += 1
print('\n'.join(report)); print('problems', problems)
