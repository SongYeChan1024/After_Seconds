#region 의사코드 Ver 1.0
// 1. 받은 지역 루트가 SubjectHabitat 씬의 것인지 확인하고, 아래의 Rooms를 찾는다.
// 2. 맡은 작업대(X01 실험 준비대 02, R01 인계 데스크)마다
//    2-1. 방 아래 "Habitat researchers" 묶음이 있으면 지우고 새로 만든다. (다시 실행해도 한 명만 남는다)
//    2-2. 작업대 렌더러 경계를 합쳐 네 면을 구하고, 긴 면부터 서 있을 자리를 고른다.
//    2-3. 그 자리와 뒤쪽 통행 자리에 지역 충돌체가 없으면 연구원을 세우고 작업대 쪽을 보게 한다.
// 3. 신고·도주(ResearcherWitness)는 붙이지 않는다. 돔에는 FloorSecurity가 없어 Bind되지 않기 때문이다.
#endregion

using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// SubjectHabitat 연구원 배치. 기존 정지 자세 모델(AS_V03_Researcher)을 업무면 앞에 세운다.
public static class SubjectHabitatResearchers
{
    const string Prefab = "Assets/Afrer_Seconds/05.Model/Enemy/AS_V03_Researcher.prefab";
    const string GroupName = "Habitat researchers";
    const float Gap = .40f;        // 작업대 가장자리에서 발까지 거리
    const float PassBehind = .90f; // 연구원 뒤로 사람이 지나갈 여유
    const float BodyRadius = .30f;
    const float Height = 1.80f;

    // 방 번호, 방 아래 작업대 경로
    static readonly (string room, string desk)[] Stations =
    {
        ("X01", "Activity islands/Trial preparation bench 02"),
        ("R01", "Furnishings/01 Handoff desk"),
    };

    public static void Apply(Transform region)
    {
        if (region && region.name == "Rooms") region = region.parent;
        if (!region || region.name != "Subject Habitat")
        {
            Debug.LogWarning("SubjectHabitatResearchers: skipped, region must belong to the SubjectHabitat scene.");
            return;
        }
        var rooms = region.Find("Rooms");
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(Prefab);
        if (!rooms || !prefab)
        {
            throw new System.InvalidOperationException("SubjectHabitatResearchers: missing Rooms or researcher prefab.");
        }

        Physics.SyncTransforms(); // 편집 모드에서 충돌 검사를 하기 전 위치를 맞춘다
        int placed = 0;
        foreach (var (id, deskPath) in Stations)
        {
            var room = rooms.Cast<Transform>().FirstOrDefault(t => t.name.StartsWith(id + " "));
            var desk = room ? room.Find(deskPath) : null;
            if (!desk) throw new System.InvalidOperationException($"Missing researcher station {id}/{deskPath}.");

            var old = room.Find(GroupName);
            if (old) Object.DestroyImmediate(old.gameObject);

            if (!FindStand(region, room, desk, out var feet, out var face))
            {
                throw new System.InvalidOperationException($"No clear standing side at {id}/{deskPath}.");
            }
            var group = new GameObject(GroupName).transform;
            group.SetParent(room, false);
            var actor = (GameObject)PrefabUtility.InstantiatePrefab(prefab, group);
            actor.name = "Researcher " + id;
            actor.transform.SetPositionAndRotation(feet, Quaternion.LookRotation(face));
            PrefabUtility.RecordPrefabInstancePropertyModifications(actor.transform);
            placed++;
        }
        EditorSceneManager.MarkSceneDirty(region.gameObject.scene);
        Debug.Log($"SubjectHabitatResearchers: {placed}/{Stations.Length} researchers placed.");
    }

    // 작업대 네 면 중 긴 면부터, 선 자리와 뒤 통행 자리가 모두 비어 있는 첫 면을 고른다.
    static bool FindStand(Transform region, Transform room, Transform desk, out Vector3 feet, out Vector3 face)
    {
        var renderers = desk.GetComponentsInChildren<Renderer>();
        feet = face = default;
        if (renderers.Length == 0) return false;
        var bounds = renderers[0].bounds;
        foreach (var r in renderers) bounds.Encapsulate(r.bounds);

        // 긴 면은 짧은 축 방향으로 나가는 면이다.
        bool longAlongX = bounds.size.x >= bounds.size.z;
        var sides = longAlongX
            ? new[] { Vector3.forward, Vector3.back, Vector3.right, Vector3.left }
            : new[] { Vector3.right, Vector3.left, Vector3.forward, Vector3.back };
        float floor = room.position.y;
        foreach (var side in sides)
        {
            float reach = Vector3.Scale(bounds.extents, side).magnitude + Gap;
            var spot = bounds.center + side * reach;
            spot.y = floor;
            if (!Fits(region, desk, spot) || !Fits(region, desk, spot + side * PassBehind)) continue;
            feet = spot;
            face = -side;
            return true;
        }
        return false;
    }

    // 사람 크기 캡슐이 지역 충돌체(작업대 자신 제외)와 겹치지 않으면 선 수 있다.
    static bool Fits(Transform region, Transform desk, Vector3 feet)
    {
        var a = feet + Vector3.up * (BodyRadius + .09f);
        var b = feet + Vector3.up * (Height - BodyRadius);
        return !Physics.OverlapCapsule(a, b, BodyRadius, ~0, QueryTriggerInteraction.Collide)
            .Any(hit => hit.transform.IsChildOf(region) && !hit.transform.IsChildOf(desk));
    }
}
