using UnityEngine;

[DisallowMultipleComponent, RequireComponent(typeof(WorldItem))]
public sealed class ColonyPickupHatchCup : MonoBehaviour
{
    // This unique source is consumed for the lifetime of the current Colony player.
    static ColonyTravel claimedBy;
    WorldItem item;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetSession() => claimedBy = null;

    void Awake()
    {
        item = GetComponent<WorldItem>();
        if (claimedBy && claimedBy == ColonyTravel.Player)
        {
            gameObject.SetActive(false);
            Destroy(gameObject);
        }
    }

    void OnDisable()
    {
        // WorldItem.TryStore sets ownership before deactivating and reparenting the item.
        if (item && item.IsStored && ColonyTravel.Player)
            claimedBy = ColonyTravel.Player;
    }
}
