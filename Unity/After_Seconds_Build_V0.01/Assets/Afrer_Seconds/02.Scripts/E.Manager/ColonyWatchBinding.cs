using UnityEngine;
using UnityEngine.AI;

[RequireComponent(typeof(GuardPresenter), typeof(GuardDuty))]
public sealed class ColonyWatchBinding : MonoBehaviour
{
    public NavMeshData navigation;
    public Vector3 openLaneFeet;
    public Vector3 screenedFeet;
    public BoxCollider sightCover;

    NavMeshDataInstance instance;
    GuardPresenter guard;
    ColonyTravel bound;

    void OnEnable()
    {
        if (navigation) instance = NavMesh.AddNavMeshData(navigation);
        guard = GetComponent<GuardPresenter>();
        Vector3 feet = transform.position;
        GetComponent<GuardDuty>().Watch(new[] { feet }, DomeWatchMode.Standing, transform.eulerAngles.y, feet);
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
        Gizmos.color = new Color(.27f, .85f, .77f);
        Gizmos.DrawWireSphere(screenedFeet + Vector3.up * .6f, .25f);
        Gizmos.color = new Color(1f, .68f, .25f);
        Gizmos.DrawWireSphere(openLaneFeet + Vector3.up * .9f, .25f);
    }
}
