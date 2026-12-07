using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

// Hand-authored members of the same prop families. Only the render mesh is swapped.
public static class ColonyAuthoredLods
{
    const string Props = "Assets/Afrer_Seconds/05.Model/Props/";
    sealed class Rule
    {
        public string destination;
        public bool cargoOnly;
        public Rule(string path, bool cargoOnly)
        { destination = Props + path + ".fbx"; this.cargoOnly = cargoOnly; }
    }
    static readonly Dictionary<string,Rule> Choices = new Dictionary<string,Rule>(StringComparer.Ordinal)
    {
        {Props+"B3/BL_BS_SampleRack_1_LOD1.fbx", new Rule("B3/BL_BS_SampleRack_1_LOD2",true)},
        {Props+"B4/FL_BX_EquipmentCaseRack_LOD1.fbx", new Rule("B4/FL_BX_EquipmentCaseRack_LOD2",true)},
        {Props+"B3/BRL_BR_B3_LoadedTransferCart_LOD1.fbx", new Rule("B3/BRL_BR_B3_LoadedTransferCart_LOD2",true)},
        {Props+"B3/BL_BS_ServerRack_1_LOD1.fbx", new Rule("B3/BL_BS_ServerRack_1_LOD2",true)},
        {Props+"B3/BS_ServerRack_1.fbx", new Rule("B3/BL_BS_ServerRack_1_LOD1",false)},
        {Props+"B3/BS_ServerRack_2.fbx", new Rule("B3/BL_BS_ServerRack_2_LOD1",false)},
        {Props+"B4/BF_RecordRack.fbx", new Rule("B4/FL_BF_RecordRack_LOD1",false)},
        {Props+"B4/LB_RecordWorkstation.fbx", new Rule("B4/FL_LB_RecordWorkstation_LOD1",false)}
    };

    public static void Apply(Transform region) => Debug.Log(Scan(region,true));
    public static string Audit(Transform region) => Scan(region,false);

    sealed class Model
    {
        public Mesh mesh;
        public Material[] materials;
        public int triangles;
        public Matrix4x4 axes;

        public static Model Read(string path)
        {
            var asset=AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (!asset) return null;
            var filters=asset.GetComponentsInChildren<MeshFilter>(true);
            if(filters.Length!=1 || asset.GetComponentsInChildren<SkinnedMeshRenderer>(true).Length!=0) return null;
            var node=filters[0];
            var mesh=node.sharedMesh;
            if(!mesh || mesh.blendShapeCount!=0 || mesh.lodCount>1 ||
               !node.TryGetComponent<MeshRenderer>(out var renderer)) return null;
            var root=asset.transform;
            var axes=Matrix4x4.TRS(root.localPosition,root.localRotation,root.localScale)*root.worldToLocalMatrix*node.transform.localToWorldMatrix;
            return new Model{mesh=mesh,materials=renderer.sharedMaterials,triangles=Tris(mesh),axes=axes};
        }
    }

    static string Scan(Transform region,bool apply)
    {
        if(!region)throw new ArgumentNullException(nameof(region));
        var models=new Dictionary<string,Model>(StringComparer.Ordinal);
        var types=new SortedDictionary<string,int>(StringComparer.Ordinal);
        int count=0,rejected=0,keptLighter=0,untouched=0;
        long sourceTotal=0,resultTotal=0,changedSavings=0;
        foreach(var filter in region.GetComponentsInChildren<MeshFilter>(true))
        {
            int context=Context(filter.transform,region);
            if(context==0 || !filter.sharedMesh || !filter.TryGetComponent<MeshRenderer>(out var renderer))continue;
            var authored=PrefabUtility.GetCorrespondingObjectFromOriginalSource(filter);
            if(!authored || !authored.sharedMesh)continue;
            string path=AssetDatabase.GetAssetPath(authored.sharedMesh);
            if(!Choices.TryGetValue(path,out var rule) || (rule.cargoOnly&&context!=2))continue;
            if(renderer.additionalVertexStreams||renderer.enlightenVertexStream||renderer.isPartOfStaticBatch||
               filter.GetComponentInParent<Animator>(true)||filter.GetComponentInParent<Rigidbody>(true)||
               filter.GetComponentInParent<LODGroup>(true)){rejected++;continue;}
            if(!models.TryGetValue(path,out var src)) models.Add(path,src=Model.Read(path));
            if(!models.TryGetValue(rule.destination,out var dst))models.Add(rule.destination,dst=Model.Read(rule.destination));
            if(src==null || dst==null || src.mesh!=authored.sharedMesh ||
               !Compatible(src,dst,renderer,filter.transform)){rejected++;continue;}
            Mesh current=filter.sharedMesh;
            if(current!=dst.mesh)
            {
                int currentTris=Tris(current);
                if(currentTris<=dst.triangles){keptLighter++;continue;}
                // A manually assigned variant is not an authored source or a Colony-generated override.
                if(current!=src.mesh && !AssetDatabase.GetAssetPath(current).StartsWith(
                       "Assets/Afrer_Seconds/05.Model/Environment/Colony/PropMeshes/",StringComparison.Ordinal))
                {untouched++;continue;}
                if(!apply){untouched++;continue;}
                var colliders=filter.GetComponents<MeshCollider>();
                var original=Array.ConvertAll(colliders,c=>c.sharedMesh);
                filter.sharedMesh=dst.mesh;
                for(int i=0;i<colliders.Length;i++)if(colliders[i].sharedMesh!=original[i])
                {
                    filter.sharedMesh=current;
                    for(int k=0;k<colliders.Length;k++)colliders[k].sharedMesh=original[k];
                    throw new InvalidOperationException("Existing collision mesh changed during LOD assignment: "+filter.name);
                }
                PrefabUtility.RecordPrefabInstancePropertyModifications(filter);
                EditorUtility.SetDirty(filter);
                changedSavings+=currentTris-dst.triangles;
            }
            count++;sourceTotal+=src.triangles;resultTotal+=dst.triangles;
            types.TryGetValue(dst.mesh.name,out int n);types[dst.mesh.name]=n+1;
        }
        return $"Colony authored LOD / {region.name}: {count} verified placements, {sourceTotal} -> {resultTotal} original/LOD triangles, "+
               $"{changedSavings} additional triangles removed this pass, {keptLighter} lighter meshes kept, {rejected} incompatible, {untouched} other or pending. "+
               string.Join(", ",types.Select(p=>p.Key+"="+p.Value));
    }

    // Existing category roots are produced by ColonyCargo and ColonyDressing. Close inspection
    // stations, item prefabs, trays, partitions and the main room furnishings remain as authored.
    static int Context(Transform node,Transform region)
    {
        for(var t=node;t && t!=region;t=t.parent)
        {
            if(t.name=="Cargo lay-bys")return 2;
            if(t.name=="Perimeter work bays" || t.name=="Work islands" || t.name=="Work clusters")return 1;
        }
        return 0;
    }

    static bool Compatible(Model a,Model b,MeshRenderer live,Transform transform)
    {
        if(b.triangles<=0 || b.triangles>=a.triangles || b.mesh.subMeshCount!=a.mesh.subMeshCount ||
           a.materials.Length!=a.mesh.subMeshCount || !a.materials.SequenceEqual(b.materials) ||
           !a.materials.SequenceEqual(live.sharedMaterials) || a.materials.Any(m=>!m || !AssetDatabase.Contains(m)))return false;
        // Equality of persistent Material references requires both GUID and local fileID, in slot order.
        for(int i=0;i<a.mesh.subMeshCount;i++)
            if(a.mesh.GetTopology(i)!=MeshTopology.Triangles || b.mesh.GetTopology(i)!=MeshTopology.Triangles ||
               (a.mesh.GetIndexCount(i,0)>0 && b.mesh.GetIndexCount(i,0)==0))return false;
        foreach(var attr in SurfaceAttributes)
            if(a.mesh.HasVertexAttribute(attr)!=b.mesh.HasVertexAttribute(attr))return false;
        if(!b.mesh.HasVertexAttribute(VertexAttribute.Normal)||!b.mesh.HasVertexAttribute(VertexAttribute.TexCoord0))return false;
        for(int i=0;i<16;i++)
            if(Mathf.Abs(a.axes[i]-b.axes[i])>.00015f*Mathf.Max(1f,Mathf.Abs(a.axes[i])))return false;
        var before=a.mesh.bounds;var after=b.mesh.bounds;
        float localTolerance=Mathf.Max(.00002f,before.size.magnitude*.003f);
        if((before.min-after.min).magnitude>localTolerance||(before.max-after.max).magnitude>localTolerance)return false;
        var worldA=WorldBounds(before,transform);var worldB=WorldBounds(after,transform);
        float tolerance=Mathf.Max(.0002f,Mathf.Min(.012f,worldA.size.magnitude*.003f));
        return (worldA.min-worldB.min).magnitude<=tolerance && (worldA.max-worldB.max).magnitude<=tolerance;
    }

    static readonly VertexAttribute[] SurfaceAttributes={VertexAttribute.Normal,VertexAttribute.Tangent,
        VertexAttribute.Color,VertexAttribute.TexCoord0,VertexAttribute.TexCoord1,VertexAttribute.TexCoord2,
        VertexAttribute.TexCoord3,VertexAttribute.TexCoord4,VertexAttribute.TexCoord5,VertexAttribute.TexCoord6,VertexAttribute.TexCoord7};
    static Bounds WorldBounds(Bounds b,Transform t)
    {
        var bounds=new Bounds(t.TransformPoint(b.center),Vector3.zero);
        for(int i=0;i<8;i++) bounds.Encapsulate(t.TransformPoint(b.center+Vector3.Scale(b.extents,
            new Vector3((i&1)==0?-1:1,(i&2)==0?-1:1,(i&4)==0?-1:1))));
        return bounds;
    }
    static int Tris(Mesh m)
    {
        int n=0;for(int i=0;i<m.subMeshCount;i++)n+=(int)m.GetIndexCount(i,0)/3;return n;
    }
}
