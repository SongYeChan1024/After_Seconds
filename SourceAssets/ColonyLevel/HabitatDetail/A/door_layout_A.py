# Door detail placement rules (Unity door-root space, metres). HabitatDetailA.cs ports this 1:1.
# Leaf: |x| <= w, faces at z = +-0.080, rect to spring-0.025 then 8-panel arch (ColonyDoorBuilder.Shared).
# Jamb guides hide |x| > w-0.067, so leaf edge work sits inboard of that.
import math

FACE = 0.080
EDGE = 0.092          # folded edge centre inboard of the leaf edge
JAMB_FACE = 0.155


def arch_spring(half): return max(1.82, 1.18 + half * .25)
def arch_rise(half): return max(1.24, half * .52)


def leaf(w, arch_half):
    """Returns [(part, (x,y,z), rot_y_deg, rot_z_deg, (sx,sy,sz))] for the moving leaf."""
    spring, rise = arch_spring(arch_half), arch_rise(arch_half)
    top = spring - .025
    out = []
    for f in (1, -1):
        ry = 0 if f > 0 else 180
        z = f * FACE
        for s in (-1, 1):
            x = s * (w - EDGE)
            out.append(('FoldedEdge', (x, .06, z), ry, 0, (1, spring - .06, 1)))
            n = max(2, int((top - .3) / .42))
            for k in range(n + 1):
                out.append(('Fastener', (x, .25 + k * (top - .45) / n, z + f * .013), ry, 0, (1, 1, 1)))
        # arch edge: follows the leaf crown polyline, inset by EDGE toward the arch centre line
        pts = []
        for i in range(9):
            a = i * math.pi / 8
            pts.append((-(w - EDGE) * math.cos(a), spring + (rise - EDGE) * math.sin(a)))
        for i in range(8):
            (x0, y0), (x1, y1) = pts[i], pts[i + 1]
            L = math.hypot(x1 - x0, y1 - y0)
            ang = math.degrees(math.atan2(-(x1 - x0), y1 - y0))  # rotate +y onto the segment
            out.append(('FoldedEdge', (x0, y0, z), ry, ang * (1 if f > 0 else -1), (1, L, 1)))
            if 0 < i:
                out.append(('Fastener', (x0, y0, z + f * .013), ry, 0, (1, 1, 1)))
        # rib under the vision ports, second rib above them when the leaf is tall enough
        out.append(('Rib', (0, 1.11, z), ry, 0, (2 * (w - EDGE) - .05, 1, 1)))
        if top - 1.76 >= .12:
            out.append(('Rib', (0, (1.76 + top) / 2, z), ry, 0, (2 * (w - EDGE) - .05, 1, 1)))
        # gasket sweep in two runs: the break at the centre seam lets the halves seat on an uneven sill
        half = (w - .03 - .03) / 2
        for s in (-1, 1):
            out.append(('Gasket', (s * (.03 + half / 2 + .015), -.02, z), ry, 0, (half, 1, 1)))
        # grime band where trolleys and boots strike, just above the kick plate
        out.append(('WearPatch', (0, .34, z + f * .0015), ry, 0, (min(1.6, w), .12, 1)))
    # service access plate, room side only (z < 0), opposite the card reader
    px, py = .45 * w, .47
    out.append(('WearPatch', (px, py, -FACE - .0015), 180, 0, (.56, .44, 1)))
    out.append(('AccessPlate', (px, py, -FACE), 180, 0, (1, 1, 1)))
    for dx in (-.19, .19):
        for dy in (-.13, .13):
            out.append(('Fastener', (px + dx, py + dy, -FACE - .008), 180, 0, (1, 1, 1)))
    return out


def frame(w, arch_half):
    """Static track guide face plates on both jambs and both faces, split around the status lens."""
    spring = arch_spring(arch_half)
    out = []
    for s in (-1, 1):
        for f in (1, -1):
            ry = 0 if f > 0 else 180
            out.append(('TrackGuide', (s * w, 0, f * JAMB_FACE), ry, 0, (1, 1.52, 1)))
            out.append(('TrackGuide', (s * w, 1.92, f * JAMB_FACE), ry, 0, (1, spring - 1.92, 1)))
    return out
