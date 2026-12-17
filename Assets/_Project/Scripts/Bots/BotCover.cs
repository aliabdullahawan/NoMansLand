using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

// Finds real cover for a bot: places at the edge of the walking map (beside walls, crates, sandbags, trench sides) that
// the known enemies cannot see.
//  Low    - hides a crouching soldier only: stand up to shoot over it.
//  Corner - hides a standing soldier: step out to Step to shoot past it.
//  Hide   - nothing to shoot from, good for healing and reloading.
public static class BotCover
{
    public enum Kind { None, Low, Corner, Hide }
    public struct Spot { public Vector3 pos, step; public Kind kind; public float score; }

    const int Mask = ~(1 << 2);
    const int Tries = 32;
    static readonly List<Spot> _found = new List<Spot>();
    static readonly List<Vector3> _taken = new List<Vector3>();
    static NavMeshPath _path;
    static int _frame, _used;

    /// <summary>One search in a frame for all bots together (three when it is urgent), so many bots cost no frame rate.</summary>
    public static bool Budget(bool urgent)
    {
        if (_frame != Time.frameCount) { _frame = Time.frameCount; _used = 0; }
        if (_used >= (urgent ? 3 : 1)) return false;
        _used++;
        return true;
    }

    public static void Take(Vector3 p) => _taken.Add(p);
    public static void Release(Vector3 p) => _taken.Remove(p);
    static bool Taken(Vector3 p)
    {
        foreach (var t in _taken) if ((t - p).sqrMagnitude < 2.2f * 2.2f) return true;
        return false;
    }

    /// <summary>The best cover within radius. threats = eyes of the enemies, the most dangerous one first.
    /// advance: it must bring the bot nearer to goal. hide: out of sight counts more than shooting from there.
    /// point: a capture point whose circle it has to be in (-1 = anywhere).</summary>
    public static bool Find(Vector3 feet, float radius, List<Vector3> threats, bool hide, bool advance, Vector3 goal, int point, out Spot best)
    {
        best = default;
        if (threats.Count == 0) return false;
        _found.Clear();
        float turn = Random.value * 6.283f, toGoal = Vector3.Distance(feet, goal);
        for (int i = 0; i < Tries; i++)
        {
            float r = radius * Mathf.Sqrt((i + 0.5f) / Tries), a = turn + i * 2.39996f;
            Vector3 p = feet + new Vector3(Mathf.Cos(a) * r, 0f, Mathf.Sin(a) * r);
            if (!NavMesh.SamplePosition(p, out NavMeshHit hit, 2.5f, NavMesh.AllAreas)) continue;
            p = hit.position;
            if (NavMesh.FindClosestEdge(p, out NavMeshHit edge, NavMesh.AllAreas) && edge.distance < 3f && edge.distance > 0.05f)
                p = edge.position + (p - edge.position) * (0.08f / edge.distance);      // right at the wall
            if (Taken(p) || (point >= 0 && !BattleMap.Inside(point, p))) continue;

            float score = Vector3.Distance(feet, p);
            if (advance)
            {
                float gain = toGoal - Vector3.Distance(p, goal);
                if (gain < 2.5f) continue;
                score = score * 0.5f - gain * 0.9f;
            }
            float near = Vector3.Distance(p, threats[0]);
            if (near < 6f) continue;
            if (!advance && near < Vector3.Distance(feet, threats[0]) - 3f) score += hide ? 12f : 5f;    // not towards the enemy

            if (!Blocked(threats[0], p + Vector3.up * 1.15f, out float gap)) continue;
            if (gap > 3.5f && !hide) continue;                                           // cover is right in front of him, not a house far away
            score += Mathf.Min(gap, 12f) * 1.2f;
            // wide enough for shoulders: a thin post is hardly cover
            Vector3 to = threats[0] - p; to.y = 0f;
            Vector3 side = Vector3.Cross(Vector3.up, to.normalized);
            if (!Blocked(threats[0], p + Vector3.up + side * 0.3f, out _)) score += 4f;
            if (!Blocked(threats[0], p + Vector3.up - side * 0.3f, out _)) score += 4f;
            bool bad = false;
            for (int k = 1; k < threats.Count; k++)
                if (!Blocked(threats[k], p + Vector3.up * 1.15f, out _)) { score += 8f; bad = hide; }
            if (bad) score += 10f;

            var s = new Spot { pos = p, step = p, kind = Kind.Hide };
            if (!Blocked(threats[0], p + Vector3.up * 1.65f, out _)) s.kind = Kind.Low;
            else
            {
                for (int k = 0; k < 4 && s.kind == Kind.Hide; k++)
                {
                    Vector3 q = p + side * ((k & 1) == 0 ? 1f : -1f) * (k < 2 ? 1f : 1.8f);
                    if (NavMesh.Raycast(p, q, out _, NavMesh.AllAreas) || Blocked(threats[0], q + Vector3.up * 1.5f, out _)) continue;
                    s.kind = Kind.Corner; s.step = q;
                }
            }
            if (hide) score += s.kind == Kind.Low ? 4f : 0f; else score += s.kind == Kind.Hide ? 8f : 0f;
            s.score = score;
            _found.Add(s);
        }
        _found.Sort((x, y) => x.score.CompareTo(y.score));
        if (_path == null) _path = new NavMeshPath();
        for (int i = 0; i < _found.Count && i < 4; i++)
        {
            // a way there that is not much longer than it looks
            if (!NavMesh.CalculatePath(feet, _found[i].pos, NavMesh.AllAreas, _path) || _path.status != NavMeshPathStatus.PathComplete) continue;
            var c = _path.corners; float len = 0f;
            for (int k = 1; k < c.Length; k++) len += Vector3.Distance(c[k - 1], c[k]);
            if (len > Vector3.Distance(feet, _found[i].pos) * 1.8f + 4f) continue;
            best = _found[i];
            return true;
        }
        return false;
    }

    // something solid (not a soldier) between the eye and the place; gap = how far it is from the place
    static bool Blocked(Vector3 eye, Vector3 p, out float gap)
    {
        gap = 0f;
        if (!Physics.Linecast(p, eye, out RaycastHit h, Mask, QueryTriggerInteraction.Ignore)) return false;
        if (h.collider.GetComponentInParent<Health>() != null) return false;
        gap = h.distance;
        return true;
    }
}
