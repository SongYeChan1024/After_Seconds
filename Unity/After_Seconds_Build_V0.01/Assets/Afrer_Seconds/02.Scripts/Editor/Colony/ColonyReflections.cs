using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

public static class ColonyReflections
{
    const string Environment = "Assets/Afrer_Seconds/05.Model/Environment/Colony";
    const string Folder = Environment + "/Reflections";
    const string ProbeName = "Local room reflection";
    const int Resolution = 128;
    static readonly string[] Rooms = { "H06", "X01", "R07", "W01", "C01", "P05", "F" };

    // Call with the finished sector loaded in the editor, after lights, furnishings and sky are set.
    // The caller owns scene saving. Runtime uses only the imported, prefiltered HDR cubemap.
    public static int Apply(Scene scene)
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode || !scene.IsValid() || !scene.isLoaded)
            throw new InvalidOperationException("A loaded colony scene in edit mode is required.");
        var entry = scene.GetRootGameObjects().SingleOrDefault(g => g.GetComponent<ColonyLevelEntry>());
        if (!entry) return 0;
        var rooms = entry.transform.Find("Rooms");
        if (!rooms) throw new InvalidDataException("Missing colony room hierarchy in " + scene.name);
        if (!AssetDatabase.IsValidFolder(Folder)) AssetDatabase.CreateFolder(Environment, "Reflections");
        var original = SceneManager.GetActiveScene();
        int count = 0;
        try
        {
            if (original != scene) SceneManager.SetActiveScene(scene);
            Physics.SyncTransforms();
            foreach (Transform room in rooms)
            {
                string id = room.name.Split(' ')[0];
                if (Array.IndexOf(Rooms, id) < 0) continue;
                BakeRoom(room, id);
                count++;
            }
            if (count > 0) EditorSceneManager.MarkSceneDirty(scene);
            return count;
        }
        finally
        {
            if (original != scene && original.IsValid() && original.isLoaded) SceneManager.SetActiveScene(original);
        }
    }

    static Bounds RoomBounds(Transform room, bool factory)
    {
        if (!factory) return room.Find("Vault and slab").GetComponent<MeshRenderer>().bounds;
        // Keep the exterior yard and its terrain outside the scope of the hall probe.
        var hall = room.Find("F_FactoryHall");
        var bounds = hall.Find("Worn floor").GetComponent<MeshRenderer>().bounds;
        foreach (var r in hall.Find("F_TornCorrugatedRoof").GetComponentsInChildren<MeshRenderer>())
            bounds.Encapsulate(r.bounds);
        return bounds;
    }

    static Vector3 Lens(Transform room, Bounds bounds)
    {
        var center = bounds.center;
        center.y = room.position.y + 1.70f;
        foreach (var offset in new[] { Vector3.zero, Vector3.forward, Vector3.right,
                     Vector3.back, Vector3.left, Vector3.forward + Vector3.right, Vector3.back + Vector3.left })
        {
            var point = center + offset * 1.5f;
            if (!Physics.OverlapSphere(point, .40f, ~0, QueryTriggerInteraction.Ignore)
                    .Any(c => c.gameObject.scene == room.gameObject.scene))
                return point;
        }
        throw new InvalidDataException("No unobstructed reflection capture position in " + room.name);
    }

    static void BakeRoom(Transform room, string id)
    {
        bool factory = id == "F";
        var bounds = RoomBounds(room, factory);
        var position = Lens(room, bounds);
        var node = room.Find(ProbeName);
        if (!node) node = ColonyArt.Group(room, ProbeName);
        var probe = node.GetComponent<ReflectionProbe>();
        if (!probe) probe = node.gameObject.AddComponent<ReflectionProbe>();
        node.SetPositionAndRotation(position, Quaternion.identity);
        probe.mode = ReflectionProbeMode.Custom;
        // The procedural rooms are not flagged ReflectionProbeStatic.
        probe.renderDynamicObjects = true;
        probe.boxProjection = true;
        probe.center = node.InverseTransformPoint(bounds.center);
        probe.size = bounds.size + new Vector3(.4f, .30f, .4f);
        probe.blendDistance = Mathf.Clamp(Mathf.Min(bounds.extents.x, bounds.extents.z) * .12f, .60f, 2f);
        probe.intensity = 1f;
        probe.importance = 1;
        probe.resolution = Resolution;
        probe.hdr = true;
        probe.cullingMask = ~0;
        probe.nearClipPlane = .12f;
        probe.farClipPlane = Mathf.Clamp(bounds.size.magnitude * 1.45f, 40f, 220f);
        probe.clearFlags = factory ? ReflectionProbeClearFlags.Skybox : ReflectionProbeClearFlags.SolidColor;
        probe.backgroundColor = new Color(.022f, .029f, .035f);

        string path = Folder + "/" + id + "-reflection.exr";
        var previous = probe.customBakedTexture;
        probe.customBakedTexture = null;
        try
        {
            if (!Lightmapping.BakeReflectionProbe(probe, path))
                throw new IOException("Reflection capture failed for " + id + " at " + path);
            probe.customBakedTexture = ImportCube(path);
        }
        catch
        {
            probe.customBakedTexture = previous;
            throw;
        }
        EditorUtility.SetDirty(probe);
    }

    static Cubemap ImportCube(string path)
    {
        AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport | ImportAssetOptions.ForceUpdate);
        var importer = AssetImporter.GetAtPath(path) as TextureImporter;
        if (!importer) throw new InvalidDataException("Missing reflection texture importer: " + path);
        var settings = new TextureImporterSettings();
        importer.ReadTextureSettings(settings);
        if (settings.textureShape != TextureImporterShape.TextureCube || !settings.mipmapEnabled ||
            settings.cubemapConvolution != TextureImporterCubemapConvolution.Specular || settings.sRGBTexture)
        {
            settings.textureShape = TextureImporterShape.TextureCube;
            settings.generateCubemap = TextureImporterGenerateCubemap.AutoCubemap;
            settings.mipmapEnabled = true;
            settings.sRGBTexture = false;
            settings.cubemapConvolution = TextureImporterCubemapConvolution.Specular;
            importer.SetTextureSettings(settings);
            importer.SaveAndReimport();
        }
        var cube = AssetDatabase.LoadAssetAtPath<Cubemap>(path);
        if (!cube || cube.width != Resolution || cube.mipmapCount < 2)
            throw new InvalidDataException("Expected a 128px cubemap with roughness mips: " + path);
        return cube;
    }
}
