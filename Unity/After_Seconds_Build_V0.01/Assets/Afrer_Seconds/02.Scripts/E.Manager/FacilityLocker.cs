using UnityEngine;

#region 의사코드 Ver 1.0
// 1. 수납장·배전함 공용. 몸체 루트에 붙고, 움직이는 문짝(경첩 축) 하나와 내용물 묶음 하나를 가진다.
// 2. 닫힘: 우선순위 1로 "[F] 열기". 내용물 WorldItem은 꺼 두어 문 너머로 집히지 않는다.
// 3. Interact: 열림/닫힘을 뒤집는다. 필요한 등급이 있으면 ColonyClearance.Check로 판정한다.
// 4. 매 프레임 진행도를 0~1로 옮기고 문짝을 닫힌 회전 × 축 회전(openAngle × 진행도)으로 돌린다.
// 5. 완전히 열리면 내용물 WorldItem을 켠다. 열린 동안 우선순위를 -1로 낮춰 안의 물건(0)이 먼저 잡히게 한다.
//    → 물건을 보지 않고 문짝을 보면 "[F] 닫기"가 뜬다.
// 6. 닫기 시작하면 남은 내용물을 다시 끈다. 집어 간 물건은 부모가 바뀌어 묶음에서 빠지므로 영향이 없다.
#endregion

// 열고 닫는 수납 시설. 안의 개별 물건은 기존 WorldItem 줍기로 가져간다.
public sealed class FacilityLocker : MonoBehaviour, IInteractable
{
    [SerializeField] Transform door;
    [SerializeField] Vector3 hingeAxis = Vector3.up;
    [SerializeField] float openAngle = 105f;
    [SerializeField] float openSeconds = .45f;
    [SerializeField] Transform contents;
    [SerializeField, Range(0, 3)] int clearance;
    [SerializeField] string label = "수납장";

    [SerializeField, HideInInspector] Quaternion closedRotation = Quaternion.identity;
    [SerializeField, HideInInspector] bool captured;
    bool open;
    float progress;

    public bool IsOpen => open;
    public string InteractionPrompt => open ? "[F] " + label + " 닫기" : "[F] " + label + " 열기";
    public int InteractionPriority => open ? -1 : 1;

    public void Configure(Transform movingDoor, Vector3 axis, float angle, Transform contentRoot, string name, int requiredClearance)
    {
        door = movingDoor;
        hingeAxis = axis;
        openAngle = angle;
        contents = contentRoot;
        label = name;
        clearance = requiredClearance;
        Capture();
    }

    void Capture()
    {
        if (!door) return;
        closedRotation = door.localRotation;
        captured = true;
    }

    void Awake()
    {
        if (!captured) Capture();
        SetContents(false);
    }

    public bool CanInteract(PlayerInventory actor) => actor && door;

    public bool Interact(PlayerInventory actor)
    {
        if (!CanInteract(actor)) return false;
        if (!open && clearance > 0 && !ColonyClearance.Check(clearance, actor)) return false;
        open = !open;
        if (!open) SetContents(false);
        return true;
    }

    void Update()
    {
        if (!door) return;
        float target = open ? 1f : 0f;
        if (Mathf.Approximately(progress, target)) return;
        progress = Mathf.MoveTowards(progress, target, Time.deltaTime / Mathf.Max(.01f, openSeconds));
        door.localRotation = closedRotation * Quaternion.AngleAxis(openAngle * Mathf.SmoothStep(0f, 1f, progress), hingeAxis);
        if (open && progress >= 1f) SetContents(true);
    }

    void SetContents(bool usable)
    {
        if (!contents) return;
        foreach (var item in contents.GetComponentsInChildren<WorldItem>(true)) item.enabled = usable;
    }
}
