"""Project subtle catalogue markings into the existing UV atlas of the two archive props.

Blender extraction: blender -b -t 2 --python research_finish.py -- extract ID path.fbx out.npz
Painting/diagnosis: python research_finish.py paint ID out.npz original_Albedo.png output_directory
Ordered previews use the exact game mesh and camera: blender -b -t 2 --python research_finish.py
  -- review ID path.fbx source_Albedo.png output_path.jpg
Run from a staging copy of the game albedo. Preserve the original service GLB and Unity .meta.
"""
from pathlib import Path
import sys

import numpy as np


def extract(asset, out):
    import bpy
    from mathutils import Vector
    bpy.ops.wm.read_factory_settings(use_empty=True)
    source = Path(asset)
    if source.suffix.lower() == ".fbx":
        bpy.ops.import_scene.fbx(filepath=str(source))
    else:
        bpy.ops.import_scene.gltf(filepath=str(source))
    obs = [o for o in bpy.context.scene.objects if o.type == "MESH"]
    verts, uvs = [], []
    for obj in obs:
        mesh = obj.data
        mesh.calc_loop_triangles()
        uv = mesh.uv_layers.active
        for t in mesh.loop_triangles:
            verts.append([tuple(obj.matrix_world @ mesh.vertices[i].co) for i in t.vertices])
            uvs.append([tuple(uv.data[j].uv) for j in t.loops])
    xyz = np.array(verts)
    lo,hi=xyz.min(axis=(0,1)),xyz.max(axis=(0,1))
    xyz = (xyz - lo) / np.maximum(hi-lo,1e-6)
    np.savez(out, xyz=xyz.astype("f4"), uv=np.array(uvs,dtype="f4"), bounds=np.array([lo,hi]))


def raster(tri, width, height):
    p=tri*np.array([width,height],dtype="f4")
    lo=np.maximum(np.floor(p.min(0)).astype(int),0)
    hi=np.minimum(np.ceil(p.max(0)).astype(int)+1,(width,height))
    if np.any(hi<=lo):return None
    yy,xx=np.mgrid[lo[1]:hi[1],lo[0]:hi[0]]
    a,b,c=p
    ab,ac=b-a,c-a
    det=ab[0]*ac[1]-ab[1]*ac[0]
    if abs(det)<1e-7:return None
    dx,dy=xx+.5-a[0],yy+.5-a[1]
    v=(dx*ac[1]-dy*ac[0])/det
    w=(ab[0]*dy-ab[1]*dx)/det
    u=1-v-w
    good=(u>=-.001)&(v>=-.001)&(w>=-.001)
    if not np.any(good):return None
    return yy[good],xx[good],np.stack((u[good],v[good],w[good]),axis=1)


def ortho(xyz, uv, color, axes, dst):
    from PIL import Image,ImageDraw
    n=440; ii,jj,kk=axes
    z=np.full((n,n),-50.0); canvas=np.full((n,n,3),196, dtype=np.uint8)
    h,w=color.shape[:2]
    for P,T in zip(xyz,uv):
        res=raster(P[:,[ii,jj]]*.86+.07,n,n)
        if res is None:continue
        y,x,b=res;depth=b@P[:,kk];near=depth>=z[y,x]
        t=b@T
        px=np.clip((t[:,0]*w).astype(int),0,w-1)
        py=np.clip(((1-t[:,1])*h).astype(int),0,h-1)
        y,x,depth,px,py=(v[near] for v in (y,x,depth,px,py))
        z[y,x]=depth;canvas[y,x]=color[py,px,:3]
    im=Image.fromarray(canvas[::-1]);d=ImageDraw.Draw(im)
    for i in range(1,10):
        q=round((.07+i*.086)*n);d.text((q,n-22),str(i),fill="black");d.text((6,n-q),str(i),fill="black")
    im.save(dst)


def line(draw, pts, fill, width):
    draw.line(pts,fill=fill,width=width,joint="curve")


def ledger_plate():
    from PIL import Image, ImageDraw
    im=Image.new("RGBA",(600,800),(0,0,0,0));d=ImageDraw.Draw(im)
    faded=(69,78,73,172); faint=(91,96,83,118); pencil=(77,78,67,150)
    d.rectangle((38,42,557,745),outline=faint,width=4)
    d.rectangle((51,58,550,146),outline=faded,width=5)
    # Masked register strip, short ticks and an unnumbered accession stamp.
    d.rectangle((74,78,255,91),fill=(54,55,48,188));d.rectangle((74,107,213,114),fill=faint)
    d.ellipse((396,73,518,127),outline=(125,65,56,156),width=6)
    d.ellipse((408,81,504,119),outline=(136,66,55,113),width=2)
    for i in range(6):
        x=66+(i%2)*246;y=194+(i//2)*158
        d.rectangle((x,y,x+218,y+130),outline=faded,width=7)
        d.rectangle((x+15,y+15,x+53,y+53),outline=faded,width=6)
        if i in (0,2,3):
            line(d,[(x+21,y+35),(x+31,y+45),(x+50,y+21)],pencil,7)
        line(d,[(x+68,y+34),(x+185,y+34)],faint,6)
        line(d,[(x+18,y+77),(x+195,y+77)],faint,5)
        line(d,[(x+18,y+100),(x+140+(i%3)*15,y+100)],faint,4)
    d.rectangle((71,695,202,706),fill=(54,55,48,171))
    return np.asarray(im,dtype=np.float32)


def slide_plate():
    from PIL import Image,ImageDraw,ImageOps,ImageFilter
    im=Image.new("RGBA",(300,210),(227,217,183,255));d=ImageDraw.Draw(im)
    d.rounded_rectangle((12,12,287,197),12,outline=(106,100,84,255),width=4)
    d.rectangle((43,34,257,169), fill=(56,70,73,255))
    # The same exposure is seen in the actual carrier and on its frosted projection glass.
    # This project-authored archival photograph is a crop of the unoccupied H06 Unity scene.
    archive=Image.open(Path(__file__).with_name("research_slide_plate.png")).convert("L")
    archive=ImageOps.fit(archive,(199,121),method=Image.Resampling.LANCZOS)
    archive=ImageOps.autocontrast(archive,cutoff=1).filter(ImageFilter.GaussianBlur(.6))
    archive=ImageOps.colorize(archive,black=(45,53,57),white=(174,178,153))
    im.paste(archive,(52,41))
    d.rectangle((229,179,264,182),fill=(139,80,61,255))
    return np.asarray(im,dtype=np.float32)


def paint(name, mesh, albedo, output):
    from PIL import Image
    out=Path(output);out.mkdir(parents=True,exist_ok=True)
    m=np.load(mesh);xyz,uv=m["xyz"],m["uv"]
    original=np.asarray(Image.open(albedo).convert("RGB")).copy();h,w=original.shape[:2]
    for axes,side in [((0,1,2),"top"),((0,2,1),"front"),((1,2,0),"side")]:
        ortho(xyz,uv,original,axes,out/(name+"-original-"+side+".jpg"))
    rgb=original.astype("f4")
    changed=np.zeros((h,w),bool)
    pattern=ledger_plate() if name=="LedgerCradle" else slide_plate()
    for P,T in zip(xyz,uv):
        atlas=np.column_stack((T[:,0],1-T[:,1]));pix=raster(atlas,w,h)
        if pix is None:continue
        py,px,b=pix
        x,y,z=(b@P).T
        nn=np.cross(P[1]-P[0],P[2]-P[0])
        n=nn/(np.linalg.norm(nn)+1e-9)
        color=original[py,px].astype(float);v=color.mean(1)
        if name=="LedgerCradle":
            # Source canonical bounds and selected leaf validated against the top-view coordinate grid.
            u=(x-.521)/.307;vv=(.862-y)/.731
            mask=(n[2]>.36)&(z>.39)&(v>126)&(color[:,0]>=color[:,2]*1.015)
        else:
            # Preserve the cream carrier. Its existing dark insert projects from the +Y wall.
            u=(x-.543)/.178;vv=(.952-y)/.071
            mask=(n[2]>.20)&(z>.28)&(z<.49)&(v<191)
            # The same optical density sits very faintly on the frosted viewing glass.
            qx=(y-.260)/.478;qy=(.817-z)/.283
            pane=(n[0]>.25)&(x>.63)&(v>117)&(np.abs(color[:,0]-color[:,2])<37)&(qx>=0)&(qx<=1)&(qy>=0)&(qy<=1)
            if np.any(pane):
                y1,x1=py[pane],px[pane]
                sample=pattern[np.clip(((.16+.67*qy[pane])*(pattern.shape[0]-1)).astype(int),0,pattern.shape[0]-1),np.clip(((.15+.70*qx[pane])*(pattern.shape[1]-1)).astype(int),0,pattern.shape[1]-1),:3].mean(1)
                edge=np.minimum.reduce([qx[pane],1-qx[pane],qy[pane],1-qy[pane]])
                strength=np.clip(edge/.105,0,1)*.44
                scale=1+((sample/115)-1)*strength
                rgb[y1,x1]=original[y1,x1]*scale[:,None]
                changed[y1,x1]|=np.abs(scale-1)>.025
        valid=mask&(u>=0)&(u<=1)&(vv>=0)&(vv<=1)
        if not np.any(valid):continue
        py,px,u,vv=[d[valid] for d in (py,px,u,vv)]
        pp=pattern[np.clip((vv*(pattern.shape[0]-1)).astype(int),0,pattern.shape[0]-1),np.clip((u*(pattern.shape[1]-1)).astype(int),0,pattern.shape[1]-1)]
        a=pp[:,3:4]/255
        if name=="LedgerCradle":
            # Absorbed ink keeps the recorded illumination and the existing paper grain.
            color=original[py,px]*(1-a)+original[py,px]*(pp[:,:3]/215)*a
        else:
            lum=original[py,px].mean(1,keepdims=True);color=original[py,px]*(1-a)+pp[:,:3]*(.68+.32*lum/180)*a
        rgb[py,px]=np.clip(color,0,255);changed[py,px]|=a[:,0]>.10
    Image.fromarray(np.uint8(rgb)).save(out/(name+"_Albedo.png"))
    for axes,side in [((0,1,2),"top"),((0,2,1),"front"),((1,2,0),"side")]:
        ortho(xyz,uv,np.uint8(rgb),axes,out/(name+"-finished-"+side+".jpg"))
    print(name,"changed UV texels",int(changed.sum()),"atlas",w,h,"bounds",m["bounds"].tolist())


def review(name, asset, albedo, dst):
    import bpy
    from mathutils import Vector
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.fbx(filepath=str(asset))
    scene=bpy.context.scene;scene.render.engine="CYCLES";scene.cycles.samples=12
    scene.cycles.use_denoising=True
    obs=[o for o in scene.objects if o.type=="MESH"]
    p=np.array([tuple(o.matrix_world@Vector(c)) for o in obs for c in o.bound_box])
    lo,hi=p.min(0),p.max(0);span=float((hi-lo).max());center=Vector((lo+hi)/2)
    mat=bpy.data.materials.new("Reviewed game atlas");mat.use_nodes=True
    tex=mat.node_tree.nodes.new("ShaderNodeTexImage");tex.image=bpy.data.images.load(str(albedo))
    shader=mat.node_tree.nodes.get("Principled BSDF");shader.inputs["Roughness"].default_value=.70
    mat.node_tree.links.new(tex.outputs["Color"],shader.inputs["Base Color"])
    for obj in obs:obj.data.materials.clear();obj.data.materials.append(mat)
    world=bpy.data.worlds.new("Soft grey");scene.world=world;world.use_nodes=True
    world.node_tree.nodes["Background"].inputs[0].default_value=(.52,.54,.55,1)
    world.node_tree.nodes["Background"].inputs[1].default_value=.7
    for d,power in [((1,-2,3),130),((-2,1.4,1.8),90)]:
        light=bpy.data.lights.new("Area","AREA");light.energy=power*span**2;light.size=span*2
        obj=bpy.data.objects.new("Area",light);scene.collection.objects.link(obj)
        obj.location=center+Vector(d)*span;obj.rotation_euler=(center-obj.location).to_track_quat("-Z","Y").to_euler()
    cam=bpy.data.cameras.new("Close-up");obj=bpy.data.objects.new("Close-up",cam);scene.collection.objects.link(obj);scene.camera=obj
    cam.type="ORTHO";cam.ortho_scale=span*1.30;cam.clip_start=.001
    direction=(.44,-1.15,2.4) if name=="LedgerCradle" else (1.65,1.20,1.33)
    obj.location=center+Vector(direction)*span;obj.rotation_euler=(center-obj.location).to_track_quat("-Z","Y").to_euler()
    scene.render.resolution_x=720;scene.render.resolution_y=600;scene.render.resolution_percentage=100
    scene.render.image_settings.file_format="JPEG";scene.render.image_settings.quality=90
    scene.render.filepath=str(dst);bpy.ops.render.render(write_still=True)


if __name__=="__main__":
    args=sys.argv[sys.argv.index("--")+1:] if "--" in sys.argv else sys.argv[1:]
    if args[0]=="extract":extract(args[2],args[3])
    elif args[0]=="paint":paint(*args[1:])
    elif args[0]=="review":review(*args[1:])
    else:raise ValueError("Use extract, paint or review")

