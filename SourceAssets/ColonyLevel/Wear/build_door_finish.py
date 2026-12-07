"""Build the original, tileable steel lift-shutter textures. Requires Python 3 and NumPy."""
from pathlib import Path
import struct
import zlib

import numpy as np


ROOT = Path(__file__).resolve().parents[3]
OUT = ROOT / "Unity/After_Seconds_Build_V0.01/Assets/Afrer_Seconds/05.Model/Environment/Colony/Surfaces/Wear/DoorFinish"
SIZE = 1024
WIDTH, HEIGHT = 2.90, 5.25
rng = np.random.default_rng(402613)
x, y = np.meshgrid((np.arange(SIZE, dtype="f") + .5) * WIDTH / SIZE,
                   HEIGHT - (np.arange(SIZE, dtype="f") + .5) * HEIGHT / SIZE)


def noise(cols, rows):
    grid = rng.normal(size=(rows + 1, cols)).astype("f")
    gx, gy = x * cols / WIDTH, y * rows / HEIGHT
    col, row = gx.astype("i"), gy.astype("i")
    u, v = gx - col, gy - row
    u, v = u*u*(3-2*u), v*v*(3-2*v)
    a = grid[row, col % cols] * (1-u) + grid[row, (col+1) % cols] * u
    b = grid[row+1, col % cols] * (1-u) + grid[row+1, (col+1) % cols] * u
    return (a * (1-v) + b * v).astype("f")


def sat(a):
    return np.clip(a, 0, 1)


def gaussian(distance, width):
    return np.exp(-np.square(distance / width))


def wrapx(dx):
    return (dx + WIDTH/2) % WIDTH - WIDTH/2


def panel(cx, cy, w, h, clip):
    # Signed distance to a pressed, corner-clipped rectangle.
    dx, dy = np.abs(wrapx(x-cx))-w/2, np.abs(y-cy)-h/2
    return np.maximum(np.maximum(dx, dy), (dx+dy+clip)*.7071)


def png(path, array):
    raw = np.ascontiguousarray(np.uint8(np.clip(array, 0, 255)))
    height, width, channels = raw.shape
    def chunk(tag, data):
        return struct.pack(">I", len(data)) + tag + data + struct.pack(">I", zlib.crc32(tag+data)&0xffffffff)
    scanlines = b"".join(b"\0"+r.tobytes() for r in raw)
    path.write_bytes(b"\x89PNG\r\n\x1a\n" +
                     chunk(b"IHDR", struct.pack(">IIBBBBB", width,height,8,2 if channels==3 else 6,0,0,0))+
                     chunk(b"IDAT", zlib.compress(scanlines,7))+chunk(b"IEND", b""))


def rgba(r, g, b, a):
    return np.stack(np.broadcast_arrays(r,g,b,a), axis=-1)


def build():
    OUT.mkdir(parents=True, exist_ok=True)
    coarse, patched, grain = noise(5,9), noise(28,42), noise(155,215)
    pin = rng.normal(0,1,(SIZE,SIZE)).astype("f")
    # A module is a single steel pressing. The wide upper field needs real-scale forms
    # to catch the low raking light; windows and the physical kick plate keep their own geometry.
    height = (.00030*grain + .00009*pin).astype("f")
    tone = (178 + 3.4*coarse + 2.9*patched + 1.5*grain + .8*pin).astype("f")
    seams = np.zeros_like(x)
    wear = np.zeros_like(x)
    metal = np.full_like(x, .10)
    gloss = np.full_like(x, .47)
    # Two pressings and their broad bevels in the otherwise unbroken upper shutter.
    for cx,cy,w,h,cut in [(1.47,3.18,1.95,1.40,.18),(1.47,4.53,1.95,.95,.16)]:
        d=panel(cx,cy,w,h,cut)
        inside=sat(-d/.026)
        height -= .016*inside
        tone -= 11*inside + 27*gaussian(d,.021)
        tone += 13*gaussian(d-.018,.014)
        seams=np.maximum(seams,gaussian(d,.019))
        wear=np.maximum(wear,gaussian(d-.023,.018)*sat((patched+.48)*.77))
        for dx in (-.45,.45):
            ridge=panel(cx+dx,cy,.095,h*.65,.035)
            lift=sat(-ridge/.022)
            height+=.010*lift; tone+=7*lift-12*gaussian(ridge,.010)
    # Rolled sheet edge, shallow lap and fastener shadows. Repeat only across the door width.
    edge=np.abs(wrapx(x-.12))
    height+=.005*gaussian(edge-.033,.020)-.007*gaussian(edge,.013)
    tone-=33*gaussian(edge,.013)+7*gaussian(edge,.048)
    seams=np.maximum(seams,gaussian(edge,.016))
    horizontal=np.abs(y-2.30)
    height-=.004*gaussian(horizontal,.012);tone-=23*gaussian(horizontal,.014)
    # A small flush, screw-fastened maintenance cover above eye level. No fictitious glass or switch.
    service=panel(.68,1.99,.83,.43,.033)
    cover=sat(-service/.008)
    height+=.003*cover-.005*gaussian(service,.009)
    tone+=15*cover-56*gaussian(service,.010)
    seams=np.maximum(seams,gaussian(service,.014))
    # The small pressed bars are unlettered and can be read from either face.
    for ix in range(3):
        slot=panel(.52+.105*ix,1.99,.035,.155,.012)
        height+=.0028*sat(-slot/.008)
        tone+=12*sat(-slot/.008)-7*gaussian(slot,.008)
    # Rivets have shaped heads, a recessed ring and muted specks of bright metal.
    bolts=[(.19,cy,.031) for cy in np.arange(.4,5.2,.42)]
    bolts += [(cx,cy,.023) for cx in (.32,1.04) for cy in (1.84,2.14)]
    bolts += [(cx,cy,.019) for cx in (.68,2.25) for cy in (2.60,3.76,4.17,4.88)]
    for cx,cy,r in bolts:
        dx,dy=wrapx(x-cx),y-cy
        rad=np.hypot(dx,dy)
        head=sat((r-rad)/(r*.23));ring=gaussian(rad-r*.95,.006)
        height+=head*.0052-ring*.0022
        tone+=head*23-ring*42+head*np.clip((dy-dx)/r,-1,1)*14
        gloss+=head*.17;metal+=head*.31
        # Broken washes descending a few cm from the lip of exposed fasteners.
        stain=gaussian(dx,.012)*sat((cy-y)/.037)*np.exp(-abs(cy-y)/.080)
        tone-=10*stain
    # Broken, low horizontal scrapes left by carts and the boot-height kick.
    for _ in range(39):
        cx=float(rng.uniform(0,WIDTH));cy=float(rng.choice([.35,.53,.71,1.18])+rng.normal(0,.066))
        length=float(rng.uniform(.09,.70));dx=wrapx(x-cx);slope=float(rng.uniform(-.064,.064))
        line=gaussian(y-cy-dx*slope,float(rng.uniform(.003,.010)))*sat(1-(np.abs(dx)/(length/2))**4)
        broken=line*sat(.77+grain*.51)
        wear=np.maximum(wear,broken);height-=.0008*broken
    # Hands and fabric rub the coating smooth below the two vision ports. No painted handprints.
    hand=gaussian(wrapx(x-1.82),.38)*gaussian(y-1.23,.15)*sat(.55+patched*.22)
    wheel=gaussian(y-.53,.24)*sat(.60+coarse*.26)
    chips=sat((grain+.40*patched-.09)*1.8)*wear
    tone+=hand*11+wheel*3-chips*51+wear*13
    metal=sat(metal+chips*.76);gloss=sat(gloss+hand*.22+wheel*.045+chips*.15+patched*.023)
    ao=sat(.993-seams*.31-gaussian(service,.014)*.24)
    # Cross texture edges are periodic. The vertical axis is clamped by the Unity import preset.
    dx=(np.roll(height,-1,axis=1)-np.roll(height,1,axis=1))*(SIZE/(2*WIDTH))
    dy=-np.gradient(height,axis=0)*(SIZE/HEIGHT)
    normal=np.stack([-dx,-dy,np.ones_like(dx)],axis=-1)
    normal/=np.linalg.norm(normal,axis=-1,keepdims=True)
    base=np.stack([tone+1.8*wheel+chips*3,tone,tone-.8*wheel+chips],axis=-1)
    png(OUT/"LiftPlate_Base.png",base)
    png(OUT/"LiftPlate_Normal.png",(normal*.5+.5)*255)
    png(OUT/"LiftPlate_Mask.png",rgba(metal*255,ao*255,np.zeros_like(ao),gloss*255))


if __name__ == "__main__":
    build()

