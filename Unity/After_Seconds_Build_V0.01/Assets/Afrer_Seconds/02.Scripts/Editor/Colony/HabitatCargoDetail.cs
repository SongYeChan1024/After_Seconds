using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

/// <summary>Subject Habitat's shift-service loads. Routes and sockets stay owned by the colony builder.</summary>
public static class HabitatCargoDetail
{
    const string Folder = "Assets/Afrer_Seconds/05.Model/Props/HabitatCargo/";
    const string GroupName = "Habitat service cargo";
    const string Linen = "LinenCageCart", Meal = "InsulatedMealDolly";

    // These are the service runs which lacked any furniture, plus the staff transfer.
    // A dining run gets a meal delivery. Two turns on the isolation and laundry
    // routes receive opposite-side linen loads, leaving the centre walkable.
    static string[] Service(string link)
    {
        switch (link)
        {
            case "H08-H06": return new[]{Linen, Meal};
            case "H02-H05": return new[]{Meal, Linen, Meal};
            case "H03-H07": return new[]{Linen, Linen};
            case "H04-H10": return new[]{Linen, Linen};
            case "H07-H10": return new[]{Linen, Linen};
            case "H01-X01": return new[]{Linen};
            // An occupied link with sample racks: inspect below for an empty service bay.
            case "X01-R01": return new[]{Linen};
            default: return Array.Empty<string>();
        }
    }

    sealed class Cart
    {
        internal readonly string id;
        internal readonly GameObject near, far;
        internal readonly Material finish, farFinish;
        internal readonly Bounds envelope;
        internal Cart(string id)
        {
            this.id=id;
            near=AssetDatabase.LoadAssetAtPath<GameObject>(Folder+id+".fbx");
            far=AssetDatabase.LoadAssetAtPath<GameObject>(Folder+id+"_LOD1.fbx");
            if (!near || !far) throw new InvalidOperationException("Missing service cart FBX: "+id);
            finish=Finish(id);
            farFinish=Finish(id+"_LOD1");
            // A prefab loaded as an asset still carries its authored FBX root transform.
            // Use its parent frame, exactly like an instance inside a unit-scale bay.
            envelope=InFrame(null,near.GetComponentsInChildren<MeshRenderer>(true));
            if(envelope.size.y<1.40f || envelope.size.y>1.75f || envelope.size.x<envelope.size.z)
                throw new InvalidOperationException("Unexpected native cargo dimensions "+id+" "+envelope.size);
        }
    }

    static Bounds InFrame(Transform frame,MeshRenderer[] renderers)
    {
        if(renderers.Length==0) throw new InvalidOperationException("No visible cargo mesh");
        bool first=true;
        var result=new Bounds();
        foreach(var r in renderers)
        {
            var b=r.localBounds;
            var m=frame?frame.worldToLocalMatrix*r.localToWorldMatrix:r.localToWorldMatrix;
            for(int i=0;i<8;i++)
            {
                var p=m.MultiplyPoint3x4(b.center+Vector3.Scale(b.extents,
                    new Vector3((i&1)==0?-1:1,(i&2)==0?-1:1,(i&4)==0?-1:1)));
                if(first){result=new Bounds(p,Vector3.zero);first=false;}else result.Encapsulate(p);
            }
        }
        return result;
    }

    static Material Finish(string id)
    {
        Texture2D Map(string suffix,bool srgb,bool normal)
        {
            string path=Folder+id+"_"+suffix+".png";
            var imp=AssetImporter.GetAtPath(path) as TextureImporter;
            if (!imp) throw new InvalidOperationException("Missing cargo map "+path);
            var type=normal?TextureImporterType.NormalMap:TextureImporterType.Default;
            if(imp.textureType!=type || (!normal && imp.sRGBTexture!=srgb))
            {
                imp.textureType=type;
                if(!normal) imp.sRGBTexture=srgb;
                imp.SaveAndReimport();
            }
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }
        var color=Map("Albedo",true,false);
        var normalMap=Map("Normal",false,true);
        var mask=Map("MetallicGloss",false,false);
        string matPath=Folder+id+".mat";
        var mat=AssetDatabase.LoadAssetAtPath<Material>(matPath);
        if(!mat)
        {
            var shader=Shader.Find("Universal Render Pipeline/Lit");
            if(!shader) throw new InvalidOperationException("Missing URP Lit shader");
            mat=new Material(shader);
            AssetDatabase.CreateAsset(mat,matPath);
        }
        mat.enableInstancing=true;mat.SetColor("_BaseColor",Color.white);
        mat.SetTexture("_BaseMap",color);mat.SetTexture("_BumpMap",normalMap);
        mat.SetTexture("_MetallicGlossMap",mask);mat.SetTexture("_OcclusionMap",mask);
        mat.SetFloat("_Smoothness",1);mat.SetFloat("_BumpScale",1);
        mat.EnableKeyword("_NORMALMAP");mat.EnableKeyword("_METALLICSPECGLOSSMAP");mat.EnableKeyword("_OCCLUSIONMAP");
        EditorUtility.SetDirty(mat);
        return mat;
    }

    sealed class Route
    {
        internal readonly Transform tunnel;
        internal readonly MeshCollider lining;
        internal readonly ColonyLink link;
        internal readonly Vector3[] pts;
        internal readonly float[] dist;
        internal float Length=>dist[dist.Length-1];
        internal Route(Transform region,Transform tunnel,ColonyLink link,ColonyPlan plan)
        {
            this.tunnel=tunnel;this.link=link;
            lining=tunnel.Find("Lined bore and service rails").GetComponent<MeshCollider>();
            int first=0,last=link.points.Length-1;
            var a=Array.Find(plan.rooms,x=>x.id==link.a);
            var b=Array.Find(plan.rooms,x=>x.id==link.b);
            if(a.sector!=b.sector){if(a.sector==0)last=link.points.Length/2;else first=link.points.Length/2;}
            pts=new Vector3[last-first+1];dist=new float[pts.Length];
            for(int i=0;i<pts.Length;i++)
            {
                pts[i]=region.TransformPoint(link.points[first+i]);
                if(i>0)dist[i]=dist[i-1]+Vector3.Distance(pts[i],pts[i-1]);
            }
        }
        internal void Sample(float s,out Vector3 pos,out Vector3 heading)
        {
            int i=1;
            while(i<dist.Length-1 && dist[i]<s)i++;
            float t=Mathf.InverseLerp(dist[i-1],dist[i],s);
            pos=Vector3.Lerp(pts[i-1],pts[i],t);
            var from=pts[i]-pts[Mathf.Max(0,i-2)];
            var to=pts[Mathf.Min(i+1,pts.Length-1)]-pts[i-1];
            heading=Vector3.ProjectOnPlane(Vector3.Lerp(from.normalized,to.normalized,t),Vector3.up).normalized;
        }
        internal bool Ground(Vector3 probe,out RaycastHit hit)
        {
            return lining.Raycast(new Ray(probe+Vector3.up,Vector3.down),out hit,2.10f) && hit.normal.y>.82f;
        }
    }

    static MeshRenderer[] Level(Transform root,GameObject source,Material material,bool collision)
    {
        var inst=(GameObject)PrefabUtility.InstantiatePrefab(source,root);
        var t=inst.transform;
        var renderers=t.GetComponentsInChildren<MeshRenderer>(true);
        var b=InFrame(root,renderers);
        t.localPosition-=new Vector3(b.center.x,b.min.y,b.center.z);
        foreach(var r in renderers)
        {
            r.sharedMaterial=material;
            if(!collision)continue;
            var f=r.GetComponent<MeshFilter>();
            if(!f || !f.sharedMesh)throw new InvalidOperationException("Missing service cart collider mesh");
            // One static shared far mesh matches the blankets, solid bins and caster voids.
            // The broad phase holds one entry per cart. No per-wheel physics bodies.
            r.gameObject.AddComponent<MeshCollider>().sharedMesh=f.sharedMesh;
        }
        return renderers;
    }

    static void Build(Transform root,Cart cart,Vector3 pos,Quaternion rotation)
    {
        var t=ColonyArt.Group(root,cart.id+" "+(root.childCount+1).ToString("00"));
        var near=Level(t,cart.near,cart.finish,false);
        var far=Level(t,cart.far,cart.farFinish,true);
        var lod=t.gameObject.AddComponent<LODGroup>();
        lod.fadeMode=LODFadeMode.CrossFade;
        lod.animateCrossFading=false;
        lod.SetLODs(new[]{new LOD(.064f,near){fadeTransitionWidth=.015f},new LOD(.007f,far)});
        lod.RecalculateBounds();
        t.SetPositionAndRotation(pos,rotation);
        Physics.SyncTransforms();
    }

    static bool Place(Route route,Transform root,Cart cart,float goal,int preferred,int slot)
    {
        var existing=route.tunnel.Find("Cargo lay-bys");
        var other=existing?existing.GetComponentsInChildren<Collider>():Array.Empty<Collider>();
        Vector3 size=cart.envelope.size;
        foreach(float delta in new[]{0f,1.8f,-1.8f,3.5f,-3.5f,5f,-5f,7f,-7f})
        foreach(int side in new[]{preferred,-preferred})
        {
            float s=goal+delta;
            if(s<5.6f+size.x*.5f||s>route.Length-5.6f-size.x*.5f)continue;
            route.Sample(s,out var center,out var along);
            var right=Vector3.Cross(Vector3.up,along);
            float sideOffset=route.link.half-.26f-size.z*.5f;
            if(sideOffset-size.z*.5f<.53f)continue;
            var probe=center+side*right*sideOffset;
            if(!route.Ground(probe,out var contact))continue;
            var pose=Quaternion.LookRotation(Vector3.ProjectOnPlane(along,contact.normal),contact.normal)
                     *Quaternion.Euler(0,(side<0?-90:90)+(slot%2==0?1.8f:-1.8f),0);
            bool ok=true;
            foreach(int end in new[]{-1,1})
            foreach(int edge in new[]{-1,1})
            {
                var foot=contact.point+pose*new Vector3(end*size.x*.39f,0,edge*size.z*.36f);
                if(!route.Ground(foot,out var hit)||Mathf.Abs(hit.point.y-foot.y)>.045f)ok=false;
            }
            if(!ok)continue;
            // Check the real shell with shoulder-height rays near the ends of the load.
            foreach(float end in new[]{-.48f,.48f})
            {
                var start=center+along*(end*size.x)+Vector3.up*(size.y-.12f);
                if(route.lining.Raycast(new Ray(start,right*side),out var hit,sideOffset+size.z*.5f+.07f))ok=false;
            }
            foreach(var c in other)
                if(!c.isTrigger&&Vector3.Distance(c.ClosestPoint(contact.point+Vector3.up*.8f),contact.point+Vector3.up*.8f)<size.x*.55f+.53f)ok=false;
            foreach(Transform previous in root)
                if(Vector3.Distance(previous.position,contact.point)<4.60f)ok=false;
            if(!ok)continue;
            Build(root,cart,contact.point+contact.normal*.003f,pose);
            return true;
        }
        return false;
    }

    public static string Apply(Transform region,int sector,ColonyPlan plan)
    {
        if(sector!=0)return "";
        var passages=region.Find("Passages");
        if(!passages)throw new InvalidOperationException("Build the habitat passages before staging service cargo.");
        var carts=new Dictionary<string,Cart>{{Linen,new Cart(Linen)},{Meal,new Cart(Meal)}};
        var pending=new List<Transform>();
        try
        {
            foreach(var link in plan.links)
            {
                var tunnel=passages.Find(link.a+"-"+link.b);
                if(!tunnel)continue;
                var loads=Service(tunnel.name);
                if(loads.Length==0)continue;
                var route=new Route(region,tunnel,link,plan);
                var root=ColonyArt.Group(tunnel,GroupName+" (building)");
                pending.Add(root);
                for(int i=0;i<loads.Length;i++)
                {
                    float s=(i+1)*route.Length/(loads.Length+1);
                    int initialSide=(link.a[link.a.Length-1]+link.b[link.b.Length-1])%2==0?1:-1;
                    if(!Place(route,root,carts[loads[i]],s,i%2==0?initialSide:-initialSide,i))
                        throw new InvalidOperationException("No supported cargo bay at "+tunnel.name+" #"+(i+1));
                }
            }
        }
        catch { foreach(var staging in pending)Object.DestroyImmediate(staging.gameObject);throw; }
        foreach(var staging in pending)
        {
            var old=staging.parent.Find(GroupName);if(old)Object.DestroyImmediate(old.gameObject);
            staging.name=GroupName;
        }
        return Audit(region,plan);
    }

    public static string Audit(Transform region,ColonyPlan plan)
    {
        Physics.SyncTransforms();
        var result=new StringBuilder("route\tlength_m\told_colliders\tservice_loads\tmin_center_width_m\tblocked_center_samples\tcrouch_hits\tstanding_hits\topen_comparison_rays\n");
        var passages=region.Find("Passages");
        foreach(var link in plan.links)
        {
            var tunnel=passages.Find(link.a+"-"+link.b);
            if(!tunnel)continue;
            var route=new Route(region,tunnel,link,plan);
            var old=tunnel.Find("Cargo lay-bys");var fresh=tunnel.Find(GroupName);
            var cargo=new List<Collider>();
            if(old)cargo.AddRange(old.GetComponentsInChildren<Collider>());
            int nOld=cargo.Count;
            if(fresh)cargo.AddRange(fresh.GetComponentsInChildren<Collider>());
            int blocked=0,crouched=0,standing=0,open=0;
            float min=float.MaxValue;
            for(float s=5.2f;s<route.Length-5.2f;s+=.65f)
            {
                route.Sample(s,out var p,out var forward);
                if(!route.Ground(p,out var foot)){blocked++;continue;}
                var right=Vector3.Cross(Vector3.up,forward);float total=0;
                foreach(int side in new[]{-1,1})
                {
                    float dist=route.link.half;
                    var ray=new Ray(foot.point+Vector3.up*.93f,side*right);
                    if(route.lining.Raycast(ray,out var wall,dist))dist=wall.distance;
                    foreach(var c in cargo)if(c.Raycast(ray,out var hit,dist))dist=hit.distance;
                    if(dist<.34f)blocked++;
                    total+=dist;
                }
                min=Mathf.Min(min,total);
            }
            if(fresh)foreach(Transform load in fresh)
            {
                var c=load.GetComponentInChildren<MeshCollider>();
                Vector3 tangent=Vector3.ProjectOnPlane(load.right,Vector3.up).normalized;
                float station=0,best=float.PositiveInfinity;
                for(float s=.2f;s<route.Length;s+=.2f)
                {route.Sample(s,out var p,out _);float d=(p-load.position).sqrMagnitude;if(d<best){best=d;station=s;}}
                route.Sample(station,out var middle,out _);
                // Look along the load, from a grounded observer to a concealed pose on the far side.
                foreach(float eye in new[]{.90f,1.55f})
                {
                    if(!route.Ground(load.position-tangent*2.0f,out var a) || !route.Ground(load.position+tangent*2.0f,out var b))continue;
                    var start=a.point+Vector3.up*eye;var delta=b.point+Vector3.up*eye-start;
                    if(c.Raycast(new Ray(start,delta.normalized),out _,delta.magnitude))
                    {if(eye<1)crouched++;else standing++;}
                    if(!route.Ground(middle-tangent*2,out var m0)||!route.Ground(middle+tangent*2,out var m1))continue;
                    start=m0.point+Vector3.up*eye;delta=m1.point+Vector3.up*eye-start;
                    if(!cargo.Any(other=>other.Raycast(new Ray(start,delta.normalized),out _,delta.magnitude)))open++;
                }
            }
            result.AppendLine(string.Join("\t",tunnel.name,route.Length.ToString("F2"),nOld,fresh?fresh.childCount:0,
                min.ToString("F2"),blocked,crouched,standing,open));
        }
        return result.ToString();
    }
}

