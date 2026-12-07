using System;
using System.Collections.Generic;
using Unity.Collections;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

// Editor-only render geometry for the six Colony stages. Physics and imported source files retain their original meshes.
public static class ColonyMeshOptimization
{
    const string Library = "Assets/Afrer_Seconds/05.Model/";
    const string Parent = Library + "Environment/Colony";
    const string Output = Parent + "/PropMeshes";
    const string Revision = "ColonyPropMeshV2_";
    const string LocalRevision = "ColonyPropMeshV4_";
    const string FlatRevision = "ColonyPropFlatV1_";
    static readonly Dictionary<string,string> unchanged=new Dictionary<string,string>();
    const int MinimumTriangles = 900;
    const MeshUpdateFlags BufferFlags = MeshUpdateFlags.DontRecalculateBounds | MeshUpdateFlags.DontValidateIndices;

    // Support distances in the principal and diagonal directions detect changing exterior extents per material.
    static readonly Vector3[] Axes = {
        Vector3.right, Vector3.up, Vector3.forward,
        new Vector3(1,1,0).normalized, new Vector3(1,-1,0).normalized,
        new Vector3(1,0,1).normalized, new Vector3(1,0,-1).normalized,
        new Vector3(0,1,1).normalized, new Vector3(0,1,-1).normalized,
        new Vector3(1,1,1).normalized, new Vector3(-1,1,1).normalized,
        new Vector3(1,-1,1).normalized, new Vector3(1,1,-1).normalized
    };

    public static void Apply(Transform sceneRoot)
    {
        if (!sceneRoot) throw new ArgumentNullException(nameof(sceneRoot));
        var cache = new Dictionary<(Mesh,string), Mesh>();
        var materialEligibility=new Dictionary<Material,bool>();
        long before = 0, after = 0;
        int placements = 0;
        foreach (var filter in sceneRoot.GetComponentsInChildren<MeshFilter>(true))
        {
            if (!filter.TryGetComponent<MeshRenderer>(out var renderer) || !filter.sharedMesh ||
                renderer.additionalVertexStreams || renderer.enlightenVertexStream) continue;
            var source = filter.sharedMesh;
            string sourcePath = AssetDatabase.GetAssetPath(source);
            if (sourcePath.StartsWith(Output + "/", StringComparison.Ordinal))
            {
                var authored = PrefabUtility.GetCorrespondingObjectFromSource(filter);
                if (!authored || !authored.sharedMesh) continue;
                source = authored.sharedMesh;
                sourcePath = AssetDatabase.GetAssetPath(source);
            }
            else if (sourcePath.EndsWith(".fbx", StringComparison.OrdinalIgnoreCase))
            {
                var original = PrefabUtility.GetCorrespondingObjectFromOriginalSource(filter);
                if (original && original.sharedMesh && original.sharedMesh != source) continue;
            }
            if (!sourcePath.EndsWith(".fbx", StringComparison.OrdinalIgnoreCase) ||
                !(sourcePath.StartsWith(Library + "Props/", StringComparison.Ordinal) ||
                  sourcePath.StartsWith(Library + "Environment/", StringComparison.Ordinal))) continue;
            if (filter.GetComponentInParent<Rigidbody>(true) || filter.GetComponentInParent<Animator>(true)) continue;
            string mask=SolidMask(renderer,source.subMeshCount,materialEligibility);
            if (!cache.TryGetValue((source,""), out var baked))
            {
                baked = FindOrBake(source, sourcePath,"",null);
                cache.Add((source,""), baked);
            }
            if(mask.Length>0)
            {
                if(!cache.TryGetValue((source,mask),out var variant))
                {
                    variant=FindOrBake(source,sourcePath,mask,baked);
                    cache.Add((source,mask),variant);
                }
                baked=variant;
            }
            if (!baked && filter.sharedMesh==source) continue;
            if (!baked) baked=source;
            if (filter.sharedMesh != baked)
            {
                filter.sharedMesh = baked;
                if (PrefabUtility.IsPartOfPrefabInstance(filter)) PrefabUtility.RecordPrefabInstancePropertyModifications(filter);
                EditorUtility.SetDirty(filter);
            }
            before += Triangles(source);
            after += Triangles(baked);
            placements++;
        }
        Debug.Log($"Colony render mesh bake / {sceneRoot.name}: {placements} placements, {before:N0} -> {after:N0} static prop triangles ({before-after:N0} saved).");
    }

    static int Triangles(Mesh mesh)
    {
        int count = 0;
        for (int i = 0; i < mesh.subMeshCount; i++) count += (int)mesh.GetIndexCount(i, 0) / 3;
        return count;
    }

    static string SolidMask(MeshRenderer renderer,int count,Dictionary<Material,bool> known)
    {
        // Baked lighting and property blocks also sample UV space independently of the material's own slots.
        if(renderer.HasPropertyBlock() || (renderer.lightmapIndex>=0&&renderer.lightmapIndex<65534) ||
           (renderer.realtimeLightmapIndex>=0&&renderer.realtimeLightmapIndex<65534))return "";
        var mats=renderer.sharedMaterials;if(mats.Length!=count)return "";
        var bits=new char[count];bool any=false;
        for(int i=0;i<count;i++)
        {
            var m=mats[i];bool solid=false;
            if(m&&m.shader&&!known.TryGetValue(m,out solid))
            {
                string shader=m.shader.name;
                solid=shader=="Universal Render Pipeline/Lit"||shader=="Universal Render Pipeline/Simple Lit"||shader=="Universal Render Pipeline/Unlit";
                if(solid)foreach(int property in m.GetTexturePropertyNameIDs())if(m.GetTexture(property)){solid=false;break;}
                known.Add(m,solid);
            }
            bits[i]=solid?'1':'0';any|=solid;
        }
        return any?new string(bits):"";
    }

    static Mesh FindOrBake(Mesh source, string sourcePath,string mask,Mesh strict)
    {
        if (source.blendShapeCount != 0 || source.lodCount > 1 || Triangles(source) < MinimumTriangles) return null;
        for (int i = 0; i < source.subMeshCount; i++)
            if (source.GetTopology(i) != MeshTopology.Triangles) return null;
        if (!AssetDatabase.TryGetGUIDAndLocalFileIdentifier(source, out string guid, out long id)) return null;
        string folder=mask.Length==0?Output:Output+"/Flat-"+(mask.Length<=28?mask:Hash128.Compute(mask).ToString());
        string path = $"{folder}/{guid}_{id}.asset";
        string hash=AssetDatabase.GetAssetDependencyHash(sourcePath).ToString();
        string stamp=(mask.Length==0?LocalRevision:FlatRevision)+hash;
        var existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
        if(existing)
        {
            var labels=AssetDatabase.GetLabels(existing);
            if(Array.IndexOf(labels,stamp)>=0 || (mask.Length==0 && Array.IndexOf(labels,Revision+hash)>=0)) return existing;
        }
        if(unchanged.TryGetValue(path,out var previous)&&previous==stamp)return strict;

        Mesh compact = Bake(source,mask);
        if (!compact || (strict && Triangles(compact)>=Triangles(strict)))
        {if(compact)Object.DestroyImmediate(compact);unchanged[path]=stamp;return strict;}
        compact.name = source.name + "_Colony";
        if (existing)
        {
            EditorUtility.CopySerialized(compact, existing);
            Object.DestroyImmediate(compact);
            EditorUtility.SetDirty(existing);
        }
        else
        {
            if (!AssetDatabase.IsValidFolder(Output)) AssetDatabase.CreateFolder(Parent, "PropMeshes");
            if (!AssetDatabase.IsValidFolder(folder))AssetDatabase.CreateFolder(Output,folder.Substring(Output.Length+1));
            AssetDatabase.CreateAsset(compact, path);
            existing = compact;
        }
        AssetDatabase.SetLabels(existing, new[] { stamp });
        AssetDatabase.SaveAssetIfDirty(existing);
        return existing;
    }

    static Mesh Bake(Mesh source,string mask)
    {
        var work = new Mesh();
        try
        {
            // Editor snapshot also supports FBXs imported without Read/Write.
            using (var input = MeshUtility.AcquireReadOnlyMeshData(source))
            {
                var data = input[0];
                work.SetVertexBufferParams(source.vertexCount, source.GetVertexAttributes());
                for (int stream = 0; stream < data.vertexBufferCount; stream++)
                {
                    var bytes = data.GetVertexData<byte>(stream);
                    work.SetVertexBufferData(bytes, 0, 0, bytes.Length, stream, BufferFlags);
                }
                // Flatten FBX submesh base vertices to absolute indices for the native simplifier.
                work.indexFormat = source.vertexCount > ushort.MaxValue ? IndexFormat.UInt32 : source.indexFormat;
                work.subMeshCount = source.subMeshCount;
                for (int s = 0; s < source.subMeshCount; s++)
                {
                    var part = data.GetSubMesh(s);
                    using var indices = new NativeArray<int>(part.indexCount, Allocator.Temp);
                    data.GetIndices(indices, s, true);
                    work.SetIndices(indices, MeshTopology.Triangles, s, true);
                }
                work.bounds = source.bounds;
            }
            MeshLodUtility.GenerateMeshLods(work, 2);
            var positions = work.vertices;
            var uv = work.uv;
            var normals=work.normals;
            var selected = new int[work.subMeshCount][];
            int before = 0, after = 0;
            for (int s = 0; s < selected.Length; s++)
            {
                var original = work.GetIndices(s, 0, true);
                var best = original;
                if (original.Length >= 3 * 96)
                {
                    var originalHull = Extents(positions, original);
                    var originalSurface = SurfaceAreas(positions, uv, original);
                    var materialVertices = new HashSet<int>(original);
                    // A modest reduction for small components; two steps for expensive surfaces.
                    int last = Mathf.Min(work.lodCount - 1, original.Length >= 3 * 2400 ? 2 : 1);
                    for (int lod = last; lod > 0; lod--)
                    {
                        var candidate = work.GetIndices(s, lod, true);
                        if (candidate.Length < 3 * 24 || candidate.Length >= original.Length) continue;
                        if (Array.Exists(candidate, index => !materialVertices.Contains(index))) continue;
                        if (!PreservesHull(originalHull, Extents(positions, candidate))) continue;
                        var surface = SurfaceAreas(positions, uv, candidate);
                        float uvAllowance = (originalSurface.y + originalSurface.z) * .08f + 1e-8f;
                        if(Mathf.Abs(surface.x-originalSurface.x)>originalSurface.x*.06f+1e-8f)continue;
                        bool uvChanged=Mathf.Abs(surface.y-originalSurface.y)>uvAllowance||Mathf.Abs(surface.z-originalSurface.z)>uvAllowance;
                        if(uvChanged && (mask.Length==0||mask[s]!='1'||lod!=1||!SameSurfaceTopology(positions,normals,original,candidate)))continue;
                        best = candidate;
                        break;
                    }
                }
                selected[s] = best;
                before += original.Length;
                after += best.Length;
            }
            bool secondaryUV=false;
            for(int ch=1;ch<8;ch++)secondaryUV|=work.HasVertexAttribute((VertexAttribute)((int)VertexAttribute.TexCoord0+ch));
            if((mask.Length>0||after>=before*.92f) && (!work.HasVertexAttribute(VertexAttribute.TexCoord0)||work.GetVertexAttributeDimension(VertexAttribute.TexCoord0)<=2) &&
               !secondaryUV && !work.HasVertexAttribute(VertexAttribute.BlendWeight))
            {
                var local=new LocalReduction(positions,uv,normals,work.tangents,work.colors32,source.bounds.size.magnitude);
                var original=new int[selected.Length][];
                for(int s=0;s<selected.Length;s++)original[s]=work.GetIndices(s,0,true);
                local.LockMaterialSeams(original);
                for(int s=0;s<selected.Length;s++)
                {
                    if(selected[s].Length!=original[s].Length || original[s].Length<3*96)continue;
                    bool solid=mask.Length>0&&mask[s]=='1';
                    var candidate=local.Reduce(original[s],solid);
                    if(candidate.Length==original[s].Length || !PreservesHull(Extents(positions,original[s]),Extents(positions,candidate)))continue;
                    var a=SurfaceAreas(positions,uv,original[s]);var b=SurfaceAreas(positions,uv,candidate);
                    float tex=(a.y+a.z)*.08f+1e-8f;
                    if(Mathf.Abs(a.x-b.x)>a.x*.06f+1e-8f || (!solid&&(Mathf.Abs(a.y-b.y)>tex||Mathf.Abs(a.z-b.z)>tex)))continue;
                    after-=selected[s].Length-candidate.Length;selected[s]=candidate;
                }
            }
            if (after >= before * .92f) return null;
            return Compact(work, selected, source.bounds);
        }
        finally { Object.DestroyImmediate(work); }
    }

    // Without texture coverage as a diagnostic, check the shell itself: preserve all open and
    // nonmanifold boundaries, keep every connected component and its Euler characteristic.
    sealed class SurfaceGraph
    {
        public readonly Dictionary<long,(int count,int winding)> edges=new Dictionary<long,(int,int)>();
        public readonly HashSet<long> creases=new HashSet<long>();
        public readonly Dictionary<int,List<int>> faces=new Dictionary<int,List<int>>();
        public readonly Dictionary<int,int> euler=new Dictionary<int,int>();
        readonly int[] parent;
        public int Root(int a)
        {
            while(parent[a]!=a){parent[a]=parent[parent[a]];a=parent[a];}
            return a;
        }
        public SurfaceGraph(int[] ids,int count,int[] triangles,Vector3[] normals)
        {
            parent=new int[count];for(int i=0;i<count;i++)parent[i]=i;
            var used=new HashSet<int>();
            var corners=new Dictionary<long,(int lo,int hi)>();
            for(int k=0;k<triangles.Length;k+=3)
            {
                for(int j=0;j<3;j++)
                {
                    int va=triangles[k+j],vb=triangles[k+(j+1)%3];
                    int a=ids[va],b=ids[vb];used.Add(a);
                    parent[Root(a)]=Root(b);
                    long key=((long)Math.Min(a,b)<<32)|(uint)Math.Max(a,b);
                    edges.TryGetValue(key,out var edge);edges[key]=(edge.count+1,edge.winding+(a<b?1:-1));
                    if(normals.Length!=ids.Length)continue;
                    if(a>b)(va,vb)=(vb,va);
                    if(!corners.TryGetValue(key,out var first))corners.Add(key,(va,vb));
                    else if(Vector3.Dot(normals[first.lo],normals[va])<.866f||Vector3.Dot(normals[first.hi],normals[vb])<.866f)creases.Add(key);
                }
            }
            foreach(int i in used){int root=Root(i);euler.TryGetValue(root,out int value);euler[root]=value+1;}
            foreach(long edge in edges.Keys)euler[Root((int)(edge>>32))]--;
            for(int i=0;i<triangles.Length;i+=3)
            {
                int root=Root(ids[triangles[i]]);euler[root]++;
                if(!faces.TryGetValue(root,out var group))faces.Add(root,group=new List<int>());
                group.Add(triangles[i]);group.Add(triangles[i+1]);group.Add(triangles[i+2]);
            }
        }
        public bool IncludesBorders(SurfaceGraph other)
        {
            foreach(var edge in edges)
                if((edge.Value.count!=2||edge.Value.winding!=0) &&
                   (!other.edges.TryGetValue(edge.Key,out var found)||found!=edge.Value))return false;
            return true;
        }
    }
    static bool SameSurfaceTopology(Vector3[] positions,Vector3[] normals,int[] original,int[] candidate)
    {
        var weld=new Dictionary<Vector3,int>();var ids=new int[positions.Length];
        foreach(int i in original)
        {if(!weld.TryGetValue(positions[i],out int id))weld.Add(positions[i],id=weld.Count);ids[i]=id;}
        var before=new SurfaceGraph(ids,weld.Count,original,normals);var after=new SurfaceGraph(ids,weld.Count,candidate,normals);
        if(before.faces.Count!=after.faces.Count||!before.IncludesBorders(after)||!after.IncludesBorders(before)||!before.creases.SetEquals(after.creases))return false;
        var covered=new HashSet<int>();
        foreach(var pair in after.faces)
        {
            int root=before.Root(ids[pair.Value[0]]);
            if(!covered.Add(root)||before.euler[root]!=after.euler[pair.Key])return false;
            foreach(int i in pair.Value)if(before.Root(ids[i])!=root)return false;
            var a=before.faces[root].ToArray();var b=pair.Value.ToArray();
            if(!PreservesHull(Extents(positions,a),Extents(positions,b)))return false;
        }
        return true;
    }

    // Imported bevels often duplicate each face corner. Operate on positions to check a closed
    // geometric one-ring, but keep the actual material/UV/normal corner separately for each face.
    sealed class LocalReduction
    {
        readonly Vector3[] p,n;
        readonly Vector2[] uv;
        readonly Vector4[] tangents;
        readonly Color32[] colors;
        readonly int[] group,material;
        readonly float maxError;
        public LocalReduction(Vector3[] p,Vector2[] uv,Vector3[] n,Vector4[] tangents,Color32[] colors,float diagonal)
        {
            this.p=p;this.uv=uv;this.n=n;this.tangents=tangents;this.colors=colors;
            maxError=Mathf.Max(1e-6f,diagonal*.0015f);
            var ids=new Dictionary<Vector3,int>();group=new int[p.Length];
            for(int i=0;i<p.Length;i++)
            {if(!ids.TryGetValue(p[i],out int id))ids.Add(p[i],id=ids.Count);group[i]=id;}
            material=new int[ids.Count];Array.Fill(material,-1);
        }
        public void LockMaterialSeams(int[][] all)
        {
            for(int s=0;s<all.Length;s++)foreach(int i in all[s])
            {int id=group[i];if(material[id]==-1)material[id]=s;else if(material[id]!=s)material[id]=-2;}
        }
        bool requireUv;
        public int[] Reduce(int[] original,bool solid)
        {
            requireUv=!solid;
            var triangles=original;
            for(int pass=0;pass<4;pass++)
            {
                var next=Pass(triangles);
                if(next.Length==triangles.Length)break;
                triangles=next;
                if(triangles.Length<original.Length*.68f)break;
            }
            return triangles;
        }
        int[] Pass(int[] triangles)
        {
            var incident=new List<int>[material.Length];
            for(int i=0;i<triangles.Length;i++)
            {
                int g=group[triangles[i]];
                (incident[g]??=new List<int>(6)).Add(i);
            }
            var locked=new bool[material.Length];
            var manifold=new bool[material.Length];
            var spokes=new Dictionary<int,int>(12);
            for(int g=0;g<incident.Length;g++)
            {
                var fan=incident[g];if(fan==null||fan.Count<3||fan.Count>20||material[g]<0)continue;
                spokes.Clear();bool valid=true;
                foreach(int at in fan)
                {
                    int b=group[triangles[Next(at)]],c=group[triangles[Next(Next(at))]];
                    if(b==g||c==g||b==c||spokes.ContainsKey(b)){valid=false;break;}
                    spokes.Add(b,c);
                }
                if(!valid)continue;
                int first=group[triangles[Next(fan[0])]],current=first,visits=0;
                do{if(!spokes.TryGetValue(current,out current))break;visits++;}while(current!=first&&visits<fan.Count);
                manifold[g]=current==first&&visits==fan.Count;
            }
            var removed=new bool[triangles.Length/3];
            int[] edited=null;
            var boundary=new Dictionary<int,int>(12);
            var remap=new int[20];
            for(int g=0;g<incident.Length;g++)
            {
                var fan=incident[g];
                if(locked[g]||!manifold[g]||fan.Count<4)continue;
                boundary.Clear();
                foreach(int corner in fan)
                {
                    int b=group[triangles[Next(corner)]],c=group[triangles[Next(Next(corner))]];
                    boundary.TryGetValue(b,out int k);boundary[b]=k+1;
                    boundary.TryGetValue(c,out k);boundary[c]=k+1;
                }
                bool closed=true;
                foreach(var item in boundary)if(item.Value!=2||locked[item.Key]||item.Key==g){closed=false;break;}
                if(!closed)continue;
                int target=-1;
                foreach(int corner in fan)
                {
                    int neighbor=group[triangles[Next(corner)]];
                    if(!manifold[neighbor] || !CanCollapse(triangles,g,neighbor,fan,incident[neighbor],boundary,remap))continue;
                    target=neighbor;break;
                }
                if(target<0)continue;
                edited??=(int[])triangles.Clone();
                for(int j=0;j<fan.Count;j++)
                {
                    int at=fan[j];if(remap[j]<0)removed[at/3]=true;else edited[at]=remap[j];
                }
                locked[g]=locked[target]=true;foreach(int neighbor in boundary.Keys)locked[neighbor]=true;
            }
            if(edited==null)return triangles;
            var kept=new List<int>(edited.Length);
            for(int i=0;i<edited.Length;i+=3)
                if(!removed[i/3]){kept.Add(edited[i]);kept.Add(edited[i+1]);kept.Add(edited[i+2]);}
            return kept.ToArray();
        }
        static int Next(int i)=>i%3==2?i-2:i+1;
        static float Signed(Vector2 b,Vector2 c)=>b.x*c.y-b.y*c.x;
        static void AddUv(ref Vector2 totals,float area)
        {if(area>=0)totals.x+=area;else totals.y-=area;}

        bool ChartContinues(int[] t,List<int> fan,int center,int outer,int skip,int forbidden)
        {
            foreach(int k in fan)
            {
                if(k/3==skip/3)continue;
                int b=t[Next(k)],c=t[Next(Next(k))];
                if(group[b]==forbidden||group[c]==forbidden)continue;
                int far=group[b]==group[outer]?b:group[c]==group[outer]?c:-1;
                if(far>=0 && (uv[t[k]]-uv[center]).sqrMagnitude<1e-10f && (uv[far]-uv[outer]).sqrMagnitude<1e-10f)return true;
            }
            return false;
        }

        bool CanCollapse(int[] t,int source,int dest,List<int> fan,List<int> target,
                         Dictionary<int,int> neighbors,int[] replacement)
        {
            // The two edge-adjacent triangles must be the entire intersection of the vertex links.
            // This prevents a pinch, duplicate face, or disappearance of a closed component.
            int commonA=-1,commonB=-1,vanish=0;
            foreach(int k in target)
            {
                int b=group[t[Next(k)]],c=group[t[Next(Next(k))]];
                if(b==source||c==source)
                {int o=b==source?c:b;if(vanish++==0)commonA=o;else commonB=o;}
            }
            if(vanish!=2||commonA==commonB)return false;
            foreach(int k in target)
            {
                int b=group[t[Next(k)]],c=group[t[Next(Next(k))]];
                if((b!=commonA&&b!=commonB&&neighbors.ContainsKey(b))||
                   (c!=commonA&&c!=commonB&&neighbors.ContainsKey(c)))return false;
            }
            bool textured=requireUv&&uv.Length==p.Length;
            Vector2 oldUV=default,newUV=default;float before=0,after=0;
            var goal=p[t[target[0]]];
            for(int i=0;i<fan.Count;i++)
            {
                int k=fan[i],a=t[k],b=t[Next(k)],c=t[Next(Next(k))];
                var ab=p[b]-p[a];var ac=p[c]-p[a];var delta=goal-p[a];
                var normal=Vector3.Cross(ab,ac);float area=normal.magnitude;
                if(area<1e-13f||Mathf.Abs(Vector3.Dot(delta,normal))>maxError*area)return false;
                before+=area;
                float oldSigned=textured?Signed(uv[b]-uv[a],uv[c]-uv[a]):0;
                AddUv(ref oldUV,oldSigned);
                if(group[b]==dest||group[c]==dest)
                {
                    int end=group[b]==dest?b:c,outer=end==b?c:b;
                    if(textured && Mathf.Abs(oldSigned)>1e-10f &&
                       !ChartContinues(t,fan,a,outer,k,dest) && !ChartContinues(t,target,end,outer,k,source))return false;
                    replacement[i]=-1;continue;
                }
                var revised=Vector3.Cross(p[b]-goal,p[c]-goal);float altered=revised.magnitude;
                if(altered<area*.025f || Vector3.Dot(normal,revised)<area*altered*.957f)return false;
                after+=altered;
                Vector2 desired=default;
                if(textured)
                {
                    float x=Vector3.Dot(Vector3.Cross(delta,ac),normal)/normal.sqrMagnitude;
                    float y=Vector3.Dot(Vector3.Cross(ab,delta),normal)/normal.sqrMagnitude;
                    desired=uv[a]+(uv[b]-uv[a])*x+(uv[c]-uv[a])*y;
                }
                int chosen=-1;float error=float.PositiveInfinity;
                foreach(int other in target)
                {
                    int v=t[other];
                    if(n.Length==p.Length && Vector3.Dot(n[a],n[v])<.955f)continue;
                    if(tangents.Length==p.Length && (tangents[a].w*tangents[v].w<0 ||
                        Vector3.Dot((Vector3)tangents[a],(Vector3)tangents[v])<.94f))continue;
                    if(colors.Length==p.Length&&!colors[a].Equals(colors[v]))continue;
                    float difference=textured?(uv[v]-desired).sqrMagnitude:0;
                    if(difference<error){error=difference;chosen=v;}
                }
                if(chosen<0 || error>.0015f*.0015f)return false;
                replacement[i]=chosen;
                if(textured)
                {
                    float revisedUV=Signed(uv[b]-uv[chosen],uv[c]-uv[chosen]);
                    if(oldSigned*revisedUV< -1e-15f)return false;
                    AddUv(ref newUV,revisedUV);
                }
            }
            float tolerance=(oldUV.x+oldUV.y)*.05f+1e-10f;
            return Mathf.Abs(before-after)<=before*.035f+1e-11f &&
                   Mathf.Abs(oldUV.x-newUV.x)<=tolerance && Mathf.Abs(oldUV.y-newUV.y)<=tolerance;
        }
    }

    static Vector2[] Extents(Vector3[] positions, int[] indices)
    {
        var minMax = new Vector2[Axes.Length];
        for (int axis = 0; axis < Axes.Length; axis++)
        {
            float low = float.PositiveInfinity, high = float.NegativeInfinity;
            var direction = Axes[axis];
            foreach (int index in indices)
            {
                float p = Vector3.Dot(positions[index], direction);
                if (p < low) low = p;
                if (p > high) high = p;
            }
            minMax[axis] = new Vector2(low, high);
        }
        return minMax;
    }

    static bool PreservesHull(Vector2[] original, Vector2[] candidate)
    {
        for (int i = 0; i < original.Length; i++)
        {
            float tolerance = Mathf.Max(.00001f, (original[i].y - original[i].x) * .012f);
            if (Mathf.Abs(original[i].x - candidate[i].x) > tolerance ||
                Mathf.Abs(original[i].y - candidate[i].y) > tolerance) return false;
        }
        return true;
    }

    // Reject losing a substantial surface or stretching an atlas island across empty UV space.
    // Count the two UV orientations separately so mirrored charts cannot cancel each other.
    static Vector3 SurfaceAreas(Vector3[] positions, Vector2[] uv, int[] indices)
    {
        double area = 0, positive = 0, mirrored = 0;
        bool textured = uv.Length == positions.Length;
        for (int i = 0; i < indices.Length; i += 3)
        {
            int a = indices[i], b = indices[i+1], c = indices[i+2];
            area += Vector3.Cross(positions[b] - positions[a], positions[c] - positions[a]).magnitude;
            if (!textured) continue;
            var e = uv[b] - uv[a];
            var f = uv[c] - uv[a];
            double signed = e.x * f.y - e.y * f.x;
            if (signed >= 0) positive += signed;
            else mirrored -= signed;
        }
        return new Vector3((float)area, (float)positive, (float)mirrored);
    }

    static Mesh Compact(Mesh work, int[][] submeshes, Bounds originalBounds)
    {
        var oldToNew = new int[work.vertexCount];
        Array.Fill(oldToNew, -1);
        var used = new List<int>(work.vertexCount);
        foreach (var indices in submeshes)
            for (int j = 0; j < indices.Length; j++)
            {
                int old = indices[j];
                if (oldToNew[old] < 0) { oldToNew[old] = used.Count; used.Add(old); }
                indices[j] = oldToNew[old];
            }
        var output = new Mesh { indexFormat = used.Count > ushort.MaxValue ? IndexFormat.UInt32 : IndexFormat.UInt16 };
        output.SetVertexBufferParams(used.Count, work.GetVertexAttributes());
        using (var input = MeshUtility.AcquireReadOnlyMeshData(work))
        {
            var data = input[0];
            for (int stream = 0; stream < data.vertexBufferCount; stream++)
            {
                var bytes = data.GetVertexData<byte>(stream).ToArray();
                int stride = work.GetVertexBufferStride(stream);
                var compact = new byte[stride * used.Count];
                for (int j = 0; j < used.Count; j++)
                    Buffer.BlockCopy(bytes, used[j] * stride, compact, j * stride, stride);
                output.SetVertexBufferData(compact, 0, 0, compact.Length, stream, BufferFlags);
            }
        }
        output.subMeshCount = submeshes.Length;
        for (int s = 0; s < submeshes.Length; s++) output.SetIndices(submeshes[s], MeshTopology.Triangles, s, true);
        output.bounds = originalBounds;
        return output;
    }
}
