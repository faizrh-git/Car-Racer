using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Builds simple flat-shaded "low poly" meshes in code (cones, cylinders,
/// lumpy blobs). Each shape can go into its own sub-mesh so it gets its own
/// colour (e.g. brown trunk + green leaves) while staying ONE object, which
/// keeps things fast on phones.
/// </summary>
public class LowPolyMeshBuilder
{
    private readonly List<Vector3> vertices = new List<Vector3>();
    private readonly List<Vector3> normals = new List<Vector3>();
    private readonly List<List<int>> subMeshes = new List<List<int>>();

    public LowPolyMeshBuilder(int subMeshCount)
    {
        for (int i = 0; i < subMeshCount; i++) subMeshes.Add(new List<int>());
    }

    /// <summary>
    /// One flat-shaded triangle (each triangle gets its own vertices = hard low-poly edges).
    /// "inside" is any point inside the shape, used to make the triangle face outwards.
    /// </summary>
    public void Triangle(int sub, Vector3 a, Vector3 b, Vector3 c, Vector3 inside)
    {
        Vector3 n = Vector3.Cross(b - a, c - a).normalized;
        if (Vector3.Dot(n, (a + b + c) / 3f - inside) < 0f)
        {
            (b, c) = (c, b);
            n = -n;
        }
        int i = vertices.Count;
        vertices.Add(a); vertices.Add(b); vertices.Add(c);
        normals.Add(n); normals.Add(n); normals.Add(n);
        subMeshes[sub].Add(i); subMeshes[sub].Add(i + 1); subMeshes[sub].Add(i + 2);
    }

    public void Cone(int sub, Vector3 baseCenter, float radius, float height, int sides)
    {
        Vector3 tip = baseCenter + Vector3.up * height;
        Vector3 inside = baseCenter + Vector3.up * (height * 0.25f);
        for (int i = 0; i < sides; i++)
        {
            Vector3 p0 = baseCenter + Ring(i, sides, radius);
            Vector3 p1 = baseCenter + Ring(i + 1, sides, radius);
            Triangle(sub, p0, tip, p1, inside);
            Triangle(sub, p1, baseCenter, p0, inside);
        }
    }

    public void Cylinder(int sub, Vector3 baseCenter, float radius, float height, int sides)
    {
        Vector3 top = baseCenter + Vector3.up * height;
        Vector3 inside = baseCenter + Vector3.up * (height * 0.5f);
        for (int i = 0; i < sides; i++)
        {
            Vector3 r0 = Ring(i, sides, radius), r1 = Ring(i + 1, sides, radius);
            Vector3 b0 = baseCenter + r0, b1 = baseCenter + r1, t0 = top + r0, t1 = top + r1;
            Triangle(sub, b0, t0, t1, inside);
            Triangle(sub, b0, t1, b1, inside);
            Triangle(sub, t0, top, t1, inside);
        }
    }

    /// <summary>A box (walls, roofs, signs, boards...).</summary>
    public void Box(int sub, Vector3 center, Vector3 size)
    {
        Vector3 h = size * 0.5f;
        Vector3 P(float x, float y, float z) => center + new Vector3(x * h.x, y * h.y, z * h.z);
        Vector3 c000 = P(-1, -1, -1), c100 = P(1, -1, -1), c010 = P(-1, 1, -1), c110 = P(1, 1, -1);
        Vector3 c001 = P(-1, -1, 1), c101 = P(1, -1, 1), c011 = P(-1, 1, 1), c111 = P(1, 1, 1);
        void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d) { Triangle(sub, a, b, c, center); Triangle(sub, a, c, d, center); }
        Quad(c000, c010, c110, c100); // back
        Quad(c001, c101, c111, c011); // front
        Quad(c000, c001, c011, c010); // left
        Quad(c100, c110, c111, c101); // right
        Quad(c010, c011, c111, c110); // top
        Quad(c000, c100, c101, c001); // bottom
    }

    /// <summary>A lumpy rounded shape (icosahedron with random dents). Great for bushes, tree tops, rocks, hills, clouds.</summary>
    public void Blob(int sub, Vector3 center, Vector3 size, float lumpiness, System.Random rng)
    {
        float t = (1f + Mathf.Sqrt(5f)) / 2f;
        Vector3[] v =
        {
            new Vector3(-1, t, 0), new Vector3(1, t, 0), new Vector3(-1, -t, 0), new Vector3(1, -t, 0),
            new Vector3(0, -1, t), new Vector3(0, 1, t), new Vector3(0, -1, -t), new Vector3(0, 1, -t),
            new Vector3(t, 0, -1), new Vector3(t, 0, 1), new Vector3(-t, 0, -1), new Vector3(-t, 0, 1),
        };
        for (int i = 0; i < v.Length; i++)
        {
            float dent = 1f + ((float)rng.NextDouble() * 2f - 1f) * lumpiness;
            Vector3 p = v[i].normalized * dent;
            v[i] = center + Vector3.Scale(p, size);
        }

        int[] f =
        {
            0,11,5, 0,5,1, 0,1,7, 0,7,10, 0,10,11, 1,5,9, 5,11,4, 11,10,2, 10,7,6, 7,1,8,
            3,9,4, 3,4,2, 3,2,6, 3,6,8, 3,8,9, 4,9,5, 2,4,11, 6,2,10, 8,6,7, 9,8,1,
        };
        for (int i = 0; i < f.Length; i += 3) Triangle(sub, v[f[i]], v[f[i + 1]], v[f[i + 2]], center);
    }

    public Mesh Build(string name)
    {
        var mesh = new Mesh { name = name };
        mesh.SetVertices(vertices);
        mesh.SetNormals(normals);
        mesh.subMeshCount = subMeshes.Count;
        for (int i = 0; i < subMeshes.Count; i++) mesh.SetTriangles(subMeshes[i], i);
        mesh.RecalculateBounds();
        return mesh;
    }

    private static Vector3 Ring(int i, int sides, float radius)
    {
        float a = i * Mathf.PI * 2f / sides;
        return new Vector3(Mathf.Cos(a) * radius, 0f, Mathf.Sin(a) * radius);
    }
}
