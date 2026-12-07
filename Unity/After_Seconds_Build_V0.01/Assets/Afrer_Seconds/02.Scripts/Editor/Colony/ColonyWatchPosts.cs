using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.AI;

public static class ColonyWatchPosts
{
    const string Prefab = "Assets/Afrer_Seconds/04.Prefabs/B5_MealGuard.prefab";
    const float Lane = 1.30f;
    const float BodyRadius = .38f;

    public static void Build(Transform region, int sector)
    {
        string route;
        switch (sector)
        {
            case 1: route = "R06-R08"; break;
            case 3: route = "C04-C05"; break;
            case 4: route = "P02-P04"; break;
            default: return;
        }
        var tunnel = region.Find("Passages/" + route);
        var cargo = tunnel ? tunnel.Find("Cargo lay-bys") : null;
        if (!cargo) throw new InvalidOperationException("Missing cover in " + route);
        var floor = tunnel.GetComponentInChildren<MeshCollider>();
        var boxes = cargo.GetComponentsInChildren<BoxCollider>().Where(b => !b.isTrigger).ToArray();
        var link = ColonyBuilder.ReadPlan().links.Single(l => l.a + "-" + l.b == route);
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(Prefab);
        if (!floor || !prefab || boxes.Length == 0)
            throw new InvalidOperationException("Missing floor, cover, or guard in " + route);

        Physics.SyncTransforms();
        var navigation = Bake(route, floor, boxes);
        var temporary = NavMesh.AddNavMeshData(navigation);
        try
        {
            if (!FindWatch(region, link, floor, boxes, out var feet, out var open, out var hidden, out var cover))
                throw new InvalidOperationException("No walkable watch post with tested cover in " + route);
            var actor = (GameObject)PrefabUtility.InstantiatePrefab(prefab, tunnel);
            actor.name = "Passage watch " + route;
            var aim = Vector3.ProjectOnPlane((open + hidden) * .5f - feet, Vector3.up);
            actor.transform.SetPositionAndRotation(feet, Quaternion.LookRotation(aim));
            PrefabUtility.RecordPrefabInstancePropertyModifications(actor.transform);
            var watch = actor.AddComponent<ColonyWatchBinding>();
            watch.navigation = navigation;
            watch.openLaneFeet = open;
            watch.screenedFeet = hidden;
            watch.sightCover = cover;
        }
        finally
        {
            temporary.Remove();
        }
    }

    // Bake only the walkable slab in submesh zero. Cargo footprints cut holes in the slab.
    static NavMeshData Bake(string route, MeshCollider floor, BoxCollider[] boxes)
    {
        var slab = new Mesh { vertices = floor.sharedMesh.vertices, triangles = floor.sharedMesh.GetTriangles(0) };
        try
        {
            var sources = new List<NavMeshBuildSource>
            {
                new NavMeshBuildSource { shape = NavMeshBuildSourceShape.Mesh, sourceObject = slab,
                    transform = floor.transform.localToWorldMatrix }
            };
            int blocked = NavMesh.GetAreaFromName("Not Walkable");
            foreach (var box in boxes)
            {
                var bounds = box.bounds;
                bounds.Expand(new Vector3(.08f, 1f, .08f));
                sources.Add(new NavMeshBuildSource { shape = NavMeshBuildSourceShape.ModifierBox, area = blocked,
                    size = bounds.size, transform = Matrix4x4.Translate(bounds.center) });
            }
            var settings = NavMesh.GetSettingsByIndex(0);
            var size = floor.bounds;
            size.Expand(2f);
            string path = ColonyShell.MeshDir + "/Watch-" + route + ".asset";
            var data = AssetDatabase.LoadAssetAtPath<NavMeshData>(path);
            bool create = !data;
            if (create) data = new NavMeshData(settings.agentTypeID) { name = "Watch-" + route };
            if (!NavMeshBuilder.UpdateNavMeshData(data, settings, sources, size))
                throw new InvalidOperationException("Could not bake passage navigation: " + route);
            if (create) AssetDatabase.CreateAsset(data, path);
            else EditorUtility.SetDirty(data);
            return data;
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(slab);
        }
    }

    static bool Ground(MeshCollider floor, Vector3 near, out Vector3 point)
    {
        var ray = new Ray(near + Vector3.up * 1.5f, Vector3.down);
        if (floor.Raycast(ray, out var hit, 3f) && hit.normal.y > .75f)
        {
            point = hit.point + Vector3.up * .04f;
            return true;
        }
        point = default;
        return false;
    }

    static bool Fits(Transform region, Vector3 feet, float height)
    {
        Vector3 a = feet + Vector3.up * (BodyRadius + .09f);
        Vector3 b = feet + Vector3.up * (height - BodyRadius);
        return !Physics.OverlapCapsule(a, b, BodyRadius, ~0, QueryTriggerInteraction.Collide)
            .Any(hit => hit.transform.IsChildOf(region));
    }

    static bool LaneIsClear(Transform region, Vector3 eye, Vector3 point)
    {
        Vector3 ray = point - eye;
        return !Physics.RaycastAll(eye, ray.normalized, ray.magnitude, ~0, QueryTriggerInteraction.Ignore)
            .Any(hit => hit.transform.IsChildOf(region));
    }

    static Vector3 ClosestLane(Vector3[] path, Vector3 point)
    {
        Vector3 best = path[0];
        float score = float.PositiveInfinity;
        for (int i = 1; i < path.Length; i++)
        {
            Vector3 span = path[i] - path[i - 1];
            Vector3 edge = Vector3.ProjectOnPlane(span, Vector3.up);
            if (edge.sqrMagnitude < .0001f) continue;
            float t = Mathf.Clamp01(Vector3.Dot(point - path[i - 1], edge) / edge.sqrMagnitude);
            Vector3 location = path[i - 1] + span * t;
            float d = Vector3.ProjectOnPlane(location - point, Vector3.up).sqrMagnitude;
            if (d < score) { best = location; score = d; }
        }
        return best;
    }

    static bool Covered(BoxCollider box, Vector3 eye, Vector3 target)
    {
        var ray = target - eye;
        return box.Raycast(new Ray(eye, ray.normalized), out _, ray.magnitude);
    }

    static bool FindWatch(Transform region, ColonyLink link, MeshCollider floor, BoxCollider[] boxes,
        out Vector3 post, out Vector3 open, out Vector3 hidden, out BoxCollider cover)
    {
        post = open = hidden = default;
        cover = null;
        var path = link.points;
        var lengths = new float[path.Length];
        for (int i = 1; i < path.Length; i++) lengths[i] = lengths[i - 1] + Vector3.Distance(path[i - 1], path[i]);
        float end = lengths[lengths.Length - 1];
        var navPath = new NavMeshPath();
        for (float distance = 7f; distance < end - 7f; distance += .8f)
        {
            int i = Array.FindIndex(lengths, d => d >= distance);
            var center = Vector3.Lerp(path[i - 1], path[i], Mathf.InverseLerp(lengths[i - 1], lengths[i], distance));
            var across = Vector3.Cross(Vector3.up, path[i] - path[i - 1]).normalized;
            foreach (int side in new[] { -1, 1 })
            {
                var candidate = center + across * (side * (Lane + BodyRadius + .32f));
                if (!Ground(floor, candidate, out post) || !Fits(region, post, 1.8f) ||
                    !NavMesh.SamplePosition(post, out var origin, .5f, NavMesh.AllAreas)) continue;
                if (Vector3.ProjectOnPlane(post - ClosestLane(path, post), Vector3.up).magnitude <= Lane + BodyRadius) continue;
                Vector3 eye = post + Vector3.up * 1.6f;
                foreach (var box in boxes)
                {
                    var bounds = box.bounds;
                    var facing = Vector3.ProjectOnPlane(bounds.center - post, Vector3.up);
                    if (facing.magnitude < 5f || facing.magnitude > 10.5f) continue;
                    var lane = ClosestLane(path, bounds.center);
                    if (!Ground(floor, lane, out open) || !LaneIsClear(region, eye, open + Vector3.up * .95f) ||
                        !NavMesh.SamplePosition(open, out var target, .55f, NavMesh.AllAreas) ||
                        !NavMesh.CalculatePath(origin.position, target.position, NavMesh.AllAreas, navPath) ||
                        navPath.status != NavMeshPathStatus.PathComplete) continue;
                    facing.Normalize();
                    float exit = Mathf.Abs(facing.x) * bounds.extents.x + Mathf.Abs(facing.z) * bounds.extents.z;
                    if (!Ground(floor, bounds.center + facing * (exit + .50f), out hidden) ||
                        !Fits(region, hidden, 1.2f) || !Covered(box, eye, hidden + Vector3.up * .60f) ||
                        !Covered(box, eye, hidden + Vector3.up * 1.08f)) continue;
                    cover = box;
                    return true;
                }
            }
        }
        return false;
    }
}
