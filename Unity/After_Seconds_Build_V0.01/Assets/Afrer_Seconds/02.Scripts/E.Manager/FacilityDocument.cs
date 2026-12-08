using UnityEngine;

#region 의사코드 Ver 1.0
// 1. 들고 다닐 수 있는 문서(점검표)의 WorldItem 옆에 붙어 원문 id만 가진다.
// 2. TryRead(소지품에서 선택한 물건): 문서가 붙어 있으면 FacilityScreen.OpenDocument(id)로 본문을 연다.
//    → 단말의 목록에서 같은 id를 열면 같은 원문이 보인다.
// 3. 소지품에서 V를 누르면 입력 담당이 PlayerInventory.ReadRequested를 보낸다. 시작할 때 TryRead를 한 번만 구독한다.
#endregion

// 소지품 문서. 본문은 FacilityRecords의 원문을 참조한다.
[DisallowMultipleComponent]
public sealed class FacilityDocument : MonoBehaviour
{
    [SerializeField] string documentId = FacilityRecords.Checklist;
    public string DocumentId => documentId;

    public void Configure(string id) => documentId = id;

    public static bool TryRead(WorldItem item)
    {
        // 소지품에 든 물건은 비활성이라 GetComponent는 그대로 동작한다.
        return item && item.TryGetComponent(out FacilityDocument doc) && FacilityScreen.OpenDocument(doc.documentId);
    }

    // 정적 이벤트라 씬이 바뀌어도 남는다. -= 후 += 로 도메인 리로드 없이 재생해도 한 번만 구독한다.
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void Hook()
    {
        PlayerInventory.ReadRequested -= TryRead;
        PlayerInventory.ReadRequested += TryRead;
    }
}
