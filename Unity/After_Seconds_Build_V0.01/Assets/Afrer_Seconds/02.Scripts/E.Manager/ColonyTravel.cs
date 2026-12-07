using UnityEngine;
using UnityEngine.SceneManagement;

public sealed class ColonyTravel : MonoBehaviour
{
    public static ColonyTravel Player {get; private set;}
    public CharacterController Body {get; private set;}
    enum Phase { Idle, Present, InTransit, Arrived }
    public bool Loading => phase != Phase.Idle;
    public bool ReachedSurface => reachedSurface;
    [SerializeField, HideInInspector] Phase phase;
    [SerializeField, HideInInspector] bool reachedSurface, restoreInput;
    [SerializeField, HideInInspector] string regionLabel, destination;
    [SerializeField, HideInInspector] Vector3 landing;
    [SerializeField, HideInInspector] float shown, previousScale, progress;
    [SerializeField, HideInInspector] int presentFrames;
    AsyncOperation operation;
    GUIStyle labelStyle;

    void Awake() => DontDestroyOnLoad(gameObject);

    // A script-domain reload clears static fields and event delegates, but keeps the scene objects.
    void OnEnable()
    {
        if(Player && Player!=this)
        {
            gameObject.SetActive(false);
            Destroy(gameObject);
            return;
        }
        Player=this;
        Body=GetComponentInChildren<CharacterController>(true);
        SceneManager.sceneLoaded-=SceneChanged;
        SceneManager.sceneLoaded+=SceneChanged;
    }

    void OnDisable() => SceneManager.sceneLoaded-=SceneChanged;

    void OnDestroy()
    {
        if(Player!=this)return;
        if(Loading) FinishTravel();
        Player=null;
    }

    void SceneChanged(Scene scene,LoadSceneMode mode)
    {
        if (mode == LoadSceneMode.Single && !ColonyLevelEntry.IsSector(scene.name))
            Destroy(gameObject);
    }

    public void PlaceAt(Vector3 feet)
    {
        Physics.SyncTransforms();
        var b=Body.bounds;
        var shift=feet-new Vector3(b.center.x,b.min.y,b.center.z);
        Body.enabled=false;
        Body.transform.position+=shift;
        Body.enabled=true;
        Physics.SyncTransforms();
    }

    public void ReachSurface()
    {
        if(ReachedSurface)return;
        reachedSurface=true;
        Body.GetComponent<PlayerInventory>().Tell("Reached the factory yard");
    }

    public void Enter(ColonyPortal gate)
    {
        if (Loading) return;
        destination=gate.destination;
        regionLabel=gate.regionLabel;
        landing=gate.arrival;
        phase=Phase.Present;
        presentFrames=2;
        progress=0;
        previousScale=Time.timeScale;
        Time.timeScale=0;
        var presenter=Body.GetComponent<PlayerPresenter>();
        restoreInput=presenter && presenter.enabled;
        if(restoreInput)presenter.enabled=false;
    }

    // Unity owns the native load operation. Its destination and landing survive a managed reload.
    void Update()
    {
        if(phase==Phase.Present)
        {
            if(--presentFrames>0)return;
            shown=Time.realtimeSinceStartup;
            operation=ColonyLevelEntry.LoadSector(destination);
            if(operation==null){FinishTravel();return;}
            phase=Phase.InTransit;
        }
        if(phase==Phase.InTransit)
        {
            if(operation!=null) progress=Mathf.Clamp01(operation.progress/.9f);
            if(SceneManager.GetActiveScene().name!=destination || (operation!=null && !operation.isDone))return;
            PlaceAt(landing);
            progress=1f;
            phase=Phase.Arrived;
        }
        if(phase==Phase.Arrived && Time.realtimeSinceStartup-shown>=.40f) FinishTravel();
    }

    void FinishTravel()
    {
        if(restoreInput && Body && Body.TryGetComponent<PlayerPresenter>(out var presenter))presenter.enabled=true;
        Time.timeScale=previousScale;
        phase=Phase.Idle;
        restoreInput=false;
        operation=null;
    }

    void OnGUI()
    {
        if(!Loading)return;
        GUI.depth=-1000;
        Color old=GUI.color;
        GUI.color=new Color(.035f,.048f,.052f);
        GUI.DrawTexture(new Rect(0,0,Screen.width,Screen.height),Texture2D.whiteTexture);
        if(labelStyle==null)
        {
            labelStyle=new GUIStyle(GUI.skin.label){alignment=TextAnchor.MiddleLeft};

        }
        float width=Mathf.Clamp(Screen.width*.40f,220f,500f);
        float x=(Screen.width-width)*.5f,y=Screen.height*.54f;
        labelStyle.fontSize=Mathf.Clamp(Screen.height/33,18,36);
        GUI.color=new Color(.87f,.90f,.87f);
        GUI.Label(new Rect(x,y-61,width,46),"Loading  /  "+regionLabel,labelStyle);
        GUI.color=new Color(.22f,.27f,.27f);
        GUI.DrawTexture(new Rect(x,y,width,3),Texture2D.whiteTexture);
        GUI.color=new Color(.78f,.65f,.39f);
        GUI.DrawTexture(new Rect(x,y,width*Mathf.Max(.03f,progress),3),Texture2D.whiteTexture);
        GUI.color=old;
    }
}
