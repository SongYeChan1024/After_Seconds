using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using Unity.Collections;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

// Editor-only placement of reviewed models on named, sampled surfaces in the six colony scenes.
public static class ColonySectorProps
{
    const string AssetFolder = "Assets/Afrer_Seconds/05.Model/Props/SectorVarco/";
    static readonly string[] Sectors = { "habitat", "research", "staff", "security", "logistics", "factory" };
    static readonly HashSet<string> Expected = new HashSet<string>(new[] {
        "IntakeDialScale","PortionLadleStand","LedgerCradle","SlideViewer","CoffeeUrn","MopBucketCart",
        "ShiftCardPunch","OperatorHeadsetStand","CargoStrapReel","FastenerSortPan","LoadingDockRampPlate","WorkerLunchPail"
    });

    class Item { public string id, asset, room, near; public int faces; public float length; public bool floor; }

    static List<Item> ReadApproved(int sector)
    {
        var dir=Path.GetFullPath(Path.Combine(Application.dataPath,"../../../SourceAssets/ColonyLevel/SectorVarco"));
        var approved=((JArray)JObject.Parse(File.ReadAllText(Path.Combine(dir,"accepted.json")))["items"])
            .Where(x=>(bool?)x["approved"]==true).ToDictionary(x=>(string)x["id"]);
        if(!Expected.SetEquals(approved.Keys))
            throw new InvalidDataException("Sector props need all 12 reviewed FBXs. Awaiting: "+string.Join(", ",Expected.Except(approved.Keys)));
        var list=new List<Item>(); var seen=new HashSet<string>();
        for(int i=0;i<Sectors.Length;i++)
        {
            var book=JObject.Parse(File.ReadAllText(Path.Combine(dir,"manifests",Sectors[i]+".json")));
            var entries=(JArray)book["items"];
            if((string)book["sector"]!=Sectors[i] || entries.Count!=2) throw new InvalidDataException("Sector prop manifest "+Sectors[i]);
            foreach(var rec in entries)
            {
                string id=(string)rec["id"];
                if(!seen.Add(id)||!approved.TryGetValue(id,out var row))throw new InvalidDataException("Unreviewed or duplicate prop "+id);
                string asset=(string)row["asset"]; int n=(int)row["triangles"]; float length=(float)rec["length"];
                if(asset!=AssetFolder+id+".fbx" || n<=0 || length<=0 || (float)row["length"]<=0)
                    throw new InvalidDataException("Bad approved model record "+id);
                if(!AssetDatabase.LoadAssetAtPath<GameObject>(asset) ||
                    !AssetDatabase.LoadAssetAtPath<Texture2D>(AssetFolder+id+"_Albedo.png") ||
                    !AssetDatabase.LoadAssetAtPath<Texture2D>(AssetFolder+id+"_Normal.png"))
                    throw new InvalidDataException("Complete approved sector prop import before placement: "+id);
                if(i!=sector)continue;
                foreach(string room in rec["rooms"].Values<string>())
                {
                    var near=(string)rec["nearByRoom"]?[room] ?? (string)rec["nearByPlace"]?["F "+(id=="WorkerLunchPail"?"inside":"outside")] ?? (string)rec["near"];
                    if(string.IsNullOrWhiteSpace(near))throw new InvalidDataException("Missing anchor "+room+"/"+id);
                    list.Add(new Item{id=id,asset=asset,room=room,near=near,faces=n,length=length,floor=(string)rec["support"]=="floor"});
                }
            }
        }
        if(!Expected.SetEquals(seen))throw new InvalidDataException("Incomplete sector prop manifests");
        return list;
    }

    sealed class Stage
    {
        public Transform fit, props, supports, oldProps, oldSupports;
        public bool createdFit;
        Transform readingChair;
        Vector3 originalChairPosition;
        Quaternion originalChairRotation;
        public void SetChair(Transform chair,Vector3 position,Quaternion rotation)
        {
            readingChair=chair;originalChairPosition=chair.position;originalChairRotation=chair.rotation;
            chair.SetPositionAndRotation(position,rotation);
        }
        public Transform Supports()
        {
            if(!supports)supports=ColonyArt.Group(fit,"Pending prop supports");
            return supports;
        }
        bool oldPropsActive,oldSupportsActive;
        public Stage(Transform shell)
        {
            fit=shell.Find("Sector fit"); createdFit=!fit; if(!fit)fit=ColonyArt.Group(shell,"Sector fit");
            oldProps=fit.Find("Props"); oldSupports=fit.Find("Prop supports");
            if(oldProps){oldPropsActive=oldProps.gameObject.activeSelf;oldProps.gameObject.SetActive(false);}
            if(oldSupports){oldSupportsActive=oldSupports.gameObject.activeSelf;oldSupports.gameObject.SetActive(false);}
            props=ColonyArt.Group(fit,"Pending sector props");
        }
        public void End(bool success)
        {
            if(success)
            {
                if(oldProps)Object.DestroyImmediate(oldProps.gameObject);
                if(oldSupports)Object.DestroyImmediate(oldSupports.gameObject);
                if(props.childCount>0)props.name="Props";else Object.DestroyImmediate(props.gameObject);
                if(supports)supports.name="Prop supports";
            }
            else
            {
                if(readingChair)readingChair.SetPositionAndRotation(originalChairPosition,originalChairRotation);
                if(props)Object.DestroyImmediate(props.gameObject);
                if(supports)Object.DestroyImmediate(supports.gameObject);
                if(oldProps)oldProps.gameObject.SetActive(oldPropsActive);
                if(oldSupports)oldSupports.gameObject.SetActive(oldSupportsActive);
                if(createdFit && fit.childCount==0)Object.DestroyImmediate(fit.gameObject);
            }
        }
    }

    public static void Apply(Transform region,int sector,ColonyPlan plan)
    {
        if(!region||plan==null||sector<0||sector>=Sectors.Length)throw new ArgumentException("Missing sector context");
        var recipes=ReadApproved(sector);
        var stages=new List<Stage>();bool success=false;
        try
        {
            var byRoom=recipes.ToLookup(x=>x.room);
            foreach(var room in plan.rooms.Where(x=>x.sector==sector))
            {
                var shell=region.Find("Rooms/"+room.id+" "+room.name);
                if(!shell)throw new InvalidDataException("Missing colony room "+room.id);
                var group=byRoom[room.id];
                if(!group.Any()&&!shell.Find("Sector fit/Props")&&!shell.Find("Sector fit/Prop supports"))continue;
                var stage=new Stage(shell);stages.Add(stage);
                foreach(var item in group)
                {
                    var prop=ColonyArt.Model(stage.props,item.asset,Vector3.zero,0,new Vector3(item.length,0,item.length),item.id).transform;
                    var filters=prop.GetComponentsInChildren<MeshFilter>();
                    long faces=filters.Where(f=>f.sharedMesh).Sum(f=>Enumerable.Range(0,f.sharedMesh.subMeshCount)
                        .Sum(n=>(long)f.sharedMesh.GetIndexCount(n)/3));
                    if(faces!=item.faces)throw new InvalidDataException(item.id+" FBX has "+faces+" triangles; approved "+item.faces);
                    var render=prop.GetComponentsInChildren<MeshRenderer>();var mat=MaterialFor(item.id);
                    foreach(var mr in render){mr.sharedMaterials=Enumerable.Repeat(mat,mr.sharedMaterials.Length).ToArray();PrefabUtility.RecordPrefabInstancePropertyModifications(mr);}
                    var size=BoundsIn(prop,render).size;
                    if(Mathf.Abs(Mathf.Max(size.x,size.z)-item.length)>.012f)throw new InvalidDataException(item.id+" local horizontal size "+size);
                    if(item.id=="WorkerLunchPail")InstallPlank(shell,stage);
                    using(var world=new Surfaces(shell,prop))
                    {
                        if(!Place(item,prop,size,shell,room,stage,world))
                            throw new InvalidDataException("No level supported pose with a clear working side for "+room.id+"/"+item.id+" near "+item.near+". "+world.Diagnostics());
                        if(item.id=="LedgerCradle" && room.id=="R06")AlignKeyboardStation(shell,prop,stage);
                    }
                }
            }
            success=true;
        }
        finally {foreach(var stage in stages)stage.End(success);}
    }

    static Material MaterialFor(string id)
    {
        var stem=AssetFolder+id;
        Texture2D Map(string suffix,bool normal,bool srgb,bool required)
        {
            var path=stem+"_"+suffix+".png";var imp=AssetImporter.GetAtPath(path) as TextureImporter;
            if(!imp){if(required)throw new InvalidDataException("Missing map "+path);return null;}
            var type=normal?TextureImporterType.NormalMap:TextureImporterType.Default;
            if(imp.textureType!=type||(!normal&&imp.sRGBTexture!=srgb))
            {imp.textureType=type;if(!normal)imp.sRGBTexture=srgb;imp.SaveAndReimport();}
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }
        var baseMap=Map("Albedo",false,true,true);var normalMap=Map("Normal",true,false,true);
        var metal=Map("MetallicGloss",false,false,false);
        var path=stem+".mat";var mat=AssetDatabase.LoadAssetAtPath<Material>(path);
        var shader=Shader.Find("Universal Render Pipeline/Lit");
        if(!shader)throw new InvalidDataException("Missing Universal Render Pipeline/Lit shader");
        if(!mat){mat=new Material(shader);AssetDatabase.CreateAsset(mat,path);}else if(mat.shader!=shader)mat.shader=shader;
        mat.SetColor("_BaseColor",Color.white);mat.SetTexture("_BaseMap",baseMap);mat.SetTexture("_BumpMap",normalMap);
        mat.EnableKeyword("_NORMALMAP");mat.SetTexture("_MetallicGlossMap",metal);
        if(metal)mat.EnableKeyword("_METALLICSPECGLOSSMAP");else mat.DisableKeyword("_METALLICSPECGLOSSMAP");
        mat.SetFloat("_Smoothness",metal?1f:.32f);EditorUtility.SetDirty(mat);return mat;
    }

    static Bounds BoundsIn(Transform frame,IEnumerable<MeshRenderer> renderers)
    {
        bool first=true;var result=new Bounds();var inv=frame.worldToLocalMatrix;
        foreach(var r in renderers)
        {
            var b=r.localBounds;var matrix=inv*r.localToWorldMatrix;
            for(int i=0;i<8;i++)
            {
                var p=matrix.MultiplyPoint3x4(b.center+Vector3.Scale(b.extents,new Vector3((i&1)==0?-1:1,(i&2)==0?-1:1,(i&4)==0?-1:1)));
                if(first){result=new Bounds(p,Vector3.zero);first=false;}else result.Encapsulate(p);
            }
        }
        return result;
    }

    // The original factory crate is open. This loose lid board spans the two side planks at their measured top.
    static void InstallPlank(Transform shell,Stage stage)
    {
        var crate=shell.GetComponentsInChildren<Transform>().Single(x=>x.name=="F03 Empty crate");
        var edges=crate.GetComponentsInChildren<MeshRenderer>().Where(r=>r.name=="Box side plank")
            .OrderByDescending(r=>BoundsIn(crate,new[]{r}).max.y).Take(2).ToArray();
        if(edges.Length!=2)throw new InvalidDataException("Missing crate sides");
        var pair=edges.Select(r=>BoundsIn(crate,new[]{r})).OrderBy(b=>b.center.x).ToArray();
        if(pair[1].center.x-pair[0].center.x<.6f||Mathf.Abs(pair[0].max.y-pair[1].max.y)>.015f)
            throw new InvalidDataException("Crate sides cannot support a loose board");
        var a=pair[0];var b=pair[1];float width=b.max.x-a.min.x;
        var board=ColonyArt.Box(stage.Supports(),"Rest board on crate",Vector3.zero,new Vector3(width,.045f,.40f),edges[0].sharedMaterial);
        board.transform.SetPositionAndRotation(crate.TransformPoint(new Vector3((a.min.x+b.max.x)*.5f,a.max.y+.0225f,
            Mathf.Min(a.max.z,b.max.z)-.23f)),crate.rotation);
    }

    sealed class Surfaces : IDisposable
    {
        public readonly MeshRenderer[] objects;
        public int surfacesTried, posesTried, supported;
        readonly Dictionary<string,int> blockers=new Dictionary<string,int>();
        readonly Dictionary<MeshRenderer,MeshCollider> colliders=new Dictionary<MeshRenderer,MeshCollider>();
        public bool Block(string reason){blockers.TryGetValue(reason,out int n);blockers[reason]=n+1;return false;}
        public string Diagnostics()=>"Surfaces "+surfacesTried+", poses "+posesTried+", supported "+supported+", exclusions "+
            string.Join(", ",blockers.OrderByDescending(x=>x.Value).Take(5).Select(x=>x.Key+"="+x.Value));
        public Surfaces(Transform shell,Transform prop)
        {
            objects=shell.GetComponentsInChildren<MeshRenderer>().Where(r=>r.enabled&&!r.transform.IsChildOf(prop)
                &&!Contains(r.name,"LOD1")&&!Contains(r.name,"LOD2")&&!Contains(r.name,"LOD3")
                &&r.TryGetComponent<MeshFilter>(out var filter)&&filter.sharedMesh).ToArray();
        }
        public MeshCollider Collider(MeshRenderer r)
        {
            if(colliders.TryGetValue(r,out var col))return col;
            var go=new GameObject("Transient sector prop mesh query");go.hideFlags=HideFlags.HideAndDontSave;
            go.transform.SetParent(r.transform,false);col=go.AddComponent<MeshCollider>();colliders[r]=col;
            col.sharedMesh=r.GetComponent<MeshFilter>().sharedMesh;Physics.SyncTransforms();return col;
        }
        public void Dispose(){foreach(var col in colliders.Values)if(col)Object.DestroyImmediate(col.gameObject);}
    }

    static bool Contains(string s,string token)=>s.IndexOf(token,StringComparison.OrdinalIgnoreCase)>=0;
    static bool Named(Transform t,string token)
        =>string.Equals(t.name,token,StringComparison.OrdinalIgnoreCase)
            ||t.name.EndsWith(" "+token,StringComparison.OrdinalIgnoreCase)
            ||t.name.EndsWith("_"+token,StringComparison.OrdinalIgnoreCase);

    static Transform[] Anchors(Transform shell,string token)
    {
        var matches=shell.GetComponentsInChildren<Transform>().Where(t=>Named(t,token)).ToArray();
        return matches.Where(t=>!matches.Any(x=>x!=t && t.IsChildOf(x))).ToArray();
    }

    static bool Place(Item item,Transform prop,Vector3 size,Transform shell,ColonyRoom room,Stage stage,Surfaces world)
    {
        // Some saved FBX instances keep their authored fixture label as an override on the imported root.
        string fixture=item.room switch {
            "C02" when item.id=="ShiftCardPunch"=>"Entry log desk",
            "C06" when item.id=="OperatorHeadsetStand"=>"Operator desk row",
            "P04" when item.id=="FastenerSortPan"=>"Workbench",
            "P06" when item.id=="FastenerSortPan"=>"Electronics bench",
            "R05" when item.id=="SlideViewer"=>"Instrument bench",
            "R09" when item.id=="SlideViewer"=>"Conference table", _=>null
        };
        var anchors=Anchors(shell,item.near);
        if(fixture!=null)anchors=anchors.Concat(Anchors(shell,fixture)).Distinct().ToArray();
        if(item.room=="P04"&&item.id=="FastenerSortPan")
            anchors=Anchors(shell,"BO_MotorServiceBench").Concat(anchors).Distinct().ToArray();
        if(item.room=="R06"&&item.id=="LedgerCradle")
            anchors=anchors.Concat(Anchors(shell,"Front reading desk")).Concat(Anchors(shell,"Rear reading desk"))
                .Concat(Anchors(shell,"BL_ResearchDesk")).Concat(Anchors(shell,"LB_RecordWorkstation")).Distinct().ToArray();
        if(anchors.Length==0)throw new InvalidDataException("Missing authored anchor "+room.id+"/"+item.near);
        var doors=shell.GetComponentsInChildren<ColonySecurityDoor>().Select(d=>d.Sensor).Where(c=>c).ToList();
        var arch=stage.fit.Find("Architecture");
        if(arch)doors.AddRange(arch.GetComponentsInChildren<BoxCollider>(true).Where(c=>c.name=="Clear opening"||c.name=="Clear approach"));
        var vault=shell.Find("Vault and slab");var floor=vault?vault.GetComponent<MeshCollider>():null;
        if(room.id=="C04"&&item.id=="OperatorHeadsetStand")
            return RadioShelf(item,prop,size,shell,room,stage,world,doors);
        // The scanner case and the credential machine both have internal horizontal surfaces.
        // Dedicated counter extensions keep the viewer and card lever visible from standing height.
        if(item.id=="SlideViewer"&&room.id=="R05"||item.id=="ShiftCardPunch"&&room.id=="C02")
        {
            var desks=item.id=="ShiftCardPunch"?new[]{shell.Find("Furnishings/01 Entry log desk/Entry log desk")}:
                Anchors(shell,"LC_SignalAnalysisBench");
            foreach(var desk in desks.Where(t=>t))
                if(SideStation(item,prop,size,shell,room,stage,world,desk,floor,doors))return true;
            return false;
        }
        if(room.id=="H01" && item.id=="IntakeDialScale")
        {
            var recess=stage.fit.Find("Architecture/Intake measurement recess");
            if(!recess||!floor)throw new InvalidDataException("Missing H01 intake recess or floor");
            var front=Flat(recess.forward).normalized;
            var yaw=Quaternion.LookRotation(front)*Quaternion.Inverse(Quaternion.LookRotation(Face(item.id)));
            foreach(float x in new[]{-1.15f,1.15f,-1.03f,1.03f})
            foreach(float z in new[]{.52f,.78f,.39f})
            {
                var seed=recess.TransformPoint(new Vector3(x,0,z));world.posesTried++;
                if(!Supported(seed,yaw,size,shell.position.y-.10f,shell.position.y+.14f,RayOn(floor),out var feet))continue;
                var standing=feet+front*.46f;
                if(Physics.CheckCapsule(standing+Vector3.up*.36f,standing+Vector3.up*1.47f,.27f,~0,QueryTriggerInteraction.Ignore))continue;
                if(Usable(item,prop,size,feet,yaw,front,shell,room,world,null,doors))return true;
            }
            return false;
        }
        if(room.id=="H02" && item.id=="PortionLadleStand")
        {
            var hatch=stage.fit.Find("Architecture/Portion issue and return hatch");
            var ledge=hatch?hatch.Find("Service window/Issue ledge"):null;
            if(!ledge)throw new InvalidDataException("Build the H02 issue hatch before placing its measures.");
            var support=ledge.GetComponent<MeshRenderer>();var col=world.Collider(support);
            var bounds=BoundsIn(hatch,new[]{support});var front=Flat(hatch.forward).normalized;
            var yaw=Quaternion.LookRotation(front)*Quaternion.Inverse(Quaternion.LookRotation(Face(item.id)));
            // The outside is +Z. Set the rack on the staff half of the ledge, between mullions and away from passing trays.
            foreach(float fraction in new[]{-.36f,.36f,-.12f,.12f})
            foreach(float inset in new[]{.11f,.08f})
            {
                var seed=hatch.TransformPoint(bounds.center+new Vector3(fraction*bounds.size.x,0,-inset));
                world.posesTried++;
                if(Supported(seed,yaw,size,shell.position.y+.4f,shell.position.y+1.35f,RayOn(col),out var feet)
                    &&Usable(item,prop,size,feet,yaw,front,shell,room,world,support,doors))return true;
            }
            return false;
        }
        foreach(var anchor in anchors)
        {
            if(item.floor)
            {
                if(PlaceFloor(item,prop,size,shell,room,world,anchor,floor,doors))return true;
                continue;
            }
            IEnumerable<MeshRenderer> supports=world.objects.Where(r=>r.transform.IsChildOf(anchor));
            if(item.id=="WorkerLunchPail")supports=stage.supports.GetComponentsInChildren<MeshRenderer>();
            if(item.room=="W08"&&item.id=="CoffeeUrn")
            {
                // The tall snack locker has no counter of its own. Only a serving/low table on its side of the lounge qualifies.
                var nearTables=Anchors(shell,"SF_BriefingTable").Concat(Anchors(shell,"Low table"))
                    .Where(t=>Flat(t.position-anchor.position).magnitude<6.4f).ToArray();
                supports=supports.Concat(world.objects.Where(r=>nearTables.Any(t=>r.transform.IsChildOf(t))));
            }
            var suitable=supports.Distinct().Where(r=>DeskMesh(r,shell));
            var ordered=item.room=="W08"?suitable.OrderBy(r=>Flat(r.bounds.center-anchor.position).sqrMagnitude):
                suitable.OrderByDescending(r=>r.bounds.size.x*r.bounds.size.z);
            foreach(var r in ordered)
            {
                world.surfacesTried++;
                var box=BoundsIn(anchor,new[]{r});var col=world.Collider(r);
                var origin=anchor.TransformPoint(box.center);var chair=ChairPosition(world,origin);
                foreach(float x in Samples)foreach(float z in Samples)
                {
                    var seed=anchor.TransformPoint(box.center+new Vector3(x*box.size.x,0,z*box.size.z));
                    Vector3 front=chair.HasValue?Flat(chair.Value-seed):Flat(seed-origin);
                    if(front.sqrMagnitude<.01f)front=Flat(shell.position-seed);
                    if(front.sqrMagnitude<.01f)front=Flat(anchor.forward);
                    front.Normalize();
                    if(room.id=="R06"&&item.id=="LedgerCradle"&&Named(anchor,"LB_RecordWorkstation"))
                        front=-front; // Keyboard end faces away from the neighbouring backward-facing chair.
                    var yaw=Quaternion.LookRotation(front)*Quaternion.Inverse(Quaternion.LookRotation(Face(item.id)));
                    world.posesTried++;
                    float minimum=.30f,maximum=1.39f;
                    if(item.id=="FastenerSortPan"){minimum=.64f;maximum=.99f;}
                    if(item.id=="CoffeeUrn"){minimum=.60f;maximum=1.07f;}
                    if(item.id=="OperatorHeadsetStand"){minimum=.67f;maximum=1.00f;}
                    if(item.id=="SlideViewer"&&item.room=="R05"){minimum=.65f;maximum=1.00f;}
                    if(item.id=="LedgerCradle"&&item.room=="R06"){minimum=.63f;maximum=1.08f;}
                    if(!Supported(seed,yaw,size,shell.position.y+minimum,shell.position.y+maximum,RayOn(col),out var p))continue;
                    if(Usable(item,prop,size,p,yaw,front,shell,room,world,r,doors))return true;
                }
            }
        }
        if(item.id=="CoffeeUrn" && (room.id=="W01"||room.id=="W08"))
            return SideStation(item,prop,size,shell,room,stage,world,anchors[0],floor,doors);
        if(item.id=="OperatorHeadsetStand")
        {
            var desk=shell.Find(room.id=="C04"?"Furnishings/02 Communications console/Communications console":"Furnishings/02 Operator desk row/Operator desk row");
            return desk && SideStation(item,prop,size,shell,room,stage,world,desk,floor,doors);
        }
        if(item.id=="FastenerSortPan")
        {
            var bench=room.id=="P04"?shell.Find("Interior rooms/Motor teardown bench 1/BO_MotorServiceBench"):
                shell.Find("Interior rooms/Battery test bench 1/LB_ElectronicsBench");
            return bench && SideStation(item,prop,size,shell,room,stage,world,bench,floor,doors);
        }
        if(item.id=="LedgerCradle")
        {
            var desk=room.id=="R06"?shell.Find("Furnishings/01 Front reading desk/Front reading desk"):
                Anchors(shell,"Comparison desk").FirstOrDefault();
            return desk && SideStation(item,prop,size,shell,room,stage,world,desk,floor,doors);
        }
        return false;
    }

    static bool RadioShelf(Item item,Transform prop,Vector3 size,Transform shell,ColonyRoom room,Stage stage,
        Surfaces world,List<BoxCollider> doors)
    {
        var booth=stage.fit.Find("Architecture/Radio desk acoustic return");
        var chair=shell.Find("Furnishings/02 Communications console/SC_TaskChair");
        if(!booth || !chair)return false;
        var panel=booth.Find("Back wall");
        var backing=world.objects.Where(r=>r.transform.IsChildOf(panel)&&Contains(r.name,"Infill")).ToArray();
        float seatX=booth.InverseTransformPoint(chair.position).x;
        foreach(float x in new[]{seatX,seatX-.25f,seatX+.25f,-.75f,-.42f,.42f,.75f})
        foreach(float h in new[]{.88f,.97f,1.07f,1.16f,.79f})
        {
            if(Mathf.Abs(x)>1.29f)continue;
            // Seat-side face of the real acoustic panel, sampled at both brackets.
            float back=float.NegativeInfinity;bool attached=true;
            foreach(float side in new[]{-.18f,.18f})
            {
                var ray=new Ray(booth.TransformPoint(new Vector3(x+side,h-.13f,.58f)),-booth.forward);
                bool found=false;foreach(var r in backing)
                    if(world.Collider(r).Raycast(ray,out var hit,.69f)){back=Mathf.Max(back,booth.InverseTransformPoint(hit.point).z);found=true;break;}
                if(!found){attached=false;break;}
            }
            if(!attached)continue;
            var mount=booth.TransformPoint(new Vector3(x,h,back+.25f));
            var front=Flat(chair.position-mount).normalized;if(front.sqrMagnitude<.01f)front=booth.forward;
            var yaw=Quaternion.LookRotation(front)*Quaternion.Inverse(Quaternion.LookRotation(Face(item.id)));
            world.posesTried++;
            if(!Usable(item,prop,size,mount,yaw,front,shell,room,world,null,doors))continue;
            var shelf=ColonyArt.Group(stage.Supports(),"Radio headset wall shelf");
            shelf.SetPositionAndRotation(booth.TransformPoint(new Vector3(x,h,back)),booth.rotation);
            var steel=ColonyArt.Surface("steel");
            foreach(float side in new[]{-.18f,.18f})
            {
                ColonyArt.Box(shelf,"Bracket wall plate",new Vector3(side,-.13f,.014f),new Vector3(.052f,.23f,.028f),steel,false);
                ColonyArt.Box(shelf,"Bracket arm",new Vector3(side,-.058f,.18f),new Vector3(.042f,.034f,.36f),steel,false);
            }
            var top=ColonyArt.Box(shelf,"Headset shelf worktop",new Vector3(0,-.021f,.22f),new Vector3(.54f,.042f,.44f),ColonyArt.Surface("rubber"));
            Physics.SyncTransforms();
            if(!Supported(mount,yaw,size,mount.y-.06f,mount.y+.07f,RayOn(top.GetComponent<BoxCollider>()),out var feet))
            {Object.DestroyImmediate(shelf.gameObject);continue;}
            prop.SetPositionAndRotation(feet,yaw);return true;
        }
        return false;
    }

    // A side cupboard keeps the urn off the buffet glass; a drawer pedestal keeps the headset clear of desk controls.
    static bool SideStation(Item item,Transform prop,Vector3 size,Transform shell,ColonyRoom room,Stage stage,
        Surfaces world,Transform anchor,MeshCollider floor,List<BoxCollider> doors)
    {
        if(!floor)return false;
        var skin=world.objects.Where(r=>r.transform.IsChildOf(anchor)).ToArray();
        if(skin.Length==0)return false;
        var b=BoundsIn(anchor,skin);
        bool radio=item.id=="OperatorHeadsetStand",parts=item.id=="FastenerSortPan",reading=item.id=="LedgerCradle";
        bool viewer=item.id=="SlideViewer",log=item.id=="ShiftCardPunch";
        string label=radio?"Operator drawer pedestal":parts?"Service parts cabinet":reading?"Reading desk extension":
            viewer?"Image inspection desk extension":log?"Staff card return":"Drinks cupboard beside "+item.near;
        var cabinet=ColonyArt.Group(stage.Supports(),label);
        var station=radio?new Vector3(.63f,.76f,.56f):parts?new Vector3(.74f,.84f,.57f):reading?new Vector3(.82f,.76f,.65f):new Vector3(.82f,.88f,.62f);
        var front=Flat(anchor.forward).normalized;
        var chair=radio||reading||viewer?ChairPosition(world,anchor.position):null;
        if(Vector3.Dot(front,Flat((chair??shell.position)-anchor.position))<0)front=-front;
        var yaw=Quaternion.LookRotation(front);
        foreach(float side in new[]{-1f,1f})foreach(float gap in new[]{.08f,.25f,.48f})
        foreach(float z in new[]{0f,-.32f,.32f,-.58f,.58f})
        {
            var edge=anchor.TransformPoint(b.center+new Vector3(side*b.extents.x,0,0));
            var seed=edge+Flat(anchor.right).normalized*(side*(station.x*.5f+gap))+Flat(anchor.forward).normalized*z;
            if(!Supported(seed,yaw,station,shell.position.y-.09f,shell.position.y+.09f,RayOn(floor),out var basePoint))continue;
            if(!Usable(new Item{floor=true},cabinet,station,basePoint,yaw,front,shell,room,world,null,doors))continue;
            var rotation=Quaternion.LookRotation(front)*Quaternion.Inverse(Quaternion.LookRotation(Face(item.id)));
            var point=cabinet.TransformPoint(new Vector3(item.id=="CoffeeUrn"?-.1f:0,station.y,0));
            if(!Usable(item,prop,size,point,rotation,front,shell,room,world,null,doors))continue;
            if((viewer||log)&&!WorkingView(point,size,front,shell,world,floor))continue;
            var enamel=ColonyArt.Surface("paint");var steel=ColonyArt.Surface("steel");
            if(reading||viewer)
            {
                var wood=reading?ColonyArt.Surface("wood"):steel;
                float legHeight=station.y-.05f;
                foreach(int x in new[]{-1,1})foreach(int zz in new[]{-1,1})
                    ColonyArt.Box(cabinet,"Worktable leg",new Vector3(x*.34f,legHeight*.5f,zz*.26f),new Vector3(.056f,legHeight,.056f),wood);
                ColonyArt.Box(cabinet,"Back stretcher",new Vector3(0,station.y-.2f,-.26f),new Vector3(.69f,.085f,.05f),wood);
            }
            else
            {
                ColonyArt.Box(cabinet,"Recessed plinth",new Vector3(0,.045f,0),new Vector3(station.x-.13f,.09f,station.z-.13f),ColonyArt.Surface("dark"));
            float body=station.y-.14f;
            ColonyArt.Box(cabinet,radio?"Steel radio pedestal":parts?"Workbench drawer case":log?"Card file cabinet":"Cup cupboard",new Vector3(0,.09f+body*.5f,0),
                new Vector3(station.x-.05f,body,station.z-.06f),enamel);
            if(radio||parts||log)
            {
                foreach(float h in new[]{.28f,.55f})
                {
                    ColonyArt.Box(cabinet,parts?"Tool drawer":"Equipment drawer",new Vector3(0,h,station.z*.5f-.023f),
                        new Vector3(station.x-.09f,.24f,.018f),enamel,false);
                    ColonyArt.Box(cabinet,"Drawer handle",new Vector3(0,h+.06f,station.z*.5f-.003f),new Vector3(.17f,.021f,.029f),steel,false);
                }
            }
            else for(int i=-1;i<=1;i+=2)
            {
                ColonyArt.Box(cabinet,"Enamel cupboard door",new Vector3(i*.188f,.46f,.283f),new Vector3(.368f,.68f,.018f),enamel,false);
                ColonyArt.Box(cabinet,"Door pull",new Vector3(i*.061f,.68f,.3f),new Vector3(.05f,.023f,.027f),steel,false);
            }
            }
            var top=ColonyArt.Box(cabinet,radio?"Operator worktop":parts?"Parts sorting worktop":reading?"Ledger worktop":
                viewer?"Film inspection worktop":log?"Time card worktop":"Opaque drinks worktop",
                new Vector3(0,station.y-.025f,0),new Vector3(station.x,.05f,station.z),radio?ColonyArt.Surface("rubber"):reading?ColonyArt.Surface("wood"):steel);
            var deck=top.GetComponent<BoxCollider>();
            Physics.SyncTransforms();
            if(!Supported(point,rotation,size,basePoint.y+station.y-.09f,basePoint.y+station.y+.07f,RayOn(deck),out var feet))return false;
            return Usable(item,prop,size,feet,rotation,front,shell,room,world,top.GetComponent<MeshRenderer>(),doors);
        }
        Object.DestroyImmediate(cabinet.gameObject);return false;
    }

    static bool WorkingView(Vector3 bottom,Vector3 size,Vector3 front,Transform shell,Surfaces world,MeshCollider floor)
    {
        Vector3 aim=bottom+Vector3.up*size.y*.61f;
        foreach(float distance in new[]{.95f,1.45f,2.10f,2.9f,3.7f})
        foreach(float a in new[]{0f,22f,-22f,46f,-46f,67f,-67f})
        {
            var off=Quaternion.AngleAxis(a,Vector3.up)*front*distance;
            var seed=new Vector3(aim.x+off.x,shell.position.y+.30f,aim.z+off.z);
            if(!floor.Raycast(new Ray(seed,Vector3.down),out var tile,.65f)||tile.normal.y<.9f)continue;
            if(Physics.CheckCapsule(tile.point+Vector3.up*.36f,tile.point+Vector3.up*1.49f,.29f,~0,QueryTriggerInteraction.Ignore))continue;
            var eye=tile.point+Vector3.up*1.6f;var ray=new Ray(eye,(aim-eye).normalized);
            float range=Vector3.Distance(eye,aim)-.035f;bool blocked=false;
            foreach(var r in world.objects)
            {
                if(r.name=="Vault and slab"||!r.bounds.IntersectRay(ray,out float near)||near>range)continue;
                if(!world.Collider(r).Raycast(ray,out _,range))continue;
                blocked=true;break;
            }
            if(!blocked)return true;
        }
        return false;
    }

    static readonly float[] Samples={.22f,-.22f,.0f,.35f,-.35f,.11f,-.11f,.42f,-.42f};
    static bool DeskMesh(MeshRenderer r,Transform shell)
    {
        var b=r.bounds;float h=b.min.y-shell.position.y;
        return b.size.x>.10f && b.size.z>.10f && h<1.39f && b.max.y-shell.position.y>.31f
            &&!Contains(r.name,"chair")&&!Contains(r.name,"traystack")&&!Contains(r.name,"monitor");
    }
    static Vector3? ChairPosition(Surfaces world,Vector3 center)
    {
        float best=2.4f*2.4f;Vector3? result=null;
        foreach(var r in world.objects)
        {
            var node=r.transform;bool chair=false;
            for(int i=0;i<5 && node;i++,node=node.parent)if(Contains(node.name,"chair")||Contains(node.name,"stool")){chair=true;break;}
            if(!chair)continue;
            var v=Flat(r.bounds.center-center);float distance=v.sqrMagnitude;
            if(distance<.25f||distance>=best)continue;best=distance;result=r.bounds.center;
        }
        return result;
    }
    static Vector3 Flat(Vector3 p)=>new Vector3(p.x,0,p.z);
    static Vector3 Face(string id)
    {
        // Local axes of the exported game models; the research viewer screen is on its narrow end.
        if(id=="SlideViewer")return Vector3.left;
        if(id=="LedgerCradle"||id=="ShiftCardPunch")return Vector3.forward;
        return Vector3.back;
    }

    static void AlignKeyboardStation(Transform shell,Transform cradle,Stage stage)
    {
        var desk=shell.Find("Furnishings/01 Front reading desk");
        if(!desk || Flat(cradle.position-desk.position).sqrMagnitude>1.45f*1.45f)return;
        // The keyboard is on +Z of this authored workstation. A half-turn preserves all five existing feet samples.
        if(Vector3.Dot(cradle.forward,desk.forward)<0)cradle.rotation=Quaternion.AngleAxis(180f,Vector3.up)*cradle.rotation;
        var chair=desk.Find("SC_TaskChair");
        if(!chair)throw new InvalidDataException("R06 front reading station has no operator chair");
        var inDesk=desk.InverseTransformPoint(chair.position);
        var floor=shell.Find("Vault and slab").GetComponent<MeshCollider>();
        foreach(float dist in new[]{1.08f,1.22f,1.36f})foreach(float dx in new[]{.25f,0f,-.25f})
        {
            var point=desk.TransformPoint(new Vector3(dx,inDesk.y,dist));
            if(!floor.Raycast(new Ray(point+Vector3.up*.3f,Vector3.down),out var ground,.55f)||ground.normal.y<.94f)continue;
            var hits=Physics.OverlapCapsule(ground.point+Vector3.up*.35f,ground.point+Vector3.up*1.0f,.25f,~0,QueryTriggerInteraction.Ignore);
            if(hits.Any(c=>!c.transform.IsChildOf(chair)&&c!=floor))continue;
            var facing=Flat(desk.position-ground.point).normalized;
            var rotation=Quaternion.LookRotation(facing)*Quaternion.Inverse(Quaternion.LookRotation(ChairFront(chair)));
            stage.SetChair(chair,ground.point,rotation);return;
        }
        throw new InvalidDataException("R06 keyboard side needs a clear operator-chair footprint");
    }

    static Vector3 ChairFront(Transform chair)
    {
        var renderers=chair.GetComponentsInChildren<MeshRenderer>().Where(r=>r.enabled&&!Contains(r.name,"LOD1")&&!Contains(r.name,"LOD2")).ToArray();
        var bounds=BoundsIn(chair,renderers);var high=new Bounds();bool first=true;
        foreach(var r in renderers)
        {
            if(!r.TryGetComponent<MeshFilter>(out var mf)||!mf.sharedMesh)continue;
            using(var data=MeshUtility.AcquireReadOnlyMeshData(mf.sharedMesh))
            using(var verts=new NativeArray<Vector3>(data[0].vertexCount,Allocator.Temp))
            {
                data[0].GetVertices(verts);var mat=chair.worldToLocalMatrix*r.localToWorldMatrix;
                foreach(var v in verts)
                {
                    var q=mat.MultiplyPoint3x4(v);if(q.y<bounds.min.y+bounds.size.y*.77f)continue;
                    if(first){high=new Bounds(q,Vector3.zero);first=false;}else high.Encapsulate(q);
                }
            }
        }
        var toward=Flat(bounds.center-high.center);
        if(first||toward.sqrMagnitude<.0004f)throw new InvalidDataException("Cannot locate the backrest of the R06 operator chair");
        return toward.normalized;
    }
    delegate bool SurfaceRay(Ray ray,float max,out RaycastHit hit);
    static SurfaceRay RayOn(Collider col)=>(Ray ray,float range,out RaycastHit hit)=>col.Raycast(ray,out hit,range);

    static bool Supported(Vector3 seed,Quaternion yaw,Vector3 size,float bottom,float top,SurfaceRay test,out Vector3 p)
    {
        p=seed;float hi=float.NegativeInfinity,lo=float.PositiveInfinity;
        Vector3 ex=yaw*Vector3.right*(size.x*.40f),ez=yaw*Vector3.forward*(size.z*.39f);
        foreach(var off in new[]{Vector3.zero,ex+ez,ex-ez,-ex+ez,-ex-ez})
        {
            var ray=new Ray(new Vector3(seed.x+off.x,top+.008f,seed.z+off.z),Vector3.down);
            if(!test(ray,top-bottom+.016f,out var hit)||hit.normal.y<.94f)return false;
            hi=Mathf.Max(hi,hit.point.y);lo=Mathf.Min(lo,hit.point.y);
        }
        if(hi-lo>.018f)return false;p.y=hi+.0015f;return true;
    }

    static bool PlaceFloor(Item item,Transform prop,Vector3 size,Transform shell,ColonyRoom room,Surfaces world,
        Transform anchor,MeshCollider floor,List<BoxCollider> doors)
    {
        bool exterior=room.id=="F";
        var ground=exterior?shell.GetComponentsInChildren<Collider>().Where(c=>!c.isTrigger &&
            (c is TerrainCollider||c.name=="Gravel yard"||c.name=="Level loading apron"||c.name=="F_ErodedFactorySite")).ToArray()
            :new Collider[]{floor};
        bool GroundRay(Ray ray,float max,out RaycastHit hit)
        {
            hit=default;float best=max;bool found=false;
            foreach(var c in ground)if(c && c.Raycast(ray,out var point,best)){hit=point;best=point.distance;found=true;}
            return found;
        }
        var models=world.objects.Where(r=>r.transform.IsChildOf(anchor)).ToArray();
        if(models.Length==0)return false;
        var box=BoundsIn(anchor,models);
        var points=new List<Vector3>();
        if(exterior)
        {
            foreach(float dz in new[]{.5f,-.7f,1.5f,-1.6f})
                foreach(float extra in new[]{.22f,.65f})
                    points.Add(anchor.TransformPoint(new Vector3(box.max.x+size.x*.52f+extra,0,box.center.z+dz)));
        }
        else
        {
            foreach(float margin in new[]{.16f,.45f,.72f})
            foreach(float t in new[]{0f,.29f,-.29f,.44f,-.44f})
            {
                float ex=box.extents.x+size.magnitude*.44f+margin,ez=box.extents.z+size.magnitude*.44f+margin;
                foreach(var delta in new[]{new Vector3(t*box.size.x,0,-ez),new Vector3(t*box.size.x,0,ez),
                    new Vector3(ex,0,t*box.size.z),new Vector3(-ex,0,t*box.size.z)})
                    points.Add(anchor.TransformPoint(box.center+delta));
            }
        }
        foreach(var seed in points)
        {
            world.posesTried++;
            var front=Flat(seed-anchor.TransformPoint(box.center)).normalized;if(front.sqrMagnitude<.01f)front=Vector3.forward;
            var yaw=exterior?Quaternion.LookRotation(Flat(anchor.forward)):Quaternion.LookRotation(front)*Quaternion.Inverse(Quaternion.LookRotation(Face(item.id)));
            float y=exterior?anchor.position.y:shell.position.y;
            if(!Supported(seed,yaw,size,y-.32f,y+.32f,GroundRay,out var p))continue;
            if(Usable(item,prop,size,p,yaw,front,shell,room,world,null,doors))return true;
        }
        return false;
    }

    static bool Usable(Item item,Transform prop,Vector3 size,Vector3 p,Quaternion yaw,Vector3 front,
        Transform shell,ColonyRoom room,Surfaces world,MeshRenderer support,List<BoxCollider> doors)
    {
        world.supported++;
        float half=.5f*Mathf.Sqrt(size.x*size.x+size.z*size.z);
        if(item.id=="OperatorHeadsetStand"&&room.id=="C04")
        {
            var booth=shell.Find("Sector fit/Architecture/Radio desk acoustic return");
            var chair=shell.Find("Furnishings/02 Communications console/SC_TaskChair");
            if(!booth||!chair||booth.InverseTransformPoint(p).z<.17f+half*.45f ||
                Flat(chair.position-p).magnitude>1.85f)return world.Block("outside radio operator side");
            var hand=chair.position+Vector3.up*.98f;
            var target=p+Vector3.up*(size.y*.62f);var reach=target-hand;
            var ray=new Ray(hand,reach.normalized);
            foreach(var wall in world.objects)
                if(wall.transform.IsChildOf(booth)&&wall.bounds.IntersectRay(ray,out float near)&&near<reach.magnitude &&
                    world.Collider(wall).Raycast(ray,out _,reach.magnitude-.02f))return world.Block("radio partition across reach");
        }
        var local=shell.InverseTransformPoint(p);var point=new Vector2(local.x,local.z);
        foreach(var door in room.doors)
        {
            var station=new Vector2(door.at.x,door.at.z);var towards=-station.normalized;
            var closest=station+towards*Mathf.Clamp(Vector2.Dot(point-station,towards),0,2.5f);
            if(Vector2.Distance(point,closest)<door.half+1.5f+half)return world.Block("door "+door.to);
            if(item.floor&&room.id!="F" && Vector2.Distance(point,station*Mathf.Clamp01(Vector2.Dot(point,station)/Mathf.Max(station.sqrMagnitude,.01f)))<1.05f+half)return world.Block("aisle "+door.to);
        }
        foreach(var box in doors)
        {
            var v=box.transform.InverseTransformPoint(p+Vector3.up*(size.y*.5f))-box.center;
            var s=box.size*.5f;
            if(Mathf.Abs(v.x)<s.x+(half+.18f)/Mathf.Abs(box.transform.lossyScale.x)
                &&Mathf.Abs(v.z)<s.z+(half+.18f)/Mathf.Abs(box.transform.lossyScale.z))return world.Block(box.name);
        }
        var ex=yaw*Vector3.right*(size.x*.46f);var ez=yaw*Vector3.forward*(size.z*.46f);
        var probes=new[]{p,p+ex+ez,p+ex-ez,p-ex+ez,p-ex-ez,p+ex,p-ex,p+ez,p-ez};
        var window=p+front*(half+.11f)+Vector3.up*(size.y*.55f);
        var worldBox=new Bounds(p+Vector3.up*size.y*.5f,new Vector3(2*half,size.y,2*half));worldBox.Encapsulate(window);
        foreach(var obj in world.objects)
        {
            if(item.id=="LedgerCradle" && IsCounterNotebook(obj.transform,shell))
            {
                var note=obj.bounds;float margin=.015f;
                var delta=Quaternion.Inverse(yaw)*(note.center-p);
                var right=yaw*Vector3.right;var forward=yaw*Vector3.forward;
                float noteX=Mathf.Abs(right.x)*note.extents.x+Mathf.Abs(right.z)*note.extents.z;
                float noteZ=Mathf.Abs(forward.x)*note.extents.x+Mathf.Abs(forward.z)*note.extents.z;
                if(Mathf.Abs(delta.x)<size.x*.5f+noteX+margin && Mathf.Abs(delta.z)<size.z*.5f+noteZ+margin &&
                    note.max.y>p.y-.03f && note.min.y<p.y+size.y)return world.Block("separate notebook");
            }
            if(!obj.bounds.Intersects(worldBox)||obj.bounds.max.y<p.y+.012f)continue;
            if(obj.name=="Vault and slab"||obj.name=="Gravel yard"||obj.name=="Level loading apron"||obj.name=="F_ErodedFactorySite")continue;
            var col=world.Collider(obj);
            foreach(var q in probes)
            {
                var ray=new Ray(q+Vector3.up*(size.y+.008f),Vector3.down);
                if(col.Raycast(ray,out _,size.y-.003f))return world.Block(obj.name);
                if(col.Raycast(new Ray(q+Vector3.up*.014f,Vector3.up),out _,Mathf.Max(.005f,size.y-.017f)))return world.Block(obj.name);
            }
            if(col.Raycast(new Ray(window+front*.19f,-front),out _, .32f))return world.Block("front "+obj.name);
        }
        prop.SetPositionAndRotation(p,yaw);return true;
    }

    static bool IsCounterNotebook(Transform t,Transform shell)
    {
        for(;t && t!=shell;t=t.parent)if(Contains(t.name,"ResearchNotebook"))return true;
        return false;
    }
}
