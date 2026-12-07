using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

// Places the portable VARCO props against real furniture and verifies the support footprint.
public static class ColonyPersonalEffects
{
    const string Folder = "Assets/Afrer_Seconds/05.Model/Props/VarcoDaily/";
    const string Group = "Personal effects";
    [Serializable] class Recipe { public string id, asset, near, support; }
    [Serializable] class Book { public Recipe[] items; }

    public static int Apply(Transform region, int sector, ColonyPlan plan)
    {
        if(sector == 5) return 0;
        string file = Path.Combine(Application.dataPath,"../../../SourceAssets/ColonyLevel/personal-effects.json");
        var recipes = JsonUtility.FromJson<Book>(File.ReadAllText(file)).items;
        int count = 0;
        foreach(var r in plan.rooms.Where(x=>x.sector==sector))
        {
            var shell = region.Find("Rooms/"+r.id+" "+r.name);
            var previous=shell.Find(Group);
            if(previous) Object.DestroyImmediate(previous.gameObject);
            var wanted = recipes.Where(i=>i.id==r.id).ToArray();
            if(wanted.Length==0) continue;
            var parent=ColonyArt.Group(shell,Group);
            foreach(var item in wanted)
            {
                var fbx=Folder+item.asset+".fbx";
                var go=ColonyArt.Model(parent,fbx,Vector3.zero,0,Vector3.zero,item.asset);
                var piece=go.transform;
                var material=Finish(item.asset);
                foreach(var renderer in piece.GetComponentsInChildren<MeshRenderer>())
                {
                    renderer.sharedMaterials=Enumerable.Repeat(material,renderer.sharedMaterials.Length).ToArray();
                    if(PrefabUtility.IsPartOfPrefabInstance(renderer)) PrefabUtility.RecordPrefabInstancePropertyModifications(renderer);
                }
                var shapes=piece.GetComponentsInChildren<Renderer>();
                var b=shapes[0].bounds;foreach(var sh in shapes.Skip(1))b.Encapsulate(sh.bounds);
                if(b.size.x<.20f||b.size.x>.85f||b.size.y>.60f)throw new InvalidDataException("Unexpected "+item.asset+" bounds "+b.size);
                var filters=shell.GetComponentsInChildren<MeshFilter>().Where(f=>f.sharedMesh&&f.GetComponent<MeshRenderer>()&&
                   !f.transform.IsChildOf(parent)&&IsFurniture(f.transform,shell)).ToArray();
                bool located=Place(shell,r,item,piece,b.size,filters);
                if(!located)throw new InvalidDataException("No clear "+item.support+" for "+r.id+"/"+item.asset+" near "+item.near);
                count++;
            }
        }
        return count;
    }

    static bool IsFurniture(Transform child,Transform shell)
    {
        while(child.parent&&child.parent!=shell)child=child.parent;
        return child.name=="Furnishings"||child.name=="Activity islands"||child.name=="Interior rooms"||
            child.name=="Work islands"||child.name=="Work clusters"||child.name=="Perimeter work bays";
    }

    // Adjust only the two audited placements in a saved scene; all other personal items retain their poses.
    public static void RepairSupports(Transform region,int sector,ColonyPlan plan)
    {
        foreach (var r in plan.rooms.Where(r=>r.sector==sector && (r.id=="C02" || r.id=="P05")))
        {
            var shell=region.Find("Rooms/"+r.id+" "+r.name);
            var group=shell.Find(Group);
            var id=r.id=="C02"?"Duffel":"MeterCase";
            var piece=group.Cast<Transform>().Single(t=>t.name.StartsWith(id,StringComparison.Ordinal));
            var oldRotation=piece.rotation;
            piece.rotation=Quaternion.identity;
            var meshes=piece.GetComponentsInChildren<MeshRenderer>();
            var b=meshes[0].bounds;foreach(var rr in meshes.Skip(1))b.Encapsulate(rr.bounds);
            piece.rotation=oldRotation;
            var filters=shell.GetComponentsInChildren<MeshFilter>().Where(f=>f.sharedMesh && f.GetComponent<MeshRenderer>() &&
                !f.transform.IsChildOf(group) && IsFurniture(f.transform,shell)).ToArray();
            var item=new Recipe{id=r.id,asset=id,support="bench",near=r.id=="C02"?"F1_InspectionCounter":"LivingDesk"};
            if(!Place(shell,r,item,piece,b.size,filters)) throw new InvalidDataException("No usable worktop for "+r.id+"/"+id);
        }
    }

    static Material Finish(string id)
    {
        var path=Folder+id+".mat";
        var m=AssetDatabase.LoadAssetAtPath<Material>(path);
        if(!m){m=new Material(Shader.Find("Universal Render Pipeline/Lit"));AssetDatabase.CreateAsset(m,path);}
        var color=Map(id,"Albedo",false,false);
        if(!color)throw new InvalidDataException("Missing VARCO base color "+id);
        m.SetTexture("_BaseMap",color);m.SetColor("_BaseColor",Color.white);
        var normal=Map(id,"Normal",true,true);
        if(normal){m.SetTexture("_BumpMap",normal);m.EnableKeyword("_NORMALMAP");}
        var packed=Map(id,"MetallicGloss",false,true);
        if(packed){m.SetTexture("_MetallicGlossMap",packed);m.EnableKeyword("_METALLICSPECGLOSSMAP");}
        m.SetFloat("_Smoothness",packed?1f:id=="Duffel"?.17f:.33f);
        EditorUtility.SetDirty(m);return m;
    }

    static Texture2D Map(string id,string suffix,bool normal,bool linear)
    {
        string path=Folder+id+"_"+suffix+".png";
        if(!(AssetImporter.GetAtPath(path) is TextureImporter imp))return null;
        var type=normal?TextureImporterType.NormalMap:TextureImporterType.Default;
        if(imp.textureType!=type||(!normal&&imp.sRGBTexture==linear))
        {imp.textureType=type;if(!normal)imp.sRGBTexture=!linear;imp.SaveAndReimport();}
        return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
    }

    static string PathTo(Transform t,Transform shell)
    {
        var names=new List<string>();for(;t&&t!=shell;t=t.parent)names.Add(t.name);
        return string.Join("/",names);
    }

    static bool Place(Transform shell,ColonyRoom r,Recipe item,Transform piece,Vector3 size,MeshFilter[] filters)
    {
        // All LOD renderers stay enabled in the editor. A hidden alternate mesh must
        // not block a bag sitting on the matching high-detail desktop.
        var alternates=new HashSet<Renderer>(shell.GetComponentsInChildren<LODGroup>()
            .SelectMany(g=>g.GetLODs().Skip(1)).SelectMany(l=>l.renderers).Where(rr=>rr));
        filters=filters.Where(f=>!alternates.Contains(f.GetComponent<MeshRenderer>())).ToArray();
        var candidates=filters.Select(f=>new{f,path=PathTo(f.transform,shell),render=f.GetComponent<MeshRenderer>()})
            .Where(k=>k.render.enabled&&k.render.bounds.size.x>.20f&&k.render.bounds.size.z>.20f&&k.render.bounds.min.y<shell.position.y+1.45f&&
                k.path.IndexOf("Partition",StringComparison.OrdinalIgnoreCase)<0)
            .OrderByDescending(k=>k.path.IndexOf(item.near,StringComparison.OrdinalIgnoreCase)>=0)
            .ThenByDescending(k=>k.path.IndexOf("Activity islands",StringComparison.Ordinal)>=0).ToArray();
        var obstacles=filters.Select(f=>f.GetComponent<MeshRenderer>()).Where(o=>o.enabled).ToList();
        var own=piece.parent;foreach(Transform other in own)if(other!=piece)obstacles.AddRange(other.GetComponentsInChildren<MeshRenderer>());
        var floor=shell.Find("Vault and slab").GetComponent<MeshCollider>();
        int seed=r.id.Sum(c=>(int)c);
        foreach(var c in candidates)
        {
            if(item.id=="C02" && item.asset=="Duffel" && !Matches(c.path,"InspectionCounter","Entry log desk","CredentialStation"))continue;
            if(item.id=="P05" && item.asset=="MeterCase" && !Matches(c.path,"Desk","Console","Bench","Activity islands","Switchboard"))continue;
            var box=c.render.bounds;
            if(item.support=="floor")
            {
                for(int k=0;k<20;k++)
                {
                    float angle=(k*137+seed*3)*Mathf.Deg2Rad;
                    Vector3 d=new Vector3(Mathf.Cos(angle),0,Mathf.Sin(angle));
                    var delta=Mathf.Min(box.extents.x/Mathf.Max(.001f,Mathf.Abs(d.x)),box.extents.z/Mathf.Max(.001f,Mathf.Abs(d.z)));
                    var p=box.center+d*(delta+size.magnitude*.47f+.11f);p.y=shell.position.y;
                    var ray=new Ray(p+Vector3.up*.3f,Vector3.down);
                    if(!floor.Raycast(ray,out var hit,.48f)||hit.normal.y<.93f)continue;
                    if(Set(shell,r,piece,hit.point,size,angle*Mathf.Rad2Deg+25,obstacles,null))return true;
                }
                continue;
            }
            var probe=new GameObject("Transient support query");probe.hideFlags=HideFlags.HideAndDontSave;
            probe.transform.SetParent(c.f.transform,false);
            try
            {
                var mc=probe.AddComponent<MeshCollider>();mc.sharedMesh=c.f.sharedMesh;Physics.SyncTransforms();
                foreach(float a in new[]{.18f,-.20f,.0f,.31f,-.31f})foreach(float z in new[]{.15f,-.15f,0f,.29f,-.29f})
                foreach(float yaw in new[]{c.f.transform.eulerAngles.y,c.f.transform.eulerAngles.y+90f})
                {
                    var p=box.center+new Vector3(a*box.size.x,0,z*box.size.z);
                    Vector3 ex=Quaternion.Euler(0,yaw,0)*Vector3.right*size.x*.39f;
                    Vector3 ez=Quaternion.Euler(0,yaw,0)*Vector3.forward*size.z*.39f;
                    float high=float.NegativeInfinity,low=float.PositiveInfinity;bool ok=true;
                    foreach(var offset in new[]{Vector3.zero,ex+ez,ex-ez,-ex+ez,-ex-ez})
                    {
                        var ray=new Ray(new Vector3(p.x+offset.x,shell.position.y+1.52f,p.z+offset.z),Vector3.down);
                        if(!mc.Raycast(ray,out var hit,1.20f)||hit.normal.y<.92f){ok=false;break;}
                        high=Mathf.Max(high,hit.point.y);low=Mathf.Min(low,hit.point.y);
                    }
                    if(!ok||high-low>.019f) continue;p.y=high;
                    if(item.id=="C02" && item.asset=="Duffel" && (high-shell.position.y<.70f || high-shell.position.y>1.15f))continue;
                    if(Set(shell,r,piece,p,size,yaw,obstacles,c.render))return true;
                }
            }
            finally{Object.DestroyImmediate(probe);}
        }
        return false;
    }

    static bool Matches(string path,params string[] words) =>
        words.Any(word=>path.IndexOf(word,StringComparison.OrdinalIgnoreCase)>=0);

    static bool Set(Transform shell,ColonyRoom r,Transform piece,Vector3 p,Vector3 size,float yaw,List<MeshRenderer> obstacles,MeshRenderer support)
    {
        var feet=shell.InverseTransformPoint(p);var xy=new Vector2(feet.x,feet.z);
        if(xy.magnitude<1.7f)return false;
        foreach(var d in r.doors)
        {
            var station=new Vector2(d.at.x,d.at.z);
            float along=Mathf.Clamp01(Vector2.Dot(xy,station)/Mathf.Max(.01f,station.sqrMagnitude));
            if(Vector2.Distance(xy,along*station)<1.55f+Mathf.Max(size.x,size.z)*.5f)return false;
            if(r.id=="P05" && piece.name.StartsWith("MeterCase",StringComparison.Ordinal))
            {
                Vector2 inward=-station.normalized;
                float t=Mathf.Clamp(Vector2.Dot(xy-station,inward),0,2.5f);
                if(Vector2.Distance(xy,station+t*inward)<d.half+1.55f+Mathf.Max(size.x,size.z)*.5f)return false;
            }
        }
        var a=yaw*Mathf.Deg2Rad;var ca=Mathf.Abs(Mathf.Cos(a));var sa=Mathf.Abs(Mathf.Sin(a));
        var footprint=new Vector3(ca*size.x+sa*size.z,size.y,sa*size.x+ca*size.z);
        var test=new Bounds(p+Vector3.up*(size.y*.5f+.015f),footprint*.97f);
        if(obstacles.Any(o=>o!=support&&o.bounds.Intersects(test)))return false;
        piece.SetPositionAndRotation(p+Vector3.up*.0015f,Quaternion.Euler(0,yaw,0));return true;
    }
}
