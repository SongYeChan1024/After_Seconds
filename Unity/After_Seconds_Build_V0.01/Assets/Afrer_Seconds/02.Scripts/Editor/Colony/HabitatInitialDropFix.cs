using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

#region 의사코드 Ver 1.0
// 저장된 SubjectHabitat에서 시작하자마자 바닥 메시를 뚫던 소품 6개를 고친다: 받침 밖 5개는 받쳐지는 자리로 옮기고,
// Refit A 가구 중 소품이 파묻힌 상자 충돌체(H07·H03-H07 수건 카트 등)는 메시 충돌체로 바꾼다(현재 RefitA 빌더와 같은 결과).
// 1. 각 소품을 (경로, 이름, 저장된 중심 위치 ±1cm)로 정확히 찾는다. 못 찾으면 건너뛰고 로그만 남긴다. (이미 옮겼거나 재적용된 씬)
// 2. 찾은 것만 목표 중심 위치로 옮기고 프리팹 인스턴스 변경을 기록한다. 회전·부모·다른 물건은 그대로 둔다.
// 3. 씬을 변경됨으로 표시만 한다. 저장은 총괄(83)이 한다.
#endregion
public static class HabitatInitialDropFix
{
    // 목표: 받침 중심 위(쌓인 더미의 맨 위) 또는 가구 옆 빈 바닥. 편집 모드에서 겹침 0·바로 아래 받침을 확인한 값이다.
    static readonly (string path, string name, Vector3 from, Vector3 to)[] Moves =
    {
        // H02 식판 회수대: 받침(폭 0.96m) 밖 x=-218.54 칸에 띄워 쌓인 식판 → 회수대 앞 바닥 한 더미
        ("Subject Habitat/Rooms/H02 Communal Dining Hall/Refit B/H02-F1 식판 회수대", "식판", new Vector3(-218.540f, -18.455f, -97.135f), new Vector3(-218.000f, -19.985f, -97.431f)),
        ("Subject Habitat/Rooms/H02 Communal Dining Hall/Refit B/H02-F1 식판 회수대", "식판", new Vector3(-218.540f, -18.425f, -97.135f), new Vector3(-218.000f, -19.955f, -97.431f)),
        ("Subject Habitat/Rooms/H02 Communal Dining Hall/Refit B/H02-F1 식판 회수대", "식판", new Vector3(-218.540f, -18.395f, -97.135f), new Vector3(-218.000f, -19.925f, -97.431f)),
        // H05 세면 수납장: 받침 밖(0.055m) 칸 위 2층 수건 → 가운데 칸 수건 위
        ("Subject Habitat/Rooms/H05 Small Dormitory/Refit B/H05-F8 세면 수납장", "수건", new Vector3(-223.360f, -19.817f, -160.410f), new Vector3(-223.000f, -19.868f, -160.410f)),
        // C25-3 벽부착 수건 선반: 받침 밖(0.089m) 칸 위 2층 수건 → 가운데 칸 더미 위
        ("Subject Habitat/Passages/H02-H05/Refit B/C25-3 벽부착 수건 선반", "수건", new Vector3(-227.635f, -19.647f, -145.443f), new Vector3(-227.643f, -19.521f, -145.083f)),
    };

    [MenuItem("After Seconds/Habitat/Fix Initial Drop")]
    public static int Apply()
    {
        int moved = 0;
        foreach (var (path, name, from, to) in Moves)
        {
            var parent = GameObject.Find(path);
            Transform hit = null;
            if (parent)
                foreach (Transform ch in parent.transform)
                    if (ch.name == name && ch.GetComponent<WorldItem>() && (ch.position - from).sqrMagnitude < .0001f) { hit = ch; break; }
            if (!hit) { Debug.LogWarning($"Initial drop fix: {path}/{name} @ {from} 없음, 건너뜀"); continue; }
            Undo.RecordObject(hit, "Initial drop fix");
            hit.position = to;
            PrefabUtility.RecordPrefabInstancePropertyModifications(hit);
            EditorSceneManager.MarkSceneDirty(hit.gameObject.scene);
            moved++;
        }
        int boxes = FixBuriedBoxes();
        Debug.Log($"Initial drop fix: {moved}/{Moves.Length} moved, Refit A box colliders swapped {boxes}");
        return moved + boxes;
    }

    // Refit A 가구 중 소품이 상자 충돌체 안쪽 받침면(카트 바구니·선반 단)에 놓인 것: 예전 빌더가 상자 충돌체를 남겨
    // 소품이 파묻힌 채 시작해 튕겨 나간다(H07 카트 0.109~0.169m, H03-H07 카트 수건 6개).
    // 현재 SubjectHabitatRefitA와 같은 기준(소품 바닥 < 상자 윗면 - 0.05m)으로 찾아, 상자를 지우고 메시 충돌체를 받침으로 둔다.
    // 소품 위치는 바꾸지 않는다. 이미 바뀐 가구는 상자가 없어 다시 실행해도 그대로다.
    static int FixBuriedBoxes()
    {
        int swapped = 0;
        var region = GameObject.Find("Subject Habitat");
        if (!region) { Debug.LogWarning("Initial drop fix: Subject Habitat 없음"); return 0; }
        Physics.SyncTransforms();
        foreach (var group in region.GetComponentsInChildren<Transform>(true))
        {
            if (group.name != "Refit A") continue;
            foreach (Transform furniture in group)
            {
                var box = furniture.GetComponent<BoxCollider>();
                if (!box || furniture.GetComponent<WorldItem>() || furniture.name.StartsWith("Refit wall") || furniture.name.StartsWith("벽체")) continue;
                if (!Buries(group, box)) continue;
                foreach (var mf in furniture.GetComponentsInChildren<MeshFilter>())
                    if (mf.sharedMesh && !mf.GetComponent<MeshCollider>())
                        Undo.AddComponent<MeshCollider>(mf.gameObject).sharedMesh = mf.sharedMesh;
                Debug.Log($"Initial drop fix: {furniture.name} 상자 충돌체 → 메시 충돌체", furniture);
                Undo.DestroyObjectImmediate(box);
                EditorSceneManager.MarkSceneDirty(furniture.gameObject.scene);
                swapped++;
            }
        }
        return swapped;
    }

    // 같은 그룹의 소품 중 하나라도 중심이 상자 바닥 면적 안에 있고, 바닥이 상자 윗면보다 5cm 넘게 아래이며, 상자와 겹치는가.
    static bool Buries(Transform group, BoxCollider box)
    {
        float top = box.bounds.max.y;
        Vector3 half = box.size * .5f;
        foreach (Transform t in group)
        {
            if (!t.GetComponent<WorldItem>() || !t.TryGetComponent(out BoxCollider item)) continue;
            Vector3 local = box.transform.InverseTransformPoint(item.bounds.center) - box.center;
            if (Mathf.Abs(local.x) > half.x || Mathf.Abs(local.z) > half.z) continue;   // 옆에 닿은 것은 제외
            if (item.bounds.min.y >= top - .05f) continue;
            if (Physics.ComputePenetration(item, t.position, t.rotation, box, box.transform.position, box.transform.rotation, out _, out float d) && d > .01f)
                return true;
        }
        return false;
    }
}
