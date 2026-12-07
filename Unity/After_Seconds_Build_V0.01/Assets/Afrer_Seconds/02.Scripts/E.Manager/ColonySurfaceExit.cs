using UnityEngine;

[RequireComponent(typeof(BoxCollider))]
public sealed class ColonySurfaceExit : MonoBehaviour
{
    void OnTriggerEnter(Collider other)
    {
        var player=other.GetComponentInParent<ColonyTravel>();
        if(player && player.Body==other)player.ReachSurface();
    }
}