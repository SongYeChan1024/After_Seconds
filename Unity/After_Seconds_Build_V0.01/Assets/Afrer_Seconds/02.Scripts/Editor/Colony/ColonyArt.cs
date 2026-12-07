using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

public static class ColonyArt
{
    const string Library = "Assets/Afrer_Seconds/05.Model/";
    static readonly Dictionary<string, Material> materials = new Dictionary<string, Material>();

    public static Material Surface(string key)
    {
        if (materials.TryGetValue(key, out var cached) && cached) return cached;
        string file = key switch
        {
            "steel" => "LP_Stainless", "concrete" => "LP_WallConcrete", "paint" => "LP_WallStaff",
            "rubber" => "LP_Rubber", "brass" => "AR_Champagne", "tile" => "LP_WallClean",
            "glass" => "LP_Glass", "light" => "LP_Lamp", "dark" => "LP_Graphite",
            "floor" => "LP_Floor", "ceiling" => "AR_Ceiling", "pipe" => "LP_Pipe",
            "amber" => "LP_Amber", "teal" => "LP_Teal", "wallsteel" => "LP_WallSteel",
            "orange" => "LP_SafetyPaint", "coat" => "LP_Coating", _ => key
        };
        string path = key switch
        {
            "wood" => Library + "Props/1F/PR_M_Wood.mat",
            "rust" => Library + "Environment/1F/Materials/AE_M_Rust.mat",
            _ => Library + "Environment/Common/Materials/" + file + ".mat"
        };
        var material = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (!material) throw new InvalidOperationException("Missing surface " + path);
        return materials[key] = material;
    }

    public static Transform Group(Transform parent, string name, Vector3 position = default)
    {
        var t = new GameObject(name).transform;
        t.SetParent(parent, false);
        t.localPosition = position;
        return t;
    }

    public static GameObject Model(Transform parent, string assetPath, Vector3 localPos, float yaw, Vector3 size, string label)
    {
        var source = AssetDatabase.LoadAssetAtPath<GameObject>(assetPath);
        if (!source) throw new InvalidOperationException("Missing model " + assetPath + " at " + parent.name);
        var mount = Group(parent, label, localPos);
        mount.localRotation = Quaternion.Euler(0f, yaw, 0f);
        var model = (GameObject)PrefabUtility.InstantiatePrefab(source, mount);
        var b = new Bounds();
        bool any = false;
        foreach (var r in model.GetComponentsInChildren<MeshRenderer>(true))
        {
            if (!r.enabled || !r.gameObject.activeInHierarchy) continue;
            var local = r.localBounds;
            var matrix = mount.worldToLocalMatrix * r.localToWorldMatrix;
            for (int i = 0; i < 8; i++)
            {
                Vector3 p = local.center + Vector3.Scale(local.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
                p = matrix.MultiplyPoint3x4(p);
                if (any) b.Encapsulate(p); else { b = new Bounds(p, Vector3.zero); any = true; }
            }
        }
        if (!any) throw new InvalidOperationException("No mesh on " + assetPath);
        float scale = float.PositiveInfinity;
        for (int i = 0; i < 3; i++)
            if (size[i] > 0 && b.size[i] > .0001f) scale = Mathf.Min(scale, size[i] / b.size[i]);
        if (float.IsInfinity(scale)) scale = 1f;
        var bottom = new Vector3(b.center.x, b.min.y, b.center.z);
        model.transform.localPosition = (model.transform.localPosition - bottom) * scale;
        model.transform.localScale *= scale;
        PrefabUtility.RecordPrefabInstancePropertyModifications(model.transform);
        Vector3 extent = b.size * scale;
        if (extent.y > .48f && extent.x > .25f && extent.z > .2f &&
            model.GetComponentInChildren<Collider>() == null && !assetPath.Contains("DoorFrame") && !assetPath.Contains("Archway"))
        {
            var col = mount.gameObject.AddComponent<BoxCollider>();
            col.center = Vector3.up * extent.y * .5f;
            col.size = extent;
        }
        return mount.gameObject;
    }

    public static GameObject Box(Transform parent, string label, Vector3 center, Vector3 size, Material mat, bool collider = true)
    {
        var box = GameObject.CreatePrimitive(PrimitiveType.Cube);
        box.name = label;
        box.transform.SetParent(parent, false);
        box.transform.localPosition = center;
        box.transform.localScale = size;
        box.GetComponent<MeshRenderer>().sharedMaterial = mat;
        if (!collider) Object.DestroyImmediate(box.GetComponent<Collider>());
        return box;
    }
}