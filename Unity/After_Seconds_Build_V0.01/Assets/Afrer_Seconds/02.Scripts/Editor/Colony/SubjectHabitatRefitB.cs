using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

// 수용동 B구역(H01·H02·H05·H09와 통로 4개)을 기획 V1.34 도면대로 다시 꾸민다.
// 도면 생성기가 내보낸 SourceAssets/ColonyLevel/HabitatDetail/RefitB.json의 좌표를 그대로 쓴다.
public static class SubjectHabitatRefitB
{
    #region 의사코드 Ver 1.0
    // 1. RefitB.json(벽·재배치·가구·기존 가구 위 소품)과 level.json(방 바닥 높이)을 읽는다.
    // 2. 바닥은 도면 바닥 높이 -0.35~+0.25m 안의 위를 향한 면만 인정한다. (천장·가구 윗면을 바닥으로 잡지 않게)
    // 3. 방·통로마다 "Refit B (building)" 임시 그룹을 만들고 그 안에만 새로 짓는다.
    //    - 전고 벽: 꺾은선을 1m 남짓 조각으로 나누고, 조각 양 끝에서 천장(Vault and slab)까지 높이를 재 바닥~천장 상자로 세운다.
    //      이름은 "Refit wall ..."로 시작하고 BoxCollider(불투명)를 단다.
    //    - 가구: 실제 모델을 도면 크기 안에 맞춘다. 모델 방향이 도면과 90도 어긋나면 돌려서 다시 맞춘다.
    //      모델이 없는 더미(상자·자루·드럼)는 바닥에 소품만 쌓는다. 덮개 충돌체는 두지 않는다(소품 F 판정 보존).
    //    - 소품: 가구 상판을 위에서 아래로 쏴 실제 접지면을 찾고, 격자로 놓다가 자리가 모자라면 위로 쌓는다.
    //    - 기존 가구 위 소품은 재배치(5)가 끝난 뒤 옮겨진 가구 윗면에 놓는다. (옛 자리 공중에 남지 않게)
    // 4. 다 지어지면 예전 "Refit B" 그룹을 지우고 임시 그룹 이름을 바꾼다. (재적용해도 중복 없음)
    //    중간에 실패하면 임시 그룹을 지우고, 옮긴 기존 가구도 원래 자리로 되돌린다.
    // 5. 도면이 지정한 기존 가구 3개만 목표 위치로 옮긴다. 충돌체 중심을 목표에 맞추므로 여러 번 실행해도 같은 자리다.
    //    벽·가구 짓기 전에 옮겨 바닥·받침 검사가 새 위치 기준이 되게 한다.
    // 6. 씬을 변경됨으로 표시한다. 저장·NavMesh·플레이 검수는 총괄이 한다.
    #endregion

    const string DataPath = "SourceAssets/ColonyLevel/HabitatDetail/RefitB.json";
    const string Props = "Assets/Afrer_Seconds/05.Model/Props/";
    const string GroupName = "Refit B";
    const string Staging = "Refit B (building)";
    static readonly string[] Areas = { "H01", "H02", "H05", "H09", "H01-H02", "H01-H08", "H02-H05", "H02-H09" };

#pragma warning disable 0649   // JsonUtility가 채우는 필드
    [Serializable] class Item { public string name, model; public int count; public float sx, sy, sz; }
    [Serializable] class Wall { public string id, room; public float t; public float[] pts; }
    [Serializable] class Move { public string room, suffix; public float x, z; }
    [Serializable] class Furn { public string id, area, name, use, model; public float x, z, sx, sz, yaw, h, floorY; public Item[] items; }
    [Serializable] class OnTop { public string id, room, suffix, name; public Item[] items; }
    [Serializable] class Data { public Wall[] walls; public Move[] moves; public Furn[] furniture; public OnTop[] onTop; }
#pragma warning restore 0649

    public static void Apply(Transform region)
    {
        if (!region) throw new ArgumentNullException(nameof(region));
        var data = JsonUtility.FromJson<Data>(File.ReadAllText(Path.Combine(ProjectRoot(), DataPath)));
        var plan = ColonyBuilder.ReadPlan();
        var roomsRoot = region.Find("Rooms");
        var passages = region.Find("Passages");
        if (!roomsRoot || !passages) throw new InvalidOperationException("Missing Rooms or Passages under " + region.name);

        var areas = new Dictionary<string, Transform>();
        foreach (var id in Areas)
        {
            Transform t = id.Contains("-") ? passages.Find(id) : Child(roomsRoot, id);
            if (!t) throw new InvalidOperationException("Missing area " + id);
            areas[id] = t;
        }
        var staging = new Dictionary<string, Transform>();
        var undo = new List<(Transform t, Vector3 pos)>();
        try
        {
            foreach (var m in data.moves)
            {
                var t = FindBySuffix(Child(roomsRoot, m.room), m.suffix);
                var col = t.GetComponentInChildren<Collider>();
                Vector3 c = col ? col.bounds.center : t.position;
                undo.Add((t, t.position));
                Undo.RecordObject(t, "Refit B move");
                t.position += new Vector3(m.x - c.x, 0f, m.z - c.z);
            }
            foreach (var kv in areas)
            {
                var stale = kv.Value.Find(Staging);
                if (stale) Object.DestroyImmediate(stale.gameObject);
                staging[kv.Key] = ColonyArt.Group(kv.Value, Staging);
            }
            Physics.SyncTransforms();

            foreach (var w in data.walls)
            {
                var room = plan.rooms.Single(r => r.id == w.room);
                var vault = Child(roomsRoot, w.room).Find("Vault and slab")?.GetComponent<MeshCollider>();
                if (!vault) throw new InvalidOperationException("Missing vault collider in " + w.room);
                BuildWall(staging[w.room], w, room.pos.y, vault);
            }
            Physics.SyncTransforms();
            foreach (var f in data.furniture) BuildFurniture(staging[f.area], f);
            Physics.SyncTransforms();
            foreach (var e in data.onTop)
            {
                var col = FindBySuffix(Child(roomsRoot, e.room), e.suffix).GetComponent<Collider>();
                if (!col) throw new InvalidOperationException("No collider on " + e.suffix);
                var b = col.bounds;
                var group = ColonyArt.Group(staging[e.room], $"{e.id} {e.name}");
                group.position = new Vector3(b.center.x, b.min.y, b.center.z);
                PlaceItems(group, e.items, b.center, b.size.x, b.size.z, 0f, new[] { col }, b.max.y, b.min.y);
            }
        }
        catch
        {
            foreach (var s in staging.Values) if (s) Object.DestroyImmediate(s.gameObject);
            foreach (var (t, pos) in undo) if (t) t.position = pos;
            Physics.SyncTransforms();
            throw;
        }
        foreach (var kv in staging)
        {
            var old = areas[kv.Key].Find(GroupName);
            if (old) Object.DestroyImmediate(old.gameObject);
            kv.Value.name = GroupName;
        }
        EditorSceneManager.MarkSceneDirty(region.gameObject.scene);
    }

    // ---- 전고 벽: 조각마다 천장까지
    static void BuildWall(Transform parent, Wall w, float floor, MeshCollider vault)
    {
        var mat = ColonyArt.Surface("paint");
        int piece = 0;
        for (int i = 0; i + 3 < w.pts.Length; i += 2)
        {
            var a = new Vector3(w.pts[i], floor, w.pts[i + 1]);
            var b = new Vector3(w.pts[i + 2], floor, w.pts[i + 3]);
            float len = Vector3.Distance(a, b);
            int n = Mathf.Max(1, Mathf.CeilToInt(len / 1.2f));
            Vector3 dir = (b - a) / len;
            float yaw = Mathf.Atan2(-dir.z, dir.x) * Mathf.Rad2Deg;
            for (int k = 0; k < n; k++)
            {
                Vector3 p0 = a + dir * (len * k / n), p1 = a + dir * (len * (k + 1) / n);
                // 외벽에 닿는 끝점은 천장 가장자리라 15cm 안쪽에서 잰다.
                float h = Mathf.Max(Ceiling(vault, p0 + dir * .15f, floor), Ceiling(vault, p1 - dir * .15f, floor));
                var box = ColonyArt.Box(parent, $"Refit wall {w.id} {++piece:00}", Vector3.zero, new Vector3(len / n + w.t, h, w.t), mat);
                box.transform.SetPositionAndRotation((p0 + p1) * .5f + Vector3.up * h * .5f, Quaternion.Euler(0f, yaw, 0f));
                box.isStatic = true;
            }
        }
    }

    // 바닥에서 천장 안쪽 면까지 높이. 천장을 못 찾으면 바로 실패로 알린다.
    static float Ceiling(MeshCollider vault, Vector3 floorPoint, float floor)
    {
        if (!vault.Raycast(new Ray(floorPoint + Vector3.up * .3f, Vector3.up), out var hit, 20f))
            throw new InvalidOperationException("No ceiling above " + floorPoint);
        return hit.point.y - floor + .05f;   // 천장면에 5cm 묻어 틈이 없게
    }

    // ---- 가구
    static void BuildFurniture(Transform parent, Furn f)
    {
        float floor = Floor(f.x, f.z, f.floorY);
        var center = new Vector3(f.x, floor, f.z);
        if (string.IsNullOrEmpty(f.model))
        {
            // 모델 없는 더미: 바닥에 소품만 쌓는다(충돌은 각 소품 것만).
            var pile = ColonyArt.Group(parent, $"{f.id} {f.name}");
            pile.SetPositionAndRotation(center, Quaternion.Euler(0f, f.yaw, 0f));
            PlaceItems(pile, f.items, center, f.sx, f.sz, f.yaw, null, floor, floor);
            return;
        }
        var mount = Fit(parent, f, center);
        var cols = mount.GetComponentsInChildren<Collider>();
        float maxY = Top(mount);
        PlaceItems(mount.transform, f.items, center, f.sx * .9f, f.sz * .9f, f.yaw, cols, maxY, floor);
    }

    // 모델을 도면 크기에 맞추고, 바닥 면적이 70%에 못 미치면 90도 돌려 다시 맞춰 둘 중 넓은 쪽을 쓴다.
    static GameObject Fit(Transform parent, Furn f, Vector3 center)
    {
        string path = HabitatAssetKit.Furniture(f.name) ?? Props + f.model;
        GameObject best = null; float bestArea = -1f;
        foreach (float turn in new[] { 0f, 90f })
        {
            var size = turn == 0f ? new Vector3(f.sx, f.h, f.sz) : new Vector3(f.sz, f.h, f.sx);
            var g = ColonyArt.Model(parent, path, parent.InverseTransformPoint(center), 0f, size, $"{f.id} {f.name}");
            g.transform.SetPositionAndRotation(center, Quaternion.Euler(0f, f.yaw + turn, 0f));
            var b = RendererBounds(g);
            float area = b.size.x * b.size.z;
            if (area > bestArea) { if (best) Object.DestroyImmediate(best); best = g; bestArea = area; }
            else Object.DestroyImmediate(g);
            if (bestArea >= f.sx * f.sz * .7f) break;
        }
        best.isStatic = true;
        return best;
    }

    // ---- 소품: 받침면을 위에서 아래로 쏴 접지, 격자 후 위로 쌓기. 가장 높은 소품 윗면을 돌려준다.
    // 칸 중심 아래에 받침이 없거나(도면 폭 > 실제 가구 폭) 앞서 놓은 소품과 겹치는 칸은 버리고,
    // 남은 칸에만 차례로 쌓는다. 남은 칸이 없으면 가구 옆 바닥에 한 더미로 놓는다.
    // (받침 밖 칸에 받침 높이로 띄워 두면 시작하자마자 넘어져 떨어지고, 얇은 소품은 두께 없는 바닥 메시를 뚫는다)
    static float PlaceItems(Transform parent, Item[] items, Vector3 center, float w, float d, float yaw, Collider[] support, float fallbackTop, float floorGuess)
    {
        if (items == null || items.Length == 0) return fallbackTop;
        var rot = Quaternion.Euler(0f, yaw, 0f);
        Vector3 u = rot * Vector3.right, v = rot * Vector3.forward;
        float top = fallbackTop;
        var placed = new List<(Vector3 c, Vector3 half)>();   // 이번 가구에 놓은 소품 상자(같은 yaw라 u·v·y 좌표로 비교)
        // 소품 종류마다 가로 띠를 나눠 쓴다.
        float band = d / items.Length;
        for (int k = 0; k < items.Length; k++)
        {
            var it = items[k];
            var size = new Vector3(it.sx, it.sy, it.sz);
            int cols = Mathf.Max(1, Mathf.FloorToInt(w / (it.sx + .03f)));
            int rows = Mathf.Max(1, Mathf.FloorToInt(band / (it.sz + .03f)));
            var slots = new List<(Vector3 p, float y)>();
            for (int slot = 0; slot < cols * rows; slot++)
            {
                int c = slot % cols, r = slot / cols;
                float x = (c + .5f) * w / cols - w * .5f;
                float z = -d * .5f + band * k + (r + .5f) * band / rows;
                Vector3 p = center + u * x + v * z;
                if (!Support(p, support, fallbackTop, out float y)) continue;
                if (!Overlaps(placed, Local(p, y, size, center, u, v), size * .5f)) slots.Add((p, y));
            }
            if (slots.Count == 0)
            {
                var spot = BesideOnFloor(center, u, v, d, size, yaw, floorGuess);
                slots.Add((spot, spot.y));
            }
            string model = string.IsNullOrEmpty(it.model) ? null : Props + it.model;
            for (int i = 0; i < it.count; i++)
            {
                var (p, y) = slots[i % slots.Count];
                float baseY = y + (i / slots.Count) * it.sy;
                HabitatHandProps.Place(parent, it.name, new Vector3(p.x, baseY, p.z), yaw, size, model);
                placed.Add((Local(p, baseY, size, center, u, v), size * .5f));
                top = Mathf.Max(top, baseY + it.sy);
            }
        }
        return top;
    }

    // 받침 충돌체의 실제 윗면. 받침이 없으면(바닥 더미) 기본 높이. 받침이 있는데 이 점 아래에 없으면 false.
    static bool Support(Vector3 p, Collider[] support, float fallback, out float y)
    {
        y = fallback;
        if (support == null || support.Length == 0) return true;
        var ray = new Ray(new Vector3(p.x, fallback + 1f, p.z), Vector3.down);
        float best = float.NegativeInfinity;
        foreach (var c in support)
            if (c && !c.isTrigger && c.Raycast(ray, out var hit, 3f) && hit.point.y > best) best = hit.point.y;
        if (float.IsNegativeInfinity(best)) return false;
        y = best;
        return true;
    }

    // 소품 상자 중심을 가구 기준 u·높이·v 좌표로.
    static Vector3 Local(Vector3 p, float bottomY, Vector3 size, Vector3 center, Vector3 u, Vector3 v) =>
        new Vector3(Vector3.Dot(p - center, u), bottomY + size.y * .5f, Vector3.Dot(p - center, v));

    // 4mm 이상 파고들면 겹침. (맞닿아 쌓인 것은 겹침이 아니다)
    static bool Overlaps(List<(Vector3 c, Vector3 half)> placed, Vector3 c, Vector3 half)
    {
        foreach (var (pc, ph) in placed)
            if (Mathf.Abs(pc.x - c.x) < ph.x + half.x - .004f && Mathf.Abs(pc.y - c.y) < ph.y + half.y - .004f &&
                Mathf.Abs(pc.z - c.z) < ph.z + half.z - .004f) return true;
        return false;
    }

    // 가구 앞(-v)·뒤(+v) 바닥 중 비어 있는 쪽. 둘 다 막혔으면 앞쪽에 놓고 경고한다.
    static Vector3 BesideOnFloor(Vector3 center, Vector3 u, Vector3 v, float d, Vector3 size, float yaw, float floorGuess)
    {
        Vector3 first = Vector3.zero;
        foreach (float side in new[] { -1f, 1f })
        {
            Vector3 p = center + v * side * (d * .5f + .12f + size.z * .5f);
            p.y = Floor(p.x, p.z, floorGuess);
            if (side < 0f) first = p;
            if (!Physics.CheckBox(p + Vector3.up * (size.y * .5f + .01f), size * .5f - Vector3.one * .004f,
                    Quaternion.Euler(0f, yaw, 0f), ~0, QueryTriggerInteraction.Ignore)) return p;
        }
        Debug.LogWarning($"Refit B: 받침도 빈 바닥도 없어 {first}에 놓습니다.");
        return first;
    }

    // 도면 바닥 높이 -0.35~+0.25m 안에서 위를 향한 실제 바닥면만 찾는다.
    // 광선을 바닥 바로 위(0.25m)에서 쏘므로 천장·가구 윗면은 후보가 되지 않는다. Refit B 물체는 무시.
    static float Floor(float x, float z, float guess)
    {
        var hits = Physics.RaycastAll(new Vector3(x, guess + .25f, z), Vector3.down, .6f, ~0, QueryTriggerInteraction.Ignore);
        float best = guess, gap = float.PositiveInfinity;
        foreach (var h in hits)
        {
            if (h.normal.y < .7f || InRefit(h.transform)) continue;
            float g = Mathf.Abs(h.point.y - guess);
            if (g < gap) { gap = g; best = h.point.y; }
        }
        return best;
    }

    static float Top(GameObject g) => RendererBounds(g).max.y;

    static Bounds RendererBounds(GameObject g)
    {
        var rs = g.GetComponentsInChildren<Renderer>();
        if (rs.Length == 0) return new Bounds(g.transform.position, Vector3.zero);
        var b = rs[0].bounds;
        foreach (var r in rs) b.Encapsulate(r.bounds);
        return b;
    }

    static bool InRefit(Transform t)
    {
        for (; t; t = t.parent) if (t.name == GroupName || t.name == Staging) return true;
        return false;
    }

    static Transform Child(Transform rooms, string id)
    {
        foreach (Transform c in rooms) if (c.name.StartsWith(id + " ")) return c;
        throw new InvalidOperationException("Missing room " + id);
    }

    static Transform FindBySuffix(Transform root, string suffix)
    {
        foreach (var t in root.GetComponentsInChildren<Transform>(true))
        {
            if (InRefit(t)) continue;
            string path = t.name;
            for (var p = t.parent; p && p != root.parent; p = p.parent) path = p.name + "/" + path;
            if (path.EndsWith(suffix, StringComparison.Ordinal)) return t;
        }
        throw new InvalidOperationException("Missing " + suffix + " under " + root.name);
    }

    static string ProjectRoot() => Path.GetFullPath(Path.Combine(Application.dataPath, "../../.."));
}
