using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Mirror;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// Plays the battle modes by itself and logs what happens ("[Battle]" lines); pictures go to Library/MansLandCmd/battle_*.png.
//  Rules: no bots, one player: capture time, score per second, deploy map, border, end and restart.
//  the others: full teams of bots, watched for a while: who holds what, the routes, the frame rate, the end.
[InitializeOnLoad]
public static partial class BattlePlayTest
{
    const string KRun = "MLBT_run", KErr = "MLBT_err";
    static IEnumerator _it; static float _wait; static double _started; static bool _keepAlive;

    [MenuItem("Tools/NoMansLand/Mans Land/Battle Test/Lobby")] static void A() => Begin("lobby");
    [MenuItem("Tools/NoMansLand/Mans Land/Battle Test/Rules")] static void B() => Begin("rules");
    [MenuItem("Tools/NoMansLand/Mans Land/Battle Test/Capture 10")] static void C() => Begin("cap10");
    [MenuItem("Tools/NoMansLand/Mans Land/Battle Test/Capture 32")] static void D() => Begin("cap32");
    [MenuItem("Tools/NoMansLand/Mans Land/Battle Test/Warfare 32")] static void E() => Begin("war32");
    [MenuItem("Tools/NoMansLand/Mans Land/Battle Test/TDM")] static void F() => Begin("tdm");
    [MenuItem("Tools/NoMansLand/Mans Land/Battle Test/DM")] static void G() => Begin("dm");

    static BattlePlayTest()
    {
        EditorApplication.update += Tick;
        Application.logMessageReceived += (msg, stack, type) =>
        {
            if (SessionState.GetString(KRun, "") == "" || !EditorApplication.isPlaying) return;
            if (type != LogType.Error && type != LogType.Exception && type != LogType.Assert) return;
            if (msg.Contains("[MCP Unity]") || msg.Contains("Licensing::") || msg.Contains("AssistantPerf")) return;
            SessionState.SetInt(KErr, SessionState.GetInt(KErr, 0) + 1);
            if (SessionState.GetInt(KErr, 0) <= 6) Debug.Log("[Battle] error: " + msg + "\n" + stack);
        };
    }

    static void Begin(string run)
    {
        if (EditorApplication.isPlaying) return;
        EditorSceneManager.OpenScene("Assets/_Project/Scenes/Boot.unity");
        SessionState.SetString(KRun, run); SessionState.SetInt(KErr, 0);
        Debug.Log("[Battle] begin " + run);
        NoMenuForTests.Set(true);
        EditorApplication.isPlaying = true;
    }

    static void Tick()
    {
        string run = SessionState.GetString(KRun, "");
        if (run == "" || !EditorApplication.isPlaying || EditorApplication.isPaused) { _it = null; return; }
        PlayerMotor.TestNoInput = true;
        Application.runInBackground = true;
        EditorApplication.QueuePlayerLoopUpdate();        // keeps playing while the editor window is covered
        if (_it == null) { _it = Script(run); _wait = Time.time + 5f; _started = EditorApplication.timeSinceStartup; _keepAlive = false; }
        if (_keepAlive && NetworkServer.active && Me != null) { var h = Me.GetComponent<Health>(); if (!h.IsDead) h.Current = h.Max; }
        if (Time.time < _wait) return;
        bool more = false;
        try { more = _it.MoveNext(); } catch (System.Exception e) { Debug.LogException(e); }
        if (more && EditorApplication.timeSinceStartup - _started < 560) { _wait = Time.time + (_it.Current is float f ? f : 0f); return; }
        Debug.Log($"[Battle] end {run}, errors={SessionState.GetInt(KErr, 0)}");
        SessionState.SetString(KRun, ""); _it = null;
        EditorApplication.isPlaying = false;
    }

    static NetworkIdentity Me => NetworkClient.active ? NetworkClient.localPlayer : null;
    static void Log(string s) => Debug.Log("[Battle] " + s);
    static void Shot(string n) => ScreenCapture.CaptureScreenshot("Library/MansLandCmd/battle_" + n + ".png");
    static void Put(Vector3 p, float yaw = 0f) => Me.GetComponent<PlayerMotor>().ServerTeleport(p + Vector3.up * 0.2f, Quaternion.Euler(0f, yaw, 0f));

    static void Host(string mode, int players, string sector, int score, int kills, int minutes, bool bots)
    {
        RoomSettings.MapIndex = 0; RoomSettings.Mode = mode; RoomSettings.MaxHumans = players; RoomSettings.Sector = sector;
        RoomSettings.ScoreLimit = score; RoomSettings.KillLimit = kills; RoomSettings.TimeLimit = minutes; RoomSettings.Bots = bots;
        RoomSettings.Normalize();
        NetworkManager.singleton.onlineScene = RoomSettings.MapScenes[0];
        TransportSelector.EnableKcp(TransportSelector.FreePort(7900), "localhost");
        NetworkManager.singleton.StartHost();
        Log($"host {RoomSettings.Mode}, {RoomSettings.MaxHumans} players, {RoomSettings.Sector}, {RoomSettings.RulesText()}, max connections {NetworkManager.singleton.maxConnections}");
    }

    static string State()
    {
        Match.ActivePoints(out int from, out int to);
        string pts = "";
        if (Match.HasPoints) for (int i = from; i < to; i++) pts += $" {Match.Letter(i)}:{Capture.Hold[i] * 100f:0}({(Capture.Owner[i] < 0 ? "-" : Capture.Owner[i] == 0 ? "R" : "B")} {Capture.Red[i]}v{Capture.Blue[i]})";
        return $"t {Match.Elapsed:0} left {(Match.Timed ? Match.Remaining.ToString("0") : "none")} score {Match.Score[0]}:{Match.Score[1]} stage {Match.Stage + 1}{pts}";
    }

    static string Routes()
    {
        var bots = Object.FindObjectsByType<BotBrain>();
        var groups = bots.Where(b => b.Objective >= 0 && b.Lane >= 0).GroupBy(b => (b.GetComponent<PlayerScore>().Team, b.Objective));
        return bots.Length + " bots; " + string.Join(", ", groups.OrderBy(g => g.Key).Select(g => $"{(g.Key.Team == 0 ? "RED" : "BLUE")}->{Match.Letter(g.Key.Objective)}: {g.Count()} on lanes {string.Join("/", g.Select(b => b.Lane).OrderBy(l => l))}"));
    }

    static IEnumerator Joined()
    {
        for (int i = 0; i < 200 && Me == null; i++) yield return 0.25f;
        for (int i = 0; i < 200 && Object.FindAnyObjectByType<MatchManager>() != null && MatchManager.Instance == null; i++) yield return 0.25f;
    }

    static IEnumerator Script(string run)
    {
        if (run == "lobby") { var l = Lobby(); while (l.MoveNext()) yield return l.Current; yield break; }
        switch (run)
        {
            case "rules": Host("Capture", 10, "Oasis", 1000, 50, 5, false); break;
            case "cap10": Host("Capture", 10, "Oasis", 1500, 50, 10, true); break;
            case "cap32": Host("Capture", 32, "Oasis", 3500, 50, 0, true); break;      // must turn into Full Map
            case "war32": Host("Warfare", 32, "Full Map", 1000, 50, 0, true); break;
            case "tdm": Host("TDM", 20, "Old Town", 1000, 25, 5, true); break;
            case "dm": Host("DM", 16, "Random", 1000, 25, 5, true); break;
            case "look": Host("Capture", 32, "Full Map", 3500, 50, 0, false); break;
            case "size": Host("Capture", 32, "Full Map", 3500, 50, 0, true); break;
            case "bots": Host("TDM", 20, "Old Town", 1000, 100, 0, true); break;
            case "marks": Host("TDM", 10, "Old Town", 1000, 100, 0, true); break;
        }
        var j = Joined(); while (j.MoveNext()) yield return j.Current;
        yield return 6f;
        Log($"map {MapSector.Active} border {BattleZone.Active}; players {PlayerScore.All.Count} (red {PlayerScore.All.Count(p => p.Team == 0)}, blue {PlayerScore.All.Count(p => p.Team == 1)}); me at {Me.transform.position:F0}; HUD: {BattleHUD.TopText}");
        Shot(run + "_start");
        yield return 1f;
        var s = run == "rules" ? Rules() : run == "look" ? Look() : run == "size" ? Size() : run == "marks" ? Marks() : run == "bots" ? Bots() : Watch(run);
        while (s.MoveNext()) yield return s.Current;
    }

    static IEnumerator Rules()
    {
        var ps = Me.GetComponent<PlayerScore>(); var hp = Me.GetComponent<Health>();
        int me = ps.Team, sgn = me == 0 ? 1 : -1;
        Match.ActivePoints(out int from, out int to);
        Log("active points " + from + ".." + (to - 1) + ", my team " + me);
        Log($"speed 1v0 {Capture.Speed(1, 0):0.00} 4v3 {Capture.Speed(4, 3):0.00} 4v2 {Capture.Speed(4, 2):0.00} 4v1 {Capture.Speed(4, 1):0.00} 3v3 {Capture.Speed(3, 3):0.00}");
        // an empty point: 30 s
        BattleMap.Reachable(from + 1, BattleMap.PointSpots(from + 1)[0], 0.5f, out Vector3 inB);
        Put(inB); yield return 0.5f;
        float t0 = Time.time; int s0 = Match.Score[me];
        while (Capture.HoldOf(from + 1, me) < 0.5f && Time.time < t0 + 40f) yield return 0.1f;
        Log($"half captured after {Time.time - t0:0.0} s, score +{Match.Score[me] - s0}; panel: {BattleHUD.PanelText}"); Shot("rules_capturing");
        while (Capture.HoldOf(from + 1, me) < 1f && Time.time < t0 + 40f) yield return 0.1f;
        Log($"captured after {Time.time - t0:0.0} s, owner {Capture.Owner[from + 1]}, score +{Match.Score[me] - s0}; news '{MatchHUD.News}'");
        yield return 1f;
        Log("panel: " + BattleHUD.PanelText); Shot("rules_secured");
        // holding gives nothing: the score must stand still
        Put(BattleMap.PointSpots(from + 1)[0]); yield return 0.5f;
        s0 = Match.Score[me]; t0 = Time.time; yield return 10f;
        Log($"holding one captured point (expected +0): +{Match.Score[me] - s0} in {Time.time - t0:0.0} s; point now {Capture.HoldOf(from + 1, me):0.00}"); Shot("rules_outside");
        // an enemy point: 30 s to take away + 30 s to capture
        Capture.Hold[from + 2] = -sgn; Capture.Owner[from + 2] = 1 - me;
        BattleMap.Reachable(from + 2, BattleMap.PointSpots(from + 2)[0], 0.5f, out Vector3 inC);
        Put(inC); t0 = Time.time; yield return 5f;
        Log("enemy point: " + BattleHUD.PanelText); Shot("rules_enemy");
        while (Capture.HoldOf(from + 2, 1 - me) > 0f && Time.time < t0 + 80f) yield return 0.1f;
        Log($"enemy point empty after {Time.time - t0:0.0} s, owner {Capture.Owner[from + 2]}");
        while (Capture.HoldOf(from + 2, me) < 1f && Time.time < t0 + 80f) yield return 0.1f;
        Log($"enemy point captured after {Time.time - t0:0.0} s, owner {Capture.Owner[from + 2]}");
        // die: the map, then deploy at a held point and at the spawn zone
        for (int k = 0; k < 3; k++)
        {
            hp.ServerTakeDamage(500f, null); yield return 4f;
            var menu = Me.GetComponent<DeployMenu>();
            Log($"dead {hp.IsDead}, map open {DeployMenu.IsOpen}; can deploy: {string.Join(" ", Enumerable.Range(from, to - from).Where(i => Capture.CanDeploy(i, me)).Select(Match.Letter))}");
            int pick = k == 0 ? from + 1 : k == 1 ? -1 : from;     // the last one is not ours: must fall back
            menu.TestPick(pick); yield return 0.4f; Shot("rules_deploy" + k); yield return 0.6f;
            menu.TestDeploy(pick); yield return 1.5f;
            var pt = BattleMap.Points[Mathf.Max(from, pick)];
            float d = Vector2.Distance(new Vector2(Me.transform.position.x, Me.transform.position.z), pt.pos) - pt.radius;
            int bs = Match.BaseOf(me);
            Log($"deployed pick {pick}: dead {hp.IsDead}, {d:0.0} m outside the circle, in SP{bs + 1} {BattleMap.SpawnBox[bs].Contains(new Vector2(Me.transform.position.x, Me.transform.position.z))}, map open {DeployMenu.IsOpen}");
            yield return 5f;
        }
        // the border: run at it in eight directions
        var motor = Me.GetComponent<PlayerMotor>(); var cc = Me.GetComponent<CharacterController>();
        int outside = 0;
        for (int a = 0; a < 8; a++)
        {
            Put(BattleMap.Center(from + 1) + Vector3.up); yield return 0.2f;
            Vector3 dir = Quaternion.Euler(0f, a * 45f, 0f) * Vector3.forward;
            for (int k = 0; k < 500; k++) { if (cc != null && cc.enabled) cc.Move(dir * 0.5f + Vector3.up * 0.15f); }
            yield return 0.3f;
            bool inside = BattleZone.Inside(Me.transform.position, 0f);
            if (!inside) outside++;
            Log($"border {a * 45}: stopped at {Me.transform.position:F0}, inside {inside}, distance {BattleZone.Distance(Me.transform.position):0.0}");
            if (BattleZone.Distance(Me.transform.position) < 3f) { Put(Me.transform.position, a * 45f); yield return 0.5f; Shot("rules_border" + a); yield return 0.3f; }
        }
        Log("border: " + outside + " of 8 got out");
        // the end and a new match
        MatchManager.Instance.TestScore(me == 0 ? 999 : 500, me == 0 ? 500 : 999); yield return 3f;
        Log($"over {Match.Over} winner {Match.Winner}; {State()}"); Shot("rules_end"); yield return 1f;
        MatchManager.Instance.ServerRestart(); yield return 3f;
        Log($"restarted: over {Match.Over}; {State()}");
        // time runs out
        yield return 1f;
    }

    static IEnumerator Watch(string run)
    {
        _keepAlive = true;
        if (Match.HasPoints)
        {
            Log(Routes());
            Match.ActivePoints(out int from, out int to);
            Put(BattleMap.PointSpots(from)[0], 0f);
        }
        if (BattleZone.Active)
        {
            // the border seen from the ground, nine metres before it
            Vector3 best = Me.transform.position; float bd = 99f;
            foreach (var q in BattleMap.SectorSpots(Mathf.Max(0, MapSector.Active))) { float d = Mathf.Abs(BattleZone.Distance(q) - 9f); if (d < bd) { bd = d; best = q; } }
            float yaw = 0f, near = 99f;
            for (int a = 0; a < 360; a += 15) { float d = BattleZone.Distance(best + Quaternion.Euler(0f, a, 0f) * Vector3.forward * 7f); if (d < near) { near = d; yaw = a; } }
            Put(best, yaw); yield return 1f; Log($"border shot from {Me.transform.position:F0} yaw {yaw} camera {Camera.main.transform.eulerAngles.y:0} distance {BattleZone.Distance(Me.transform.position):0.0}"); Shot(run + "_border"); yield return 0.5f;
            if (Match.HasPoints) { Match.ActivePoints(out int pf, out _); Put(BattleMap.PointSpots(pf)[0]); }
        }
        int f0 = Time.frameCount; float t0 = Time.realtimeSinceStartup;
        int rounds = run == "cap32" || run == "war32" ? 8 : 6;
        for (int r = 0; r < rounds; r++)
        {
            for (int q = 0; q < 15; q++) { yield return 1f; BotSample(); }
            float dt = Time.realtimeSinceStartup - t0;
            Log($"{State()} | fps {(Time.frameCount - f0) / dt:0} | feed ok; kills {PlayerScore.All.Sum(p => p.Kills)}");
            f0 = Time.frameCount; t0 = Time.realtimeSinceStartup;
            if (Match.HasPoints) Log(Routes());
            if (r == 2) Shot(run + "_mid");
            if (r == 1 || r == 4) foreach (var b in Object.FindObjectsByType<BotBrain>().Take(10)) Log("   " + (b.GetComponent<PlayerScore>().Team == 0 ? "RED " : "BLUE ") + (b.Objective >= 0 ? Match.Letter(b.Objective) : "-") + " " + b.Info);
            if (BattleZone.Active) { int o = PlayerScore.All.Count(p => p != null && !p.Dead && !BattleZone.Inside(p.transform.position, -1f)); if (o > 0) Log(o + " players outside the border"); }
        }
        Log(BotReport());
        if (Match.HasPoints)
        {
            _keepAlive = false;
            var hp = Me.GetComponent<Health>();
            hp.ServerTakeDamage(500f, null); yield return 4f;
            Shot(run + "_deploy"); yield return 1f;
            for (int i = 0; i < 7; i++)         // every spawn zone
            {
                int team = Me.GetComponent<PlayerScore>().Team;
                if (!hp.IsDead) { hp.ServerTakeDamage(500f, null); yield return 4f; }
                Me.GetComponent<DeployMenu>().TestPick(Match.BasePick + i); yield return 0.2f; if (i == 4) { Shot(run + "_deploy_sp5"); yield return 0.3f; }
                Me.GetComponent<DeployMenu>().TestDeploy(Match.BasePick + i); yield return 1.5f;
                int at = System.Array.FindIndex(BattleMap.SpawnBox, b => b.Contains(new Vector2(Me.transform.position.x, Me.transform.position.z)));
                Log($"pick SP{i + 1}: open {Match.BaseOpen(i, team)}, landed in SP{at + 1}, dead {hp.IsDead}");
            }
            hp.ServerTakeDamage(500f, null); yield return 4f;
            Me.GetComponent<DeployMenu>().TestDeploy(-1); yield return 2f;
            Log($"deployed at {Me.transform.position:F0}, SP{Match.BaseOf(Me.GetComponent<PlayerScore>().Team) + 1}"); _keepAlive = true;
        }
        if (run == "tdm" || run == "dm")
        {
            // where we come back: many places, no enemy near, nobody looking
            _keepAlive = false; var hp = Me.GetComponent<Health>(); var mine = Me.GetComponent<PlayerScore>(); var seen = new List<Vector3>();
            for (int i = 0; i < 8 && !Match.Over; i++)
            {
                hp.ServerTakeDamage(500f, null);
                for (int k = 0; k < 60 && hp.IsDead; k++) yield return 0.1f;
                Vector3 p = Me.transform.position;
                float foe = PlayerScore.All.Where(q => q != null && !q.Dead && Match.Enemies(mine, q)).Select(q => Vector3.Distance(q.transform.position, p)).DefaultIfEmpty(999f).Min();
                Log($"respawn {i + 1} at {p:F0}, nearest enemy {foe:0} m, {(seen.Count == 0 ? 0f : seen.Min(q => Vector3.Distance(q, p))):0} m from the last ones");
                seen.Add(p); yield return 1f;
            }
            _keepAlive = true;
        }
        if (run == "war32")
        {
            for (int k = Match.Stage; k < 6 && !Match.Over; k++)
            {
                MatchManager.Instance.TestTakeSector(); yield return 6f;
                Log($"after sector {k + 1}: over {Match.Over}, {State()}, news '{MatchHUD.News}', bases red SP{Match.BaseOf(0) + 1} blue SP{Match.BaseOf(1) + 1}; top: {BattleHUD.TopText}");
                if (k == 1) Shot("war32_next");
                yield return 12f;
                Log(Routes());
            }
            yield return 2f; Shot("war32_end"); yield return 1f;
            MatchManager.Instance.ServerRestart(); yield return 8f;
            Log($"restarted: {State()}; players {PlayerScore.All.Count}");
            Match.Remaining = 2; yield return 4f;      // the time of this sector is over
            Shot("war32_lost"); yield return 1f;
        }
        else if (run == "cap10" || run == "cap32") { MatchManager.Instance.TestScore(100, Match.Limit - 3); yield return 6f; }
        else
        {
            if (run == "dm")
            {
                var mine = Me.GetComponent<PlayerScore>(); mine.Kills = Match.Limit - 1;
                MatchManager.Instance.ServerRegisterKill(Me, PlayerScore.All.First(p => p != mine).netIdentity);
            }
            if (run == "tdm") MatchManager.Instance.TestScore(Match.Limit - 1, 3);
            for (int k = 0; k < 60 && !Match.Over; k++) yield return 1f;
        }
        Log($"over {Match.Over} winner {Match.Winner} '{Match.WinnerName}' {State()}; top: {BattleHUD.TopText}");
        {
            string cs = "";
            foreach (var c in Object.FindObjectsByType<Canvas>(FindObjectsInactive.Exclude))
                if (c.isRootCanvas && c.enabled && c.renderMode == RenderMode.ScreenSpaceOverlay) cs += c.name + "(" + c.sortingOrder + ") ";
            Log("board " + ScoreBoard.Shown + ", minimap " + MiniMap.Shown + ", canvases on: " + cs);
        }
        Shot(run + "_end"); yield return 1f;
    }

    static IEnumerator Lobby()
    {
        for (int m = 0; m < 4; m++)
        {
            RoomSettings.MapIndex = 0; RoomSettings.Mode = RoomSettings.ModeNames[m]; RoomSettings.Normalize();
            yield return 0.5f; Shot("lobby_" + m); yield return 0.5f;
            Log("lobby " + RoomSettings.Mode + ": " + RoomSettings.MaxHumans + " " + RoomSettings.Sector + " " + RoomSettings.RulesText());
        }
    }
}
