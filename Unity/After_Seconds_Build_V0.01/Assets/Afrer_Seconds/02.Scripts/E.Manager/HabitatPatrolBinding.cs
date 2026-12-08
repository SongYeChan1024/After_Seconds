using UnityEngine;
using UnityEngine.AI;

#region 의사코드 Ver 1.0
// 켜질 때: 통로 순찰용 내비 데이터를 등록하고, 저장된 왕복 경로를 경비 근무(GuardDuty)에 넘긴다.
// 매 프레임: 구역에 들어온 플레이어가 바뀌면 경비에게 다시 연결한다. (ColonyWatchBinding과 같은 방식)
// 꺼질 때: 등록한 내비 데이터를 내린다.
#endregion
[RequireComponent(typeof(GuardPresenter), typeof(GuardDuty))]
public sealed class HabitatPatrolBinding : MonoBehaviour
{
    public NavMeshData navigation;
    // 월드 좌표의 왕복 경로. lookouts가 true인 지점에서만 멈춰 주위를 살핀다.
    public Vector3[] route;
    public bool[] lookouts;

    NavMeshDataInstance instance;
    GuardPresenter guard;
    ColonyTravel bound;

    void OnEnable()
    {
        if (navigation) instance = NavMesh.AddNavMeshData(navigation);
        guard = GetComponent<GuardPresenter>();
        if (route != null && route.Length > 1) GetComponent<GuardDuty>().Assign(0, route, 0, null, lookouts);
    }

    void Update()
    {
        var travel = ColonyTravel.Player;
        if (!travel || bound == travel || !travel.Body || !guard.enabled) return;
        if (travel.Body.TryGetComponent<PlayerMotor>(out var motor))
        {
            guard.BindPlayer(motor);
            bound = travel;
        }
    }

    void OnDisable()
    {
        bound = null;
        if (instance.valid) instance.Remove();
    }

    void OnDrawGizmosSelected()
    {
        if (route == null) return;
        Gizmos.color = new Color(1f, .68f, .25f);
        for (int i = 1; i < route.Length; i++) Gizmos.DrawLine(route[i - 1] + Vector3.up * .1f, route[i] + Vector3.up * .1f);
    }
}
