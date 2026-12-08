using System;
using System.Collections.Generic;
using UnityEngine;

#region 의사코드 Ver 1.0
// 게임 중 마우스 커서를 누가 쓰는지 한곳에서 정한다.
// 1. 기본(플레이): 커서를 숨기고 화면 가운데에 잠근다. 마우스는 시점을 돌린다.
// 2. Esc: 커서를 빌린 단말 UI가 없으면 커서를 보이고 풀어 시점과 조작을 멈춘다. 다시 Esc면 잠그고 조작을 돌려준다.
// 3. 단말 UI는 열 때 Acquire(자기), 닫을 때 Release(자기)를 부른다. 빌린 동안에는 커서가 보이고 조작이 멈춘다.
//    빌린 동안 Esc는 CancelRequested로 "닫아 달라"고만 알린다. 닫고 Release하는 것은 UI가 한다.
// 4. 다시 잠근 직후 한 프레임의 마우스 이동은 버려, 커서가 가운데로 돌아가며 생긴 이동으로 시점이 튀지 않게 한다.
// 5. 플레이어가 없는 화면(시작·로딩)에서는 커서를 보이고 푼다.
#endregion
/// <summary>
/// 커서 잠금과 표시의 단일 주인. 흐름: Esc·UI의 빌림/반납 입력 → 커서 자유 여부 판단 → Cursor 상태와 조작 차단 여부 전달.
/// 단말 UI 계약: 열 때 PlayerCursor.Acquire(this), 닫을 때 PlayerCursor.Release(this),
/// 열린 동안 PlayerCursor.CancelRequested를 구독해 Esc에 스스로 닫는다.
/// </summary>
public static class PlayerCursor
{
    static readonly HashSet<object> owners = new HashSet<object>();
    static bool paused;
    static int drivers;
    static int relockFrame = -10;
    static bool? applied;

    /// <summary>커서를 빌린 UI가 있는데 Esc가 눌렸다. 구독한 UI는 스스로 닫고 Release한다.</summary>
    public static event Action CancelRequested;
    /// <summary>커서 자유 상태가 바뀌었다. true = 커서 보임·조작 멈춤.</summary>
    public static event Action<bool> Changed;

    /// <summary>커서가 보이고 풀려 있다. 이 동안 플레이어 이동·시점·행동 입력은 무시된다.</summary>
    public static bool Free => drivers > 0 && (paused || owners.Count > 0);
    /// <summary>단말 UI가 커서를 빌렸다.</summary>
    public static bool HeldByUi => owners.Count > 0;
    /// <summary>시점 회전을 멈춘다. 다시 잠근 프레임과 다음 프레임도 포함한다.</summary>
    public static bool LookBlocked => Free || Time.frameCount <= relockFrame + 1;

    public static void Acquire(object owner)
    {
        if (owner != null && owners.Add(owner)) Apply();
    }

    public static void Release(object owner)
    {
        if (owner != null && owners.Remove(owner)) Apply();
    }

    // PlayerCursorLock이 Esc를 받았을 때 부른다.
    internal static void Escape()
    {
        Prune();
        if (owners.Count > 0) { CancelRequested?.Invoke(); return; }
        paused = !paused;
        Apply();
    }

    internal static void AddDriver() { drivers++; Apply(); }

    internal static void RemoveDriver()
    {
        drivers = Mathf.Max(0, drivers - 1);
        if (drivers == 0) paused = false;
        Apply();
    }

    // 창 포커스를 되찾거나 에디터가 잠금을 풀었을 때 현재 상태를 다시 적용한다.
    internal static void Apply()
    {
        Prune();
        bool free = drivers == 0 || paused || owners.Count > 0;
        Cursor.lockState = free ? CursorLockMode.None : CursorLockMode.Locked;
        Cursor.visible = free;
        if (applied == free) return;
        if (applied == true && !free) relockFrame = Time.frameCount;
        applied = free;
        Changed?.Invoke(Free);
    }

    internal static bool Matches => Cursor.lockState == (applied == true ? CursorLockMode.None : CursorLockMode.Locked);

    // 파괴된 UI가 Release 없이 사라져도 커서가 영영 풀린 채로 남지 않게 한다.
    static void Prune() => owners.RemoveWhere(o => o is UnityEngine.Object u && !u);

    // 도메인 리로드를 끈 에디터 재생에서도 이전 재생의 상태를 남기지 않는다.
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetSession()
    {
        owners.Clear(); paused = false; drivers = 0; relockFrame = -10; applied = null;
        CancelRequested = null; Changed = null;
    }
}
