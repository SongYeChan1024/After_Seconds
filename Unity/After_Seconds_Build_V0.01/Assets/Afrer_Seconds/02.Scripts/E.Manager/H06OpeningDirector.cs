using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;

#region 의사코드 Ver 1.0
// 1. 다른 돔에서 돌아온 경우(이미 L1 이상): 배식 경비와 식판을 숨기고 끝낸다.
//    → 경비가 다시 쓰러져 L1 카드·권총이 또 생기는 중복을 막는다. 보유 등급은 건드리지 않는다.
// 2. 새 캠페인(L0): ColonyLevelEntry가 플레이어를 만들 때까지 한 프레임 기다린다.
// 3. 선반의 시작 카드를 숨긴다. 첫 L1은 경비가 떨어뜨린 카드로 얻는다.
// 4. 조작과 화면 UI를 잠그고 기존 B5MealOpening 연출(식판 밀침 → 실제 명중 → 3초 교환)을 재생한다.
// 5. 교환이 실패하면 기존 도입처럼 Enter로 첫 장면을 다시 시작한다.
// 6. 조작과 UI를 돌려준다. 카드와 권총은 플레이어가 직원 쪽에서 직접 [F]로 줍는다.
#endregion
public sealed class H06OpeningDirector : MonoBehaviour
{
    [SerializeField] B5MealOpening opening;
    [SerializeField] GameObject starterCard;
    // 복귀 방문 때 숨길 오프닝 전용 물체(배식 경비, 식판)
    [SerializeField] GameObject[] retireOnReturn;

    IEnumerator Start()
    {
        if (ColonyClearance.CurrentLevel > ColonyClearance.None) { Retire(); yield break; }
        yield return null;
        var travel = ColonyTravel.Player;
        if (!opening || !travel || !travel.Body || ColonyClearance.CurrentLevel > ColonyClearance.None) { Retire(); yield break; }

        var player = travel.Body;
        var presenter = player.GetComponent<PlayerPresenter>();
        var hud = travel.GetComponentInChildren<PlayerInventoryView>(true);
        var canvas = hud ? hud.GetComponent<Canvas>() : null;
        bool hadControl = presenter && presenter.enabled;
        bool showedHud = canvas && canvas.enabled;
        string previousPrompt = hud ? hud.EncounterPrompt : null;
        if (starterCard) starterCard.SetActive(false);
        if (presenter) presenter.enabled = false;
        if (canvas) canvas.enabled = false;
        try
        {
            opening.Prepare(player.GetComponent<PlayerMotor>());
            yield return opening.Play();
            if (!opening.Completed)
            {
                player.GetComponent<PlayerSwap>().ClearPending();
                Debug.LogError("H06 첫 식판의 충돌과 교환 착지 공간을 확인해 주세요.", this);
                if (canvas) canvas.enabled = true;
                if (hud) hud.EncounterPrompt = "배식구가 막혔다 · Enter로 다시 시작";
                yield return new WaitUntil(() => Keyboard.current != null && Keyboard.current.enterKey.wasPressedThisFrame);
                ColonyLevelEntry.LoadSector(gameObject.scene.name);
            }
        }
        finally
        {
            // 연출이 중간에 끊겨도 조작은 반드시 돌려준다.
            if (hud) hud.EncounterPrompt = previousPrompt;
            if (canvas) canvas.enabled = showedHud;
            if (presenter && hadControl) presenter.enabled = true;
        }
    }

    void Retire()
    {
        foreach (var item in retireOnReturn) if (item) item.SetActive(false);
    }
}
