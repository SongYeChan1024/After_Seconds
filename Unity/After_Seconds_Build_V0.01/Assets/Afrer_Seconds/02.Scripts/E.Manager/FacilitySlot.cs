using System.Collections.Generic;
using UnityEngine;

#region 의사코드 Ver 1.0
// 1. 슬롯은 사람이 설 자리(transform 위치)와 볼 방향(transform.forward), 시설 종류, 필요한 출입 등급을 가진다.
// 2. 켜질 때 정적 목록에 등록하고, 꺼지거나 파괴될 때(씬 이탈 포함) 목록에서 빼고 예약도 지운다.
// 3. Reserve(사용자): 비어 있거나 이미 같은 사용자가 잡은 경우만 성공한다. 한 자리에 한 명만 선다.
// 4. Release(사용자): 잡은 사용자일 때만 비운다. 다른 사람의 예약은 건드리지 않는다.
// 5. ReleaseAll(사용자): 도주·교환·접근 실패 때 그 사용자가 잡은 모든 자리를 비운다.
// 6. 사용자는 Active 목록에서 종류·등급·같은 씬 조건으로 빈 자리를 고른다. (ResearcherWork 참고)
// 7. 도메인 리로드 없이 재생해도 이전 판의 예약이 남지 않게 시작 시 목록을 비운다.
#endregion

// 시설 앞의 사용 자리 한 칸. 플레이어·연구원·경비가 같은 예약 규칙을 쓴다.
// 예약은 씬 오브젝트의 수명에 묶여 있어 다른 씬으로 넘어가지 않는다.
[DisallowMultipleComponent]
public sealed class FacilitySlot : MonoBehaviour
{
    [SerializeField] string kind = "terminal";
    [SerializeField, Range(0, 3)] int clearance;

    static readonly List<FacilitySlot> active = new List<FacilitySlot>();
    public static IReadOnlyList<FacilitySlot> Active => active;

    public string Kind => kind;
    public int Clearance => clearance;
    public Object Holder { get; private set; }
    public bool IsFree => Holder == null; // 파괴된 사용자는 UnityEngine.Object 비교에서 null로 본다.
    public Vector3 Stand => transform.position;
    public Vector3 Facing => transform.forward;

    public void Configure(string facilityKind, int requiredClearance)
    {
        kind = facilityKind;
        clearance = requiredClearance;
    }

    public bool Reserve(Object user)
    {
        if (!user || !isActiveAndEnabled) return false;
        if (!IsFree && Holder != user) return false;
        Holder = user;
        return true;
    }

    public void Release(Object user)
    {
        if (Holder == user || Holder == null) Holder = null;
    }

    public static void ReleaseAll(Object user)
    {
        foreach (var slot in active) if (slot.Holder == user) slot.Holder = null;
    }

    void OnEnable() { if (!active.Contains(this)) active.Add(this); }
    void OnDisable() { Holder = null; active.Remove(this); }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetRegistry() => active.Clear();

    void OnDrawGizmos()
    {
        Gizmos.color = IsFree ? new Color(.2f, .8f, .4f) : new Color(.9f, .3f, .2f);
        Gizmos.DrawWireSphere(Stand + Vector3.up * .05f, .25f);
        Gizmos.DrawRay(Stand + Vector3.up * 1.5f, Facing * .5f);
    }
}
