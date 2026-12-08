using System;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// 수용동(SubjectHabitat) 업무·출입 지점에 기존 CCTV 프리팹을 천장 가까이 매단다.
// 물리 모델 배치만 담당한다. 돔 씬에는 FloorSecurity(관제 담당)가 없어서 SurveillanceCamera는 동작하지 않는다.
public static class SubjectHabitatCameras
{
    #region 의사코드 Ver 1.1
    // 1. 지역 루트(Subject Habitat) 아래 Rooms에서 담당 방을 찾는다.
    // 2. 방마다 이전에 만든 "Surveillance cameras" 묶음을 지운다. (다시 불러도 중복 없음)
    // 3. 감시 대상 지점을 정한다: 문이면 문 안쪽 3m.
    //    업무 설비면 설비 충돌체 상자 밖 0.6m에서, 사람 몸통 캡슐이 들어가는 자리(사용면 앞)를 찾는다.
    //    (Ver 1.0은 설비 중심을 봐서 시야 광선이 설비 자신에 막혔다.)
    // 4. 벽 둘레를 돌며 문을 피하고, 대상에서 5~12m 떨어진 벽 지점을 후보로 고른다.
    // 5. 후보에서 방 안쪽으로 1m 들어가 위로 광선을 쏴 천장(Vault and slab) 높이를 찾는다.
    // 6. 렌즈에서 대상까지 가리는 물체가 없으면 그 자리에 카메라를 매달고 렌즈를 대상 쪽으로 돌린다.
    // 7. 알맞은 자리가 없으면 예외로 알린다. 씬 저장은 총괄이 한다.
    #endregion

    const string Prefab = "Assets/Afrer_Seconds/04.Prefabs/ReportingSecurityCamera.prefab";
    const string GroupName = "Surveillance cameras";
    const float WallInset = 1.0f;   // 벽에서 방 안쪽으로 들어온 거리
    const float Drop = .45f;        // 천장판에서 렌즈 중심까지 (FBX 실측 약 0.45m)

    // 방 ID, 감시 대상(문이면 "door:상대방", 아니면 설비 이름), 카메라 이름
    static readonly (string room, string target, string label)[] Posts =
    {
        ("H01", "Check-in bench", "CCTV H01 check-in"),
        ("H02", "Serving counter", "CCTV H02 serving counter"),
        ("H09", "Tray sorting counter", "CCTV H09 tray sorting"),
        ("X01", "door:H01", "CCTV X01 habitat entry"),
        ("X01", "door:R01", "CCTV X01 staff exit"),
    };

    public static void Apply(Transform region)
    {
        if (!region) throw new ArgumentNullException(nameof(region));
        var rooms = region.Find("Rooms");
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(Prefab);
        if (!rooms || !prefab) throw new InvalidOperationException("Missing Rooms or " + Prefab);
        var plan = ColonyBuilder.ReadPlan();

        // 같은 방을 두 번 비우지 않도록 먼저 한꺼번에 정리한다.
        foreach (var id in Posts.Select(p => p.room).Distinct())
        {
            var old = Shell(rooms, id).Find(GroupName);
            if (old) UnityEngine.Object.DestroyImmediate(old.gameObject);
        }
        Physics.SyncTransforms();

        foreach (var post in Posts)
        {
            var room = plan.rooms.Single(r => r.id == post.room);
            var shell = Shell(rooms, post.room);
            var vault = shell.Find("Vault and slab")?.GetComponent<MeshCollider>();
            if (!vault) throw new InvalidOperationException("Missing vault collider in " + post.room);
            Vector3 target = Target(region, shell, room, post.target);

            if (!FindMount(region, shell, room, vault, target, out var mount, out var facing))
                throw new InvalidOperationException("No ceiling mount with clear view in " + post.room + " for " + post.target);

            var group = shell.Find(GroupName) ?? ColonyArt.Group(shell, GroupName);
            var camera = (GameObject)PrefabUtility.InstantiatePrefab(prefab, group);
            camera.name = post.label;
            camera.transform.SetPositionAndRotation(mount, facing);
            PrefabUtility.RecordPrefabInstancePropertyModifications(camera.transform);
            Physics.SyncTransforms();
        }
        EditorSceneManager.MarkSceneDirty(region.gameObject.scene);
    }

    static Transform Shell(Transform rooms, string id)
    {
        foreach (Transform child in rooms)
            if (child.name.StartsWith(id + " ")) return child;
        throw new InvalidOperationException("Missing room " + id);
    }

    // 방 기준 좌표의 감시 지점. 문은 방 안쪽으로 3m 들어온 통행 지점을 본다.
    // 설비는 중심이 아니라, 설비 충돌체 바로 앞에서 사람이 실제로 설 수 있는 자리를 본다.
    static Vector3 Target(Transform region, Transform shell, ColonyRoom room, string target)
    {
        if (target.StartsWith("door:"))
        {
            var door = room.doors.Single(d => d.to == target.Substring(5));
            return door.at - door.direction.normalized * 3f;
        }
        int index = Array.FindIndex(room.fixtures, f => f.label == target);
        if (index < 0) throw new InvalidOperationException("Missing fixture " + target + " in " + room.id);
        var anchor = shell.Find($"Furnishings/{index + 1:00} {target}");
        var solids = anchor ? anchor.GetComponentsInChildren<Collider>().Where(c => !c.isTrigger && c.enabled).ToArray() : new Collider[0];
        if (solids.Length == 0) throw new InvalidOperationException("Missing fixture collider " + target + " in " + room.id);
        var bounds = solids[0].bounds;
        foreach (var c in solids) bounds.Encapsulate(c.bounds);

        // 방 중심 쪽 면부터 시계 방향으로 돌며, 설비 상자 밖 0.6m에 몸통 캡슐이 들어가는 첫 자리를 쓴다.
        Vector3 inward = Flat(shell.position - bounds.center);
        if (inward.sqrMagnitude < .01f) inward = Vector3.forward;
        float floor = shell.position.y;
        for (int step = 0; step < 16; step++)
        {
            int turn = (step + 1) / 2 * (step % 2 == 0 ? 1 : -1);   // 0, -1, +1, -2, +2 ... (22.5도씩)
            Vector3 dir = Quaternion.Euler(0f, turn * 22.5f, 0f) * inward.normalized;
            float exit = Mathf.Min(
                Mathf.Abs(dir.x) > 1e-4f ? bounds.extents.x / Mathf.Abs(dir.x) : float.PositiveInfinity,
                Mathf.Abs(dir.z) > 1e-4f ? bounds.extents.z / Mathf.Abs(dir.z) : float.PositiveInfinity);
            Vector3 stand = Flat(bounds.center) + dir * (exit + .6f);
            stand.y = floor;
            if (CanStand(region, stand)) return shell.InverseTransformPoint(stand);
        }
        throw new InvalidOperationException("No standing point in front of " + target + " in " + room.id);
    }

    // 반경 0.3m, 무릎~머리(0.35~1.7m) 캡슐이 지역 안 충돌체와 겹치지 않으면 설 수 있다고 본다.
    static bool CanStand(Transform region, Vector3 feet)
    {
        return !Physics.OverlapCapsule(feet + Vector3.up * .65f, feet + Vector3.up * 1.4f, .3f, ~0, QueryTriggerInteraction.Ignore)
            .Any(c => c.transform.IsChildOf(region));
    }

    static bool FindMount(Transform region, Transform shell, ColonyRoom room, MeshCollider vault, Vector3 target,
        out Vector3 mount, out Quaternion facing)
    {
        mount = default;
        facing = default;
        // 대상에서 7m 안팎인 벽부터 시도한다.
        var candidates = Enumerable.Range(0, 360)
            .Select(i => ColonyShell.Outline(room, i * Mathf.PI / 180f))
            .Where(w => !NearDoor(room, w))
            .Select(w => (wall: w, d: Flat(w - target).magnitude))
            .Where(c => c.d >= 5f && c.d <= 12f)
            .OrderBy(c => Mathf.Abs(c.d - 7f));

        Vector3 seen = shell.TransformPoint(target + Vector3.up);
        foreach (var c in candidates)
        {
            Vector3 inward = Flat(-c.wall).normalized;   // 방 중심 쪽
            Vector3 floor = shell.TransformPoint(c.wall + inward * WallInset);
            if (!vault.Raycast(new Ray(floor + Vector3.up * .5f, Vector3.up), out var hit, 9f) || hit.normal.y > -.2f)
                continue;
            float height = hit.point.y - floor.y;
            if (height < 3f || height > 7f) continue;

            Vector3 look = Flat(seen - hit.point);
            if (look.sqrMagnitude < .01f) continue;
            Vector3 lens = hit.point + Vector3.down * Drop + look.normalized * .5f;
            if (Blocked(region, lens, seen)) continue;

            mount = hit.point;
            facing = Quaternion.LookRotation(look);
            return true;
        }
        return false;
    }

    // 문 개구부와 문틀 주변(문 반폭 x1.32 + 1.5m)은 피한다.
    static bool NearDoor(ColonyRoom room, Vector3 wall)
        => room.doors.Any(d => Flat(d.at - wall).magnitude < d.half * 1.32f + 1.5f);

    static bool Blocked(Transform region, Vector3 from, Vector3 to)
    {
        Vector3 ray = to - from;
        return Physics.RaycastAll(from, ray.normalized, ray.magnitude, ~0, QueryTriggerInteraction.Ignore)
            .Any(h => h.transform.IsChildOf(region));
    }

    static Vector3 Flat(Vector3 v) => new Vector3(v.x, 0f, v.z);
}
