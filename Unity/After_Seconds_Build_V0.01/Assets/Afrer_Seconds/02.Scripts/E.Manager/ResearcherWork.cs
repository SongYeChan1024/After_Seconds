using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

#region 의사코드 Ver 1.0
// 1. 연구원(X01·R01)의 평상 업무 순환: 고르기 → 예약 → 걷기 → 작업 → 해제 → 잠시 대기 → 다시 고르기.
// 2. 고르기: 같은 씬의 FacilitySlot 중 맡은 종류(kinds)이고, 비어 있고, 등급이 자기 등급 이하이며,
//    작업 반경 안이고, 방금 쓴 자리와 최근 실패한 자리가 아닌 곳을 무작위로 하나 고른다.
//    → 자리가 없으면 대기 시간 뒤 다시 찾는다. 자리가 하나뿐이면 방금 쓴 자리도 다시 쓴다.
// 3. 걷기: GuardMotor로 경로를 따라 이동한다.
//    3-1. Arrived → 작업 시작.
//    3-2. Exhausted(경로 없음, 닫힌 문, 막힘) → 접근 실패. 예약을 풀고 그 자리를 일정 시간 제외한다.
// 4. 작업: 그 자리에서 시설 쪽을 보고 정해진 시간 동안 선다. 끝나면 예약을 푼다.
// 5. 예약 해제 시점: 작업 종료, 접근 실패, 도주(Flee), 위치 교환(SwapTarget.Relocated), 비활성·파괴(씬 이탈).
// 6. 보안문은 ColonySecurityDoor가 Clearance를 읽어 플레이어와 같은 등급 규칙으로 연다.
// 7. 애니메이터 Speed에 실제 지면 속도를 넣는다. (GuardLocomotion 컨트롤러와 같은 변수)
// 8. 신고·도주 담당 ResearcherWitness가 같은 몸에 있으면 몸을 두고 다투지 않게 이 컴포넌트를 끈다.
// 9. 켜질 때 자기 방의 업무용 내비 데이터를 등록하고 꺼질 때 내린다. (수용동은 순찰 통로만 내비가 있다)
#endregion

// 연구원 평상 업무. 시설 자리를 예약하고 걸어가 일한 뒤 자리를 돌려준다.
[RequireComponent(typeof(GuardMotor))]
public sealed class ResearcherWork : MonoBehaviour
{
    enum Step { Idle, Walk, Work, Stopped }

    [SerializeField] GuardSettings settings;
    [SerializeField] Animator animator;
    [SerializeField] string[] kinds = { "terminal", "bench", "locker" };
    [SerializeField, Range(0, 3)] int clearance = ColonyClearance.Service;
    [SerializeField] float workRadius = 30f;
    [SerializeField] Vector2 workSeconds = new Vector2(6f, 14f);
    [SerializeField] Vector2 idleSeconds = new Vector2(1f, 3f);
    [SerializeField] float failedCooldown = 12f;
    [SerializeField] NavMeshData navigation; // SubjectHabitatFacilities.BakeWork가 굽는 방 단위 데이터

    NavMeshDataInstance navigationInstance;

    static readonly int Speed = Animator.StringToHash("Speed");
    readonly Dictionary<FacilitySlot, float> failedUntil = new Dictionary<FacilitySlot, float>();
    readonly List<FacilitySlot> candidates = new List<FacilitySlot>();
    GuardMotor motor;
    SwapTarget swap;
    FacilitySlot current, last;
    Step step;
    float timer;
    Vector3 home;

    public int Clearance => clearance;
    public FacilitySlot Current => current;
    public bool Working => step == Step.Work;

    public void SetNavigation(NavMeshData data, float radius)
    {
        navigation = data;
        workRadius = radius;
    }

    public void Configure(GuardSettings guardSettings, Animator body, int heldClearance, params string[] slotKinds)
    {
        settings = guardSettings;
        animator = body;
        clearance = heldClearance;
        if (slotKinds != null && slotKinds.Length > 0) kinds = slotKinds;
    }

    void Awake()
    {
        motor = GetComponent<GuardMotor>();
        swap = GetComponent<SwapTarget>();
        if (!animator) animator = GetComponentInChildren<Animator>();
        home = transform.position;
        if (GetComponent<ResearcherWitness>())
        {
            Debug.LogWarning("ResearcherWork: ResearcherWitness가 같은 몸을 움직이므로 업무 순환을 끕니다.", this);
            enabled = false;
        }
        else if (!settings)
        {
            Debug.LogError("ResearcherWork: GuardSettings를 연결해 주세요.", this);
            enabled = false;
        }
    }

    void OnEnable()
    {
        if (navigation && !navigationInstance.valid) navigationInstance = NavMesh.AddNavMeshData(navigation);
        if (swap) swap.Relocated += Relocated;
        step = Step.Idle;
        timer = Random.Range(idleSeconds.x, idleSeconds.y);
    }

    void OnDisable()
    {
        if (swap) swap.Relocated -= Relocated;
        Drop();
        if (motor) motor.ClearRoute();
        if (animator) animator.SetFloat(Speed, 0f);
        if (navigationInstance.valid) navigationInstance.Remove();
    }

    // 도주·경보 담당이 부른다. 자리를 풀고 멈춘다. 다시 일하게 하려면 Resume.
    public void Flee()
    {
        Drop();
        motor.ClearRoute();
        step = Step.Stopped;
        if (animator) animator.SetFloat(Speed, 0f);
    }

    public void Resume()
    {
        if (step != Step.Stopped) return;
        step = Step.Idle;
        timer = 0f;
    }

    // 교환으로 몸이 다른 곳에 놓이면 이전 자리로 가던 계획이 무의미하므로 풀고 다시 고른다.
    void Relocated()
    {
        if (step == Step.Stopped) return;
        Drop();
        motor.ClearRoute();
        step = Step.Idle;
        timer = Random.Range(idleSeconds.x, idleSeconds.y);
    }

    void FixedUpdate()
    {
        float dt = Time.fixedDeltaTime;
        switch (step)
        {
            case Step.Idle:
                timer -= dt;
                if (timer <= 0f) Choose();
                break;
            case Step.Walk:
                // 다른 이유로 예약을 잃었으면(시설 비활성 등) 다시 고른다.
                if (!current || current.Holder != this) { Rest(); break; }
                motor.Seek(current.Stand, settings, false);
                motor.Move(settings, settings.patrolSpeed, false, dt);
                if (motor.Arrived)
                {
                    step = Step.Work;
                    timer = Random.Range(workSeconds.x, workSeconds.y);
                }
                else if (motor.Exhausted)
                {
                    failedUntil[current] = Time.time + failedCooldown; // 접근 실패: 닫힌 문, 막힌 길
                    Rest();
                }
                break;
            case Step.Work:
                if (!current || current.Holder != this) { Rest(); break; }
                motor.Move(settings, 0f, false, dt, current.Stand + current.Facing); // 제자리에서 시설 쪽으로 돈다
                timer -= dt;
                if (timer <= 0f) Rest();
                break;
        }
        if (animator && step != Step.Stopped) animator.SetFloat(Speed, motor.GroundSpeed, .12f, dt);
    }

    void Choose()
    {
        candidates.Clear();
        var scene = gameObject.scene;
        float now = Time.time;
        foreach (var slot in FacilitySlot.Active)
        {
            if (!slot.IsFree || slot.Clearance > clearance || slot.gameObject.scene != scene) continue;
            if (System.Array.IndexOf(kinds, slot.Kind) < 0) continue;
            if ((slot.Stand - home).sqrMagnitude > workRadius * workRadius) continue;
            if (failedUntil.TryGetValue(slot, out float until) && until > now) continue;
            candidates.Add(slot);
        }
        if (candidates.Count > 1) candidates.Remove(last);
        if (candidates.Count == 0) { timer = Random.Range(idleSeconds.x, idleSeconds.y); return; }

        var pick = candidates[Random.Range(0, candidates.Count)];
        if (!pick.Reserve(this)) { timer = .5f; return; }
        current = pick;
        motor.ClearRoute();
        step = Step.Walk;
    }

    void Rest()
    {
        last = current;
        Drop();
        step = Step.Idle;
        timer = Random.Range(idleSeconds.x, idleSeconds.y);
    }

    void Drop()
    {
        if (current) current.Release(this);
        FacilitySlot.ReleaseAll(this);
        current = null;
    }
}
