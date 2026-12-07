using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
public static class HabitatSurvey{
    static readonly string W=Path.Combine(Path.GetTempPath(),"AS-Habitat-Detail-20261207","work");
    static string V(Vector3 v)=>string.Format(System.Globalization.CultureInfo.InvariantCulture,"{0:F4},{1:F4},{2:F4}",v.x,v.y,v.z);
    static string P(Transform t){var a=new Stack<string>();for(;t;t=t.parent)a.Push(t.name);return string.Join("/",a);}
    static string Room(Transform t){for(;t&&t.parent;t=t.parent)if(t.parent.name=="Rooms"||t.parent.name=="Passages")return t.name.Split(' ')[0];return "SCENE";}
    static string Shape(Collider c){var s=P(c.transform)+"|"+V(c.transform.position)+"|"+V(c.transform.eulerAngles)+"|"+V(c.transform.lossyScale)+"|"+c.GetType().Name+"|"+c.enabled+"|"+c.isTrigger;if(c is BoxCollider b)s+="|"+V(b.center)+"|"+V(b.size);if(c is MeshCollider m)s+="|"+AssetDatabase.GetAssetPath(m.sharedMesh);return s;}
    static string PathFor(UnityEngine.Object o)=>o?AssetDatabase.GetAssetPath(o):"(missing)";
    static string MatKey(Material m){if(!m)return "MISSING";return m.name+";"+PathFor(m)+";"+(m.shader?m.shader.name:"MISSING")+";"+string.Join(";",m.GetTexturePropertyNames().Select(k=>k+"="+(m.GetTexture(k)?m.GetTexture(k).name+"/"+PathFor(m.GetTexture(k)):"none")).Where(str=>!str.EndsWith("=none")));}
    public static string Before()=>Run("before");public static string After()=>Run("after");
    static string Run(string phase){
        if(EditorApplication.isPlaying||Enumerable.Range(0,SceneManager.sceneCount).Any(i=>SceneManager.GetSceneAt(i).isDirty))throw new Exception("Clean edit scene required");
        var setup=EditorSceneManager.GetSceneManagerSetup();var outMat=new List<string>{"room\trenderer\tmaterialSlotsInOrder"};var mesh=new List<string>{"room\thierarchy\tsource\tmesh\tallEnabledTriangles\tnearestTierTriangles\tLODIndex\tcomponentId"};var col=new List<string>{"room\tfullpath\tshape\tcenter\tworldSize\tisTrigger\tenabled"};var protectedItems=new List<string>();long total=0,near=0;int rd=0;
        try{
            var scene=EditorSceneManager.OpenScene("Assets/Afrer_Seconds/01.Scenes/Stage/SubjectHabitat.unity");var roots=scene.GetRootGameObjects();var trs=roots.SelectMany(o=>o.GetComponentsInChildren<Transform>(true)).ToArray();var rr=roots.SelectMany(o=>o.GetComponentsInChildren<Renderer>(true)).Where(r=>r.enabled&&r.gameObject.activeInHierarchy).ToArray();
            var distinctMat=new Dictionary<Material,string>();var tier=new Dictionary<Renderer,int>();foreach(var lg in roots.SelectMany(o=>o.GetComponentsInChildren<LODGroup>(true)).Where(g=>g.enabled&&g.gameObject.activeInHierarchy)){var levels=lg.GetLODs();for(int i=0;i<levels.Length;i++)foreach(var re in levels[i].renderers.Where(r=>r))if(!tier.ContainsKey(re)||tier[re]>i)tier[re]=i;}
            foreach(var r in rr){var m=r is SkinnedMeshRenderer sk?sk.sharedMesh:r.TryGetComponent<MeshFilter>(out var f)?f.sharedMesh:null;if(!m)continue;
                long tr=0;for(int i=0;i<m.subMeshCount;i++)if(m.GetTopology(i)==MeshTopology.Triangles)tr+=m.GetIndexCount(i)/3;
                int idx=tier.TryGetValue(r,out var level)?level:-1;long nt=idx<=0?tr:0;total+=tr;near+=nt;rd++;var where=P(r.transform);var room=Room(r.transform);
                mesh.Add(string.Join("\t",room,where,PathFor(m),m.name,tr,nt,idx,GlobalObjectId.GetGlobalObjectIdSlow(r).ToString()));
                var mats=r.sharedMaterials.Select(a=>{if(!a)return "MISSING";if(!distinctMat.TryGetValue(a,out var token)){token=MatKey(a);distinctMat[a]=token;}return token;});outMat.Add(room+"\t"+where+"\t"+string.Join(" | ",mats));}
            foreach(var t in trs){
                if(t.parent&&(t.parent.name=="Rooms"||t.parent.name=="Passages"))protectedItems.Add("shell "+P(t)+" "+V(t.position)+" "+V(t.eulerAngles));
                foreach(var c in t.GetComponents<Collider>()){col.Add(string.Join("\t",Room(t),P(t),c.GetType().Name,V(c.bounds.center),V(c.bounds.size),c.isTrigger,c.enabled));}
                foreach(var comp in t.GetComponents<MonoBehaviour>().Where(v=>v)){
                    var n=comp.GetType().Name;if(n=="ColonyPortal"){var portal=(ColonyPortal)comp;protectedItems.Add(n+" "+P(t)+" "+V(t.position)+" "+portal.destination+" "+V(portal.arrival)+" "+Shape(t.GetComponent<BoxCollider>()));}
                    else if(n=="ColonyLevelEntry"){var e=(ColonyLevelEntry)comp;protectedItems.Add(n+" "+P(t)+" "+P(e.arrival)+" "+V(e.arrival.position)+" "+PathFor(e.playerRig));}
                    else if(n=="ColonySecurityDoor"){var d=(ColonySecurityDoor)comp;protectedItems.Add(n+" "+d.StationId+" "+d.Clearance+" "+Shape(d.Sensor)+" "+string.Join(",",d.Panels.Select(Shape)));}
                    else if(n=="ColonyKeycard"||n=="ColonyWatchBinding"||n=="WorldItem"||n.Contains("Pickup")||n.Contains("Interaction")||n.Contains("Hatch")||n=="NavMeshSurface"){protectedItems.Add(n+" "+P(t)+" "+V(t.position)+" "+V(t.eulerAngles));}
                }
            }
        }finally{EditorSceneManager.RestoreSceneManagerSetup(setup);}
        foreach(var pair in new[]{("materials",outMat),("meshcost",mesh),("colliders",col),("protected",protectedItems.OrderBy(s=>s,StringComparer.Ordinal).ToList())})File.WriteAllLines(Path.Combine(W,pair.Item1+"-"+phase+".tsv"),pair.Item2);
        return "Entire saved SubjectHabitat active renderers="+rd+" all-enabled triangles="+total+" nearest-tier triangles="+near+" protected="+protectedItems.Count;
    }
}