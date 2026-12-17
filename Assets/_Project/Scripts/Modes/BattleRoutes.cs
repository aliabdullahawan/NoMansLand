using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

// Many ways to walk to a capture point. Every route has a lane number: lane 0 swings far out to the left, the last one
// far out to the right, the ones between run closer to the middle, and each lane enters the circle from its own side
// (the outer ones come from behind). The second half of the lanes crosses over: out on one side first, then the other. The same lane from the same place gives the same route, so a team of bots can
// share the lanes out. Short legs also keep the path search inside Unity's limit on the long trench routes.
public static class BattleRoutes
{
    public const int Lanes = 32;
    const int Plain = 16;
    static NavMeshPath _path;
    static float _len;          // of the last leg
    static readonly float[] Shrink = { 1f, 0.7f, 0.4f, 0.12f };

    /// <summary>Fills way with the places to walk through; the last one is inside the point's circle.
    /// zone = stay inside these rectangles (editor check; in a match the border is cut out of the NavMesh).</summary>
    public static bool Make(Vector3 from, int point, int lane, List<Vector3> way, List<Rect> zone = null)
    {
        if (_path == null) _path = new NavMeshPath();
        way.Clear();
        var pt = BattleMap.Points[point];
        Vector2 a = new Vector2(from.x, from.z), dir = pt.pos - a;
        float dist = dir.magnitude;
        dir = dist > 1f ? dir / dist : Vector2.up;
        Vector2 side = new Vector2(-dir.y, dir.x);
        bool cross = lane >= Plain;
        float lat = Mathf.Lerp(-1f, 1f, (lane % Plain) / (Plain - 1f));
        float width = Mathf.Clamp(dist * (cross ? 0.6f : 0.45f), 14f, cross ? 70f : 50f);
        float ang = lat * (cross ? -170f : 125f) * Mathf.Deg2Rad;
        // how long a way there may be: the shortest one tells
        float most = dist * 3f + 90f, total = 0f;
        if (Leg(from, pt.pos, 8f, null, out _)) most = _len * 1.9f + 70f;
        Vector2 enter = -dir * Mathf.Cos(ang) + side * Mathf.Sin(ang);
        Vector3 at = from;

        float open = dist - pt.radius;
        if (open > 70f) { Via(ref at, ref total, way, a + dir * dist * 0.33f, side * lat * width, zone); Via(ref at, ref total, way, a + dir * dist * 0.67f, side * lat * width * (cross ? -0.6f : 0.9f), zone); }
        else if (open > 22f) Via(ref at, ref total, way, a + dir * dist * 0.5f, side * lat * width, zone);
        Via(ref at, ref total, way, pt.pos + enter * pt.radius, enter * 12f, zone);

        // into the circle on this lane's side, or anywhere in it
        for (int k = 0; k < 10; k++)
        {
            Vector2 q = k < 4 ? pt.pos + enter * pt.radius * (0.8f - k * 0.18f) : pt.pos + Random.insideUnitCircle * pt.radius * 0.85f;
            if (!Leg(at, q, 3f, zone, out Vector3 p) || !BattleMap.Inside(point, p)) continue;
            way.Add(p);
            return total + _len <= most;
        }
        return false;
    }

    // the place beside the straight line if it can be walked to, else one nearer to the line, else none
    static void Via(ref Vector3 at, ref float total, List<Vector3> way, Vector2 mid, Vector2 off, List<Rect> zone)
    {
        foreach (float s in Shrink)
        {
            if (!Leg(at, mid + off * s, 7f, zone, out Vector3 p)) continue;
            if ((p - at).sqrMagnitude < 36f) return;
            way.Add(p); at = p; total += _len;
            return;
        }
    }

    static bool Leg(Vector3 from, Vector2 to, float reach, List<Rect> zone, out Vector3 p)
    {
        p = BattleMap.Ground(to.x, to.y);
        if (zone != null) p = ClampTo(zone, p); else if (BattleZone.Active) p = BattleZone.Clamp(p);
        p = BattleMap.Ground(p.x, p.z);
        if (!NavMesh.SamplePosition(p, out NavMeshHit hit, reach, NavMesh.AllAreas)) return false;
        p = hit.position;
        if (!NavMesh.CalculatePath(from, p, NavMesh.AllAreas, _path) || _path.status != NavMeshPathStatus.PathComplete) return false;
        var c = _path.corners;
        float len = 0f;
        for (int i = 1; i < c.Length; i++)
        {
            float d = Vector3.Distance(c[i - 1], c[i]);
            len += d;
            if (zone == null) continue;
            for (float t = 0.5f; t < d; t += 1f) if (!InZone(zone, Vector3.Lerp(c[i - 1], c[i], t / d), 0.5f)) return false;
        }
        _len = len;
        return len < Vector3.Distance(from, p) * 2.4f + 45f;        // no endless detours
    }

    static bool InZone(List<Rect> zone, Vector3 p, float slack)
    {
        foreach (var r in zone) if (p.x > r.xMin - slack && p.x < r.xMax + slack && p.z > r.yMin - slack && p.z < r.yMax + slack) return true;
        return false;
    }

    static Vector3 ClampTo(List<Rect> zone, Vector3 p)
    {
        Vector3 best = p; float bd = float.MaxValue;
        foreach (var r in zone)
        {
            var q = new Vector3(Mathf.Clamp(p.x, r.xMin + 3f, r.xMax - 3f), p.y, Mathf.Clamp(p.z, r.yMin + 3f, r.yMax - 3f));
            float d = (q - p).sqrMagnitude;
            if (d < bd) { bd = d; best = q; }
        }
        return best;
    }

    /// <summary>The whole line of a route, one place every two metres (editor check).</summary>
    public static List<Vector3> Trace(Vector3 from, List<Vector3> way)
    {
        var l = new List<Vector3>();
        Vector3 at = from;
        foreach (var w in way)
        {
            NavMesh.CalculatePath(at, w, NavMesh.AllAreas, _path);
            var c = _path.corners;
            for (int i = 1; i < c.Length; i++)
            {
                float d = Vector3.Distance(c[i - 1], c[i]);
                for (float t = 0f; t < d; t += 2f) l.Add(Vector3.Lerp(c[i - 1], c[i], t / d));
            }
            at = w;
        }
        return l;
    }
}
