using UnityEngine;
using UnityEngine.SceneManagement;

// Pseudocode: a physical facility badge in the world. It is found through the normal [F] focus
// (PlayerInventory: 2.2 m pickup distance, line of sight), so it is never granted at range or from a live guard.
// Taking it raises ColonyClearance and removes the card. It does not use an inventory slot.
// A scene-placed starter card stays hidden on return visits once its tier is already held.
[DisallowMultipleComponent]
public sealed class ColonyKeycard : MonoBehaviour, IInteractable
{
    [SerializeField, Range(1, 3)] int level = 1;
    [SerializeField] bool starter;
    public int Level => level;
    public int InteractionPriority => 2; // above the guard takedown (1) and loose items (0)
    public string InteractionPrompt => "[F] Take L" + level + " " + ColonyClearance.Name(level) + " card";
    public bool CanInteract(PlayerInventory actor) => isActiveAndEnabled && actor;
    public bool Interact(PlayerInventory actor)
    {
        if (!CanInteract(actor) || !ColonyClearance.Grant(level, actor)) return false;
        gameObject.SetActive(false);
        Destroy(gameObject);
        return true;
    }

    public void SetStarter(int tier) { level = Mathf.Clamp(tier, 1, 3); starter = true; }

    // Start, not Awake: Drop sets the level after AddComponent, and the held tier is known by then.
    void Start()
    {
        if (starter && ColonyClearance.CurrentLevel >= level) { gameObject.SetActive(false); return; }
        if (!GetComponent<Collider>())
        {
            var box = gameObject.AddComponent<BoxCollider>();
            box.size = new Vector3(.086f, .012f, .054f);
        }
        if (!transform.Find("Badge")) Badge(transform, level);
    }

    static Mesh cube;
    static Material lit;
    static Font font;
    static MaterialPropertyBlock block;

    // Shared low-cost badge: pale holder, tier-coloured department stripe, printed "L<n>" numeral.
    // Lies flat in the card's local XZ plane, face up (+Y). No colliders.
    public static Transform Badge(Transform parent, int tier)
    {
        if (!cube)
        {
            var probe = GameObject.CreatePrimitive(PrimitiveType.Cube);
            cube = probe.GetComponent<MeshFilter>().sharedMesh;
            lit = probe.GetComponent<Renderer>().sharedMaterial; // pipeline default material, shared
            Destroy(probe);
            font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            block = new MaterialPropertyBlock();
        }
        var root = new GameObject("Badge").transform;
        root.SetParent(parent, false);
        Part(root, "Holder", Vector3.zero, new Vector3(.086f, .006f, .054f), new Color(.86f, .87f, .84f));
        Part(root, "Department stripe", new Vector3(-.029f, .0032f, 0f), new Vector3(.024f, .001f, .054f), ColonyClearance.Tint(tier));
        Part(root, "Photo", new Vector3(-.006f, .0032f, .006f), new Vector3(.016f, .001f, .02f), new Color(.32f, .34f, .36f));
        var text = new GameObject("Tier numeral");
        text.transform.SetParent(root, false);
        text.transform.localPosition = new Vector3(.022f, .0036f, 0f);
        text.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
        var mesh = text.AddComponent<TextMesh>();
        mesh.font = font; mesh.text = "L" + tier; mesh.fontSize = 64; mesh.characterSize = .0042f;
        mesh.anchor = TextAnchor.MiddleCenter; mesh.alignment = TextAlignment.Center; mesh.fontStyle = FontStyle.Bold;
        mesh.color = new Color(.05f, .05f, .06f);
        text.GetComponent<MeshRenderer>().sharedMaterial = ColonyLabelText.Material; // depth-tested (projects-59), falls back to the font material
        return root;
    }

    static void Part(Transform root, string name, Vector3 at, Vector3 size, Color color)
    {
        var go = new GameObject(name);
        go.transform.SetParent(root, false);
        go.transform.localPosition = at; go.transform.localScale = size;
        go.AddComponent<MeshFilter>().sharedMesh = cube;
        var r = go.AddComponent<MeshRenderer>();
        r.sharedMaterial = lit;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        block.Clear(); block.SetColor("_BaseColor", color); block.SetColor("_Color", color);
        r.SetPropertyBlock(block);
    }

    // Dropped on the player's side of the body: takedown is from behind and the body falls forward.
    public static ColonyKeycard Drop(int tier, Transform guard)
    {
        var go = new GameObject("Clearance card L" + tier);
        SceneManager.MoveGameObjectToScene(go, guard.gameObject.scene);
        Vector3 back = Vector3.ProjectOnPlane(-guard.forward, Vector3.up).normalized;
        go.transform.SetPositionAndRotation(guard.position + Vector3.up * .9f + back * .45f, Quaternion.Euler(0f, guard.eulerAngles.y + 30f, 0f));
        var card = go.AddComponent<ColonyKeycard>();
        card.level = tier;
        go.AddComponent<BoxCollider>().size = new Vector3(.086f, .012f, .054f);
        var body = go.AddComponent<Rigidbody>();
        body.mass = .05f;
        body.interpolation = RigidbodyInterpolation.Interpolate;
        body.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
        body.linearVelocity = back * .9f + Vector3.up * .6f;
        return card;
    }

    void OnDrawGizmos()
    {
        Gizmos.color = ColonyClearance.Tint(level);
        Gizmos.matrix = transform.localToWorldMatrix;
        Gizmos.DrawWireCube(Vector3.zero, new Vector3(.086f, .02f, .054f));
    }
}
