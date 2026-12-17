using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

// The border of the part of the map being played. It does no damage: it is a wall you cannot walk through (bullets
// can, it is on the Ignore Raycast layer), and a striped orange curtain fades in when you come close to it.
// Every peer builds it, from the sector / front the server sends.
public class BattleZone : MonoBehaviour
{
    const float CurtainHeight = 4.2f, SeeFrom = 26f, Step = 4f;

    static BattleZone _i;
    static List<Rect> _rects;       // null = no border (the whole island is open)
    static string _key = "";

    readonly List<Vector3> _verts = new List<Vector3>();
    Color32[] _colors;
    Mesh _mesh;
    float _next;
    bool _shown;

    struct Edge { public Vector2 a, b; public Vector2 outward; }

    public static bool Active => _rects != null;

    /// <summary>Rebuilds the border if the sector, the mode or the front changed.</summary>
    public static void Apply()
    {
        string key = "";
        List<Rect> rects = null;
        if (BattleMap.Available)
        {
            if (Match.Warfare && Match.Stage < 5) { key = "front" + Match.Stage; rects = BattleMap.FrontZone(Match.Stage); }
            else if (!Match.Warfare && MapSector.Active >= 0) { key = "sector" + MapSector.Active; rects = BattleMap.SectorZone(MapSector.Active); }
        }
        if (key == _key && (rects == null || _i != null)) return;
        _key = key; _rects = rects;
        if (_i != null) { _i.gameObject.SetActive(false); Destroy(_i.gameObject); _i = null; }
        if (rects == null) return;
        _i = new GameObject("BattleZone").AddComponent<BattleZone>();     // goes away with the map scene
        _i.Build(Outline(rects));
    }

    public static bool Inside(Vector3 p, float margin)
    {
        if (_rects == null) return true;
        foreach (var r in _rects)
            if (p.x >= r.xMin + margin && p.x <= r.xMax - margin && p.z >= r.yMin + margin && p.z <= r.yMax - margin) return true;
        return false;
    }

    public static Vector3 Clamp(Vector3 p, float margin = 3f)
    {
        if (_rects == null || Inside(p, margin)) return p;
        Vector3 best = p; float bd = float.MaxValue;
        foreach (var r in _rects)
        {
            var q = new Vector3(Mathf.Clamp(p.x, r.xMin + margin, r.xMax - margin), p.y, Mathf.Clamp(p.z, r.yMin + margin, r.yMax - margin));
            float d = (q - p).sqrMagnitude;
            if (d < bd) { bd = d; best = q; }
        }
        return best;
    }

    /// <summary>Metres from this position to the border (large when there is none).</summary>
    public static float Distance(Vector3 p)
    {
        if (_i == null) return 999f;
        float best = 999f;
        foreach (var e in _i._edges)
        {
            var q = new Vector2(p.x, p.z);
            Vector2 ab = e.b - e.a;
            float t = Mathf.Clamp01(Vector2.Dot(q - e.a, ab) / ab.sqrMagnitude);
            best = Mathf.Min(best, Vector2.Distance(q, e.a + ab * t));
        }
        return best;
    }

    List<Edge> _edges = new List<Edge>();

    // The outline of several overlapping rectangles: cut the plane along every side, keep the cell sides that have
    // playable ground on one side only, and join the ones that follow each other.
    static List<Edge> Outline(List<Rect> rects)
    {
        var xs = new SortedSet<float>(); var zs = new SortedSet<float>();
        foreach (var r in rects) { xs.Add(r.xMin); xs.Add(r.xMax); zs.Add(r.yMin); zs.Add(r.yMax); }
        var X = new List<float>(xs); var Z = new List<float>(zs);
        bool In(int i, int j)
        {
            if (i < 0 || j < 0 || i >= X.Count - 1 || j >= Z.Count - 1) return false;
            var c = new Vector2((X[i] + X[i + 1]) * 0.5f, (Z[j] + Z[j + 1]) * 0.5f);
            foreach (var r in rects) if (r.Contains(c)) return true;
            return false;
        }
        var l = new List<Edge>();
        for (int i = 0; i < X.Count; i++)           // sides along z
            for (int side = 0; side < 2; side++)
                for (int j = 0; j < Z.Count - 1; j++)
                {
                    bool Open(int k) => side == 0 ? In(i, k) && !In(i - 1, k) : In(i - 1, k) && !In(i, k);
                    if (!Open(j)) continue;
                    int e = j;
                    while (e + 1 < Z.Count - 1 && Open(e + 1)) e++;
                    l.Add(new Edge { a = new Vector2(X[i], Z[j]), b = new Vector2(X[i], Z[e + 1]), outward = new Vector2(side == 0 ? -1f : 1f, 0f) });
                    j = e;
                }
        for (int j = 0; j < Z.Count; j++)           // sides along x
            for (int side = 0; side < 2; side++)
                for (int i = 0; i < X.Count - 1; i++)
                {
                    bool Open(int k) => side == 0 ? In(k, j) && !In(k, j - 1) : In(k, j - 1) && !In(k, j);
                    if (!Open(i)) continue;
                    int e = i;
                    while (e + 1 < X.Count - 1 && Open(e + 1)) e++;
                    l.Add(new Edge { a = new Vector2(X[i], Z[j]), b = new Vector2(X[e + 1], Z[j]), outward = new Vector2(0f, side == 0 ? -1f : 1f) });
                    i = e;
                }
        return l;
    }

    void Build(List<Edge> edges)
    {
        _edges = edges;
        var uv = new List<Vector2>(); var tris = new List<int>();
        foreach (var e in edges)
        {
            Vector2 d = e.b - e.a; float len = d.magnitude;
            var w = new GameObject("Wall") { layer = 2 };
            w.transform.SetParent(transform, false);
            Vector2 m = (e.a + e.b) * 0.5f + e.outward * 0.5f;
            w.transform.position = new Vector3(m.x, 40f, m.y);
            w.AddComponent<BoxCollider>().size = Mathf.Abs(d.x) > Mathf.Abs(d.y) ? new Vector3(len + 1f, 160f, 1f) : new Vector3(1f, 160f, len + 1f);
            if (Mirror.NetworkServer.active)        // bots walk on the NavMesh, not against colliders: cut it here too
            {
                var cut = w.AddComponent<NavMeshObstacle>();
                cut.shape = NavMeshObstacleShape.Box;
                cut.size = w.GetComponent<BoxCollider>().size;
                cut.carving = true; cut.carveOnlyStationary = false;
            }

            int n = Mathf.Max(1, Mathf.CeilToInt(len / Step));
            for (int k = 0; k <= n; k++)
            {
                Vector2 q = e.a + d * (k / (float)n);
                Vector3 g = BattleMap.Ground(q.x, q.y);
                if (g.y < 0f) g.y = 0f;                    // over the sea the curtain stands on the water
                int v = _verts.Count;
                _verts.Add(g + Vector3.down * 0.6f); _verts.Add(g + Vector3.up * CurtainHeight);
                uv.Add(new Vector2(len * k / n / 2.4f, 0f)); uv.Add(new Vector2(len * k / n / 2.4f, 2f));
                if (k == 0) continue;
                tris.Add(v - 2); tris.Add(v - 1); tris.Add(v + 1);
                tris.Add(v - 2); tris.Add(v + 1); tris.Add(v);
            }
        }
        if (Application.isBatchMode) return;
        _mesh = new Mesh { name = "BattleZoneCurtain" };
        _mesh.SetVertices(_verts); _mesh.SetUVs(0, uv); _mesh.SetTriangles(tris, 0);
        _colors = new Color32[_verts.Count];
        _mesh.colors32 = _colors;
        _mesh.RecalculateBounds();
        var go = new GameObject("Curtain") { layer = 2 };
        go.transform.SetParent(transform, false);
        go.AddComponent<MeshFilter>().sharedMesh = _mesh;
        var mr = go.AddComponent<MeshRenderer>();
        mr.sharedMaterial = new Material(Resources.Load<Shader>("BattleZone")) { name = "BattleZone", mainTexture = Stripes() };
        mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        mr.receiveShadows = false;
    }

    void Update()
    {
        if (_mesh == null || Time.time < _next) return;
        _next = Time.time + 0.06f;
        var cam = Camera.main;
        if (cam == null) return;
        Vector3 c = cam.transform.position;
        bool any = false;
        float pulse = 0.85f + 0.15f * Mathf.Sin(Time.time * 3f);
        for (int i = 0; i < _verts.Count; i++)
        {
            float dx = _verts[i].x - c.x, dz = _verts[i].z - c.z;
            float k = Mathf.Clamp01(1f - Mathf.Sqrt(dx * dx + dz * dz) / SeeFrom);
            if (k > 0f) any = true;
            float a = Mathf.Pow(k, 0.8f) * pulse * ((i & 1) == 0 ? 1f : 0.22f);   // strong at the ground, thin at the top
            _colors[i] = new Color(1f, 0.45f, 0.06f, a);
        }
        if (any || _shown) _mesh.colors32 = _colors;
        _shown = any;
    }

    void OnDestroy()
    {
        if (_mesh != null) Destroy(_mesh);
        if (_i == this) { _i = null; _key = ""; _rects = null; }
    }

    static Texture2D _stripes;
    static Texture2D Stripes()
    {
        if (_stripes != null) return _stripes;
        const int S = 64;
        _stripes = new Texture2D(S, S, TextureFormat.RGBA32, true) { wrapMode = TextureWrapMode.Repeat, name = "ZoneStripes", hideFlags = HideFlags.HideAndDontSave };
        for (int y = 0; y < S; y++)
            for (int x = 0; x < S; x++)
            {
                float t = ((x + y) % S) / (float)S;
                float on = Mathf.Clamp01((0.25f - Mathf.Abs(t - 0.5f)) * 24f);
                _stripes.SetPixel(x, y, new Color(1f, 1f, 1f, 0.22f + 0.6f * on));
            }
        _stripes.Apply();
        return _stripes;
    }
}
