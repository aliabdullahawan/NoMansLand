using System.Collections.Generic;
using Mirror;
using UnityEngine;

// Server-only. Keeps (humans + bots) == RoomSettings.MaxHumans while bots are on.
// A joining human removes one bot; a leaving human brings one back.
// Bots are put on the smaller team so sides stay even.
public class BotManager : MonoBehaviour
{
    public static BotManager Instance;

    [SerializeField] GameObject _botPrefab;
    [SerializeField] Transform[] _spawnPoints;
    [SerializeField] float _reconcileInterval = 1f;

    readonly List<GameObject> _bots = new List<GameObject>();
    float _next;
    int _botSeq;

    public int BotCount { get { _bots.RemoveAll(b => b == null); return _bots.Count; } }

    void Awake() { Instance = this; }

    void Update()
    {
        if (!NetworkServer.active) { _bots.Clear(); return; }
        // wait for the map (and its NavMesh) to finish loading before spawning agents
        if (NetworkServer.isLoadingScene || NetworkManager.loadingSceneAsync != null) return;
        if (Time.time < _next) return;
        _next = Time.time + _reconcileInterval;
        Reconcile();
    }

    public bool TryGetSpawn(out Vector3 pos, out Quaternion rot)
    {
        pos = default; rot = Quaternion.identity;
        if (_spawnPoints == null || _spawnPoints.Length == 0) return false;
        Transform t = _spawnPoints[Random.Range(0, _spawnPoints.Length)];
        if (t == null) return false;
        pos = Jitter(t.position); rot = t.rotation;
        return true;
    }

    // Random point within ~4 m of a spawn spot, snapped to the NavMesh, so bots never stack.
    static Vector3 Jitter(Vector3 p)
    {
        Vector2 r = Random.insideUnitCircle * 4f;
        Vector3 wanted = p + new Vector3(r.x, 0f, r.y);
        if (UnityEngine.AI.NavMesh.SamplePosition(wanted, out var hit, 3f, UnityEngine.AI.NavMesh.AllAreas))
            return hit.position + Vector3.up * 0.05f;
        return p;
    }

    public static int HumanCount()
    {
        int n = 0;
        foreach (var s in PlayerScore.All)
            if (s != null && !s.IsBot) n++;
        return n;
    }

    static void TeamSizes(out int red, out int blue)
    {
        red = 0; blue = 0;
        foreach (var s in PlayerScore.All)
        {
            if (s == null) continue;
            if (s.Team == 0) red++; else blue++;
        }
    }

    void Reconcile()
    {
        if (_botPrefab == null) return;

        // Free slots = MaxHumans - humans. BotCount < 0 means "fill all free slots".
        int free = Mathf.Max(0, RoomSettings.MaxHumans - HumanCount());
        int target = !RoomSettings.Bots ? 0
                   : RoomSettings.BotCount < 0 ? free
                   : Mathf.Min(RoomSettings.BotCount, free);

        _bots.RemoveAll(b => b == null);

        while (_bots.Count > target)
        {
            // the newest bot of the bigger side leaves, so the teams stay even
            TeamSizes(out int r, out int bl);
            int big = r >= bl ? 0 : 1, last = _bots.Count - 1;
            for (int i = _bots.Count - 1; i >= 0; i--)
            {
                var ps = _bots[i].GetComponent<PlayerScore>();
                if (ps != null && ps.Team == big) { last = i; break; }
            }
            GameObject b = _bots[last];
            _bots.RemoveAt(last);
            if (b == null) continue;
            var gone = b.GetComponent<PlayerScore>();
            if (gone != null) PlayerScore.All.Remove(gone);      // not counted any more (Destroy waits for the end of the frame)
            NetworkServer.Destroy(b);
        }

        while (_bots.Count < target)
        {
            // Team first (the smaller side), then spawn on that team's side.
            TeamSizes(out int red, out int blue);
            int team = red <= blue ? 0 : 1;

            Vector3 pos = new Vector3(0f, 1f, 8f);
            Quaternion rot = Quaternion.identity;
            if (!TeamSpawn.PickStart(null, team, true, out pos, out rot) && _spawnPoints != null && _spawnPoints.Length > 0)
            {
                Transform t = _spawnPoints[_bots.Count % _spawnPoints.Length];
                if (t != null) { pos = Jitter(t.position); rot = t.rotation; }
            }

            GameObject bot = Instantiate(_botPrefab, pos, rot);

            var brain = bot.GetComponent<BotBrain>();
            if (brain != null) brain.ApplyDifficulty(RoomSettings.BotDifficulty);

            var score = bot.GetComponent<PlayerScore>();
            if (score != null)
            {
                score.Team = team; // set before Spawn so clients get the right colour immediately
                score.DisplayName = "Bot " + (++_botSeq);
            }

            NetworkServer.Spawn(bot);

            _bots.Add(bot);
        }
    }
}
