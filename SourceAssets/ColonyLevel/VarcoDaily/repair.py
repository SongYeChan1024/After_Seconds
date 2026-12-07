"""Reproduce the reviewed Daily prop FBXs with Blender 5.2.

    blender -b -P repair.py -- Duffel WashCaddy MeterCase
    blender -b -P repair.py -- --raw Duffel WashCaddy MeterCase

Outputs go to AFTER_SECONDS_PROP_REVIEW, or the current machine's temporary
review directory. Use the reviewed FBX at the existing asset path to retain
its GUID. Original albedo and normal PNGs are identical. These sizes preserve
the original bottom-centre pivot and intended horizontal game dimensions.
"""
import sys, os, math, json, importlib.util, collections
sys.dont_write_bytecode=True
from pathlib import Path
from mathutils import Vector, Matrix
import bpy,bmesh,numpy as np
base=Path(__file__).resolve().parent
repo=base.parents[2]
sp=importlib.util.spec_from_file_location('daily_repair_common',base/'convert.py')
daily=importlib.util.module_from_spec(sp);sp.loader.exec_module(daily)
# Stage a reviewable build. FBX files and images are checked before replacing game assets.
work=Path(os.environ.get('AFTER_SECONDS_PROP_REVIEW',str(Path(os.environ['TEMP'])/'as-level-5030cd/varco-repair-trials')))
work.mkdir(parents=True,exist_ok=True)
args=sys.argv[sys.argv.index('--')+1:] if '--' in sys.argv else []
raw='--raw' in args
group=[arg for arg in args if arg!='--raw'] or ['Duffel','WashCaddy','MeterCase']
levels={'Duffel':2600,'WashCaddy':6200,'MeterCase':2600}
sizes={'Duffel':.58,'WashCaddy':.36,'MeterCase':.44}
angles={'Duffel':-15.5,'WashCaddy':0,'MeterCase':0}
# Use the raw orientation to decide the 90-degree step, even if a rounded low mesh happens to flip it.
def pose(o,length):
 pts=daily.mesh_points(o.data);a=math.radians(angles[current]);r=daily.mesh_points(ref.data) if ref is not None else pts
 co,si=math.cos(a),math.sin(a)
 x=r[:,0]*co-r[:,1]*si;y=r[:,0]*si+r[:,1]*co
 if np.ptp(y)>np.ptp(x):a+=math.pi/2
 o.data.transform(Matrix.Rotation(a,4,'Z'));p=daily.mesh_points(o.data)
 lo=p.min(0);hi=p.max(0);origin=Vector(((lo[0]+hi[0])/2,(lo[1]+hi[1])/2,lo[2]))
 scale=length/(hi[0]-lo[0]);o.data.transform(Matrix.Scale(scale,4)@Matrix.Translation(-origin))
 return math.degrees(a)
def topology(obj):
 bm=bmesh.new();bm.from_mesh(obj.data)
 bmesh.ops.remove_doubles(bm,verts=bm.verts[:],dist=1e-6*max(obj.dimensions))
 edges=list(bm.edges);vert=list(bm.verts);faces=list(bm.faces);bd=[e for e in edges if e.is_boundary]
 report={'triangles':daily.triangles(obj.data),'weldedVertices':len(vert),'boundaryEdges':len(bd),'boundaryLength':sum(e.calc_length() for e in bd),'overConnectedEdges':sum(len(e.link_faces)>2 for e in edges),'degenerates':sum(f.calc_area()<1e-12 for f in faces),'uvLayers':len(obj.data.uv_layers),'finiteUV':all(math.isfinite(c) for u in obj.data.uv_layers.active.data for c in u.uv),'slotCount':len(obj.data.materials)}
 bm.free();return report

def discard_zero_volume_fragments(obj):
 mesh=obj.data
 # A thin brush strand can collapse to two opposite coincident triangles. FBX import
 # discards one of them and leaves a spurious open face. Remove only isolated pairs.
 bm=bmesh.new();bm.from_mesh(mesh);bm.verts.index_update()
 buckets={}
 for face in bm.faces:
  key=tuple(sorted(v.index for v in face.verts))
  buckets.setdefault(key,[]).append(face)
 removed=[]
 for faces in buckets.values():
  if len(faces)==2 and all(len(v.link_faces)==2 for v in faces[0].verts):
   removed.extend(faces)
 if removed:
  empty={v for f in removed for v in f.verts}
  bmesh.ops.delete(bm,geom=list(empty),context='VERTS')
  bm.to_mesh(mesh);mesh.update()
 bm.free()
 return len(removed)

def pics(obj,name):
 scene=bpy.context.scene
 views=orig_pics(obj,name); cam=scene.camera;span=max(obj.dimensions);center=Vector((0,0,obj.dimensions.z*.5))
 # The input model is hidden, so the same camera and lights show a fair high/low comparison.
 def use(tag,vec,zoom):
  cam.data.ortho_scale=span*zoom
  cam.location=center+Vector(vec).normalized()*span*3
  cam.rotation_euler=(center-cam.location).to_track_quat('-Z','Y').to_euler()
  scene.render.filepath=str(daily.REVIEW/(name+'_'+tag+'.jpg'));bpy.ops.render.render(write_still=True)
 use('Close',(1,-1.4,.8),.84)
 old=list(obj.data.materials);mat=bpy.data.materials.new('Neutral clay');mat.diffuse_color=(.57,.57,.57,1);mat.use_nodes=True
 p=mat.node_tree.nodes.get('Principled BSDF');p.inputs['Base Color'].default_value=(.57,.57,.57,1);p.inputs['Roughness'].default_value=.68
 for i in range(len(old)):obj.data.materials[i]=mat
 use('Clay',(1,-1.4,.8),1.35)
 for i,m in enumerate(old):obj.data.materials[i]=m
 return views
orig_pics=daily.take_views;daily.take_views=pics
for current in group:
 mode='raw' if raw else str(levels[current])
 dest=work/mode/current;dest.mkdir(parents=True,exist_ok=True);assets=dest/'assets';assets.mkdir(exist_ok=True)
 daily.RAW=base/'Raw'
 f=daily.RAW/current/(current+'.glb')
 if not f.exists():f=f.with_name('result.glb')
 bpy.ops.wm.read_factory_settings(use_empty=True);bpy.ops.import_scene.gltf(filepath=str(f))
 objs=[o for o in bpy.context.scene.objects if o.type=='MESH'];bpy.ops.object.select_all(action='DESELECT')
 for o in objs:o.select_set(True)
 o=objs[0];bpy.context.view_layer.objects.active=o
 if len(objs)>1:bpy.ops.object.join()
 world=o.matrix_world.copy();o.parent=None;o.matrix_world=world;bpy.ops.object.transform_apply(location=True,rotation=True,scale=True)
 for other in list(bpy.context.scene.objects):
  if other!=o:bpy.data.objects.remove(other,do_unlink=True)
 o.name=o.data.name=current
 ref=o.copy();ref.data=o.data.copy();ref.hide_render=True
 rstats=topology(o)
 if mode!='raw':
  daily.clean(o,1e-6*max(o.dimensions))
  target=int(mode)
  for _ in range(8):
   count=daily.triangles(o.data)
   if count<=target+1:break
   mod=o.modifiers.new('Closed topology reduction','DECIMATE');mod.ratio=target/count if current=='WashCaddy' else max(.50,target/count);mod.use_collapse_triangulate=True
   bpy.ops.object.modifier_apply(modifier=mod.name);daily.clean(o,1e-7*max(o.dimensions))
 if mode!='raw' and current=='WashCaddy':print('ZERO_VOLUME_DISCARDED',current,discard_zero_volume_fragments(o),flush=True)
 lowstats=topology(o)
 daily.REVIEW=dest;daily.UNITY_OUT=assets
 angle=pose(o,sizes[current]);bpy.context.view_layer.update()
 tx=daily.export_textures(o,current)
 bpy.ops.export_scene.fbx(filepath=str(assets/(current+'.fbx')),use_selection=True,object_types={'MESH'},axis_forward='-Z',axis_up='Y',apply_unit_scale=True,bake_space_transform=True,bake_anim=False,add_leaf_bones=False,mesh_smooth_type='FACE',path_mode='STRIP')
 pics(o,current)
 data={'id':current,'target':mode,'rawTopology':rstats,'gameTopology':lowstats,'dimensions':list(o.dimensions),'yaw':angle,'textures':tx}
 (dest/'proof.json').write_text(json.dumps(data,indent=2));print('PROOF',current,mode,rstats['boundaryEdges'],lowstats,flush=True)

