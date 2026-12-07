using System;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

// Closes the sky gap between the C02-F tunnel arch and the factory's rectangular inner doorway
// (EndWall at -halfLength: opening 2*halfDoor wide, lintel high). One low-tri slab in the wall plane,
// wall thickness deep, same concrete as the door head on both faces. Its lower edge follows the bore's
// inner arch exactly (ColonyShell profile), so bore floor and player clearance are untouched.
// Owner: projects-cf (Temp patch). Idempotent: one "F_TunnelHeadwall" under F_FactoryHall.
public static class ColonyFactoryHeadwall
{
    public const string Name = "F_TunnelHeadwall";
    const int ArchPanels = 8; // = ColonyShell.ArchPanels (private there)
    const string MeshPath = "/F_TunnelHeadwall.asset";

    // Called from ColonyBuilder after ColonyFactory.Build, and by the menu on the saved FactoryExterior.
    public static string Ensure(Transform hall, ColonyLink link)
    {
        if (!hall || link == null) throw new ArgumentException("Missing F_FactoryHall or C02-F link");
        // Inner doorway = the "Door head" on the approach end (negative local z).
        var head = hall.Cast<Transform>().Where(t => t.name == "Door head").OrderBy(t => t.localPosition.z).FirstOrDefault();
        if (!head || head.localPosition.z >= 0) throw new InvalidOperationException("Approach Door head not found under " + hall.name);
        float halfDoor = head.localScale.x * .5f, lintel = head.localPosition.y - head.localScale.y * .5f;
        float z = head.localPosition.z, depth = head.localScale.z;

        // Bore end at the factory, in hall space.
        var end = link.b == "F" ? link.points[link.points.Length - 1] : link.points[0];
        var local = hall.InverseTransformPoint(end);
        float cx = local.x, floor = local.y, half = link.half;
        if (Mathf.Abs(cx) + half > halfDoor + .02f) throw new InvalidOperationException("Bore wider than the doorway: centre " + cx.ToString("F3") + " half " + half);
        if (ColonyShell.ArchCrown(half) >= lintel - floor) return "no gap (crown above lintel)";

        var mesh = Build(halfDoor, lintel, z, depth, cx, floor, half);
        mesh = Save(mesh);
        var old = hall.Cast<Transform>().Where(t => t.name == Name).ToList();
        foreach (var extra in old.Skip(1)) UnityEngine.Object.DestroyImmediate(extra.gameObject);
        var go = old.Count > 0 ? old[0].gameObject : new GameObject(Name);
        go.transform.SetParent(hall, false);
        go.transform.localPosition = Vector3.zero; go.transform.localRotation = Quaternion.identity; go.transform.localScale = Vector3.one;
        var filter = go.GetComponent<MeshFilter>();
        if (!filter) filter = go.AddComponent<MeshFilter>();
        filter.sharedMesh = mesh;
        var renderer = go.GetComponent<MeshRenderer>();
        if (!renderer) renderer = go.AddComponent<MeshRenderer>();
        renderer.sharedMaterial = head.GetComponent<MeshRenderer>().sharedMaterial; // same concrete as the door head
        go.layer = head.gameObject.layer;
        GameObjectUtility.SetStaticEditorFlags(go, GameObjectUtility.GetStaticEditorFlags(head.gameObject));
        return "headwall " + mesh.triangles.Length / 3 + " tris, doorway " + (2 * halfDoor).ToString("F2") + " x " + lintel.ToString("F2")
            + ", bore half " + half.ToString("F2") + " centre x " + cx.ToString("F3") + " floor " + floor.ToString("F3")
            + ", crown " + (floor + ColonyShell.ArchCrown(half)).ToString("F2");
    }

    static float U(int j) => j == 0 ? -1f : j == ArchPanels ? 1f : -Mathf.Cos(j * Mathf.PI / ArchPanels);
    static float Y(int j, float half) => ColonyShell.ArchSpring(half) + ColonyShell.ArchRise(half) * (j == 0 || j == ArchPanels ? 0f : Mathf.Sin(j * Mathf.PI / ArchPanels));

    // Columns: left side strip, 8 arch columns, right side strip. Each column = front + back quad;
    // arch columns also get the underside quad that faces into the bore. Flat-shaded, planar UVs (m).
    static Mesh Build(float halfDoor, float lintel, float z, float depth, float cx, float floor, float half)
    {
        var v = new System.Collections.Generic.List<Vector3>(); var t = new System.Collections.Generic.List<int>();
        float zf = z - depth * .5f, zb = z + depth * .5f; // front faces the hall interior? sign handled by both faces
        void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d) { int i = v.Count; v.Add(a); v.Add(b); v.Add(c); v.Add(d); t.AddRange(new[] { i, i + 1, i + 2, i, i + 2, i + 3 }); }
        void Column(float x0, float y0, float x1, float y1, bool underside)
        {
            Quad(new Vector3(x0, y0, zf), new Vector3(x0, lintel, zf), new Vector3(x1, lintel, zf), new Vector3(x1, y1, zf)); // faces -z
            Quad(new Vector3(x1, y1, zb), new Vector3(x1, lintel, zb), new Vector3(x0, lintel, zb), new Vector3(x0, y0, zb)); // faces +z
            if (underside) Quad(new Vector3(x0, y0, zb), new Vector3(x0, y0, zf), new Vector3(x1, y1, zf), new Vector3(x1, y1, zb)); // faces down/inward
        }
        float left = cx - half, right = cx + half;
        if (left > -halfDoor + .001f) Column(-halfDoor, floor, left, floor, false);
        for (int j = 0; j < ArchPanels; j++)
            Column(cx + half * U(j), floor + Y(j, half), cx + half * U(j + 1), floor + Y(j + 1, half), true);
        if (right < halfDoor - .001f) Column(right, floor, halfDoor, floor, false);
        // Bore jamb faces under the springing are the tunnel's own walls; nothing is added below the arch.
        var mesh = new Mesh { name = "F_TunnelHeadwall" };
        mesh.SetVertices(v); mesh.SetTriangles(t, 0);
        mesh.SetUVs(0, v.Select(p => new Vector2(p.x + p.z, p.y)).ToList());
        mesh.RecalculateNormals(); mesh.RecalculateTangents(); mesh.RecalculateBounds();
        return mesh;
    }

    static Mesh Save(Mesh mesh)
    {
        string path = ColonyShell.MeshDir + MeshPath;
        var old = AssetDatabase.LoadAssetAtPath<Mesh>(path);
        if (old) { EditorUtility.CopySerialized(mesh, old); UnityEngine.Object.DestroyImmediate(mesh); EditorUtility.SetDirty(old); return old; }
        AssetDatabase.CreateAsset(mesh, path);
        return mesh;
    }

    [MenuItem("Tools/After Seconds/Factory/Fit tunnel headwall (saved F level)")]
    static void FitSaved()
    {
        var scene = SceneManager.GetActiveScene();
        if (Application.isPlaying || scene.name != "FactoryExterior") { Debug.LogError("Open FactoryExterior in edit mode first."); return; }
        var hall = scene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<Transform>(true)).FirstOrDefault(x => x.name == "F_FactoryHall");
        var link = ColonyBuilder.ReadPlan().links.Single(l => (l.a == "C02" && l.b == "F") || (l.a == "F" && l.b == "C02"));
        if (!hall) { Debug.LogError("F_FactoryHall not found."); return; }
        Undo.RegisterFullObjectHierarchyUndo(hall.gameObject, "Fit tunnel headwall");
        Debug.Log(Ensure(hall, link) + ". Save FactoryExterior to keep it.");
        AssetDatabase.SaveAssets();
        EditorSceneManager.MarkSceneDirty(scene);
    }
}
