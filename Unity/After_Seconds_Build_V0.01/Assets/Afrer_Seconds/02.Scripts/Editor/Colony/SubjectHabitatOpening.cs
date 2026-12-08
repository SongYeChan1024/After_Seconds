using System;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

#region 의사코드 Ver 1.0
// 1. 수용동 지역 루트에서 H06 방을 찾고, 전에 만든 "H06 opening" 묶음을 지운다. (여러 번 호출해도 한 벌만 남는다)
// 2. 실험 자리(A)와 직원 자리(B)의 바닥을 찾는다. 두 자리 사이 바닥 위 1.0 m에 배식구 기준점을 둔다.
//    배식구의 정면(forward)은 직원 쪽을 향한다. B5MealOpening이 이 방향으로 식판을 밀어낸다.
// 3. 기존 배식 경비 프리팹을 B에 A를 바라보게, 기존 식판 프리팹을 배식구 앞에 놓는다.
// 4. 두 자리에 사람이 설 공간이 있는지, 배식구에서 경비 가슴까지 식판 길이 막히지 않았는지 검사한다.
//    하나라도 실패하면 만든 묶음을 지우고 이유를 알린다.
// 5. 기존 B5MealOpening과 새 H06OpeningDirector를 붙이고 참조를 연결한다. 선반 시작 카드는 오프닝이 대신한다.
#endregion
public static class SubjectHabitatOpening
{
    const string GuardPrefab = "Assets/Afrer_Seconds/04.Prefabs/B5_MealGuard.prefab";
    const string TrayPrefab = "Assets/Afrer_Seconds/04.Prefabs/Items/MealTray.prefab";
    public const string GroupName = "H06 opening";
    // C 도면 시안의 A(실험 자리)·B(직원 자리) 월드 X/Z. 실제 통과·지지는 확인 전이라 인자로 바꿀 수 있다.
    public static readonly Vector2 SubjectXZ = new Vector2(-144.6f, -200.6f);
    public static readonly Vector2 StaffXZ = new Vector2(-144.6f, -197.6f);
    const float HatchHeight = 1.0f;
    const float BodyRadius = .35f;

    public static void Apply(Transform region) => Apply(region, SubjectXZ, StaffXZ);

    public static void Apply(Transform region, Vector2 subjectXZ, Vector2 staffXZ)
    {
        if (!region || region.name != "Subject Habitat")
            throw new ArgumentException("Expected the Subject Habitat region.", nameof(region));
        var rooms = region.Find("Rooms");
        var shell = rooms ? rooms.Cast<Transform>().FirstOrDefault(t => t.name.StartsWith("H06 ")) : null;
        var guardPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(GuardPrefab);
        var trayPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(TrayPrefab);
        if (!shell || !guardPrefab || !trayPrefab) throw new InvalidOperationException("Missing H06 room, meal guard or meal tray prefab.");

        var old = shell.Find(GroupName);
        if (old) UnityEngine.Object.DestroyImmediate(old.gameObject);
        Physics.SyncTransforms();

        Vector3 subject = Floor(shell, subjectXZ), staff = Floor(shell, staffXZ);
        Vector3 outward = Vector3.ProjectOnPlane(staff - subject, Vector3.up);
        if (outward.magnitude < 1.5f) throw new InvalidOperationException("Subject and staff positions are closer than 1.5 m.");
        outward.Normalize();

        var group = new GameObject(GroupName).transform;
        group.SetParent(shell, true);
        try
        {
            var feet = Marker(group, "Subject feet", subject, outward);
            var hatch = Marker(group, "Serving hatch", Vector3.Lerp(subject, staff, .5f) + Vector3.up * HatchHeight, outward);
            var post = Marker(group, "Corridor post", staff + outward * 1.5f, -outward);

            var guard = (GameObject)PrefabUtility.InstantiatePrefab(guardPrefab, group);
            guard.name = "Meal guard";
            guard.transform.SetPositionAndRotation(staff, Quaternion.LookRotation(-outward));
            var tray = (GameObject)PrefabUtility.InstantiatePrefab(trayPrefab, group);
            tray.name = "Opening meal tray";
            tray.transform.SetPositionAndRotation(hatch.position + outward * .66f + Vector3.up * .1f, hatch.rotation);
            Physics.SyncTransforms();

            Fits(group, subject, "subject (A)");
            Fits(group, staff, "staff (B)");
            // 식판은 실험 쪽 0.5 m에서 출발해 배식구를 지나 경비 가슴에 닿아야 한다.
            Vector3 from = hatch.position - outward * .5f, to = staff + Vector3.up * 1.1f;
            var blocker = Physics.RaycastAll(from, (to - from).normalized, (to - from).magnitude, ~0, QueryTriggerInteraction.Ignore)
                .Where(h => !h.transform.IsChildOf(group)).OrderBy(h => h.distance).FirstOrDefault();
            if (blocker.collider) throw new InvalidOperationException("Tray path blocked by " + Path(blocker.transform, region));

            var opening = group.gameObject.AddComponent<B5MealOpening>();
            var so = new SerializedObject(opening);
            so.FindProperty("insideFeet").objectReferenceValue = feet;
            so.FindProperty("hatch").objectReferenceValue = hatch;
            so.FindProperty("corridorPost").objectReferenceValue = post;
            so.FindProperty("mealGuard").objectReferenceValue = guard.GetComponent<GuardPresenter>();
            so.FindProperty("tray").objectReferenceValue = tray.GetComponent<WorldItem>();
            so.ApplyModifiedPropertiesWithoutUndo();

            var director = group.gameObject.AddComponent<H06OpeningDirector>();
            var ds = new SerializedObject(director);
            ds.FindProperty("opening").objectReferenceValue = opening;
            var starter = shell.Find(ColonyClearanceSetup.StarterName);
            ds.FindProperty("starterCard").objectReferenceValue = starter ? starter.gameObject : null;
            var retire = ds.FindProperty("retireOnReturn");
            retire.arraySize = 2;
            retire.GetArrayElementAtIndex(0).objectReferenceValue = guard;
            retire.GetArrayElementAtIndex(1).objectReferenceValue = tray;
            ds.ApplyModifiedPropertiesWithoutUndo();
            if (!guard.GetComponent<GuardPresenter>() || !tray.GetComponent<WorldItem>())
                throw new InvalidOperationException("Meal guard or tray prefab lost its GuardPresenter / WorldItem.");
            if (starter) starter.gameObject.SetActive(false);
            Debug.Log($"H06 opening: subject {subject}, staff {staff}, hatch {hatch.position}, starter card {(starter ? "replaced" : "not found")}");
        }
        catch
        {
            UnityEngine.Object.DestroyImmediate(group.gameObject);
            throw;
        }
        if (region.gameObject.scene.IsValid()) EditorSceneManager.MarkSceneDirty(region.gameObject.scene);
    }

    // H06 바닥 높이 근처에서 아래로 쏴 실제 바닥 면을 찾는다.
    static Vector3 Floor(Transform shell, Vector2 xz)
    {
        var top = new Vector3(xz.x, shell.position.y + 1.2f, xz.y);
        var hit = Physics.RaycastAll(top, Vector3.down, 2.4f, ~0, QueryTriggerInteraction.Ignore)
            .Where(h => h.normal.y > .75f).OrderBy(h => h.distance).FirstOrDefault();
        if (!hit.collider) throw new InvalidOperationException($"No floor under ({xz.x}, {xz.y}) in H06.");
        return hit.point + Vector3.up * .02f;
    }

    static void Fits(Transform group, Vector3 feet, string label)
    {
        var a = feet + Vector3.up * (BodyRadius + .08f);
        var b = feet + Vector3.up * (1.8f - BodyRadius);
        var hit = Physics.OverlapCapsule(a, b, BodyRadius, ~0, QueryTriggerInteraction.Ignore)
            .FirstOrDefault(c => !c.transform.IsChildOf(group));
        if (hit) throw new InvalidOperationException($"No standing room at {label} {feet}: {hit.name}");
    }

    static Transform Marker(Transform parent, string name, Vector3 position, Vector3 forward)
    {
        var t = new GameObject(name).transform;
        t.SetParent(parent, false);
        t.SetPositionAndRotation(position, Quaternion.LookRotation(forward));
        return t;
    }

    static string Path(Transform t, Transform root)
    {
        var name = t.name;
        while (t.parent && t.parent != root) { t = t.parent; name = t.name + "/" + name; }
        return name;
    }
}
