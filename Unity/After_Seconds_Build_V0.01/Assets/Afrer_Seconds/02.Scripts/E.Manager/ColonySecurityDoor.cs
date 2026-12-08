using System.Collections;
using System.Collections.Generic;
using UnityEngine;

// Pseudocode: every actor in the sensor is tracked (anti-crush). The lift starts to open only while an
// authorized actor is inside: a guard, or the player holding at least this door's clearance
// (ColonyClearance, 0 = open access). Once the lift has moved, anyone still inside holds it open, so it
// never closes on a body. A denied player gets a red lamp, the reader shows needed/held tier, and the
// message repeats on every re-entry; picking up a card while standing inside opens the door.
[DisallowMultipleComponent]
[RequireComponent(typeof(BoxCollider), typeof(Rigidbody))]
public sealed class ColonySecurityDoor : MonoBehaviour
{
    [SerializeField] string station;
    [SerializeField] Transform lift;
    [SerializeField] float travel;
    [SerializeField] BoxCollider[] panels;
    [SerializeField] Renderer[] indicators;
    [SerializeField] Material closedSignal, openSignal;
    [SerializeField] int clearance;
    [SerializeField] Material deniedSignal;
    [SerializeField] TextMesh[] readers;
    readonly HashSet<Collider> occupants = new HashSet<Collider>();
    Coroutine animationLoop;
    BoxCollider sensor;
    Material shown;
    float progress, deniedUntil;
    bool playerInside;
    const float OpenSeconds = .55f, CloseSeconds = .80f, HoldSeconds = .85f, DeniedSeconds = 1.6f;

    // Clearance per room pair, the same at both ends of a link (level.json ids). Every security door needs
    // at least L1 (Default); the table lists the higher pairs. Card carriers stand inside passages:
    // L2 on R06-R08 (L1 door), L3 on P02-P04 (L2 door). Normal play (checked offline over level.json with
    // passage nodes): H06 starter L1 -> H08 ... X01 -> R01-R02 -> R06-R08 passage L2 -> R04-P02 ->
    // P02-P04 passage L3 -> P01-C02 -> C02-F. L2 also opens the outer lobby C01 and the staff wing (R01-C01,
    // C01-W08). The SecurityHub guard is posted in C04-C05 behind L3 doors. Every C02 exit also requires L3.
    // shortcut: design table in code next to ColonyClearance.GuardDrop; move both to a 06.Data asset when tuned.
    public const int Default = 1;
    static readonly Dictionary<string, int> Gates = new Dictionary<string, int>
    {
        { "P02|R04", 2 }, { "P10|R03", 2 }, { "P02|P04", 2 }, { "C01|R01", 2 }, { "C01|W08", 2 },
        { "C02|P01", 3 }, { "C02|F", 3 }, { "C01|C02", 3 }, { "C02|C05", 3 }, { "C02|C06", 3 },
        { "C01|C03", 3 }, { "C01|C04", 3 }, { "C01|C06", 3 }, { "C03|W03", 3 }, { "C06|R06", 3 }, { "C04|C05", 3 },
    };

    public string StationId => station;
    public float OpenFraction => progress;
    public bool IsOpen => progress >= 1f;
    public int Clearance => clearance;
    public BoxCollider Sensor => sensor ? sensor : GetComponent<BoxCollider>();
    public BoxCollider[] Panels => panels;

    public static int TierFor(string a, string b)
        => Gates.TryGetValue(string.CompareOrdinal(a, b) < 0 ? a + "|" + b : b + "|" + a, out int tier) ? tier : Default;

    public void Configure(string id, Transform assembly, float liftDistance, BoxCollider panel,
        Renderer[] lamps, Material closed, Material open)
    {
        station = id;
        lift = assembly;
        travel = liftDistance;
        panels = new[] { panel };
        indicators = lamps;
        closedSignal = closed;
        openSignal = open;
    }

    public void SetAccess(int tier, Material denied, TextMesh[] faces)
    {
        clearance = Mathf.Clamp(tier, 0, 3);
        deniedSignal = denied;
        readers = faces;
        RefreshReaders();
    }

    void Awake()
    {
        sensor = GetComponent<BoxCollider>();
        // Material-only refresh: saved readers keep their text geometry, only the overlay font material
        // is swapped for the shared depth-tested one (no scene rebuild needed).
        if (readers != null)
            foreach (var face in readers)
                if (face && face.TryGetComponent(out MeshRenderer text)) text.sharedMaterial = ColonyLabelText.Material;
        ApplyPosition(0f);
        ShowSignal();
        RefreshReaders();
    }

    static bool IsActor(Collider other)
    {
        return other && !other.isTrigger && (other is CharacterController ||
            other.GetComponentInParent<GuardPresenter>() || other.GetComponentInParent<PlayerMotor>());
    }

    static bool IsPlayer(Collider other) => other.GetComponentInParent<PlayerMotor>() && !other.GetComponentInParent<GuardPresenter>();

    // Player: held card tier. Guard: alive and its sector's card rank (ColonyClearance.GuardTier).
    // Any other controller never opens the lift; it only counts as an obstruction.
    bool Allowed(Collider actor)
    {
        if (clearance <= 0) return true;
        if (IsPlayer(actor)) return ColonyClearance.CurrentLevel >= clearance;
        // 연구원도 플레이어와 같은 등급 비교를 쓴다. 등급이 모자라면 경로가 막혀 ResearcherWork가 접근 실패로 자리를 푼다.
        var researcher = actor.GetComponentInParent<ResearcherWork>();
        if (researcher) return researcher.isActiveAndEnabled && researcher.Clearance >= clearance;
        var guard = actor.GetComponentInParent<GuardPresenter>();
        return guard && guard.isActiveAndEnabled && !guard.IsDown &&
               ColonyClearance.GuardTier(guard.gameObject.scene.name) >= clearance;
    }

    static readonly Collider[] probe = new Collider[16];

    // Anti-crush uses only the leaf's own swept slab (opening width x height, 1.2 m deep), not the broad
    // sensor, so a denied player loitering near the door cannot keep a nearly closed lift open.
    bool Obstructed()
    {
        if (panels == null || panels.Length == 0 || !panels[0]) return false;
        var size = panels[0].size;
        var half = new Vector3(size.x * .5f, size.y * .5f, .6f);
        int count = Physics.OverlapBoxNonAlloc(transform.TransformPoint(0f, half.y, 0f), half, probe,
            transform.rotation, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < count; i++) if (IsActor(probe[i])) return true;
        return false;
    }

    void OnTriggerEnter(Collider other)
    {
        if (!IsActor(other) || !occupants.Add(other)) return;
        if (clearance > 0 && IsPlayer(other))
        {
            playerInside = true;
            if (!ColonyClearance.Check(clearance, other.GetComponentInParent<PlayerInventory>()))
                deniedUntil = Time.time + DeniedSeconds;
            ShowSignal();
            RefreshReaders();
        }
        if (animationLoop == null) animationLoop = StartCoroutine(Animate());
    }

    void OnTriggerExit(Collider other) => occupants.Remove(other);

    void OnDisable()
    {
        if (animationLoop != null) StopCoroutine(animationLoop);
        animationLoop = null;
        occupants.Clear();
        playerInside = false;
        if (lift && Application.isPlaying) { ApplyPosition(0f); ShowSignal(); RefreshReaders(); }
    }

    bool Gone(Collider actor)
    {
        if (!actor || !actor.enabled || !actor.gameObject.activeInHierarchy) return true;
        var bounds = actor.bounds;
        var local = transform.InverseTransformPoint(bounds.center) - sensor.center;
        float radius = Mathf.Max(bounds.extents.x, bounds.extents.z);
        var half = sensor.size * .5f;
        return Mathf.Abs(local.x) > half.x + radius || Mathf.Abs(local.z) > half.z + radius ||
               Mathf.Abs(local.y) > half.y + bounds.extents.y;
    }

    IEnumerator Animate()
    {
        float lastHeld = float.NegativeInfinity, nextCleanup = 0f;
        while (true)
        {
            if (Time.time >= nextCleanup)
            {
                occupants.RemoveWhere(Gone);
                playerInside = false;
                foreach (var actor in occupants) if (IsPlayer(actor)) { playerInside = true; break; }
                RefreshReaders();
                nextCleanup = Time.time + .15f;
            }
            bool authorized = false;
            foreach (var actor in occupants) if (Allowed(actor)) { authorized = true; break; }
            // Anti-crush: once the lift has moved, a body in the leaf slab keeps it open.
            bool held = authorized || (progress > 0f && Obstructed());
            if (held) lastHeld = Time.time;
            bool opening = held || Time.time - lastHeld < HoldSeconds;
            float target = opening ? 1f : 0f;
            if (progress != target) ApplyPosition(Mathf.MoveTowards(progress, target, Time.deltaTime / (opening ? OpenSeconds : CloseSeconds)));
            ShowSignal();
            if (!opening && progress == 0f && occupants.Count == 0) break;
            yield return null;
        }
        playerInside = false;
        ShowSignal();
        RefreshReaders();
        animationLoop = null;
    }

    void ApplyPosition(float amount)
    {
        progress = amount;
        lift.localPosition = Vector3.up * (travel * amount);
        foreach (var panel in panels) panel.enabled = !IsOpen;
    }

    // Amber closed, green open, red for a short time after a denial.
    void ShowSignal()
    {
        var target = IsOpen ? openSignal : Time.time < deniedUntil && deniedSignal ? deniedSignal : closedSignal;
        if (target == shown) return;
        shown = target;
        foreach (var lamp in indicators) if (lamp) lamp.sharedMaterial = target;
    }

    // Both faces: needed tier always; held tier only while the player is at the door.
    void RefreshReaders()
    {
        if (readers == null || readers.Length == 0) return;
        int held = playerInside ? ColonyClearance.CurrentLevel : 0; // no player lookup in edit mode or when idle
        bool denied = Time.time < deniedUntil;
        string text = "L" + clearance + " " + ColonyClearance.Name(clearance) + "\n" +
            (playerInside ? (held >= clearance ? "GRANTED  " : "DENIED  ") + "HELD L" + held : "CARD REQUIRED");
        var color = playerInside ? (held >= clearance ? new Color(.35f, 1f, .5f) : new Color(1f, .3f, .25f))
                  : denied ? new Color(1f, .3f, .25f) : new Color(1f, .68f, .2f);
        foreach (var face in readers)
        {
            if (!face) continue;
            if (face.text != text) face.text = text;
            face.color = color;
        }
    }
}
