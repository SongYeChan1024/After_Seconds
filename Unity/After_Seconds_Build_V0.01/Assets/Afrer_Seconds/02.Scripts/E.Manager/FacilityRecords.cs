using System;
using System.Collections.Generic;
using UnityEngine;

#region 의사코드 Ver 1.0
// 1. 기본 문서(점검표 등)는 코드의 고정 원문 목록에 둔다. 소지품과 단말이 같은 id로 같은 원문을 읽는다.
// 2. 플레이어가 단말에 입력한 기록은 영속 리그(ColonyTravel.Player)의 컴포넌트에 직렬화해 둔다.
//    → 구역(씬)을 옮겨도 리그가 남으므로 기록이 유지되고, 새 판에서는 리그가 새로 생겨 비어 있다.
//    → 리그가 없는 단독 씬 재생에서는 플레이어 루트에 붙인다. (ColonyClearance와 같은 방식)
// 3. All(): 기본 문서 뒤에 입력 기록을 이어 반환한다. Find(id)로 한 건을 찾는다.
// 4. Add(제목, 본문): 빈 본문은 거절하고, 새 id를 붙여 저장한 뒤 Changed를 알린다.
#endregion

// 점검표 원문과 단말 입력 기록. 단말·소지품 열람이 모두 여기를 참조한다.
public sealed class FacilityRecords : MonoBehaviour
{
    [Serializable]
    public struct Entry
    {
        public string id, title, body;
        public bool authored; // 플레이어가 입력한 기록
        public Entry(string id, string title, string body, bool authored)
        { this.id = id; this.title = title; this.body = body; this.authored = authored; }
    }

    public const string Checklist = "checklist.h06";
    public const int TitleLimit = 40, BodyLimit = 600;

    // shortcut: 원문을 코드에 둔다. 문서가 늘어나면 06.Data의 설정 자산으로 옮긴다.
    static readonly Entry[] Builtin =
    {
        new Entry(Checklist, "H06 배식·관찰 점검표",
            "1. 인계구 잠금 확인 후 식판을 건넨다.\n" +
            "2. 식판 회수 전 S-03의 위치를 관찰창으로 확인한다.\n" +
            "3. 검사대 측정 도구는 사용 후 서랍에 넣고 잠근다.\n" +
            "4. 이상 반응은 단말에 시각과 함께 기록한다.\n" +
            "5. 서비스 카드(L1)는 근무 중 몸에서 떼지 않는다.", false),
        new Entry("notice.x01", "X01 실험 준비 공지",
            "실험 준비대 02는 R01 인계 후에만 사용한다.\n준비 중에는 실험홀 양쪽 출입구를 닫는다.", false),
    };

    [SerializeField, HideInInspector] List<Entry> written = new List<Entry>();
    [SerializeField, HideInInspector] int nextNumber = 1;
    static PlayerInventory fallback;

    public static event Action Changed;

    public static IReadOnlyList<Entry> All()
    {
        var list = new List<Entry>(Builtin);
        var store = Store(false);
        if (store) list.AddRange(store.written);
        return list;
    }

    public static bool Find(string id, out Entry entry)
    {
        foreach (var e in All()) if (e.id == id) { entry = e; return true; }
        entry = default;
        return false;
    }

    public static bool Add(string title, string body)
    {
        body = (body ?? "").Trim();
        title = (title ?? "").Trim();
        if (body.Length == 0) return false;
        var store = Store(true);
        if (!store) return false;
        if (title.Length == 0) title = body.Split('\n')[0];
        title = Clip(title, TitleLimit);
        store.written.Add(new Entry("note." + store.nextNumber, title, Clip(body, BodyLimit), true));
        store.nextNumber++;
        Changed?.Invoke();
        return true;
    }

    static string Clip(string text, int limit) => text.Length <= limit ? text : text.Substring(0, limit);

    static FacilityRecords Store(bool create)
    {
        GameObject holder = ColonyTravel.Player ? ColonyTravel.Player.gameObject : null;
        if (!holder)
        {
            if (!fallback) fallback = FindAnyObjectByType<PlayerInventory>();
            holder = fallback ? fallback.transform.root.gameObject : null;
        }
        if (!holder) return null;
        if (!holder.TryGetComponent(out FacilityRecords store) && create) store = holder.AddComponent<FacilityRecords>();
        return store;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { fallback = null; Changed = null; }
}
