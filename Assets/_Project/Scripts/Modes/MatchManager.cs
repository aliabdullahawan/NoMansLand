using Mirror;
using UnityEngine;
using UnityEngine.SceneManagement;

public struct MatchStateMsg : NetworkMessage
{
    public byte mode;        // MatchMode
    public sbyte sector;     // MapSector.Active
    public byte stage;       // Match.Stage (Warfare)
    public bool timed;
    public double remaining, elapsed;
    public bool over;
    public int winner;
    public string winnerName;
    public int team0, team1, limit;
    public string feed;
    public int feedSeq;
    public bool feedEvent;   // a point or sector changed hands (shown big), not a kill
    public int tod;          // TimeOfDayApplier.Current
    public int fog;          // Weather.FogLevel (0..100)
    public byte phase;       // Match.Phase
    public float phaseLeft;  // Match.PhaseLeft
}

// To the one who made a kill: where the body fell (a cross on their mini-map and map while the body lies there).
public struct KillMarkMsg : NetworkMessage { public uint victim; public Vector3 pos; }

// The capture points, four times a second: hold 0..200 (100 = empty), owner 0 = nobody / 1 = RED / 2 = BLUE, and how
// many of each team stand inside.
public struct CaptureMsg : NetworkMessage { public byte[] hold, owner, red, blue; }

// The referee (server only): time, score, capture points, sectors, winner. See Match / Capture for what clients see.
//   TDM / DM : first team / player to reach the kill limit (or the best one when the time is up).
//   Capture  : +1 for a kill, +1 for every second of capturing (a captured point gives nothing more); first to the
//              score limit (or the best when the time is up).
//   Warfare  : RED takes the six sectors one after the other. It must own every point of the sector at the same
//              time within its minutes (Match.SectorMinutes); then the clock starts again in the next sector.
//              Time up = RED lost.
public class MatchManager : MonoBehaviour
{
    public static MatchManager Instance;

    public string KillFeed = "";
    public bool MatchOver => Match.Over;

    readonly float[] _score = new float[2];
    float _nextBroadcast, _nextPoints;
    int _feedSeq;
    bool _feedEvent;
    readonly byte[] _hold = new byte[Capture.Count], _owner = new byte[Capture.Count], _red = new byte[Capture.Count], _blue = new byte[Capture.Count];

    void Awake() { Instance = this; }

    void OnEnable() { SceneManager.sceneLoaded += OnSceneLoaded; }
    void OnDisable() { SceneManager.sceneLoaded -= OnSceneLoaded; }

    void OnSceneLoaded(Scene s, LoadSceneMode mode)
    {
        if (!NetworkServer.active) return;
        RoomSettings.Normalize();
        Match.Mode = Match.ModeFromName(RoomSettings.Mode);
        Match.Stage = 0;
        Match.Over = false; Match.Winner = -1; Match.WinnerName = "";
        Match.Elapsed = 0;
        Match.Limit = Match.Warfare ? 0 : Match.Mode == MatchMode.Capture ? RoomSettings.ScoreLimit : RoomSettings.KillLimit;
        Match.Timed = Match.Warfare || RoomSettings.TimeLimit > 0;
        Match.Remaining = Match.Warfare ? Match.SectorTime(0) : RoomSettings.TimeLimit * 60;
        _score[0] = _score[1] = 0f;
        Match.Score[0] = Match.Score[1] = 0;
        Capture.Clear();
        // warm-up, flyover and count only in real games (play tests that host a match by themselves start at once)
        bool intro = MenuFlow.On && MenuFlow.IsMap(s.path);
        Match.Phase = intro ? Match.WarmUp : Match.Playing;
        Match.PhaseLeft = intro ? Match.WarmUpTime : 0f;

        BattleMap.Prepare();
        MapSector.SetActive(BattleMap.Available ? MapSector.FromName(RoomSettings.Sector) : -1);
        TimeOfDayApplier.Set(TimeOfDayApplier.FromName(RoomSettings.TimeOfDay));
        Weather.FogLevel = Mathf.Clamp(RoomSettings.Fog, 0, 100);
        KillFeed = "";
        _feedSeq++;
        Broadcast();
        if (BattleMap.Available)
            Debug.Log($"[Match] {Match.Mode}, {(MapSector.Active < 0 ? "full map" : "sector " + (MapSector.Active + 1) + " " + MapSector.Names[MapSector.Active])}, {RoomSettings.MaxHumans} players, limit {Match.Limit}, time {(Match.Timed ? Match.Remaining + " s" : "none")}");
    }

    void Update()
    {
        if (!NetworkServer.active) return;

        if (!Match.Live && !Match.Over)
        {
            Match.PhaseLeft -= Time.deltaTime;
            if (Match.PhaseLeft <= 0f) NextPhase();
        }
        else if (!Match.Over)
        {
            Match.Elapsed += Time.deltaTime;
            if (Match.HasPoints) UpdatePoints(Time.deltaTime);
            if (Match.Timed && !Match.Over)
            {
                Match.Remaining -= Time.deltaTime;
                if (Match.Remaining <= 0) { Match.Remaining = 0; TimeUp(); }
            }
            Match.Score[0] = Mathf.FloorToInt(_score[0] + 0.001f);
            Match.Score[1] = Mathf.FloorToInt(_score[1] + 0.001f);
            if (Match.Mode == MatchMode.Capture || Match.Mode == MatchMode.TDM) CheckLimit();
        }

        if (Match.HasPoints && Time.time >= _nextPoints) { _nextPoints = Time.time + 0.25f; SendPoints(); }
        if (Time.time >= _nextBroadcast)
        {
            _nextBroadcast = Time.time + 1f;
            Broadcast();
        }
    }

    // warm-up -> flyover (everybody back to the start) -> 3-2-1 -> the match
    void NextPhase()
    {
        Match.Phase++;
        if (Match.Phase == Match.Flyover && !BattleMap.Available) Match.Phase = Match.Count;      // no map for the flyover
        if (Match.Phase == Match.Flyover || (Match.Phase == Match.Count && !BattleMap.Available))
        {
            // the warm-up is over: every soldier back to the team's start, full health and ammo, no score
            foreach (var p in PlayerScore.All)
            {
                if (p == null) continue;
                var h = p.GetComponent<Health>();
                if (h != null) h.ServerStartOver();
                p.Kills = 0; p.Deaths = 0; p.Assists = p.Headshots = p.Points = 0;
            }
            _score[0] = _score[1] = 0f; Match.Score[0] = Match.Score[1] = 0;
            Capture.Clear();
        }
        Match.PhaseLeft = Match.Phase == Match.Flyover ? Match.FlyoverTime : Match.Phase == Match.Count ? Match.CountTime : 0f;
        Debug.Log("[Match] phase " + Match.PhaseName);
        Broadcast();
    }

    // ------------------------------------------------------------------ capture points
    void UpdatePoints(float dt)
    {
        Match.ActivePoints(out int from, out int to);
        for (int i = from; i < to; i++) { Capture.Red[i] = Capture.Blue[i] = 0; }
        foreach (var p in PlayerScore.All)
        {
            if (p == null || p.Dead) continue;
            int i = Capture.At(p.transform.position);
            if (i < 0) continue;
            if (p.Team == 0) Capture.Red[i]++; else Capture.Blue[i]++;
        }
        bool all = true;
        for (int i = from; i < to; i++)
        {
            int before = Capture.Owner[i];
            Capture.Step(i, dt, _score);
            int now = Capture.Owner[i];
            if (now != before)
            {
                if (now >= 0)       // everyone of that team standing in the circle helped take it
                    foreach (var p in PlayerScore.All)
                        if (p != null && !p.Dead && p.Team == now && Capture.At(p.transform.position) == i) p.Points += PlayerScore.CapturePoints;
                if (now >= 0) Say(TeamName(now) + " captured " + Match.Letter(i));
                else Say(TeamName(before) + " lost " + Match.Letter(i));
                _nextPoints = 0f;
            }
            if (now != Match.Attackers) all = false;
        }
        if (Match.Warfare && all && to > from) NextSector();
    }

    void NextSector()
    {
        if (Match.Stage >= 5) { End(Match.Attackers); return; }
        Say("SECTOR " + (Match.Stage + 1) + " TAKEN  -  " + TeamName(Match.Attackers) + " moves on to " + MapSector.Names[Match.Stage + 1] +
            ", " + Match.SectorMinutes[Match.Stage + 1] + " minutes");
        Match.Stage++;
        Match.Remaining = Match.SectorTime(Match.Stage);
        BattleZone.Apply();
        Broadcast();
        SendPoints();
    }

    /// <summary>Tests: the attackers own every point of this sector at once.</summary>
    public void TestTakeSector()
    {
        Match.ActivePoints(out int from, out int to);
        for (int i = from; i < to; i++) { Capture.Hold[i] = 1f; Capture.Owner[i] = Match.Attackers; }
    }
    /// <summary>Tests: move the scores.</summary>
    public void TestScore(int red, int blue) { _score[0] = red; _score[1] = blue; }

    void SendPoints()
    {
        for (int i = 0; i < Capture.Count; i++)
        {
            _hold[i] = (byte)Mathf.RoundToInt(Mathf.Clamp(Capture.Hold[i] * 100f + 100f, 0f, 200f));
            _owner[i] = (byte)(Capture.Owner[i] + 1);
            _red[i] = (byte)Mathf.Min(255, Capture.Red[i]);
            _blue[i] = (byte)Mathf.Min(255, Capture.Blue[i]);
        }
        NetworkServer.SendToAll(new CaptureMsg { hold = _hold, owner = _owner, red = _red, blue = _blue });
    }

    // ------------------------------------------------------------------ the end
    void CheckLimit()
    {
        if (Match.Limit <= 0) return;
        bool r = Match.Score[0] >= Match.Limit, b = Match.Score[1] >= Match.Limit;
        if (r || b) End(r && b ? Better() : r ? 0 : 1);
    }

    int Better() => Match.Score[0] == Match.Score[1] ? -1 : Match.Score[0] > Match.Score[1] ? 0 : 1;

    void TimeUp()
    {
        if (Match.Warfare) { End(1 - Match.Attackers); return; }
        if (!Match.FFA) { End(Better()); return; }
        PlayerScore best = null; bool tie = false;
        foreach (var p in PlayerScore.All)
        {
            if (p == null) continue;
            if (best == null || p.Kills > best.Kills) { best = p; tie = false; }
            else if (p.Kills == best.Kills) tie = true;
        }
        EndFFA(tie ? null : best);
    }

    void EndFFA(PlayerScore who)
    {
        Match.WinnerName = who != null ? who.DisplayName : "";
        End(-1);
    }

    void End(int winner)
    {
        if (Match.Over) return;
        Match.Over = true;
        Match.Winner = winner;
        Debug.Log($"[Match] over: {(Match.FFA ? "winner '" + Match.WinnerName + "'" : winner < 0 ? "draw" : TeamName(winner) + " wins")}, score {Match.Score[0]} : {Match.Score[1]}, {Match.Elapsed:0} s");
        Broadcast();
    }

    static string TeamName(int t) => t == 0 ? "RED" : "BLUE";

    void Say(string line, bool big = true)
    {
        KillFeed = line;
        _feedEvent = big;
        _feedSeq++;
        Broadcast();
    }

    void Broadcast()
    {
        _nextBroadcast = Time.time + 1f;
        NetworkServer.SendToAll(new MatchStateMsg
        {
            mode = (byte)Match.Mode,
            sector = (sbyte)MapSector.Active,
            stage = (byte)Match.Stage,
            timed = Match.Timed,
            remaining = Match.Remaining,
            elapsed = Match.Elapsed,
            over = Match.Over,
            winner = Match.Winner,
            winnerName = Match.WinnerName ?? "",
            team0 = Match.Score[0],
            team1 = Match.Score[1],
            limit = Match.Limit,
            feed = KillFeed,
            feedSeq = _feedSeq,
            feedEvent = _feedEvent,
            tod = TimeOfDayApplier.Current,
            fog = Weather.FogLevel,
            phase = (byte)Match.Phase,
            phaseLeft = Match.PhaseLeft
        });
    }

    public void ServerRegisterKill(NetworkIdentity killer, NetworkIdentity victim, bool headshot = false,
                                   System.Collections.Generic.List<NetworkIdentity> helpers = null)
    {
        if (!NetworkServer.active) return;

        var vs = victim != null ? victim.GetComponent<PlayerScore>() : null;
        if (vs != null) vs.Deaths++;

        string kname = "World";
        var ks = killer != null ? killer.GetComponent<PlayerScore>() : null;
        if (ks != null)
        {
            kname = ks.DisplayName;
            // your own grenade is not a kill, and the training dummy is no player: no score for either
            if (Match.Enemies(ks, vs))
            {
                ks.Kills++;
                if (!ks.IsBot && ks.connectionToClient != null && vs != null)
                    ks.connectionToClient.Send(new KillMarkMsg { victim = vs.netId, pos = vs.transform.position });
                ks.Points += PlayerScore.KillPoints;
                if (headshot) { ks.Headshots++; ks.Points += PlayerScore.HeadPoints; }
                if (!Match.Over && Match.Live && !Match.FFA) _score[ks.Team]++;
                if (!Match.Over && Match.FFA && Match.Limit > 0 && ks.Kills >= Match.Limit) EndFFA(ks);
            }
        }
        if (helpers != null && vs != null)
            foreach (var h in helpers)
            {
                var hs = h != null ? h.GetComponent<PlayerScore>() : null;
                if (hs == null || hs == ks || !Match.Enemies(hs, vs)) continue;
                hs.Assists++; hs.Points += PlayerScore.AssistPoints;
            }
        Say(kname + "  >  " + (vs != null ? vs.DisplayName : "Dummy"), false);
    }

    public void ServerRestart()
    {
        if (!NetworkServer.active) return;
        var nm = NetworkManager.singleton;
        if (nm == null) return;
        nm.ServerChangeScene(nm.onlineScene);
    }
}
