using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;

#region 의사코드 Ver 1.0
// 1. 수용동 지역 루트에서 배식 통로(H02-H09)의 바닥 충돌체와 화물 충돌체를 찾는다.
// 2. 전에 만든 순찰 경비를 지워서, 여러 번 호출해도 경비가 한 명만 남게 한다.
// 3. 통로 바닥만 굽고 화물 자리는 걷지 못하게 뚫어 순찰용 내비 데이터를 만든다.
// 4. 통로 중심선에서 양 끝 문으로부터 6m 떨어진 출발·반환 지점과 그 사이 경유점을 고른다.
// 5. 모든 지점이 바닥 위에 있고, 이웃한 두 지점 사이를 실제로 걸어갈 수 있는지 확인한다.
// 6. 기존 배식 경비 프리팹을 출발 지점에 놓고 왕복 경로를 HabitatPatrolBinding에 기록한다.
#endregion
public static class SubjectHabitatGuards
{
    const string Prefab = "Assets/Afrer_Seconds/04.Prefabs/B5_MealGuard.prefab";
    const string Route = "H02-H09";
    const string ActorName = "Habitat patrol " + Route;
    // 문 감지 상자(깊이 7m)의 절반보다 멀리 돌아서, 순찰 중인 경비가 문을 열지 않게 한다.
    const float DoorMargin = 6f;

    public static void Apply(Transform region)
    {
        if (region.name != "Subject Habitat") return;
        var tunnel = region.Find("Passages/" + Route);
        var floor = tunnel ? tunnel.GetComponentInChildren<MeshCollider>() : null;
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(Prefab);
        if (!floor || !prefab) throw new InvalidOperationException("Missing floor or guard prefab in " + Route);
        var cargo = tunnel.Find("Cargo lay-bys");
        var props = tunnel.Find("Refit B");
        var boxes = new[] { cargo, props }.Where(t => t)
            .SelectMany(t => t.GetComponentsInChildren<BoxCollider>())
            .Where(b => b.enabled && !b.isTrigger && !b.GetComponentInParent<WorldItem>()).ToArray();

        // 다시 호출했을 때 경비가 겹치지 않도록 이전 결과를 먼저 지운다.
        foreach (var old in tunnel.Cast<Transform>().Where(t => t.name == ActorName).ToList())
            UnityEngine.Object.DestroyImmediate(old.gameObject);

        var link = ColonyBuilder.ReadPlan().links.Single(l => l.a + "-" + l.b == Route);
        Physics.SyncTransforms();
        var navigation = Bake(floor, boxes);
        var temporary = NavMesh.AddNavMeshData(navigation);
        try
        {
            var feet = Stops(floor, link.points);
            // 왕복: 끝에 닿으면 중간 경유점을 거꾸로 지나 출발 지점으로 돌아온다.
            var lap = feet.Concat(Enumerable.Range(1, feet.Count - 2).Select(i => feet[feet.Count - 1 - i])).ToArray();
            var lookouts = lap.Select((_, i) => i == 0 || i == feet.Count - 1).ToArray();

            var actor = (GameObject)PrefabUtility.InstantiatePrefab(prefab, tunnel);
            actor.name = ActorName;
            actor.transform.SetPositionAndRotation(lap[0], Quaternion.LookRotation(Vector3.ProjectOnPlane(lap[1] - lap[0], Vector3.up)));
            PrefabUtility.RecordPrefabInstancePropertyModifications(actor.transform);
            var patrol = actor.AddComponent<HabitatPatrolBinding>();
            patrol.navigation = navigation;
            patrol.route = lap;
            patrol.lookouts = lookouts;
            Debug.Log($"{ActorName}: {feet.Count} stops, start {lap[0]}, turn {feet[feet.Count - 1]}");
        }
        finally
        {
            temporary.Remove();
        }
        if (region.gameObject.scene.IsValid()) EditorSceneManager.MarkSceneDirty(region.gameObject.scene);
    }

    // 통로 누적 거리를 재서 양 끝 여유를 뺀 구간의 중심선 점만 고른 뒤, 바닥에 붙이고 보행 가능 여부를 검사한다.
    static List<Vector3> Stops(MeshCollider floor, Vector3[] path)
    {
        var along = new float[path.Length];
        for (int i = 1; i < path.Length; i++) along[i] = along[i - 1] + Vector3.Distance(path[i - 1], path[i]);
        float end = along[along.Length - 1] - DoorMargin;
        if (end - DoorMargin < 10f) throw new InvalidOperationException(Route + " is too short to patrol");

        var centre = new List<Vector3> { At(path, along, DoorMargin) };
        for (int i = 0; i < path.Length; i++)
            if (along[i] > DoorMargin + 1f && along[i] < end - 1f) centre.Add(path[i]);
        centre.Add(At(path, along, end));

        var feet = new List<Vector3>();
        var navPath = new NavMeshPath();
        foreach (var point in centre)
        {
            var ray = new Ray(point + Vector3.up * 1.5f, Vector3.down);
            if (!floor.Raycast(ray, out var hit, 3f) || hit.normal.y < .75f ||
                !NavMesh.SamplePosition(hit.point, out var ground, .5f, NavMesh.AllAreas))
                throw new InvalidOperationException("Patrol stop off the walkable floor in " + Route + " at " + point);
            if (feet.Count > 0 && (!NavMesh.CalculatePath(feet[feet.Count - 1], ground.position, NavMesh.AllAreas, navPath) ||
                navPath.status != NavMeshPathStatus.PathComplete))
                throw new InvalidOperationException("Patrol leg blocked in " + Route + " near " + point);
            feet.Add(ground.position);
        }
        return feet;
    }

    static Vector3 At(Vector3[] path, float[] along, float distance)
    {
        int i = Array.FindIndex(along, d => d >= distance);
        return Vector3.Lerp(path[i - 1], path[i], Mathf.InverseLerp(along[i - 1], along[i], distance));
    }

    // shortcut: ColonyWatchPosts.Bake와 같은 방식을 복사함(그쪽은 private·공용 소유). 공용화하면 이쪽을 지운다.
    static NavMeshData Bake(MeshCollider floor, BoxCollider[] boxes)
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
            string path = ColonyShell.MeshDir + "/Patrol-" + Route + ".asset";
            var data = AssetDatabase.LoadAssetAtPath<NavMeshData>(path);
            bool create = !data;
            if (create) data = new NavMeshData(settings.agentTypeID) { name = "Patrol-" + Route };
            if (!NavMeshBuilder.UpdateNavMeshData(data, settings, sources, size))
                throw new InvalidOperationException("Could not bake patrol navigation: " + Route);
            if (create) AssetDatabase.CreateAsset(data, path);
            else EditorUtility.SetDirty(data);
            return data;
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(slab);
        }
    }
}
