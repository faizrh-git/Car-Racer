using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Editor tool: splits ONE mesh that holds all four wheels into four separate
/// wheel objects, each with its pivot in the middle of the wheel, so they can spin.
///
/// How to use: select the object that has all the wheels (e.g. Object_2), then
/// Tools > Car Racer > Split Wheels Into Four.
///
/// It sorts every triangle into front-left / front-right / back-left / back-right
/// by where it is in the world, so the car should be facing along the blue Z axis
/// (the way it drives). The original object is hidden, not deleted (Ctrl+Z undoes).
/// </summary>
public static class WheelSplitter
{
    private const string MeshFolder = "Assets/Meshes/SplitWheels";

    private static readonly string[] Names = { "Wheel_FrontLeft", "Wheel_FrontRight", "Wheel_BackLeft", "Wheel_BackRight" };

    [MenuItem("Tools/Car Racer/Split Wheels Into Four")]
    private static void Split()
    {
        GameObject source = Selection.activeGameObject;
        MeshFilter filter = source != null ? source.GetComponent<MeshFilter>() : null;
        MeshRenderer renderer = source != null ? source.GetComponent<MeshRenderer>() : null;
        if (filter == null || filter.sharedMesh == null || renderer == null)
        {
            EditorUtility.DisplayDialog("Split Wheels", "Select the object that holds all the wheels (it needs a Mesh Filter and Mesh Renderer).", "OK");
            return;
        }

        Mesh mesh = filter.sharedMesh;
        Transform t = source.transform;
        Vector3[] verts = mesh.vertices;

        // Middle of all the wheels, in world space.
        Bounds worldBounds = renderer.bounds;
        Vector3 middle = worldBounds.center;

        // Sort triangles of every submesh into the 4 corners.
        int subCount = mesh.subMeshCount;
        var quadTris = new List<int>[4, subCount];
        for (int q = 0; q < 4; q++)
            for (int s = 0; s < subCount; s++)
                quadTris[q, s] = new List<int>();

        for (int s = 0; s < subCount; s++)
        {
            int[] tris = mesh.GetTriangles(s);
            for (int i = 0; i < tris.Length; i += 3)
            {
                Vector3 c = (verts[tris[i]] + verts[tris[i + 1]] + verts[tris[i + 2]]) / 3f;
                Vector3 w = t.TransformPoint(c);
                bool front = w.z >= middle.z;
                bool left = w.x < middle.x;
                int q = (front ? 0 : 2) + (left ? 0 : 1);
                quadTris[q, s].Add(tris[i]);
                quadTris[q, s].Add(tris[i + 1]);
                quadTris[q, s].Add(tris[i + 2]);
            }
        }

        if (!AssetDatabase.IsValidFolder("Assets/Meshes")) AssetDatabase.CreateFolder("Assets", "Meshes");
        if (!AssetDatabase.IsValidFolder(MeshFolder)) AssetDatabase.CreateFolder("Assets/Meshes", "SplitWheels");

        Undo.SetCurrentGroupName("Split Wheels");
        int group = Undo.GetCurrentGroup();

        var created = new Transform[4];
        for (int q = 0; q < 4; q++)
        {
            Mesh part = BuildPart(mesh, quadTris, q, subCount, out Vector3 localCenter);
            if (part == null) continue;

            part.name = $"{source.name}_{Names[q]}";
            string path = AssetDatabase.GenerateUniqueAssetPath($"{MeshFolder}/{part.name}.asset");
            AssetDatabase.CreateAsset(part, path);

            var go = new GameObject(Names[q]);
            Undo.RegisterCreatedObjectUndo(go, "Split Wheels");
            go.transform.SetParent(t.parent, false);
            go.transform.localRotation = t.localRotation;
            go.transform.localScale = t.localScale;
            go.transform.localPosition = t.localPosition + t.localRotation * Vector3.Scale(t.localScale, localCenter);
            go.AddComponent<MeshFilter>().sharedMesh = part;
            go.AddComponent<MeshRenderer>().sharedMaterials = renderer.sharedMaterials;
            created[q] = go.transform;
        }

        Undo.RecordObject(source, "Split Wheels");
        source.SetActive(false);

        AutoAssign(t, created);

        Undo.CollapseUndoOperations(group);
        AssetDatabase.SaveAssets();
        var selected = new List<Object>();
        foreach (Transform c in created) if (c != null) selected.Add(c.gameObject);
        Selection.objects = selected.ToArray();
        Debug.Log("Split Wheels: done. Made 4 wheel objects and hid the original. Check CarWheels on your car.");
    }

    private static Mesh BuildPart(Mesh mesh, List<int>[,] quadTris, int q, int subCount, out Vector3 localCenter)
    {
        localCenter = Vector3.zero;
        var remap = new Dictionary<int, int>();
        var order = new List<int>();
        for (int s = 0; s < subCount; s++)
            foreach (int v in quadTris[q, s])
                if (!remap.ContainsKey(v)) { remap[v] = order.Count; order.Add(v); }
        if (order.Count == 0) return null;

        Vector3[] srcVerts = mesh.vertices;
        Vector3[] srcNormals = mesh.normals;
        Vector4[] srcTangents = mesh.tangents;
        Color[] srcColors = mesh.colors;

        // Centre of this wheel in mesh space = new pivot.
        Bounds b = new Bounds(srcVerts[order[0]], Vector3.zero);
        foreach (int v in order) b.Encapsulate(srcVerts[v]);
        localCenter = b.center;

        var part = new Mesh();
        if (order.Count > 65000) part.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;

        var verts = new Vector3[order.Count];
        for (int i = 0; i < order.Count; i++) verts[i] = srcVerts[order[i]] - localCenter;
        part.vertices = verts;

        if (srcNormals.Length > 0) part.normals = Pick(srcNormals, order);
        if (srcTangents.Length > 0) part.tangents = Pick(srcTangents, order);
        if (srcColors.Length > 0) part.colors = Pick(srcColors, order);
        for (int ch = 0; ch < 8; ch++)
        {
            var uvs = new List<Vector4>();
            mesh.GetUVs(ch, uvs);
            if (uvs.Count == 0) continue;
            var picked = new List<Vector4>(order.Count);
            foreach (int v in order) picked.Add(uvs[v]);
            part.SetUVs(ch, picked);
        }

        part.subMeshCount = subCount;
        for (int s = 0; s < subCount; s++)
        {
            var tris = new int[quadTris[q, s].Count];
            for (int i = 0; i < tris.Length; i++) tris[i] = remap[quadTris[q, s][i]];
            part.SetTriangles(tris, s);
        }
        part.RecalculateBounds();
        return part;
    }

    private static T[] Pick<T>(T[] src, List<int> order)
    {
        var result = new T[order.Count];
        for (int i = 0; i < order.Count; i++) result[i] = src[order[i]];
        return result;
    }

    /// <summary>If a CarWheels script is on the car, fill in the new wheels for you.</summary>
    private static void AutoAssign(Transform source, Transform[] created)
    {
        CarWheels wheels = source.GetComponentInParent<CarWheels>(true);
        if (wheels == null) return;

        var so = new SerializedObject(wheels);
        SetArray(so.FindProperty("frontWheels"), created[0], created[1]);
        SetArray(so.FindProperty("rearWheels"), created[2], created[3]);
        so.ApplyModifiedProperties();
    }

    private static void SetArray(SerializedProperty prop, params Transform[] items)
    {
        var list = new List<Transform>();
        foreach (Transform i in items) if (i != null) list.Add(i);
        prop.arraySize = list.Count;
        for (int i = 0; i < list.Count; i++) prop.GetArrayElementAtIndex(i).objectReferenceValue = list[i];
    }
}
