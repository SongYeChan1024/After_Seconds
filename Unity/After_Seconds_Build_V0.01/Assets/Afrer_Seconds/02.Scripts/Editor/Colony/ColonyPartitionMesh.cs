using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

public static class ColonyPartitionMesh
{
    // All faces remain closed, including thin glazing, slats, lens faces and the return wall.
    public static void Combine(Transform wall, string roomId, int index)
    {
        var filters = wall.GetComponentsInChildren<MeshFilter>(true);
        if (filters.Length == 1 && filters[0].transform == wall) return;
        var pos = new List<Vector3>();
        var normals = new List<Vector3>();
        var uv = new List<Vector2>();
        var materials = new List<Material>();
        var triangles = new List<List<int>>();
        var consumed = new List<MeshFilter>();
        foreach (var filter in filters)
        {
            if (!filter.TryGetComponent<MeshRenderer>(out var renderer) || !renderer.enabled ||
                !filter.gameObject.activeInHierarchy || !filter.sharedMesh) continue;
            var source = filter.sharedMesh;
            var slots = renderer.sharedMaterials;
            if (slots.Length != source.subMeshCount)
                throw new InvalidOperationException("Unexpected material count on partition part " + filter.name);
            var matrix = wall.worldToLocalMatrix * filter.transform.localToWorldMatrix;
            var normalMatrix = matrix.inverse.transpose;
            var vertices = source.vertices;
            var faceNormals = source.normals;
            var originalUV = source.uv;
            bool cube = source.name == "Cube" && source.subMeshCount == 1;
            if (faceNormals.Length != vertices.Length)
                throw new InvalidOperationException("Missing normals on partition part " + filter.name);
            float uvScale = cube && slots[0] && slots[0].name.StartsWith("Formwork", StringComparison.Ordinal) ? .45f : 1f;
            int start = pos.Count;
            for (int i = 0; i < vertices.Length; i++)
            {
                Vector3 point = matrix.MultiplyPoint3x4(vertices[i]);
                Vector3 normal = normalMatrix.MultiplyVector(faceNormals[i]).normalized;
                pos.Add(point);
                normals.Add(normal);
                if (cube)
                {
                    // Pick the horizontal axis in the original cube face. Project the baked
                    // point onto unit axes in wall space, so a metre has the same UV span
                    // on a long back panel, narrow upright, glazing bead or side return.
                    var face = faceNormals[i];
                    Vector3 axis = Mathf.Abs(face.y) > .5f ? Vector3.right :
                        Mathf.Abs(face.x) > .5f ? Vector3.back * Mathf.Sign(face.x) :
                        Vector3.right * Mathf.Sign(face.z);
                    var u = matrix.MultiplyVector(axis).normalized;
                    var v = Vector3.Cross(normal, u).normalized;
                    uv.Add(new Vector2(Vector3.Dot(point, u), Vector3.Dot(point, v)) * uvScale);
                }
                else uv.Add(originalUV.Length == vertices.Length ? originalUV[i] : Vector2.zero);
            }
            for (int s = 0; s < slots.Length; s++)
            {
                if (!slots[s] || source.GetTopology(s) != MeshTopology.Triangles)
                    throw new InvalidOperationException("Invalid material or topology on partition part " + filter.name);
                int slot = materials.IndexOf(slots[s]);
                if (slot < 0) { slot = materials.Count; materials.Add(slots[s]); triangles.Add(new List<int>()); }
                var destination = triangles[slot];
                var indices = source.GetTriangles(s);
                bool flipped = matrix.determinant < 0f;
                for (int i = 0; i < indices.Length; i += 3)
                {
                    destination.Add(start + indices[i]);
                    destination.Add(start + indices[i + (flipped ? 2 : 1)]);
                    destination.Add(start + indices[i + (flipped ? 1 : 2)]);
                }
            }
            if (filter.transform != wall) consumed.Add(filter);
        }
        if (consumed.Count == 0) throw new InvalidOperationException("Empty partition in " + roomId);
        string id = $"Partition_{roomId}_{index + 1:00}";
        var mesh = new Mesh { name = id, indexFormat = pos.Count > ushort.MaxValue ? IndexFormat.UInt32 : IndexFormat.UInt16 };
        mesh.SetVertices(pos);
        mesh.SetNormals(normals);
        mesh.SetUVs(0, uv);
        mesh.subMeshCount = triangles.Count;
        for (int s = 0; s < triangles.Count; s++) mesh.SetTriangles(triangles[s], s);
        mesh.RecalculateTangents();
        mesh.RecalculateBounds();
        string path = ColonyShell.MeshDir + "/" + id + ".asset";
        var existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
        if (existing)
        {
            EditorUtility.CopySerialized(mesh, existing);
            Object.DestroyImmediate(mesh);
            mesh = existing;
            EditorUtility.SetDirty(mesh);
        }
        else AssetDatabase.CreateAsset(mesh, path);
        if (!wall.TryGetComponent<MeshFilter>(out var target))
            target = wall.gameObject.AddComponent<MeshFilter>();
        if (!wall.TryGetComponent<MeshRenderer>(out var combined))
            combined = wall.gameObject.AddComponent<MeshRenderer>();
        target.sharedMesh = mesh;
        combined.sharedMaterials = materials.ToArray();
        foreach (var part in consumed)
        {
            var obj = part.gameObject;
            Object.DestroyImmediate(part.GetComponent<MeshRenderer>());
            Object.DestroyImmediate(part);
            var node = obj.transform;
            while (node != wall && node.childCount == 0 && node.GetComponents<Component>().Length == 1)
            {
                var parent = node.parent;
                Object.DestroyImmediate(node.gameObject);
                node = parent;
            }
        }
    }
}
