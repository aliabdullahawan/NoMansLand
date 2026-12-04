using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

// A spawn point that belongs to one team (0 = RED, 1 = BLUE).
// Players and bots spawn and respawn only at their own team's points.
// Pick() prefers points with no enemy nearby and few people standing on them.
public class TeamSpawn : MonoBehaviour
{
    public int Team;

    static readonly List<TeamSpawn> All = new List<TeamSpawn>();

    void OnEnable() { All.Add(this); }
    void OnDisable() { All.Remove(this); }

    public static bool Pick(int team, out Vector3 pos, out Quaternion rot)
    {
        pos = default; rot = Quaternion.identity;
        TeamSpawn best = null; float bestScore = float.MaxValue;
        var people = Object.FindObjectsByType<PlayerScore>();

        foreach (var s in All)
        {
            if (s == null || s.Team != team) continue;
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

    void OnDrawGizmos()
    {
        Gizmos.color = Team == 0 ? new Color(1f, 0.25f, 0.2f) : new Color(0.25f, 0.45f, 1f);
        Gizmos.DrawWireSphere(transform.position + Vector3.up * 0.5f, 0.6f);
        Gizmos.DrawRay(transform.position + Vector3.up * 0.5f, transform.forward * 1.5f);
    }
}
