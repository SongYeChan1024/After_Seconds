"""Closed-topology reduction, registered neutral/PBR renders, and geometry checks for colony props."""
import json
import math
from pathlib import Path
import bmesh
import bpy
import numpy as np
from mathutils import Matrix, Vector
from mathutils.bvhtree import BVHTree

BUDGETS={"CargoStrapReel":2600,"FastenerSortPan":2600,"LedgerCradle":2800,"SlideViewer":6600,
         "CoffeeUrn":6200,"MopBucketCart":5200,"IntakeDialScale":3200,"PortionLadleStand":4600,
         "LoadingDockRampPlate":2400,"WorkerLunchPail":5400,"ShiftCardPunch":5900,"OperatorHeadsetStand":5900}


def topology(mesh, tolerance):
    mesh.calc_loop_triangles()
    bm=bmesh.new();bm.from_mesh(mesh)
    bmesh.ops.remove_doubles(bm,verts=bm.verts[:],dist=tolerance)
    edges=list(bm.edges)
    result={"triangles":len(mesh.loop_triangles),"weldedVertices":len(bm.verts),
            "boundaryEdges":sum(e.is_boundary for e in edges),
            "overConnectedEdges":sum(len(e.link_faces)>2 for e in edges),
            "degenerates":sum(f.calc_area()<1e-13 for f in bm.faces),
            "uvLayers":len(mesh.uv_layers),"finiteUV":bool(mesh.uv_layers.active) and all(math.isfinite(n) for l in mesh.uv_layers.active.data for n in l.uv),
            "slotCount":len(mesh.materials)}
    bm.free();return result


def deviation(source,target,length):
    def tree(mesh):
        mesh.calc_loop_triangles()
        return BVHTree.FromPolygons([v.co for v in mesh.vertices],[tuple(tri.vertices) for tri in mesh.loop_triangles],all_triangles=True)
    def directional(mesh, bvh):
        pts=[v.co for v in mesh.vertices]+[p.center for p in mesh.polygons]
        d=np.array([bvh.find_nearest(q)[3] for q in pts[::max(1,len(pts)//6500)]])
        return {"p95":round(float(np.percentile(d,95))/length,5),"p99":round(float(np.percentile(d,99))/length,5),"max":round(float(np.max(d))/length,5)}
    return {"sourceToGame":directional(source,tree(target)), "gameToSource":directional(target,tree(source))}


def transfer_source_normals(source, target, length):
    # A smooth industrial cylinder needs the source corner normals even when its new
    # long triangles meet a grip or spigot. Averaged game face normals produce false valleys.
    source.calc_loop_triangles()
    vs=[v.co.copy() for v in source.vertices]
    tri=[tuple(t.vertices) for t in source.loop_triangles]
    loops=[tuple(t.loops) for t in source.loop_triangles]
    cn=[q.vector.copy() for q in source.corner_normals]
    tree=BVHTree.FromPolygons(vs,tri,all_triangles=True)
    normals=[None]*len(target.loops)
    for face in target.polygons:
        for li in face.loop_indices:
            vertex=target.vertices[target.loops[li].vertex_index].co
            q=vertex.lerp(face.center,.025)
            nearest=tree.find_nearest(q)
            candidates=tree.find_nearest_range(q,max(length*.0009,nearest[3]+length*.00045))
            pos,normal,index,distance=min(candidates or [nearest],
                key=lambda v:v[3]/length+.010*(1-max(-1.0,min(1.0,v[1].dot(face.normal)))))
            a,b,c=(vs[i] for i in tri[index]);ab=b-a;ac=c-a;ap=pos-a
            aa=ab.dot(ab);bb=ab.dot(ac);cc=ac.dot(ac);da=ap.dot(ab);dc=ap.dot(ac)
            det=aa*cc-bb*bb
            if abs(det)<1e-22:
                normals[li]=normal
                continue
            w1=max(0,min(1,(cc*da-bb*dc)/det));w2=max(0,min(1,(aa*dc-bb*da)/det));w0=max(0,1-w1-w2)
            i0,i1,i2=loops[index]
            n=cn[i0]*w0+cn[i1]*w1+cn[i2]*w2
            normals[li]=n.normalized() if n.length_squared>.0001 else normal
        face.use_smooth=True
    target.normals_split_custom_set(normals)
    target.update()


def captures(o, name, out):
    sc=bpy.context.scene;sc.render.engine="CYCLES";sc.cycles.device="CPU";sc.cycles.samples=4;sc.cycles.use_denoising=True
    sc.render.resolution_x=400;sc.render.resolution_y=330;sc.render.resolution_percentage=100
    sc.render.image_settings.file_format="JPEG";sc.render.image_settings.quality=90
    sc.render.threads_mode="FIXED";sc.render.threads=5
    span=max(o.dimensions);center=Vector((0,0,o.dimensions.z*.5))
    if not sc.world:sc.world=bpy.data.worlds.new("Review backdrop")
    sc.world.use_nodes=True;bg=sc.world.node_tree.nodes.get("Background");bg.inputs[0].default_value=(.35,.38,.40,1);bg.inputs[1].default_value=.9
    cam=sc.camera
    if not cam:
        for vec,e in [((1,-2,3),120),((-2,1.4,1.5),74)]:
            l=bpy.data.lights.new("Softbox","AREA");l.energy=e*span**2;l.size=span*2
            ob=bpy.data.objects.new("Softbox",l);sc.collection.objects.link(ob)
            ob.location=center+Vector(vec)*span;ob.rotation_euler=(center-ob.location).to_track_quat("-Z","Y").to_euler()
        ca=bpy.data.cameras.new("Review camera");cam=bpy.data.objects.new("Review camera",ca);sc.collection.objects.link(cam);sc.camera=cam;ca.type="ORTHO"
    cam.data.ortho_scale=span*1.46;cam.data.clip_start=.001
    dirs= [(1,-1.8,1.23),(-1,1.62,1.0)]
    if name=="SlideViewer":dirs=[(1.65,1.20,1.33),(-1.1,-1.35,1.12)]
    if name=="LedgerCradle":dirs=[(.50,-1.25,2.35),(-1.15,1.25,1.38)]
    clay=bpy.data.materials.get("Untextured surface check") or bpy.data.materials.new("Untextured surface check")
    clay.use_nodes=True;sh=clay.node_tree.nodes.get("Principled BSDF");sh.inputs["Base Color"].default_value=(.48,.49,.50,1);sh.inputs["Roughness"].default_value=.68
    mats=list(o.data.materials);out.mkdir(parents=True,exist_ok=True)
    for is_clay in [False,True]:
        for i,m in enumerate(mats):o.data.materials[i]=clay if is_clay else m
        for tag,vec in zip(["A","B"],dirs):
            cam.location=center+Vector(vec).normalized()*span*3;cam.rotation_euler=(center-cam.location).to_track_quat("-Z","Y").to_euler()
            sc.render.filepath=str(out/(name+("_Clay" if is_clay else "_")+tag+".jpg"));bpy.ops.render.render(write_still=True)
    for i,m in enumerate(mats):o.data.materials[i]=m


def build(item_id,spec,raw,scratch,out,daily,target=None,paint=None):
    target=target or BUDGETS[item_id];length=float(spec["length"])
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.gltf(filepath=str(raw/"result.glb"))
    objs=[v for v in bpy.context.scene.objects if v.type=="MESH"];orig=objs[0]
    bpy.ops.object.select_all(action="DESELECT")
    for obj in objs:obj.select_set(True)
    bpy.context.view_layer.objects.active=orig
    if len(objs)>1:bpy.ops.object.join()
    world=orig.matrix_world.copy();orig.parent=None;orig.matrix_world=world
    bpy.ops.object.transform_apply(location=True,rotation=True,scale=True)
    for o in list(bpy.context.scene.objects):
        if o!=orig:bpy.data.objects.remove(o,do_unlink=True)
    angle=daily.orient_and_scale(orig,length);bpy.context.view_layer.update()
    raw_stats=topology(orig.data,length*1e-6);orig.name=item_id+" original"
    game=orig.copy();game.data=orig.data.copy();bpy.context.scene.collection.objects.link(game);game.name=game.data.name=item_id
    bpy.ops.object.select_all(action="DESELECT");game.select_set(True);bpy.context.view_layer.objects.active=game
    daily.clean(game,1e-6*length)
    for _ in range(8):
        count=daily.triangles(game.data)
        if count<=target+1:break
        mod=game.modifiers.new("Reduce welded surface","DECIMATE");mod.ratio=max(.5,target/count);mod.use_collapse_triangulate=True
        bpy.ops.object.modifier_apply(modifier=mod.name);daily.clean(game,1e-7*length)
    pts=daily.mesh_points(game.data);lo,hi=pts.min(0),pts.max(0)
    origin=Vector(((lo[0]+hi[0])/2,(lo[1]+hi[1])/2,lo[2]))
    game.data.transform(Matrix.Scale(length/(hi[0]-lo[0]),4)@Matrix.Translation(-origin));game.data.update();bpy.context.view_layer.update()
    transfer_source_normals(orig.data,game.data,length)
    game_stats=topology(game.data,length*1e-6)
    drift=deviation(orig.data,game.data,length)
    if not game_stats["finiteUV"] or game_stats["slotCount"]!=1 or game_stats["boundaryEdges"]>raw_stats["boundaryEdges"]+2 or game_stats["overConnectedEdges"]>raw_stats["overConnectedEdges"]+2 or drift["sourceToGame"]["p99"]>.025:
        raise ValueError(f"Geometry failed QC: {item_id} {game_stats} {drift}")
    assets=scratch/"assets";assets.mkdir(parents=True,exist_ok=True);daily.UNITY_OUT=assets
    tex=daily.export_textures(game,item_id)
    bpy.ops.export_scene.fbx(filepath=str(assets/(item_id+".fbx")),use_selection=True,object_types={"MESH"},axis_forward="-Z",axis_up="Y",apply_unit_scale=True,bake_space_transform=True,bake_anim=False,add_leaf_bones=False,mesh_smooth_type="FACE",path_mode="STRIP")
    orig.hide_render=False;game.hide_render=True;captures(orig,item_id,out/"before")
    orig.hide_render=True;game.hide_render=False
    if paint is not None:paint(item_id,assets,game)
    captures(game,item_id,out/"after")
    dims=dict(zip(["length","depth","height"],[round(float(v),5) for v in game.dimensions]))
    rd=list(orig.dimensions);delta=max(abs(dims["depth"]/length-rd[1]/rd[0]),abs(dims["height"]/length-rd[2]/rd[0]))
    row=dict(id=item_id,sector=spec["sector"],purpose=spec["purpose"],rooms=spec["rooms"],support=spec["support"],lengthMetres=length,
        sourceTriangles=raw_stats["triangles"],triangles=game_stats["triangles"],budget=target+1,dimensions=dims,
        ratioDepthHeight=[round(dims["depth"]/length,4),round(dims["height"]/length,4)],ratioDriftFromSource=round(delta,5),
        uv=True,textures=tex,fbx="Props/SectorVarco/"+item_id+".fbx",files=sorted(p.name for p in assets.iterdir() if p.is_file()),
        raw="SourceAssets/ColonyLevel/SectorVarco/raw/"+item_id,review="SourceAssets/ColonyLevel/SectorVarco/review/"+item_id,
        rawTopology=raw_stats,gameTopology=game_stats,normalizedDeviation=drift,yawDegrees=angle,reviewed=False)
    (scratch/"proof.json").write_text(json.dumps(row,indent=2),encoding="utf8")
    return row

