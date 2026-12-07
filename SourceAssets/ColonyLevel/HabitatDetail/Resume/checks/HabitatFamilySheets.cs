using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
public static class HabitatFamilySheets{
    static readonly string D=Path.Combine(Path.GetTempPath(),"AS-Habitat-Detail-20261207");
    static Mesh M(Renderer r)=>r is SkinnedMeshRenderer s?s.sharedMesh:r.TryGetComponent<MeshFilter>(out var f)?f.sharedMesh:null;
    static int Count(Mesh m){int n=0;for(int i=0;i<m.subMeshCount;i++)if(m.GetTopology(i)==MeshTopology.Triangles)n+=(int)m.GetIndexCount(i)/3;return n;}
    static string Key(Renderer r){var m=M(r);var a=AssetDatabase.GetAssetPath(m);return !string.IsNullOrEmpty(a)&&!a.StartsWith("Library/")&&a!="Resources/unity_builtin_extra"?a:"primitive/"+m.name+"/"+string.Join(",",r.sharedMaterials.Select(mt=>mt?mt.name:"missing"));}
    public static Task<string> Before()=>Run("before");public static Task<string> After()=>Run("after");
    static async Task<string> Run(string phase){
        if(EditorApplication.isPlaying||Enumerable.Range(0,SceneManager.sceneCount).Any(i=>SceneManager.GetSceneAt(i).isDirty))throw new Exception("Clean Edit required");
        var setup=EditorSceneManager.GetSceneManagerSetup();var old=RenderTexture.active;Texture2D sheet=null,pix=null;RenderTexture rt=null;int all=0;var idx=new List<string>{"number\tassetFamily\tinstances\trepresentativeMesh\ttriangles\tminimumLuminance\tmaximumLuminance"};
        try{
            var sc=EditorSceneManager.OpenScene("Assets/Afrer_Seconds/01.Scenes/Stage/SubjectHabitat.unity");
            var region=sc.GetRootGameObjects().Select(go=>go.transform).Single(r=>r.Find("Rooms"));var rr=region.Find("Rooms").GetComponentsInChildren<Renderer>().Concat(region.Find("Passages").GetComponentsInChildren<Renderer>()).Where(r=>r.enabled&&r.gameObject.activeInHierarchy&&M(r)).ToArray();var families=rr.GroupBy(Key).OrderBy(g=>g.Key,StringComparer.Ordinal).ToArray();
            var island=new GameObject("Family proof isolated workspace");island.hideFlags=HideFlags.HideAndDontSave;var obj=new GameObject("Representative renderer");obj.transform.SetParent(island.transform);obj.layer=31;var mf=obj.AddComponent<MeshFilter>();var mr=obj.AddComponent<MeshRenderer>();mr.shadowCastingMode=ShadowCastingMode.Off;mr.receiveShadows=false;
            var cg=new GameObject("Family proof camera");cg.transform.SetParent(island.transform);var c=cg.AddComponent<Camera>();c.enabled=false;c.cullingMask=1<<31;c.clearFlags=CameraClearFlags.SolidColor;c.backgroundColor=new Color(.17f,.19f,.21f);c.orthographic=true;c.aspect=192f/139;c.useOcclusionCulling=false;c.allowHDR=true;c.GetUniversalAdditionalCameraData().renderPostProcessing=false;
            foreach(int j in new[]{0,1}){var light=new GameObject("Family proof lamp");light.transform.SetParent(island.transform);var li=light.AddComponent<Light>();li.type=LightType.Directional;li.cullingMask=1<<31;li.intensity=j==0?1.75f:.75f;li.color=j==0?new Color(1,.96f,.88f):new Color(.86f,.92f,1);li.shadows=LightShadows.None;light.transform.rotation=Quaternion.Euler(j==0?43:28,j==0?28:200,0);}
            rt=RenderTexture.GetTemporary(192,139,24,RenderTextureFormat.ARGB32);pix=new Texture2D(192,139,TextureFormat.RGB24,false);sheet=new Texture2D(192*5,(139+20)*4,TextureFormat.RGB24,false);var blank=new Color32[sheet.width*sheet.height];for(int j=0;j<blank.Length;j++)blank[j]=new Color32(27,31,36,255);
            EditorApplication.QueuePlayerLoopUpdate();await Task.Delay(220);
            for(int i=0;i<families.Length;i++){
                var family=families[i];var source=family.OrderByDescending(r=>Count(M(r))).First();var m=M(source);mf.sharedMesh=m;mr.sharedMaterials=source.sharedMaterials;obj.transform.SetPositionAndRotation(new Vector3(17000,1200,17000),source.transform.rotation);obj.transform.localScale=source.transform.lossyScale;
                var b=mr.bounds;var diag=Mathf.Max(.01f,b.extents.magnitude);var axis=(source.transform.rotation*new Vector3(.60f,.18f,.85f)+Vector3.up*.35f).normalized;var dest=b.center;
                c.transform.SetPositionAndRotation(dest+axis*diag*3.6f,Quaternion.LookRotation(-axis));c.orthographicSize=diag*1.025f;c.nearClipPlane=Mathf.Max(.0005f,diag*.01f);c.farClipPlane=Mathf.Max(10,diag*6f);
                RenderPipeline.SubmitRenderRequest(c,new UniversalRenderPipeline.SingleCameraRequest{destination=rt});RenderTexture.active=rt;pix.ReadPixels(new Rect(0,0,192,139),0,0);pix.Apply(false);var colors=pix.GetPixels32();int lo=255,hi=0;foreach(var co in colors){int lum=(co.r+co.g+co.b)/3;lo=Math.Min(lo,lum);hi=Math.Max(hi,lum);}
                if(i%20==0)sheet.SetPixels32(blank);int slot=i%20;int y=(3-slot/5)*(139+20)+20;sheet.SetPixels32((slot%5)*192,y,192,139,colors);idx.Add(string.Join("\t",(i+1).ToString("000"),family.Key,family.Count(),m.name,Count(m),lo,hi));
                if(slot==19||i==families.Length-1){sheet.Apply(false);File.WriteAllBytes(Path.Combine(D,"Screenshots",phase+"-family-sheet-"+(i/20+1).ToString("00")+".jpg"),sheet.EncodeToJPG(79));}all++;
            }
            UnityEngine.Object.DestroyImmediate(island);File.WriteAllLines(Path.Combine(D,"work","family-grid-"+phase+".tsv"),idx);
        }finally{RenderTexture.active=old;if(rt)RenderTexture.ReleaseTemporary(rt);if(pix)UnityEngine.Object.DestroyImmediate(pix);if(sheet)UnityEngine.Object.DestroyImmediate(sheet);EditorSceneManager.RestoreSceneManagerSetup(setup);}
        return all+" actual geometry families captured, sorted by asset reference with index.";
    }
}