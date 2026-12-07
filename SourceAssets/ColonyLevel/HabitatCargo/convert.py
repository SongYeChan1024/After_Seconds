"""Blender 5.x: blender -b -t 4 -P convert.py -- LinenCageCart <QA image folder>
Writes each model's two metric FBX levels, three PBR maps, and its conversion report.
Compare the post-export FBX against its original GLB from two identical angles.
"""
import sys, json, hashlib, math
from pathlib import Path
import bpy, bmesh, numpy as np
import OpenImageIO as oi
from mathutils import Matrix, Vector

HERE = Path(__file__).resolve().parent
OUT = HERE.parents[2] / 'Unity/After_Seconds_Build_V0.01/Assets/Afrer_Seconds/05.Model/Props/HabitatCargo'
TARGETS = {'LinenCageCart': (1.68, 8800, 2800), 'InsulatedMealDolly': (1.47, 7200, 2300)}
name, screenshot_dir, *opts = sys.argv[sys.argv.index('--')+1:]
height, near, far = TARGETS[name]
screens = Path(screenshot_dir)
screens.mkdir(parents=True, exist_ok=True)
OUT.mkdir(parents=True, exist_ok=True)
raw = HERE / 'raw' / name / (name+'.glb')
report = {'model': name, 'sourceSha256': hashlib.sha256(raw.read_bytes()).hexdigest()}

def points(mesh):
    data=np.empty(len(mesh.vertices)*3, dtype='f')
    mesh.vertices.foreach_get('co',data)
    return data.reshape(-1,3)

def triangles(obj):
    obj.data.calc_loop_triangles()
    return len(obj.data.loop_triangles)

def activate(obj):
    bpy.ops.object.select_all(action='DESELECT')
    obj.select_set(True)
    bpy.context.view_layer.objects.active=obj

def maps(material):
    bsdf=next(n for n in material.node_tree.nodes if n.type=='BSDF_PRINCIPLED')
    def image(socket):
        node=socket.links[0].from_node
        if node.type=='TEX_IMAGE': return node.image
        return image(node.inputs['Color'] if node.type=='NORMAL_MAP' else node.inputs[0])
    return [image(bsdf.inputs[s]) for s in ('Base Color','Normal','Roughness')]

def game_material(level=''):
    result=bpy.data.materials.new(name+' review'); result.use_nodes=True
    tree=result.node_tree
    bsdf=next(n for n in tree.nodes if n.type=='BSDF_PRINCIPLED')
    def tex(s,space):
        n=tree.nodes.new('ShaderNodeTexImage')
        n.image=bpy.data.images.load(str(OUT/(name+level+'_'+s+'.png')))
        n.image.colorspace_settings.name=space
        return n
    base=tex('Albedo','sRGB');normal=tex('Normal','Non-Color');mask=tex('MetallicGloss','Non-Color')
    norm=tree.nodes.new('ShaderNodeNormalMap'); sep=tree.nodes.new('ShaderNodeSeparateColor')
    inv=tree.nodes.new('ShaderNodeMath'); inv.operation='SUBTRACT';inv.inputs[0].default_value=1
    for a,b in [(base.outputs['Color'],bsdf.inputs['Base Color']),(normal.outputs['Color'],norm.inputs['Color']),(norm.outputs[0],bsdf.inputs['Normal']),(mask.outputs['Color'],sep.inputs[0]),(sep.outputs[0],bsdf.inputs['Metallic']),(mask.outputs['Alpha'],inv.inputs[1]),(inv.outputs[0],bsdf.inputs['Roughness'])]:
        tree.links.new(a,b)
    return result

def capture(obj,tag):
    sc=bpy.context.scene
    sc.render.engine='CYCLES';sc.cycles.samples=5;sc.cycles.use_denoising=True
    sc.render.resolution_x=440;sc.render.resolution_y=500;sc.render.resolution_percentage=100
    sc.render.film_transparent=True
    sc.render.image_settings.file_format='PNG';sc.render.image_settings.color_mode='RGBA'
    center=Vector((0,0,height*.5)); world=sc.world
    if not sc.camera:
        world=bpy.data.worlds.new('Inspection');sc.world=world;world.use_nodes=True
        bg=world.node_tree.nodes.get('Background');bg.inputs['Color'].default_value=(.69,.72,.76,1);bg.inputs['Strength'].default_value=.65
        for off,power in [((1,-2,3),150),((-2,1,2),105),((1,2,0),35)]:
            l=bpy.data.lights.new('Softbox','AREA');l.energy=power*height**2;l.shape='DISK';l.size=2*height
            o=bpy.data.objects.new('Softbox',l);sc.collection.objects.link(o);o.location=center+Vector(off)*height
            o.rotation_euler=(center-o.location).to_track_quat('-Z','Y').to_euler()
        cam=bpy.data.cameras.new('Camera');cam.type='ORTHO';cam.ortho_scale=max(max(obj.dimensions)*1.36,height*1.36)
        sc.camera=bpy.data.objects.new('Camera',cam);sc.collection.objects.link(sc.camera)
    for tag2,d in [('A',(1.35,-2.15,.7)),('B',(-1.35,2.15,.65))]:
        cam=sc.camera;cam.location=center+Vector(d).normalized()*height*3
        cam.rotation_euler=(center-cam.location).to_track_quat('-Z','Y').to_euler()
        sc.render.filepath=str(screens/(name+'-'+tag+'-'+tag2+'.png'))
        bpy.ops.render.render(write_still=True)

def decimate(obj,target):
    activate(obj)
    mod=obj.modifiers.new('Preserve silhouette','DECIMATE');mod.ratio=target/triangles(obj);mod.use_collapse_triangulate=True
    bpy.ops.object.modifier_apply(modifier=mod.name)
def export(obj,suffix):
    activate(obj);obj.name=obj.data.name=name+suffix
    path=OUT/(name+suffix+'.fbx')
    bpy.ops.export_scene.fbx(filepath=str(path),use_selection=True,object_types={'MESH'},axis_forward='-Z',axis_up='Y',
        bake_anim=False,add_leaf_bones=False,path_mode='STRIP',mesh_smooth_type='FACE',use_tspace=True,
        apply_unit_scale=True,bake_space_transform=True)
    return path

def bake(high,low,level='',resolution=2048):
    # The source atlas has many tiny discontinuous charts. Collapsing 500k triangles
    # while interpolating those UVs smears the belts and blankets. Reproject the
    # source surface onto coherent game charts, then derive the far mesh from them.
    activate(low)
    for uv in list(low.data.uv_layers): low.data.uv_layers.remove(uv)
    low.data.uv_layers.new(name='CargoUV')
    bpy.ops.object.mode_set(mode='EDIT');bpy.ops.mesh.select_all(action='SELECT')
    bpy.ops.uv.smart_project(angle_limit=math.radians(70),island_margin=.003,
        margin_method='FRACTION',area_weight=.2,scale_to_bounds=False)
    bpy.ops.object.mode_set(mode='OBJECT')
    mat=high.data.materials[0];srcmaps=maps(mat);st=mat.node_tree
    out=next(n for n in st.nodes if n.type=='OUTPUT_MATERIAL')
    old=out.inputs['Surface'].links[0].from_socket
    e=st.nodes.new('ShaderNodeEmission')
    target=bpy.data.materials.new('Bake target');target.use_nodes=True
    low.data.materials.clear();low.data.materials.append(target)
    nt=target.node_tree; node=nt.nodes.new('ShaderNodeTexImage');nt.nodes.active=node
    sc=bpy.context.scene;sc.cycles.samples=1;sc.render.bake.margin=8 if resolution>512 else 3
    sc.render.bake.use_selected_to_active=True;sc.render.bake.cage_extrusion=.011 if not level else .018
    sc.render.bake.max_ray_distance=.05 if not level else .07
    high.select_set(True);low.select_set(True);bpy.context.view_layer.objects.active=low
    result={}
    for suffix,texture,kind in [('Albedo',srcmaps[0],'EMIT'),('MetallicGloss',srcmaps[2],'EMIT'),('Normal',srcmaps[1],'NORMAL')]:
        img=bpy.data.images.new(name+level+suffix,resolution,resolution,alpha=True)
        img.colorspace_settings.name='sRGB' if suffix=='Albedo' else 'Non-Color'
        img.generated_color=(.5,.5,1,1) if suffix=='Normal' else (0,0,0,1)
        node.image=img;nt.nodes.active=node
        if kind=='EMIT':
            tex=st.nodes.new('ShaderNodeTexImage');tex.image=texture
            st.links.new(tex.outputs['Color'],e.inputs['Color']);st.links.new(e.outputs[0],out.inputs['Surface'])
        else:st.links.new(old,out.inputs['Surface'])
        bpy.ops.object.bake(type=kind,use_clear=False)
        if suffix=='MetallicGloss':
            arr=np.empty(resolution*resolution*4,dtype='f');img.pixels.foreach_get(arr);a=arr.reshape(-1,4)
            orm=a.copy();a[:,0]=orm[:,2];a[:,1]=orm[:,0];a[:,2]=0;a[:,3]=1-orm[:,1]
            img.pixels.foreach_set(arr)
        img.file_format='PNG';img.filepath_raw=str(OUT/(name+level+'_'+suffix+'.png'));img.save()
        node.image=None;bpy.data.images.remove(img)
        if kind=='EMIT':st.nodes.remove(tex)
        result[suffix]={'sourcePixels':list(texture.size),'gamePixels':[resolution,resolution]}
    st.links.new(old,out.inputs['Surface']);st.nodes.remove(e)
    return result

def roundtrip(path,mat):
    bpy.ops.import_scene.fbx(filepath=str(path),use_custom_normals=True)
    obj=next(o for o in bpy.context.selected_objects if o.type=='MESH')
    obj.data.materials.clear();obj.data.materials.append(mat)
    bpy.context.view_layer.update()
    return obj,{'triangles':triangles(obj),'widthDepthHeightMetres':[round(x,4) for x in obj.dimensions],
                'uvLayers':len(obj.data.uv_layers),'slots':len(obj.data.materials),'fbxBytes':path.stat().st_size}

def extend_far_border():
    # Missed projection rays leave uncoloured texels; even one empty texel can
    # bleed black under mip filtering. Extend from valid neighbours coherently
    # across colour, tangent normals and masks instead of blurring valid pixels.
    tags=('Albedo','Normal','MetallicGloss')
    paths=[OUT/(name+'_LOD1_'+s+'.png') for s in tags]
    planes=[oi.ImageBuf(str(f)).get_pixels(oi.UINT8) for f in paths]
    valid=np.max(planes[0][:,:,:3],axis=2)>2
    row,col=valid.shape
    for _ in range(14):
        before=valid.copy();added=np.zeros_like(valid)
        for dy,dx in [(0,-1),(0,1),(-1,0),(1,0),(-1,-1),(1,1)]:
            y=slice(max(0,dy),min(row,row+dy));x=slice(max(0,dx),min(col,col+dx))
            sy=slice(max(0,-dy),min(row,row-dy));sx=slice(max(0,-dx),min(col,col-dx))
            mask=~before[y,x]&~added[y,x]&before[sy,sx]
            for plane in planes: plane[y,x][mask]=plane[sy,sx][mask]
            added[y,x]|=mask
        valid|=added
    for p,a in zip(paths,planes):
        out=oi.ImageOutput.create(str(p))
        out.open(str(p),oi.ImageSpec(col,row,a.shape[2],oi.UINT8));out.write_image(a);out.close()

bpy.ops.wm.read_factory_settings(use_empty=True)
if opts==['--refresh-far']:
    extend_far_border()
    far_obj,_=roundtrip(OUT/(name+'_LOD1.fbx'),game_material('_LOD1'))
    capture(far_obj,'far')
    sys.exit(0)
bpy.ops.import_scene.gltf(filepath=str(raw))
obj=next(o for o in bpy.context.scene.objects if o.type=='MESH');activate(obj)
world=obj.matrix_world.copy();obj.parent=None;obj.matrix_world=world
bpy.ops.object.transform_apply(location=True,rotation=True,scale=True)
mesh=obj.data;report['sourceTriangles']=triangles(obj)
# Minimum-area footprint, independent of the angle VARCO chose. The long edge lies on X in both FBX levels.
pts=points(mesh)[::7,:2]
def area(turn):
    t=math.radians(turn);c=math.cos(t);s=math.sin(t)
    return np.ptp(pts[:,0]*c-pts[:,1]*s)*np.ptp(pts[:,0]*s+pts[:,1]*c)
turn=min(np.arange(-45,45,.5),key=area)
mesh.transform(Matrix.Rotation(math.radians(turn),4,'Z'))
pts=points(mesh)
if np.ptp(pts[:,1])>np.ptp(pts[:,0]):mesh.transform(Matrix.Rotation(math.pi/2,4,'Z'))
pts=points(mesh);low,high=pts.min(0),pts.max(0);center=(low+high)*.5
mesh.transform(Matrix.Scale(height/(high[2]-low[2]),4) @ Matrix.Translation(Vector((-center[0],-center[1],-low[2]))))
mesh.update();bpy.context.view_layer.update()
capture(obj,'original')
high=obj.copy();high.data=mesh.copy();bpy.context.scene.collection.objects.link(high)
# Weld coincident POSITION vertices only; corner UV data and tile seams remain on loops.
bm=bmesh.new();bm.from_mesh(mesh)
bmesh.ops.remove_doubles(bm,verts=bm.verts[:],dist=height*.000001)
bm.to_mesh(mesh);bm.free();mesh.update()
decimate(obj,near);report['maps']=bake(high,obj)
path=export(obj,'')
decimate(obj,far);report['farMaps']=bake(high,obj,'_LOD1',512)
extend_far_border()
path2=export(obj,'_LOD1')
bpy.data.objects.remove(high,do_unlink=True)
bpy.data.objects.remove(obj,do_unlink=True)
for tag,fp in [('near',path),('far',path2)]:
    game=game_material('' if tag=='near' else '_LOD1')
    restored,report[tag]=roundtrip(fp,game)
    if report[tag]['uvLayers']<1:raise RuntimeError('Missing exported UVs')
    capture(restored,tag)
    bpy.data.objects.remove(restored,do_unlink=True)
(HERE/'raw'/name/'conversion.json').write_text(json.dumps(report,indent=2)+'\n',encoding='utf8')
print('CONVERSION_OK',name,report['near'],report['far'],flush=True)

