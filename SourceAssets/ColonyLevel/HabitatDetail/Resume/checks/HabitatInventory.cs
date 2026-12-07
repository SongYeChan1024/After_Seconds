using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
public static class HabitatInventory
{
    const string PathScene="Assets/Afrer_Seconds/01.Scenes/Stage/SubjectHabitat.unity";
    static string W=>Path.Combine(Path.GetTempPath(),"AS-Habitat-Detail-20261207","work");
    static string V(Vector3 v)=>string.Format(CultureInfo.InvariantCulture,"{0:F3},{1:F3},{2:F3}",v.x,v.y,v.z);
    static string PathTo(Transform t){var s=new Stack<string>();for(;t;t=t.parent)s.Push(t.name);return string.Join("/",s);}
    static long Tri(Mesh m){long total=0;for(int i=0;i<m.subMeshCount;i++)if(m.GetTopology(i)==MeshTopology.Triangles)total+=m.GetIndexCount(i)/3;return total;}
    static Bounds Sum(IEnumerable<Renderer> source,Vector3 fallback){var arr=source.ToArray();if(arr.Length==0)return new Bounds(fallback,Vector3.zero);var b=arr[0].bounds;foreach(var r in arr.Skip(1))b.Encapsulate(r.bounds);return b;}
    static Mesh MeshFor(Renderer r)=>r is SkinnedMeshRenderer sk?sk.sharedMesh:r.TryGetComponent<MeshFilter>(out var f)?f.sharedMesh:null;
    static string ObjectKey(Renderer r,Mesh m){var a=AssetDatabase.GetAssetPath(m);return !string.IsNullOrEmpty(a)&&!a.StartsWith("Library/")&&a!="Resources/unity_builtin_extra"?a:"primitive/"+m.name+"/"+string.Join(",",r.sharedMaterials.Select(mat=>mat?mat.name:"missing"));}
    public static string Before()=>Run("before");
    public static string After()=>Run("after");
    static string Run(string tag){
        if(EditorApplication.isPlaying||Enumerable.Range(0,SceneManager.sceneCount).Any(i=>SceneManager.GetSceneAt(i).isDirty))throw new Exception("Need clean Edit mode");
        var setup=EditorSceneManager.GetSceneManagerSetup(); var a=new List<string>{"sectorGroup\tstation\thierarchy\tworldOrigin\tworldYaw\tlocalOrigin\tlocalYaw\tboundsCenter\tboundsSize\trenderers"};var ims=new List<string>{"sectorGroup\thierarchy\tassetFamily\tmesh\ttriangles\tworldOrigin\tworldEuler\tboundsCenter\tboundsSize\tmaterialAssets"};var doors=new List<string>{"room\tto\tdesignWorld\twidth\tdirection\tactualCenter\tactualYaw\ttier\tsensorSize\thierarchy"};var pp=new List<string>{"kind\thierarchy\tworldOrigin\tworldYaw\tcolliderSize\tcomponents"};var report=new List<string>();var families=new HashSet<string>();var normals=new List<string>{"room\tworldOrigin\tyaw\tboundsCenter\tboundsSize\toutlineLocalXZ\texistingFixtures"}; var plan=ColonyBuilder.ReadPlan();
        try{
            var sc=EditorSceneManager.OpenScene(PathScene);var all=sc.GetRootGameObjects().SelectMany(x=>x.GetComponentsInChildren<Transform>(true)).ToArray();
            var roomGroup=all.Single(t=>t.name=="Rooms");var passage=all.Single(t=>t.name=="Passages");
            foreach(var group in roomGroup.Cast<Transform>().Concat(passage.Cast<Transform>())){
                string id=group.name.Split(' ')[0];var rs=group.GetComponentsInChildren<Renderer>(true).Where(r=>r.enabled&&r.gameObject.activeInHierarchy&&MeshFor(r)).ToArray();
                var fs=new HashSet<string>();int tris=0;var bounds=Sum(rs,group.position);
                foreach(var r in rs){var m=MeshFor(r);string key=ObjectKey(r,m);families.Add(key);fs.Add(key);var tri=Tri(m);tris+=(int)tri;
                    ims.Add(string.Join("\t",id,PathTo(r.transform),key,m.name,tri,V(r.transform.position),V(r.transform.eulerAngles),V(r.bounds.center),V(r.bounds.size),string.Join("|",r.sharedMaterials.Select(mat=>mat?AssetDatabase.GetAssetPath(mat):"missing"))));}
                var rr=plan.rooms.FirstOrDefault(x=>x.id==id);
                if(rr!=null){normals.Add(string.Join("\t",id,V(group.position),group.eulerAngles.y,V(bounds.center),V(bounds.size),string.Join(";",rr.outline.Select(v=>v.x.ToString("F3",CultureInfo.InvariantCulture)+","+v.y.ToString("F3",CultureInfo.InvariantCulture))),string.Join(";",rr.fixtures.Select(f=>f.label+"|"+f.kind+"|"+V(f.pos)+"|"+f.yaw))));
                    foreach(var md in rr.doors){var actual=group.GetComponentsInChildren<ColonySecurityDoor>(true).FirstOrDefault(x=>x.StationId==id+"-"+md.to);
                        doors.Add(string.Join("\t",id,md.to,V(group.TransformPoint(md.at)),2*md.half,V(md.direction),actual?V(actual.transform.position):"",actual?actual.transform.eulerAngles.y.ToString("F2"):"",actual?actual.Clearance.ToString():"",actual&&actual.Sensor?V(actual.Sensor.size):"",actual?PathTo(actual.transform):""));}
                }
                foreach(Transform cat in group)foreach(Transform anch in cat){var ax=anch.GetComponentsInChildren<Renderer>(true).Where(r=>r.enabled&&r.gameObject.activeInHierarchy).ToArray();var b=Sum(ax,anch.position);
                    a.Add(string.Join("\t",id,cat.name,PathTo(anch),V(anch.position),anch.eulerAngles.y.ToString("F2"),V(group.InverseTransformPoint(anch.position)),(Quaternion.Inverse(group.rotation)*anch.rotation).eulerAngles.y.ToString("F2"),V(b.center),V(b.size),ax.Length));}
                report.Add(id+" | "+group.name+" | active meshes "+rs.Length+" | families "+fs.Count+" | rendered triangles "+tris+" | doors "+(rr!=null?rr.doors.Length:0));}
            foreach(var t in all.Where(x=>x.GetComponent<ColonyPortal>()||x.name.IndexOf("hatch",StringComparison.OrdinalIgnoreCase)>=0||x.name.IndexOf("Arrival",StringComparison.OrdinalIgnoreCase)>=0||x.name=="Tray rest")){
                var b=t.GetComponent<Collider>();pp.Add(string.Join("\t",t.GetComponent<ColonyPortal>()?"portal":"fixture",PathTo(t),V(t.position),t.eulerAngles.y.ToString("F2"),b?V(b.bounds.size):"",string.Join(",",t.GetComponents<Component>().Where(q=>q).Select(q=>q.GetType().Name))));}
        }finally{EditorSceneManager.RestoreSceneManagerSetup(setup);}
        Directory.CreateDirectory(W);foreach(var pair in new[]{("rooms",normals),("anchors",a),("renderers",ims),("doors",doors),("portals-and-hatches",pp),("summary",report)})File.WriteAllLines(Path.Combine(W,pair.Item1+"-"+tag+".tsv"),pair.Item2);
        return string.Join("\n",report)+"\nexact families="+families.Count;
    }
}