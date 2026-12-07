using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
public static class HabitatScopedInstall{
    const string ScenePath="Assets/Afrer_Seconds/01.Scenes/Stage/SubjectHabitat.unity";
    static readonly string W=Path.Combine(Path.GetTempPath(),"AS-Habitat-Detail-20261207","work");
    static string PathFor(Transform t){var p=new Stack<string>();for(;t;t=t.parent)p.Push(t.name);return string.Join("/",p);}
    static string V(Vector3 v)=>v.ToString("F4");
    static string Hash(IEnumerable<string> ss){using(var h=SHA256.Create())return BitConverter.ToString(h.ComputeHash(Encoding.UTF8.GetBytes(string.Join("\n",ss.OrderBy(a=>a,StringComparer.Ordinal))))).Replace("-","");}
    static string Snapshot(Transform r){
        var f=new List<string>();
        foreach(var t in r.GetComponentsInChildren<Transform>(true)){var path=PathFor(t);f.Add("T|"+path+"|"+t.gameObject.activeSelf+"|"+V(t.localPosition)+"|"+V(t.localEulerAngles)+"|"+V(t.localScale));
            foreach(var c in t.GetComponents<Collider>()){var x=path+"|C|"+c.GetType().Name+"|"+c.enabled+"|"+c.isTrigger+"|"+V(c.bounds.center)+"|"+V(c.bounds.size);
                if(c is BoxCollider bc)x+="|"+V(bc.center)+"|"+V(bc.size);if(c is MeshCollider mc)x+="|"+AssetDatabase.GetAssetPath(mc.sharedMesh);f.Add(x);}
            foreach(var d in t.GetComponents<Renderer>()){var m=d is SkinnedMeshRenderer sk?sk.sharedMesh:d.TryGetComponent<MeshFilter>(out var mf)?mf.sharedMesh:null;
                var ms=m?m.name+"/"+m.vertexCount+"/"+string.Join(",",Enumerable.Range(0,m.subMeshCount).Select(i=>m.GetIndexCount(i))):"none";
                f.Add(path+"|R|"+d.enabled+"|"+ms+"|"+V(d.bounds.center)+"|"+V(d.bounds.size)+"|"+string.Join(",",d.sharedMaterials.Select(x=>x?x.name+"@"+AssetDatabase.GetAssetPath(x):"MISSING")));}}
        return Hash(f);
    }
    static string Safe(Transform r){var f=new List<string>();foreach(var t in r.GetComponentsInChildren<Transform>(true)){
        if(t.parent&&t.parent.name=="Rooms")f.Add("room "+PathFor(t)+V(t.position)+V(t.eulerAngles));
        foreach(var comp in t.GetComponents<MonoBehaviour>().Where(x=>x)){var n=comp.GetType().Name;
            if(comp is ColonySecurityDoor d){f.Add(d.StationId+"/"+d.Clearance+"/"+V(t.position)+V(t.eulerAngles)+"/"+V(d.Sensor.size)+"/"+string.Join("|",d.Panels.Select(p=>V(p.center)+V(p.size))));continue;}
            if(comp is ColonyPortal p){f.Add(PathFor(t)+V(t.position)+p.destination+V(p.arrival)+V(t.GetComponent<BoxCollider>().size));continue;}
            if(comp is ColonyLevelEntry en){f.Add(PathFor(en.arrival)+V(en.arrival.position)+AssetDatabase.GetAssetPath(en.playerRig));continue;}
            if(n=="ColonyKeycard"||n=="ColonyWatchBinding"||n=="WorldItem"||n.Contains("Pickup")||n.Contains("Interaction")||n.Contains("Hatch")||n=="NavMeshSurface")f.Add(PathFor(t)+"|"+n+V(t.position)+V(t.eulerAngles));}}
        return Hash(f);
    }
    public static string DryRun()=>Run(false);public static string Save()=>Run(true);
    static string Run(bool save){
        if(EditorApplication.isPlaying||Enumerable.Range(0,SceneManager.sceneCount).Any(i=>SceneManager.GetSceneAt(i).isDirty))throw new Exception("Clean Edit mode required.");
        var setup=EditorSceneManager.GetSceneManagerSetup();string path=Path.Combine(W,"candidate-fingerprint.txt");
        try{
            var sc=EditorSceneManager.OpenScene(ScenePath);var root=sc.GetRootGameObjects().Single(go=>go.GetComponent<ColonyLevelEntry>()).transform;
            var plan=ColonyBuilder.ReadPlan();var baseline=Snapshot(root);var safe=Safe(root);
            ColonyBuilder.ApplyHabitatDetails(root,plan);Physics.SyncTransforms();string one=Snapshot(root);
            if(safe!=Safe(root))throw new Exception("Fundamental interaction/clearance/portal/spawn changed");
            if(one==baseline)throw new Exception("No habitat changes.");
            if(!save){ColonyBuilder.ApplyHabitatDetails(root,plan);Physics.SyncTransforms();string twice=Snapshot(root);if(one!=twice)throw new Exception("Second pass differs: "+one+" vs "+twice);File.WriteAllText(path,one);return "Dry-run idempotent. Original "+baseline+" candidate "+one+" protected "+safe;}
            if(!File.Exists(path)||File.ReadAllText(path)!=one)throw new Exception("Candidate differs from verified dry run; inspect before saving.");
            EditorSceneManager.MarkSceneDirty(sc);if(!EditorSceneManager.SaveScene(sc,ScenePath))throw new IOException("Scene save failed.");
            var saved=EditorSceneManager.OpenScene(ScenePath).GetRootGameObjects().Single(go=>go.GetComponent<ColonyLevelEntry>()).transform;
            Physics.SyncTransforms();if(Snapshot(saved)!=one||Safe(saved)!=safe)throw new Exception("Reloaded scene does not match verified candidate.");
            return "Saved and reloaded "+ScenePath+" scope "+one+" protected "+safe;
        }finally{EditorSceneManager.RestoreSceneManagerSetup(setup);}
    }
}