using Mirror;
using UnityEngine;

// Receives the match state from the server (Match / Capture) and shows the kill feed and the scoreboard (hold Tab).
// The score, the clock and the capture points on top of the screen are drawn by BattleHUD.
public class MatchHUD : MonoBehaviour
{
    bool _showBoard, _registered;
    int _lastSeq = -1;
    struct Line { public string text; public float until; }
    readonly System.Collections.Generic.List<Line> _feed = new System.Collections.Generic.List<Line>();
    /// <summary>Settings > Game: kill feed lines.</summary>
    public static bool ShowFeed = true;
    GUIStyle _line;

    /// <summary>The last point / sector news ("RED captured B") and when it came.</summary>
    public static string News = "";
    public static float NewsAt = -99f;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Boot()
    {
        var go = new GameObject("MatchHUD");
        DontDestroyOnLoad(go);
        go.AddComponent<MatchHUD>();
    }

    // Mirror clears client handlers on every disconnect (NetworkClient.Shutdown),
    // so re-register each time a new client session starts, not once in OnEnable.
    void Update()
    {
        if (NetworkClient.active && !_registered)
        {
            NetworkClient.ReplaceHandler<MatchStateMsg>(OnState, false);
            NetworkClient.ReplaceHandler<CaptureMsg>(OnPoints, false);
            _registered = true;
            _lastSeq = -1; _feed.Clear(); News = "";
            if (!NetworkServer.active) { Match.Over = false; Capture.Clear(); Match.Phase = Match.Playing; Match.PhaseLeft = 0f; }
        }
        else if (!NetworkClient.active) _registered = false;
    }

    void OnState(MatchStateMsg msg)
    {
        if (!NetworkServer.active)
        {
            Match.Mode = (MatchMode)msg.mode;
            Match.Stage = msg.stage;
            Match.Timed = msg.timed;
            Match.Remaining = msg.remaining; Match.Elapsed = msg.elapsed;
            Match.Over = msg.over; Match.Winner = msg.winner; Match.WinnerName = msg.winnerName;
            Match.Score[0] = msg.team0; Match.Score[1] = msg.team1; Match.Limit = msg.limit;
            MapSector.SetActive(msg.sector);        // also moves the border when the front moved
            TimeOfDayApplier.Set(msg.tod);
            Weather.FogLevel = msg.fog;
            Match.Phase = msg.phase; Match.PhaseLeft = msg.phaseLeft;
        }
        if (msg.feedSeq == _lastSeq) return;
        _lastSeq = msg.feedSeq;
        if (string.IsNullOrEmpty(msg.feed)) return;
        if (msg.feedEvent) { News = msg.feed; NewsAt = Time.time; }
        _feed.Add(new Line { text = msg.feed, until = Time.time + 6f });
        if (_feed.Count > 5) _feed.RemoveAt(0);
    }

    void OnPoints(CaptureMsg msg)
    {
        if (NetworkServer.active || msg.hold == null || msg.hold.Length != Capture.Count) return;
        for (int i = 0; i < Capture.Count; i++)
        {
            Capture.Hold[i] = (msg.hold[i] - 100) / 100f;
            Capture.Owner[i] = msg.owner[i] - 1;
            Capture.Red[i] = msg.red[i];
            Capture.Blue[i] = msg.blue[i];
        }
    }

    void OnGUI()
    {
        if (MenuRoot.Covers) return;     // a menu screen (loading, waiting room, pause) is on top
        if (!NetworkClient.isConnected) return; // nothing to show in the menu

        if (Event.current.type == EventType.KeyDown && Event.current.keyCode == KeyCode.Tab) _showBoard = true;
        if (Event.current.type == EventType.KeyUp && Event.current.keyCode == KeyCode.Tab) _showBoard = false;

        if (Match.Over && NetworkServer.active && Event.current.type == EventType.KeyDown && Event.current.keyCode == KeyCode.R)
        {
            if (MatchManager.Instance != null) MatchManager.Instance.ServerRestart();
            Event.current.Use();
        }

        // the last kills, top right under the corner line
        if (_line == null) _line = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleRight, fontStyle = FontStyle.Bold };
        _line.fontSize = Mathf.Max(12, Screen.height / 68);
        if (Event.current.type == EventType.Repaint) _feed.RemoveAll(l => Time.time > l.until);
        float lh = _line.fontSize * 1.5f, y = Screen.height * 0.05f;
        if (MiniMap.Shown) y = (MiniMap.Margin + MiniMap.Size + 12f) * Screen.height / 1080f;      // under the mini-map
        foreach (var l in _feed)
        {
            if (!ShowFeed) break;
            var r = new Rect(Screen.width - 620f, y, 605f, lh);
            float a = Mathf.Clamp01(l.until - Time.time);
            GUI.color = new Color(0f, 0f, 0f, a * 0.8f); GUI.Label(new Rect(r.x + 1.5f, r.y + 1.5f, r.width, r.height), l.text, _line);
            GUI.color = new Color(1f, 1f, 1f, a); GUI.Label(r, l.text, _line);
            y += lh;
        }
        GUI.color = Color.white;

        if (DeployMenu.IsOpen) return;
        bool board = _showBoard || TouchInput.BoardHeld;           // Tab, or the SCORE touch button held
        if (board || Match.Over) DrawBoard(true);
    }

    // Two columns, RED | BLUE, with every player and bot. Header shows head counts.
    void DrawBoard(bool full)
    {
        var red = new System.Collections.Generic.List<PlayerScore>();
        var blue = new System.Collections.Generic.List<PlayerScore>();
        var all = new System.Collections.Generic.List<PlayerScore>();
        foreach (var s in PlayerScore.All) if (s != null) all.Add(s);
        if (Match.FFA)          // no teams: one ranking over two columns
        {
            all.Sort((a, b) => b.Kills != a.Kills ? b.Kills - a.Kills : string.CompareOrdinal(a.DisplayName, b.DisplayName));
            for (int i = 0; i < all.Count; i++) (i < (all.Count + 1) / 2 ? red : blue).Add(all[i]);
        }
        else foreach (var s in all) (s.Team == 0 ? red : blue).Add(s);
        System.Comparison<PlayerScore> byKills = (a, b) => b.Kills != a.Kills ? b.Kills - a.Kills : string.CompareOrdinal(a.DisplayName, b.DisplayName);
        if (!Match.FFA) { red.Sort(byKills); blue.Sort(byKills); }

        float colW = 260f, rowH = 20f;
        int rows = Mathf.Max(red.Count, blue.Count);
        float w = colW * 2f + 30f, h = 60f + rows * rowH;
        Rect box = new Rect((Screen.width - w) / 2f, Mathf.Max(70f, Screen.height * (Match.Over ? 0.36f : 0.26f)), w, h);
        GUI.color = new Color(0.03f, 0.04f, 0.05f, 0.78f); GUI.DrawTexture(box, Texture2D.whiteTexture); GUI.color = Color.white;
        GUI.Box(box, full ? "SCOREBOARD" : "TEAMS   (hold Tab to see again)");

        var rich = new GUIStyle(GUI.skin.label) { richText = true };
        DrawColumn(new Rect(box.x + 10f, box.y + 24f, colW, h), Match.FFA ? "#e0a050" : "#e05050", Match.FFA ? "RANKING" : "RED", red, rich, rowH);
        DrawColumn(new Rect(box.x + 20f + colW, box.y + 24f, colW, h), Match.FFA ? "#e0a050" : "#5080e0", Match.FFA ? "RANKING" : "BLUE", blue, rich, rowH);
    }

    static void DrawColumn(Rect r, string color, string title, System.Collections.Generic.List<PlayerScore> list, GUIStyle st, float rowH)
    {
        int humans = 0;
        foreach (var s in list) if (!s.IsBot) humans++;
        GUI.Label(new Rect(r.x, r.y, r.width, rowH),
            "<color=" + color + "><b>" + title + "</b></color>  " + humans + " players, " + (list.Count - humans) + " bots     K / D", st);
        float y = r.y + rowH + 4f;
        foreach (var s in list)
        {
            bool me = s.isLocalPlayer;
            string name = (me ? "<b>> " : "") + s.DisplayName + (s.IsBot ? " <color=#999999>(bot)</color>" : "") + (me ? "</b>" : "");
            GUI.Label(new Rect(r.x, y, r.width - 60f, rowH), name, st);
            GUI.Label(new Rect(r.x + r.width - 60f, y, 60f, rowH), s.Kills + " / " + s.Deaths, st);
            y += rowH;
        }
    }
}
