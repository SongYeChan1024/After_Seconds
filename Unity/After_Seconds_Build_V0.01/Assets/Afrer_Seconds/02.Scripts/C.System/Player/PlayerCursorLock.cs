using UnityEngine;
using UnityEngine.InputSystem;

#region 의사코드 Ver 1.0
// 플레이어 몸에 붙어 있는 동안 커서를 잠근다. (PlayerPresenter가 없으면 스스로 붙인다)
// 1. 켜질 때 PlayerCursor에 "플레이 중"을 알린다 → 커서 숨김·잠금.
// 2. 매 프레임 Esc를 보면 PlayerCursor.Escape로 넘긴다. (UI가 빌렸으면 닫기 요청, 아니면 표시/해제 전환)
// 3. 창을 다시 클릭하거나 포커스를 되찾아 잠금이 풀려 있으면 현재 상태를 다시 적용한다.
// 4. 꺼지거나 사라지면(시작 화면 등) 알림을 거둬 커서를 돌려준다.
#endregion
/// <summary>흐름: Esc·창 포커스 입력 → PlayerCursor 상태 갱신 판단 → Cursor 잠금 적용.</summary>
[DisallowMultipleComponent]
public sealed class PlayerCursorLock : MonoBehaviour
{
    private void OnEnable() => PlayerCursor.AddDriver();
    private void OnDisable() => PlayerCursor.RemoveDriver();

    private void Update()
    {
        var keyboard = Keyboard.current;
        if (keyboard != null && keyboard.escapeKey.wasPressedThisFrame) { PlayerCursor.Escape(); return; }
        // 에디터 Game 뷰나 다른 창이 잠금을 풀었다가 포커스가 돌아온 경우
        if (Application.isFocused && !PlayerCursor.Matches) PlayerCursor.Apply();
    }

    private void OnApplicationFocus(bool focused)
    {
        if (focused && isActiveAndEnabled) PlayerCursor.Apply();
    }
}
