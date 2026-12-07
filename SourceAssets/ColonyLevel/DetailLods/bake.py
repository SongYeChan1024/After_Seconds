"""Rebuild the verified furniture variants with Blender 5.2 (headless).

    blender -b -P bake.py

Input FBXs and their Unity importer metadata remain in place. The nearest-tier
output for the bunk is its author's LOD1 reduced one loose component at a time.
This avoids removing its slender rails while simplifying the surrounding plates.
"""
import bpy,math,json,collections
from pathlib import Path
from mathutils import Vector
from mathutils.bvhtree import BVHTree
root=Path(__file__).resolve().parents[3]
assets=root/'Unity/After_Seconds_Build_V0.01/Assets/Afrer_Seconds/05.Model'
prop=assets
folder=assets/'Environment/Colony/DetailLods'
folder.mkdir(parents=True,exist_ok=True)
SKUS={'SF_PrivacyCurtain':.42,'RD_LivingDesk':.50,'BS_AccessionBench':.47,'SF_SR_ShiftEquipment':.48}
SERVICE={
 'U07_PressureGauge':.18,'U06_WallVentGrille':.21,'CFD_InspectionBox':.32,'SC_GearLockers':.32,
 'RD_TrayDishwasher':.32,'SF_TransferNurseDesk':.35,'SF_BriefingTable':.35,'OD_ReceivingInspection':.35,
 'OD_SealedMealCart':.28,'SC_VideoWall':.34,'SC_OperatorDesk_A':.32,'SC_OperatorDesk_B':.32,'SF_CentralVideoWall':.32}
SERVICE.update({'RD_WaitingBench':.28,'SC_TaskChair':.27,'ID_SlideScanner':.33,'RD_MealTransportCart':.32,
 'F1_KitchenCounter':.35,'BL_ConferenceTable':.35})  # OD_SealedMealInspection: hand-built, see HabitatDetail/C
SERVICE.update({'BL_PresentationBoard':.48,'SF_TaskChair':.50,'P04_RecordsCabinet':.52,'F1_InspectionCounter':.50})
SKUS.update(SERVICE)
def meshdata(o):
 m=o.data;m.calc_loop_triangles()
 return ([o.matrix_world@v.co for v in m.vertices],[list(p.vertices) for p in m.loop_triangles],
         [m.polygons[t.polygon_index].material_index for t in m.loop_triangles])
def proof(old,new):
 a,t,ma=old;b,g,mb=new
 tree1=BVHTree.FromPolygons(a,t,all_triangles=True);tree2=BVHTree.FromPolygons(b,g,all_triangles=True)
 samples=[];errsum=0.;hit=0;materials=0
 for look in ((1,0,0),(0,1,0),(0,0,1),(1,1,1),(1,1,-1),(-1,1,1),(1,-1,1)):
  n=Vector(look).normalized();right=n.cross(Vector((0,1,0)) if abs(n.z)>.9 else Vector((0,0,1))).normalized();up=right.cross(n)
  U=[v.dot(right) for v in a];V=[v.dot(up) for v in a];D=[v.dot(n) for v in a]
  left,down=min(U),min(V);size=max(max(U)-left,max(V)-down);maxd=max(D)+size*2
  both=tot=0
  for y in range(76):
   for x in range(76):
    orig=right*(left+(x+.5)*size/76)+up*(down+(y+.5)*size/76)+n*maxd
    p,no,i,da=tree1.ray_cast(orig,-n,size*5);q,nq,j,db=tree2.ray_cast(orig,-n,size*5)
    if p is not None or q is not None:tot+=1
    if p is not None and q is not None:both+=1;errsum+=min(1.,abs(da-db)/size);hit+=1;materials+=ma[i]==mb[j]
  samples.append(both/max(1,tot))
 return min(samples),materials/max(hit,1),errsum/max(1,hit)
for name,ratio in SKUS.items():
 path=next(prop.rglob(name+'.fbx'));bpy.ops.wm.read_factory_settings(use_empty=True);bpy.ops.import_scene.fbx(filepath=str(path))
 objs=[o for o in bpy.context.scene.objects if o.type=='MESH'];o=next((o for o in objs if o.name.endswith('_LOD1')),objs[0])
 source=meshdata(o);orig=o.data
 for trial in ([ratio,.42,.53,.62,.73] if name in SERVICE else [ratio,.56,.67,.78]):
  o.data=orig.copy();bpy.context.view_layer.objects.active=o
  d=o.modifiers.new('Curved edges','DECIMATE');d.ratio=trial;d.use_collapse_triangulate=True;bpy.ops.object.modifier_apply(modifier=d.name)
  dst=meshdata(o);iou,mat,depth=proof(source,dst)
  slots1=collections.Counter(source[2]);slots2=collections.Counter(dst[2])
  print('CHECK',name,trial,len(source[1]),len(dst[1]),round(iou,5),round(mat,5),round(depth,6),set(slots1)==set(slots2),flush=True)
  if iou>=.987 and mat>=.975 and depth<=.002 and set(slots1)==set(slots2):
   bpy.ops.object.select_all(action='DESELECT');o.select_set(True)
   bpy.ops.export_scene.fbx(filepath=str(folder/(name+'Detail.fbx')),use_selection=True,object_types={'MESH'},add_leaf_bones=False,
     axis_forward='-Z',axis_up='Y',mesh_smooth_type='FACE',use_mesh_modifiers=True,apply_unit_scale=True,bake_anim=False)
   break

def bunk():
 name='BL_StaffBunk'
 bpy.ops.wm.read_factory_settings(use_empty=True)
 bpy.ops.import_scene.fbx(filepath=str(next(prop.rglob(name+'.fbx'))))
 body=next(o for o in bpy.context.scene.objects if o.type=='MESH' and o.name.endswith('_LOD1'))
 bpy.ops.object.select_all(action='DESELECT')
 body.select_set(True);bpy.context.view_layer.objects.active=body
 source=meshdata(body)
 bpy.ops.object.mode_set(mode='EDIT');bpy.ops.mesh.select_all(action='SELECT')
 bpy.ops.mesh.separate(type='LOOSE');bpy.ops.object.mode_set(mode='OBJECT')
 pieces=list(bpy.context.selected_objects)
 for o in pieces:
  bpy.context.view_layer.objects.active=o;orig=o.data;src=meshdata(o)
  if len(src[1])<24:continue
  for ratio in [.40,.60,.78]:
   o.data=orig.copy();d=o.modifiers.new('Preserve component','DECIMATE')
   d.ratio=ratio;d.use_collapse_triangulate=True;bpy.ops.object.modifier_apply(modifier=d.name)
   iou,mat,depth=proof(src,meshdata(o))
   if iou>=.965 and mat>=.976 and depth<=.008:break
   o.data=orig
 for o in pieces:o.select_set(True)
 bpy.context.view_layer.objects.active=body;bpy.ops.object.join()
 dest=meshdata(body);iou,mat,depth=proof(source,dest)
 print('BUNK',len(pieces),len(source[1]),len(dest[1]),iou,mat,depth)
 if iou<.987 or mat<.975:raise ValueError('Bunk lost a visible attachment')
 bpy.ops.object.select_all(action='DESELECT');body.select_set(True)
 bpy.ops.export_scene.fbx(filepath=str(folder/(name+'Detail.fbx')),use_selection=True,object_types={'MESH'},
   add_leaf_bones=False,axis_forward='-Z',axis_up='Y',mesh_smooth_type='FACE',
   use_mesh_modifiers=True,apply_unit_scale=True,bake_anim=False)
bunk()

