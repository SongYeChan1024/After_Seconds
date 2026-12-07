using System;
using UnityEngine;

// Pseudocode: guards in a tiered sector wear a visible badge on the chest. A guard taken down
// (GuardLoadout.AnyTakenDown: takedown or damage) drops that badge next to the body as a ColonyKeycard.
// The player must walk up and take the card ([F]); only then the tier is raised (never lowered).
// The tier lives on the persistent player rig (ColonyTravel, DontDestroyOnLoad), so it survives
// the six Single sector loads, same-sector reloads and script-domain reloads (serialized field);
// a fresh run (Intro -> Loading, a non-sector scene) destroys the rig, so a new run starts at 0.
// Door readers (projects-59) ask CurrentLevel or Check(required, actor).
[DisallowMultipleComponent]
public sealed class ColonyClearance : MonoBehaviour
{
    public const int None = 0, Service = 1, Technical = 2, Security = 3;
    // Card tier dropped by guards per sector, in ColonyLevelEntry.Scenes order
    // (SubjectHabitat, ResearchArchive, StaffQuarters, SecurityHub, LogisticsPlant, FactoryExterior).
    // shortcut: design table in code; move to a settings asset in 06.Data once designers tune it.
    static readonly int[] GuardDrop = { Service, Technical, Technical, Security, Security, None };
    static readonly string[] Names = { "NONE", "SERVICE", "TECHNICAL", "SECURITY" };
    static readonly Color[] Tints = { Color.gray, new Color(.25f, .62f, .32f), new Color(.93f, .62f, .16f), new Color(.80f, .17f, .14f) };
    const string Worn = "Worn clearance badge";

    [SerializeField, HideInInspector] int level;
    GUIStyle style;
    static PlayerInventory fallback; // only used when no ColonyTravel rig exists (bare scene play)

    public static int CurrentLevel { get { var h = Holder(null); return h && h.TryGetComponent(out ColonyClearance c) ? c.level : None; } }
    public static string Name(int tier) => Names[Mathf.Clamp(tier, None, Security)];
    public static Color Tint(int tier) => Tints[Mathf.Clamp(tier, None, Security)];
    public static int GuardTier(string sceneName)
    {
        int sector = Array.IndexOf(ColonyLevelEntry.Scenes, sceneName);
        return sector >= 0 ? GuardDrop[sector] : None;
    }

    // Raise the held tier from a card the player took. Duplicate or lower cards are consumed without change.
    public static bool Grant(int tier, PlayerInventory actor)
    {
        var holder = Holder(actor);
        if (!holder || tier <= None) return false;
        if (!holder.TryGetComponent(out ColonyClearance clearance)) clearance = holder.AddComponent<ColonyClearance>();
        if (tier <= clearance.level)
        {
            if (actor) actor.Tell("Card L" + tier + " - already cleared L" + clearance.level + " " + Name(clearance.level));
            return true;
        }
        clearance.level = Mathf.Min(tier, Security);
        if (actor) actor.Tell("Clearance L" + clearance.level + " " + Name(clearance.level) + " acquired");
        return true;
    }

    // For door readers: tells the player granted/denied and returns the result.
    public static bool Check(int required, PlayerInventory actor)
    {
        int held = CurrentLevel;
        bool ok = held >= required;
        if (actor) actor.Tell(ok ? "Access granted - L" + required + " " + Name(required)
                                 : "Access denied - needs L" + required + " " + Name(required) + " (held L" + held + ")");
        return ok;
    }

    // No scene scans while the persistent rig exists; the fallback search runs once per bare-scene session.
    static GameObject Holder(PlayerInventory actor)
    {
        if (ColonyTravel.Player) return ColonyTravel.Player.gameObject;
        if (actor) return actor.transform.root.gameObject;
        if (!fallback) fallback = FindAnyObjectByType<PlayerInventory>();
        return fallback ? fallback.transform.root.gameObject : null;
    }

    // SubsystemRegistration also runs with domain reload disabled; -= keeps a single subscription.
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void Hook()
    {
        fallback = null;
        GuardLoadout.AnySpawned -= WearBadge;
        GuardLoadout.AnySpawned += WearBadge;
        GuardLoadout.AnyTakenDown -= DropCard;
        GuardLoadout.AnyTakenDown += DropCard;
    }

    // Visible before the player takes the risk: badge clipped on the chest, facing forward.
    static void WearBadge(GuardLoadout guard)
    {
        int tier = GuardTier(guard.gameObject.scene.name);
        if (tier <= None || !Application.isPlaying) return;
        var animator = guard.GetComponentInChildren<Animator>();
        var chest = animator && animator.isHuman ? animator.GetBoneTransform(HumanBodyBones.UpperChest) ?? animator.GetBoneTransform(HumanBodyBones.Chest) : null;
        var badge = ColonyKeycard.Badge(chest ? chest : guard.transform, tier);
        badge.name = Worn;
        // shortcut: fixed chest offset; replace with an authored socket if the badge clips the uniform.
        badge.position = chest ? chest.position + guard.transform.forward * .13f : guard.transform.TransformPoint(0f, 1.32f, .2f);
        badge.rotation = guard.transform.rotation * Quaternion.Euler(90f, 0f, 0f);
        badge.localScale *= 1.4f;
    }

    static void DropCard(GuardLoadout guard)
    {
        int tier = GuardTier(guard.gameObject.scene.name);
        if (tier <= None) return;
        foreach (var t in guard.GetComponentsInChildren<Transform>(true))
            if (t.name == Worn) { Destroy(t.gameObject); break; }
        ColonyKeycard.Drop(tier, guard.transform);
    }

    // Measure the longest held-tier label so the badge stays the same width between pickups.
    void OnGUI()
    {
        if (level <= None || Event.current.type != EventType.Repaint || (ColonyTravel.Player && ColonyTravel.Player.Loading)) return;
        style ??= new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleLeft, fontStyle = FontStyle.Bold, wordWrap = false, clipping = TextClipping.Clip };
        style.fontSize = Mathf.Clamp(Screen.height / 46, 13, 24);
        float longest = 0f;
        for (int tier = Service; tier <= Security; tier++)
            longest = Mathf.Max(longest, style.CalcSize(new GUIContent("CLEARANCE L" + tier + "  " + Names[tier])).x);
        float h = style.fontSize * 1.9f, x = 18f, y = Screen.height - h - 18f;
        float w = Mathf.Min(14f + longest + 12f, Screen.width - 2f * x);
        Color old = GUI.color;
        GUI.color = new Color(0f, 0f, 0f, .55f);
        GUI.DrawTexture(new Rect(x, y, w, h), Texture2D.whiteTexture);
        GUI.color = Tint(level);
        GUI.DrawTexture(new Rect(x, y, 6f, h), Texture2D.whiteTexture);
        GUI.Label(new Rect(x + 14f, y, w - 14f, h), "CLEARANCE L" + level + "  " + Name(level), style);
        GUI.color = old;
    }
}
