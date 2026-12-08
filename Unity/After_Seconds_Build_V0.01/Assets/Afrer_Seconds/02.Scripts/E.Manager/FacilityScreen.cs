using UnityEngine;

#region 의사코드 Ver 1.0
// 1. 단말 화면과 소지품 문서 열람을 한 화면 개체가 그린다. 한 번에 하나만 열린다.
// 2. 열기
//    2-1. OpenTerminal(단말, 플레이어): 목록 모드로 연다. 단말이 꺼지거나 플레이어가 멀어지면 닫는다.
//    2-2. OpenDocument(id): 소지품의 점검표처럼 한 문서만 본문 모드로 연다.
//    2-3. 열 때 PlayerCursor.Acquire로 커서를 빌린다. → 커서가 풀리고 플레이어 조작이 멈춘다. (입력 담당 계약)
//    2-4. Esc는 직접 읽지 않고 PlayerCursor.CancelRequested를 받아 한 단계 뒤로 간다.
// 3. 목록 모드: ↑/↓ 선택, Enter 본문, N 새 기록, Esc 닫기.
// 4. 본문 모드: Esc(또는 Backspace·Enter)로 목록으로 돌아간다. 문서 하나만 연 경우는 바로 닫는다.
// 5. 입력 모드: Tab으로 제목/본문 전환, Ctrl+Enter 저장(FacilityRecords.Add), Esc 취소.
// 6. 씬이 바뀌어 화면 개체가 사라지면 닫힘으로 처리하고 커서를 돌려주고 단말 예약을 푼다.
#endregion

// 연구 단말과 문서 열람용 IMGUI 화면. 입력 차단·커서 복귀는 PlayerCursor(입력 담당)가 처리한다.
public sealed class FacilityScreen : MonoBehaviour
{
    enum Mode { List, Read, Write }

    static FacilityScreen instance;
    public static bool IsOpen => instance && instance.isActiveAndEnabled;

    ResearchTerminal terminal;
    PlayerInventory actor;
    Mode mode;
    bool singleDocument;
    int selected;
    string documentId, draftTitle = "", draftBody = "", notice;
    Vector2 scroll;
    static GUIStyle box, line, picked, body; // 한 번만 만들어 열 때마다 텍스처가 쌓이지 않게 한다.

    public static bool OpenTerminal(ResearchTerminal source, PlayerInventory user)
    {
        if (IsOpen || !source) return false;
        var screen = Create();
        screen.terminal = source;
        screen.actor = user;
        screen.mode = Mode.List;
        return true;
    }

    public static bool OpenDocument(string id)
    {
        if (IsOpen || !FacilityRecords.Find(id, out _)) return false;
        var screen = Create();
        screen.singleDocument = true;
        screen.documentId = id;
        screen.mode = Mode.Read;
        return true;
    }

    public static void Close()
    {
        if (instance) Destroy(instance.gameObject);
    }

    static FacilityScreen Create()
    {
        instance = new GameObject("Facility screen").AddComponent<FacilityScreen>();
        PlayerCursor.Acquire(instance);
        PlayerCursor.CancelRequested += instance.Cancel;
        return instance;
    }

    void OnDestroy()
    {
        PlayerCursor.CancelRequested -= Cancel;
        PlayerCursor.Release(this);
        if (instance != this) return;
        instance = null;
        if (terminal) terminal.Closed(actor);
    }

    // Esc 한 번에 한 단계: 입력 → 목록, 본문 → 목록(단일 문서는 닫기), 목록 → 닫기.
    void Cancel()
    {
        if (mode == Mode.Write) { mode = Mode.List; notice = "입력 취소"; }
        else if (mode == Mode.Read) Back();
        else Close();
    }

    void Update()
    {
        // 단말 사용 중 단말이 꺼지거나 교환 등으로 플레이어가 자리를 벗어나면 화면을 닫는다.
        if (singleDocument) return;
        if (!terminal || !terminal.isActiveAndEnabled || !actor || !terminal.InReach(actor)) Close();
    }

    void OnGUI()
    {
        Styles();
        var e = Event.current;
        var entries = FacilityRecords.All();
        float w = Mathf.Min(760f, Screen.width - 40f), h = Mathf.Min(520f, Screen.height - 40f);
        var area = new Rect((Screen.width - w) * .5f, (Screen.height - h) * .5f, w, h);
        GUI.Box(area, GUIContent.none, box);
        GUILayout.BeginArea(new Rect(area.x + 18f, area.y + 14f, w - 36f, h - 28f));

        if (mode == Mode.List)
        {
            selected = Mathf.Clamp(selected, 0, Mathf.Max(0, entries.Count - 1));
            if (e.type == EventType.KeyDown)
            {
                if (e.keyCode == KeyCode.UpArrow) { selected = Mathf.Max(0, selected - 1); e.Use(); }
                else if (e.keyCode == KeyCode.DownArrow) { selected = Mathf.Min(entries.Count - 1, selected + 1); e.Use(); }
                else if ((e.keyCode == KeyCode.Return || e.keyCode == KeyCode.KeypadEnter) && entries.Count > 0) { Read(entries[selected].id); e.Use(); }
                else if (e.keyCode == KeyCode.N) { BeginWrite(); e.Use(); }
            }
            GUILayout.Label("RESEARCH TERMINAL  ·  기록 " + entries.Count + "건", line);
            if (!string.IsNullOrEmpty(notice)) GUILayout.Label(notice, line);
            scroll = GUILayout.BeginScrollView(scroll);
            for (int i = 0; i < entries.Count; i++)
            {
                string mark = entries[i].authored ? "[입력] " : "[원문] ";
                if (GUILayout.Button(mark + entries[i].title, i == selected ? picked : line)) { selected = i; Read(entries[i].id); }
            }
            GUILayout.EndScrollView();
            GUILayout.Label("↑↓ 선택   Enter 열람   N 새 기록   Esc 닫기", line);
        }
        else if (mode == Mode.Read)
        {
            if (e.type == EventType.KeyDown && (e.keyCode == KeyCode.Backspace || e.keyCode == KeyCode.Return))
            {
                e.Use();
                Back();
            }
            if (FacilityRecords.Find(documentId, out var entry))
            {
                GUILayout.Label(entry.title, picked);
                scroll = GUILayout.BeginScrollView(scroll);
                GUILayout.Label(entry.body, body);
                GUILayout.EndScrollView();
            }
            else GUILayout.Label("문서를 찾을 수 없음", line);
            GUILayout.Label(singleDocument ? "Esc 닫기" : "Esc 목록으로", line);
        }
        else
        {
            if (e.type == EventType.KeyDown)
            {
                if ((e.keyCode == KeyCode.Return || e.keyCode == KeyCode.KeypadEnter) && (e.control || e.command)) { e.Use(); Save(); }
                else if (e.keyCode == KeyCode.Tab)
                {
                    e.Use();
                    GUI.FocusControl(GUI.GetNameOfFocusedControl() == "title" ? "body" : "title");
                }
            }
            if (mode == Mode.Write)
            {
                GUILayout.Label("새 기록  (Tab 전환 · Ctrl+Enter 저장 · Esc 취소)", line);
                GUI.SetNextControlName("title");
                draftTitle = GUILayout.TextField(draftTitle, FacilityRecords.TitleLimit);
                GUI.SetNextControlName("body");
                draftBody = GUILayout.TextArea(draftBody, FacilityRecords.BodyLimit, GUILayout.ExpandHeight(true));
                GUILayout.BeginHorizontal();
                if (GUILayout.Button("저장")) Save();
                if (GUILayout.Button("취소")) { mode = Mode.List; notice = "입력 취소"; }
                GUILayout.EndHorizontal();
                if (e.type == EventType.Repaint && string.IsNullOrEmpty(GUI.GetNameOfFocusedControl())) GUI.FocusControl("title");
            }
        }
        GUILayout.EndArea();
    }

    void Read(string id)
    {
        documentId = id;
        mode = Mode.Read;
        scroll = Vector2.zero;
    }

    void Back()
    {
        if (singleDocument) { Close(); return; }
        mode = Mode.List;
        scroll = Vector2.zero;
    }

    void BeginWrite()
    {
        draftTitle = draftBody = "";
        notice = null;
        mode = Mode.Write;
        GUI.FocusControl("title");
    }

    void Save()
    {
        if (!FacilityRecords.Add(draftTitle, draftBody)) { notice = "본문이 비어 저장하지 않음"; return; }
        notice = "저장됨";
        mode = Mode.List;
        selected = FacilityRecords.All().Count - 1;
    }

    void Styles()
    {
        if (box != null) return;
        var dark = new Texture2D(1, 1);
        dark.SetPixel(0, 0, new Color(.03f, .07f, .06f, .94f));
        dark.Apply();
        box = new GUIStyle(GUI.skin.box) { normal = { background = dark } };
        line = new GUIStyle(GUI.skin.label) { fontSize = 16, normal = { textColor = new Color(.55f, .95f, .70f) } };
        picked = new GUIStyle(line) { fontStyle = FontStyle.Bold, normal = { textColor = Color.white } };
        body = new GUIStyle(line) { wordWrap = true, fontSize = 17, normal = { textColor = new Color(.85f, 1f, .9f) } };
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() => instance = null;
}
