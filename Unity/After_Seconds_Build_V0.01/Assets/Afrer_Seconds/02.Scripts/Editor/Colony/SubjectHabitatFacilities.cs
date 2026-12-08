#region 의사코드 Ver 1.0
// 총괄이 SubjectHabitat 씬에서 SubjectHabitatResearchers.Apply, SubjectHabitatRefitC.Apply 뒤에 한 번 호출한다.
// 1. 지역 루트가 Subject Habitat인지 확인하고 X01·R01 방을 찾는다. 다시 실행해도 같은 결과가 되게 이전 결과를 지운다.
// 2. 연구원(X01·R01): CharacterController + GuardMotor + ResearcherWork를 붙인다.
//    2-1. Animator에 컨트롤러가 없으면 GuardLocomotion(Speed 변수)을 넣고 루트 모션을 끈다.
//    2-2. 지금 선 자리를 그 연구원의 "bench" 작업 자리(FacilitySlot)로 만든다.
// 3. 연구 단말: R01 Refit C의 고정 "단말기"에 ResearchTerminal을 붙이고, R01 연구원 쪽 0.7 m 앞에 "terminal" 자리를 둔다.
// 4. 수납장: X01 Refit C의 "구급함 진열"(앞이 열린 상자)에 왼쪽 경첩 문짝을 만들고 FacilityLocker로 연결한다.
//    → 문 앞에 "locker" 자리를 두어 연구원도 수납장 앞에서 일한다.
// 5. 점검표: 지역 안 "점검표" WorldItem에 FacilityDocument(checklist)를 붙인다. 하나도 없으면 단말 옆 책상에 하나 놓는다.
// 6. 보안문은 이미 씬에 있는 ColonySecurityDoor를 그대로 쓴다. (연구원 등급 판정은 런타임 코드에 있음)
// 7. 장면을 dirty로 표시한다. 저장과 Play 확인은 총괄이 한다.
// 8. BakeWork(지역): 배치는 그대로 두고 X01·R01 업무용 내비 데이터만 굽는다. (Apply 끝에서도 호출)
//    8-1. 연구원 발 위치와 그 방의 사용 자리를 감싸는 상자(바닥 -0.5 ~ +2.5 m)를 정한다.
//    8-2. 상자와 겹치는 충돌체 중 트리거·캐릭터·WorldItem·움직이는 강체를 빼고 굽는다. 닫힌 문짝은 벽으로 남는다.
//    8-3. 임시 등록 후 연구원 위치와 각 자리에서 SamplePosition·CalculatePath를 검사해 결과를 로그로 남긴다.
//         자리가 내비 밖(가구 안쪽)이면 1.5 m 안의 가장 가까운 보행 지점으로 옮기고 원래 자리 쪽(시설)을 보게 한다.
//    8-4. 데이터와 작업 반경을 ResearcherWork에 넣는다. 런타임에는 연구원이 켜질 때 등록한다.
#endregion

using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;

// SubjectHabitat 첫 시설 세트(보안문·연구 단말·수납장)와 X01·R01 연구원 업무 연결.
public static class SubjectHabitatFacilities
{
    const string GroupName = "Habitat facilities";
    const string Settings = "Assets/Afrer_Seconds/06.Data/B5_GuardSettings.asset";
    const string Locomotion = "Assets/Afrer_Seconds/07.Animator/Enemy/Controllers/GuardLocomotion.controller";
    const string Researchers = "Habitat researchers";
    const string TerminalPath = "Refit C";          // R01 아래에서 "단말기"를 찾는 묶음
    const string LockerPath = "Refit C/구급함 진열";  // X01 아래 첫 수납장
    const string HingeName = "문 경첩";

    public static void Apply(Transform region)
    {
        if (region && region.name == "Rooms") region = region.parent;
        if (!region || region.name != "Subject Habitat")
            throw new System.ArgumentException("SubjectHabitatFacilities: region must be the Subject Habitat root.");
        var rooms = region.Find("Rooms") ?? throw new System.InvalidOperationException("Missing Rooms");
        Transform Room(string id) => rooms.Cast<Transform>().FirstOrDefault(t => t.name.StartsWith(id + " "))
                                     ?? throw new System.InvalidOperationException("Missing room " + id);
        var x01 = Room("X01");
        var r01 = Room("R01");
        var settings = AssetDatabase.LoadAssetAtPath<GuardSettings>(Settings) ?? throw new System.InvalidOperationException("Missing " + Settings);
        var controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(Locomotion) ?? throw new System.InvalidOperationException("Missing " + Locomotion);
        Physics.SyncTransforms();

        // 1) 이전 결과 정리
        foreach (var room in new[] { x01, r01 })
        {
            var old = room.Find(GroupName);
            if (old) Object.DestroyImmediate(old.gameObject);
        }

        // 2) 연구원
        Researcher(x01, settings, controller);
        var r01Researcher = Researcher(r01, settings, controller);

        // 3) 연구 단말
        var terminalHost = r01.Find(TerminalPath)?.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == "단말기")
                           ?? throw new System.InvalidOperationException("R01 단말기가 없습니다. SubjectHabitatRefitC.Apply를 먼저 실행하세요.");
        var terminalBounds = terminalHost.GetComponent<Collider>().bounds;
        var toward = r01Researcher ? Flat(r01Researcher.position - terminalHost.position) : Flat(-terminalHost.forward);
        if (toward.sqrMagnitude < .01f) toward = Flat(-terminalHost.forward);
        toward.Normalize();
        var standPoint = new Vector3(terminalHost.position.x, r01.position.y, terminalHost.position.z) + toward * (Flat(terminalBounds.extents).magnitude + .7f);
        var terminalSlot = Slot(Group(r01), "Terminal slot", standPoint, -toward, "terminal");
        var terminal = GetOrAdd<ResearchTerminal>(terminalHost.gameObject);
        terminal.Configure(terminalSlot, 0);
        EditorUtility.SetDirty(terminal);

        // 4) 수납장
        var shelf = x01.Find(LockerPath) ?? throw new System.InvalidOperationException("X01 " + LockerPath + "가 없습니다. SubjectHabitatRefitC.Apply를 먼저 실행하세요.");
        var oldHinge = shelf.Find(HingeName);
        if (oldHinge) Object.DestroyImmediate(oldHinge.gameObject);
        var size = ShelfSize(shelf);
        var hinge = new GameObject(HingeName).transform;
        hinge.SetParent(shelf, false);
        hinge.localPosition = new Vector3(-size.x * .5f, 0f, -size.z * .5f - .012f);
        ColonyArt.Box(hinge, "문짝", new Vector3(size.x * .5f, size.y * .5f, 0f), new Vector3(size.x, size.y, .02f), ColonyArt.Surface("paint"));
        // 손잡이는 문짝의 배율을 물려받지 않게 경첩 아래 형제로 둔다.
        ColonyArt.Box(hinge, "손잡이", new Vector3(size.x - .04f, size.y * .5f, -.02f), new Vector3(.02f, .10f, .02f), ColonyArt.Surface("steel"), false);
        var locker = GetOrAdd<FacilityLocker>(shelf.gameObject);
        locker.Configure(hinge, Vector3.up, 105f, shelf, "구급함", 0);
        EditorUtility.SetDirty(locker);
        var lockerStand = shelf.TransformPoint(new Vector3(0f, 0f, -size.z * .5f - .65f));
        lockerStand.y = x01.position.y;
        Slot(Group(x01), "Locker slot", lockerStand, shelf.forward, "locker");

        // 5) 점검표
        var checklists = region.GetComponentsInChildren<WorldItem>(true).Where(w => w.name.Contains("점검표")).ToList();
        if (checklists.Count == 0)
        {
            var side = Vector3.Cross(Vector3.up, toward).normalized;
            var bottom = terminalBounds.center + side * (terminalBounds.extents.x + .25f);
            bottom.y = terminalBounds.min.y;
            var placed = HabitatHandProps.Place(Group(r01), "점검표", bottom, Quaternion.LookRotation(-toward).eulerAngles.y, new Vector3(.23f, .03f, .32f));
            checklists.Add(placed.GetComponent<WorldItem>());
        }
        foreach (var item in checklists)
        {
            GetOrAdd<FacilityDocument>(item.gameObject).Configure(FacilityRecords.Checklist);
            EditorUtility.SetDirty(item.gameObject);
        }

        BakeWork(region);
        EditorSceneManager.MarkSceneDirty(region.gameObject.scene);
        Debug.Log($"SubjectHabitatFacilities: terminal {terminalHost.name}, locker {shelf.name}, checklists {checklists.Count}.");
    }

    // 이미 배치된 씬에서 내비 데이터만 다시 굽는다. 물체를 만들거나 지우지 않는다.
    public static void BakeWork(Transform region)
    {
        if (region && region.name == "Rooms") region = region.parent;
        if (!region || region.name != "Subject Habitat")
            throw new System.ArgumentException("SubjectHabitatFacilities: region must be the Subject Habitat root.");
        var rooms = region.Find("Rooms") ?? throw new System.InvalidOperationException("Missing Rooms");
        Physics.SyncTransforms();
        foreach (var id in new[] { "X01", "R01" })
        {
            var room = rooms.Cast<Transform>().FirstOrDefault(t => t.name.StartsWith(id + " "));
            var actor = room ? room.Find(Researchers)?.Cast<Transform>().FirstOrDefault() : null;
            var work = actor ? actor.GetComponent<ResearcherWork>() : null;
            if (!work) { Debug.LogWarning("BakeWork: " + id + "에 ResearcherWork 연구원이 없습니다."); continue; }
            var slots = room.GetComponentsInChildren<FacilitySlot>(true);
            float floor = actor.position.y;
            var area = new Bounds(actor.position, Vector3.zero);
            foreach (var slot in slots) area.Encapsulate(slot.transform.position);
            float radius = Mathf.Sqrt(slots.Select(sl => (Flat(sl.transform.position - actor.position)).sqrMagnitude).DefaultIfEmpty(0f).Max()) + 1f;
            area.Expand(new Vector3(12f, 0f, 12f));
            area.SetMinMax(new Vector3(area.min.x, floor - .5f, area.min.z), new Vector3(area.max.x, floor + 2.5f, area.max.z));

            var data = BakeArea("Work-" + id, area);
            work.SetNavigation(data, radius);
            EditorUtility.SetDirty(work);
            Report(id, data, actor.position, slots);
        }
        EditorSceneManager.MarkSceneDirty(region.gameObject.scene);
    }

    static NavMeshData BakeArea(string name, Bounds area)
    {
        var sources = new System.Collections.Generic.List<NavMeshBuildSource>();
        foreach (var c in Physics.OverlapBox(area.center, area.extents, Quaternion.identity, ~0, QueryTriggerInteraction.Ignore))
        {
            // 사람·줍는 물건·굴러다니는 강체는 길을 막는 고정물이 아니다.
            if (c is CharacterController || c.GetComponentInParent<WorldItem>() || c.GetComponentInParent<ResearcherWork>()) continue;
            if (c.attachedRigidbody && !c.attachedRigidbody.isKinematic) continue;
            if (c is MeshCollider mc && mc.sharedMesh)
                sources.Add(new NavMeshBuildSource { shape = NavMeshBuildSourceShape.Mesh, sourceObject = mc.sharedMesh, transform = c.transform.localToWorldMatrix });
            else if (c is BoxCollider box)
                sources.Add(new NavMeshBuildSource { shape = NavMeshBuildSourceShape.Box, size = box.size,
                    transform = c.transform.localToWorldMatrix * Matrix4x4.Translate(box.center) });
            else
                sources.Add(new NavMeshBuildSource { shape = NavMeshBuildSourceShape.Box, size = c.bounds.size, transform = Matrix4x4.Translate(c.bounds.center) });
        }
        var settings = NavMesh.GetSettingsByIndex(0);
        string path = ColonyShell.MeshDir + "/" + name + ".asset";
        var data = AssetDatabase.LoadAssetAtPath<NavMeshData>(path);
        bool create = !data;
        if (create) data = new NavMeshData(settings.agentTypeID) { name = name };
        if (!NavMeshBuilder.UpdateNavMeshData(data, settings, sources, area))
            throw new System.InvalidOperationException("Could not bake " + name);
        if (create) AssetDatabase.CreateAsset(data, path);
        else EditorUtility.SetDirty(data);
        return data;
    }

    // 연구원이 쓰는 반경(GuardMotor.Seek와 같은 0.8 m)으로 시작·자리 위치와 경로를 검사한다.
    static void Report(string id, NavMeshData data, Vector3 start, FacilitySlot[] slots)
    {
        var temporary = NavMesh.AddNavMeshData(data);
        try
        {
            const float range = .8f;
            var log = new System.Text.StringBuilder($"BakeWork {id}: ");
            bool ok = NavMesh.SamplePosition(start, out var from, range, NavMesh.AllAreas);
            log.Append(ok ? "start ok" : "START OFF MESH");
            var path = new NavMeshPath();
            foreach (var slot in slots)
            {
                bool on = NavMesh.SamplePosition(slot.transform.position, out var to, range, NavMesh.AllAreas);
                if (!on && NavMesh.SamplePosition(slot.transform.position, out to, 1.5f, NavMesh.AllAreas))
                {
                    var old = slot.transform.position;
                    var face = Flat(old - to.position);
                    Undo.RecordObject(slot.transform, "Snap facility slot");
                    slot.transform.SetPositionAndRotation(to.position, face.sqrMagnitude > .01f ? Quaternion.LookRotation(face) : slot.transform.rotation);
                    log.Append($" | {slot.name}: moved {Vector3.Distance(old, to.position):F2} m");
                    on = true;
                }
                bool reach = ok && on && NavMesh.CalculatePath(from.position, to.position, NavMesh.AllAreas, path) &&
                             path.status == NavMeshPathStatus.PathComplete;
                log.Append($" | {slot.name}: {(on ? (reach ? "ok" : "NO PATH") : "OFF MESH")}");
            }
            Debug.Log(log.ToString());
        }
        finally { temporary.Remove(); }
    }

    // 연구원 한 명을 움직일 수 있게 만들고 현재 자리를 작업 자리로 둔다. 연구원이 없으면 null.
    static Transform Researcher(Transform room, GuardSettings settings, RuntimeAnimatorController controller)
    {
        var actor = room.Find(Researchers)?.Cast<Transform>().FirstOrDefault();
        if (!actor)
        {
            Debug.LogWarning("SubjectHabitatFacilities: " + room.name + "에 연구원이 없습니다. SubjectHabitatResearchers.Apply를 먼저 실행하세요.");
            return null;
        }
        var body = actor.GetComponent<CharacterController>();
        if (!body)
        {
            body = actor.gameObject.AddComponent<CharacterController>();
            body.radius = .30f;
            body.height = 1.80f;
            body.center = new Vector3(0f, .90f, 0f);
        }
        GetOrAdd<GuardMotor>(actor.gameObject);
        var animator = actor.GetComponentInChildren<Animator>();
        if (animator)
        {
            if (!animator.runtimeAnimatorController) animator.runtimeAnimatorController = controller;
            animator.applyRootMotion = false;
            PrefabUtility.RecordPrefabInstancePropertyModifications(animator);
        }
        GetOrAdd<ResearcherWork>(actor.gameObject).Configure(settings, animator, ColonyClearance.Service, "bench", "terminal", "locker");
        Slot(Group(room), actor.name + " bench", actor.position, actor.forward, "bench");
        EditorUtility.SetDirty(actor.gameObject);
        return actor;
    }

    static FacilitySlot Slot(Transform parent, string name, Vector3 stand, Vector3 facing, string kind)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.transform.SetPositionAndRotation(stand, Quaternion.LookRotation(Flat(facing).normalized));
        var slot = go.AddComponent<FacilitySlot>();
        slot.Configure(kind, 0);
        return slot;
    }

    static Transform Group(Transform room)
    {
        var g = room.Find(GroupName);
        if (g) return g;
        g = new GameObject(GroupName).transform;
        g.SetParent(room, false);
        return g;
    }

    // 앞이 열린 상자의 로컬 크기(폭, 높이, 깊이). 뒤판·측판·윗판 위치에서 읽는다.
    static Vector3 ShelfSize(Transform shelf)
    {
        var back = shelf.Find("뒤판") ?? throw new System.InvalidOperationException(shelf.name + "에 뒤판이 없습니다.");
        var top = shelf.Find("윗판") ?? throw new System.InvalidOperationException(shelf.name + "에 윗판이 없습니다.");
        float depth = back.localPosition.z * 2f + .02f;
        return new Vector3(top.localScale.x, top.localPosition.y + .01f, depth);
    }

    // 편집기의 GetComponent는 없을 때 가짜 null을 돌려주므로 ?? 대신 TryGetComponent를 쓴다.
    static T GetOrAdd<T>(GameObject go) where T : Component => go.TryGetComponent(out T c) ? c : go.AddComponent<T>();
    static Vector3 Flat(Vector3 v) => new Vector3(v.x, 0f, v.z);
}
