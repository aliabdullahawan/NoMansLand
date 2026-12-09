using System.Collections.Generic;
using UnityEngine;

// An area of standing / running water placed by the map builder (lake, pond, canal). The open sea is everything where
// the ground lies below sea level. Footsteps (wading, puddles), grenades (molotov goes out, splash) and ambience use it.
public class WaterBody : MonoBehaviour
{
    public enum Kind { Pond, Canal }
    public const float SeaLevel = 0f;

    public Kind kind;
    public Vector2 center;          // pond
    public float radius;            // pond
    public float level;             // pond
    public Vector2[] points = new Vector2[0];   // canal centre line
    public float[] levels = new float[0];       // canal water level at each point
    public float halfWidth = 2f;    // canal water half width
    public bool running;            // canal water flows (river sound)

    static readonly List<WaterBody> All = new List<WaterBody>();
    public static IReadOnlyList<WaterBody> Bodies => All;

    void OnEnable() { if (!All.Contains(this)) All.Add(this); }
    void OnDisable() { All.Remove(this); }

    // Water surface over this point (xz), if any.
    public static bool SurfaceAt(Vector3 p, out float surface)
    {
        foreach (var w in All)
            if (w != null && w.Inside(p, 0f, out surface)) return true;
        var t = Terrain.activeTerrain;
        if (t != null)
        {
            float g = t.SampleHeight(p) + t.transform.position.y;
            if (g < SeaLevel - 0.05f) { surface = SeaLevel; return true; }
        }
        surface = 0f;
        return false;
    }

    /// <summary>Where the segment a -> b first goes down through a water surface (a bullet into a lake, the sea, a
    /// canal or a flooded shell hole). Tries the sea level and every body's levels as planes, then checks the point
    /// really is over that water at that height.</summary>
    public static bool RayEnter(Vector3 a, Vector3 b, out Vector3 point)
    {
        point = default;
        if (a.y <= b.y - 50f) return false;
        float best = float.MaxValue; Vector3 found = default;
        void Try(float l)
        {
            if (!(a.y > l && b.y < l)) return;
            float t = (a.y - l) / (a.y - b.y);
            if (t >= best) return;
            Vector3 p = Vector3.Lerp(a, b, t);
            if (!SurfaceAt(p, out float s)) return;
            if (Mathf.Abs(s - l) > 0.001f)
            {
                // the water here is at another height (a sloping stream, a level near another body's): once more at
                // the real one, so the point lies on the surface you see
                if (Mathf.Abs(s - l) > 0.6f || !(a.y > s && b.y < s)) return;
                t = (a.y - s) / (a.y - b.y);
                if (t >= best) return;
                p = Vector3.Lerp(a, b, t);
                if (!SurfaceAt(p, out float s2) || Mathf.Abs(s2 - s) > 0.05f) return;
            }
            best = t; found = p;
        }
        Try(SeaLevel);
        foreach (var w in All)
        {
            if (w == null) continue;
            if (w.kind == Kind.Pond) Try(w.level);
            else if (w.levels != null) foreach (float l in w.levels) Try(l);
        }
        point = found;
        return best < float.MaxValue;
    }

    // Is the point under water (below the surface)?
    public static bool Under(Vector3 p, float margin = 0f) => SurfaceAt(p, out float s) && p.y < s - margin;

    public bool Inside(Vector3 p, float pad, out float surface)
    {
        surface = 0f;
        if (kind == Kind.Pond)
        {
            float d = Vector2.Distance(new Vector2(p.x, p.z), center);
            if (d > radius + pad) return false;
            surface = level;
            return true;
        }
        if (points == null || points.Length < 2) return false;
        var q = new Vector2(p.x, p.z);
        float best = float.MaxValue, lvl = 0f;
        for (int i = 1; i < points.Length; i++)
        {
            Vector2 a = points[i - 1], b = points[i], ab = b - a;
            float t = Mathf.Clamp01(Vector2.Dot(q - a, ab) / Mathf.Max(1e-4f, ab.sqrMagnitude));
            float d = (a + ab * t - q).sqrMagnitude;
            if (d < best) { best = d; lvl = Mathf.Lerp(levels[i - 1], levels[i], t); }
        }
        if (Mathf.Sqrt(best) > halfWidth + pad) return false;
        surface = lvl;
        return true;
    }
}
