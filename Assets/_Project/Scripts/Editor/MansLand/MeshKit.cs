using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

// Collects boxes / quads / triangles (grouped by material) and bakes them into ONE mesh
// with a sub-mesh per material. Used for procedural buildings, containers, walls and sandbags,
// so a whole house is a single draw-call group with a single MeshCollider.
// UVs are planar-projected in the kit's local space (metres / tile), so textures line up
// across neighbouring pieces and never stretch.
public class MeshKit
{
    class Part
    {
        public readonly List<Vector3> V = new List<Vector3>();
        public readonly List<Vector3> N = new List<Vector3>();
        public readonly List<Vector2> UV = new List<Vector2>();
        public readonly List<int> T = new List<int>();
    }

    readonly Dictionary<Material, Part> _parts = new Dictionary<Material, Part>();
    readonly List<Material> _order = new List<Material>();
    public static readonly Dictionary<Material, float> Tile = new Dictionary<Material, float>();

    public bool IsEmpty => _order.Count == 0;

    Part Get(Material m)
    {
        if (!_parts.TryGetValue(m, out var p))
        {
            p = new Part();
            _parts[m] = p;
            _order.Add(m);
        }
        return p;
    }

    static Vector2 Project(Vector3 p, Vector3 n, float tile)
    {
        float ax = Mathf.Abs(n.x), ay = Mathf.Abs(n.y), az = Mathf.Abs(n.z);
        Vector2 uv;
        if (ay >= ax && ay >= az) uv = new Vector2(p.x, p.z);
        else if (ax >= az) uv = new Vector2(p.z, p.y);
        else uv = new Vector2(p.x, p.y);
        return uv / tile;
    }

    // Front face is where a, b, c, d run clockwise (Unity convention).
    public void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Material m)
    {
        var p = Get(m);
        float tile = Tile.TryGetValue(m, out float t) ? t : 2.5f;
        Vector3 n = Vector3.Cross(b - a, c - a).normalized;
        int i = p.V.Count;
        foreach (var v in new[] { a, b, c, d })
        {
            p.V.Add(v); p.N.Add(n); p.UV.Add(Project(v, n, tile));
        }
        p.T.Add(i); p.T.Add(i + 1); p.T.Add(i + 2);
        p.T.Add(i); p.T.Add(i + 2); p.T.Add(i + 3);
    }

    public void Tri(Vector3 a, Vector3 b, Vector3 c, Material m)
    {
        var p = Get(m);
        float tile = Tile.TryGetValue(m, out float t) ? t : 2.5f;
        Vector3 n = Vector3.Cross(b - a, c - a).normalized;
        int i = p.V.Count;
        foreach (var v in new[] { a, b, c })
        {
            p.V.Add(v); p.N.Add(n); p.UV.Add(Project(v, n, tile));
        }
        p.T.Add(i); p.T.Add(i + 1); p.T.Add(i + 2);
    }

    // Double-sided triangle (gable ends etc.)
    public void Tri2(Vector3 a, Vector3 b, Vector3 c, Material m) { Tri(a, b, c, m); Tri(a, c, b, m); }

    static readonly int[][] Faces =
    {
        new[] { 0, 1, 3, 2 }, new[] { 4, 6, 7, 5 }, // -x, +x
        new[] { 0, 4, 5, 1 }, new[] { 2, 3, 7, 6 }, // -y, +y
        new[] { 0, 2, 6, 4 }, new[] { 1, 5, 7, 3 }, // -z, +z
    };

    public void Box(Vector3 center, Vector3 size, Material m) => Box(center, size, Quaternion.identity, m);

    public void Box(Vector3 center, Vector3 size, Quaternion rot, Material m, bool skipBottom = false)
    {
        if (size.x <= 0.001f || size.y <= 0.001f || size.z <= 0.001f) return;
        Vector3 h = size * 0.5f;
        var c = new Vector3[8];
        for (int i = 0; i < 8; i++)
        {
            var l = new Vector3((i & 4) != 0 ? h.x : -h.x, (i & 2) != 0 ? h.y : -h.y, (i & 1) != 0 ? h.z : -h.z);
            c[i] = center + rot * l;
        }
        for (int f = 0; f < 6; f++)
        {
            if (skipBottom && f == 2) continue;
            var q = Faces[f];
            Vector3 a = c[q[0]], b = c[q[1]], cc = c[q[2]], d = c[q[3]];
            Vector3 faceC = (a + b + cc + d) * 0.25f;
            if (Vector3.Dot(Vector3.Cross(b - a, cc - a), faceC - center) < 0f) Quad(a, d, cc, b, m);
            else Quad(a, b, cc, d, m);
        }
    }

    // Box between two floor points (a thick line), e.g. a wall segment or a beam.
    public void Beam(Vector3 from, Vector3 to, float width, float height, Material m)
    {
        Vector3 dir = to - from;
        float len = dir.magnitude;
        if (len < 0.001f) return;
        Quaternion rot = Quaternion.LookRotation(dir / len, Mathf.Abs(dir.y / len) > 0.99f ? Vector3.forward : Vector3.up);
        Box((from + to) * 0.5f, new Vector3(width, height, len), rot, m);
    }

    // Smooth cylinder / cone from a to b (radius r0 at a, r1 at b). Caps are flat discs.
    public void Cylinder(Vector3 a, Vector3 b, float r0, float r1, int seg, Material m, bool caps = true)
    {
        Vector3 axis = b - a;
        float len = axis.magnitude;
        if (len < 0.001f) return;
        axis /= len;
        Vector3 u = Vector3.Cross(axis, Mathf.Abs(axis.y) > 0.9f ? Vector3.right : Vector3.up).normalized;
        Vector3 w = Vector3.Cross(axis, u);
        var p = Get(m);
        float tile = Tile.TryGetValue(m, out float t) ? t : 2.5f;
        float circ = 2f * Mathf.PI * Mathf.Max(r0, r1);
        float slope = (r0 - r1) / len;
        int i0 = p.V.Count;
        for (int s = 0; s <= seg; s++)
        {
            float ang = s / (float)seg * Mathf.PI * 2f;
            Vector3 radial = u * Mathf.Cos(ang) + w * Mathf.Sin(ang);
            Vector3 n = (radial + axis * slope).normalized;
            float uu = s / (float)seg * circ / tile;
            p.V.Add(a + radial * r0); p.N.Add(n); p.UV.Add(new Vector2(uu, 0f));
            p.V.Add(b + radial * r1); p.N.Add(n); p.UV.Add(new Vector2(uu, len / tile));
        }
        for (int s = 0; s < seg; s++)
        {
            int k = i0 + s * 2;
            p.T.Add(k); p.T.Add(k + 3); p.T.Add(k + 1);
            p.T.Add(k); p.T.Add(k + 2); p.T.Add(k + 3);
        }
        if (!caps) return;
        foreach (var end in new[] { 0, 1 })
        {
            Vector3 c = end == 0 ? a : b;
            float r = end == 0 ? r0 : r1;
            if (r < 0.001f) continue;
            Vector3 n = end == 0 ? -axis : axis;
            int ci = p.V.Count;
            p.V.Add(c); p.N.Add(n); p.UV.Add(Vector2.zero);
            for (int s = 0; s <= seg; s++)
            {
                float ang = s / (float)seg * Mathf.PI * 2f;
                Vector3 radial = u * Mathf.Cos(ang) + w * Mathf.Sin(ang);
                p.V.Add(c + radial * r); p.N.Add(n); p.UV.Add(new Vector2(Mathf.Cos(ang), Mathf.Sin(ang)) * r / tile);
            }
            for (int s = 0; s < seg; s++)
            {
                if (end == 1) { p.T.Add(ci); p.T.Add(ci + 1 + s); p.T.Add(ci + 2 + s); }
                else { p.T.Add(ci); p.T.Add(ci + 2 + s); p.T.Add(ci + 1 + s); }
            }
        }
    }

    public GameObject Bake(string name, Transform parent, Vector3 pos, Quaternion rot, string meshFolder,
                           bool collider = true, ShadowCastingMode shadows = ShadowCastingMode.On)
    {
        if (IsEmpty) return null;
        var mesh = new Mesh { name = name };
        var V = new List<Vector3>(); var N = new List<Vector3>(); var UV = new List<Vector2>();
        var subs = new List<int[]>();
        foreach (var m in _order)
        {
            var p = _parts[m];
            int baseV = V.Count;
            V.AddRange(p.V); N.AddRange(p.N); UV.AddRange(p.UV);
            var tris = new int[p.T.Count];
            for (int i = 0; i < tris.Length; i++) tris[i] = p.T[i] + baseV;
            subs.Add(tris);
        }
        if (V.Count > 65000) mesh.indexFormat = IndexFormat.UInt32;
        mesh.SetVertices(V); mesh.SetNormals(N); mesh.SetUVs(0, UV);
        mesh.subMeshCount = subs.Count;
        for (int i = 0; i < subs.Count; i++) mesh.SetTriangles(subs[i], i);
        mesh.RecalculateBounds();
        mesh.RecalculateTangents();
        mesh.UploadMeshData(false);

        string path = meshFolder + "/" + name + ".asset";
        var old = AssetDatabase.LoadAssetAtPath<Mesh>(path);
        if (old != null) AssetDatabase.DeleteAsset(path);
        AssetDatabase.CreateAsset(mesh, path);

        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.transform.SetPositionAndRotation(pos, rot);
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        var mr = go.AddComponent<MeshRenderer>();
        mr.sharedMaterials = _order.ToArray();
        mr.shadowCastingMode = shadows;
        if (collider) go.AddComponent<MeshCollider>().sharedMesh = mesh;
        GameObjectUtility.SetStaticEditorFlags(go,
            StaticEditorFlags.BatchingStatic | StaticEditorFlags.OccluderStatic |
            StaticEditorFlags.OccludeeStatic | StaticEditorFlags.ReflectionProbeStatic);
        return go;
    }
}
