// Unity editor check, kept outside Assets so it does not enter the game build.
// Run with unity command script run --file <this file> --entry FloorFallQA.Check --result-only.
// Inspect the result header for missing=0 and excessSteps=0. Repeated samples can refer to one defect.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

public static class FloorFallQA
{
    const string Stage="Assets/Afrer_Seconds/01.Scenes/Stage/";
    const float Grid=.57f,Interval=.38f;
    static readonly Vector3 Up=Vector3.up;
    static string Position(Vector3 p)=>string.Format("({0:F3},{1:F3},{2:F3})",p.x,p.y,p.z);
    static string PathOf(Transform t)=>t.parent?PathOf(t.parent)+"/"+t.name:t.name;
    static Vector3 Flat(Vector3 v)=>new Vector3(v.x,0,v.z);
    static Vector3 Lateral(Vector3 along)=>Vector3.Cross(Up,along).normalized;
    static string Key(ColonyLink l)=>l.a+"-"+l.b;
    static bool Inside(Vector2 p,Vector2[] poly)
    {
        bool yes=false;
        for(int i=0,j=poly.Length-1;i<poly.Length;j=i++)
        {
            var a=poly[i];var b=poly[j];
            if((a.y>p.y)!=(b.y>p.y) && p.x<(b.x-a.x)*(p.y-a.y)/(b.y-a.y)+a.x)yes=!yes;
        }
        return yes;
    }
    static float EdgeDistance(Vector2 p,Vector2[] poly)
    {
        float best=float.MaxValue;
        for(int i=0;i<poly.Length;i++)
        {
            var a=poly[i];var d=poly[(i+1)%poly.Length]-a;
            float u=Mathf.Clamp01(Vector2.Dot(p-a,d)/Mathf.Max(1e-10f,d.sqrMagnitude));
            best=Mathf.Min(best,(p-(a+d*u)).sqrMagnitude);
        }
        return Mathf.Sqrt(best);
    }

    sealed class Stats
    {
        public int total,ok,bad,steps,other;
        public readonly Dictionary<string,int> categories=new Dictionary<string,int>();
        public readonly List<string> examples=new List<string>();
        public void Issue(string type,string detail)
        {
            categories.TryGetValue(type,out int n);categories[type]=n+1;
            if(n<2)examples.Add(type+" "+detail);
        }
    }
    sealed class Audit
    {
        public Scene scene;
        public float radius,step,slope;
        public int playerLayer;
        public readonly Dictionary<string,Stats> groups=new Dictionary<string,Stats>();
        public readonly List<Collider> structure=new List<Collider>();
        readonly RaycastHit[] hits=new RaycastHit[64];
        public Stats Group(string key)
        {
            if(!groups.TryGetValue(key,out var s))groups.Add(key,s=new Stats());return s;
        }
        static bool Active(Collider c)=>c&&c.enabled&&c.gameObject.activeInHierarchy&&!c.isTrigger;
        bool PlayerSolid(Collider c)=>!Physics.GetIgnoreLayerCollision(playerLayer,c.gameObject.layer) && (c.excludeLayers.value&(1<<playerLayer))==0;
        bool Good(RaycastHit hit,float y)=>hit.normal.y>=slope && hit.point.y>=y-step-.025f && hit.point.y<=y+step+.025f;
        public float? Sample(string tag,Vector3 p,Collider owner,Collider alternate=null)
        {
            var s=Group(tag);s.total++;
            float start=step+.15f;
            var ray=new Ray(p+Up*start,Vector3.down);float near=2*start+.05f;
            bool direct=Active(owner)&&owner.Raycast(ray,out var local,near)&&Good(local,p.y);
            if(!direct&&Active(alternate))direct=alternate.Raycast(ray,out local,near)&&Good(local,p.y);
            // Confirm that a real physics query sees an active structural surface in this scene.
            // An adjacent slab can genuinely catch the player; furniture cannot hide a floor hole.
            int n=Physics.RaycastNonAlloc(ray,hits,near,~0,QueryTriggerInteraction.Ignore);
            float top=float.NegativeInfinity;
            for(int i=0;i<n;i++)
            {
                var h=hits[i];if(h.collider.gameObject.scene!=scene||!Good(h,p.y))continue;
                if(PlayerSolid(h.collider)&&(h.collider==owner||h.collider==alternate||structure.Contains(h.collider)))top=Mathf.Max(top,h.point.y);
            }
            if(n==hits.Length)
            {
                top=float.NegativeInfinity;
                foreach(var h in Physics.RaycastAll(ray,near,~0,QueryTriggerInteraction.Ignore))
                    if(h.collider.gameObject.scene==scene&&Good(h,p.y)&&PlayerSolid(h.collider)&&structure.Contains(h.collider))top=Mathf.Max(top,h.point.y);
            }
            if(!float.IsNegativeInfinity(top))
            {s.ok++; if(!direct)s.other++; return top;}
            s.bad++;
            var candidates=Physics.RaycastAll(ray,85f,~0,QueryTriggerInteraction.Ignore)
                .Where(h=>h.collider.gameObject.scene==scene&&structure.Contains(h.collider)&&h.normal.y>=slope)
                .OrderBy(h=>h.distance).ToArray();
            string type=direct&&owner&&!PlayerSolid(owner)?"PLAYER_LAYER_IGNORED":direct?"LOCAL_ONLY":candidates.Length>0?"DEEP_SUPPORT":"NO_SUPPORT_85M";
            string reason=candidates.Length>0?" drop="+(p.y-candidates[0].point.y).ToString("F3")+" on "+candidates[0].collider.name:"";
            var reverse=new Ray(p-Up*.46f,Up);
            foreach(var c in new[]{owner,alternate})if(Active(c)&&c.Raycast(reverse,out var underside,.93f)&&underside.normal.y<-.65f)
            { type="REVERSED_FACE";reason+=" underside="+c.name;break; }
            if(!direct&&type!="REVERSED_FACE")
            {
                bool previous=Physics.queriesHitBackfaces;
                try
                {
                    Physics.queriesHitBackfaces=true;
                    foreach(var c in new[]{owner,alternate})
                        if(Active(c)&&c.Raycast(ray,out var two,near)&&Mathf.Abs(two.normal.y)>=slope)
                        {type="BACKFACE_ONLY";reason+=" two-sided="+c.name;break;}
                }
                finally{Physics.queriesHitBackfaces=previous;}
            }
            s.Issue(type,Position(p)+reason);return null;
        }
        public void StepCheck(string tag,Vector3 p,float? y,float? last,float referenceDelta)
        {
            if(!y.HasValue||!last.HasValue||Mathf.Abs(y.Value-last.Value)-Mathf.Abs(referenceDelta)<=step+.025f)return;
            var s=Group(tag);s.steps++;s.Issue("STEP",Position(p)+" previous="+last.Value+" now="+y.Value);
        }
    }

    static void Room(Audit a,ColonyRoom r,MeshCollider slab)
    {
        string interior=r.id+" interior",edges=r.id+" perimeter";
        Vector2 min=r.outline.Aggregate(Vector2.Min),max=r.outline.Aggregate(Vector2.Max);
        // Grid strictly inside the authored outline and at least one player radius from a solid wall.
        for(float z=min.y+a.radius;z<max.y;z+=Grid)
        {
            float? last=null;
            for(float x=min.x+a.radius;x<max.x;x+=Grid)
            {
                var v=new Vector2(x,z);
                if(!Inside(v,r.outline)||EdgeDistance(v,r.outline)<a.radius+.02f){last=null;continue;}
                var p=r.pos+new Vector3(x,0,z);
                var y=a.Sample(interior,p,slab);a.StepCheck(interior,p,y,last,0);last=y;
            }
        }
        float[] offsets={a.radius+.045f,.67f,1.12f};
        for(int i=0;i<r.outline.Length;i++)
        {
            var x=r.outline[i];var d=r.outline[(i+1)%r.outline.Length]-x;
            var inward=new Vector2(-d.y,d.x).normalized;
            int count=Mathf.Max(1,Mathf.CeilToInt(d.magnitude/.5f));
            for(int j=0;j<count;j++)foreach(float offset in offsets)
            {
                var q=x+d*((j+.5f)/count)+inward*offset;
                if(!Inside(q,r.outline)||EdgeDistance(q,r.outline)<a.radius+.012f)continue;
                a.Sample(edges,r.pos+new Vector3(q.x,0,q.y),slab);
            }
        }
    }

    static Vector3 DoorWall(ColonyRoom room,ColonyDoor d,Vector3 right,Vector3 forward,float x)
    {
        Vector3 origin=d.at+right*x; float best=float.PositiveInfinity; Vector3 point=default;
        for(int i=0;i<room.outline.Length;i++)
        {
            var s=room.outline[i];var t=room.outline[(i+1)%room.outline.Length];
            var p=new Vector3(s.x,0,s.y);var q=new Vector3(t.x,0,t.y);
            float lo=Vector3.Dot(p-origin,right),hi=Vector3.Dot(q-origin,right);
            if((lo<0)==(hi<0))continue;
            var cut=Vector3.Lerp(p,q,lo/(lo-hi)); float distance=Mathf.Abs(Vector3.Dot(cut-origin,forward));
            if(distance<best){best=distance;point=cut;}
        }
        if(float.IsInfinity(best))throw new InvalidDataException("Door width exceeds outline "+room.id+"-"+d.to);
        return room.pos+point;
    }

    static void Door(Audit a,ColonyRoom room,ColonyDoor door,Vector3[] outward,MeshCollider slab,MeshCollider bore)
    {
        string tag=room.id+"->"+door.to+" shoulder";
        var forward=Flat(door.direction).normalized;var right=Lateral(forward);
        float width=door.half-a.radius-.035f;
        int n=Mathf.Max(4,Mathf.CeilToInt(width*2/.32f));
        var walls=new Vector3[n+1]; float wallDepth=float.NegativeInfinity;
        for(int k=0;k<=n;k++)
        {
            float x=Mathf.Lerp(-width,width,(float)k/n); walls[k]=DoorWall(room,door,right,forward,x);
            wallDepth=Mathf.Max(wallDepth,Vector3.Dot(walls[k]-outward[0],forward));
        }
        int far=1;
        while(far<outward.Length-2&&Vector3.Dot(outward[far]-outward[0],forward)<wallDepth+.9f)far++;
        var across=Lateral(outward[Mathf.Min(far+1,outward.Length-1)]-outward[Mathf.Max(0,far-1)]);
        for(int k=0;k<=n;k++)
        {
            float x=Mathf.Lerp(-width,width,(float)k/n);
            var p=walls[k]-forward*.42f;var q=outward[far]+across*x;
            int steps=Mathf.Max(1,Mathf.CeilToInt(Vector3.Distance(p,q)/.20f)); float? last=null;
            for(int j=0;j<=steps;j++)
            {
                var at=Vector3.Lerp(p,q,(float)j/steps);var y=a.Sample(tag,at,slab,bore);
                a.StepCheck(tag,at,y,last,(q.y-p.y)/steps);last=y;
            }
        }
    }

    static void Passage(Audit a,ColonyLink l,int first,int last,MeshCollider bore,Collider x,Collider z)
    {
        string tag=Key(l)+" bore";var p=l.points;
        float width=l.half-a.radius-.035f;
        int lanes=Mathf.Max(6,Mathf.CeilToInt(width*2/.50f));
        var previous=new float?[lanes+1];float beforeY=p[first].y;
        for(int i=first;i<last;i++)
        {
            var r0=Lateral(p[Mathf.Min(last,i+1)]-p[Mathf.Max(first,i-1)]);
            var r1=Lateral(p[Mathf.Min(last,i+2)]-p[Mathf.Max(first,i)]);
            int steps=Mathf.Max(1,Mathf.CeilToInt(Vector3.Distance(p[i],p[i+1])/Interval));
            for(int j=i==first?0:1;j<=steps;j++)
            {
                float t=(float)j/steps;var center=Vector3.Lerp(p[i],p[i+1],t);var side=Vector3.Lerp(r0,r1,t);
                float? lateral=null;
                for(int k=0;k<=lanes;k++)
                {
                    float offset=Mathf.Lerp(-width,width,(float)k/lanes);var at=center+side*offset;
                    // At the ends the dome slab is a legitimate support for a bore's oblique footprint.
                    var y=a.Sample(tag,at,bore,i-first<last-1-i?x:z);
                    a.StepCheck(tag,at,y,previous[k],center.y-beforeY);a.StepCheck(tag,at,y,lateral,0);
                    lateral=y; previous[k]=y;
                }
                beforeY=center.y;
            }
        }
    }

    static void Slab(Audit a,BoxCollider box,string tag)
    {
        var tr=box.transform;
        float w=tr.TransformVector(Vector3.right*box.size.x).magnitude,h=tr.TransformVector(Vector3.forward*box.size.z).magnitude;
        int nx=Mathf.CeilToInt(w/Grid),nz=Mathf.CeilToInt(h/Grid);
        for(int i=0;i<=nx;i++)for(int j=0;j<=nz;j++)
        {
            float u=Mathf.Lerp(a.radius/w,1-a.radius/w,(float)i/nx)-.5f,v=Mathf.Lerp(a.radius/h,1-a.radius/h,(float)j/nz)-.5f;
            var p=tr.TransformPoint(box.center+Vector3.Scale(box.size,new Vector3(u,.5f,v)));a.Sample(tag,p,box);
        }
    }
    // The terrain cover behind the leaking factory wall rises above the C02 bore. Reconstruct its
    // target height from the independent visual vertex grid, including cells with missing indices.
    static void FactoryGrade(Audit a,Transform hall,BoxCollider floor)
    {
        var site=hall.Find("F_ErodedFactorySite");
        var mesh=site.GetComponent<MeshFilter>().sharedMesh;
        var grade=site.GetComponent<MeshCollider>();
        var vertices=mesh.vertices;
        var xs=vertices.Select(p=>p.x).Distinct().OrderBy(v=>v).ToArray();
        var zs=vertices.Select(p=>p.z).Distinct().OrderBy(v=>v).ToArray();
        if(xs.Length*zs.Length!=vertices.Length)throw new InvalidDataException("Factory visual grade changed from its rectangular support grid");
        var size=floor.size;float w=floor.transform.TransformVector(Vector3.right*size.x).magnitude*.5f;
        float l=floor.transform.TransformVector(Vector3.forward*size.z).magnitude*.5f;
        for(float z=-l-22f;z<l-1f;z+=.57f)for(float x=-w-3.5f;x<w+3.5f;x+=.57f)
        {
            if(Mathf.Abs(x)<w+a.radius+.05f && z>-l-a.radius-.05f)continue;
            int ix=Array.FindIndex(xs,v=>v>=x),iz=Array.FindIndex(zs,v=>v>=z);
            if(ix<=0||iz<=0)throw new InvalidDataException("Factory trench survey beyond grade grid");
            float u=Mathf.InverseLerp(xs[ix-1],xs[ix],x),v=Mathf.InverseLerp(zs[iz-1],zs[iz],z);
            var d=vertices[(iz-1)*xs.Length+ix-1];var b=vertices[iz*xs.Length+ix-1];
            var c=vertices[(iz-1)*xs.Length+ix];var high=vertices[iz*xs.Length+ix];
            float y=v>=u?d.y+(b.y-d.y)*(v-u)+(high.y-d.y)*u:d.y+(c.y-d.y)*(u-v)+(high.y-d.y)*v;
            var normal=v>=u?Vector3.Cross(b-d,high-d):Vector3.Cross(high-d,c-d);
            if(Mathf.Abs(site.TransformDirection(normal.normalized).y)<a.slope)continue;
            a.Sample("F exterior grade over tunnel and wall perimeter",site.TransformPoint(new Vector3(x,y,z)),grade);
        }
    }
    static void Factory(Audit a,ColonyRoom r,Transform room)
    {
        var hall=room.Find("F_FactoryHall");var floor=hall.Find("Worn floor").GetComponent<BoxCollider>();
        Slab(a,floor,"F factory slab");
        var apron=hall.GetComponentsInChildren<BoxCollider>().Single(c=>c.name=="Level loading apron");
        Slab(a,apron,"F level apron");
        FactoryGrade(a,hall,floor);
        var inner=r.doors.Single(d=>d.to!="OUT");var exit=r.doors.Single(d=>d.to=="OUT");
        var dir=Flat(exit.at-inner.at).normalized;var right=Lateral(dir);
        for(int door=0;door<2;door++)
        {
            var d=door==0?inner:exit;
            string tag=door==0?"F tunnel sill":"F->OUT sill and exit run";
            for(float x=-d.half+a.radius+.04f;x<=d.half-a.radius;x+=.29f)
            {
                float? last=null;
                for(float s=-2;s<=(door==0?2:12);s+=.22f)
                {
                    var p=r.pos+d.at+dir*s+right*x; var y=a.Sample(tag,p,floor,apron);
                    a.StepCheck(tag,p,y,last,0);last=y;
                }
            }
        }
    }
    public static string Check()
    {
        var rooms=ColonyBuilder.ReadPlan();var by=rooms.rooms.ToDictionary(r=>r.id);
        var player=AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Afrer_Seconds/04.Prefabs/PlayerRig.prefab").GetComponentInChildren<CharacterController>(true);
        var a=new Audit{radius=player.radius*Mathf.Abs(player.transform.lossyScale.x),step=player.stepOffset,slope=Mathf.Cos(player.slopeLimit*Mathf.Deg2Rad),playerLayer=player.gameObject.layer};
        var active=SceneManager.GetActiveScene();bool faces=Physics.queriesHitBackfaces;
        var seen=new HashSet<string>();int domes=0,pieces=0,cuts=0;var watch=System.Diagnostics.Stopwatch.StartNew();
        try
        {
            Physics.queriesHitBackfaces=false;
            for(int sector=0;sector<6;sector++)
            {
                string path=Stage+ColonyLevelEntry.Scenes[sector]+".unity";
                var scene=SceneManager.GetSceneByPath(path);bool opened=!scene.IsValid()||!scene.isLoaded;
                if(opened)scene=EditorSceneManager.OpenScene(path,OpenSceneMode.Additive);
                try
                {
                    a.scene=scene;Physics.SyncTransforms();a.structure.Clear();
                    var root=scene.GetRootGameObjects().Single(g=>g.GetComponent<ColonyLevelEntry>()).transform;
                    var rr=root.Find("Rooms").Cast<Transform>().ToDictionary(t=>t.name.Split(' ')[0]);
                    var floors=new Dictionary<string,MeshCollider>();
                    foreach(var pair in rr)if(pair.Key!="F")floors.Add(pair.Key,pair.Value.Find("Vault and slab").GetComponent<MeshCollider>());
                    a.structure.AddRange(floors.Values);var tunnels=new Dictionary<string,MeshCollider>();
                    foreach(Transform route in root.Find("Passages"))
                        tunnels.Add(route.name,route.Find("Lined bore and service rails").GetComponent<MeshCollider>());
                    a.structure.AddRange(tunnels.Values);
                    if(rr.TryGetValue("F",out var factory))
                        a.structure.AddRange(factory.GetComponentsInChildren<Collider>().Where(c=>c is TerrainCollider||c.name=="F_ErodedFactorySite"||c.name=="Worn floor"||c.name=="Level loading apron"||c.name=="Gravel yard"));
                    foreach(var pair in floors){domes++;Room(a,by[pair.Key],pair.Value);}
                    foreach(var l in rooms.links)
                    {
                        if(!tunnels.TryGetValue(Key(l),out var bore))continue;
                        pieces++;seen.Add(Key(l));bool start=by[l.a].sector==sector,end=by[l.b].sector==sector;int mid=l.points.Length/2;
                        int first=start?0:mid,last=end?l.points.Length-1:mid;
                        floors.TryGetValue(l.a,out var fa);floors.TryGetValue(l.b,out var fb);
                        Passage(a,l,first,last,bore,fa,fb);
                        if(start&&fa)Door(a,by[l.a],by[l.a].doors.Single(d=>d.to==l.b),l.points,fa,bore);
                        if(end&&fb)Door(a,by[l.b],by[l.b].doors.Single(d=>d.to==l.a),l.points.Reverse().ToArray(),fb,bore);
                        if(start!=end)
                        {
                            cuts++;var portal=bore.transform.parent.GetComponentInChildren<ColonyPortal>();
                            if(!portal)throw new InvalidDataException("Missing cut portal "+Key(l));
                            Vector3 along=Flat(portal.transform.forward).normalized,across=Lateral(along);
                            for(int j=-3;j<=3;j++)for(int k=-4;k<=4;k++)
                            {
                                var p=portal.transform.position+along*(j*.23f)+across*(k*.22f*l.half);
                                a.Sample(Key(l)+" transfer "+sector,p,bore);
                            }
                        }
                    }
                    if(factory)Factory(a,by["F"],factory);
                }finally{if(opened)EditorSceneManager.CloseScene(scene,true);}
            }
        }
        finally{Physics.queriesHitBackfaces=faces;if(active.IsValid()&&active.isLoaded)SceneManager.SetActiveScene(active);}
        var lines=new List<string>{"Physics support test: rooms="+domes+" links="+seen.Count+" pieces="+pieces+" cuts="+cuts+
            " samples="+a.groups.Values.Sum(s=>s.total)+" missing="+a.groups.Values.Sum(s=>s.bad)+" excessSteps="+a.groups.Values.Sum(s=>s.steps)+
            " playerRadius="+a.radius+" maxStep="+a.step+" elapsedSeconds="+watch.Elapsed.TotalSeconds.ToString("F1")};
        foreach(var item in a.groups.OrderBy(p=>p.Key))
        {
            var s=item.Value;
            lines.Add(item.Key+" support="+s.ok+"/"+s.total+" adjacentOnly="+s.other+" steps="+s.steps+
                (s.categories.Count>0?" | "+string.Join(", ",s.categories.Select(h=>h.Key+"="+h.Value)):""));
            lines.AddRange(s.examples.Select(e=>"  "+e));
        }
        return string.Join("\n",lines);
    }
}
