using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

// A spawn point that belongs to one team (0 = RED, 1 = BLUE).
// Players and bots spawn and respawn only at their own team's points.
// Pick() prefers points with no enemy nearby and few people standing on them.
// Team = -1: a deploy point (any team) used when a player picks a section to respawn in on the full map;
// every section has many of them and PickDeploy() chooses a random safe one, so you land somewhere new each time.
public class TeamSpawn : MonoBehaviour
{
    public int Team;
    [Tooltip("-1 = full-map spawn, 0..4 = Forest/Old Town/Port/Trenches/Snow Pass")]
    public int Sector = -1;

    static readonly List<TeamSpawn> All = new List<TeamSpawn>();

    void OnEnable() { All.Add(this); }
    void OnDisable() { All.Remove(this); }

    public static bool Pick(int team, out Vector3 pos, out Quaternion rot)
    {
        pos = default; rot = Quaternion.identity;
        TeamSpawn best = null; float bestScore = float.MaxValue;
        var people = Object.FindObjectsByType<PlayerScore>();

        // Use the active sector's points; if the scene has none for it, any point of the team.
        bool any = false;
        foreach (var s in All) if (s != null && s.Team == team && s.Sector == MapSector.Active) { any = true; break; }

        foreach (var s in All)
        {
            if (s == null || s.Team != team) continue;
            if (any && s.Sector != MapSector.Active) continue;
            float score = Random.Range(0f, 3f); // a bit of randomness so not everyone uses spot #1
            foreach (var p in people)
            {
                if (p == null) continue;
                var h = p.GetComponent<Health>();
                if (h != null && h.IsDead) continue;
                float d = Vector3.Distance(p.transform.position, s.transform.position);
                if (p.Team != team && d < 20f) score += (20f - d) * 3f; // enemy close = bad
                if (d < 2.5f) score += 4f;                              // crowded
            }
            if (score < bestScore) { bestScore = score; best = s; }
        }
        if (best == null) return false;

        Vector2 r = Random.insideUnitCircle * 2f;
        Vector3 wanted = best.transform.position + new Vector3(r.x, 0f, r.y);
        pos = NavMesh.SamplePosition(wanted, out NavMeshHit hit, 2.5f, NavMesh.AllAreas) ? hit.position : best.transform.position;
        rot = best.transform.rotation;
        return true;
    }

    public static bool HasDeploy
    {
        get { foreach (var s in All) if (s != null && s.Team < 0) return true; return false; }
    }

    // Random deploy point in a section (0..4), avoiding enemies and crowds. Never the same spot twice in a row.
    static TeamSpawn _lastDeploy;
    public static bool PickDeploy(int sector, int team, out Vector3 pos, out Quaternion rot)
    {
        pos = default; rot = Quaternion.identity;
        TeamSpawn best = null; float bestScore = float.MaxValue;
        var people = Object.FindObjectsByType<PlayerScore>();
        foreach (var s in All)
        {
            if (s == null || s.Team >= 0 || s.Sector != sector || s == _lastDeploy) continue;
            float score = Random.Range(0f, 12f);
            foreach (var p in people)
            {
                if (p == null) continue;
                var h = p.GetComponent<Health>();
                if (h != null && h.IsDead) continue;
                float d = Vector3.Distance(p.transform.position, s.transform.position);
                if (p.Team != team && d < 30f) score += (30f - d) * 2f;   // enemy close = bad
                if (d < 3f) score += 6f;                                   // someone standing there
            }
            if (score < bestScore) { bestScore = score; best = s; }
        }
        if (best == null) return false;
        _lastDeploy = best;

        Vector2 r = Random.insideUnitCircle * 1.5f;
        Vector3 wanted = best.transform.position + new Vector3(r.x, 0f, r.y);
        pos = NavMesh.SamplePosition(wanted, out NavMeshHit hit, 3f, NavMesh.AllAreas) ? hit.position : best.transform.position;
        rot = best.transform.rotation;
        return true;
    }

    void OnDrawGizmos()
    {
        Gizmos.color = Team < 0 ? new Color(0.3f, 1f, 0.4f) : Team == 0 ? new Color(1f, 0.25f, 0.2f) : new Color(0.25f, 0.45f, 1f);
        Gizmos.DrawWireSphere(transform.position + Vector3.up * 0.5f, 0.6f);
        Gizmos.DrawRay(transform.position + Vector3.up * 0.5f, transform.forward * 1.5f);
    }
}
