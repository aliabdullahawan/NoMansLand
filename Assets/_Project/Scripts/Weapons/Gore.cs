using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

// Blood that stays. Splats where bullets go through a soldier (on the ground under and behind them, on a wall behind
// them) and pools spreading under the dead. Each is a flat quad with the wet-blood decal material
// (WeaponCatalog.bloodDecal: 4 pool shapes in the bottom row of its texture, 4 splat shapes in the top row) laid on the
// surface. Its alpha holds the blood's depth, so raising the cut-off makes a pool spread from its middle and later
// dry away from its edges (BloodDecal). Every client makes its own from the same shots and deaths: everyone in the
// lobby sees blood in the same places, and nothing extra goes over the network.
public static class Gore
{
    /// <summary>Most blood decals alive at once (the oldest go first).</summary>
    public static int MaxDecals = 120;
    /// <summary>How long hit splats stay, seconds.</summary>
    public static float SplatLife = 50f;
    /// <summary>How long a pool under a body stays (a little longer than the body itself).</summary>
    public static float PoolLife => Corpse.Lifetime + 6f;

    const int RayMask = ~((1 << 2) | (1 << CombatFX.ViewLayer));
    static readonly Queue<GameObject> _live = new Queue<GameObject>();
    static readonly RaycastHit[] _hits = new RaycastHit[16];
    static Mesh[] _quads;

    /// <summary>Blood from a bullet wound: a splat on the ground under / behind the target and one on a wall behind it.</summary>
    public static void HitSplats(Vector3 point, Vector3 dir)
    {
        Vector3 flat = Vector3.ProjectOnPlane(dir, Vector3.up);
        flat = flat.sqrMagnitude < 0.01f ? Vector3.forward : flat.normalized;
        // the ground the spray lands on
        Vector3 from = point + flat * Random.Range(0.15f, 1.1f) + Vector3.up * 0.25f;
        if (Surface(from, Vector3.down, 3f, out var g))
            Decal(g.point, g.normal, Random.Range(0.4f, 0.8f), false, SplatLife, 0f);
        // a wall right behind the target gets the exit spray
        if (Surface(point + dir * 0.3f, dir, 2.4f, out var w) && Vector3.Dot(w.normal, Vector3.up) < 0.7f)
            Decal(w.point, w.normal, Random.Range(0.45f, 0.85f) * Mathf.Lerp(1f, 0.6f, w.distance / 2.4f), false, SplatLife, 0f);
    }

    /// <summary>A pool spreading on the ground under a point of a body (hips, chest) over `grow` seconds.</summary>
    public static void Pool(Vector3 at, float size, float grow)
    {
        if (Surface(at + Vector3.up * 0.4f, Vector3.down, 2.5f, out var g))
            Decal(g.point, g.normal, size * Random.Range(0.9f, 1.1f), true, PoolLife, grow);
    }

    public static GameObject Decal(Vector3 point, Vector3 normal, float size, bool pool, float life, float grow)
    {
        var cat = WeaponCatalog.I;
        if (cat == null || cat.bloodDecal == null) return null;
        if (_quads == null)
        {
            _quads = new Mesh[8];
            for (int i = 0; i < 8; i++) _quads[i] = Quad(i);
        }
        var go = new GameObject(pool ? "BloodPool" : "BloodSplat");
        go.layer = 2;   // never in the way of a ray
        // pools lie a little higher than splats, so a pool always covers the splats it runs over
        go.transform.SetPositionAndRotation(point + normal * (pool ? 0.016f : 0.011f),
            Quaternion.FromToRotation(Vector3.up, normal) * Quaternion.Euler(0f, Random.Range(0f, 360f), 0f));
        go.transform.localScale = Vector3.one * size;
        go.AddComponent<MeshFilter>().sharedMesh = _quads[Random.Range(0, 4) + (pool ? 0 : 4)];
        var r = go.AddComponent<MeshRenderer>();
        r.sharedMaterial = cat.bloodDecal;
        r.shadowCastingMode = ShadowCastingMode.Off;
        r.receiveShadows = true;
        r.lightProbeUsage = LightProbeUsage.BlendProbes;
        go.AddComponent<BloodDecal>().Init(r, life, grow);

        _live.Enqueue(go);
        while (_live.Count > MaxDecals) { var old = _live.Dequeue(); if (old != null) Object.Destroy(old); }
        return go;
    }

    // first solid surface along the ray that is not a soldier (bodies, hitboxes) or the first-person gun
    static bool Surface(Vector3 from, Vector3 dir, float range, out RaycastHit best)
    {
        best = default;
        int n = Physics.RaycastNonAlloc(from, dir, _hits, range, RayMask, QueryTriggerInteraction.Ignore);
        float bestD = float.MaxValue;
        for (int i = 0; i < n; i++)
        {
            var h = _hits[i];
            if (h.distance >= bestD || h.collider == null) continue;
            if (h.collider.GetComponentInParent<Health>() != null) continue;
            best = h; bestD = h.distance;
        }
        return bestD < float.MaxValue;
    }

    // 1 x 1 quad lying flat (+Y up), UVs on cell `i` of the 4 x 2 decal sheet (0-3 pools in the bottom row, 4-7 splats)
    static Mesh Quad(int i)
    {
        float u0 = (i % 4) * 0.25f, v0 = (i / 4) * 0.5f, u1 = u0 + 0.25f, v1 = v0 + 0.5f;
        var m = new Mesh { name = "BloodQuad" + i };
        m.vertices = new[] { new Vector3(-0.5f, 0f, -0.5f), new Vector3(0.5f, 0f, -0.5f), new Vector3(0.5f, 0f, 0.5f), new Vector3(-0.5f, 0f, 0.5f) };
        m.normals = new[] { Vector3.up, Vector3.up, Vector3.up, Vector3.up };
        m.tangents = new[] { new Vector4(1f, 0f, 0f, 1f), new Vector4(1f, 0f, 0f, 1f), new Vector4(1f, 0f, 0f, 1f), new Vector4(1f, 0f, 0f, 1f) };
        m.uv = new[] { new Vector2(u0, v0), new Vector2(u1, v0), new Vector2(u1, v1), new Vector2(u0, v1) };
        m.triangles = new[] { 0, 2, 1, 0, 3, 2 };
        m.RecalculateBounds();
        return m;
    }
}
