using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

// Editor helper for the clearance cards (owner: projects-cf).
// Legacy shelf placement for a SubjectHabitat scene without its first-swap opening.
// Play-mode QA entries: report, check, fresh-run reset.
public static class ColonyClearanceSetup
{
    public const string StarterName = "Clearance starter card L1";

    // Exactly one starter card under the H06 shell after every call. Returns the support it lies on.
    public static string EnsureStarter(Transform h06Shell, ColonyRoom room)
    {
        int shelfIndex = System.Array.FindIndex(room.fixtures, f => f.kind == "shelf");
        if (shelfIndex < 0) throw new System.InvalidOperationException("H06 has no shelf fixture");
        var shelf = room.fixtures[shelfIndex];
        var copies = h06Shell.Cast<Transform>().Where(t => t.name == StarterName).ToList();
        foreach (var extra in copies.Skip(1)) Object.DestroyImmediate(extra.gameObject);
        var card = copies.Count > 0 ? copies[0] : new GameObject(StarterName).transform;
        card.SetParent(h06Shell, false);

        // Search from 1.35 m inside the shelf: the first board at or below chest height, else the floor.
        Physics.SyncTransforms();
        var from = h06Shell.TransformPoint(shelf.pos) + Vector3.up * 1.35f;
        bool hitSomething = Physics.Raycast(from, Vector3.down, out var hit, 1.6f, ~0, QueryTriggerInteraction.Ignore);
        var support = hitSomething ? hit.point : h06Shell.TransformPoint(shelf.pos);
        card.SetPositionAndRotation(support + Vector3.up * .004f, Quaternion.Euler(0f, shelf.yaw + 23f, 0f));

        if (!card.TryGetComponent(out ColonyKeycard keycard)) keycard = card.gameObject.AddComponent<ColonyKeycard>();
        var so = new SerializedObject(keycard);
        so.FindProperty("level").intValue = ColonyClearance.Service;
        so.FindProperty("starter").boolValue = true;
        so.ApplyModifiedPropertiesWithoutUndo();
        return (hitSomething ? hit.collider.name : "no collider (fixture origin)") + " at "
            + (support.y - h06Shell.position.y).ToString("F2") + " m above H06 origin, fixture '" + shelf.label + "' #" + (shelfIndex + 1);
    }

    [MenuItem("Tools/After Seconds/Clearance/Place H06 starter card")]
    static void PlaceStarter()
    {
        var scene = SceneManager.GetActiveScene();
        if (Application.isPlaying || scene.name != "SubjectHabitat") { Debug.LogError("Open SubjectHabitat in edit mode first."); return; }
        var shell = scene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<Transform>(true))
            .FirstOrDefault(t => t.parent && t.parent.name == "Rooms" && t.name.StartsWith("H06 "));
        if (shell && shell.GetComponentInChildren<H06OpeningDirector>(true))
        {
            Debug.Log("H06 uses the first guard's service card.");
            return;
        }
        var room = ColonyBuilder.ReadPlan().rooms.FirstOrDefault(r => r.id == "H06");
        if (!shell || room == null) { Debug.LogError("H06 shell or plan room not found."); return; }
        Undo.RegisterFullObjectHierarchyUndo(shell.gameObject, "Place starter card");
        Debug.Log("Starter card on " + EnsureStarter(shell, room) + ". Save SubjectHabitat to keep it.");
        EditorSceneManager.MarkSceneDirty(scene);
    }

    // ---- Play-mode QA entries (editor only; not a player path)
    [MenuItem("Tools/After Seconds/Clearance/QA - report held tier")]
    static void Report() => Debug.Log("Clearance L" + ColonyClearance.CurrentLevel + " " + ColonyClearance.Name(ColonyClearance.CurrentLevel)
        + " | guards here drop L" + ColonyClearance.GuardTier(SceneManager.GetActiveScene().name));

    [MenuItem("Tools/After Seconds/Clearance/QA - check L1")] static void C1() => Check(1);
    [MenuItem("Tools/After Seconds/Clearance/QA - check L2")] static void C2() => Check(2);
    [MenuItem("Tools/After Seconds/Clearance/QA - check L3")] static void C3() => Check(3);
    static void Check(int tier) => Debug.Log("Check L" + tier + ": " + (ColonyClearance.Check(tier, Object.FindAnyObjectByType<PlayerInventory>()) ? "GRANTED" : "DENIED"));

    [MenuItem("Tools/After Seconds/Clearance/QA - reset to L0 (fresh run)")]
    static void ResetTier()
    {
        var rig = ColonyTravel.Player ? ColonyTravel.Player.gameObject : null;
        if (rig && rig.TryGetComponent(out ColonyClearance c))
        {
            var so = new SerializedObject(c);
            so.FindProperty("level").intValue = 0;
            so.ApplyModifiedPropertiesWithoutUndo();
        }
        Report();
    }

    [MenuItem("Tools/After Seconds/Clearance/QA - report held tier", true)]
    [MenuItem("Tools/After Seconds/Clearance/QA - check L1", true)]
    [MenuItem("Tools/After Seconds/Clearance/QA - check L2", true)]
    [MenuItem("Tools/After Seconds/Clearance/QA - check L3", true)]
    [MenuItem("Tools/After Seconds/Clearance/QA - reset to L0 (fresh run)", true)]
    static bool Playing() => Application.isPlaying;
}
