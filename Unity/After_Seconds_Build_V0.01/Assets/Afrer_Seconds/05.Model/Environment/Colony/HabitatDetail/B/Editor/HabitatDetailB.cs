using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// HabitatDetail B: H05-H08 interior architecture and VARCO prop reconstructions for SubjectHabitat.
// Source: SourceAssets/ColonyLevel/HabitatDetail/B/build_b.py (Blender). Idempotent; doors and prop transforms are untouched.
public static class HabitatDetailB
{
    const string Root = "Assets/Afrer_Seconds/05.Model/Environment/Colony/HabitatDetail/B/";
    const string GroupName = "HabitatDetail B Walls";
    const string Common = "Assets/Afrer_Seconds/05.Model/Environment/Common/Materials/";
    const string B5 = "Assets/Afrer_Seconds/05.Model/Props/B5/Materials/";

    // Room id, expected room-local bounds centre of the wall mesh (from the Blender build report).
    static readonly (string id, Vector3 center)[] Rooms =
    {
        ("H05", new Vector3(0.000f, 1.83f, -3.493f)),
        ("H06", new Vector3(0.049f, 1.83f, -1.175f)),
        ("H07", new Vector3(2.639f, 1.83f, -0.780f)),
        ("H08", new Vector3(-0.442f, 1.83f, -0.981f)),
    };

    static readonly string[] Varco = { "Duffel", "WashCaddy", "MeterCase", "IntakeDialScale", "PortionLadleStand" };

    static readonly Dictionary<string, string> Materials = new Dictionary<string, string>
    {
        { "HD_WallPaint", Common + "LP_WallStaff.mat" }, { "HD_WallTile", Common + "LP_WallClean.mat" },
        { "HD_Base", Common + "LP_Rubber.mat" }, { "HD_Trim", Common + "LP_Stainless.mat" },
        { "HD_Frame", Common + "CFD_Steel.mat" }, { "HD_Glass", Common + "LP_Glass.mat" },
        { "HD_Dark", Common + "LP_Graphite.mat" }, { "HD_Safety", Common + "LP_SafetyPaint.mat" },
        { "HD_Rubber", Common + "LP_Rubber.mat" }, { "HD_Steel", Common + "LP_Stainless.mat" },
        { "HD_Brass", Common + "AR_Champagne.mat" }, { "HD_Canvas", B5 + "RD_Fabric.mat" },
        { "HD_Webbing", B5 + "RD_Dark.mat" }, { "HD_Linen", B5 + "HM_Linen.mat" },
        { "HD_Enamel", B5 + "HM_ClinicalWhite.mat" }, { "HD_Teal", B5 + "RD_Teal.mat" },
        { "HD_Cloth", B5 + "SC_Fabric.mat" }, { "HD_CaseOchre", B5 + "RD_Warm.mat" },
        { "HD_Paper", B5 + "RD_Paper.mat" }, { "HD_Red", B5 + "RD_Red.mat" }, { "HD_Cream", B5 + "RD_Paper.mat" },
    };

    [MenuItem("Tools/After Seconds/Habitat Detail/B Apply (open SubjectHabitat)")]
    static void ApplyToOpenScene()
    {
        var habitat = GameObject.Find("Subject Habitat");
        var rooms = habitat ? habitat.transform.Find("Rooms") : null;
        if (!rooms) { Debug.LogError("HabitatDetailB: 'Subject Habitat/Rooms' not found in the open scene."); return; }
        Apply(rooms);
    }

    public static void Apply(Transform rooms)
    {
        if (!rooms || rooms.gameObject.scene.name != "SubjectHabitat")
        {
            Debug.LogWarning("HabitatDetailB: skipped, rooms must belong to the SubjectHabitat scene.");
            return;
        }
        int walls = 0, props = 0;
        foreach (var (id, center) in Rooms)
        {
            var room = rooms.Cast<Transform>().FirstOrDefault(t => t.name.StartsWith(id + " "));
            if (!room) { Debug.LogWarning("HabitatDetailB: room " + id + " missing."); continue; }
            if (PlaceWalls(room, id, center)) walls++;
        }
        foreach (var filter in rooms.GetComponentsInChildren<MeshFilter>(true))
            if (SwapVarco(filter)) props++;
        EditorSceneManager.MarkSceneDirty(rooms.gameObject.scene);
        Debug.Log($"HabitatDetailB: walls placed in {walls} rooms, {props} VARCO instances rebuilt.");
    }

    static bool PlaceWalls(Transform room, string id, Vector3 expected)
    {
        var model = AssetDatabase.LoadAssetAtPath<GameObject>(Root + "HabitatDetailB_" + id + "_Walls.fbx");
        if (!model) { Debug.LogError("HabitatDetailB: missing wall model for " + id); return false; }
        var old = room.Find(GroupName);
        if (old) Object.DestroyImmediate(old.gameObject);

        var walls = (GameObject)PrefabUtility.InstantiatePrefab(model, room);
        walls.name = GroupName;
        var t = walls.transform;
        t.localPosition = Vector3.zero; t.localRotation = Quaternion.identity; t.localScale = Vector3.one;

        // Guard the Blender->Unity axis conversion: the mesh must land on the authored room-local centre.
        var renderers = walls.GetComponentsInChildren<MeshRenderer>();
        Vector3 actual = room.InverseTransformPoint(renderers[0].bounds.center);
        var turned = new Vector3(-expected.x, expected.y, -expected.z);
        if (Vector3.Distance(actual, expected) > 0.25f && Vector3.Distance(actual, turned) < 0.25f)
            t.localRotation = Quaternion.Euler(0f, 180f, 0f);
        else if (Vector3.Distance(actual, expected) > 0.25f)
            Debug.LogWarning($"HabitatDetailB: {id} wall bounds {actual} differ from authored {expected}; check FBX import axes.");

        foreach (var r in renderers)
        {
            r.sharedMaterials = Remap(r.sharedMaterials);
            var collider = r.GetComponent<MeshCollider>();
            if (!collider) collider = r.gameObject.AddComponent<MeshCollider>();
            collider.sharedMesh = r.GetComponent<MeshFilter>().sharedMesh;
            GameObjectUtility.SetStaticEditorFlags(r.gameObject, (StaticEditorFlags)~0);
        }
        return true;
    }

    static bool SwapVarco(MeshFilter filter)
    {
        var mesh = filter.sharedMesh;
        if (!mesh) return false;
        string name = mesh.name.EndsWith("_B") ? mesh.name.Substring(0, mesh.name.Length - 2) : mesh.name;
        if (!Varco.Contains(name)) return false;
        string path = AssetDatabase.GetAssetPath(mesh);
        if (!path.Contains("/Props/VarcoDaily/") && !path.Contains("/Props/SectorVarco/") && !path.StartsWith(Root)) return false;

        var model = AssetDatabase.LoadAssetAtPath<GameObject>(Root + name + "_B.fbx");
        var source = model ? model.GetComponentInChildren<MeshFilter>() : null;
        if (!source) { Debug.LogError("HabitatDetailB: missing rebuilt model " + name); return false; }
        filter.sharedMesh = source.sharedMesh;
        var renderer = filter.GetComponent<MeshRenderer>();
        if (renderer) renderer.sharedMaterials = Remap(source.GetComponent<MeshRenderer>().sharedMaterials);
        var collider = filter.GetComponent<MeshCollider>();
        if (collider) collider.sharedMesh = source.sharedMesh;
        return true;
    }

    static Material[] Remap(Material[] imported)
    {
        return imported.Select(m =>
        {
            if (!m) return null;
            string key = m.name.Split(' ')[0];
            if (!Materials.TryGetValue(key, out var path)) return m;
            var project = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (!project) { Debug.LogWarning("HabitatDetailB: missing material " + path); return m; }
            return project;
        }).ToArray();
    }
}
