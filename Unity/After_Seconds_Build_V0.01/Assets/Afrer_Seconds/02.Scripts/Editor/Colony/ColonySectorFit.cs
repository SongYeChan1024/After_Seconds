using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

// Editor-only, deterministic fittings in the existing single-load rooms.
public static class ColonySectorFit
{
    const string Fit="Sector fit", Walls="Architecture";
    static string Source => Path.GetFullPath(Path.Combine(Application.dataPath,"../../../SourceAssets/ColonyLevel"));
    static string SceneFile(int s) => "Assets/Afrer_Seconds/01.Scenes/Stage/"+ColonyLevelEntry.Scenes[s]+".unity";
    static JArray Read(string name) => (JArray)JObject.Parse(File.ReadAllText(Path.Combine(Source,"SectorLayout",name+".json")))[name];
    static Vector2 XZ(Vector3 p) => new Vector2(p.x,p.z);
    static Vector3 V(Vector2 p,float y=0) => new Vector3(p.x,y,p.y);
    static float Yaw(Vector2 forward) => Mathf.Atan2(forward.x,forward.y)*Mathf.Rad2Deg;
    static Transform FindGroup(Transform root,string label) => root.Find(label) ?? ColonyArt.Group(root,label);

    struct Foot
    {
        public Vector2 p,right,front,e;
        public Foot(Vector2 p,float width,float depth,float yaw)
        {
            this.p=p; e=new Vector2(width*.5f,depth*.5f);float a=yaw*Mathf.Deg2Rad;
            right=new Vector2(Mathf.Cos(a),-Mathf.Sin(a));front=new Vector2(-right.y,right.x);
        }
        public Vector2 At(float x,float z) => p+right*x+front*z;
        float Extent(Vector2 axis) => e.x*Mathf.Abs(Vector2.Dot(axis,right))+e.y*Mathf.Abs(Vector2.Dot(axis,front));
        public bool Hits(Foot b,float gap)
        {
            var d=p-b.p;
            return Mathf.Abs(Vector2.Dot(d,right))<e.x+b.Extent(right)+gap && Mathf.Abs(Vector2.Dot(d,front))<e.y+b.Extent(front)+gap &&
                   Mathf.Abs(Vector2.Dot(d,b.right))<b.e.x+Extent(b.right)+gap && Mathf.Abs(Vector2.Dot(d,b.front))<b.e.y+Extent(b.front)+gap;
        }
        public static Foot BoundsOf(Bounds b)=>new Foot(XZ(b.center),b.size.x,b.size.z,0);
        public static Foot RendererBox(MeshRenderer renderer)
        {
            var t=renderer.transform;var axis=XZ(t.forward);
            if(axis.sqrMagnitude<.5f)axis=XZ(t.up);
            float yaw=Yaw(axis);
            var basis=new Foot(Vector2.zero,0,0,yaw);
            var b=renderer.localBounds;
            var lo=new Vector2(float.PositiveInfinity,float.PositiveInfinity);
            var hi=-lo;
            for(int i=0;i<8;i++)
            {
                var pt=XZ(t.TransformPoint(b.center+Vector3.Scale(b.extents,new Vector3((i&1)==0?-1:1,(i&2)==0?-1:1,(i&4)==0?-1:1))));
                var q=new Vector2(Vector2.Dot(pt,basis.right),Vector2.Dot(pt,basis.front));
                lo=Vector2.Min(lo,q);hi=Vector2.Max(hi,q);
            }
            var mid=(lo+hi)*.5f;
            return new Foot(basis.At(mid.x,mid.y),hi.x-lo.x,hi.y-lo.y,yaw);
        }
    }

    static bool Below(Transform t,string name,Transform end)
    {
        for(;t && t!=end;t=t.parent) if(t.name==name) return true;
        return false;
    }

    sealed class Room
    {
        public readonly Transform shell;
        public readonly ColonyRoom plan;
        public readonly bool factory;
        readonly List<Collider> grounds=new List<Collider>();
        readonly List<Foot> barriers=new List<Foot>(),lanes=new List<Foot>();
        readonly Vector2[] outline;
        public readonly List<MeshRenderer> pieces = new List<MeshRenderer>();
        readonly Transform hall;
        readonly BoxCollider slab;
        readonly Transform ignore;
        readonly Transform[] relocating;
        bool Moving(Transform t)=>relocating.Any(r=>r&&t.IsChildOf(r));
        public Room(Transform shell,ColonyRoom plan,Transform ignore)
        {
            this.shell=shell;this.plan=plan;this.ignore=ignore; factory=plan.id=="F";
            relocating=plan.id=="C04"?new[]{shell.Find("Furnishings/02 Communications console")}:
                factory?new[]{shell.Find("F_FactoryHall/Tool trolley below broken window")}:Array.Empty<Transform>();
            if(factory)
            {
                hall=shell.Find("F_FactoryHall");slab=hall.Find("Worn floor").GetComponent<BoxCollider>();
                grounds.Add(slab);
                var yard=hall.Find("F_Exterior/Gravel yard"); if(yard)grounds.Add(yard.GetComponent<BoxCollider>());
                foreach(var c in hall.GetComponentsInChildren<Collider>())
                    if(c is TerrainCollider || c.name=="F_ErodedFactorySite" || c.name=="Level loading apron")grounds.Add(c);
            }
            else {grounds.Add(shell.Find("Vault and slab").GetComponent<MeshCollider>());outline=ColonyDressing.Poly(plan);}
            foreach(var d in plan.doors)
            {
                Vector2 center=XZ(shell.position),mouth=XZ(shell.TransformPoint(d.at));
                Vector2 dir=mouth-center;
                lanes.Add(new Foot((center+mouth)*.5f,2.75f,dir.magnitude+.4f,Yaw(dir)));
                lanes.Add(new Foot(Vector2.Lerp(center,mouth,.84f),2*(d.half+.55f),dir.magnitude*.32f+1.8f,Yaw(dir)));
                // Protect the approach even past the inward end of the door's travel.
                float margin=d.half+.86f;
                var doorForward=XZ(shell.TransformDirection(d.direction)).normalized;
                lanes.Add(new Foot(mouth-doorForward*1.25f,2*margin,2.5f+2*margin,Yaw(doorForward)));
            }
            foreach(var r in shell.GetComponentsInChildren<MeshRenderer>())
            {
                if(!r.enabled || (ignore && r.transform.IsChildOf(ignore)) || Moving(r.transform))continue;
                var t=r.transform;
                if(!factory && !IsContents(t))continue;
                if(factory && (grounds.Any(c=>c && c.transform==t) || t.name=="Gable infill sheet" || Below(t,"F_TornCorrugatedRoof",shell) ||
                    t.name=="Ground around factory" || t.name=="Worn floor" || t.name=="Gravel yard"))continue;
                pieces.Add(r);
                var b=r.bounds;
                if(t.name!="Partition" && b.max.y>shell.position.y+.10f && b.min.y<shell.position.y+2.3f)
                    barriers.Add(plan.id=="C04"?Foot.RendererBox(r):Foot.BoundsOf(b));
            }
            foreach(var c in shell.GetComponentsInChildren<BoxCollider>())
            {
                if(!c.enabled || c.isTrigger || (ignore&&c.transform.IsChildOf(ignore)) || Moving(c.transform) || (!factory&&!IsContents(c.transform)) || grounds.Contains(c))continue;
                var b=c.bounds;if(b.max.y>shell.position.y+.10f && b.min.y<shell.position.y+2.3f)barriers.Add(new Foot(XZ(c.transform.TransformPoint(c.center)), Mathf.Abs(c.size.x*c.transform.lossyScale.x),Mathf.Abs(c.size.z*c.transform.lossyScale.z),c.transform.eulerAngles.y));
            }
        }
        bool IsContents(Transform t)
        {
            while(t.parent && t.parent!=shell)t=t.parent;
            return t.name=="Furnishings"||t.name=="Work islands"||t.name=="Work clusters"||
                t.name=="Interior rooms"||t.name=="Perimeter work bays"||t.name=="Activity islands"||
                t.name=="Security doors"||t.name=="Personal effects"||t.name==Fit;
        }
        public Transform[] Targets(string near)
        {
            var all=shell.GetComponentsInChildren<Transform>().Where(t=>t!=shell && !(ignore&&t.IsChildOf(ignore)) &&
                !Below(t,Fit,shell) && (factory || IsContents(t))).ToArray();
            var exact=all.Where(t=>t.name.Equals(near,StringComparison.OrdinalIgnoreCase)).ToArray();
            return exact.Length>0?exact:all.Where(t=>t.name.IndexOf(near,StringComparison.OrdinalIgnoreCase)>=0).ToArray();
        }
        public bool Clear(Foot f,bool reserveRoute=true)
        {
            if((reserveRoute && lanes.Any(l=>l.Hits(f,.05f))) || barriers.Any(b=>b.Hits(f,.12f)))return false;
            for(int i=0;i<4;i++)
            {
                Vector3 p=V(f.At((i&1)==0?-f.e.x:f.e.x,(i&2)==0?-f.e.y:f.e.y),shell.position.y);
                if(factory)
                {
                    var local=slab.transform.InverseTransformPoint(p)-slab.center;
                    if(Mathf.Abs(local.x)>slab.size.x*.5f-.025f || Mathf.Abs(local.z)>slab.size.z*.5f-.025f)return false;
                }
                else if(!ColonyDressing.Inside(outline,XZ(shell.InverseTransformPoint(p)),.45f))return false;
            }
            return true;
        }
        public bool Floor(Vector2 p,out float y)
        {
            y=float.NegativeInfinity;
            var ray=new Ray(V(p,shell.position.y+(factory?8f:.40f)),Vector3.down);
            foreach(var c in grounds)
                if(c && c.Raycast(ray,out var hit,factory?20f:.7f) && hit.normal.y>.90f)y=Mathf.Max(y,hit.point.y);
            return !float.IsNegativeInfinity(y);
        }
        public bool Level(Foot pad,float y)
        {
            for(int i=0;i<4;i++)
                if(!Floor(pad.At((i&1)==0?-pad.e.x:pad.e.x,(i&2)==0?-pad.e.y:pad.e.y),out var ground) || Mathf.Abs(y-ground)>.055f)return false;
            return true;
        }
        public bool HasHeadroom(Foot pad,float y,float yaw)
        {
            var center=V(pad.p,y+1.01f);
            var half=new Vector3(pad.e.x,.91f,pad.e.y);
            return !Physics.OverlapBox(center,half,Quaternion.Euler(0,yaw,0),~0,QueryTriggerInteraction.Ignore)
                .Any(c=>c.enabled && !(ignore && c.transform.IsChildOf(ignore)) && !Moving(c.transform));
        }
        public void Reserve(IEnumerable<Foot> pads) => barriers.AddRange(pads);
        public bool RouteClear(Foot p) => !lanes.Any(l=>l.Hits(p,.15f));
    }

    sealed class Zone
    {
        public string room,name,near,shape,finish;
        public float span,depth,height;
        public Zone(JToken row)
        {
            room=(string)row["room"];name=(string)row["name"];near=(string)row["near"];shape=(string)row["shape"];
            finish=(string)row["finish"];span=(float)row["span"];height=(float)row["height"];depth=(float)row["returnLength"];
        }
    }
    struct Site
    {
        public Vector2 p;
        public float yaw,width,depth,y,opening,doorZ,side;
        public Vector2 At(float x,float z) => new Foot(p,0,0,yaw).At(x,z);
        public Foot Pad(float x,float z,float w,float d) => new Foot(At(x,z),w,d,yaw);
    }
    static List<Foot> Parts(Zone z,Site a)
    {
        float w=a.width,depth=a.depth;
        var list=new List<Foot>();
        if(z.shape=="gateway")
        {
            float leaf=(w-a.opening)*.5f;
            for(int k=-1;k<=1;k+=2)list.Add(a.Pad(k*(w-leaf)*.5f,0,leaf,.18f));
        }
        else list.Add(a.Pad(0,0,w,z.shape=="service"?.55f:.18f));
        if(depth>.05f)list.Add(a.Pad(a.side*w*.5f,depth*.5f,.18f,depth));
        if(z.shape=="return" && z.room!="C01" && z.room!="C04" || z.shape=="gateway")
            list.Add(a.Pad(-a.side*w*.5f,depth*.5f,.18f,depth));
        return list;
    }

    static Site FindSite(Room room,Zone z,Transform target)
    {
        var rs=target.GetComponentsInChildren<MeshRenderer>().Where(r=>r.enabled).ToArray();
        var center=XZ(target.position);
        if(rs.Length>0){var b=rs[0].bounds;foreach(var r in rs.Skip(1))b.Encapsulate(r.bounds);center=XZ(b.center);}
        bool extend=z.room=="H02"||z.room=="W04"||z.room=="C01";
        var old=target.Find("Partition"); if(!old && extend)
        {
            var interior=room.shell.Find("Interior rooms");
            if(interior)old=interior.Cast<Transform>().OrderBy(t=>(XZ(t.position)-center).sqrMagnitude).FirstOrDefault()?.Find("Partition");
        }
        float best=float.NegativeInfinity;Site found=default;
        float targetYaw=target.eulerAngles.y;
        Vector2 staff=default;bool sight=z.room=="X01" && room.Targets("Staff observation deck").Length>0;
        if(sight)staff=XZ(room.Targets("Staff observation deck")[0].position);
        void Try(Vector2 p,float yaw,float width,float side,float bonus)
        {
            var a=new Site{p=p,yaw=yaw,width=width,depth=z.depth,side=side};
            a.opening=Mathf.Min(width-.4f,Mathf.Clamp(width*.46f,1.35f,2.50f));
            a.doorZ=z.shape=="gateway"?0:Mathf.Max(.95f,a.depth);
            float score=bonus-Vector2.Distance(p,center)-.10f*Vector2.Distance(a.At(0,a.doorZ+1.5f),XZ(room.shell.position))+
                (sight?3f*Vector2.Dot((p-staff).normalized,(a.At(0,1)-p).normalized):0);
            if(score<=best)return;
            var parts=Parts(z,a);if(parts.Any(f=>!room.Clear(f)))return;
            // Walk from the front of the opening into the enclosure, with room to turn inside.
            var clear=a.Pad(0,a.doorZ+.50f,Mathf.Min(a.opening,1.28f),1.83f);
            var inner=a.Pad(0,z.shape=="gateway"?-.52f:Mathf.Max(.56f,a.doorZ*.58f),.94f,.73f);
            var approach=a.Pad(0,a.doorZ+1.17f,1.22f,1.20f);
            var opening=a.Pad(0,a.doorZ,1.22f,1.20f);
            // An open radio office may lead directly onto the aisle. Only the
            // standing surface can share that aisle; the acoustic walls cannot.
            bool privateAisle=z.room!="C04";
            if(!room.Clear(clear,privateAisle)||!room.Clear(inner,privateAisle)||!room.Clear(approach,privateAisle)||!room.Clear(opening,privateAisle)||!room.Floor(p,out a.y)||
                !room.HasHeadroom(approach,a.y,yaw)||!room.HasHeadroom(opening,a.y,yaw)||!room.Level(approach,a.y)||
                !room.Level(clear,a.y)||!room.Level(inner,a.y)||parts.Any(f=>!room.Level(f,a.y)))return;
            best=score;found=a;
        }
        foreach(float width in new[]{z.span,z.span*.94f})
        {
            if(extend && old && old.TryGetComponent<BoxCollider>(out var panel))
                foreach(int side in new[]{1,-1})foreach(float angle in new[]{0f,15f,-15f,90f,-90f})
                {
                    var start=old.TransformPoint(new Vector3(panel.center.x+side*panel.size.x*.5f,0,panel.center.z));
                    float yaw=old.eulerAngles.y+angle;
                    var shift=Quaternion.Euler(0,yaw,0)*Vector3.right*side*(width*.5f+.22f);
                    if(Vector2.Distance(XZ(start+shift),center)<=Mathf.Max(7f,width+2f))Try(XZ(start+shift),yaw,width,side,25f);
                }
            for(float radius=z.room=="C04"?.12f:1.4f;radius<=(z.span>6?15f:10.8f);radius+=.55f)
            for(int i=0;i<32;i++)
            {
                float a=(i+.17f)*Mathf.PI/16;
                var p=center+radius*new Vector2(Mathf.Cos(a),Mathf.Sin(a));
                float inward=Yaw(center-p);
                foreach(float yaw in new[]{inward,inward+90f,inward-90f,targetYaw,targetYaw+180f})
                {
                    Try(p,yaw,width,i%2==0?1:-1,0);
                    if(z.room=="C04")Try(p,yaw,width,i%2==0?-1:1,0);
                }
            }
            if(best>float.NegativeInfinity)break;
        }
        if(float.IsNegativeInfinity(best))throw new InvalidOperationException("No clear subdivision at "+z.room+"/"+z.name+" near "+z.near);
        room.Reserve(Parts(z,found));room.Reserve(new[]{found.Pad(0,found.doorZ+.55f,1.30f,2.50f)});
        return found;
    }

    static void Marker(Transform zone,string label,float z,float width,float depth)
    {
        var marker=ColonyArt.Group(zone,label,new Vector3(0,0,z));
        var box=marker.gameObject.AddComponent<BoxCollider>();
        box.center=new Vector3(0,.95f,0); box.size=new Vector3(width,1.9f,depth); box.enabled=false;
    }

    static void DrawZone(Transform parent,Zone z,Site site,int sector)
    {
        var root=ColonyArt.Group(parent,z.name);
        root.SetPositionAndRotation(V(site.p,site.y),Quaternion.Euler(0,site.yaw,0));
        float width=site.width,h=z.height;
        var frame=ColonyArt.Surface(sector==5?"rust":"dark");
        var body=z.finish=="glass"?ColonyArt.Surface(sector==5?"rust":"wallsteel"):
            z.finish=="concrete"?ColonyFinish.Get("Formwork",sector):ColonyArt.Surface(z.finish);
        var glass=AssetDatabase.LoadAssetAtPath<Material>("Assets/Afrer_Seconds/05.Model/Environment/B1/Materials/B1M_Glass.mat");
        if(!glass)throw new InvalidDataException("Missing architectural glass");
        void Box(Transform t,string label,float x,float y,float zz,float w,float hi,float d,Material m,bool collision=true)
        {
            ColonyArt.Box(t,label,new Vector3(x,y,zz),new Vector3(w,hi,d),m,collision);
        }
        void Panel(string label,float x,float zz,float span,float yaw,bool glazed,bool hatch)
        {
            var panel=ColonyArt.Group(root,label,new Vector3(x,0,zz));panel.localRotation=Quaternion.Euler(0,yaw,0);
            int n=Mathf.Max(1,Mathf.CeilToInt(span/(hatch?2.0f:1.65f)));
            float step=span/n,low=glazed||hatch?Mathf.Min(h-.24f,hatch?.87f:.77f):h-.085f;
            for(int i=0;i<n;i++)
            {
                float px=-span*.5f+(i+.5f)*step;
                Box(panel,"Infill "+(i+1),px,low*.5f,0,step-.044f,low,.14f,body);
                if(glazed)Box(panel,"Observation pane "+(i+1),px,(h+low)*.5f,0,step-.052f,h-low-.068f,.036f,glass);
            }
            for(int i=0;i<=n;i++)
                Box(panel,"Stile "+(i+1),-span*.5f+i*step,h*.5f,0,.052f,h,.165f,frame);
            Box(panel,"Head rail",0,h-.033f,0,span,.066f,.176f,frame);
            if(glazed||hatch)Box(panel,hatch?"Issue ledge":"Glazing sill",0,low,0,span,.072f,hatch?.55f:.18f,ColonyArt.Surface("steel"));
            if(!glazed && !hatch)
                Box(panel,"Wear rail",0,Mathf.Min(.83f,h*.54f),.077f,span,.09f,.02f,frame,false);
        }
        bool glazed=z.finish=="glass";
        if(z.shape=="gateway")
        {
            float leaf=(width-site.opening)*.5f;
            for(int k=-1;k<=1;k+=2)Panel(k<0?"Left jamb":"Right jamb",k*(width-leaf)*.5f,0,leaf,0,glazed,false);
            if(h>=2.18f)Box(root,"Opening lintel",0,h-.035f,0,site.opening,.07f,.16f,frame);
        }
        else Panel(z.shape=="service"?"Service window":"Back wall",0,0,width,0,glazed,z.shape=="service");
        if(site.depth>.05f)
        {
            Panel("Side return",site.side*width*.5f,site.depth*.5f,site.depth,90,glazed,false);
            if(z.shape=="return" && z.room!="C01" && z.room!="C04" || z.shape=="gateway")
                Panel("Far return",-site.side*width*.5f,site.depth*.5f,site.depth,90,glazed,false);
        }
        Marker(root,"Clear opening",site.doorZ,1.22f,1.2f);
        Marker(root,"Clear approach",site.doorZ+1.17f,1.22f,1.2f);
    }

    static void ResetSources(Transform shell,Transform old)
    {
        if(!old)return;
        foreach(Transform zone in old)
        {
            var records=zone.Find("Source poses");if(!records)continue;
            foreach(Transform record in records)
            {
                var source=shell.Find(record.name.Replace('|','/'));
                if(!source)throw new InvalidDataException("Missing relocated furnishing: "+record.name);
                source.SetLocalPositionAndRotation(record.localPosition,record.localRotation);
            }
        }
    }

    // Bounding corners in the installation frame, independent of the mesh's import axes.
    static Bounds LocalBounds(Transform frame,Transform source)
    {
        bool found=false;var bounds=new Bounds();
        foreach(var r in source.GetComponentsInChildren<MeshRenderer>().Where(r=>r.enabled && r.TryGetComponent<MeshFilter>(out _)))
        {
            var b=r.localBounds;var matrix=frame.worldToLocalMatrix*r.localToWorldMatrix;
            for(int k=0;k<8;k++)
            {
                var p=matrix.MultiplyPoint3x4(b.center+Vector3.Scale(b.extents,new Vector3((k&1)==0?-1:1,(k&2)==0?-1:1,(k&4)==0?-1:1)));
                if(found)bounds.Encapsulate(p);else{bounds=new Bounds(p,Vector3.zero);found=true;}
            }
        }
        if(!found)throw new InvalidDataException("Empty installation: "+source.name);
        return bounds;
    }

    static void Seat(Transform zone,Transform source,float x,float floor,float z,float yaw)
    {
        source.rotation=zone.rotation*Quaternion.Euler(0,yaw,0);
        var b=LocalBounds(zone,source);
        source.position+=zone.TransformVector(new Vector3(x-b.center.x,floor-b.min.y,z-b.center.z));
    }

    static Transform Relocate(Transform zone,Transform shell,string path,float x,float y,float z,float yaw)
    {
        var source=shell.Find(path);
        if(!source)throw new InvalidDataException("Missing use-side furnishing "+shell.name+"/"+path);
        var poses=FindGroup(zone,"Source poses");
        var saved=ColonyArt.Group(poses,path.Replace('/','|'));
        saved.SetLocalPositionAndRotation(source.localPosition,source.localRotation);
        Seat(zone,source,x,y,z,yaw);
        return source;
    }

    const string Library="Assets/Afrer_Seconds/05.Model/Props/";
    static void Equip(Transform zone,Transform shell,Zone z,Site site)
    {
        var w=site.width;
        if(z.room=="H02")
        {
            // The existing serving counter retains its first tray stack. The second
            // stack now occupies the return side of the staffed serving aperture.
            var ledge=zone.Find("Service window/Issue ledge");
            var top=LocalBounds(zone,ledge).max.y;
            var source=Relocate(zone,shell,"Furnishings/04 Serving counter/Serving counter_TrayStack2",w*.374f,top+.001f,0,0);
            var tray=LocalBounds(zone,source);var ledgeBounds=LocalBounds(zone,ledge);
            if(tray.size.z>ledgeBounds.size.z+.002f)
                Seat(zone,source,w*.374f,top+.001f,0,90);
            tray=LocalBounds(zone,source);
            if(tray.min.z<ledgeBounds.min.z-.002f||tray.max.z>ledgeBounds.max.z+.002f)
                throw new InvalidDataException("Tray extends past the serving ledge");
        }
        else if(z.room=="X01")
        {
            Relocate(zone,shell,"Furnishings/05 Group waiting bench",-w*.25f,0,.64f,0);
        }
        else if(z.room=="W04")
        {
            Relocate(zone,shell,"Furnishings/03 Personal lockers",-w*.32f,0,.40f,180);
            var equipment=ColonyArt.Group(zone,"Installed equipment");
            var bench=ColonyArt.Model(equipment,Library+"1F/F1_Bench.fbx",Vector3.zero,0,new Vector3(1.28f,.55f,.48f),"Changing bench");
            Seat(zone,bench.transform,w*.215f,0,.37f,0);
        }
        else if(z.room=="C01")
        {
            Relocate(zone,shell,"Furnishings/01 Control window/Window duty console",w*.22f,0,.71f,180);
        }
        else if(z.room=="P01")
        {
            Relocate(zone,shell,"Interior rooms/Receiving clerk window 1/P04_RecordsCabinet",-w*.29f,0,.62f,180);
            var equipment=ColonyArt.Group(zone,"Installed equipment");
            var desk=ColonyArt.Box(equipment,"Receipt writing shelf",new Vector3(.72f,.91f,.36f),new Vector3(1.14f,.075f,.51f),ColonyArt.Surface("wood"));
            foreach(float dx in new[]{-.42f,.42f})ColonyArt.Box(equipment,"Shelf support",new Vector3(.72f+dx,.78f,.23f),new Vector3(.045f,.24f,.34f),ColonyArt.Surface("steel"));
            var paper=ColonyArt.Model(equipment,Library+"B4/Pickup_Clipboard.fbx",Vector3.zero,0,new Vector3(.27f,.06f,.32f),"Receiving tally");
            Seat(zone,paper.transform,.70f,LocalBounds(zone,desk.transform).max.y+.001f,.37f,-9);
        }
        else if(z.room=="P02")
        {
            Relocate(zone,shell,"Interior rooms/Order picking bench 1/P11_CargoHandTruck",-w*.31f,0,.64f,176);
            var equipment=ColonyArt.Group(zone,"Installed equipment");
            var caseRoot=ColonyArt.Model(equipment,Library+"Common/AS01_Crate.fbx",Vector3.zero,0,new Vector3(.69f,.64f,.61f),"Checked outbound case");
            Seat(zone,caseRoot.transform,w*.30f,0,.50f,2);
        }
        else if(z.room=="P07")
        {
            var sink=Relocate(zone,shell,"Interior rooms/Water sample station 1/CP_WashBench",-.45f,0,.72f,180);
            var sb=LocalBounds(zone,sink);
            Seat(zone,sink,-w*.5f+.16f+sb.extents.x,0,.14f+sb.extents.z,180);
            var cart=Relocate(zone,shell,"Interior rooms/Water sample station 1/LP_SampleTrolley",.95f,0,.72f,180);
            var cb=LocalBounds(zone,cart);
            Seat(zone,cart,w*.5f-.16f-cb.extents.x,0,.18f+cb.extents.z,180);
            if(LocalBounds(zone,sink).Intersects(LocalBounds(zone,cart)))throw new InvalidDataException("Sample trolley intersects the wash bench");
        }
        else if(z.room=="F" && z.finish=="glass")
        {
            var equipment=ColonyArt.Group(zone,"Installed equipment");
            var desk=ColonyArt.Model(equipment,Library+"1F/FD_Desk.fbx",Vector3.zero,0,new Vector3(1.48f,1.15f,.77f),"Dispatch desk");
            var chair=ColonyArt.Model(equipment,Library+"1F/F1_OfficeChair.fbx",Vector3.zero,0,new Vector3(.59f,.99f,.58f),"Dispatch chair");
            Seat(zone,desk.transform,-.65f,0,.58f,0);Seat(zone,chair.transform,-.94f,0,1.36f,165);
            var deskTop=LocalBounds(zone,desk.transform);
            // Trace the display mesh itself to find the writing surface below the rear fittings.
            var points=new List<Vector3>();
            foreach(var mesh in desk.GetComponentsInChildren<MeshFilter>().Where(m=>m.sharedMesh))
            {
                var temp=ColonyArt.Group(mesh.transform,"Temporary desktop query");
                try
                {
                    var mc=temp.gameObject.AddComponent<MeshCollider>();mc.sharedMesh=mesh.sharedMesh;Physics.SyncTransforms();
                    foreach(float dx in new[]{0f,.18f,-.18f})foreach(float dz in new[]{0f,.10f,-.10f})
                    {
                        var p=zone.TransformPoint(new Vector3(deskTop.center.x+dx,1.19f,deskTop.center.z+dz));
                        if(mc.Raycast(new Ray(p,Vector3.down),out var hit,.62f)&&hit.normal.y>.94f)points.Add(zone.InverseTransformPoint(hit.point));
                    }
                }finally{Object.DestroyImmediate(temp.gameObject);}
            }
            if(points.Count==0)throw new InvalidDataException("No writing surface on dispatch desk");
            var at=points.OrderBy(p=>Mathf.Abs(p.y-.78f)).First();
            var book=ColonyArt.Model(equipment,Library+"B4/Pickup_Clipboard.fbx",Vector3.zero,0,new Vector3(.26f,.08f,.31f),"Shift tally board");
            Seat(zone,book.transform,at.x,at.y+.001f,at.z,12f);
        }
        ColonyFunctionalFixtures.Apply(zone,shell,z.room);
    }

    public static int Apply(Transform region,int sector,ColonyPlan plan)
    {
        if(EditorApplication.isPlayingOrWillChangePlaymode)throw new InvalidOperationException("Exit Play before fitting architecture");
        var layout=Read("zones").Select(r=>new Zone(r)).ToLookup(z=>z.room);
        Physics.SyncTransforms();
        int count=0;
        foreach(var r in plan.rooms.Where(r=>r.sector==sector))
        {
            if(r.id=="H06")
            {
                // The observer desk and its instruments move together. This measured
                // offset keeps the pod's service side connected to the room entry.
                var desk=region.Find("Rooms/"+r.id+" "+r.name+"/Activity islands/Observer note station 01");
                if(!desk)throw new InvalidDataException("Missing H06 observer station");
                desk.localPosition=new Vector3(.60f,desk.localPosition.y,desk.localPosition.z);
            }
            var zones=layout[r.id].ToArray();if(zones.Length==0)continue;
            var shell=region.Find("Rooms/"+r.id+" "+r.name);
            var fit=FindGroup(shell,Fit);var old=fit.Find(Walls);
            ResetSources(shell,old);
            Physics.SyncTransforms();
            var room=new Room(shell,r,old);
            var stage=ColonyArt.Group(fit,"Architecture pending");
            try
            {
                foreach(var z in zones)
                {
                    var targets=room.Targets(z.near);
                    if(targets.Length==0)throw new InvalidDataException("Missing anchor "+r.id+"/"+z.near);
                    var target=targets.OrderBy(t=>t.name.Length).First();
                    var site=FindSite(room,z,target);
                    DrawZone(stage,z,site,sector);
                    Equip(stage.Find(z.name),shell,z,site);count++;
                }
                if(old)Object.DestroyImmediate(old.gameObject);stage.name=Walls;
            }
            catch {Object.DestroyImmediate(stage.gameObject);throw;}
        }
        Physics.SyncTransforms();
        return count;
    }

    public static string StructuresSaved() => SaveRange(0,5,false);
    public static string ApplySaved() => SaveRange(0,5,true);
    public static string ApplySectorSaved(int sector)
    {
        if(sector<0 || sector>=ColonyLevelEntry.Scenes.Length)throw new ArgumentOutOfRangeException(nameof(sector));
        return SaveRange(sector,sector,true);
    }
    static string SaveRange(int first,int last,bool props)
    {
        if(EditorApplication.isPlayingOrWillChangePlaymode)throw new InvalidOperationException("Exit Play before fitting architecture");
        var setup=EditorSceneManager.GetSceneManagerSetup();
        for(int i=0;i<SceneManager.sceneCount;i++)
            if(SceneManager.GetSceneAt(i).isDirty)throw new InvalidOperationException("Save open scene before updating sectors: "+SceneManager.GetSceneAt(i).name);
        var plan=ColonyBuilder.ReadPlan();var saved=new List<string>();
        try
        {
            for(int s=first;s<=last;s++)
            {
                var scene=EditorSceneManager.OpenScene(SceneFile(s));
                var region=scene.GetRootGameObjects().Select(g=>g.transform).Single(t=>t.Find("Rooms"));
                // Solve from the same authored baseline on rerun. Previously fitted
                // props are rebuilt after the walls, so they cannot steer those walls.
                var previous=props?region.Find("Rooms").Cast<Transform>()
                    .SelectMany(t=>new[]{t.Find(Fit+"/Props"),t.Find(Fit+"/Prop supports")})
                    .Where(t=>t && t.gameObject.activeSelf).ToArray():Array.Empty<Transform>();
                int count;
                try{foreach(var t in previous)t.gameObject.SetActive(false);count=Apply(region,s,plan);}
                finally{foreach(var t in previous)t.gameObject.SetActive(true);}
                if(props){ColonySectorProps.Apply(region,s,plan);ColonySecondaryLods.Apply(region);}
                EditorSceneManager.MarkSceneDirty(scene);
                if(!EditorSceneManager.SaveScene(scene))throw new IOException("Failed to save "+scene.path);
                saved.Add(scene.name+"="+count);
            }
        }
        finally {EditorSceneManager.RestoreSceneManagerSetup(setup);}
        return string.Join(", ",saved);
    }
}
