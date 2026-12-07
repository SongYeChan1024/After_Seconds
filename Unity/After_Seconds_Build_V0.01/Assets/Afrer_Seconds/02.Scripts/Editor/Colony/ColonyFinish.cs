using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

public static class ColonyFinish
{
    const string Folder="Assets/Afrer_Seconds/05.Model/Environment/Colony/Surfaces/";
    static readonly Color[] Tints = {
        new Color(.80f,.82f,.76f),new Color(.80f,.91f,.89f),new Color(.91f,.86f,.72f),
        new Color(.65f,.78f,.79f),new Color(.74f,.73f,.64f),Color.white };
    // Paths already synced this editor session: repeat Get() calls do no import/dirty work.
    static readonly HashSet<string> Synced=new HashSet<string>();

    public static Material Get(string scan,int sector)
    {
        string path=Folder+scan+sector+".mat";
        var mat=AssetDatabase.LoadAssetAtPath<Material>(path);
        if(mat&&Synced.Contains(path))return mat;
        if(Synced.Add(scan))FixImporters(scan);
        bool created=!mat;
        if(created)mat=new Material(Shader.Find("Universal Render Pipeline/Lit")){name=scan+sector};
        bool changed=false;
        changed|=SetTex(mat,"_BaseMap",AssetDatabase.LoadAssetAtPath<Texture2D>(Folder+scan+"Color.jpg"));
        changed|=SetTex(mat,"_BumpMap",AssetDatabase.LoadAssetAtPath<Texture2D>(Folder+scan+"Normal.jpg"));
        var maskTex=AssetDatabase.LoadAssetAtPath<Texture2D>(Folder+scan+"Mask.png");
        changed|=SetTex(mat,"_MetallicGlossMap",maskTex);changed|=SetTex(mat,"_OcclusionMap",maskTex);
        foreach(var k in new[]{"_NORMALMAP","_METALLICSPECGLOSSMAP","_OCCLUSIONMAP"})
            if(!mat.IsKeywordEnabled(k)){mat.EnableKeyword(k);changed=true;}
        // Hue-only sector tint: divided by its luminance so the calibrated scan albedo is not darkened
        // (old tints cut slab albedo 11-27% and flattened the already low-contrast concrete).
        var t=Tints[sector];float lum=.2126f*t.r+.7152f*t.g+.0722f*t.b;
        changed|=SetColor(mat,"_BaseColor",t/lum*(scan=="Roof"?.78f:1f));
        changed|=SetFloat(mat,"_Smoothness",.86f);changed|=SetFloat(mat,"_BumpScale",.92f);
        changed|=SetFloat(mat,"_OcclusionStrength",.85f);
        if(created)AssetDatabase.CreateAsset(mat,path);
        else if(changed)EditorUtility.SetDirty(mat); // existing asset keeps its GUID
        Synced.Add(path);
        return mat;
    }

    static void FixImporters(string scan)
    {
        var n=(TextureImporter)AssetImporter.GetAtPath(Folder+scan+"Normal.jpg");
        if(n&&n.textureType!=TextureImporterType.NormalMap){n.textureType=TextureImporterType.NormalMap;n.SaveAndReimport();}
        var mask=(TextureImporter)AssetImporter.GetAtPath(Folder+scan+"Mask.png");
        if(mask&&mask.sRGBTexture){mask.sRGBTexture=false;mask.SaveAndReimport();}
    }

    static bool SetTex(Material m,string p,Texture t){if(m.GetTexture(p)==t)return false;m.SetTexture(p,t);return true;}
    static bool SetFloat(Material m,string p,float v){if(Mathf.Approximately(m.GetFloat(p),v))return false;m.SetFloat(p,v);return true;}
    static bool SetColor(Material m,string p,Color c){if(((Vector4)(m.GetColor(p)-c)).sqrMagnitude<1e-8f)return false;m.SetColor(p,c);return true;}
}
