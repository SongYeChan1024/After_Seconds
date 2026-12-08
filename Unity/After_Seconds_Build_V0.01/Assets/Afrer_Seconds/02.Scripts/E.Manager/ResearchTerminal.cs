using UnityEngine;

#region 의사코드 Ver 1.0
// 1. 단말 본체(모니터 포함 고정 모델)의 충돌체에 붙는 IInteractable이다. 앞에 사용 자리(FacilitySlot) 하나를 둔다.
// 2. CanInteract: 화면이 이미 열려 있지 않고, 자리가 비었거나 이미 이 플레이어가 잡은 경우에만 고를 수 있다.
//    → 연구원이 서 있으면 프롬프트가 뜨지 않는다. (중복 사용 방지)
// 3. Interact
//    3-1. 필요한 등급이 있으면 ColonyClearance.Check로 판정하고 실패 메시지를 띄운다.
//    3-2. 자리를 플레이어 이름으로 예약하고 FacilityScreen.OpenTerminal로 목록 화면을 연다.
// 4. 화면이 닫히면 Closed가 호출되어 플레이어의 예약을 푼다.
// 5. InReach: 플레이어가 사용 거리 밖으로 밀리거나 교환되면 화면이 스스로 닫힌다.
#endregion

// 연구 단말. 데이터 입력과 목록·본문 열람을 연다. 입력 데이터는 FacilityRecords가 구역 간에 보존한다.
public sealed class ResearchTerminal : MonoBehaviour, IInteractable
{
    [SerializeField] FacilitySlot slot;
    [SerializeField, Range(0, 3)] int clearance;
    [SerializeField] float reach = 3f;

    public FacilitySlot Slot => slot;
    public string InteractionPrompt => "[F] 연구 단말 사용";
    public int InteractionPriority => 1;

    public void Configure(FacilitySlot useSlot, int requiredClearance)
    {
        slot = useSlot;
        clearance = requiredClearance;
        if (slot) slot.Configure("terminal", requiredClearance);
    }

    public bool CanInteract(PlayerInventory actor)
    {
        if (!actor || FacilityScreen.IsOpen) return false;
        return !slot || slot.IsFree || slot.Holder == actor;
    }

    public bool Interact(PlayerInventory actor)
    {
        if (!CanInteract(actor)) return false;
        if (clearance > 0 && !ColonyClearance.Check(clearance, actor)) return false;
        if (slot && !slot.Reserve(actor)) { actor.Tell("단말 사용 중"); return false; }
        if (FacilityScreen.OpenTerminal(this, actor)) return true;
        if (slot) slot.Release(actor);
        return false;
    }

    public bool InReach(PlayerInventory actor) =>
        (actor.transform.position - transform.position).sqrMagnitude <= reach * reach;

    internal void Closed(PlayerInventory actor)
    {
        if (slot) slot.Release(actor);
    }

    void OnDisable()
    {
        if (slot && slot.Holder is PlayerInventory) slot.Release(slot.Holder);
    }
}
