using UnityEngine;

[RequireComponent(typeof(BoxCollider))]
public sealed class ColonyPortal : MonoBehaviour
{
    public string destination;
    public string regionLabel;
    public Vector3 arrival;

    void OnTriggerEnter(Collider other)
    {
        var traveler=other.GetComponentInParent<ColonyTravel>();
        if (traveler && other==traveler.Body)
            traveler.Enter(this);
    }
}