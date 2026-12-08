using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

public static class ColonyBuilder
{
    public static void ApplyHabitatRefit(Transform region)
    {
        if (!region || region.name != "Subject Habitat")
            throw new ArgumentException("Expected the Subject Habitat region.", nameof(region));
        SubjectHabitatRefitA.Apply(region);
        SubjectHabitatRefitB.Apply(region);
        SubjectHabitatRefitC.Apply(region);
        HabitatAssetKit.ApplyWalls(region);
        Physics.SyncTransforms();
    }

    public static void ApplyHabitatPopulation(Transform region)
    {
        if (!region || region.name != "Subject Habitat")
            throw new ArgumentException("Expected the Subject Habitat region.", nameof(region));
        SubjectHabitatGuards.Apply(region);
        SubjectHabitatCameras.Apply(region);
        SubjectHabitatResearchers.Apply(region);
        SubjectHabitatFacilities.Apply(region);
    }

    static readonly string[] Arrivals={"H06","R02","W01","C01","P01","F"};
    static readonly string[] RegionNames={"Subject Habitat","Research and Archives","Staff Quarters","Security Hub","Logistics and Plant","Factory Exterior"};
    public static ColonyPlan ReadPlan()
    {
        string path=Path.GetFullPath(Path.Combine(Application.dataPath,"../../../SourceAssets/ColonyLevel/level.json"));
        return JsonUtility.FromJson<ColonyPlan>(File.ReadAllText(path));
    }

    static void Folder(string path)
    {
        if(AssetDatabase.IsValidFolder(path)) return;
        int cut=path.LastIndexOf('/'); Folder(path.Substring(0,cut));
        AssetDatabase.CreateFolder(path.Substring(0,cut),path.Substring(cut+1));
    }

    static string ScenePath(int i)
    {
        string sceneName = ColonyLevelEntry.Scenes[i];
        var registered = EditorBuildSettings.scenes.SingleOrDefault(
            scene => Path.GetFileNameWithoutExtension(scene.path) == sceneName);
        return registered?.path ?? "Assets/Afrer_Seconds/01.Scenes/Stage/" + sceneName + ".unity";
    }

    [MenuItem("After Seconds/Colony/Open subject habitat")]
    public static void Open()
    {
        if(!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
        var scene = EditorSceneManager.OpenScene(ScenePath(0),OpenSceneMode.Single);
        SceneManager.SetActiveScene(scene);
        FrameArrival();
    }

    static void FrameArrival()
    {
        var entry=SceneManager.GetActiveScene().GetRootGameObjects().Select(o=>o.GetComponent<ColonyLevelEntry>()).FirstOrDefault(e=>e);
        if(entry && SceneView.lastActiveSceneView) SceneView.lastActiveSceneView.LookAt(entry.arrival.position+Vector3.up,Quaternion.Euler(25,-32,0),13);
    }

    // Used by the editor command, after fixture or plan changes have been reviewed.
    public static void Build()
    {
        if(EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Exit Play mode before building.");
        var plan=ReadPlan();
        ColonyPartitions.Read();
        if(plan.rooms.Length!=45 || plan.links.Length!=63) throw new InvalidDataException("Incomplete dome plan.");
        var prefab=AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Afrer_Seconds/04.Prefabs/PlayerRig.prefab");
        if(!prefab)throw new InvalidDataException("Missing PlayerRig.");
        Folder(ColonyShell.MeshDir);
        var scenePaths = Enumerable.Range(0,ColonyLevelEntry.Scenes.Length).Select(ScenePath).ToArray();
        var sectors=plan.rooms.ToDictionary(r=>r.id,r=>r.sector);
        Scene original=SceneManager.GetActiveScene();
        var keep=EditorSceneManager.GetSceneManagerSetup();
        foreach(var item in keep)
        {
            var open=SceneManager.GetSceneByPath(item.path);
            if(open.IsValid() && open.isDirty && scenePaths.Contains(item.path))
                throw new InvalidOperationException("Save authored edits to "+item.path+" before regenerating.");
        }
        for(int s=0;s<6;s++)
        {
            string path=scenePaths[s];
            Folder(path.Substring(0,path.LastIndexOf('/')));
            var prior=SceneManager.GetSceneByPath(path);
            var pending=EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Additive);
            SceneManager.SetActiveScene(pending);
            try
            {
                if(prior.IsValid() && prior.isLoaded) EditorSceneManager.CloseScene(prior,true);
                RenderSettings.skybox=null;
                RenderSettings.ambientMode=AmbientMode.Trilight;
                RenderSettings.ambientSkyColor=new Color(.40f,.43f,.47f);
                RenderSettings.ambientEquatorColor=new Color(.31f,.32f,.33f);
                RenderSettings.ambientGroundColor=new Color(.17f,.17f,.16f);
                RenderSettings.ambientIntensity=1;
                var region=new GameObject(RegionNames[s]);var entry=region.AddComponent<ColonyLevelEntry>();
                entry.playerRig=prefab;


                var rooms=ColonyArt.Group(region.transform,"Rooms");
                foreach(var room in plan.rooms.Where(r=>r.sector==s))
                {
                    var shell=ColonyArt.Group(rooms,room.id+" "+room.name,room.pos);
                    if(room.id=="F")
                    {
                        var inside=room.doors.Single(d=>d.to=="C02").at;
                        var outside=room.doors.Single(d=>d.to=="OUT").at;
                        ColonyFactory.Build(shell,room.rx,room.rz,inside,outside);
                        Debug.Log("F "+ColonyFactoryHeadwall.Ensure(shell.Find("F_FactoryHall"),plan.links.Single(l=>(l.a=="C02" && l.b=="F") || (l.a=="F" && l.b=="C02"))));
                        var forward=(outside-inside).normalized;
                        var exit=ColonyArt.Group(shell,"Exterior threshold",outside+forward*2.1f);
                        exit.rotation=Quaternion.LookRotation(forward);
                        exit.gameObject.AddComponent<ColonySurfaceExit>();
                        var trigger=exit.GetComponent<BoxCollider>();
                        trigger.isTrigger=true;trigger.center=Vector3.up*1.55f;trigger.size=new Vector3(6.4f,3.15f,1.5f);
                        var sensor=exit.gameObject.AddComponent<Rigidbody>();sensor.isKinematic=true;sensor.useGravity=false;
                    }
                    else
                    {
                        ColonyShell.Dome(shell,room);
                        var fixtures=ColonyArt.Group(shell,"Furnishings");
                        for(int i=0;i<room.fixtures.Length;i++)
                        {
                            var f=room.fixtures[i];
                            var anchor=ColonyArt.Group(fixtures,$"{i+1:00} {f.label}",f.pos);
                            anchor.localRotation=Quaternion.Euler(0,f.yaw,0);
                            if(room.id.StartsWith("H")||room.id.StartsWith("W"))ColonyLiving.Furnish(room.id,f.kind,f.label,i,anchor);
                            else ColonyEquipment.Furnish(room.id,f.kind,f.label,i,anchor);
                            if(anchor.childCount==0)throw new InvalidOperationException("Empty fixture "+room.id+" "+f.label);
                        }
                    }
                    if(room.id!="F")
                    {
                        ColonyDressing.Dress(shell,room);
                        ColonyPartitions.Build(shell,room);
                        ColonyInteriorRefit.Apply(shell,room);
                        ColonyWayfinding.Add(shell,room);
                    }
                    if(room.id==Arrivals[s])
                    {
                        entry.arrival=ColonyArt.Group(shell,"Player arrival",Vector3.up*.16f);
                        var direction=room.fixtures[0].pos; direction.y=0;
                        entry.arrival.rotation=Quaternion.LookRotation(direction.normalized);
                    }
                }
                var tunnels=ColonyArt.Group(region.transform,"Passages");
                foreach(var link in plan.links)
                    ColonyThreshold.Build(tunnels,link,s,sectors[link.a],sectors[link.b],RegionNames);
                ColonyWatchPosts.Build(region.transform,s);
                ColonyWearSurfaces.Apply(region.transform,s,plan);
                ColonyDoorBuilder.Apply(region.transform,s,plan);
                ColonyMeshOptimization.Apply(region.transform);
                ColonyAuthoredLods.Apply(region.transform);
                ColonyActivity.Apply(region.transform,s,plan);
                ColonyPersonalEffects.Apply(region.transform,s,plan);
                ColonySectorFit.Apply(region.transform,s,plan);
                ColonySectorProps.Apply(region.transform,s,plan);
                ColonySecondaryLods.Apply(region.transform);
                if(s==0)
                {
                    ApplyHabitatRefit(region.transform);
                    ApplyHabitatPopulation(region.transform);
                    SubjectHabitatOpening.Apply(region.transform);
                }
                ColonyReflections.Apply(pending);
                if(!EditorSceneManager.SaveScene(pending,path))throw new IOException("Could not save "+path);
                Debug.Log("Saved colony sector "+path);
            }
            finally
            {
                EditorSceneManager.CloseScene(pending,true);
                if(original.IsValid() && original.isLoaded)SceneManager.SetActiveScene(original);
            }
        }
        var scenes=new List<EditorBuildSettingsScene>(EditorBuildSettings.scenes);
        for(int i=0;i<6;i++)
        {
            string path=scenePaths[i];
            var existing=scenes.Find(s=>s.path==path);
            if(existing!=null)existing.enabled=true;
            else scenes.Add(new EditorBuildSettingsScene(path,true));
        }
        EditorBuildSettings.scenes=scenes.ToArray();
        AssetDatabase.SaveAssets();
    }

}
