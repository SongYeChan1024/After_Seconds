"""Rebuild the colony wear PBR tiles and floor-use fields from local, attributed inputs."""
from pathlib import Path
import hashlib
import io
import json
import re
import uuid

import numpy as np
from PIL import Image, ImageDraw

SOURCE = Path(__file__).resolve().parent.parent
PROJECT = SOURCE.parent.parent
SURFACES = PROJECT / "Unity/After_Seconds_Build_V0.01/Assets/Afrer_Seconds/05.Model/Environment/Colony/Surfaces"
OUT = SURFACES / "Wear"
N = 512
Y, X = np.mgrid[:N, :N].astype(np.float32) / N
# Source scan, base sRGB, specular smoothness, exposed metal, micro-relief.
FAMILIES = {
    "SheetVinyl": ("Slab", (135,143,128), .48, .01, .18),
    "QuarryTile": ("Slab", (151,127,103), .43, .01, .26),
    "StaticPanel": ("Roof", (108,121,126), .48, .30, .22),
    "PlantSlab": ("Slab", (139,137,123), .26, .01, .72),
    "SteelTread": ("Roof", (118,124,124), .45, .68, .35),
    "PodRubber": ("Slab", (92,110,109), .30, .01, .22),
    "EnamelPanel": ("Formwork", (161,167,152), .54, .09, .24),
    "GlazedBlock": ("Formwork", (169,185,174), .67, .01, .20),
    "FormLiner": ("Formwork", (152,143,122), .26, .01, .80),
    "AcousticPanel": ("Formwork", (132,137,130), .27, .09, .32),
    "SprayVault": ("Formwork", (141,145,133), .18, .01, .78),
    "RibDeck": ("Roof", (132,140,140), .46, .48, .58),
    "SeamedCanopy": ("Formwork", (167,170,152), .44, .06, .25),
    "CleanLane": ("Slab", (137,155,149), .55, .01, .19),
    "ServiceLane": ("Slab", (109,119,113), .31, .02, .31),
    "HaulLane": ("Slab", (147,137,115), .29, .03, .74),
    "BoreRing": ("Formwork", (150,144,131), .26, .01, .70),
    "BoreEnamel": ("Formwork", (151,165,161), .51, .12, .28),
    "BoreCrown": ("Roof", (127,136,137), .42, .40, .52),
    "BoreBlanket": ("Formwork", (151,157,143), .35, .04, .30),
}


def rng_for(key):
    return np.random.default_rng(int.from_bytes(hashlib.sha256(key.encode()).digest()[:8], "little"))


def noise(rng, size, width=N, height=N):
    # Enlarge a 3x3 repetition and crop its centre so interpolation respects periodic boundaries.
    raw = rng.integers(0, 256, (size, size), dtype=np.uint8)
    tile = Image.fromarray(np.tile(raw, (3, 3))).resize((width*3, height*3), Image.Resampling.BICUBIC)
    return np.asarray(tile.crop((width, height, width*2, height*2)), dtype=np.float32)/127.5-1


def edge(coord, count, width):
    d = np.abs((coord*count+.5) % 1-.5)
    return np.clip(1-d/width, 0, 1)


def pin(ax, ay, fx, fy, radius):
    dx, dy = (X*fx-ax+.5) % 1-.5, (Y*fy-ay+.5) % 1-.5
    return np.clip(1-np.sqrt(dx*dx+dy*dy)/radius, 0, 1)


def pixel(data):
    return np.uint8(np.clip(data, 0, 255))


def put(path, data):
    if path.exists() and path.read_bytes()==data:
        return
    path.parent.mkdir(parents=True, exist_ok=True)
    tmp = path.with_name(path.name+".building~")
    tmp.write_bytes(data)
    tmp.replace(path)


def write_image(path, data, channel, clamp=False):
    img = Image.fromarray(pixel(data))
    buffer = io.BytesIO()
    if path.suffix==".jpg":
        img.save(buffer, "JPEG", quality=90, subsampling=0)
    else:
        img.save(buffer, "PNG", compress_level=6)
    meta = Path(str(path)+".meta")
    template = {"base":"SlabColor.jpg", "normal":"SlabNormal.jpg", "mask":"SlabMask.png", "detail":"SlabMask.png"}[channel]
    text = (SURFACES/(template+".meta")).read_text(encoding="utf-8")
    old = re.search(r"(?m)^guid: (\w+)", meta.read_text(encoding="utf-8")) if meta.exists() else None
    guid = old[1] if old else uuid.uuid5(uuid.NAMESPACE_URL, "after-seconds/colony-wear/"+path.relative_to(OUT).as_posix()).hex
    text = re.sub(r"(?m)^guid: \w+", "guid: "+guid, text)
    text = re.sub(r"maxTextureSize: \d+", "maxTextureSize: "+str(img.width), text)
    if channel=="detail":
        # Keep low-contrast wear visible in the midrange. BC7 handles three neutral detail channels.
        text = text.replace("aniso: 1", "aniso: 4")
        text = text.replace("wrapU: 0", "wrapU: 1")
        if clamp:
            text = text.replace("wrapV: 0", "wrapV: 1")
    put(meta, text.encode())
    put(path, buffer.getvalue())


def tile(name, spec):
    scan, rgb, smooth, metal, relief = spec
    rng = rng_for(name)
    cloud, grain = noise(rng, 7), noise(rng, 100)
    micro = rng.uniform(-1, 1, (N,N)).astype(np.float32)
    def scan_image(tag, ext):
        source = Image.open(SURFACES/(scan+tag+ext)).convert("RGB")
        return np.asarray(source.resize((N,N), Image.Resampling.LANCZOS), dtype=np.float32)/255
    photo = scan_image("Color",".jpg")
    value = photo @ np.array([.21,.72,.07],np.float32)
    value = np.clip((value-np.median(value))/(np.std(value)+.005),-2.8,2.8)
    normal_source = scan_image("Normal",".jpg")*2-1
    joint = np.zeros_like(X)
    feature = np.zeros_like(X)
    stain = np.zeros_like(X)
    tone = np.zeros_like(X)
    if name in ("GlazedBlock","QuarryTile"):
        nx,ny = (4,7) if name=="GlazedBlock" else (5,5)
        stagger = (np.floor(Y*ny)%2)*.5/nx if name=="GlazedBlock" else 0
        joint = np.maximum(edge(X+stagger,nx,.055),edge(Y,ny,.055))
        cell = rng.uniform(-1,1,(ny,nx))
        tone += cell[np.floor(Y*ny).astype(int)%ny,np.floor((X+stagger)*nx).astype(int)%nx]*8
        stain = np.maximum(0,cloud-.30)*.5
    elif name in ("StaticPanel","EnamelPanel","SeamedCanopy","BoreEnamel","BoreBlanket"):
        nx,ny = {"StaticPanel":(2,2),"EnamelPanel":(2,1),"SeamedCanopy":(2,3),
                 "BoreEnamel":(3,2),"BoreBlanket":(3,3)}[name]
        joint = np.maximum(edge(X,nx,.022),edge(Y,ny,.022))
        for xx in (.055,.945):
            for yy in (.07,.93):
                joint = np.maximum(joint,pin(xx,yy,nx,ny,.019)*.88)
        if name=="StaticPanel":
            # Two restrained service slots near one edge of each removable tile.
            for k in (.18,.22):
                joint = np.maximum(joint,edge(Y-k/ny,ny,.014) * (np.abs((X*nx)%1-.5)<.12))
        if name in ("BoreBlanket","SeamedCanopy"):
            feature = np.sin(np.pi*((X*nx)%1))*np.sin(np.pi*((Y*ny)%1))*.5
        stain = np.clip((noise(rng,17)-.3)*3,0,1)*np.exp(-((X*nx)%1)*14)*.8
    elif name in ("PodRubber","SteelTread","AcousticPanel","ServiceLane"):
        if name=="PodRubber":
            feature = np.clip((pin(.5,.5,16,16,.39)-.02)*4,0,1)*.77
        elif name=="SteelTread":
            dx,dy=(X*14)%1-.5, (Y*14)%1-.5
            cross=np.where((np.floor(X*14)+np.floor(Y*14))%2==0,1,-1)
            feature=np.clip(1-(np.abs(dx+cross*dy)/.62+np.abs(dx-cross*dy)/.14),0,1)
        elif name=="AcousticPanel":
            joint=pin(.5,.5,28,28,.28)*.98
            joint=np.maximum(joint,np.maximum(edge(X,2,.018),edge(Y,2,.018))*.8)
        else:
            feature=(.5+.5*np.cos(X*2*np.pi*28))**3*.65
            joint=edge(Y,2,.016)*.7
    elif name in ("RibDeck","BoreCrown"):
        frequency=9 if name=="RibDeck" else 6
        feature=np.clip((np.cos(Y*2*np.pi*frequency)+.35)*.82,0,1)
        joint=edge(X,2,.025)
        stain=np.clip((cloud+.13)*1.9,0,1)*(.3+.7*feature)
    elif name in ("FormLiner","BoreRing"):
        nx,ny=(2,2) if name=="FormLiner" else (3,1)
        joint=np.maximum(edge(X,nx,.027),edge(Y,ny,.021))
        joint=np.maximum(joint,pin(.17,.28,nx,ny,.027)*.95)
        stain=np.clip((noise(rng,12)-.28)*2,0,1)*(.3+.7*np.cos(X*2*np.pi*15)**8)
    elif name in ("SheetVinyl","CleanLane"):
        joint=np.maximum(edge(X,2,.013),edge(Y,1,.010))
        tone += (noise(rng,160)>.45)*7
        if name=="CleanLane":
            tone+=np.maximum(edge(X-.083,1,.008),edge(X+.083,1,.008))*8
    elif name in ("PlantSlab","HaulLane","SprayVault"):
        joint=np.maximum(edge(X,1,.010),edge(Y,1,.010))*(.32 if name=="SprayVault" else .75)
        tone+=np.maximum(0,-grain-.35)*(-22)
        stain=np.clip((cloud-.25)*1.3,0,1)
        if name=="HaulLane":
            feature=(.5+.5*np.cos(X*2*np.pi*48))**8*.26
    height = feature*1.8 - joint*1.9 + value*.10*relief + micro*.07*relief
    gx=(np.roll(height,1,1)-np.roll(height,-1,1))*.56 + normal_source[:,:,0]*relief*.53
    gy=(np.roll(height,-1,0)-np.roll(height,1,0))*.56 + normal_source[:,:,1]*relief*.53
    divisor=np.sqrt(1+gx*gx+gy*gy)
    normals=np.stack([gx/divisor,gy/divisor,1/divisor],axis=2)*127.5+127.5
    shade=value*(5+10*relief)+cloud*5+grain*3+micro*2-joint*43+feature*10+tone
    color=np.array(rgb)+shade[:,:,None]-stain[:,:,None]*np.array([10,16,21])
    # Metallic red, ambient occlusion green, unused blue, smoothness alpha.
    gloss=np.clip(smooth+.06*cloud+.035*value+.1*feature-.20*joint-.12*stain,.06,.88)
    packed=np.stack([np.clip(metal+feature*metal*.15-joint*metal*.65,0,1), np.clip(.96-joint*.44-feature*.025+grain*.025,.25,1),np.zeros_like(X),gloss],axis=2)*255
    base=OUT/"Maps"
    write_image(base/(name+"_Base.jpg"),color,"base")
    write_image(base/(name+"_Normal.png"),normals,"normal")
    write_image(base/(name+"_Mask.png"),packed,"mask")


def dist(x,z,a,b):
    dx,dz=b[0]-a[0],b[1]-a[1]
    length=max(.01,dx*dx+dz*dz)
    t=np.clip(((x-a[0])*dx+(z-a[1])*dz)/length,0,1)
    return np.hypot(x-a[0]-t*dx,z-a[1]-t*dz)


def room_use(room):
    name=room["id"]; rng=rng_for(name)
    n=256
    outline=np.array([[p["x"],p["y"]] for p in room["outline"]])
    lo,hi=outline.min(0),outline.max(0)
    x,z=np.meshgrid(lo[0]+(np.arange(n)+.5)/n*(hi[0]-lo[0]),hi[1]-(np.arange(n)+.5)/n*(hi[1]-lo[1]))
    cloud=noise(rng,9,n,n)
    value=128+cloud*2.0
    marks=np.zeros_like(x)
    cart=name[0] in "PRX" or name in ("H09","H10","W02","W03","W06","W07","C05")
    wet=name in ("H07","H09","H10","W02","W03","W06","P07","P09")
    work=[np.array([f["pos"]["x"],f["pos"]["z"]]) for f in room["fixtures"]]
    for i,d in enumerate(room["doors"]):
        a=np.array([d["at"]["x"],d["at"]["z"]]); direct=np.array([d["direction"]["x"],d["direction"]["z"]])
        if np.dot(a,direct)<0: direct=-direct
        direct=direct/max(.001,np.linalg.norm(direct))
        bend=a-direct*min(np.linalg.norm(a)*.58,8)
        end=min(work,key=lambda w:np.linalg.norm(w-bend)*.6+np.linalg.norm(w)*.4) if work else a*.10
        end=end*.70
        for start,stop in ((a,bend),(bend,end)):
            distance=dist(x,z,start,stop)
            spread=1.1 if cart else 1.5
            marks=np.maximum(marks,np.exp(-distance**2/(2*spread**2)))
            if cart:
                value-=np.exp(-((distance-.62)/.17)**2)*(7+2*cloud)
        value-=np.exp(-((dist(x,z,a,bend)/.62)**2))*4
    value+=marks*(10+cloud*4)
    for i,w in enumerate(work):
        radius=np.hypot(x-w[0],z-w[1])
        if wet:
            v=np.exp(-((radius-(1.25+cloud*.45))/.26)**2)
            value-=v*(4+i%3)
        else:
            value-=np.exp(-((radius-(.8+.2*(i%4)))/.22)**2)*(3+i%3)
    image=Image.fromarray(pixel(value)).convert("RGB")
    draw=ImageDraw.Draw(image,"RGBA")
    for i in range(170):
        xx,yy=rng.integers(2,n-2,2)
        if rng.random()>.12+marks[yy,xx]*.82: continue
        dx,dy=rng.integers(-4,5,2)
        draw.line((xx,yy,xx+dx,yy+dy),fill=(63,67,68,45) if i%3 else (184,181,165,57),width=1)
    write_image(OUT/"Patterns"/(name+"_Use.png"),np.asarray(image),"detail",True)


def lane_use(name):
    rng=rng_for(name); n=256
    z,x=np.mgrid[:n,:n]/n
    cloud=noise(rng,12,n,n)
    value=128+(np.abs(x-.5)**2*4)*(-9+cloud*4)+cloud*2
    if name in ("Carts","Plant"):
        gauge=.16 if name=="Carts" else .22
        shift=.012*np.sin(z*2*np.pi)+.004*np.sin(z*6*np.pi)
        wheel=np.abs(x-.5-shift)-gauge
        value-=np.exp(-(wheel/.018)**2)*(15+3*cloud)
        value+=np.exp(-(wheel/.065)**2)*8
    else:
        value+=np.exp(-((x-.47-.065*np.sin(z*2*np.pi))/.16)**2)*(10+cloud*3)
    if name in ("Plant","Sterile"):
        value-=np.exp(-((np.abs(x-.50)-.39-cloud*.023)/.016)**2)*6
    image=Image.fromarray(pixel(value)).convert("RGB"); draw=ImageDraw.Draw(image,"RGBA")
    for i in range(100):
        xx,yy=rng.integers(6,n-6,2); dx,dy=rng.integers(-3,4,2)
        draw.line((xx,yy,xx+dx,yy+dy),fill=(69,68,62,48),width=1)
    write_image(OUT/"Patterns"/(name+"_Lane.png"),np.asarray(image),"detail")


if __name__=="__main__":
    for key,spec in FAMILIES.items(): tile(key,spec)
    rooms=json.loads((SOURCE/"level.json").read_text(encoding="utf-8-sig"))["rooms"]
    for room in rooms:
        if room["id"]!="F": room_use(room)
    for name in ("Foot","Carts","Sterile","Plant"): lane_use(name)
    print(f"Built {len(FAMILIES)} PBR families, {sum(r['id']!='F' for r in rooms)} dome use maps and 4 lane maps.")

