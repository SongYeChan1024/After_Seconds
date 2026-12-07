using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEngine;

// Install existing furnishings in the working side of six authored subdivisions.
// Their original paths, render meshes, colliders and scale are retained.
public static class ColonyFunctionalFixtures
{
    static string[] Sources(string room, string zone) => room switch
    {
        "H07" => new[] {
            "Activity islands/Changing bench and used linen 01/Anchor RD_DeconChangeBench",
            "Activity islands/Changing bench and used linen 01/Top S1_HygieneKit" },
        "H10" => new[] { "Furnishings/03 Clean linen cart" },
        "W02" => new[] { "Interior rooms/Hot line splash wall 1/SF_ColdStorage" },
        "W06" => new[] { "Furnishings/01 Basin row/Basin row_Basin" },
        "C04" => new[] {
            "Furnishings/02 Communications console/Communications console",
            "Furnishings/02 Communications console/SC_TaskChair" },
        "F" when zone == "Tool crib screen" => new[] { "F_FactoryHall/Tool trolley below broken window" },
        _ => null
    };

    static IEnumerable<Vector3> Corners(Bounds box, Matrix4x4 toFrame)
    {
        for (int i = 0; i < 8; i++)
        {
            var signs = new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1);
            yield return toFrame.MultiplyPoint3x4(box.center + Vector3.Scale(box.extents, signs));
        }
    }

    static Bounds BoundsOf(IEnumerable<Vector3> points)
    {
        using var it = points.GetEnumerator();
        if (!it.MoveNext()) throw new InvalidDataException("No geometry on the requested fixture");
        var b = new Bounds(it.Current, Vector3.zero);
        while (it.MoveNext()) b.Encapsulate(it.Current);
        return b;
    }

    static bool Belongs(Transform t, Transform shell, string name)
    {
        var root = t;
        while (root.parent && root.parent != shell) root = root.parent;
        return root.name == name;
    }

    static IEnumerable<(Bounds box, string name)> Obstacles(Transform shell, Transform zone, Transform[] movable, Collider floor)
    {
        bool Include(Transform t)
        {
            if (movable.Any(m => t == m || t.IsChildOf(m))) return false;
            if (Belongs(t, shell, "Sector fit")) return t.IsChildOf(zone);
            if (Belongs(t, shell, "F_FactoryHall"))
            {
                return t != floor.transform && t.name != "Gravel yard" && t.name != "Ground around factory"
                    && t.name != "F_ErodedFactorySite" && !t.name.Contains("floor", StringComparison.OrdinalIgnoreCase);
            }
            return new[] { "Furnishings", "Work islands", "Work clusters", "Interior rooms", "Perimeter work bays",
                "Activity islands", "Security doors", "Personal effects" }.Any(g => Belongs(t, shell, g));
        }
        foreach (var r in shell.GetComponentsInChildren<MeshRenderer>())
        {
            if (!r.enabled || !Include(r.transform) || r.name == "Partition") continue;
            var b = BoundsOf(Corners(r.localBounds, zone.worldToLocalMatrix * r.localToWorldMatrix));
            if (b.max.y > .07f && b.min.y < 2.8f) yield return (b, r.name);
        }
        foreach (var c in shell.GetComponentsInChildren<BoxCollider>())
        {
            if (!c.enabled || c.isTrigger || !Include(c.transform)) continue;
            var b = BoundsOf(Corners(new Bounds(c.center, c.size), zone.worldToLocalMatrix * c.transform.localToWorldMatrix));
            if (b.max.y > .07f && b.min.y < 2.8f) yield return (b, c.name);
        }
        foreach (string name in new[] { "Clear opening", "Clear approach" })
        {
            var marker = zone.Find(name);
            var b = marker.GetComponent<BoxCollider>();
            yield return (BoundsOf(Corners(new Bounds(b.center, b.size), zone.worldToLocalMatrix * marker.localToWorldMatrix)), name);
        }
    }

    static bool Grounded(Transform zone, Collider floor, Bounds b, out float height)
    {
        height = 0;
        float low = float.PositiveInfinity, high = float.NegativeInfinity;
        for (int i = 0; i < 5; i++)
        {
            float x = i == 4 ? b.center.x : ((i & 1) == 0 ? b.min.x : b.max.x);
            float z = i == 4 ? b.center.z : ((i & 2) == 0 ? b.min.z : b.max.z);
            var ray = new Ray(zone.TransformPoint(new Vector3(x, .32f, z)), Vector3.down);
            if (!floor.Raycast(ray, out var hit, .72f) || hit.normal.y < .95f) return false;
            float y = zone.InverseTransformPoint(hit.point).y;
            low = Mathf.Min(low, y); high = Mathf.Max(high, y);
        }
        height = high;
        return high-low <= .025f;
    }

    delegate bool RayMesh(Ray ray, Mesh mesh, Matrix4x4 matrix, out RaycastHit hit);

    // The original activity kit may use an adjacent shelf. In the changing booth it rests
    // on the actual bench slats. Take its support from the visual mesh at the footprint.
    static Vector3 KitOnSeat(Transform bench, Transform kit)
    {
        var fn = typeof(HandleUtility).GetMethod("IntersectRayMesh", BindingFlags.Static|BindingFlags.Public|BindingFlags.NonPublic,
            null, new[]{typeof(Ray),typeof(Mesh),typeof(Matrix4x4),typeof(RaycastHit).MakeByRefType()}, null);
        var trace = (RayMesh)Delegate.CreateDelegate(typeof(RayMesh),fn);
        var surfaces = bench.GetComponentsInChildren<MeshFilter>()
            .Where(m=>m.sharedMesh && m.TryGetComponent<MeshRenderer>(out var r) && r.enabled).ToArray();
        Bounds InBench(Transform t) => BoundsOf(t.GetComponentsInChildren<MeshRenderer>().Where(r=>r.enabled)
            .SelectMany(r=>Corners(r.localBounds,bench.worldToLocalMatrix*r.localToWorldMatrix)));
        var seat=InBench(bench);var pack=InBench(kit);
        foreach(float side in new[]{.28f,-.28f,.16f,-.16f,0f})
        foreach(float row in new[]{0f,.12f,-.12f,.25f,-.25f})
        {
            float x=seat.center.x+seat.size.x*side, z=seat.center.z+seat.size.z*row;
            var heights=new List<float>();
            for(int i=0;i<5;i++)
            {
                float px=x+(i==4?0:((i&1)==0?-1:1)*pack.extents.x*.74f);
                float pz=z+(i==4?0:((i&2)==0?-1:1)*pack.extents.z*.74f);
                var origin=bench.TransformPoint(new Vector3(px,seat.max.y+.4f,pz));
                var ray=new Ray(origin,Vector3.down);
                float top=float.NegativeInfinity;
                foreach(var m in surfaces)
                {
                    if(!trace(ray,m.sharedMesh,m.transform.localToWorldMatrix,out var hit) || hit.normal.y<.90f)continue;
                    float y=bench.InverseTransformPoint(hit.point).y;
                    if(y>seat.min.y+.14f && y<seat.min.y+.83f)top=Mathf.Max(top,y);
                }
                if(!float.IsNegativeInfinity(top))heights.Add(top);
            }
            if(heights.Count<4 || heights.Max()-heights.Min()>.016f)continue;
            return bench.TransformVector(new Vector3(x-pack.center.x,heights.Max()+.001f-pack.min.y,z-pack.center.z));
        }
        throw new InvalidDataException("No level slatted seat under the changing-room kit");
    }

    public static void Apply(Transform zone, Transform shell, string room)
    {
        var paths = Sources(room, zone.name);
        if (paths == null) return;
        var moving = paths.Select(p => shell.Find(p)).ToArray();
        if (moving.Any(t => !t)) throw new InvalidDataException("Missing existing fixture in " + room + ": " + string.Join(", ", paths));
        var floor = room == "F" ? shell.Find("F_FactoryHall/Worn floor").GetComponent<Collider>()
                                : shell.Find("Vault and slab").GetComponent<Collider>();
        var parked = moving.Select(t => t.position).ToArray();
        var offsets = new Vector3[moving.Length];
        if (room == "H07") offsets[1] = KitOnSeat(moving[0],moving[1]);
        var geometry = moving.SelectMany((t,i) => t.GetComponentsInChildren<MeshRenderer>().Where(r=>r.enabled)
            .SelectMany(r=>Corners(r.localBounds,r.localToWorldMatrix)).Select(p=>p+offsets[i])).ToArray();
        for(int i=0;i<parked.Length;i++)parked[i]+=offsets[i];
        var originalRotation = moving.Select(t => t.rotation).ToArray();
        var anchor = parked[0];
        var obstacles = Obstacles(shell, zone, moving, floor).ToArray();
        var jambs = zone.GetComponentsInChildren<MeshRenderer>().Where(r => r.enabled)
            .SelectMany(r => Corners(r.localBounds, zone.worldToLocalMatrix * r.localToWorldMatrix));
        var envelope = BoundsOf(jambs);
        float depth = Mathf.Max(1.08f, zone.Find("Clear opening").localPosition.z, envelope.max.z);
        float best = float.NegativeInfinity;
        Quaternion bestTurn = Quaternion.identity;
        Vector3 bestPivot = default;
        int tested = 0, open = 0;
        var blockers = new Dictionary<string, int>();
        Vector3 firstSize = default;
        foreach (float yaw in new[] {0f,180f,90f,-90f})
        {
            var turn = zone.rotation * Quaternion.Euler(0,yaw,0) * Quaternion.Inverse(originalRotation[0]);
            var b = BoundsOf(geometry.Select(p => zone.InverseTransformVector(turn * (p-anchor))));
            if (yaw == 0f) firstSize = b.size;
            float xLimit = (envelope.size.x - b.size.x) * .5f - .12f;
            if (xLimit < 0) continue;
            float shallow = b.extents.z + .13f;
            float deep = Mathf.Max(shallow, depth + .32f - b.extents.z);
            int xs = Mathf.Max(1, Mathf.CeilToInt(2*xLimit / .12f));
            int zs = Mathf.Max(1, Mathf.CeilToInt((deep-shallow) / .12f));
            for (int ix = 0; ix <= xs; ix++)
            for (int iz = 0; iz <= zs; iz++)
            {
                var center = new Vector3(Mathf.Lerp(-xLimit,xLimit,(float)ix/xs) + envelope.center.x, b.extents.y,
                    Mathf.Lerp(shallow,deep,(float)iz/zs));
                // A fixture belongs against the enclosure, leaving its mouth available as a working aisle.
                float score = -center.z + .11f*Mathf.Abs(center.x) + (yaw == 0f ? .08f : 0f);
                if (score <= best) continue;
                var target = new Bounds(center, b.size);
                var clearance = target;
                clearance.Expand(new Vector3(.07f, 0, .07f));
                tested++;
                bool blocked = false;
                foreach (var obstacle in obstacles)
                {
                    if (!obstacle.box.Intersects(clearance)) continue;
                    blocked = true;
                    blockers.TryGetValue(obstacle.name, out int n);
                    blockers[obstacle.name] = n + 1;
                }
                if (blocked) continue;
                open++;
                if (!Grounded(zone,floor,target,out float ground)) continue;
                best = score; bestTurn = turn;
                bestPivot = zone.TransformPoint(center + Vector3.up*ground - b.center);
            }
        }
        if (float.IsNegativeInfinity(best))
            throw new InvalidDataException($"No grounded furnishing pose clear of the working aisle: {room}/{zone.name} {moving[0].name}, furniture {firstSize:F2}, enclosure {envelope.size.x:F2} x {depth:F2}, open {open}/{tested}, blockers " +
                string.Join(", ", blockers.OrderByDescending(v=>v.Value).Take(5).Select(v=>v.Key+"="+v.Value)));
        var records = zone.Find("Source poses");
        if (!records) records = ColonyArt.Group(zone,"Source poses");
        for (int i = 0; i < moving.Length; i++)
        {
            var t = moving[i];
            var saved = ColonyArt.Group(records, paths[i].Replace('/','|'));
            saved.SetLocalPositionAndRotation(t.localPosition,t.localRotation);
            t.SetPositionAndRotation(bestPivot + bestTurn*(parked[i]-anchor), bestTurn*originalRotation[i]);
        }
    }
}
