using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

#region 의사코드 Ver 1.3
// 1. Model(label): 손에 드는 소품 이름(산소통·밸브·베개·세탁물 자루·소화기·비상키트·국통·수건 5종)을 보고 HabitatKit 모델 경로를 돌려준다.
//      HabitatHandProps.Place(..., modelPath)의 마지막 인자로 넘긴다. 해당 없으면 null(기존 규칙 그대로).
// 2. Furniture(label): 가구 이름(쓰레기통·폐기물 통·병상·자루 더미·식판 회수통·소화기 거치대)을 보고 LOD 프리팹이나 모델 경로를 돌려준다.
//      ColonyArt.Model의 assetPath로 넘긴다. LOD 프리팹이 없으면 그 자리에서 만든다.
// 3. BuildPrefabs(): 라이너 쓰레기통과 세탁물 자루를 LOD0/LOD1 두 단계 LODGroup 프리팹으로 저장한다. (다시 실행하면 덮어쓴다)
// 4. ApplyWalls(region): Rooms·Passages 아래 "Refit wall"·"Refit low wall" 조각과 가동부에 재질을 입힌다.
//      가동부(Pocket door leaf, Serving hatch)           → HabitatMoving (경고 사선 테두리)
//      사용 위치(배식구 턱·창턱·문/게이트 머리, 낮은 벽) → HabitatTrim_Use (닳은 스테인리스 + 노란 표시선)
//      나머지 고정 벽 → 구역 재질 (H06·H08 의료, X 실험, R 직원, 그 밖의 H 생활, 통로)
//      구역 재질은 2.4m 폭 무늬 띠의 네 구간(기본·_V1·_V2·_V3) 중 하나를 쓴다. 벽 위치(0.6m 칸)와 방 이름으로 고르므로
//      이웃한 조각은 다른 구간이 되고, 다시 실행해도 같은 조각은 같은 구간이 된다.
// 5. 바꾼 개수를 로그로 남긴다.
// 6. Model(label, parent, at): 그냥 "수건"이면 놓인 자리(부모 이름·받침 가구·주변 가구·방)를 읽어 5종 중 하나로 고정 배정한다.
//      회수·바구니 → 사용한 수건, 샤워·세면 → 손수건, 환자복·병상·회복(H08·X01) → 말아둔 수건, 선반·카트 → 쌓은 수건, 그 밖 → 접은 수건
// 7. ApplyExtinguishers(region): 벽 소화기함(Refit A "소화기"·"소화기함", Refit C "소화기함", Refit B "벽부착 소화기함") 자리마다
//      가장 가까운 벽을 찾아 실제 치수 거치대(0.15×0.34m, 받침 바닥 높이 0.80m)를 달고, 소화기를 받침 위에 올린다.
//      소화기는 HabitatHandProps 휴대물(실제 치수)이라 F로 떼어 가면 빈 거치대가 남는다. 소화기함 본체는 지우지 않고 끈다.
//      다시 실행하면 이전 거치대 묶음을 지우고 같은 자리에 다시 만든다.
// 8. RefreshPortables(region): 저장된 씬의 키트 휴대물(수건·소화기 등)을 같은 부모·좌표·회전·이름으로 새 프리팹(비율 유지·수건 배정)으로 바꾼다.
//      이미 최신 프리팹이면 건너뛴다.
// 9. ApplyToOpenScene(): 열린 씬의 Subject Habitat에 8 → 7 → 4 순서로 적용하고 씬을 변경 상태로만 표시한다. 저장은 하지 않는다.
#endregion

// 수용동 전용 에셋 매핑과 벽 재질 적용 진입점. 공용 HabitatHandProps·씬은 건드리지 않고, 호출은 총괄이 한다.
public static class HabitatAssetKit
{
    public const string Kit = "Assets/Afrer_Seconds/05.Model/Props/HabitatKit/";

    static bool Has(string value, params string[] words)
    {
        foreach (string word in words) if (value.Contains(word)) return true;
        return false;
    }

    public static bool IsKit(string path) => path != null && path.StartsWith(Kit);

    // 6. 놓이는 자리를 함께 보는 선택 (HabitatHandProps.Place가 부른다)
    public static string Model(string label, Transform parent, Vector3 at)
    {
        if (label == "수건") return Kit + Towel(Context(parent, at)) + ".fbx";
        return Model(label);
    }

    static string Towel(string place)
    {
        if (Has(place, "회수", "빨랫감", "바구니", "수거", "세탁")) return "Towel_Used";
        if (Has(place, "샤워", "세면", "위생")) return "Towel_Hand";
        if (Has(place, "환자복", "병상", "회복", "H08", "X01")) return "Towel_Rolled";
        if (Has(place, "선반", "랙", "진열", "카트", "보관")) return "Towel_Stack";
        return "Towel_Folded";
    }

    // 부모 이름 사슬 + 바로 아래 받침 + 가장 가까운 가구(휴대물 제외)의 이름을 이어 붙인다.
    static string Context(Transform parent, Vector3 at)
    {
        var text = new System.Text.StringBuilder();
        void Chain(Transform t, int depth)
        {
            for (int i = 0; t && i < depth; i++, t = t.parent) text.Append(t.name).Append('|');
        }
        Chain(parent, 6);
        Physics.SyncTransforms();
        Collider support = null; float best = float.MaxValue;
        foreach (var hit in Physics.RaycastAll(at + Vector3.up * .3f, Vector3.down, .6f, ~0, QueryTriggerInteraction.Ignore))
            if (!hit.collider.GetComponentInParent<WorldItem>() && hit.distance < best) { best = hit.distance; support = hit.collider; }
        if (support) Chain(support.transform, 3);
        Collider near = null; best = float.MaxValue;
        foreach (var c in Physics.OverlapSphere(at, .8f, ~0, QueryTriggerInteraction.Ignore))
        {
            if (c == support || c.GetComponentInParent<WorldItem>() || c.name.StartsWith("Refit ")) continue;
            // 오목 MeshCollider는 ClosestPoint를 지원하지 않으므로 바운드로 거리를 잰다.
            bool exact = !(c is MeshCollider mc) || mc.convex;
            float d = ((exact ? c.ClosestPoint(at) : c.bounds.ClosestPoint(at)) - at).sqrMagnitude;
            if (d < best) { best = d; near = c; }
        }
        if (near) Chain(near.transform, 3);
        return text.ToString();
    }

    // 1. 손에 드는 소품
    public static string Model(string label)
    {
        if (string.IsNullOrEmpty(label)) return null;
        if (Has(label, "밸브")) return Kit + "OxygenTank_Valve.fbx";
        if (Has(label, "산소통") && !Has(label, "랙", "거치")) return Kit + "OxygenTank.fbx";
        if (Has(label, "베개")) return Kit + "Pillow.fbx";
        if (label == "회수 통") return Kit + "TrayReturnBin.fbx";
        if (label == "자루" || Has(label, "세탁물 자루", "빨랫감 자루")) return Kit + "LaundrySack.fbx";
        if (Has(label, "소화기") && !Has(label, "거치대", "소화기함")) return Kit + "FireExtinguisher.fbx";   // 거치대는 따로 남는다
        if (Has(label, "비상키트", "비상 키트", "구급함")) return Kit + "EmergencyKit.fbx";
        if (Has(label, "국통")) return Kit + "SoupPot.fbx";
        if (Has(label, "수건"))
        {
            // 수건 5종: 이름의 수식어로 고르고, 수식어가 없으면 접은 수건
            if (Has(label, "더미", "묶음", "쌓은")) return Kit + "Towel_Stack.fbx";
            if (Has(label, "말아", "롤")) return Kit + "Towel_Rolled.fbx";
            if (Has(label, "사용한", "젖은", "구겨진")) return Kit + "Towel_Used.fbx";
            if (Has(label, "손수건", "작은", "핸드")) return Kit + "Towel_Hand.fbx";
            return Kit + "Towel_Folded.fbx";
        }
        return null;
    }

    // 2. 바닥에 놓는 가구
    public static string Furniture(string label)
    {
        if (string.IsNullOrEmpty(label)) return null;
        if (Has(label, "쓰레기통", "휴지통", "폐기물 통")) return Prefab("WasteBin_Lined");
        if (Has(label, "병상")) return Kit + "MedicalBed_Soft.fbx";
        if (Has(label, "자루 더미")) return Prefab("LaundrySack");
        if (Has(label, "식판 회수통", "식판 회수 용기")) return Kit + "TrayReturnBin.fbx";
        if (Has(label, "소화기 거치대")) return Kit + "ExtinguisherBracket.fbx";   // 벽걸이: 바닥 기준 배치이므로 호출 쪽에서 높이를 준다
        return null;
    }

    static string Prefab(string name)
    {
        string path = Kit + name + ".prefab";
        if (!AssetDatabase.LoadAssetAtPath<GameObject>(path)) BuildPrefabs();
        return path;
    }

    // 3. LOD 프리팹
    public static void BuildPrefabs()
    {
        SaveLod("WasteBin_Lined", Kit + "WasteBin_Lined_L0.fbx", Kit + "WasteBin_Lined_L1.fbx");
        SaveLod("LaundrySack", Kit + "LaundrySack.fbx", Kit + "LaundrySack_LOD1.fbx");
    }

    static void SaveLod(string name, string lod0, string lod1)
    {
        var root = new GameObject(name);
        try
        {
            var levels = new List<LOD>();
            float[] heights = { .18f, .015f };   // 화면 높이 18% 아래로 LOD1, 1.5% 아래로 컬링
            string[] paths = { lod0, lod1 };
            for (int i = 0; i < paths.Length; i++)
            {
                var source = AssetDatabase.LoadAssetAtPath<GameObject>(paths[i]);
                if (!source) throw new InvalidOperationException("Missing kit model " + paths[i]);
                var child = (GameObject)PrefabUtility.InstantiatePrefab(source, root.transform);
                child.name = "LOD" + i;
                levels.Add(new LOD(heights[i], child.GetComponentsInChildren<Renderer>()));
            }
            var group = root.AddComponent<LODGroup>();
            group.SetLODs(levels.ToArray());
            group.RecalculateBounds();
            if (!PrefabUtility.SaveAsPrefabAsset(root, Kit + name + ".prefab")) throw new InvalidOperationException("Could not save " + name);
        }
        finally { Object.DestroyImmediate(root); }
    }

    // 4. 벽 재질
    static readonly Dictionary<string, Material> cache = new Dictionary<string, Material>();
    static Material Mat(string name)
    {
        if (cache.TryGetValue(name, out var m) && m) return m;
        m = AssetDatabase.LoadAssetAtPath<Material>(Kit + "Materials/" + name + ".mat");
        if (!m) throw new InvalidOperationException("Missing kit material " + name);
        return cache[name] = m;
    }

    static string Zone(string roomId)
    {
        if (roomId == "H06" || roomId == "H08") return "HabitatWall_Medical";   // 격리·회복
        if (roomId.StartsWith("X")) return "HabitatWall_Lab";
        if (roomId.StartsWith("R")) return "HabitatWall_Staff";
        return "HabitatWall_Living";
    }

    static bool IsUsePosition(string name) =>
        name.StartsWith("Refit low wall") || Has(name, " sill", " header");   // 배식구 턱·창턱·문/게이트 머리

    // 0.6m 칸 번호 + 방 이름 값으로 네 구간 중 하나. 벽을 따라 칸이 하나씩 밀리므로 이웃 조각은 늘 다른 구간이다.
    static string Variant(Vector3 at, string room)
    {
        int cell = Mathf.RoundToInt((at.x + at.z) / .6f), salt = 0;
        foreach (char ch in room) salt = salt * 31 + ch;   // string.GetHashCode는 실행마다 달라질 수 있어 직접 계산
        int v = ((cell + salt) % 4 + 4) % 4;
        return v == 0 ? "" : "_V" + v;
    }

    public static void ApplyWalls(Transform region)
    {
        if (!region) throw new ArgumentNullException(nameof(region));
        int fixedWalls = 0, usePositions = 0, moving = 0;
        void Paint(Transform scope, string zone)
        {
            foreach (var r in scope.GetComponentsInChildren<MeshRenderer>(true))
            {
                string n = r.gameObject.name;
                string mat = null;
                if (n == "Pocket door leaf" || n == "Serving hatch") { mat = "HabitatMoving"; moving++; }
                else if (n.StartsWith("Refit wall ") || n.StartsWith("Refit low wall "))
                {
                    if (IsUsePosition(n)) { mat = "HabitatTrim_Use"; usePositions++; }
                    else { mat = zone + Variant(r.transform.position, scope.name); fixedWalls++; }
                }
                if (mat == null) continue;
                Undo.RecordObject(r, "Habitat wall finish");
                r.sharedMaterial = Mat(mat);
            }
        }
        var rooms = region.Find("Rooms");
        if (rooms)
            foreach (Transform room in rooms) Paint(room, Zone(room.name.Split(' ')[0]));
        var passages = region.Find("Passages");
        if (passages)
            foreach (Transform p in passages) Paint(p, "HabitatWall_Passage");
        if (!rooms && !passages) Debug.LogWarning("Habitat asset kit: no Rooms or Passages under " + region.name);
        Debug.Log($"Habitat asset kit: fixed walls {fixedWalls}, use positions {usePositions}, moving parts {moving}");
    }

    // 7. 벽 소화기함 → 실제 치수 거치대 + 떼어 갈 수 있는 소화기
    const string MountGroup = "Kit extinguisher mounts";
    static readonly Vector3 BracketSize = new Vector3(.154f, .34f, .156f);        // 모델 실측 (뒤판이 국소 +Z)
    static readonly Vector3 ExtinguisherSize = new Vector3(.242f, .58f, .17f);    // 모델 실측
    const float CradleHeight = .80f;     // 바닥 → 받침 바닥
    const float CradleTop = .012f;       // 받침판 두께

    public static int ApplyExtinguishers(Transform region)
    {
        if (!region) throw new ArgumentNullException(nameof(region));
        foreach (var old in region.GetComponentsInChildren<Transform>(true))
            if (old && old.name == MountGroup) Undo.DestroyObjectImmediate(old.gameObject);
        Physics.SyncTransforms();
        int mounts = 0;
        var items = new List<WorldItem>(region.GetComponentsInChildren<WorldItem>(true));
        foreach (var t in region.GetComponentsInChildren<Transform>(true))
        {
            if (!t || t.GetComponent<WorldItem>()) continue;
            bool refitAorC = t.parent && (t.parent.name == "Refit A" || t.parent.name == "Refit C");
            if (refitAorC && (t.name == "소화기함" || t.name == "소화기"))
            {
                // 소화기함 본체: 렌더러 범위로 바닥·중심을 잡고, 그 위(또는 앞)의 소화기 하나를 거치대로 옮긴다.
                if (!Extent(t, out var box)) continue;
                var floor = box.min.y;
                var found = items.Find(w => w && w.name == "소화기" && Flat(w.transform.position - box.center) < .75f
                                            && w.transform.position.y > floor - .1f && w.transform.position.y < floor + 1.9f);
                Undo.RecordObject(t.gameObject, "Extinguisher mount");
                t.gameObject.SetActive(false);
                Physics.SyncTransforms();
                if (Mount(t.parent, new Vector3(box.center.x, floor, box.center.z), t.rotation, found, t)) mounts++;
            }
            else if (t.name.EndsWith("벽부착 소화기함"))
            {
                // Refit B 더미 묶음: 소화기마다 벽에 거치대를 단다.
                foreach (var w in t.GetComponentsInChildren<WorldItem>(true))
                {
                    if (w.name != "소화기") continue;
                    var col = w.GetComponent<BoxCollider>();
                    float floor = w.transform.position.y - (col ? col.size.y * .5f : .3f);
                    if (Mount(t, new Vector3(w.transform.position.x, floor, w.transform.position.z), t.rotation, w, null)) mounts++;
                }
            }
        }
        Debug.Log($"Habitat asset kit: extinguisher mounts {mounts}");
        return mounts;
    }

    static float Flat(Vector3 v) => new Vector2(v.x, v.z).magnitude;

    static bool Extent(Transform t, out Bounds box)
    {
        box = default; bool any = false;
        foreach (var f in t.GetComponentsInChildren<MeshFilter>(true))
        {
            if (!f.sharedMesh) continue;
            var b = f.sharedMesh.bounds; var m = f.transform.localToWorldMatrix;
            for (int i = 0; i < 8; i++)
            {
                var p = m.MultiplyPoint3x4(b.center + Vector3.Scale(b.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1)));
                if (any) box.Encapsulate(p); else { box = new Bounds(p, Vector3.zero); any = true; }
            }
        }
        return any;
    }

    // 가장 가까운 벽(휴대물·꺼진 본체 제외)을 네 방향으로 찾아 거치대를 붙이고 소화기를 받침 위에 놓는다.
    static bool Mount(Transform parent, Vector3 floorPoint, Quaternion facing, WorldItem existing, Transform ignore)
    {
        Vector3 origin = floorPoint + Vector3.up * 1.0f;
        RaycastHit wall = default; float best = float.MaxValue;
        foreach (var dir in new[] { facing * Vector3.forward, facing * Vector3.back, facing * Vector3.right, facing * Vector3.left })
            foreach (var h in Physics.RaycastAll(origin, dir, 1.2f, ~0, QueryTriggerInteraction.Ignore))
            {
                if (h.collider.GetComponentInParent<WorldItem>() || (ignore && h.transform.IsChildOf(ignore))) continue;
                if (existing && h.transform.IsChildOf(existing.transform)) continue;
                if (h.distance < best) { best = h.distance; wall = h; }
            }
        if (best == float.MaxValue)
        {
            Debug.LogWarning($"Habitat asset kit: no wall near extinguisher mount at {floorPoint} ({parent.name})");
            return false;
        }
        var group = parent.Find(MountGroup);
        if (!group)
        {
            group = ColonyArt.Group(parent, MountGroup);
            Undo.RegisterCreatedObjectUndo(group.gameObject, "Extinguisher mount");
        }
        var normal = Vector3.ProjectOnPlane(wall.normal, Vector3.up).normalized;
        var rot = Quaternion.LookRotation(-normal, Vector3.up);   // 거치대 뒤판(국소 +Z)이 벽을 본다
        var basePoint = new Vector3(wall.point.x, floorPoint.y + CradleHeight, wall.point.z) + normal * (BracketSize.z * .5f + .004f);

        var bracket = new GameObject("소화기 거치대");
        Undo.RegisterCreatedObjectUndo(bracket, "Extinguisher mount");
        bracket.transform.SetParent(group, false);
        bracket.transform.SetPositionAndRotation(basePoint, rot);
        var model = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(Kit + "ExtinguisherBracket.fbx"), bracket.transform);
        model.transform.localPosition = Vector3.zero; model.transform.localRotation = Quaternion.identity;
        // 받침판·뒤판·앞 턱만 충돌체로 둔다. 위쪽 고리는 비워 두어 소화기를 집는 시선을 가리지 않는다.
        Collider(bracket, "Cradle", new Vector3(0, CradleTop * .5f, 0), new Vector3(BracketSize.x, CradleTop, BracketSize.z));
        Collider(bracket, "Back plate", new Vector3(0, BracketSize.y * .5f, BracketSize.z * .5f - .005f), new Vector3(BracketSize.x, BracketSize.y, .01f));
        Collider(bracket, "Front lip", new Vector3(0, .025f, -BracketSize.z * .5f + .004f), new Vector3(BracketSize.x, .05f, .008f));

        // 소화기: 실제 치수 휴대물로 받침 위에 새로 놓고, 있던 소화기는 같은 부모에서 대신한다(표시명 "소화기" 유지).
        var holder = existing ? existing.transform.parent : group;
        int sibling = existing ? existing.transform.GetSiblingIndex() : -1;
        if (existing) Undo.DestroyObjectImmediate(existing.gameObject);
        var bottom = basePoint + Vector3.up * (CradleTop + .002f) - normal * .01f;
        var ext = HabitatHandProps.Place(holder, "소화기", bottom, rot.eulerAngles.y, ExtinguisherSize);
        Undo.RegisterCreatedObjectUndo(ext, "Extinguisher mount");
        if (sibling >= 0) ext.transform.SetSiblingIndex(sibling);
        return true;
    }

    static void Collider(GameObject owner, string name, Vector3 center, Vector3 size)
    {
        var go = new GameObject(name);
        go.transform.SetParent(owner.transform, false);
        var box = go.AddComponent<BoxCollider>();
        box.center = center; box.size = size;
    }

    // 8. 저장된 씬의 키트 휴대물을 새 프리팹으로 교체 (부모·좌표·회전·이름 유지)
    public static int RefreshPortables(Transform region)
    {
        if (!region) throw new ArgumentNullException(nameof(region));
        int swapped = 0;
        foreach (var item in region.GetComponentsInChildren<WorldItem>(true))
        {
            if (!item || item.IsStored || Model(item.name) == null) continue;
            var t = item.transform; var col = item.GetComponent<BoxCollider>();
            if (!col) continue;
            var size = col.size;
            var bottom = t.position - Vector3.up * (size.y * .5f);
            // 판단 중 자기 자신이 받침으로 잡히지 않게 잠시 끈다.
            bool was = item.gameObject.activeSelf;
            item.gameObject.SetActive(false);
            string want = HabitatHandProps.PrefabPath(item.name, size, Model(item.name, t.parent, bottom));
            var source = PrefabUtility.GetCorrespondingObjectFromSource(item.gameObject);
            if (source && AssetDatabase.GetAssetPath(source) == want) { item.gameObject.SetActive(was); continue; }
            var parent = t.parent; int sibling = t.GetSiblingIndex();
            Vector3 pos = t.position; Quaternion rot = t.rotation; string name = item.name;
            Undo.DestroyObjectImmediate(item.gameObject);
            var fresh = HabitatHandProps.Place(parent, name, bottom, rot.eulerAngles.y, size);
            Undo.RegisterCreatedObjectUndo(fresh, "Habitat portable refresh");
            fresh.transform.SetPositionAndRotation(pos, rot);
            fresh.transform.SetSiblingIndex(sibling);
            fresh.SetActive(was);
            PrefabUtility.RecordPrefabInstancePropertyModifications(fresh.transform);
            swapped++;
        }
        Debug.Log($"Habitat asset kit: portable props refreshed {swapped}");
        return swapped;
    }

    // 9. projects-83 호출용: 열린 씬에만 반영하고 저장하지 않는다.
    [MenuItem("Tools/After Seconds/Habitat Asset Kit/Apply to open scene (no save)")]
    public static void ApplyToOpenScene()
    {
        var scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
        Transform region = null;
        foreach (var root in scene.GetRootGameObjects())
            foreach (var t in root.GetComponentsInChildren<Transform>(true))
                if (t.name == "Subject Habitat") { region = t; break; }
        if (!region) throw new InvalidOperationException("Subject Habitat not found in " + scene.path);
        Undo.SetCurrentGroupName("Habitat asset kit");
        RefreshPortables(region);
        ApplyExtinguishers(region);
        ApplyWalls(region);
        Physics.SyncTransforms();
        UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(scene);
    }
}
