using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Unity.Collections;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Object=UnityEngine.Object;

// Bake a separate render-only mesh for repeated, static pieces of furniture.
public static class ColonySecondaryLods
{
    const string Folder="Assets/Afrer_Seconds/05.Model/Environment/Colony/DetailLods";
    const string Props="Assets/Afrer_Seconds/05.Model/Props/";
    static readonly HashSet<string> Allowed=new HashSet<string>(StringComparer.Ordinal) {
        "BL_StaffBunk","PR_ToolCart","SF_TransferNurseDesk","BS_AccessionBench","BC_MaintenanceBench",
        "SF_BriefingTable","OD_ReceivingInspection","BO_MotorServiceBench",
        "SF_SR_ShiftEquipment","RD_BootDryingRack","SF_PrivacyCurtain","RD_LivingDesk"
    };
    static readonly Dictionary<Mesh,Mesh> cache=new Dictionary<Mesh,Mesh>();
    const MeshUpdateFlags Flags=MeshUpdateFlags.DontRecalculateBounds|MeshUpdateFlags.DontValidateIndices;
    static readonly Vector3[] Views={Vector3.right,Vector3.up,Vector3.forward,new Vector3(1,1,1).normalized,
        new Vector3(-1,1,1).normalized,new Vector3(1,-1,1).normalized,new Vector3(1,1,-1).normalized};
    static readonly Vector3[] Axes={Vector3.right,Vector3.up,Vector3.forward,new Vector3(1,1,0).normalized,
        new Vector3(1,-1,0).normalized,new Vector3(1,0,1).normalized,new Vector3(1,0,-1).normalized,
        new Vector3(0,1,1).normalized,new Vector3(0,1,-1).normalized,new Vector3(1,1,1).normalized,
        new Vector3(-1,1,1).normalized,new Vector3(1,-1,1).normalized,new Vector3(1,1,-1).normalized};

    public static void Apply(Transform region)
    {
        var rooms=region.Find("Rooms");
        if(!rooms)return;
        int count=0;long saved=0;
        var stats=new SortedDictionary<string,long>();
        foreach(var f in rooms.GetComponentsInChildren<MeshFilter>(true))
        {
            var src=f.sharedMesh;
            if(!src||src.blendShapeCount>0||!f.TryGetComponent<MeshRenderer>(out var r)||
               r.additionalVertexStreams||r.enlightenVertexStream||r.isPartOfStaticBatch||
               f.GetComponentInParent<Rigidbody>(true)||f.GetComponentInParent<Animator>(true))continue;
            var model=PrefabUtility.GetCorrespondingObjectFromOriginalSource(f);
            if(!model||!model.sharedMesh)continue;
            string original=AssetDatabase.GetAssetPath(model.sharedMesh);
            if(!original.StartsWith(Props,StringComparison.Ordinal) && !original.StartsWith("Assets/Afrer_Seconds/05.Model/Environment/Common/",StringComparison.Ordinal))continue;
            string key=Path.GetFileNameWithoutExtension(original);
            if(!Allowed.Contains(key) && !BlenderParts.Contains(key))continue;
            string doorRoom=DoorDetailRoom(key);
            if(FinalParts.Contains(key) || doorRoom!=null){
                var room=f.transform;while(room.parent && room.parent!=rooms)room=room.parent;
                string id=room.name.Split(' ')[0];
                if(doorRoom!=null ? id!=doorRoom : id!="H02" && id!="R05" && id!="R09")continue;
            }
            string current=AssetDatabase.GetAssetPath(src);
            bool existing=current.StartsWith(Folder+"/",StringComparison.Ordinal);
            if(!existing && src!=model.sharedMesh && !current.Contains("/PropMeshes/"))continue;
            if(r.sharedMaterials.Length!=src.subMeshCount||r.sharedMaterials.Any(m=>!m))continue;
            if(!cache.TryGetValue(src,out var light)){
                var authored=existing?null:Authored(model,src,r,key);
                // Use the compatible official lower mesh as input when present.
                var baseMesh=authored?authored:src;
                Mesh generated=existing?null:Candidate(baseMesh,original,key);
                light=generated?generated:authored;
                var baked=External(model,src,r,key);
                if(baked&&(!light||Count(baked)<Count(light)))light=baked;
                cache[src]=light;
            }
            if(!light||Count(light)>=Count(src))continue;
            int delta=Count(src)-Count(light);
            f.sharedMesh=light;
            if(PrefabUtility.IsPartOfPrefabInstance(f))PrefabUtility.RecordPrefabInstancePropertyModifications(f);
            EditorUtility.SetDirty(f);saved+=delta;count++;
            stats.TryGetValue(key,out long prior);stats[key]=prior+delta;
        }
        Debug.Log("Secondary furniture LOD / "+region.name+": "+count+" static renderers, "+saved+
            " triangles saved. "+string.Join(", ",stats.Select(p=>p.Key+" "+p.Value)));
    }



    static readonly HashSet<string> FinalParts = new HashSet<string>(StringComparer.Ordinal) {
        "RD_WaitingBench","SC_TaskChair","ID_SlideScanner","RD_MealTransportCart","F1_KitchenCounter",
        "OD_SealedMealInspection","BL_ConferenceTable"
    };
    static string DoorDetailRoom(string key) => key switch {
        "BL_PresentationBoard" or "SF_TaskChair" => "R09",
        "P04_RecordsCabinet" or "F1_InspectionCounter" => "P01",
        _ => null
    };
    static readonly HashSet<string> BlenderParts = new HashSet<string>(StringComparer.Ordinal) {
        "BL_PresentationBoard","SF_TaskChair","P04_RecordsCabinet","F1_InspectionCounter",
        "SF_PrivacyCurtain","RD_LivingDesk","BS_AccessionBench","SF_SR_ShiftEquipment","BL_StaffBunk",
        "U07_PressureGauge","U06_WallVentGrille","CFD_InspectionBox","SC_GearLockers","RD_TrayDishwasher",
        "SF_TransferNurseDesk","SF_BriefingTable","OD_ReceivingInspection","OD_SealedMealCart",
        "SC_VideoWall","SC_OperatorDesk_A","SC_OperatorDesk_B","SF_CentralVideoWall",
        "RD_WaitingBench","SC_TaskChair","ID_SlideScanner","RD_MealTransportCart","F1_KitchenCounter",
        "OD_SealedMealInspection","BL_ConferenceTable"
    };

    // The Blender variants retain their FBX material names. Live Unity material references (and
    // therefore every original texture GUID) are kept in place. A coordinate conversion, when
    // required by a model importer, is applied only to a dedicated copy of the render mesh.
    static Mesh External(MeshFilter reference,Mesh current,MeshRenderer live,string key)
    {
        if(!BlenderParts.Contains(key))return null;
        var donor=AssetDatabase.LoadAssetAtPath<GameObject>(Folder+"/"+key+"Detail.fbx");
        if(!donor)return null;
        var nodes=donor.GetComponentsInChildren<MeshFilter>(true);
        if(nodes.Length!=1)return null;
        var node=nodes[0];var variant=node.sharedMesh;
        if(!variant||Count(variant)>=Count(current)||variant.subMeshCount!=current.subMeshCount)return null;
        var before=reference.GetComponent<MeshRenderer>().sharedMaterials;
        var after=node.GetComponent<MeshRenderer>().sharedMaterials;
        if(live.sharedMaterials.Length!=before.Length||before.Length!=after.Length||
           !before.Select(m=>m?m.name:"").SequenceEqual(after.Select(m=>m?m.name:"")))return null;
        foreach(var attr in new[]{VertexAttribute.Normal,VertexAttribute.Tangent,VertexAttribute.TexCoord0,
              VertexAttribute.TexCoord1,VertexAttribute.Color})
            if(current.HasVertexAttribute(attr)!=variant.HasVertexAttribute(attr))return null;
        for(int i=0;i<variant.subMeshCount;i++)if(current.GetIndexCount(i)>0&&variant.GetIndexCount(i)==0)return null;
        var src=Readable(reference.sharedMesh);var dest=Readable(variant);
        try{
            if(SameOutline(src,dest))return variant;
            var root=AssetDatabase.LoadAssetAtPath<GameObject>(AssetDatabase.GetAssetPath(reference.sharedMesh));
            var transform=Frame(root.transform,reference.transform).inverse*Frame(donor.transform,node.transform);
            if(Mathf.Abs(transform.determinant)<.000000001f)return null;
            var pos=dest.vertices;var normals=dest.normals;var tangent=dest.tangents;
            var normalMatrix=transform.inverse.transpose;
            for(int i=0;i<pos.Length;i++){
                pos[i]=transform.MultiplyPoint3x4(pos[i]);
                if(normals.Length>0)normals[i]=normalMatrix.MultiplyVector(normals[i]).normalized;
                if(tangent.Length>0){var t=tangent[i];var d=transform.MultiplyVector(new Vector3(t.x,t.y,t.z)).normalized;
                    tangent[i]=new Vector4(d.x,d.y,d.z,transform.determinant<0?-t.w:t.w);}
            }
            dest.vertices=pos;if(normals.Length>0)dest.normals=normals;if(tangent.Length>0)dest.tangents=tangent;
            if(transform.determinant<0)for(int s=0;s<dest.subMeshCount;s++){
                var ix=dest.GetIndices(s);for(int k=0;k<ix.Length;k+=3)(ix[k],ix[k+1])=(ix[k+1],ix[k]);
                dest.SetIndices(ix,MeshTopology.Triangles,s,false);}
            dest.RecalculateBounds();
            if(!SameOutline(src,dest))return null;
            AssetDatabase.TryGetGUIDAndLocalFileIdentifier(reference.sharedMesh,out string guid,out long fileid);
            string path=Folder+"/"+key+"-ModelFrame-"+guid.Substring(0,8)+"-"+fileid+".asset";
            var stored=AssetDatabase.LoadAssetAtPath<Mesh>(path);
            dest.name=key+" ModelFrame";
            if(stored){EditorUtility.CopySerialized(dest,stored);EditorUtility.SetDirty(stored);}
            else{stored=dest;AssetDatabase.CreateAsset(stored,path);dest=null;}
            AssetDatabase.SaveAssetIfDirty(stored);
            return stored;
        }finally{Object.DestroyImmediate(src);if(dest)Object.DestroyImmediate(dest);}
    }
    static Matrix4x4 Frame(Transform root,Transform mesh)=>
        Matrix4x4.TRS(root.localPosition,root.localRotation,root.localScale)*root.worldToLocalMatrix*mesh.localToWorldMatrix;
    static bool SameOutline(Mesh original,Mesh variant)
    {
        Bounds a=original.bounds,b=variant.bounds;float tolerance=Mathf.Max(a.size.magnitude*.007f,.000001f);
        if((a.min-b.min).magnitude>tolerance||(a.max-b.max).magnitude>tolerance)return false;
        var p=original.vertices;var q=variant.vertices;var together=p.Concat(q).ToArray();
        var source=ReadSubmeshes(original);var target=ReadSubmeshes(variant);
        for(int s=0;s<target.Length;s++){
            if(source[s].Length>0){
                // Each material must still occupy its original part of the model, including small
                // display strips and colored controls. Packed vertex buffers may use mixed units.
                var old=new Bounds(p[source[s][0]],Vector3.zero);var next=new Bounds(q[target[s][0]],Vector3.zero);
                foreach(int k in source[s])old.Encapsulate(p[k]);foreach(int k in target[s])next.Encapsulate(q[k]);
                float mt=Mathf.Max(a.size.magnitude*.005f,old.size.magnitude*.025f);
                if((old.min-next.min).magnitude>mt||(old.max-next.max).magnitude>mt)return false;
            }
            for(int k=0;k<target[s].Length;k++)target[s][k]+=p.Length;
        }
        return WorstSilhouette(together,source,target)>=.985f;
    }

    static Mesh Authored(MeshFilter original,Mesh current,MeshRenderer live,string key)
    {
        if(key!="BL_StaffBunk" && key!="PR_ToolCart" && key!="BO_MotorServiceBench")return null;
        var root=AssetDatabase.LoadAssetAtPath<GameObject>(AssetDatabase.GetAssetPath(original.sharedMesh));
        string path=key=="BO_MotorServiceBench"?Props+"B2/BO_MotorServiceBench_LOD1.fbx":AssetDatabase.GetAssetPath(root);
        var donor=AssetDatabase.LoadAssetAtPath<GameObject>(path);
        string suffix=key=="PR_ToolCart"?"_LOD2":"_LOD1";
        if(!root||!donor)return null;
        var part=donor.GetComponentsInChildren<MeshFilter>(true).FirstOrDefault(m=>m.sharedMesh &&
            (m.name.EndsWith(suffix,StringComparison.OrdinalIgnoreCase)||m.sharedMesh.name.EndsWith(suffix,StringComparison.OrdinalIgnoreCase)));
        if(!part||part.sharedMesh==original.sharedMesh)return null;
        var light=part.sharedMesh;
        if(Count(light)>=Count(current)||light.subMeshCount!=current.subMeshCount||
           !original.GetComponent<MeshRenderer>().sharedMaterials.SequenceEqual(part.GetComponent<MeshRenderer>().sharedMaterials)||
           !live.sharedMaterials.SequenceEqual(part.GetComponent<MeshRenderer>().sharedMaterials))return null;
        var a=root.transform.worldToLocalMatrix*original.transform.localToWorldMatrix;
        var b=donor.transform.worldToLocalMatrix*part.transform.localToWorldMatrix;
        for(int k=0;k<16;k++)if(Mathf.Abs(a[k]-b[k])>.0002f*Mathf.Max(Math.Abs(a[k]),1))return null;
        var bounds=current.bounds;float limit=bounds.size.magnitude*.004f;
        if((bounds.min-light.bounds.min).magnitude>limit||(bounds.max-light.bounds.max).magnitude>limit)return null;
        for(int s=0;s<light.subMeshCount;s++)if(light.GetIndexCount(s)==0&&current.GetIndexCount(s)>0)return null;
        if(!light.HasVertexAttribute(VertexAttribute.TexCoord0)||!light.HasVertexAttribute(VertexAttribute.Normal))return null;
        var value=Readable(current);var dst=Readable(light);
        try{
            var p=value.vertices;var q=dst.vertices;var merged=p.Concat(q).ToArray();
            var src=ReadSubmeshes(value);var after=ReadSubmeshes(dst);
            foreach(var section in after)for(int k=0;k<section.Length;k++)section[k]+=p.Length;
            return WorstSilhouette(merged,src,after)>=.985f?light:null;
        }finally{Object.DestroyImmediate(value);Object.DestroyImmediate(dst);}
    }

    static Mesh Candidate(Mesh src,string original,string key)
    {
        if(src.lodCount>1||Count(src)<440||!src.HasVertexAttribute(VertexAttribute.TexCoord0))return null;
        for(int i=0;i<src.subMeshCount;i++)if(src.GetTopology(i)!=MeshTopology.Triangles)return null;
        AssetDatabase.TryGetGUIDAndLocalFileIdentifier(src,out string guid,out long fileid);
        string name=key+"-"+guid.Substring(0,8)+"-"+fileid;
        string path=Folder+"/"+name+".asset";
        string stamp="DetailV2-"+AssetDatabase.GetAssetDependencyHash(AssetDatabase.GetAssetPath(src));
        var prior=AssetDatabase.LoadAssetAtPath<Mesh>(path);
        if(prior&&AssetDatabase.GetLabels(prior).Contains(stamp))return prior;
        var work=Readable(src);Mesh result=null;
        try{
            var p=work.vertices;var uv=work.uv;int[][] full=ReadSubmeshes(work);
            // Re-indexing only references existing source vertices. UVs, tangents and packed
            // channels on these exact source records remain intact.
            MeshLodUtility.GenerateMeshLods(work,3);
            var selected=new int[full.Length][];int replaced=0;
            for(int s=0;s<full.Length;s++){
                var choices=new List<int[]>();
                for(int lod=1;lod<work.lodCount;lod++) choices.Add(work.GetIndices(s,lod,true));
                selected[s]=ReduceComponents(p,uv,full[s],choices);
                replaced+=full[s].Length-selected[s].Length;
            }
            if(replaced<Mathf.Max(120,full.Sum(a=>a.Length)*.045f))return null;
            float silhouette=WorstSilhouette(p,full,selected);
            if(silhouette<.985f)return null;
            result=Compact(work,selected);result.name=name;
            if(!AssetDatabase.IsValidFolder(Folder))AssetDatabase.CreateFolder("Assets/Afrer_Seconds/05.Model/Environment/Colony","DetailLods");
            if(prior){EditorUtility.CopySerialized(result,prior);Object.DestroyImmediate(result);result=prior;EditorUtility.SetDirty(prior);}
            else AssetDatabase.CreateAsset(result,path);
            AssetDatabase.SetLabels(result,new[]{stamp,"MinSilhouetteIoU-"+Mathf.FloorToInt(silhouette*10000),
                "SourceTriangles-"+Count(src),"ResultTriangles-"+Count(result)});
            AssetDatabase.SaveAssetIfDirty(result);
            return result;
        }finally{Object.DestroyImmediate(work);}
    }

    static int Count(Mesh m){int n=0;for(int i=0;i<m.subMeshCount;i++)n+=(int)m.GetIndexCount(i,0)/3;return n;}
    static int[][] ReadSubmeshes(Mesh m){
        var arrays=new int[m.subMeshCount][];
        for(int i=0;i<arrays.Length;i++)arrays[i]=m.GetIndices(i,0,true);return arrays;
    }
    static Mesh Readable(Mesh original)
    {
        var m=new Mesh{indexFormat=original.vertexCount>65535?IndexFormat.UInt32:original.indexFormat};
        using var input=MeshUtility.AcquireReadOnlyMeshData(original);
        var d=input[0];m.SetVertexBufferParams(d.vertexCount,original.GetVertexAttributes());
        for(int s=0;s<d.vertexBufferCount;s++){var bytes=d.GetVertexData<byte>(s);m.SetVertexBufferData(bytes,0,0,bytes.Length,s,Flags);}
        m.subMeshCount=d.subMeshCount;
        for(int j=0;j<d.subMeshCount;j++){using var ix=new NativeArray<int>(d.GetSubMesh(j).indexCount,Allocator.Temp);
            d.GetIndices(ix,j,true);m.SetIndices(ix,MeshTopology.Triangles,j,true);}
        m.bounds=original.bounds;return m;
    }
    sealed class Union {
        readonly int[] parent;
        public Union(int n){parent=Enumerable.Range(0,n).ToArray();}
        public int Root(int x){while(parent[x]!=x){parent[x]=parent[parent[x]];x=parent[x];}return x;}
        public void Join(int a,int b){a=Root(a);b=Root(b);if(a!=b)parent[b]=a;}
    }
    static int[] ReduceComponents(Vector3[] p,Vector2[] uv,int[] original,List<int[]> choices)
    {
        if(original.Length<72||choices.Count==0)return original;
        var dsu=new Union(p.Length);var equal=new Dictionary<Vector3,int>();var valid=new HashSet<int>(original);
        for(int k=0;k<original.Length;k+=3){
            dsu.Join(original[k],original[k+1]);dsu.Join(original[k],original[k+2]);
        }
        foreach(int i in valid){
            if(equal.TryGetValue(p[i],out int first))dsu.Join(first,i);else equal[p[i]]=i;
        }
        var source=Group(original,dsu,valid);
        var levels=choices.Select(a=>Group(a,dsu,valid)).ToArray();
        var output=new List<int>(original.Length);
        foreach(var part in source){
            var before=part.Value;List<int> best=before;
            if(before.Count>=96){
                var shape=new Measure(p,uv,before);
                foreach(var level in levels){
                    if(!level.TryGetValue(part.Key,out var candidate)||candidate.Count>=best.Count||
                        candidate.Count<Math.Min(before.Count,48))continue;
                    if(shape.Preserves(new Measure(p,uv,candidate)))best=candidate;
                }
            }
            output.AddRange(best);
        }
        return output.ToArray();
    }
    static Dictionary<int,List<int>> Group(int[] ix,Union dsu,HashSet<int> valid)
    {
        var parts=new Dictionary<int,List<int>>();
        for(int k=0;k<ix.Length;k+=3){int a=ix[k],b=ix[k+1],c=ix[k+2];
            if(!valid.Contains(a)||!valid.Contains(b)||!valid.Contains(c))continue;
            int id=dsu.Root(a);if(dsu.Root(b)!=id||dsu.Root(c)!=id)continue;
            if(!parts.TryGetValue(id,out var part))parts[id]=part=new List<int>();
            part.Add(a);part.Add(b);part.Add(c);
        }
        return parts;
    }
    sealed class Measure
    {
        readonly float[] low=new float[Axes.Length], high=new float[Axes.Length];
        double area,positive,negative;
        public Measure(Vector3[] p,Vector2[] uv,List<int> ix){
            for(int k=0;k<low.Length;k++){low[k]=float.PositiveInfinity;high[k]=float.NegativeInfinity;}
            foreach(int n in new HashSet<int>(ix))for(int k=0;k<Axes.Length;k++){
                float d=Vector3.Dot(p[n],Axes[k]);low[k]=Mathf.Min(low[k],d);high[k]=Mathf.Max(high[k],d);}
            for(int i=0;i<ix.Count;i+=3){int a=ix[i],b=ix[i+1],c=ix[i+2];
                area+=Vector3.Cross(p[b]-p[a],p[c]-p[a]).magnitude;
                var e=uv[b]-uv[a];var f=uv[c]-uv[a];double s=(double)e.x*f.y-(double)e.y*f.x;
                if(s>=0)positive+=s;else negative-=s;
            }
        }
        public bool Preserves(Measure other){
            for(int k=0;k<low.Length;k++){float tol=Mathf.Max((high[k]-low[k])*.017f,.000001f);
                if(Mathf.Abs(low[k]-other.low[k])>tol||Mathf.Abs(high[k]-other.high[k])>tol)return false;}
            double uv=(positive+negative)*.075+1e-11;
            return Math.Abs(area-other.area)<=area*.055+1e-11&&Math.Abs(positive-other.positive)<=uv&&Math.Abs(negative-other.negative)<=uv;
        }
    }

    const int Pixels=96;
    static float WorstSilhouette(Vector3[] points,int[][] before,int[][] after)
    {
        float worst=1;
        foreach(var look in Views){
            var right=Vector3.Cross(Mathf.Abs(look.y)>.95f?Vector3.forward:Vector3.up,look).normalized;
            var up=Vector3.Cross(look,right);var uv=new Vector2[points.Length];
            var lo=new Vector2(float.PositiveInfinity,float.PositiveInfinity);var hi=-lo;
            for(int i=0;i<points.Length;i++){uv[i]=new Vector2(Vector3.Dot(points[i],right),Vector3.Dot(points[i],up));lo=Vector2.Min(lo,uv[i]);hi=Vector2.Max(hi,uv[i]);}
            float scale=(Pixels-2)/Mathf.Max(hi.x-lo.x,hi.y-lo.y,.000001f);
            for(int i=0;i<uv.Length;i++)uv[i]=(uv[i]-lo)*scale+Vector2.one;
            var a=Mask(uv,before);var b=Mask(uv,after);
            int both=0,total=0;for(int i=0;i<a.Length;i++){if(a[i]||b[i])total++;if(a[i]&&b[i])both++;}
            if(total>0)worst=Mathf.Min(worst,(float)both/total);
        }
        return worst;
    }
    static float Cross(Vector2 a,Vector2 b)=>a.x*b.y-a.y*b.x;
    static bool[] Mask(Vector2[] v,int[][] parts)
    {
        var mask=new bool[Pixels*Pixels];
        foreach(var ix in parts)for(int n=0;n<ix.Length;n+=3){
            var a=v[ix[n]];var b=v[ix[n+1]];var c=v[ix[n+2]];
            var e=b-a;var f=c-a;float area=Cross(e,f);if(Mathf.Abs(area)<.00001f)continue;
            var lo=Vector2.Min(a,Vector2.Min(b,c));var hi=Vector2.Max(a,Vector2.Max(b,c));
            int x0=Mathf.Clamp(Mathf.FloorToInt(lo.x),0,Pixels-1),x1=Mathf.Clamp(Mathf.CeilToInt(hi.x),0,Pixels-1);
            int y0=Mathf.Clamp(Mathf.FloorToInt(lo.y),0,Pixels-1),y1=Mathf.Clamp(Mathf.CeilToInt(hi.y),0,Pixels-1);
            for(int y=y0;y<=y1;y++)for(int x=x0;x<=x1;x++){int k=y*Pixels+x;if(mask[k])continue;
                var t=new Vector2(x+.5f,y+.5f)-a;float s=Cross(t,f)/area,r=Cross(e,t)/area;
                if(s>=-.00001f&&r>=-.00001f&&s+r<=1.00001f)mask[k]=true;}
        }
        return mask;
    }
    static Mesh Compact(Mesh work,int[][] parts)
    {
        int[] map=new int[work.vertexCount];Array.Fill(map,-1);var used=new List<int>();
        foreach(var ix in parts)for(int k=0;k<ix.Length;k++){int i=ix[k];
            if(map[i]<0){map[i]=used.Count;used.Add(i);}ix[k]=map[i];}
        var result=new Mesh{indexFormat=used.Count>65535?IndexFormat.UInt32:IndexFormat.UInt16};
        result.SetVertexBufferParams(used.Count,work.GetVertexAttributes());
        using var snapshot=MeshUtility.AcquireReadOnlyMeshData(work);var input=snapshot[0];
        for(int s=0;s<input.vertexBufferCount;s++){var bytes=input.GetVertexData<byte>(s).ToArray();
            int stride=work.GetVertexBufferStride(s);var reduced=new byte[used.Count*stride];
            for(int i=0;i<used.Count;i++)Buffer.BlockCopy(bytes,used[i]*stride,reduced,i*stride,stride);
            result.SetVertexBufferData(reduced,0,0,reduced.Length,s,Flags);}
        result.subMeshCount=parts.Length;
        for(int s=0;s<parts.Length;s++)result.SetIndices(parts[s],MeshTopology.Triangles,s,true);
        result.bounds=work.bounds;return result;
    }
}

