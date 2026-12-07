using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

[Serializable] public class ColonyPlan { public ColonyRoom[] rooms; public ColonyLink[] links; }
[Serializable] public class ColonyRoom { public string id, name; public int sector; public Vector3 pos; public float rx, rz; public string profile; public Vector2[] outline; public ColonyFixture[] fixtures; public ColonyDoor[] doors; }
[Serializable] public class ColonyFixture { public string kind, label; public Vector3 pos; public float yaw; }
[Serializable] public class ColonyDoor { public string to; public Vector3 at, direction; public float half; }
[Serializable] public class ColonyLink { public string a, b; public int sector; public float half; public Vector3[] points; }

public static class ColonyShell
{
    public const string MeshDir = "Assets/Afrer_Seconds/05.Model/Environment/Colony/Architecture";
    const string Library = "Assets/Afrer_Seconds/05.Model/Environment/Common/";
    static readonly Color[] LightTones = {
        new Color(1f,.84f,.65f), new Color(.78f,.91f,1f), new Color(1f,.82f,.65f),
        new Color(.78f,.94f,1f), new Color(1f,.76f,.50f), Color.white };
    static readonly string[] Wall = { "concrete", "tile", "paint", "wallsteel", "concrete", "wallsteel" };
    static readonly string[] Stripe = { "orange", "teal", "brass", "teal", "orange", "rust" };

    // Surface islands have metre-scaled UVs. Construction joints also break up the dome silhouette.
    sealed class Skin
    {
        readonly List<Vector3> v = new List<Vector3>();
        readonly List<Vector2> uv = new List<Vector2>();
        readonly List<int>[] indices = {new List<int>(), new List<int>(), new List<int>(), new List<int>(), new List<int>()};

        void Vertex(int mat,Vector3 p,Vector3 towards)
        {
            v.Add(p);
            if(mat==0) uv.Add(new Vector2(p.x,p.z)*.33f);
            else if(Mathf.Abs(towards.normalized.y)<.6f) uv.Add(new Vector2(Mathf.Abs(towards.x)>Mathf.Abs(towards.z)?p.z:p.x,p.y)*.45f);
            else uv.Add(new Vector2(p.x,p.z)*.42f);
        }

        void Index(int mat,int a,int b,int c,Vector3 towards)
        {
            var normal=Vector3.Cross(v[b]-v[a],v[c]-v[a]);
            if(normal.sqrMagnitude<1e-14f)return;
            if(Vector3.Dot(normal,towards)<0)(b,c)=(c,b);
            indices[mat].Add(a); indices[mat].Add(b); indices[mat].Add(c);
        }

        public void Tri(int mat,Vector3 a,Vector3 b,Vector3 c,Vector3 towards)
        {
            int k=v.Count; Vertex(mat,a,towards); Vertex(mat,b,towards); Vertex(mat,c,towards); Index(mat,k,k+1,k+2,towards);
        }

        public void Face(int mat,Vector3 a,Vector3 b,Vector3 c,Vector3 d,Vector3 towards)
        {
            int k=v.Count; Vertex(mat,a,towards); Vertex(mat,b,towards); Vertex(mat,c,towards); Vertex(mat,d,towards);
            Index(mat,k,k+1,k+2,towards); Index(mat,k,k+2,k+3,towards);
        }

        public void Bar(Vector3 start, Vector3 end, float width, float depth, int mat)
        {
            Vector3 along=(end-start).normalized;
            Vector3 across=Vector3.Cross(along,Mathf.Abs(along.y)>.95f ? Vector3.forward : Vector3.up).normalized*width*.5f;
            Vector3 n=Vector3.Cross(along,across).normalized*depth*.5f;
            Vector3[] q={across+n,-across+n,-across-n,across-n};
            for(int i=0;i<4;i++) Face(mat,start+q[i],start+q[(i+1)%4],end+q[(i+1)%4],end+q[i],q[i]+q[(i+1)%4]);
            Face(mat,start+q[0],start+q[1],start+q[2],start+q[3],-along);
            Face(mat,end+q[0],end+q[1],end+q[2],end+q[3],along);
        }

        public void Save(Transform t,string id,int sector)
        {
            var mesh=new Mesh {name=id, indexFormat=v.Count>65535?IndexFormat.UInt32:IndexFormat.UInt16};
            mesh.SetVertices(v); mesh.SetUVs(0,uv); mesh.subMeshCount=indices.Length;
            for(int i=0;i<indices.Length;i++) mesh.SetTriangles(indices[i],i);
            mesh.RecalculateNormals(); mesh.RecalculateTangents(); mesh.RecalculateBounds();
            string path=MeshDir+"/"+id+".asset"; var old=AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if(old){EditorUtility.CopySerialized(mesh,old);UnityEngine.Object.DestroyImmediate(mesh);mesh=old;EditorUtility.SetDirty(mesh);}
            else AssetDatabase.CreateAsset(mesh,path);
            t.gameObject.AddComponent<MeshFilter>().sharedMesh=mesh;
            var r=t.gameObject.AddComponent<MeshRenderer>();
            r.sharedMaterials=new[]{ColonyFinish.Get("Slab",sector),ColonyFinish.Get("Formwork",sector),ColonyFinish.Get("Roof",sector),ColonyArt.Surface("dark"),ColonyArt.Surface(Stripe[sector])};
            r.shadowCastingMode=ShadowCastingMode.TwoSided;
            t.gameObject.AddComponent<MeshCollider>().sharedMesh=mesh;
        }
    }

    // Measured floor outline, sampled by ellipse parameter a (0..2pi, same order). Falls back to the ellipse.
    public static Vector3 Outline(ColonyRoom r,float a)
    {
        var o=r.outline;
        if(o==null || o.Length<3) return new Vector3(Mathf.Cos(a)*r.rx,0,Mathf.Sin(a)*r.rz);
        float t=Mathf.Repeat(a/(2*Mathf.PI),1f)*o.Length;
        int i=Mathf.FloorToInt(t)%o.Length;
        var v=Vector2.Lerp(o[i],o[(i+1)%o.Length],t-Mathf.Floor(t));
        return new Vector3(v.x,0,v.y);
    }

    static bool Ridged(ColonyRoom r)
        =>!string.IsNullOrEmpty(r.profile) && (r.profile.Equals("capsule",StringComparison.OrdinalIgnoreCase) || r.profile.Equals("rounded",StringComparison.OrdinalIgnoreCase));

    // Half length of the vault ridge along the long axis; zero for plain domes.
    static Vector2 RidgeHalf(ColonyRoom r)
    {
        if(!Ridged(r)) return Vector2.zero;
        float ex=r.rx,ez=r.rz;
        if(r.outline!=null && r.outline.Length>=3){ex=ez=0;foreach(var p in r.outline){ex=Mathf.Max(ex,Mathf.Abs(p.x));ez=Mathf.Max(ez,Mathf.Abs(p.y));}}
        return ex>=ez?new Vector2(ex-ez,0):new Vector2(0,ez-ex);
    }

    // Vault rings shrink toward the ridge segment, not toward one centre point, so long rooms get a long crest.
    static Vector3 Rim(ColonyRoom r,float angle,float elevation=0,float radius=1)
    {
        var p=Outline(r,angle); var h=RidgeHalf(r);
        var s=new Vector3(Mathf.Clamp(p.x,-h.x,h.x),0,Mathf.Clamp(p.z,-h.y,h.y));
        return s+(p-s)*radius+Vector3.up*elevation;
    }

    // Inward wall normal from the outline tangent (outline runs counter-clockwise seen from above).
    static Vector3 Inward(ColonyRoom r,float angle)
    {
        var t=Outline(r,angle+.004f)-Outline(r,angle-.004f);
        var n=Vector3.Cross(t,Vector3.up);
        return n.sqrMagnitude>1e-10f?n.normalized:-Outline(r,angle).normalized;
    }

    static ColonyDoor DoorAt(ColonyRoom r,Vector3 q,float allowance)
    {
        q.y=0;
        foreach(var door in r.doors)
            if(Vector3.Distance(door.at,q)<door.half*1.32f+allowance) return door;
        return null;
    }

    static bool Doorway(ColonyRoom r,Vector3 q,float allowance)=>DoorAt(r,q,allowance)!=null;

    // Shared tunnel and portal arch. Wide routes get a taller arch instead of the old fixed 3.06 m crown.
    public static float ArchSpring(float half)=>Mathf.Max(1.82f,1.18f+half*.25f);
    public static float ArchRise(float half)=>Mathf.Max(1.24f,half*.52f);
    public static float ArchCrown(float half)=>ArchSpring(half)+ArchRise(half);
    const int ArchPanels=8;
    const float OutlineError=.045f;
    static float ArchU(int j)=>j==0?-1f:j==ArchPanels?1f:-Mathf.Cos(j*Mathf.PI/ArchPanels);
    static float OpeningY(float half,float u)
    {
        u=Mathf.Clamp(u,-1,1);
        for(int j=1;j<=ArchPanels;j++)
        {
            float hi=ArchU(j);
            if(u>hi && j<ArchPanels)continue;
            float a=(j-1)*Mathf.PI/ArchPanels,b=j*Mathf.PI/ArchPanels;
            float rise=Mathf.Lerp(Mathf.Sin(a),j==ArchPanels?0f:Mathf.Sin(b),Mathf.InverseLerp(ArchU(j-1),hi,u));
            return ArchSpring(half)+ArchRise(half)*rise;
        }
        return ArchSpring(half);
    }

    // A portal follows the actual wall, including corners. Its ordered upper boundary and both
    // jambs are also the FIRST cross section of the connecting passage.
    sealed class Mouth
    {
        public ColonyRoom room;
        public ColonyDoor door;
        public Vector3 forward,right;
        public float start,span;
        public readonly List<Vector3> rim=new List<Vector3>();
        public float U(Vector3 p)=>Mathf.Clamp(Vector3.Dot(p-door.at,right)/door.half,-1,1);
    }

    sealed class Perimeter
    {
        public readonly List<Vector3> rim=new List<Vector3>();
        public readonly List<float> stations=new List<float>();
        public readonly List<Mouth> mouths=new List<Mouth>();
        readonly Vector3[] source;
        int Count=>source.Length;
        float Travel(float a,float b)=>Mathf.Repeat(b-a,Count);

        public Perimeter(ColonyRoom room)
        {
            int n=room.outline!=null&&room.outline.Length>=3?room.outline.Length:128;
            source=new Vector3[n];
            for(int i=0;i<n;i++)source[i]=room.outline!=null&&room.outline.Length==n
                ?new Vector3(room.outline[i].x,0,room.outline[i].y):Outline(room,i*2*Mathf.PI/n);
            for(int k=0;k<4;k++){int a=k*n/4;stations.Add(a);Reduce(a,(k+1)*n/4);}
            foreach(var d in room.doors)
            {
                var f=Vector3.ProjectOnPlane(d.direction,Vector3.up).normalized;
                var m=new Mouth{room=room,door=d,forward=f,right=Vector3.Cross(Vector3.up,f)};
                m.start=Crossing(m,1); m.span=Travel(m.start,Crossing(m,-1));
                for(int j=0;j<=ArchPanels;j++)stations.Add(Crossing(m,ArchU(j)));
                mouths.Add(m);
            }
            stations.Sort();
            for(int i=stations.Count-1;i>0;i--)if(stations[i]-stations[i-1]<.00015f)stations.RemoveAt(i);
            if(Count-stations[stations.Count-1]+stations[0]<.00015f)stations.RemoveAt(stations.Count-1);
            foreach(float s in stations)
            {
                int i=Mathf.FloorToInt(s);
                rim.Add(Vector3.Lerp(source[i],source[(i+1)%Count],s-i));
            }
            foreach(var m in mouths)
            {
                for(int i=0;i<stations.Count;i++)
                {
                    float along=Travel(m.start,stations[i]);
                    if(along<m.span+.0003f || Count-along<.0003f)m.rim.Add(rim[i]);
                }
                m.rim.Sort((a,b)=>m.U(a).CompareTo(m.U(b)));
                if(m.rim.Count<ArchPanels+1)throw new InvalidOperationException("Undersampled mouth "+room.id+"-"+m.door.to);
            }
        }

        void Reduce(int a,int b)
        {
            if(b-a<2)return;
            Vector3 p=source[a],delta=source[b%Count]-p;
            float max=-1; int best=a+1;
            for(int i=a+1;i<b;i++)
            {
                float t=Mathf.Clamp01(Vector3.Dot(source[i]-p,delta)/Mathf.Max(delta.sqrMagnitude,1e-10f));
                float d=(source[i]-(p+t*delta)).sqrMagnitude;
                if(d>max){max=d;best=i;}
            }
            if(max<=OutlineError*OutlineError)
            {
                if(delta.sqrMagnitude<=36f)return;
                best=(a+b)/2;
            }
            stations.Add(best);Reduce(a,best);Reduce(best,b);
        }

        float Crossing(Mouth m,float u)
        {
            float best=float.PositiveInfinity,station=-1;
            var basePoint=m.door.at+m.right*(u*m.door.half);
            for(int i=0;i<Count;i++)
            {
                Vector3 a=source[i],b=source[(i+1)%Count];
                float lo=Vector3.Dot(a-basePoint,m.right),hi=Vector3.Dot(b-basePoint,m.right);
                if((lo<=0)==(hi<=0))continue;
                float t=lo/(lo-hi);
                float depth=Mathf.Abs(Vector3.Dot(Vector3.Lerp(a,b,t)-basePoint,m.forward));
                if(depth<best){best=depth;station=Mathf.Repeat(i+t,Count);}
            }
            if(station<0)throw new InvalidOperationException("Portal misses outline: "+m.room.id+"-"+m.door.to);
            return station;
        }

        public Mouth Edge(int i)
        {
            float a=stations[i],b=stations[(i+1)%stations.Count];
            float mid=Mathf.Repeat(a+Travel(a,b)*.5f,Count);
            foreach(var m in mouths)if(Travel(m.start,mid)<m.span)return m;
            return null;
        }
    }

    static readonly Dictionary<string,Perimeter> roomPerimeters=new Dictionary<string,Perimeter>();

    // Polygon chords: where the line (x=c or z=c) is inside the outline, inset at both ends.
    static List<Vector2> Chords(List<Vector2> poly,bool alongZ,float c,float inset)
    {
        var hits=new List<float>();
        for(int i=0;i<poly.Count;i++)
        {
            Vector2 u=poly[i],w=poly[(i+1)%poly.Count];
            float uc=alongZ?u.x:u.y,wc=alongZ?w.x:w.y;
            if((uc<=c)==(wc<=c)) continue;
            float t=(c-uc)/(wc-uc);
            hits.Add(alongZ?Mathf.Lerp(u.y,w.y,t):Mathf.Lerp(u.x,w.x,t));
        }
        hits.Sort();
        var spans=new List<Vector2>();
        for(int i=0;i+1<hits.Count;i+=2)
            if(hits[i+1]-hits[i]>inset*2+.3f) spans.Add(new Vector2(hits[i]+inset,hits[i+1]-inset));
        return spans;
    }

    static void Point(Transform t,string name,Vector3 pos,Color color,float range,float intensity,bool shadows=false)
    {
        var light=ColonyArt.Group(t,name,pos).gameObject.AddComponent<Light>();
        light.type=LightType.Point; light.color=color; light.range=range; light.intensity=intensity;
        light.shadows=shadows?LightShadows.Soft:LightShadows.None; light.shadowStrength=.74f;
        light.renderMode=LightRenderMode.Auto;
    }

    // One downward spot carries the room shadow: one atlas slice instead of six cube faces of a point light.
    static void ShadowSpot(Transform t,string name,Vector3 pos,Color color,float range,float intensity)
    {
        var holder=ColonyArt.Group(t,name,pos);
        holder.localRotation=Quaternion.Euler(90,0,0);
        var light=holder.gameObject.AddComponent<Light>();
        light.type=LightType.Spot; light.spotAngle=150; light.innerSpotAngle=95;
        light.color=color; light.range=range; light.intensity=intensity;
        light.shadows=LightShadows.Soft; light.shadowStrength=.74f;
        light.renderMode=LightRenderMode.Auto;
    }

    static void Plate(Transform t,ColonyDoor d,string current)
    {
        var normal=new Vector3(d.at.x,0,d.at.z).normalized;
        var basePos=d.at-normal*.33f+Vector3.up*3.22f;
        var panel=ColonyArt.Group(t,"Passage "+d.to,basePos);
        panel.localRotation=Quaternion.LookRotation(normal);
        ColonyArt.Box(panel,"Enamel route plate",Vector3.zero,new Vector3(1.48f,.31f,.045f),ColonyArt.Surface("dark"),false);
        var print=ColonyArt.Group(panel,"Wayfinding",new Vector3(0,.005f,-.028f)).gameObject.AddComponent<TextMesh>();
        print.text=current+"  /  "+d.to; print.characterSize=.070f; print.fontSize=48; print.anchor=TextAnchor.MiddleCenter;
        print.alignment=TextAlignment.Center; print.color=new Color(.91f,.91f,.78f);
        print.transform.localScale=Vector3.one*.36f;
    }

    // Reuse the plant's sealed circuits and cable feeders above the departments that need them.
    static void CeilingServices(Transform root, ColonyRoom room, float crown)
    {
        string source = room.id switch
        {
            "X01" => "C01", "R04" => "W02", "R07" => "C03",
            "W02" => "E02", "C01" => "C04", "P05" => "C02",
            "P06" => "W03", "P07" => "E01", "P08" => "E02", _ => null
        };
        if (source == null) return;
        string path = "Assets/Afrer_Seconds/05.Model/Environment/B2/CD_" + source + "_CeilingServices.fbx";
        float yaw = room.rx > room.rz ? 90f : 0f;
        var mount = ColonyArt.Model(root, path, Vector3.zero, yaw,
            new Vector3(8.6f, Mathf.Min(crown - 4f, 5.5f), 15.8f), "Overhead service circuit");
        var bounds = mount.GetComponentInChildren<MeshRenderer>().bounds;
        mount.transform.localPosition = Vector3.up * (crown - bounds.size.y - .42f);
        var bulkyCollider = mount.GetComponent<BoxCollider>();
        if (bulkyCollider) UnityEngine.Object.DestroyImmediate(bulkyCollider);

        // Connect the carrier to the actual vault. Only metal below a suspension rod can receive it.
        var filter = mount.GetComponentInChildren<MeshFilter>();
        var probe = filter.gameObject.AddComponent<MeshCollider>();
        probe.sharedMesh = filter.sharedMesh;
        Physics.SyncTransforms();
        try
        {
            var vault = root.Find("Vault and slab").GetComponent<MeshCollider>();
            bounds = filter.GetComponent<MeshRenderer>().bounds;
            foreach (float z in new[] { -.26f, .26f })
            {
                foreach (float x in new[] { -.5f, .5f })
                {
                    for (int step = 0; step <= 9; step++)
                    {
                        var above = bounds.center + Vector3.up * (bounds.extents.y + .9f)
                            + mount.transform.right * (x * 4f + Mathf.Sign(x) * step * .12f)
                            + mount.transform.forward * z * 12f;
                        if (!probe.Raycast(new Ray(above, Vector3.down), out var rail, bounds.size.y + 1f)) continue;
                        var foot = rail.point + Vector3.up * .01f;
                        if (!vault.Raycast(new Ray(foot, Vector3.up), out var roof, 8f)) continue;
                        float drop = roof.point.y - foot.y;
                        if (drop < .06f) break;
                        var centre = root.InverseTransformPoint(foot + Vector3.up * (drop * .5f));
                        ColonyArt.Box(root, "Service suspension rod", centre, new Vector3(.045f, drop, .045f),
                            ColonyArt.Surface("steel"), false);
                        break;
                    }
                }
            }
        }
        finally { UnityEngine.Object.DestroyImmediate(probe); }
    }

    public static void Dome(Transform root,ColonyRoom room)
    {
        var skin=new Skin();
        float reach=Mathf.Max(room.rx,room.rz);
        if(room.outline!=null) foreach(var o in room.outline) reach=Mathf.Max(reach,o.magnitude);
        var contour=new Perimeter(room); roomPerimeters[room.id]=contour;
        var ring=contour.rim; int n=ring.Count;
        var ridge=RidgeHalf(room);
        float rise=Mathf.Clamp((room.rx+room.rz)*.215f,2.15f,7.3f);
        float widest=0; foreach(var d in room.doors) widest=Mathf.Max(widest,d.half);
        float spring=Mathf.Max(3.68f,ArchCrown(widest)+.62f);
        const int tiers=5;
        var roof=new Vector3[tiers+1,n];
        var gaps=new Mouth[n];
        for(int i=0;i<n;i++)
        {
            gaps[i]=contour.Edge(i);
            var p=ring[i];
            var crest=new Vector3(Mathf.Clamp(p.x,-ridge.x,ridge.x),0,Mathf.Clamp(p.z,-ridge.y,ridge.y));
            for(int j=0;j<=tiers;j++)
            {
                float a=j*78f*Mathf.Deg2Rad/tiers;
                roof[j,i]=j==0?p+Vector3.up*spring:crest+(p-crest)*Mathf.Cos(a)+Vector3.up*(spring+rise*Mathf.Sin(a));
            }
        }
        var poly=new List<Vector2>();
        for(int i=0;i<n;i++)
        {
            int k=(i+1)%n;
            var p=ring[i]; var q=ring[k];
            var inward=Vector3.Cross(q-p,Vector3.up).normalized;
            skin.Tri(0,Vector3.zero,p,q,Vector3.up);
            var gap=gaps[i];
            var previous=gaps[(i+n-1)%n]; var next=gaps[k];
            float lowerP,lowerQ;
            if(gap!=null)
            {
                lowerP=OpeningY(gap.door.half,gap.U(p)); lowerQ=OpeningY(gap.door.half,gap.U(q));
            }
            else
            {
                // The first closed section on either side shares its vertical edge with the jamb.
                lowerP=previous!=null?ArchSpring(previous.door.half):1.2f;
                lowerQ=next!=null?ArchSpring(next.door.half):1.2f;
                skin.Face(1,p,q,q+Vector3.up*lowerQ,p+Vector3.up*lowerP,inward);
                skin.Face(4,p+inward*.025f+Vector3.up*1.15f,q+inward*.025f+Vector3.up*1.15f,
                    q+inward*.025f+Vector3.up*1.22f,p+inward*.025f+Vector3.up*1.22f,inward);
            }
            skin.Face(1,p+Vector3.up*lowerP,q+Vector3.up*lowerQ,roof[0,k],roof[0,i],inward);
            for(int j=0;j<tiers;j++)
                skin.Face(2,roof[j,i],roof[j,k],roof[j+1,k],roof[j+1,i],Vector3.down);
            // A positive-radius crown ring avoids the collapsed faces of a ridge or apex.
            skin.Tri(2,roof[tiers,i],roof[tiers,k],Vector3.up*(spring+rise),Vector3.down);
            poly.Add(new Vector2(p.x,p.z));
        }
        // A few actual ribs communicate each arch without repeating trim on every sampled edge.
        int ribCount=Mathf.Clamp(Mathf.RoundToInt(reach*.30f),6,12);
        for(int r=0;r<ribCount;r++)
        {
            int i=r*n/ribCount;
            for(int j=0;j<tiers;j++)
                skin.Bar(roof[j,i]+Vector3.down*.055f,roof[j+1,i]+Vector3.down*.055f,.12f,.13f,3);
        }
        float minX=float.MaxValue,maxX=float.MinValue,minZ=float.MaxValue,maxZ=float.MinValue;
        foreach(var o in poly){minX=Mathf.Min(minX,o.x);maxX=Mathf.Max(maxX,o.x);minZ=Mathf.Min(minZ,o.y);maxZ=Mathf.Max(maxZ,o.y);}
        for(float x=minX+2.4f;x<maxX-.4f;x+=3.0f)
            foreach(var s in Chords(poly,true,x,.25f))
                skin.Face(3,new Vector3(x,.009f,s.x),new Vector3(x+.020f,.009f,s.x),new Vector3(x+.020f,.009f,s.y),new Vector3(x,.009f,s.y),Vector3.up);
        for(float z=minZ+2.4f;z<maxZ-.4f;z+=3f)
            foreach(var s in Chords(poly,false,z,.25f))
                skin.Face(3,new Vector3(s.x,.010f,z),new Vector3(s.y,.010f,z),new Vector3(s.y,.010f,z+.020f),new Vector3(s.x,.010f,z+.020f),Vector3.up);
        skin.Save(ColonyArt.Group(root,"Vault and slab"),room.id,room.sector);
        CeilingServices(root,room,spring+rise);
        foreach(var d in room.doors) Plate(root,d,room.id);
        float lightHeight=spring+rise*.69f;
        int lamps=Mathf.Clamp(Mathf.RoundToInt((room.rx+room.rz)/4),3,10);
        for(int i=0;i<lamps;i++)
        {
            float a=(i+.35f)*Mathf.PI*2/lamps;
            var pos=Rim(room,a,lightHeight,.62f);
            var mount=ColonyArt.Group(root,"Suspended luminaire",pos);
            mount.localRotation=Quaternion.Euler(0,-a*Mathf.Rad2Deg,0);
            float rod=Mathf.Max(.18f,spring+rise*.785f-lightHeight);
            foreach(float x in new[]{-.62f,.62f}) ColonyArt.Box(mount,"Hanger",new Vector3(x,rod*.5f,0),new Vector3(.035f,rod,.035f),ColonyArt.Surface("steel"),false);
            ColonyArt.Box(mount,"Housing",Vector3.zero,new Vector3(1.65f,.14f,.36f),ColonyArt.Surface("dark"),false);
            ColonyArt.Box(mount,"Opal diffuser",Vector3.down*.075f,new Vector3(1.48f,.045f,.24f),ColonyArt.Surface("light"),false);
            float range=Mathf.Max(12,room.rx*1.45f), power=Mathf.Clamp(lightHeight*lightHeight*.62f,14,68);
            if(i==0) ShadowSpot(mount,"Shadow work light",Vector3.down*.24f,LightTones[room.sector],Mathf.Max(range,lightHeight+4),power);
            else Point(mount,"Work light",Vector3.down*.24f,LightTones[room.sector],range,power);
        }
        int bays=Mathf.Clamp(Mathf.RoundToInt(reach*.53f),3,10);
        for(int i=0;i<bays;i++)
        {
            float a=(i+.5f)*Mathf.PI*2/bays;
            var p=Rim(room,a); if(Doorway(room,p,1)) continue;
            var inward=Inward(room,a);
            var mount=ColonyArt.Group(root,"Wall services",p+inward*.23f);
            mount.localRotation=Quaternion.LookRotation(inward);
            string file=i%3==0?"U06_WallVentGrille":i%3==1?"CFD_InspectionBox":"U07_PressureGauge";
            ColonyArt.Model(mount,Library+file+".fbx",Vector3.up*(i%3==0?2.12f:1.36f),0,new Vector3(1.3f,.62f,.4f),file);
        }
    }

    sealed class Section
    {
        public float[] u;
        public Vector3[] floor, roof;
        public Vector3 right;
        public bool detailedFloor;
    }

    static Mouth MouthAt(string id,string to,Vector3 world)
    {
        if(!roomPerimeters.TryGetValue(id,out var shape))return null;
        foreach(var m in shape.mouths)
            if(m.door.to==to && (m.room.pos+m.door.at-world).sqrMagnitude<.035f*.035f)return m;
        return null;
    }

    static Section WallSection(Mouth mouth,Transform root,bool start)
    {
        int n=mouth.rim.Count;
        var ring=new Section{u=new float[n],floor=new Vector3[n],roof=new Vector3[n],
            right=(start?1:-1)*mouth.right,detailedFloor=true};
        for(int i=0;i<n;i++)
        {
            var p=mouth.rim[start?i:n-1-i];
            float u=(start?1:-1)*mouth.U(p);
            ring.u[i]=i==0?-1:i==n-1?1:u;
            ring.floor[i]=root.InverseTransformPoint(mouth.room.pos+p);
            ring.roof[i]=ring.floor[i]+Vector3.up*OpeningY(mouth.door.half,mouth.U(p));
        }
        return ring;
    }

    static Section ArchSection(Vector3 p,Vector3 right,float half,bool detailedFloor)
    {
        int n=ArchPanels+1;
        var ring=new Section {u=new float[n],floor=new Vector3[n],roof=new Vector3[n],right=right,detailedFloor=detailedFloor};
        for(int i=0;i<n;i++)
        {
            ring.u[i]=ArchU(i);
            ring.floor[i]=p+right*(half*ring.u[i]);
            ring.roof[i]=ring.floor[i]+Vector3.up*OpeningY(half,ring.u[i]);
        }
        return ring;
    }

    // Advance to a real authored cross section entirely beyond the oblique cut. The transfer collar
    // replaces the intervening wall and slab; it never runs coincident with a second tunnel shell.
    static int Outside(Mouth m,Vector3[] points,Vector3[] rights,Transform root,bool start)
    {
        int step=start?1:-1, first=start?0:points.Length-1;
        if(m==null)return first;
        for(int i=first+step;i>=0&&i<points.Length;i+=step)
        {
            bool clear=true;
            foreach(var p in m.rim)
            {
                var edge=root.TransformPoint(points[i]+rights[i]*(step*m.door.half*m.U(p)));
                if(Vector3.Dot(edge-(m.room.pos+p),m.forward)<.15f){clear=false;break;}
            }
            if(clear)return i;
        }
        throw new InvalidOperationException("No exterior cross section at "+m.room.id+"-"+m.door.to);
    }

    // Merge ordered cross sections. A triangle consumes one edge and a quad consumes one edge
    // on each side, so added corners in a doorway never leave a T-junction at a regular tunnel ring.
    static void Strip(Skin skin,Section a,Section b,bool roof)
    {
        int i=0,j=0,lastA=a.u.Length-1,lastB=b.u.Length-1;
        var pa=roof?a.roof:a.floor; var pb=roof?b.roof:b.floor;
        int mat=roof?2:0; var normal=roof?Vector3.down:Vector3.up;
        while(i<lastA||j<lastB)
        {
            int nextA=roof||a.detailedFloor?i+1:lastA;
            int nextB=roof||b.detailedFloor?j+1:lastB;
            float uA=i==lastA?float.PositiveInfinity:a.u[nextA];
            float uB=j==lastB?float.PositiveInfinity:b.u[nextB];
            if(Mathf.Abs(uA-uB)<.00002f)
            { skin.Face(mat,pa[i],pa[nextA],pb[nextB],pb[j],normal); i=nextA;j=nextB; }
            else if(uA<uB) {skin.Tri(mat,pa[i],pa[nextA],pb[j],normal);i=nextA;}
            else {skin.Tri(mat,pa[i],pb[nextB],pb[j],normal);j=nextB;}
        }
    }

    static void Connect(Skin skin,Section a,Section b,bool dress)
    {
        Strip(skin,a,b,false); Strip(skin,a,b,true);
        for(int side=-1;side<=1;side+=2)
        {
            int i=side<0?0:a.u.Length-1,j=side<0?0:b.u.Length-1;
            var normal=-(a.right+b.right).normalized*side;
            skin.Face(1,a.floor[i],b.floor[j],b.roof[j],a.roof[i],normal);
            if(!dress)continue;
            foreach(float h in new[]{.24f,1.71f})
            {
                var p=a.floor[i]-a.right*(side*.045f)+Vector3.up*h;
                var q=b.floor[j]-b.right*(side*.045f)+Vector3.up*h;
                skin.Face(h<1?4:3,p,q,q+Vector3.up*.075f,p+Vector3.up*.075f,normal);
            }
        }
    }

    static bool OwnsRoom(Transform regions,string id)
    {
        if(!regions)return true;
        foreach(Transform room in regions)if(room.name.StartsWith(id+" ",StringComparison.Ordinal))return true;
        return false;
    }

    static void EndCap(Skin skin,Section section,Vector3 intoTunnel)
    {
        // A backing behind the transfer leaves seals their centre and edges in a single-loaded sector.
        for(int i=0;i<section.u.Length-1;i++)
            skin.Face(1,section.floor[i],section.floor[i+1],section.roof[i+1],section.roof[i],intoTunnel);
    }

    public static void Tunnel(Transform root,ColonyLink link,string suffix="")
    {
        var skin=new Skin(); int count=link.points.Length; var points=new Vector3[count]; var right=new Vector3[count];
        var a=MouthAt(link.a,link.b,link.points[0]); var b=MouthAt(link.b,link.a,link.points[count-1]);
        for(int i=0;i<count;i++)
        {
            Vector3 dir=link.points[Mathf.Min(i+1,count-1)]-link.points[Mathf.Max(i-1,0)];
            dir.y=0; dir.Normalize(); right[i]=Vector3.Cross(Vector3.up,dir);
            points[i]=root.InverseTransformPoint(link.points[i]);
            if(i==0 && a==null) points[i]-=dir*.60f;
            if(i==count-1 && b==null) points[i]+=dir*.60f;
        }
        int first=Outside(a,points,right,root,true),last=Outside(b,points,right,root,false);
        if(first>last)throw new InvalidOperationException("Overlapping portal collars on "+link.a+"-"+link.b);
        var regions=root.parent&&root.parent.parent?root.parent.parent.Find("Rooms"):null;
        bool capA=!OwnsRoom(regions,link.a),capB=!OwnsRoom(regions,link.b);
        var start=ArchSection(points[first],right[first],link.half,a!=null||capA||(first==last&&b!=null));
        if(a!=null)Connect(skin,WallSection(a,root,true),start,false);
        else if(capA)EndCap(skin,start,Vector3.Cross(start.right,Vector3.up));
        var previous=start;
        float distance=0,nextRib=2f,nextLight=2.8f;
        for(int i=first+1;i<=last;i++)
        {
            var ring=ArchSection(points[i],right[i],link.half,i==last&&(b!=null||capB));
            Connect(skin,previous,ring,true);
            var p=points[i-1]; var q=points[i]; var dir=(q-p).normalized;
            if(distance>=nextRib)
            {
                for(int j=0;j<ArchPanels;j++)
                {
                    var lo=Vector3.Lerp(previous.roof[j],p+Vector3.up, .018f);
                    var hi=Vector3.Lerp(previous.roof[j+1],p+Vector3.up, .018f);
                    skin.Face(3,lo,hi,hi+dir*.095f,lo+dir*.095f,Vector3.down);
                }
                nextRib=distance+4.1f;
            }
            if(distance>=nextLight || (i==(first+last+1)/2 && distance<2.8f))
            {
                var m=ColonyArt.Group(root,"Bulkhead fitting",p+Vector3.up*(ArchCrown(link.half)-.08f));
                m.localRotation=Quaternion.LookRotation(Vector3.Cross(right[i-1],Vector3.up));
                ColonyArt.Box(m,"Sealed lens",Vector3.down*.07f,new Vector3(.23f,.075f,1.08f),ColonyArt.Surface("light"),false);
                Point(m,"Service light",Vector3.down*.19f,LightTones[link.sector],9,11);
                nextLight=distance+7.5f;
            }
            distance+=Vector3.Distance(p,q); previous=ring;
        }
        if(b!=null)Connect(skin,previous,WallSection(b,root,false),false);
        else if(capB)EndCap(skin,previous,-Vector3.Cross(previous.right,Vector3.up));
        skin.Save(ColonyArt.Group(root,"Lined bore and service rails"),link.a+"-"+link.b+suffix,link.sector);
    }
}
