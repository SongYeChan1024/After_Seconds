using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

// Fitted, open-sided room divisions. All distances are metres in the room frame.
public static class ColonyPartitions
{
    [Serializable] sealed class Layout { public Bay[] rooms; }
    [Serializable] sealed class Bay {
        public string id, name, wall, asset, second;
        public float span, height;
        public int bays;
    }
    static Dictionary<string,Bay> recipes;
    const string Props = "Assets/Afrer_Seconds/05.Model/Props/";
    public static void Read()
    {
        string path = Path.GetFullPath(Path.Combine(Application.dataPath, "../../../SourceAssets/ColonyLevel/partitions.json"));
        recipes = JsonUtility.FromJson<Layout>(File.ReadAllText(path)).rooms.ToDictionary(b=>b.id);
        if(recipes.Count!=44) throw new InvalidDataException("Expected 44 partition layouts.");
    }

    struct Site
    {
        public Vector3 pos;
        public Quaternion rotation;
        public float width;
    }

    // Reserve the whole furniture bay and a standing strip in front. The door
    // fan tapers to a walking aisle at the centre, keeping wide mouths clear.
    static bool Fit(ColonyRoom r, Vector2[] outline, Vector3 p, Quaternion q, float width, float depth, float back, List<Rect> occupied)
    {
        for(int iz=0;iz<4;iz++) for(int ix=0;ix<=5;ix++)
        {
            var v=p+q*new Vector3(width*(ix/5f-.5f),0,Mathf.Lerp(-back,depth,iz/3f));
            var point=new Vector2(v.x,v.z);
            if(!ColonyDressing.Inside(outline,point,.48f))return false;
            foreach(var box in occupied) if(box.Contains(point))return false;
            foreach(var d in r.doors)
            {
                Vector3 line=d.at;float t=Mathf.Clamp01(Vector3.Dot(v,line)/line.sqrMagnitude);
                float lane=Mathf.Lerp(1.38f,d.half+.45f,Mathf.SmoothStep(0,1,Mathf.InverseLerp(.65f,1,t)));
                if((v-line*t).sqrMagnitude<lane*lane)return false;
            }
        }
        // Also reject thin or entirely enclosed obstructions missed by the lattice.
        Vector3 center=p+q*Vector3.forward*((depth-back)*.5f);
        var cross=q*Vector3.right;var front=q*Vector3.forward;
        var mid=new Vector2(center.x,center.z);
        var side=new Vector2(cross.x,cross.z);var normal=new Vector2(front.x,front.z);
        var ex=new Vector2(width*.5f,(depth+back)*.5f);
        foreach(var rect in occupied)
        {
            var delta=rect.center-mid;var e=rect.size*.5f;
            if(Mathf.Abs(delta.x)>e.x+Mathf.Abs(side.x)*ex.x+Mathf.Abs(normal.x)*ex.y ||
               Mathf.Abs(delta.y)>e.y+Mathf.Abs(side.y)*ex.x+Mathf.Abs(normal.y)*ex.y)continue;
            if(Mathf.Abs(Vector2.Dot(delta,side))<=ex.x+Mathf.Abs(side.x)*e.x+Mathf.Abs(side.y)*e.y &&
               Mathf.Abs(Vector2.Dot(delta,normal))<=ex.y+Mathf.Abs(normal.x)*e.x+Mathf.Abs(normal.y)*e.y)return false;
        }
        return true;
    }

    static bool Find(ColonyRoom room, Vector2[] outline, Bay recipe, List<Rect> used, List<Vector3> placed, float factor,out Site result)
    {
        result=default;float best=float.NegativeInfinity;float width=recipe.span*factor;
        float depth=width>=7f?4.35f:factor<.8f?1.55f:2.75f;
        // Ordered polar samples keep layouts deterministic through repeated builds.
        foreach(float ring in new[]{.52f,.67f,.79f,.40f,.88f,.31f})
        for(int i=0;i<64;i++)
        {
            float angle=(i+.31f)*Mathf.PI/32;var p=ColonyShell.Outline(room,angle)*ring;
            var forward=-p.normalized;
            var q=Quaternion.LookRotation(forward);
            if(!Fit(room,outline,p,q,width+.45f,depth,OppositeCounter(recipe.id)&&factor>=.8f?1.85f:.46f,used))continue;
            float nearest=placed.Count==0?0:placed.Min(v=>Vector3.Distance(v,p));
            if(placed.Count!=0 && nearest<width+1.65f)continue;
            // Prefer positions near an existing workstation in the same room
            // and keep the middle of major halls visually open.
            float work=room.fixtures.Min(f=>(p-f.pos).magnitude);
            float score=-Mathf.Abs(work-(width*.6f+2))-.6f*Mathf.Abs(ring-.63f)+Mathf.Min(12,nearest)*.6f;
            if(score<=best)continue;
            best=score;result=new Site{pos=p,rotation=q,width=width};
        }
        return best>float.NegativeInfinity;
    }

    public static void Build(Transform shell,ColonyRoom room)
    {
        var spec=recipes[room.id];
        var outline=ColonyDressing.Poly(room);
        var occupied=new List<Rect>();var placed=new List<Vector3>();
        foreach(string groupName in new[]{"Furnishings","Perimeter work bays","Work islands","Work clusters"})
        {
            var group=shell.Find(groupName);if(!group)continue;
            foreach(Transform obj in group){
                var b=ColonyDressing.Footprint(shell,obj);
                if(b.width>0)occupied.Add(ColonyDressing.Grow(b,.46f));
            }
        }
        var root=ColonyArt.Group(shell,"Interior rooms");
        int limit=Mathf.Clamp(spec.bays,1,4);
        for(int i=0;i<limit;i++)
        {
            Site site;bool compact=false;
            if(!Find(room,outline,spec,occupied,placed,1,out site))
            {
                if(i>0)break;
                compact=true;
                if(!Find(room,outline,spec,occupied,placed,.72f,out site))throw new InvalidOperationException("No partition site in "+room.id);
            }
            var bay=ColonyArt.Group(root,spec.name+" "+(i+1),site.pos);
            bay.localRotation=site.rotation;
            float depth=site.width>=7f?3.65f:compact?.96f:1.55f;
            var wall=ColonyArt.Group(bay,"Partition");
            BuildWall(wall,spec.wall,site.width,spec.height,depth,room.sector,i%2==0?1:-1);
            ColonyPartitionMesh.Combine(wall,room.id,i);
            if(site.width>=7f)
            {
                // Two teams can use a booth in the control and trial halls.
                foreach(float dx in new[]{-.24f,.24f}){
                    
                    PlaceObjects(bay,spec,site.width*.48f,false,i,dx*site.width);
                }
            }
            else PlaceObjects(bay,spec,site.width,compact,i);
            FinishEquipment(bay,room.id);
            occupied.Add(ColonyDressing.Grow(ColonyDressing.Footprint(shell,bay),.7f));placed.Add(site.pos);
        }
    }

    static bool OppositeCounter(string id) => id=="H01" || id=="R03";
    static bool IsBed(string asset) => asset.Contains("Bunk") || asset.Contains("Bed.");

    static void PlaceObjects(Transform bay,Bay spec,float width,bool compact,int index,float offset=0)
    {
        bool small=compact||width<3.0f;
        bool sleeping=IsBed(spec.asset);
        float mainWidth=sleeping?width*.54f:small?width*.70f:width*.50f;
        string a=(small && index%2==1)?spec.second:spec.asset;
        float cx=offset+(small?0:-width*.18f);
        var primary=ColonyArt.Model(bay,Props+a,new Vector3(cx,0,sleeping?1.24f:compact?.57f:.86f),0,
            new Vector3(mainWidth,2.10f,sleeping?2.22f:compact?.82f:1.35f),Path.GetFileNameWithoutExtension(a));
        if(small)return;
        bool countertop=spec.second.EndsWith("MealTraySet.fbx",StringComparison.Ordinal);
        if(countertop){
            ColonyArt.Model(bay,Props+spec.second,Vector3.zero,12,new Vector3(.50f,.15f,.34f),"Meal tray");
            FitServingLedge(bay);
        }else{
            bool across=OppositeCounter(spec.id);
            var pos=across?new Vector3(offset,0,-.93f):new Vector3(offset+width*.29f,0,1.05f);
            ColonyArt.Model(bay,Props+spec.second,pos,across?180:-12,
                new Vector3(width*.28f,1.95f,1.05f),Path.GetFileNameWithoutExtension(spec.second));
        }
    }

    public static void RefreshBayFinishes(Transform room,ColonyRoom design)
    {
        var root=room.Find("Interior rooms");
        var spec=recipes[design.id];
        for(int i=0;i<root.childCount;i++)
        {
            var bay=root.GetChild(i);
            var previous=bay.Find("Partition");
            var colliders=previous.GetComponents<BoxCollider>();
            float width=colliders[0].size.x-.09f, height=colliders[0].size.y;
            float depth=colliders[1].size.z;
            int side=colliders[1].center.x<0?-1:1;
            var refit=previous.Find("Interior refit complete");
            if(refit)refit.SetParent(bay,false);
            UnityEngine.Object.DestroyImmediate(previous.gameObject);
            var wall=ColonyArt.Group(bay,"Partition");
            wall.SetAsFirstSibling();
            if(refit)refit.SetParent(wall,false);
            BuildWall(wall,spec.wall,width,height,depth,design.sector,side);
            ColonyPartitionMesh.Combine(wall,design.id,i);
            if(design.id=="W05" && bay.Find("SF_LivingBed"))
            {
                foreach(Transform mount in bay.Cast<Transform>().Where(t=>t!=wall).ToArray())
                    UnityEngine.Object.DestroyImmediate(mount.gameObject);
                PlaceObjects(bay,spec,width,width<spec.span*.8f,i);
            }
            FinishEquipment(bay,design.id);
        }
    }

    static void FinishEquipment(Transform bay,string roomId)
    {
        if(roomId=="H02"){FitServingLedge(bay);return;}
        if(roomId=="H06"){
            var console=bay.Find("B5_IsolationMonitoringConsole");
            if(console)console.localRotation=Quaternion.Euler(0,180,0);
            return;
        }
        if(roomId!="R05")return;
        var scanner=bay.Find("ID_SlideScanner");
        if(!scanner || scanner.Find("Instrument bench"))return;
        var mounts=bay.Cast<Transform>().Where(t=>t.name!="Partition").ToArray();
        var box=new Bounds();bool first=true;
        foreach(var mount in mounts)
        foreach(var mesh in mount.GetComponentsInChildren<MeshRenderer>()){
            var b=mesh.localBounds;
            for(int n=0;n<8;n++){
                var point=b.center+Vector3.Scale(b.extents,new Vector3((n&1)==0?-1:1,(n&2)==0?-1:1,(n&4)==0?-1:1));
                var v=bay.InverseTransformPoint(mesh.transform.TransformPoint(point));
                if(first){box=new Bounds(v,Vector3.zero);first=false;}else box.Encapsulate(v);
            }
        }
        if(first)return;
        foreach(var mount in mounts)mount.localPosition+=Vector3.up*.89f;
        var table=ColonyArt.Group(bay,"Instrument bench",new Vector3(box.center.x,0,box.center.z));
        float w=box.size.x+.075f,d=box.size.z+.07f;
        var steel=ColonyArt.Surface("steel");
        ColonyArt.Box(table,"Resin worktop",Vector3.up*.85f,new Vector3(w,.08f,d),ColonyArt.Surface("dark"));
        foreach(float x in new[]{-.5f*w+.08f,.5f*w-.08f})
        foreach(float z in new[]{-.5f*d+.08f,.5f*d-.08f})
            ColonyArt.Box(table,"Bench leg",new Vector3(x,.407f,z),new Vector3(.065f,.815f,.065f),steel,false);
        table.SetParent(scanner,true);
    }

    // The machine roof is two metres high. The customer stands at the pass shelf.
    public static void FitServingLedge(Transform bay)
    {
        var tray=bay.Find("Meal tray");
        if(!tray)return;
        var machine=bay.Cast<Transform>().First(t=>t.name!="Partition" && t!=tray);
        var shelf=machine.Find("Serving ledge");
        if(!shelf)
        {
            float front=float.NegativeInfinity;
            foreach(var rr in machine.GetComponentsInChildren<MeshRenderer>()){
                var b=rr.localBounds;
                for(int i=0;i<8;i++){
                    var vertex=b.center+Vector3.Scale(b.extents,new Vector3((i&1)==0?-1:1,(i&2)==0?-1:1,(i&4)==0?-1:1));
                    front=Mathf.Max(front,bay.InverseTransformPoint(rr.transform.TransformPoint(vertex)).z);
                }
            }
            var station=ColonyArt.Group(bay,"Serving ledge",new Vector3(machine.localPosition.x,0,front+.23f));
            station.SetParent(machine,true);
            var steel=ColonyArt.Surface("steel");
            ColonyArt.Box(station,"Tray shelf",new Vector3(0,.927f,0),new Vector3(.96f,.055f,.52f),steel);
            foreach(float x in new[]{-.36f,.36f}){
                ColonyArt.Box(station,"Shelf leg",new Vector3(x,.45f,.12f),new Vector3(.046f,.90f,.046f),steel,false);
                ColonyArt.Box(station,"Mounting foot",new Vector3(x,.027f,.12f),new Vector3(.12f,.054f,.12f),steel,false);
            }
            shelf=station;
        }
        tray.position=shelf.TransformPoint(new Vector3(0,.955f,0));
    }

    static void BuildWall(Transform wall,string style,float width,float height,float depth,int sector,int end)
    {
        var trim=ColonyArt.Surface("dark");
        var steel=ColonyArt.Surface("steel");
        var face=style=="tile"?ColonyArt.Surface("tile"):style=="screen"?ColonyArt.Surface("paint"):
                 style=="solid"?ColonyFinish.Get("Formwork",sector):ColonyArt.Surface("wallsteel");
        float x=width*.5f;
        // The knee wall, mullions and returns make a usable alcove. Glazing
        // and spaced slats preserve sight lines above the working surface.
        float sill=style=="window"?Mathf.Min(height*.45f,.98f):style=="rail"?.13f:style=="louver"?height*.37f:height;
        void Box(string label,float px,float py,float pz,float sx,float sy,float sz,Material mat)
        {ColonyArt.Box(wall,label,new Vector3(px,py,pz),new Vector3(sx,sy,sz),mat,false);}
        Box("Wall panels",0,sill*.5f,0,width,sill,.15f,face);
        Box("Recessed kick rail",0,.075f,.078f,width,.15f,.045f,trim);
        Box("Head track",0,height,0,width+.07f,.075f,.19f,steel);
        int panels=Mathf.Max(2,Mathf.CeilToInt(width/1.85f));
        for(int n=0;n<=panels;n++)
            Box("Frame upright",Mathf.Lerp(-x,x,(float)n/panels),height*.5f,0,.075f,height,.18f,trim);
        if(style=="window"){
            Box("Vision panel",0,(sill+height)*.5f,0,width-.07f,height-sill-.05f,.028f,AssetDatabase.LoadAssetAtPath<Material>("Assets/Afrer_Seconds/05.Model/Environment/B1/Materials/B1M_Glass.mat"));
            Box("Glazing sight strip",0,(height+sill)*.5f,.019f,width-.09f,.018f,.008f,steel);
            Box("Glazing bead",0,sill,0,width,.055f,.19f,steel);
        }else if(style=="rail"||style=="louver"){
            int n=style=="rail"?2:Mathf.Max(3,Mathf.RoundToInt((height-sill)/.16f));
            for(int j=0;j<n;j++){float y=Mathf.Lerp(sill,height,(j+.55f)/n);Box("Cross rail",0,y,0,width,.048f,style=="rail"?.06f:.14f,steel);}
        }else{
            Box("Protection strip",0,Mathf.Min(1f,.64f*height),.095f,width,.08f,.055f,steel);
        }
        float returnH=style=="rail"?height:style=="window"?sill:height*.82f;
        if(style=="rail"){
            Box("Return handrail",x*end,returnH,depth*.5f,.075f,.07f,depth,steel);
            Box("Return stanchion",x*end,returnH*.5f,depth,.075f,returnH,.075f,trim);
        }else{
            Box("Return wall",x*end,returnH*.5f,depth*.5f,.15f,returnH,depth,face);
            Box("Return cap",x*end,returnH,depth*.5f,.185f,.06f,depth,steel);
        }
        if(width>=7f)
        {
            float canopy=depth*.6f;
            Box("Acoustic soffit",0,height+.14f,canopy*.5f,width,.22f,canopy,face);
            Box("Steel fascia",0,height+.13f,canopy,width,.24f,.09f,trim);
            foreach(float post in new[]{-x,x})
                Box("Cantilever beam",post,height-.04f,canopy*.5f,.14f,.19f,canopy,steel);
        }
        if(style=="solid" || style=="window" || style=="tile")
        {
            float lensWidth=Mathf.Min(width*.58f,1.5f);
            Box("Work lamp casing",0,height-.13f,.16f,lensWidth+.10f,.12f,.24f,trim);
            Box("Work lamp diffuser",0,height-.184f,.20f,lensWidth,.035f,.15f,ColonyArt.Surface("light"));
        }
        var back=wall.gameObject.AddComponent<BoxCollider>();back.center=Vector3.up*height*.5f;back.size=new Vector3(width+.09f,height,.18f);
        var edge=wall.gameObject.AddComponent<BoxCollider>();edge.center=new Vector3(x*end,returnH*.5f,depth*.5f);edge.size=new Vector3(.17f,returnH,depth);
    }
}
