using System.Collections.Generic;
using Mirror;
using UnityEngine;
using UnityEngine.AI;

// Capture and Warfare: which point to take or guard, and the way there (BattleRoutes lanes).
public partial class BotBrain
{
    // ------------------------------------------------------------------ capture points
    int _objective = -1;
    float _objectiveUntil;
    readonly List<Vector3> _route = new List<Vector3>();     // the places to walk through, the last one inside the circle
    int _leg, _lane = -1; float _legUntil;
    static int _routeFrame, _routesMade;
    /// <summary>Play tests: the point and the lane this bot walks on.</summary>
    public int Objective => _objective;
    public int Lane => _lane;

    void GoToObjective(bool danger)
    {
        int team = _score != null ? _score.Team : 0;
        Match.ActivePoints(out int from, out int to);
        bool gone = _objective < from || _objective >= to;
        bool ours = !gone && Capture.Owner[_objective] == team && Capture.HoldOf(_objective, team) >= 1f;
        if (gone || Time.time >= _objectiveUntil || (ours && Random.value < 0.15f))
        {
            _objective = PickObjective(team, from, to);
            _objectiveUntil = Time.time + Random.Range(25f, 45f);
            _routeFor = -1;
        }
        if (_objective < 0) return;
        if (BattleMap.Inside(_objective, transform.position))
        {
            // inside the circle: hold it, from cover and changing place now and then
            _nextMove = Time.time + Random.Range(2.5f, 5f);
        }
        else
        {
            WalkRoute(team);
            return;
        }
        // an enemy is in the circle too: go and find him, the point does not move as long as he is there
        Vector3 goal;
        if ((team == 0 ? Capture.Blue : Capture.Red)[_objective] > 0)
        {
            PlayerScore foe = null; float bd = float.MaxValue;
            foreach (var p in PlayerScore.All)
            {
                if (p == null || p.Dead || !Match.Enemies(_score, p) || !BattleMap.Inside(_objective, p.transform.position)) continue;
                float d = (p.transform.position - transform.position).sqrMagnitude;
                if (d < bd) { bd = d; foe = p; }
            }
            if (foe != null)
            {
                _nextMove = Time.time + Random.Range(1f, 2f);
                Vector3 near = foe.transform.position + Quaternion.Euler(0f, _flankAngle, 0f) * (transform.position - foe.transform.position).normalized * Random.Range(4f, 10f);
                Goto(near);
                return;
            }
        }
        // guard: behind something, looking to where the enemy comes from
        if (!danger)
        {
            Vector2 c = BattleMap.Points[_objective].pos, b = BattleMap.SpawnBox[Match.BaseOf(1 - team)].center;
            Vector2 way = Quaternion.Euler(0f, 0f, Random.Range(-70f, 70f)) * (b - c).normalized * (BattleMap.Points[_objective].radius + 18f);
            _watch = BattleMap.Ground(c.x + way.x, c.y + way.y) + Vector3.up * 1.75f;
        }
        if (Random.value < _skill && GoCover(Why.Hold, false)) return;
        if (BattleMap.Reachable(_objective, transform.position, 0.75f, out goal)) _agent.SetDestination(goal);
    }

    // Walks the route of this bot's lane, one leg after the other. Every point has BattleRoutes.Lanes ways to it and the
    // bots of a team share them out, so they arrive from all sides and not in one line.
    void WalkRoute(int team)
    {
        _nextMove = Time.time + 0.35f;
        if (_route.Count == 0 || _routeFor != _objective)
        {
            if (_routeFrame != Time.frameCount) { _routeFrame = Time.frameCount; _routesMade = 0; }
            if (_routesMade >= 2) { _nextMove = Time.time + Random.Range(0.02f, 0.2f); return; }     // not all bots in one frame
            _routesMade++;
            _routeFor = _objective; _leg = 0;
            for (int t = 0; t < 6; t++)
            {
                _lane = FreeLane(team);
                if (BattleRoutes.Make(transform.position, _objective, _lane, _route)) break;
                _route.Clear();
            }
            if (_route.Count == 0)
            {
                var ring = BattleMap.PointSpots(_objective);        // walk closer, then look for a route again
                if (ring.Count > 0) _agent.SetDestination(ring[Random.Range(0, ring.Count)]);
                _nextMove = Time.time + Random.Range(3f, 5f);
                return;
            }
            float len = 0f; Vector3 p = transform.position;
            foreach (var w in _route) { len += Vector3.Distance(p, w); p = w; }
            _objectiveUntil = Mathf.Max(_objectiveUntil, Time.time + len / 2.5f + 15f);
            StartLeg();
            return;
        }
        Vector3 to = _route[_leg] - transform.position; to.y = 0f;
        if (to.sqrMagnitude < 16f || Time.time > _legUntil)
        {
            if (++_leg >= _route.Count) { _route.Clear(); return; }      // pushed off the way: make a new route
            StartLeg();
        }
        else if (!_agent.pathPending && (!_agent.hasPath || (_agent.destination - _route[_leg]).sqrMagnitude > 4f || _agent.remainingDistance < 1f))
            _agent.SetDestination(_route[_leg]);        // after a fight, or a path that ended half way
    }

    int _routeFor = -1;

    void StartLeg()
    {
        _legUntil = Time.time + 12f + Vector3.Distance(transform.position, _route[_leg]) / 1.5f;
        _agent.SetDestination(_route[_leg]);
    }

    // a lane to this point that the fewest friends use
    int FreeLane(int team)
    {
        int best = 0; float bs = float.MaxValue;
        for (int k = 0; k < BattleRoutes.Lanes; k++)
        {
            float s = Random.value + (k == _lane ? 0.8f : 0f);
            foreach (var b in All)
                if (b != null && b != this && b._objective == _objective && b._score != null && b._score.Team == team)
                    s += b._lane == k ? 6f : Mathf.Abs(b._lane - k) == 1 ? 1f : 0f;
            if (s < bs) { bs = s; best = k; }
        }
        return best;
    }

    // Near points, points that are not ours yet or are being taken from us, and not the one all friends run to.
    int PickObjective(int team, int from, int to)
    {
        int best = -1; float bs = float.MaxValue;
        for (int i = from; i < to; i++)
        {
            float s = Vector2.Distance(new Vector2(transform.position.x, transform.position.z), BattleMap.Points[i].pos) + Random.Range(0f, 45f);
            int enemies = team == 0 ? Capture.Blue[i] : Capture.Red[i];
            bool safe = Capture.Owner[i] == team && Capture.HoldOf(i, team) >= 1f && enemies == 0;
            int friends = 0;
            foreach (var b in All)
                if (b != null && b != this && b._objective == i && b._score != null && b._score.Team == team) friends++;
            s += friends * 22f;
            // a safe point needs one guard (the defenders of a sector keep two); the others go and take the next one
            if (safe && Match.Warfare) s += friends >= (team != Match.Attackers ? 2 : 1) ? 260f : 60f;
            // Capture: a held point gives no score, so only some support soldiers stay as guards; the others go and take more
            else if (safe) s += _role == Role.Support && friends == 0 ? 80f : 420f;
            else if (Capture.Owner[i] != team && Capture.Owner[i] >= 0) s -= 30f;          // the enemy's: taking it scores
            else if (Capture.Owner[i] == team && enemies > 0) s -= 25f;
            if (s < bs) { bs = s; best = i; }
        }
        return best;
    }
}
