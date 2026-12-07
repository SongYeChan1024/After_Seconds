using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

public static class HabitatWalk
{
    const float Cell = .72f;
    static readonly string[] Groups = { "Furnishings", "Work islands", "Perimeter work bays", "Work clusters", "Interior rooms", "Activity islands", "Personal effects" };
    static readonly HashSet<string> CenterChecks = new HashSet<string> { "W01", "X01", "C01", "R07", "H01", "H06" };
    static string Where(Vector3 p) => string.Format("({0:F2},{1:F2},{2:F2})", p.x, p.y, p.z);
    static string ObjectPath(Transform t) => t.parent ? ObjectPath(t.parent) + "/" + t.name : t.name;

    // A render-only freestanding furnishing has no Physics shape. Its oriented local bounds
    // give a conservative obstruction. A failure naming visual-bounds warrants checking the mesh.
    sealed class Visual
    {
        public Bounds local, broad;
        public Matrix4x4 inverse;
        public string name;
        public Visual(MeshRenderer r, float radius)
        {
            local = r.localBounds;
            inverse = r.transform.worldToLocalMatrix;
            var v = new Vector3();
            for (int i = 0; i < 3; i++)
                v[i] = 2f * radius * new Vector3(inverse[i, 0], inverse[i, 1], inverse[i, 2]).magnitude;
            local.Expand(v);
            broad = r.bounds;
            broad.Expand(radius * 2f);
            name = ObjectPath(r.transform);
        }
        public bool Hits(Vector3 lower, Vector3 upper)
        {
            if (lower.x < broad.min.x || lower.x > broad.max.x || lower.z < broad.min.z || lower.z > broad.max.z ||
                upper.y < broad.min.y || lower.y > broad.max.y) return false;
            var a = inverse.MultiplyPoint3x4(lower);
            var b = inverse.MultiplyPoint3x4(upper);
            if (local.Contains(a) || local.Contains(b)) return true;
            var delta = b - a;
            return local.IntersectRay(new Ray(a, delta.normalized), out float d) && d <= delta.magnitude;
        }
    }

    sealed class RoomCheck
    {
        readonly ColonyRoom room;
        readonly Transform root, shell;
        readonly MeshCollider floor;
        readonly float radius, height, slopeCos;
        readonly int nx, nz;
        readonly Vector3 origin;
        readonly Vector3[] nodes;
        readonly sbyte[] status;
        readonly bool[] visited;
        readonly Queue<int> queue = new Queue<int>();
        readonly Collider[] overlaps = new Collider[32];
        readonly RaycastHit[] casts = new RaycastHit[32];
        readonly List<Visual> visuals = new List<Visual>();
        readonly List<string> issues;
        int reachedNodes, goals, reachedGoals, joined, doorCount;
        public int Failures { get; private set; }

        public RoomCheck(ColonyRoom room, Transform root, CharacterController actor, List<string> issues)
        {
            this.room = room; this.root = root; this.issues = issues;
            shell = root.Find("Rooms").Cast<Transform>().Single(t => t.name.StartsWith(room.id + " ", StringComparison.Ordinal));
            floor = shell.Find("Vault and slab").GetComponent<MeshCollider>();
            var scale = actor.transform.lossyScale;
            radius = actor.radius * Mathf.Max(Mathf.Abs(scale.x), Mathf.Abs(scale.z));
            height = Mathf.Max(2f * radius, actor.height * Mathf.Abs(scale.y));
            slopeCos = Mathf.Cos(actor.slopeLimit * Mathf.Deg2Rad);
            Vector2 min = room.outline.Aggregate(Vector2.Min), max = room.outline.Aggregate(Vector2.Max);
            nx = Mathf.CeilToInt((max.x - min.x) / Cell) + 1;
            nz = Mathf.CeilToInt((max.y - min.y) / Cell) + 1;
            origin = shell.position + new Vector3(min.x, 0, min.y);
            nodes = new Vector3[nx * nz]; status = new sbyte[nodes.Length]; visited = new bool[nodes.Length];
            foreach (var group in Groups.Select(shell.Find).Where(t => t))
            foreach (var r in group.GetComponentsInChildren<MeshRenderer>())
            {
                if (!r.enabled || r.bounds.max.y < shell.position.y + .10f || r.bounds.min.y > shell.position.y + height) continue;
                if (r.GetComponentsInParent<Collider>().Any(c => c.enabled && !c.isTrigger)) continue;
                if (r.GetComponentsInChildren<Collider>().Any(c => c.enabled && !c.isTrigger)) continue;
                visuals.Add(new Visual(r, radius));
            }
        }
        void Fail(string item)
        {
            Failures++;
            issues.Add(room.id + " " + item);
        }
        Vector3 Low(Vector3 p) => p + Vector3.up * (radius + .025f);
        Vector3 High(Vector3 p) => p + Vector3.up * (height - radius + .025f);
        bool Same(Collider c) => c && c.gameObject.scene == shell.gameObject.scene;

        bool Ground(Vector3 p, MeshCollider apron, out Vector3 feet)
        {
            var ray = new Ray(new Vector3(p.x, shell.position.y + .32f, p.z), Vector3.down);
            if (floor.Raycast(ray, out var h, .73f) && h.normal.y >= slopeCos)
            { feet = h.point; return true; }
            if (apron && apron.Raycast(ray, out h, .73f) && h.normal.y >= slopeCos)
            { feet = h.point; return true; }
            feet = p; return false;
        }
        bool Stand(Vector3 p, MeshCollider apron, out Vector3 feet, out string why)
        {
            if (!Ground(p, apron, out feet)) { why = "no slab at " + Where(p); return false; }
            Vector3 a = Low(feet), b = High(feet);
            int n = Physics.OverlapCapsuleNonAlloc(a, b, radius, overlaps, ~0, QueryTriggerInteraction.Ignore);
            if (n == overlaps.Length) { why = "overlap buffer saturated at " + Where(feet); return false; }
            for (int i = 0; i < n; i++) if (Same(overlaps[i]))
            { why = "solid " + ObjectPath(overlaps[i].transform) + " at " + Where(feet); return false; }
            foreach (var v in visuals) if (v.Hits(a, b))
            { why = "visual-bounds " + v.name + " at " + Where(feet); return false; }
            why = null; return true;
        }
        bool Walk(Vector3 a, Vector3 b, MeshCollider apron, out string why)
        {
            var delta = b - a; float length = delta.magnitude;
            why = null;
            if (length < .001f) return true;
            int n = Physics.CapsuleCastNonAlloc(Low(a), High(a), radius, delta / length, casts, length, ~0, QueryTriggerInteraction.Ignore);
            if (n == casts.Length) { why = "sweep buffer saturated"; return false; }
            for (int i = 0; i < n; i++) if (Same(casts[i].collider))
            { why = "sweep " + ObjectPath(casts[i].collider.transform) + " at " + Where(casts[i].point); return false; }
            int steps = Mathf.CeilToInt(length / .24f);
            for (int i = 1; i < steps; i++)
            {
                var along = a + delta * ((float)i / steps);
                if (!Ground(along, apron, out var feet) || Mathf.Abs(feet.y - along.y) > .12f)
                { why = "floor discontinuity at " + Where(along); return false; }
                foreach (var v in visuals) if (v.Hits(Low(feet), High(feet)))
                { why = "visual-bounds " + v.name + " at " + Where(feet); return false; }
            }
            return true;
        }
        bool Node(int i)
        {
            if (status[i] == 0)
            {
                var p = origin + new Vector3(i % nx * Cell, 0, i / nx * Cell);
                bool ok = Stand(p, null, out nodes[i], out _);
                status[i] = ok ? (sbyte)1 : (sbyte)-1;
            }
            return status[i] == 1;
        }
        bool Attach(Vector3 point, bool seed)
        {
            int x = Mathf.RoundToInt((point.x - origin.x) / Cell), z = Mathf.RoundToInt((point.z - origin.z) / Cell);
            bool found = false;
            for (int dz = -1; dz <= 1; dz++) for (int dx = -1; dx <= 1; dx++)
            {
                int px = x + dx, pz = z + dz;
                if (px < 0 || px >= nx || pz < 0 || pz >= nz) continue;
                int j = pz * nx + px;
                if ((seed ? visited[j] : !visited[j]) || !Node(j) || !Walk(point, nodes[j], null, out _)) continue;
                if (!seed) return true;
                visited[j] = true; queue.Enqueue(j); found = true;
            }
            return found;
        }
        void Flood()
        {
            while (queue.Count > 0)
            {
                int i = queue.Dequeue(), x = i % nx, z = i / nx; reachedNodes++;
                for (int dz = -1; dz <= 1; dz++) for (int dx = -1; dx <= 1; dx++)
                {
                    int px = x + dx, pz = z + dz;
                    if (px < 0 || px >= nx || pz < 0 || pz >= nz) continue;
                    int j = pz * nx + px;
                    if (visited[j] || !Node(j) || !Walk(nodes[i], nodes[j], null, out _)) continue;
                    visited[j] = true; queue.Enqueue(j);
                }
            }
        }
        string Nearest(Vector3 p)
        {
            if (reachedNodes == 0) return "no reachable grid";
            int best = -1; float dist = float.MaxValue;
            for (int i = 0; i < nodes.Length; i++) if (visited[i])
            {
                float d = (nodes[i] - p).sqrMagnitude;
                if (d < dist) { dist = d; best = i; }
            }
            return "nearest reached " + Where(nodes[best]) + " gap=" + Mathf.Sqrt(dist).ToString("F2");
        }
        bool Door(ColonyDoor door, out Vector3 landing)
        {
            var passages = root.Find("Passages");
            var tunnel = passages.Find(room.id + "-" + door.to) ?? passages.Find(door.to + "-" + room.id);
            if (!tunnel) { landing = default; Fail("door " + door.to + " missing tunnel"); return false; }
            var apron = tunnel.Find("Lined bore and service rails").GetComponent<MeshCollider>();
            var outward = Vector3.ProjectOnPlane(door.direction, Vector3.up).normalized;
            var center = shell.TransformPoint(door.at);
            landing = default;
            for (int i = 0; i <= 6; i++)
            {
                // Start just outside the actual door center. Every station connects to the preceding
                // one; an obstruction cannot disappear by moving the start farther into the room.
                var target = center + outward * (.70f - i * .35f);
                if (!Stand(target, apron, out var p, out var reason) || (i > 0 && !Walk(landing, p, apron, out reason)))
                { Fail("door " + door.to + " station " + i + " " + reason + (i == 0 ? "" : " last " + Where(landing))); return false; }
                landing = p;
            }
            return true;
        }
        void Work(Transform anchor)
        {
            goals++; float minY=anchor.parent.name=="Activity islands" || anchor.parent.name=="Personal effects" ? .012f : .20f;
            var candidates = anchor.GetComponentsInChildren<Collider>().Where(c => c.enabled && !c.isTrigger &&
                c.bounds.max.y > shell.position.y + minY && c.bounds.min.y < shell.position.y + height).ToArray();
            var visual = anchor.GetComponentsInChildren<MeshRenderer>().Where(r => r.enabled &&
                r.bounds.max.y > shell.position.y + minY && r.bounds.min.y < shell.position.y + height).ToArray();
            if (candidates.Length == 0 && visual.Length == 0) { Fail("work " + ObjectPath(anchor) + " no body-height work surface"); return; }
            // Evaluate the main body-height object, not a detached light or the room's entire AABB.
            Collider solid = candidates.OrderByDescending(c => c.bounds.size.x * c.bounds.size.z).FirstOrDefault();
            Bounds bounds = solid ? solid.bounds : visual.OrderByDescending(r => r.bounds.size.x * r.bounds.size.z).First().bounds;
            string first = null; Vector3 example = anchor.position;
            for (int k = 0; k < 16; k++)
            {
                float ang = k * Mathf.PI / 8f; var dir = new Vector3(Mathf.Cos(ang), 0, Mathf.Sin(ang));
                Vector3 probe = bounds.center + dir * (bounds.extents.magnitude + 3f);
                probe.y = Mathf.Clamp(shell.position.y + .9f, bounds.min.y, bounds.max.y);
                Vector3 surface = solid && (!(solid is MeshCollider mc) || mc.convex) ? solid.ClosestPoint(probe) : bounds.ClosestPoint(probe);
                var near = surface + dir * (radius + .25f);
                if (!Stand(near, null, out var p, out var why) || !Attach(p, false))
                { if (first == null) { first = why ?? "outside reached component"; example = p; } continue; }
                reachedGoals++; return;
            }
            Fail("work " + ObjectPath(anchor) + " no accessible service edge; sample " + (first ?? "n/a") + "; " + Nearest(example));
        }
        public string Run()
        {
            var valid = new List<KeyValuePair<string,Vector3>>();
            doorCount = room.doors.Length;
            foreach (var d in room.doors) if (Door(d, out var p)) valid.Add(new KeyValuePair<string,Vector3>(d.to,p));
            foreach (var pair in valid) if (Attach(pair.Value,true)) break;
            Flood();
            foreach (var pair in valid) if (Attach(pair.Value,false)) joined++;
                else Fail("door " + pair.Key + " disconnected " + Where(pair.Value) + " " + Nearest(pair.Value));
            if (CenterChecks.Contains(room.id))
            {
                if (!Stand(shell.position, null, out var mid, out var why) || !Attach(mid,false))
                    Fail("center inaccessible " + (why ?? Where(mid)) + " " + Nearest(mid));
            }
            foreach (var group in Groups.Select(shell.Find).Where(t=>t))
                foreach (Transform anchor in group) Work(anchor);
            return room.id + " doors=" + joined + "/" + doorCount + " work=" + reachedGoals + "/" + goals +
                   " standingNodes=" + reachedNodes + " visualOnlyBounds=" + visuals.Count + " issues=" + Failures;
        }
    }

    public static string Check()
    {
        var watch = Stopwatch.StartNew();
        var plan = ColonyBuilder.ReadPlan();
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Afrer_Seconds/04.Prefabs/PlayerRig.prefab");
        var actor = prefab.GetComponentInChildren<CharacterController>(true);
        var active = SceneManager.GetActiveScene();
        var report = new List<string>(); var issues = new List<string>();
        int count = 0;
        try
        {
            for (int sector = 0; sector < 1; sector++)
            {
                string path = "Assets/Afrer_Seconds/01.Scenes/Stage/" + ColonyLevelEntry.Scenes[sector] + ".unity";
                Scene scene = SceneManager.GetSceneByPath(path);
                bool opened = !scene.IsValid() || !scene.isLoaded;
                if (opened) scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Additive);
                try
                {
                    Physics.SyncTransforms();
                    var root = scene.GetRootGameObjects().Single(r => r.GetComponent<ColonyLevelEntry>()).transform;
                    foreach (var room in plan.rooms.Where(r => r.sector == sector))
                    {
                        count++;
                        try { report.Add(new RoomCheck(room, root, actor, issues).Run()); }
                        catch (Exception ex) { issues.Add(room.id + " QA ERROR " + ex); }
                    }
                }
                finally { if (opened) EditorSceneManager.CloseScene(scene, true); }
            }
        }
        finally { if (active.IsValid() && active.isLoaded) SceneManager.SetActiveScene(active); }
        if (count != 12) issues.Add("Expected 12 saved habitat rooms; inspected " + count);
        report.Insert(0, "Dome walk QA rooms=" + count + " issues=" + issues.Count + " grid=" + Cell +
            " player radius=" + actor.radius + " height=" + actor.height + " durationSeconds=" + watch.Elapsed.TotalSeconds.ToString("F1") +
            "; door stations +0.70 to -1.40 along door normal; full capsule sweeps, flat-floor walk, body-height work edges");
        report.AddRange(issues);
        return string.Join("\n", report);
    }
}
