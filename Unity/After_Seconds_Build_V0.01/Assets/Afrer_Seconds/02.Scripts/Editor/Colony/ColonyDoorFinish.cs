using System;
using UnityEditor;
using UnityEngine;

// DoorBuilder supplies metre-scale face UVs on the combined lift panel.
public static class ColonyDoorFinish
{
    const string Folder = "Assets/Afrer_Seconds/05.Model/Environment/Colony/Surfaces/Wear/DoorFinish";
    static readonly string[] Regions = { "Habitat", "Research", "Staff", "Security", "Logistics" };
    static readonly Color32[] Enamel = {
        new Color32(197, 205, 189, 255), new Color32(192, 214, 213, 255),
        new Color32(220, 200, 170, 255), new Color32(166, 190, 207, 255),
        new Color32(212, 184, 134, 255)
    };
    static readonly Material[] Cached = new Material[Regions.Length];
    static readonly Vector2 Scale = new Vector2(1f / 2.90f, 1f / 5.25f);

    static Texture2D Map(string name)
    {
        string path = Folder + "/LiftPlate_" + name + ".png";
        var value = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        if (!value) throw new InvalidOperationException("Missing security shutter map at " + path);
        return value;
    }

    public static Material Plate(int sector)
    {
        if (sector < 0 || sector >= Regions.Length) throw new ArgumentOutOfRangeException(nameof(sector));
        if (Cached[sector]) return Cached[sector];

        string path = Folder + "/Plate-" + Regions[sector] + ".mat";
        var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
        bool create = !mat;
        if (create)
        {
            var shader = Shader.Find("Universal Render Pipeline/Lit");
            if (!shader) throw new InvalidOperationException("URP Lit is unavailable for " + path);
            mat = new Material(shader) { name = "Plate-" + Regions[sector] };
        }

        var paint = Map("Base");
        var bump = Map("Normal");
        var mask = Map("Mask");
        mat.SetTexture("_BaseMap", paint);
        mat.SetTexture("_BumpMap", bump);
        mat.SetTexture("_MetallicGlossMap", mask);
        mat.SetTexture("_OcclusionMap", mask);
        mat.SetColor("_BaseColor", Enamel[sector]);
        mat.SetFloat("_Smoothness", .92f);
        mat.SetFloat("_BumpScale", .98f);
        mat.SetFloat("_OcclusionStrength", .80f);
        // Raised upper pressings are 1.4 m high. Vertical clamping keeps the bottom cart
        // scratches at floor height across all five door widths and arch heights.
        mat.SetTextureScale("_BaseMap", Scale);
        mat.SetTextureOffset("_BaseMap", new Vector2(.5f, 0f));
        mat.EnableKeyword("_NORMALMAP");
        mat.EnableKeyword("_METALLICSPECGLOSSMAP");
        mat.EnableKeyword("_OCCLUSIONMAP");
        mat.enableInstancing = true;
        if (create) AssetDatabase.CreateAsset(mat, path);
        else EditorUtility.SetDirty(mat);
        Cached[sector] = mat;
        return mat;
    }
}
