using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

// A spawn point that belongs to one team (0 = RED, 1 = BLUE).
// Players and bots spawn and respawn only at their own team's points.
// Pick() prefers points with no enemy nearby and few people standing on them.
// On Man's Land the places come from the battle plan instead (BattleMap: SP1..SP7 and a ring round every capture
// point); the points in the scene are used by the greybox test map.
public class TeamSpawn : MonoBehaviour
{
    public int Team;
    [Tooltip("-1 = full-map spawn, 0..4 = Forest/Old Town/Port/Trenches/Snow Pass")]
    public int Sector = -1;

    static readonly List<TeamSpawn> All = new List<TeamSpawn>();

    void OnEnable() { All.Add(this); }
    void OnDisable() { All.Remove(this); }

    // Where a combatant of this team appears when nobody chooses.
    //  DM: one of 48 places in the sector, away from everybody and out of their sight.
    //  TDM: the match starts in the team's zone; after that any of those places (or the zone), near friends, away from
    //  enemies and out of their sight.
    //  Capture / Warfare: the team's zone. Bots choose like players: often a point their team holds, in Capture also any
    //  spawn zone SP1..SP7.
    public static bool PickStart(PlayerScore who, int team, bool bot, out Vector3 pos, out Quaternion rot)
    {
        if (!BattleMap.Available) return Pick(team, out pos, out rot);
        if (Match.FFA)
        {
            int s = Mathf.Clamp(MapSector.Active, 0, 5);
            Vector2 c = BattleMap.SectorBox[s].center;
            return BattleMap.PickSafe(BattleMap.SectorSpots(s), who, team, new Vector3(c.x, 0f, c.y), 45f, out pos, out rot, true);
        }
        if (Match.Mode == MatchMode.TDM && who != null && Match.Elapsed > 8 && MapSector.Active >= 0)
        {
            int s = MapSector.Active;
            Vector2 c = BattleMap.SectorBox[s].center;
            return BattleMap.PickSafe(BattleMap.TeamSpots(s, Match.BaseOf(team)), who, team, new Vector3(c.x, 0f, c.y), 50f, out pos, out rot, true);
        }
        if (bot && Match.HasPoints && who != null && Random.value < 0.5f)
        {
            Match.ActivePoints(out int from, out int to);
            int pick = -1, n = 0;
            for (int i = from; i < to; i++) if (Capture.CanDeploy(i, team) && Random.Range(0, ++n) == 0) pick = i;
            if (pick >= 0 && PickPoint(pick, who, team, out pos, out rot)) return true;
        }
        return PickBase(who, team, bot && Match.Mode == MatchMode.Capture ? BotBase(team) : Match.BaseOf(team), out pos, out rot);
    }

    // The spawn zone a bot takes: any open one, rather where no enemy is and not where all friends already are.
    static int BotBase(int team)
    {
        int best = Match.BaseOf(team); float bs = float.MaxValue;
        for (int i = 0; i < 7; i++)
        {
            if (!Match.BaseOpen(i, team)) continue;
            Vector2 c = BattleMap.SpawnBox[i].center;
            float s = Random.Range(0f, 40f) - (i == Match.BaseOf(team) ? 10f : 0f);
            foreach (var p in PlayerScore.All)
            {
                if (p == null || p.Dead) continue;
                float d = Vector2.Distance(c, new Vector2(p.transform.position.x, p.transform.position.z));
                if (d < 55f) s += p.Team != team ? 30f : 6f;
            }
            if (s < bs) { bs = s; best = i; }
        }
        return best;
    }

    /// <summary>In spawn zone b (0..6), looking at the nearest point in play.</summary>
    public static bool PickBase(PlayerScore who, int team, int b, out Vector3 pos, out Quaternion rot)
    {
        Vector2 c = BattleMap.SpawnBox[b].center, look = BattleMap.SectorBox[Mathf.Clamp(Match.Warfare ? Match.Stage : MapSector.Active < 0 ? (team == 0 ? 0 : 5) : MapSector.Active, 0, 5)].center;
        float best = float.MaxValue;
        if (Match.HasPoints)
        {
            Match.ActivePoints(out int from, out int to);
            for (int i = from; i < to; i++)
            {
                float d = (BattleMap.Points[i].pos - c).sqrMagnitude;
                if (d < best) { best = d; look = BattleMap.Points[i].pos; }
            }
        }
        return BattleMap.PickSafe(BattleMap.BaseSpots(b), who, team, new Vector3(look.x, 0f, look.y), 25f, out pos, out rot);
    }

    /// <summary>Just outside the circle of a capture point, looking at it.</summary>
    public static bool PickPoint(int point, PlayerScore who, int team, out Vector3 pos, out Quaternion rot)
    {
        Vector2 c = BattleMap.Points[point].pos;
        return BattleMap.PickSafe(BattleMap.PointSpots(point), who, team, new Vector3(c.x, 0f, c.y), 30f, out pos, out rot);
    }

    // The test map (greybox): the spawn points placed in the scene.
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

    void OnDrawGizmos()
    {
        Gizmos.color = Team < 0 ? new Color(0.3f, 1f, 0.4f) : Team == 0 ? new Color(1f, 0.25f, 0.2f) : new Color(0.25f, 0.45f, 1f);
        Gizmos.DrawWireSphere(transform.position + Vector3.up * 0.5f, 0.6f);
        Gizmos.DrawRay(transform.position + Vector3.up * 0.5f, transform.forward * 1.5f);
    }
}
