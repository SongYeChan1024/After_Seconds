using System;using System.Collections.Generic;using System.IO;using System.Linq;using UnityEditor;using UnityEditor.SceneManagement;using UnityEngine;using UnityEngine.SceneManagement;
public static class HabitatBasinGeometry{
    const string scene="Assets/Afrer_Seconds/01.Scenes/Stage/SubjectHabitat.unity";
    static readonly string w=Path.Combine(Path.GetTempPath(),"AS-Habitat-Detail-20261207","work");
    static string PathOf(Transform t){var n=new Stack<string>();for(;t;t=t.parent)n.Push(t.name);return string.Join("/",n);}
    public static string Before()=>Run("before");public static string After()=>Run("after");
    static string Run(string phase){if(EditorApplication.isPlaying||Enumerable.Range(0,SceneManager.sceneCount).Any(i=>SceneManager.GetSceneAt(i).isDirty))throw new Exception("Clean edit required");var setup=EditorSceneManager.GetSceneManagerSetup();
        var rows=new List<string>{"source\tcomponent\tvertices\tcenter\tsize\tminY\tmaxY"};try{var sc=EditorSceneManager.OpenScene(scene);var root=sc.GetRootGameObjects().SelectMany(g=>g.GetComponentsInChildren<Transform>()).First(g=>g.name.StartsWith("H07 Washroom"));
        foreach(var f in root.GetComponentsInChildren<MeshFilter>().Where(q=>q.sharedMesh&&q.GetComponent<Renderer>()&&q.GetComponent<Renderer>().enabled&&q.gameObject.activeInHierarchy)){
            var rr=f.GetComponent<Renderer>();var mid=rr.bounds.center;
            if(mid.x< -292f||mid.x> -286.2f||mid.z< -39.1f||mid.z> -36.7f||rr.bounds.size.magnitude>8.8f)continue;
            var m=f.sharedMesh;var vs=m.vertices;var ids=Enumerable.Range(0,vs.Length).ToArray();
            int Find(int x){while(ids[x]!=x){ids[x]=ids[ids[x]];x=ids[x];}return x;}
            void Join(int a,int b){int aa=Find(a);int bb=Find(b);if(aa!=bb)ids[bb]=aa;}
            var unique=new Dictionary<Vector3Int,int>();for(int i=0;i<vs.Length;i++){var k=Vector3Int.RoundToInt(f.transform.TransformPoint(vs[i])*5000);if(unique.TryGetValue(k,out var j))Join(i,j);else unique[k]=i;}
            for(int sub=0;sub<m.subMeshCount;sub++){var tri=m.GetTriangles(sub);for(int i=0;i+2<tri.Length;i+=3){Join(tri[i],tri[i+1]);Join(tri[i],tri[i+2]);}}
            int index=0;foreach(var set in Enumerable.Range(0,vs.Length).GroupBy(Find)){var u=set.Select(i=>f.transform.TransformPoint(vs[i])).ToArray();if(u.Length<4)continue;var b=new Bounds(u[0],Vector3.zero);foreach(var v in u)b.Encapsulate(v);rows.Add(string.Join("\t",PathOf(f.transform),++index,u.Length,b.center.ToString("F4"),b.size.ToString("F4"),b.min.y.ToString("F4"),b.max.y.ToString("F4")));}}
        }finally{EditorSceneManager.RestoreSceneManagerSetup(setup);}File.WriteAllLines(Path.Combine(w,"basin-components-"+phase+".tsv"),rows);return (rows.Count-1)+" connected welded mesh shells in real H07 basin fitting.";}
}