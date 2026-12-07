using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Unity.Collections;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

// Scene authoring only. Coordinates in a room are metres, and imported models retain their native scale.
public static class ColonyActivity
{
    const string Library = "Assets/Afrer_Seconds/05.Model/Props/";
    const string RootName = "Activity islands";
    [Serializable] sealed class Book { public Row[] rooms; }
    [Serializable] sealed class Row { public string id, group, anchor, floor, top; public int count; public bool table; }
    [Serializable] sealed class PersonalItem { public string id; }
    [Serializable] sealed class PersonalList { public PersonalItem[] items; }
    [Serializable] sealed class ListValue { public PersonalItem[] value; }
    [Serializable] sealed class WrappedList { public ListValue items; }

    static Dictionary<string,int> PersonalCounts(string directory)
    {
        string path=Path.Combine(directory,"personal-effects.json");
        if (!File.Exists(path)) return new Dictionary<string,int>();
        string json=File.ReadAllText(path);
        var items=System.Text.RegularExpressions.Regex.IsMatch(json,"\"items\"\\s*:\\s*\\[")
            ? JsonUtility.FromJson<PersonalList>(json).items : JsonUtility.FromJson<WrappedList>(json).items?.value;
        return (items??Array.Empty<PersonalItem>()).GroupBy(i=>i.id).ToDictionary(g=>g.Key,g=>g.Count());
    }

    // Original per-room renderer totals, measured before the partition and furnishing passes.
    static readonly Dictionary<string,int> Ceiling = new Dictionary<string,int>
    {
        { "H01", 72802 }, { "H02", 195004 }, { "H03", 221642 }, { "H04", 148384 },
        { "H05", 56472 }, { "H06", 131858 }, { "H07", 67492 }, { "H08", 113435 },
        { "H09", 109348 }, { "H10", 95532 },
        { "X01", 852654 },
        { "R01", 129486 }, { "R02", 244848 }, { "R03", 84136 }, { "R04", 306008 },
        { "R05", 117656 }, { "R06", 214872 }, { "R07", 1162776 }, { "R08", 175470 },
        { "R09", 46206 },
        { "W01", 297595 }, { "W02", 202014 }, { "W03", 59684 }, { "W04", 84698 },
        { "W05", 79034 }, { "W06", 105698 }, { "W07", 75906 }, { "W08", 100818 },
        { "C01", 901286 }, { "C02", 88308 }, { "C03", 53366 }, { "C04", 156414 },
        { "C05", 89268 }, { "C06", 216406 },
        { "P01", 82462 }, { "P02", 231576 }, { "P03", 106174 }, { "P04", 117784 },
        { "P05", 301740 }, { "P06", 143130 }, { "P07", 271418 }, { "P08", 230120 },
        { "P09", 79938 }, { "P10", 124368 },
    };

    sealed class Prop
    {
        public string path;
        public Vector3 size;
        public long cost;
        public string Name => Path.GetFileNameWithoutExtension(path);
    }

    static long Cost(Transform group)
    {
        long sum = 0;
        foreach (var r in group.GetComponentsInChildren<Renderer>())
        {
            if (!r.enabled) continue;
            Mesh mesh = r is SkinnedMeshRenderer sk ? sk.sharedMesh :
                r.TryGetComponent<MeshFilter>(out var f) ? f.sharedMesh : null;
            if (!mesh) continue;
            for (int i = 0; i < mesh.subMeshCount; i++)
                if (mesh.GetTopology(i) == MeshTopology.Triangles) sum += mesh.GetIndexCount(i) / 3;
        }
        return sum;
    }

    static void Include(ref Bounds total, ref bool any, Bounds local, Matrix4x4 matrix)
    {
        for (int i = 0; i < 8; i++)
        {
            var sign = new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1);
            var p = matrix.MultiplyPoint3x4(local.center + Vector3.Scale(local.extents, sign));
            if (any) total.Encapsulate(p);
            else { total = new Bounds(p, Vector3.zero); any = true; }
        }
    }

    static Bounds Geometry(Transform root, Matrix4x4 frame, bool physical = false)
    {
        var b = new Bounds(); bool any = false;
        foreach (var r in root.GetComponentsInChildren<MeshRenderer>())
            if (r.enabled) Include(ref b, ref any, r.localBounds, frame * r.localToWorldMatrix);
        if (physical)
            foreach (var c in root.GetComponentsInChildren<BoxCollider>())
                if (c.enabled) Include(ref b, ref any, new Bounds(c.center,c.size), frame * c.transform.localToWorldMatrix);
        return b;
    }

    sealed class Catalog
    {
        readonly Dictionary<string,Prop> assets = new Dictionary<string,Prop>();
        public Prop Get(string path)
        {
            if (string.IsNullOrEmpty(path)) return null;
            if (assets.TryGetValue(path,out var item)) return item;
            if (path.Contains("..") || path.StartsWith("/") || !path.EndsWith(".fbx",StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Invalid activity asset: " + path);
            var asset = AssetDatabase.LoadAssetAtPath<GameObject>(Library + path);
            if (!asset) throw new FileNotFoundException("Activity model is missing",path);
            var t = asset.transform;
            var frame = Matrix4x4.TRS(t.localPosition,t.localRotation,t.localScale) * t.worldToLocalMatrix;
            item = new Prop { path=path, size=Geometry(t,frame,true).size, cost=Cost(t) };
            if (item.cost == 0 || item.size.sqrMagnitude < .00001f)
                throw new InvalidDataException("Empty activity model: " + path);
            assets.Add(path,item);
            return item;
        }
    }

    // These are existing lower-detail or complementary models in the same working role.
    // The recipe stays first choice. A smaller budget may also call for reusing a furnished station.
    static string LeanAnchor(Row r)
    {
        switch (r.id)
        {
            case "R03": case "P02": return "1F/FD_InspectionCounter.fbx";
            case "R09": case "H01": case "C01": return "B5/RD_WaitingBench.fbx";
            case "H02": case "W01": case "W02": case "W03": case "H09": return "1F/F1_KitchenCounter.fbx";
            case "P08": case "P04": return "B4/FL_SF_MaintenanceBench_LOD2.fbx";
            case "R08": case "W04": case "W07": case "H06": return "1F/F1_InspectionCounter.fbx";
            case "H10": case "P06": return "B4/LC_ElectronicsBench.fbx";
            default: return null;
        }
    }

    static string LeanTop(Row r)
    {
        switch (r.id)
        {
            case "R03": case "P02": case "W04": case "P08": case "R06": case "R08": case "P01":
                return "B4/LB_RecordKit.fbx";
            case "R09": case "C06": case "W07": case "H06": return "1F/F1_ShippingRecord.fbx";
            case "C03": case "H02": case "W01": case "W02": case "P03": return "B5/MealTray.fbx";
            default: return null;
        }
    }

    static bool Contains(string name, params string[] terms) =>
        terms.Any(term => name.IndexOf(term,StringComparison.OrdinalIgnoreCase) >= 0);

    static Vector2 XZ(Vector3 v) => new Vector2(v.x,v.z);
    static Vector3 V3(Vector2 v) => new Vector3(v.x,0,v.y);
    static Rect Base(Bounds b) => Rect.MinMaxRect(b.min.x,b.min.z,b.max.x,b.max.z);

    struct Pad
    {
        public Vector2 center, half, side, front;
        public Pad(Vector2 center, Vector2 size, float yaw)
        {
            this.center=center; half=size*.5f;
            float a=yaw*Mathf.Deg2Rad;
            side=new Vector2(Mathf.Cos(a),-Mathf.Sin(a)); front=new Vector2(-side.y,side.x);
        }
        public Vector2 Point(float x,float z) => center+side*x+front*z;
        public float Radius(Vector2 axis) => half.x*Mathf.Abs(Vector2.Dot(side,axis))+half.y*Mathf.Abs(Vector2.Dot(front,axis));
        public bool Hits(Pad b,float gap)
        {
            var delta=b.center-center;
            return Mathf.Abs(Vector2.Dot(delta,side))<=half.x+b.Radius(side)+gap &&
                   Mathf.Abs(Vector2.Dot(delta,front))<=half.y+b.Radius(front)+gap &&
                   Mathf.Abs(Vector2.Dot(delta,b.side))<=b.half.x+Radius(b.side)+gap &&
                   Mathf.Abs(Vector2.Dot(delta,b.front))<=b.half.y+Radius(b.front)+gap;
        }
        public static Pad Box(Rect r) => new Pad(r.center,r.size,0);
    }

    sealed class Host
    {
        public Transform mount;
        public Vector2 center;
        public float reach;
        public bool used;
        public Surface surface;
    }

    sealed class Space
    {
        public readonly Transform room;
        public readonly ColonyRoom design;
        public readonly List<Host> hosts = new List<Host>();
        public readonly List<Renderer> details = new List<Renderer>();
        public readonly List<Pad> occupied = new List<Pad>();
        readonly List<Pad> lanes = new List<Pad>();
        readonly Vector2[] outline;
        readonly MeshCollider slab;
        readonly List<Vector2> placed = new List<Vector2>();
        public Space(Transform room,ColonyRoom design)
        {
            this.room=room; this.design=design; outline=ColonyDressing.Poly(design);
            slab=room.Find("Vault and slab").GetComponent<MeshCollider>();
            foreach (var door in design.doors)
            {
                Vector2 mouth=XZ(door.at);
                float yaw=Mathf.Atan2(mouth.x,mouth.y)*Mathf.Rad2Deg;
                lanes.Add(new Pad(mouth*.5f,new Vector2(2.65f,mouth.magnitude+.45f),yaw));
                lanes.Add(new Pad(mouth*.83f,new Vector2(2*(door.half+.24f),mouth.magnitude*.34f+.55f),yaw));
            }
            lanes.Add(new Pad(Vector2.zero,new Vector2(2.8f,2.8f),0));
            foreach (Transform root in room)
            {
                bool furniture=root.name=="Furnishings" || root.name=="Work clusters" || root.name=="Work islands" ||
                    root.name=="Perimeter work bays" || root.name=="Interior rooms";
                if (!furniture && root.name!="Route signs" && root.name!="Wall services" &&
                    root.name!="Security doors" && root.name!="Personal effects") continue;
                foreach (Transform assembly in root)
                {
                    var bounds=Geometry(assembly,room.worldToLocalMatrix,true);
                    if (bounds.size.sqrMagnitude>.0001f && bounds.min.y<2.2f)
                        occupied.Add(Pad.Box(ColonyDressing.Grow(Base(bounds),root.name=="Interior rooms"?.82f:.40f)));
                }
                details.AddRange(root.GetComponentsInChildren<Renderer>());
                if (!furniture) continue;
                foreach (var t in root.GetComponentsInChildren<Transform>())
                {
                    if (!PrefabUtility.IsAnyPrefabInstanceRoot(t.gameObject) || !t.parent) continue;
                    var source=PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(t);
                    var name=Path.GetFileNameWithoutExtension(source);
                    if (!Contains(name,"Desk","Table","Bench","Counter","Trolley","Cart","Dining","Protocol","Workstation","Bedside")) continue;
                    if (Contains(name,"Bunk","Shower","Laundry","Cutaway")) continue;
                    var b=Geometry(t,room.worldToLocalMatrix);
                    if (b.size.x*b.size.z>.16f && b.min.y<1.35f)
                        hosts.Add(new Host { mount=t, center=XZ(b.center), reach=Mathf.Max(b.extents.x,b.extents.z) });
                }
            }
        }

        public bool Free(Pad pad)
        {
            foreach (var lane in lanes) if (pad.Hits(lane,.1f)) return false;
            foreach (var item in occupied) if (pad.Hits(item,.11f)) return false;
            for (int i=0;i<4;i++)
                if (!ColonyDressing.Inside(outline,pad.Point((i&1)==0?-pad.half.x:pad.half.x,
                    (i&2)==0?-pad.half.y:pad.half.y),.62f)) return false;
            return true;
        }

        bool Ground(Pad pad)
        {
            for (int i=0;i<4;i++)
            {
                Vector2 p=pad.Point((i&1)==0?-pad.half.x:pad.half.x,(i&2)==0?-pad.half.y:pad.half.y);
                var foot=room.TransformPoint(V3(p));
                if (!slab.Raycast(new Ray(foot+Vector3.up*.25f,Vector3.down),out var h,.32f) ||
                    Mathf.Abs(h.point.y-foot.y)>.032f) return false;
            }
            return true;
        }

        public bool Find(Prop anchor,Prop extra,int index,out Pad site,out Vector2 companion,out float yaw)
        {
            site=default; companion=default; yaw=0;
            float best=float.NegativeInfinity;
            bool chair=extra!=null && Contains(extra.Name,"Chair","Stool");
            int seed=design.id[0]*3+design.id[design.id.Length-1]*5;
            for (int ring=0;ring<10;ring++)
            {
                float radius=.19f+ring*.072f;
                for (int k=0;k<56;k++)
                {
                    float a=(k+(ring*.47f+seed*.137f))*Mathf.PI/28f;
                    var p=XZ(ColonyShell.Outline(design,a))*radius;
                    for (int facing=0;facing<2;facing++)
                    {
                        float turn=90f-a*Mathf.Rad2Deg+((index+ring)%2==0?15:-15)+facing*90;
                        var main=new Pad(p,XZ(anchor.size),turn);
                        // A working strip stays clear on the side where a person uses the workstation.
                        var user=new Pad(main.Point(0,main.half.y+.4f),new Vector2(Mathf.Min(1f,anchor.size.x+.25f),.75f),turn);
                        if (!Free(main) || !Free(user)) continue;
                        Vector2 ep=default;
                        if (extra!=null)
                        {
                            int sign=(k+index)%2==0?1:-1;
                            ep=chair?main.Point(0,-(main.half.y+extra.size.z*.5f+.23f)):
                                main.Point(sign*(main.half.x+extra.size.x*.5f+.20f),main.half.y*.28f);
                            if (!Free(new Pad(ep,XZ(extra.size),turn))) continue;
                        }
                        float near=18f;
                        foreach (var q in placed) near=Mathf.Min(near,Vector2.Distance(p,q));
                        float preference=index==0?.42f:index%3==1?.56f:.68f;
                        float score=-Mathf.Abs(radius-preference)*12f + Mathf.Min(near,10f)*.42f;
                        if (score<=best || !Ground(main) || (extra!=null && !Ground(new Pad(ep,XZ(extra.size),turn)))) continue;
                        best=score;site=main;companion=ep;yaw=turn;
                    }
                }
            }
            return !float.IsNegativeInfinity(best);
        }

        public bool Grounded(Pad pad) => Ground(pad);

        public void Reserve(Pad pad)
        {
            occupied.Add(new Pad(pad.center,pad.half*2+Vector2.one*.86f,
                Mathf.Atan2(pad.front.x,pad.front.y)*Mathf.Rad2Deg));
            placed.Add(pad.center);
        }
    }

    // Bucket the actual rendered triangles in the horizontal plane. A renderer's bounding box also
    // encloses empty space, instrument towers and open shelves, so it cannot identify a worktop.
    sealed class Surface
    {
        const int Bins=12;
        struct Face { public Vector3 a,b,c; public float inverse; public bool flat; }
        readonly List<Face>[] cells = new List<Face>[Bins*Bins];
        readonly Bounds bounds;
        readonly Vector3 origin;
        readonly Quaternion turn;
        int Cell(float x,float min,float size) => Mathf.Clamp((int)((x-min)/Mathf.Max(.001f,size)*Bins),0,Bins-1);
        public Surface(Transform host)
        {
            origin=host.position; turn=Quaternion.Euler(0,host.eulerAngles.y,0);
            var frame=Matrix4x4.TRS(origin,turn,Vector3.one).inverse;
            bounds=Geometry(host,frame);
            foreach (var filter in host.GetComponentsInChildren<MeshFilter>())
            {
                var mesh=filter.sharedMesh;
                if (!mesh || !filter.TryGetComponent<MeshRenderer>(out var renderer) || !renderer.enabled) continue;
                var matrix=frame*filter.transform.localToWorldMatrix;
                using var input=MeshUtility.AcquireReadOnlyMeshData(mesh);
                var data=input[0];
                using var sourceVertices=new NativeArray<Vector3>(data.vertexCount,Allocator.Temp);
                data.GetVertices(sourceVertices);
                var vertices=new Vector3[data.vertexCount];
                for (int v=0;v<vertices.Length;v++) vertices[v]=matrix.MultiplyPoint3x4(sourceVertices[v]);
                for (int sub=0;sub<data.subMeshCount;sub++)
                {
                    var desc=data.GetSubMesh(sub);
                    if (desc.topology!=MeshTopology.Triangles) continue;
                    using var indices=new NativeArray<int>(desc.indexCount,Allocator.Temp);
                    data.GetIndices(indices,sub,true);
                    for (int n=0;n+2<indices.Length;n+=3)
                    {
                        var a=vertices[indices[n]];var b=vertices[indices[n+1]];var c=vertices[indices[n+2]];
                        var normal=Vector3.Cross(b-a,c-a);
                        if (Mathf.Abs(normal.y)<.0000001f) continue;
                        var face=new Face { a=a,b=b,c=c,inverse=-1/normal.y,flat=normal.y*normal.y>=normal.sqrMagnitude*.98f };
                        var low=Vector3.Min(a,Vector3.Min(b,c));var high=Vector3.Max(a,Vector3.Max(b,c));
                        for (int z=Cell(low.z,bounds.min.z,bounds.size.z);z<=Cell(high.z,bounds.min.z,bounds.size.z);z++)
                            for (int x=Cell(low.x,bounds.min.x,bounds.size.x);x<=Cell(high.x,bounds.min.x,bounds.size.x);x++)
                                (cells[z*Bins+x] ??= new List<Face>()).Add(face);
                    }
                }
            }
        }

        bool Height(float x,float z,out float y)
        {
            y=float.NegativeInfinity; bool level=false;
            var faces=cells[Cell(z,bounds.min.z,bounds.size.z)*Bins+Cell(x,bounds.min.x,bounds.size.x)];
            if (faces==null) return false;
            foreach (var f in faces)
            {
                float dx=x-f.a.x,dz=z-f.a.z;
                float u=(dx*(f.c.z-f.a.z)-dz*(f.c.x-f.a.x))*f.inverse;
                float v=((f.b.x-f.a.x)*dz-(f.b.z-f.a.z)*dx)*f.inverse;
                if (u<-.00002f || v<-.00002f || u+v>1.00002f) continue;
                float h=f.a.y+u*(f.b.y-f.a.y)+v*(f.c.y-f.a.y);
                if (h<=y) continue;
                y=h;level=f.flat;
            }
            return level;
        }

        public bool Rest(Space space,Transform host,Prop prop,float minHeight,int variation,
            out Vector3 feet,out Quaternion rotation)
        {
            feet=default;rotation=default;
            bool laid=Contains(prop.Name,"Baton") && prop.size.y>prop.size.z*2;
            var size=laid?new Vector3(prop.size.x,prop.size.z,prop.size.y):prop.size;
            float best=float.NegativeInfinity;
            for (int az=0;az<2;az++)
            {
                float halfX=(az==0?size.x:size.z)*.5f,halfZ=(az==0?size.z:size.x)*.5f;
                float minX=bounds.min.x+halfX+.008f,maxX=bounds.max.x-halfX-.008f;
                float minZ=bounds.min.z+halfZ+.008f,maxZ=bounds.max.z-halfZ-.008f;
                if (minX>maxX || minZ>maxZ) continue;
                for (int ix=0;ix<11;ix++) for (int iz=0;iz<9;iz++)
                {
                    float x=Mathf.Lerp(minX,maxX,ix/10f), z=Mathf.Lerp(minZ,maxZ,iz/8f);
                    if (!Height(x,z,out var center)) continue;
                    float y=center+origin.y-space.room.position.y;
                    if (y<minHeight || y>1.42f) continue;
                    float target=Mathf.Abs(y-.88f);
                    float score=-target-Mathf.Abs(ix/10f-(variation%2==0?.36f:.63f))*.16f-Mathf.Abs(iz/8f-.48f)*.12f;
                    if (score<=best) continue;
                    bool okay=true;float top=center;
                    for (int i=-1;i<=1 && okay;i++) for (int j=-1;j<=1;j++)
                    {
                        if (!Height(x+i*halfX,z+j*halfZ,out var h) || Mathf.Abs(h-center)>.012f)
                        { okay=false;break; }
                        top=Mathf.Max(top,h);
                    }
                    if (!okay) continue;
                    var world=origin+turn*new Vector3(x,top+.0015f,z);
                    // Check clearance for the entire object, including taller parts of this workbench.
                    var clearance=new Bounds(world+Vector3.up*(size.y*.5f+.006f),new Vector3(
                        Mathf.Abs((turn*Vector3.right).x)*2*halfX+Mathf.Abs((turn*Vector3.forward).x)*2*halfZ,
                        Mathf.Max(.008f,size.y-.006f),
                        Mathf.Abs((turn*Vector3.right).z)*2*halfX+Mathf.Abs((turn*Vector3.forward).z)*2*halfZ));
                    foreach (var r in space.details)
                        if (r && r.enabled && !r.transform.IsChildOf(host) && r.bounds.Intersects(clearance))
                        { okay=false; break; }
                    if (!okay) continue;
                    best=score;feet=world;
                    rotation=turn*Quaternion.Euler(0,az*90,0)*(laid?Quaternion.Euler(90,0,0):Quaternion.identity);
                }
            }
            return !float.IsNegativeInfinity(best);
        }
    }

    static Transform Place(Transform group,Prop prop,string role,Vector3 local,float yaw)
        => ColonyArt.Model(group,Library+prop.path,local,yaw,Vector3.zero,role+" "+prop.Name).transform;

    static bool PutOn(Space s,Transform group,Host host,Prop top,int index,float low)
    {
        if (host==null || top==null) return false;
        host.surface ??= new Surface(host.mount);
        if (!host.surface.Rest(s,host.mount,top,low,index,out var feet,out var rotation)) return false;
        var item=Place(group,top,"Top",Vector3.zero,0);
        var vertical=rotation*Vector3.up;
        var extent=top.size*.5f;
        float halfHeight=Mathf.Abs((rotation*Vector3.right).y)*extent.x+
            Mathf.Abs(vertical.y)*extent.y+Mathf.Abs((rotation*Vector3.forward).y)*extent.z;
        item.SetPositionAndRotation(feet+Vector3.up*halfHeight-vertical*extent.y,rotation);
        s.details.AddRange(item.GetComponentsInChildren<Renderer>());
        return true;
    }

    struct Set { public Prop a,f,t; public int score; }
    static IEnumerable<Set> Options(Prop requested,Prop lean,Prop floor,Prop top,Prop lightTop,long allowance)
    {
        var options=new List<Set>();
        foreach (var a in new[] {requested,lean}.Where(p=>p!=null).Distinct())
            foreach (var f in new[] {floor,null}.Distinct())
                foreach (var t in new[] {top,lightTop,null}.Distinct())
                {
                    if (a.cost+(f?.cost??0)+(t?.cost??0)>allowance) continue;
                    options.Add(new Set { a=a,f=f,t=t,score=(f!=null?8:0)+(t!=null?7:0)+
                        (a==requested?2:0)+(t!=null && t==top?1:0) });
                }
        return options.OrderByDescending(o=>o.score);
    }

    static bool FurnishIsland(Space s,Transform group,Row row,Set set,int index,out int tops)
    {
        tops=0;
        if (!s.Find(set.a,set.f,index,out var site,out var floor,out var yaw)) return false;
        var anchor=Place(group,set.a,"Anchor",V3(site.center),yaw);
        Transform companion=null;
        if (set.f!=null)
            companion=Place(group,set.f,"Floor",V3(floor),yaw);
        if (set.t!=null)
        {
            bool rested=false;
            // Choose rigid cart or bedside storage before a soft mattress for a bottle or medical cup.
            if (!row.table && companion && Contains(set.f.Name,"Cart","Box","Trolley"))
                rested=PutOn(s,group,new Host {mount=companion},set.t,index,.18f);
            if (!rested && (row.table || Contains(set.a.Name,"Bench","Sofa") ||
                    (Contains(set.a.Name,"Bed") && Contains(set.t.Name,"Linen","Flashlight"))))
                rested=PutOn(s,group,new Host {mount=anchor},set.t,index,row.table?.54f:.30f);
            if (!rested)
                foreach (var h in s.hosts.Where(h=>!h.used && (h.center-site.center).magnitude<4.5f)
                             .OrderBy(h=>(h.center-site.center).sqrMagnitude))
                    if (PutOn(s,group,h,set.t,index,.48f)) { h.used=true; rested=true; break; }
            if (rested) tops++;
        }
        s.Reserve(site);
        var approach=new Pad(site.Point(0,site.half.y+.40f),new Vector2(Mathf.Min(1f,set.a.size.x+.25f),.75f),yaw);
        s.occupied.Add(approach);
        if (companion) s.Reserve(new Pad(floor,XZ(set.f.size),yaw));
        return true;
    }

    static bool UseStation(Space s,Transform group,Prop floor,Prop top,Prop lightTop,long budget,int index,out int tops)
    {
        tops=0;
        foreach (var host in s.hosts.Where(h=>!h.used).OrderBy(h=>h.center.sqrMagnitude))
        {
            foreach (var prop in new[]{top,lightTop}.Where(p=>p!=null && p.cost<=budget).Distinct())
            {
                if (!PutOn(s,group,host,prop,index,.43f)) continue;
                host.used=true;tops++;
                if (floor!=null && floor.cost+prop.cost<=budget) AddAtStation(s,group,host,floor,index);
                return true;
            }
            if (floor!=null && floor.cost<=budget && AddAtStation(s,group,host,floor,index))
            { host.used=true;return true; }
        }
        return false;
    }

    static bool AddAtStation(Space s,Transform group,Host host,Prop prop,int index)
    {
        for (int band=0;band<2;band++) for (int i=0;i<24;i++)
        {
            float a=(i+index*3)*Mathf.PI/12;
            var dir=new Vector2(Mathf.Cos(a),Mathf.Sin(a));
            var p=host.center+dir*(host.reach+Mathf.Max(prop.size.x,prop.size.z)*.5f+.7f+band*.55f);
            float yaw=270-a*Mathf.Rad2Deg;
            var pad=new Pad(p,XZ(prop.size),yaw);
            if (!s.Free(pad) || !s.Grounded(pad)) continue;
            Place(group,prop,"Floor",V3(p),yaw);s.Reserve(pad);return true;
        }
        return false;
    }

    static string Build(Transform shell,ColonyRoom design,Row row,Catalog catalog,Transform staging,Transform old,int personalCount)
    {
        var space=new Space(shell,design);
        var anchor=catalog.Get(row.anchor);var floor=catalog.Get(row.floor);var top=catalog.Get(row.top);
        var lean=catalog.Get(LeanAnchor(row));var lightTop=top==null?null:catalog.Get(LeanTop(row));
        long baseline=Cost(shell)-(old?Cost(old):0);
        var existingEffects=shell.Find("Personal effects");
        long reserved=2000L*Math.Max(0,personalCount-(existingEffects?existingEffects.childCount:0));
        long headroom=Ceiling[design.id]-1L-baseline-reserved;
        long cheapestAnchor=Math.Min(anchor.cost,lean?.cost??long.MaxValue);
        long accessory=Math.Min(floor.cost,Math.Min(top?.cost??long.MaxValue,lightTop?.cost??long.MaxValue));
        // Door and surface revisions can consume the old savings. Fund one full-size compact pair per
        // requested group, while still preferring an existing desk in rooms that exceed the old target.
        long minimum=row.count*(cheapestAnchor+accessory);
        long limit=Math.Max(minimum,headroom);
        int made=0,tops=0,islands=0;
        long cost=0;
        for (int index=0;index<row.count;index++)
        {
            var group=ColonyArt.Group(staging,row.group+" "+(index+1).ToString("00"));
            long share=(limit-cost)/(row.count-index);
            var options=Options(anchor,lean,floor,top,lightTop,share).ToArray();
            int onTop=0;bool built=false;
            if (headroom<minimum && index%2==1)
                built=UseStation(space,group,floor,top,lightTop,share,index,out onTop);
            foreach (var set in options)
            {
                if (built) break;
                if (set.f==null && set.t==null) continue;
                if (!FurnishIsland(space,group,row,set,index,out onTop)) continue;
                islands++;built=true;break;
            }
            // When the full set cannot fit, vary a new compact station with dressed existing ones.
            var single=options.FirstOrDefault(o=>o.f==null && o.t==null);
            if (!built && index==0 && single.a!=null && FurnishIsland(space,group,row,single,index,out onTop))
            { islands++;built=true; }
            if (!built) built=UseStation(space,group,floor,top,lightTop,share,index,out onTop);
            if (!built && single.a!=null && FurnishIsland(space,group,row,single,index,out onTop))
            { islands++;built=true; }
            if (!built)
            {
                // In a crowded bay the accessory can still occupy a separate free patch. If only
                // used worktops remain, the triangle and clearance checks find a distinct free spot.
                if (floor.cost<=share && space.Find(floor,null,index,out var pad,out _,out var yaw))
                {
                    Place(group,floor,"Floor",V3(pad.center),yaw);space.Reserve(pad);built=true;
                }
                else
                    foreach (var h in space.hosts.Where(h=>h.used))
                    {
                        foreach (var detail in new[]{top,lightTop}.Where(p=>p!=null && p.cost<=share).Distinct())
                            if (PutOn(space,group,h,detail,index,.43f)) { built=true;onTop=1;break; }
                        if (built) break;
                    }
            }
            if (!built) { Object.DestroyImmediate(group.gameObject);continue; }
            cost+=Cost(group);made++;tops+=onTop;
            if (cost>limit) throw new InvalidOperationException("Activity budget exceeded in "+design.id);
        }
        if (made==0) throw new InvalidOperationException("No usable activity group in "+design.id+
            " (room baseline "+baseline+", available triangles "+limit+").");
        return design.id+" "+made+"/"+row.count+" groups, "+islands+" floor islands, "+
            tops+" surface items, +"+cost+" triangles, room "+(baseline+cost)+"/"+Ceiling[design.id]+
            ", reserved "+reserved+", activity allowance "+limit;
    }

    public static void Apply(Transform region,int sector,ColonyPlan plan)
    {
        var rooms=plan.rooms.Where(r=>r.sector==sector && r.id!="F").ToArray();
        if (rooms.Length==0) return;
        string path=Path.GetFullPath(Path.Combine(Application.dataPath,"../../../SourceAssets/ColonyLevel/activity.json"));
        var book=JsonUtility.FromJson<Book>(File.ReadAllText(path));
        if (book?.rooms==null) throw new InvalidDataException("Expected rooms in "+path);
        var rows=book.rooms.ToDictionary(r=>r.id,StringComparer.Ordinal);
        if (!new HashSet<string>(rows.Keys).SetEquals(Ceiling.Keys))
            throw new InvalidDataException("Activity recipes must cover the 44 underground domes.");
        var catalog=new Catalog();
        var personal=PersonalCounts(Path.GetDirectoryName(path));
        var roomRoot=region.Find("Rooms");
        if (!roomRoot) throw new InvalidOperationException("Region has no Rooms group.");
        var replacements=new List<(Transform next,Transform old)>();
        var audit=new List<string>();
        Physics.SyncTransforms();
        try
        {
            foreach (var r in rooms)
            {
                var row=rows[r.id];
                if (string.IsNullOrWhiteSpace(row.group) || row.group.Any(c=>c<32 || c>126) ||
                    string.IsNullOrWhiteSpace(row.anchor) || string.IsNullOrWhiteSpace(row.floor) || row.count<1 || row.count>6)
                    throw new InvalidDataException("Invalid activity recipe for "+r.id);
                var shell=roomRoot.Cast<Transform>().Single(t=>t.name.StartsWith(r.id+" ",StringComparison.Ordinal));
                var old=shell.Find(RootName);
                var next=ColonyArt.Group(shell,"Pending activity islands");
                replacements.Add((next,old));
                personal.TryGetValue(r.id,out int personalCount);
                audit.Add(Build(shell,r,row,catalog,next,old,personalCount));
            }
        }
        catch
        {
            foreach (var entry in replacements) Object.DestroyImmediate(entry.next.gameObject);
            throw;
        }
        foreach (var entry in replacements)
        {
            if (entry.old) Object.DestroyImmediate(entry.old.gameObject);
            entry.next.name=RootName;
        }
        Debug.Log("Activity interiors / "+region.name+"\n"+string.Join("\n",audit));
    }
}
