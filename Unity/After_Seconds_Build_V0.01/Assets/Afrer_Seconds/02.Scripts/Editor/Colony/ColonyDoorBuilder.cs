using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

public static class ColonyDoorBuilder
{
    const string Art = "Assets/Afrer_Seconds/05.Model/Environment/";
    const string Parts = ColonyShell.MeshDir + "/SecurityDoors";
    const string Output = "Security doors";
    static readonly Dictionary<string, Mesh> meshes = new Dictionary<string, Mesh>();
    static readonly string[] accent = { "orange", "teal", "brass", "teal", "orange" };

    public static void Apply(Transform region, int sector, ColonyPlan plan)
    {
        if (sector == 5) return;
        var rooms = region.Find("Rooms");
        if (!rooms) throw new InvalidOperationException("Missing Rooms in " + region.name);
        if (!AssetDatabase.IsValidFolder(Parts)) AssetDatabase.CreateFolder(ColonyShell.MeshDir, "SecurityDoors");
        var glass = AssetDatabase.LoadAssetAtPath<Material>(Art + "B1/Materials/B1M_Glass.mat");
        var pocket = AssetDatabase.LoadAssetAtPath<GameObject>(Art + "Common/CF_PocketDoor_240.fbx");
        var jamb = pocket.GetComponentsInChildren<MeshFilter>(true).First(f => f.name.StartsWith("Jamb_", StringComparison.Ordinal));
        if (!glass || glass.GetFloat("_Surface") != 1) throw new InvalidOperationException("Door vision glass must be transparent.");
        var closed = Signal("SecuredAmber", "amber", new Color(1.7f,.52f,.055f));
        var open = Signal("ClearGreen", "LP_Indicator", new Color(.095f,1.4f,.46f));
        var denied = Signal("DeniedRed", "LP_Indicator", new Color(1.6f,.08f,.05f));
        var font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        foreach (var room in plan.rooms.Where(r => r.sector == sector && r.id != "F"))
        {
            var shell = rooms.Find(room.id + " " + room.name);
            if (!shell) throw new InvalidOperationException("Missing room " + room.id);
            var previous = shell.Find(Output);
            if (previous) Object.DestroyImmediate(previous.gameObject);
            var group = ColonyArt.Group(shell, Output);
            foreach (var d in room.doors)
            {
                var link = plan.links.Single(l => (l.a == room.id && l.b == d.to) || (l.b == room.id && l.a == d.to));
                var id = room.id + "-" + d.to;
                var root = ColonyArt.Group(group, "Security door " + id);
                var fit = Fit(room, d);
                root.SetPositionAndRotation(shell.TransformPoint(fit.at), shell.rotation * Quaternion.LookRotation(fit.face));
                // Width follows both real jambs; arch height follows the shell's cut for this mouth.
                float w = fit.halfWidth, h = fit.archHalf, crown = ColonyShell.ArchCrown(h);
                var frame = ColonyArt.Group(root, "Frame");
                var frameRenderer = Render(frame, "Arch guide", Shared(w, h, true));
                frameRenderer.sharedMaterial = ColonyArt.Surface("dark");
                var reveal = Render(frame, "Fitted reveal", Reveal(id, fit, out var seal));
                reveal.sharedMaterial = ColonyArt.Surface("steel");
                // Side returns: the reveal's jamb and soffit panels run from the wall rim to the leaf edge,
                // so as a collider they close the slots between a skewed bore wall and the closed leaf. They lie
                // outside the leaf opening (|x| <= w, y <= arch), so they never block the open doorway.
                reveal.gameObject.AddComponent<MeshCollider>().sharedMesh = seal;
                var lamps = new Renderer[2];
                for (int i = 0; i < 2; i++)
                {
                    int side = i == 0 ? -1 : 1;
                    PlaceJamb(frame, jamb, pocket.transform, side, w, ColonyShell.ArchSpring(h));
                    var lamp = ColonyArt.Box(frame, "Status lens", new Vector3(side * (w - .074f), 1.72f, 0),
                        new Vector3(.16f,.32f,.33f), closed, false);
                    lamps[i] = lamp.GetComponent<Renderer>();
                    lamps[i].shadowCastingMode = ShadowCastingMode.Off;
                }

                var lift = ColonyArt.Group(root, "Lift assembly");
                var skin = Render(lift, "Panel and vision ports", Shared(w, h, false));
                skin.sharedMaterials = new[] { ColonyDoorFinish.Plate(sector), ColonyArt.Surface("steel"),
                    ColonyArt.Surface(accent[sector]), ColonyArt.Surface("rubber"), glass };
                var solid = lift.gameObject.AddComponent<BoxCollider>();
                solid.center = Vector3.up * (crown * .5f);
                solid.size = new Vector3(2 * w + .025f, crown + .08f, .19f);
                solid.enabled = false;

                var door = root.gameObject.AddComponent<ColonySecurityDoor>();
                var trigger = root.GetComponent<BoxCollider>();
                trigger.isTrigger = true;
                trigger.center = Vector3.up * 1.48f;
                trigger.size = new Vector3(2 * w + .64f, 3.92f, 7f);
                var body = root.GetComponent<Rigidbody>();
                body.isKinematic = true;
                body.useGravity = false;
                door.Configure(id, lift, crown + .23f, solid, lamps, closed, open);
                int tier = ColonySecurityDoor.TierFor(room.id, d.to);
                door.SetAccess(tier, denied, tier > 0 ? Readers(frame, w, font) : null);
            }
        }
    }

    // Same portal sampling as ColonyShell.Perimeter: crossings at the 9 arch stations plus every
    // outline vertex walked from the right jamb to the left jamb, sorted across the opening.
    public sealed class DoorFit
    {
        public Vector3 at, face, right;          // leaf centre on the floor, leaf normal (outward), chord direction
        public float halfWidth, archHalf, offset; // jamb-to-jamb half width, shell arch half, centre past wall middle
        public readonly List<Vector3> rim = new List<Vector3>();
        public List<float> u;
    }

    const int ArchPanels = 8;
    const float Leaf = .09f, Recess = .45f, Lip = .145f;

    static float ArchU(int j) => j == 0 ? -1f : j == ArchPanels ? 1f : -Mathf.Cos(j * Mathf.PI / ArchPanels);

    // Copy of the private ColonyShell.OpeningY so the reveal meets the shell's cut exactly.
    static float OpeningY(float half, float u)
    {
        u = Mathf.Clamp(u, -1, 1);
        for (int j = 1; j <= ArchPanels; j++)
        {
            float hi = ArchU(j);
            if (u > hi && j < ArchPanels) continue;
            float a = (j - 1) * Mathf.PI / ArchPanels, b = j * Mathf.PI / ArchPanels;
            float rise = Mathf.Lerp(Mathf.Sin(a), j == ArchPanels ? 0f : Mathf.Sin(b), Mathf.InverseLerp(ArchU(j - 1), hi, u));
            return ColonyShell.ArchSpring(half) + ColonyShell.ArchRise(half) * rise;
        }
        return ColonyShell.ArchSpring(half);
    }

    public static DoorFit Fit(ColonyRoom room, ColonyDoor door)
    {
        var fit = new DoorFit { face = Vector3.ProjectOnPlane(door.direction, Vector3.up).normalized };
        fit.right = Vector3.Cross(Vector3.up, fit.face);
        var at = new Vector3(door.at.x, 0, door.at.z);
        int n = room.outline != null && room.outline.Length >= 3 ? room.outline.Length : 128;
        var source = new Vector3[n];
        for (int i = 0; i < n; i++) source[i] = n == (room.outline?.Length ?? 0)
            ? new Vector3(room.outline[i].x, 0, room.outline[i].y) : ColonyShell.Outline(room, i * 2 * Mathf.PI / n);
        float Crossing(float u)
        {
            float best = float.PositiveInfinity, station = -1;
            var basePoint = at + fit.right * (u * door.half);
            for (int i = 0; i < n; i++)
            {
                Vector3 a = source[i], b = source[(i + 1) % n];
                float lo = Vector3.Dot(a - basePoint, fit.right), hi = Vector3.Dot(b - basePoint, fit.right);
                if ((lo <= 0) == (hi <= 0)) continue;
                float t = lo / (lo - hi);
                float depth = Mathf.Abs(Vector3.Dot(Vector3.Lerp(a, b, t) - basePoint, fit.face));
                if (depth < best) { best = depth; station = Mathf.Repeat(i + t, n); }
            }
            if (station < 0) throw new InvalidOperationException("Portal misses outline: " + room.id + "-" + door.to);
            return station;
        }
        Vector3 Point(float s) { int i = Mathf.FloorToInt(s) % n; return Vector3.Lerp(source[i], source[(i + 1) % n], s - Mathf.Floor(s)); }
        float start = Crossing(1), span = Mathf.Repeat(Crossing(-1) - start, n);
        for (int j = 0; j <= ArchPanels; j++) fit.rim.Add(Point(Crossing(ArchU(j))));
        for (int i = 0; i < n; i++)
            if (Mathf.Repeat(i - start, n) < span) fit.rim.Add(source[i]);
        float U(Vector3 p) => Mathf.Clamp(Vector3.Dot(p - at, fit.right) / door.half, -1, 1);
        var middle = Point(Crossing(0));
        fit.rim.Sort((a, b) => U(a).CompareTo(U(b)));
        fit.u = fit.rim.Select(U).ToList();
        // Leaf turns to the jamb-to-jamb chord. Shell U is linear along that chord, so the chord
        // point at parameter u sits under the shell's own cut height OpeningY(half, u).
        Vector3 left = fit.rim[0], rightJamb = fit.rim[fit.rim.Count - 1], mid = (left + rightJamb) * .5f;
        fit.halfWidth = Vector3.Distance(left, rightJamb) * .5f;
        fit.archHalf = door.half;
        var chord = (rightJamb - left).normalized;
        var normal = Vector3.Cross(chord, Vector3.up);
        float bulge = fit.rim.Max(p => Vector3.Dot(p - mid, normal)), centre = Vector3.Dot(middle - mid, normal);
        // Hide the leaf behind the wall bulge, but never more than Recess behind the wall middle.
        float plane = Mathf.Min(bulge, centre + Recess) + Leaf;
        fit.offset = plane - centre;
        fit.at = mid + normal * plane;
        fit.face = normal;
        fit.right = chord;
        return fit;
    }

    // Edge fitting: fitted panels from the actual (curved, skewed or cornered) wall cut to the
    // flat leaf plane, covering sill, both jambs and the arch soffit. Built in door-root space.
    static Mesh Reveal(string id, DoorFit fit, out Mesh seal)
    {
        float half = fit.archHalf, spring = ColonyShell.ArchSpring(half);
        Vector3 Local(Vector3 p, float y) => new Vector3(Vector3.Dot(p - fit.at, fit.right), y, Vector3.Dot(p - fit.at, fit.face));
        var ring = new List<(Vector3 wall, Vector3 plane, Vector3 lip)>();
        void Add(int k, float y, bool floor)
        {
            Vector3 p = fit.rim[k]; float u = fit.u[k];
            var plane = new Vector3(u * fit.halfWidth, y, 0);
            var inward = floor ? Vector3.up : (new Vector3(0, Mathf.Min(y, spring), 0) - plane).normalized;
            if (!floor && y <= .001f) inward = (new Vector3(-Mathf.Sign(u), 0, 0) + Vector3.up).normalized;
            float inset = floor ? .012f : .045f;
            // Lip direction welded to the shell face: the wall at the rim is vertical along the rim tangent,
            // so the outward direction is projected onto (tangent, up) instead of the leaf plane.
            int n = fit.rim.Count - 1;
            var tangent = Local(fit.rim[Mathf.Min(k + 1, n)], 0) - Local(fit.rim[Mathf.Max(k - 1, 0)], 0);
            tangent = tangent.sqrMagnitude > 1e-8f ? tangent.normalized : Vector3.right;
            var lip = Vector3.Dot(-inward, tangent) * tangent + Vector3.up * -inward.y;
            ring.Add((Local(p, y) + inward * inset, plane + inward * inset, lip.sqrMagnitude > 1e-6f ? lip.normalized : -inward));
        }
        int last = fit.rim.Count - 1;
        Add(0, 0, false);
        for (int k = 0; k <= last; k++) Add(k, OpeningY(half, fit.u[k]), false);
        Add(last, 0, false);
        for (int k = last - 1; k >= 1; k--) Add(k, 0, true);
        var part = new Geometry(1);
        var side = new Geometry(1);
        for (int i = 0; i < ring.Count; i++)
        {
            var a = ring[i]; var b = ring[(i + 1) % ring.Count];
            if ((a.wall - b.wall).sqrMagnitude < 1e-8f && (a.plane - b.plane).sqrMagnitude < 1e-8f) continue;
            part.Quad(0, a.wall, b.wall, b.plane, a.plane);
            part.Quad(0, a.plane, b.plane, b.wall, a.wall);
            // Sill strips lie on the walkable floor and seal nothing (the slab already does); only the
            // jamb and soffit panels go into the collider, so feet and shoulder probes on the floor stay clear.
            if (a.plane.y > .05f || b.plane.y > .05f)
            {
                side.Quad(0, a.wall, b.wall, b.plane, a.plane);
                side.Quad(0, a.plane, b.plane, b.wall, a.wall);
                // Render-only lip at the wall end: runs .145 m outward along the shell face from the inset
                // reveal edge, closing the 3-5 cm see-through seam left by the inset and the shell's outline
                // simplification. Not in the collider, so the seal and walking width are unchanged.
                Vector3 la = a.wall + a.lip * Lip, lb = b.wall + b.lip * Lip;
                part.Quad(0, a.wall, b.wall, lb, la);
                part.Quad(0, la, lb, b.wall, a.wall);
            }
        }
        seal = Store(side.Finish("RevealSeal-" + id), "RevealSeal-" + id);
        return Store(part.Finish("Reveal-" + id), "Reveal-" + id);
    }

    // Dry run over level.json: fits every door without touching scenes or assets.
    public static string Survey()
    {
        var plan = ColonyBuilder.ReadPlan();
        int count = 0; float deepest = 0; string where = "";
        foreach (var room in plan.rooms.Where(r => r.sector != 5 && r.id != "F"))
            foreach (var d in room.doors)
            {
                var fit = Fit(room, d);
                if (fit.rim.Count < ArchPanels + 1) throw new InvalidOperationException("Undersampled mouth " + room.id + "-" + d.to);
                if (fit.halfWidth < d.half - .01f || fit.offset > Recess + Leaf + .001f)
                    throw new InvalidOperationException("Leaf does not meet both jambs at " + room.id + "-" + d.to);
                plan.links.Single(l => (l.a == room.id && l.b == d.to) || (l.b == room.id && l.a == d.to));
                count++;
                if (fit.offset > deepest) { deepest = fit.offset; where = room.id + "-" + d.to; }
            }
        return "doors=" + count + " maxCentrePastWallMiddle=" + deepest.ToString("0.00") + "m at " + where;
    }

    // Incremental apply for the editor operator: rebuilds only each room's "Security doors"
    // group in the five door sectors, then saves each scene. Refuses during Play or with dirty scenes.
    public static string RefitSaved()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Exit Play before refitting doors");
        for (int i = 0; i < SceneManager.sceneCount; i++)
            if (SceneManager.GetSceneAt(i).isDirty) throw new InvalidOperationException("Save open scene before refitting doors: " + SceneManager.GetSceneAt(i).name);
        var setup = EditorSceneManager.GetSceneManagerSetup();
        var plan = ColonyBuilder.ReadPlan(); var saved = new List<string>();
        try
        {
            for (int s = 0; s < ColonyLevelEntry.Scenes.Length; s++)
            {
                if (s == 5) continue;
                var scene = EditorSceneManager.OpenScene("Assets/Afrer_Seconds/01.Scenes/Stage/" + ColonyLevelEntry.Scenes[s] + ".unity");
                var region = scene.GetRootGameObjects().Select(g => g.transform).Single(t => t.Find("Rooms"));
                Apply(region, s, plan);
                int doors = region.GetComponentsInChildren<ColonySecurityDoor>(true).Length;
                EditorSceneManager.MarkSceneDirty(scene);
                if (!EditorSceneManager.SaveScene(scene)) throw new System.IO.IOException("Failed to save " + scene.path);
                saved.Add(scene.name + "=" + doors);
            }
        }
        finally { EditorSceneManager.RestoreSceneManagerSetup(setup); }
        AssetDatabase.SaveAssets();
        return string.Join(", ", saved);
    }

    // Card reader on the left jamb, one face per side (room side z<0, tunnel side z>0). Visual only:
    // no collider, so it never narrows the authorized path. TextMesh reads from -Z, hence the 180 turn.
    static TextMesh[] Readers(Transform frame, float w, Font font)
    {
        var faces = new TextMesh[2];
        for (int i = 0; i < 2; i++)
        {
            float side = i == 0 ? -1f : 1f;
            var reader = ColonyArt.Group(frame, i == 0 ? "Card reader room side" : "Card reader tunnel side",
                new Vector3(-(w - .42f), 1.40f, side * .20f));
            reader.localRotation = Quaternion.Euler(0f, i == 0 ? 0f : 180f, 0f);
            var plate = ColonyArt.Box(reader, "Reader plate", Vector3.zero, new Vector3(.46f, .26f, .03f), ColonyArt.Surface("dark"), false);
            plate.GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.Off;
            var label = new GameObject("Reader text").transform;
            label.SetParent(reader, false);
            label.localPosition = new Vector3(0f, 0f, -.017f);
            var text = label.gameObject.AddComponent<TextMesh>();
            text.font = font;
            text.fontSize = 64;
            text.characterSize = .0105f;
            text.anchor = TextAnchor.MiddleCenter;
            text.alignment = TextAlignment.Center;
            var rend = label.GetComponent<MeshRenderer>();
            rend.sharedMaterial = font.material;
            rend.shadowCastingMode = ShadowCastingMode.Off;
            faces[i] = text;
        }
        return faces;
    }

    static MeshRenderer Render(Transform root, string name, Mesh mesh)
    {
        var part = ColonyArt.Group(root, name);
        part.gameObject.AddComponent<MeshFilter>().sharedMesh = mesh;
        return part.gameObject.AddComponent<MeshRenderer>();
    }

    static void PlaceJamb(Transform parent, MeshFilter source, Transform sourceRoot, int side, float w, float spring)
    {
        var frame = ColonyArt.Group(parent, side < 0 ? "Left pocket guide" : "Right pocket guide");
        var mount = ColonyArt.Group(frame, "CF authored jamb");
        var matrix = sourceRoot.worldToLocalMatrix * source.transform.localToWorldMatrix;
        mount.SetLocalPositionAndRotation(matrix.GetPosition(), matrix.rotation);
        mount.localScale = matrix.lossyScale;
        var mesh = source.sharedMesh;
        mount.gameObject.AddComponent<MeshFilter>().sharedMesh = mesh;
        var rend = mount.gameObject.AddComponent<MeshRenderer>();
        rend.sharedMaterial = ColonyArt.Surface("CFD_Steel");
        var bounds = mesh.bounds;
        var c = matrix.MultiplyPoint3x4(bounds.center);
        var ext = Vector3.zero;
        for (int a = 0; a < 8; a++)
        {
            var v = Vector3.Scale(bounds.extents, new Vector3((a&1)==0?-1:1,(a&2)==0?-1:1,(a&4)==0?-1:1));
            var t = matrix.MultiplyVector(v);
            ext = Vector3.Max(ext, new Vector3(Mathf.Abs(t.x),Mathf.Abs(t.y),Mathf.Abs(t.z)));
        }
        var scale = new Vector3(.11f / (2*ext.x), spring / (2*ext.y), .31f / (2*ext.z));
        frame.localScale = scale;
        frame.localPosition = new Vector3(side * (w - .012f), spring * .5f, 0) - Vector3.Scale(c,scale);
    }

    static Material Signal(string name, string donor, Color emission)
    {
        string path = Parts + "/" + name + ".mat";
        var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (mat) return mat;
        mat = new Material(ColonyArt.Surface(donor)) {name=name, enableInstancing=true};
        mat.EnableKeyword("_EMISSION");
        mat.SetColor("_EmissionColor",emission);
        mat.globalIlluminationFlags=MaterialGlobalIlluminationFlags.None;
        AssetDatabase.CreateAsset(mat,path);
        return mat;
    }

    static Mesh Shared(float width, float archHalf, bool frame)
    {
        width = Mathf.Round(width * 100) / 100;
        string id = (frame ? "OverheadGuide-" : "VisionShutter-") + Mathf.RoundToInt(width * 100);
        if (!Mathf.Approximately(width, archHalf)) id += "-A" + Mathf.RoundToInt(archHalf * 100);
        if (meshes.TryGetValue(id, out var cached) && cached) return cached;
        var part = new Geometry(frame ? 1 : 5);
        float spring = ColonyShell.ArchSpring(archHalf), rise = ColonyShell.ArchRise(archHalf);
        if (!frame) part.Shutter(width, spring);
        for (int i = 0; i < 8; i++)
        {
            float a = i*Mathf.PI/8, b=(i+1)*Mathf.PI/8;
            float x0=-width*Mathf.Cos(a), x1=-width*Mathf.Cos(b);
            float h0=spring+rise*Mathf.Sin(a), h1=spring+rise*Mathf.Sin(b);
            if (frame) part.Trapezoid(0,x0,x1,h0-.075f,h1-.075f,h0+.055f,h1+.055f,.16f);
            else part.Trapezoid(0,x0,x1,spring-.025f,spring-.025f,h0+.012f,h1+.012f,.080f);
        }
        return meshes[id]=Store(part.Finish(id), id);
    }

    static Mesh Store(Mesh mesh, string id)
    {
        string path = Parts + "/" + id + ".asset";
        var prior = AssetDatabase.LoadAssetAtPath<Mesh>(path);
        if (prior) { EditorUtility.CopySerialized(mesh,prior); Object.DestroyImmediate(mesh); EditorUtility.SetDirty(prior); return prior; }
        AssetDatabase.CreateAsset(mesh,path);
        return mesh;
    }

    sealed class Geometry
    {
        readonly List<Vector3> vertices = new List<Vector3>();
        readonly List<Vector2> uv = new List<Vector2>();
        readonly List<int>[] indices;
        public Geometry(int count) { indices=Enumerable.Range(0,count).Select(_=>new List<int>()).ToArray(); }

        public void Shutter(float w, float spring)
        {
            const float lower=1.30f, upper=1.72f;
            float center=Mathf.Min(w*.47f,1.40f), hw=Mathf.Min(.48f,w*.19f);
            Box(0,-w,w,-.025f,lower,.080f);
            Box(0,-w,w,upper,spring-.025f,.080f);
            Box(0,-w,-center-hw,lower,upper,.080f);
            Box(0,-center+hw,center-hw,lower,upper,.080f);
            Box(0,center+hw,w,lower,upper,.080f);
            foreach(int side in new[]{-1,1})
            {
                float lo=side*center-hw, hi=side*center+hw;
                Box(3,lo-.040f,hi+.040f,lower-.040f,lower+.022f,.092f);
                Box(3,lo-.040f,hi+.040f,upper-.022f,upper+.040f,.092f);
                Box(3,lo-.040f,lo+.022f,lower+.022f,upper-.022f,.092f);
                Box(3,hi-.022f,hi+.040f,lower+.022f,upper-.022f,.092f);
                Box(4,lo,hi,lower,upper,.009f);
                float edge=side*w*.82f;
                Box(1,edge-.045f,edge+.045f,.18f,1.18f,.096f);
            }
            Box(1,-w+.035f,w-.035f,.10f,.27f,.095f);
            Box(2,-w+.045f,w-.045f,.89f,.96f,.092f);
            Box(3,-.017f,.017f,.27f,spring-.026f,.087f);
        }
        void Box(int m,float x0,float x1,float y0,float y1,float depth)
            =>Trapezoid(m,x0,x1,y0,y0,y1,y1,depth);
        public void Trapezoid(int m,float l,float r,float bl,float br,float tl,float tr,float d)
        {
            Vector3 a=new Vector3(l,bl,-d), b=new Vector3(r,br,-d), c=new Vector3(r,tr,-d), e=new Vector3(l,tl,-d);
            Vector3 z=Vector3.forward*(d*2);
            Quad(m,a,e,c,b); Quad(m,a+z,b+z,c+z,e+z);
            Quad(m,a,b,b+z,a+z); Quad(m,e,e+z,c+z,c);
            Quad(m,a,a+z,e+z,e); Quad(m,b,c,c+z,b+z);
        }
        public void Quad(int m,Vector3 a,Vector3 b,Vector3 c,Vector3 d)
        {
            int i=vertices.Count;
            Vector3 n=Vector3.Cross(b-a,d-a);
            int axis=Mathf.Abs(n.z)>Mathf.Abs(n.x)&&Mathf.Abs(n.z)>Mathf.Abs(n.y)?2:
                Mathf.Abs(n.x)>Mathf.Abs(n.y)?0:1;
            foreach(var p in new[]{a,b,c,d})
            {
                vertices.Add(p);
                uv.Add(axis==2?new Vector2(p.x,p.y):axis==1?new Vector2(p.x,p.z):new Vector2(p.z,p.y));
            }
            indices[m].AddRange(new[]{i,i+1,i+2,i,i+2,i+3});
        }
        public Mesh Finish(string id)
        {
            var mesh=new Mesh{name=id};
            mesh.SetVertices(vertices);mesh.SetUVs(0,uv);mesh.subMeshCount=indices.Length;
            for(int i=0;i<indices.Length;i++)mesh.SetTriangles(indices[i],i);
            mesh.RecalculateNormals();mesh.RecalculateTangents();mesh.RecalculateBounds();
            return mesh;
        }
    }
}
